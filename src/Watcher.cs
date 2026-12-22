using System.Diagnostics;
using System.Text;

namespace MeiryoSet;

// Use monotonic time so sleep, clock changes and delayed checks cannot multiply launches.
internal sealed class Schedule
{
    uint shell;
    long ready, nextLaunch, fontRetry, runningSince = -1;
    int failures;
    public bool FontPending { get; private set; }

    public bool ShellReady(uint current, long now)
    {
        if (current != shell)
        {
            shell = current;
            ready = now + 3000;
            FontPending = true;
            fontRetry = 0;
        }
        return shell != 0 && now >= ready;
    }

    public bool TakeFontRequest(bool busy)
    {
        if (!FontPending || busy) return false;
        FontPending = false;
        return true;
    }

    public void RetryFont(long now)
    {
        FontPending = true;
        fontRetry = now + 30000;
    }
    public bool Waiting(long now) => now < fontRetry;

    public bool NeedTaskbar(bool running, long now)
    {
        if (running)
        {
            if (runningSince < 0) runningSince = now;
            if (now - runningSince >= 15000) { failures = 0; nextLaunch = 0; }
            return false;
        }
        runningSince = -1;
        if (now < nextLaunch) return false;
        nextLaunch = now + Math.Min(120000, 10000 << failures);
        failures = Math.Min(4, failures + 1);
        return true;
    }
}

internal sealed class Watcher : IDisposable
{
    Schedule schedule = new();
    Settings settings = new();
    Process? applying;
    Settings? submitted;
    long started;
    bool warned;
    bool waitingForUser;
    int retries;
    long lastError = -60000;
    readonly Stopwatch timer = Stopwatch.StartNew();

    public static void Run()
    {
        using var mutex = new Mutex(false, Registration.Instance);
        try
        {
            if (!mutex.WaitOne(5000)) return;
        }
        catch (AbandonedMutexException) { }
        try
        {
            using var changed = Registration.ChangeEvent();
            using var worker = new Watcher();
            bool reload = true;
            while (Registration.IsOwner)
            {
                if (reload)
                {
                    worker.settings = Settings.Load();
                    worker.schedule = new Schedule();
                    worker.retries = 0;
                    worker.waitingForUser = false;
                    Settings.Log($"监听已启用，字体为 {worker.settings.Face} {worker.settings.Points} pt。");
                }
                worker.Check();
                reload = changed.WaitOne(3000);
            }
            Settings.Log("已停止监听。");
        }
        finally { mutex.ReleaseMutex(); }
    }

    void Check()
    {
        long now = timer.ElapsedMilliseconds;
        bool desktopReady = schedule.ShellReady(Desktop.ShellPid(), now);
        try
        {
            if (applying != null)
            {
                if (applying.HasExited)
                {
                    var completed = applying;
                    applying = null;
                    using (completed)
                    {
                        if (completed.ExitCode == 0 && Desktop.FontsMatch(submitted!))
                        {
                            Settings.Log($"已核对系统字体名称，{submitted!.Face}。");
                            retries = 0;
                        }
                        else if (submitted == settings)
                            Failed(now, $"noMeiryoUI 退出码 {completed.ExitCode}，部分字体未通过校验。");
                    }
                }
                else if (!warned && now - started >= 30000)
                {
                    warned = true;
                    Settings.Log("noMeiryoUI 超过 30 秒未退出，请检查是否有提示框。");
                }
            }
            if (desktopReady && schedule.FontPending && !schedule.Waiting(now) && applying == null)
            {
                if (schedule.TakeFontRequest(Desktop.HasProcess("noMeiryoUI")))
                {
                    waitingForUser = false;
                    if (!Desktop.Fonts().Contains(settings.Face, StringComparer.OrdinalIgnoreCase))
                        throw new InvalidOperationException($"系统未安装字体 {settings.Face}。");
                    Settings.Save(Settings.FontFile, settings.FontProfile(), Encoding.Unicode);
                    submitted = settings;
                    started = now;
                    warned = false;
                    applying = Process.Start(settings.FontCommand(Settings.FontFile))
                        ?? throw new InvalidOperationException("无法启动 noMeiryoUI。");
                    Settings.Log($"桌面进程 {Desktop.ShellPid()}，已调用 noMeiryoUI。");
                }
                else if (!waitingForUser)
                {
                    waitingForUser = true;
                    Settings.Log("已检测到打开的 noMeiryoUI，将在它退出后应用字体。");
                }
            }
        }
        catch (Exception ex) { Failed(now, ex.Message); }

        try
        {
            if (desktopReady && schedule.NeedTaskbar(Desktop.HasProcess("TranslucentTB"), now))
            {
                Desktop.StartTaskbar(settings.TaskbarExe());
                Settings.Log("已请求启动 TranslucentTB。");
            }
        }
        catch (Exception ex)
        {
            if (now - lastError >= 60000)
            {
                Settings.Log($"TranslucentTB 启动或检测失败，{ex.Message}");
                lastError = now;
            }
        }
    }

    void Failed(long now, string reason)
    {
        if (retries++ == 0)
        {
            schedule.RetryFont(now);
            Settings.Log($"设置字体失败，30 秒后重试。{reason}");
        }
        else
        {
            retries = 0;
            Settings.Log($"设置字体失败，将等待下次桌面重启。{reason}");
        }
    }

    public void Dispose() => applying?.Dispose();
}
