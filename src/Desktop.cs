using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace MeiryoSet;

internal static class Desktop
{
    [DllImport("user32.dll")] static extern nint GetShellWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);
    [DllImport("user32.dll")] static extern nint GetDC(nint hwnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(nint hwnd, nint dc);

    // LOGFONTW is 92 bytes. Enumerate the Win32 family names understood by noMeiryoUI.
    delegate int FontCallback(nint font, nint metric, uint type, nint param);
    [DllImport("gdi32.dll")]
    static extern int EnumFontFamiliesExW(nint dc, byte[] filter, FontCallback callback, nint param, uint flags);

    public static string[] Fonts()
    {
        var faces = new SortedSet<string>(StringComparer.CurrentCultureIgnoreCase);
        nint dc = GetDC(0);
        if (dc == 0) throw new InvalidOperationException("无法获取系统字体。");
        try
        {
            var filter = new byte[92];
            filter[23] = 1; // lfCharSet = DEFAULT_CHARSET
            EnumFontFamiliesExW(dc, filter, (font, _, _, _) =>
            {
                var name = Marshal.PtrToStringUni(font + 28);
                if (!string.IsNullOrWhiteSpace(name) && !name.StartsWith('@')) faces.Add(name);
                return 1;
            }, 0, 0);
        }
        finally { ReleaseDC(0, dc); }
        return faces.ToArray();
    }

    public static uint ShellPid()
    {
        nint shell = GetShellWindow();
        if (shell == 0) return 0;
        GetWindowThreadProcessId(shell, out var id);
        return id;
    }

    static readonly int Session = Process.GetCurrentProcess().SessionId;
    public static bool HasProcess(string name)
    {
        var processes = Process.GetProcessesByName(name);
        try
        {
            foreach (var process in processes)
            {
                try { if (process.SessionId == Session) return true; }
                catch (InvalidOperationException) { } // exited during enumeration
            }
            return false;
        }
        finally { foreach (var process in processes) process.Dispose(); }
    }

    public static void StartTaskbar(string exe)
    {
        // Reconnect after each Explorer restart. The launch must be issued by the
        // desktop's own Shell object, not by ShellExecute in the watcher process.
        using var shell = new DesktopShell();
        if (Settings.IsStore(exe))
        {
            try
            {
                shell.StoreItem().InvokeVerb();
                return;
            }
            catch (Exception ex) when (ex is COMException or FileNotFoundException && File.Exists(exe))
            {
                Settings.Log($"商店快捷方式不可用，改由桌面打开指定路径。{ex.Message}");
            }
        }
        if (!File.Exists(exe)) throw new FileNotFoundException("找不到 TranslucentTB.exe。", exe);
        shell.Open(exe);
    }

    public static bool FontsMatch(Settings settings)
    {
        using var metrics = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop\WindowMetrics");
        string[] keys = ["IconFont", "SmCaptionFont", "StatusFont", "MessageFont", "MenuFont"];
        if (settings.ForceTitle) keys = [.. keys, "CaptionFont"];
        return keys.All(key => metrics?.GetValue(key) is byte[] data && data.Length >= 92 &&
            string.Equals(System.Text.Encoding.Unicode.GetString(data, 28, 64).Split('\0')[0],
                          settings.Face, StringComparison.OrdinalIgnoreCase));
    }
}

internal sealed class DesktopShell : IDisposable
{
    internal const string AppId = "28017CharlesMilette.TranslucentTB_v826wp6bftszj!TranslucentTB";
    readonly Stack<object> references = new();
    readonly dynamic application;

    dynamic Track(object? value)
    {
        if (value is null) throw new InvalidOperationException("桌面 Shell 尚未就绪。");
        references.Push(value);
        return value;
    }

    public DesktopShell()
    {
        try
        {
            const int SWC_DESKTOP = 8, SWFO_NEEDDISPATCH = 1;
            var type = Type.GetTypeFromCLSID(new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39"), true)!;
            dynamic windows = Track(Activator.CreateInstance(type));
            object location = 0;
            object? root = null;
            int hwnd = 0;
            dynamic desktop = Track(windows.FindWindowSW(ref location, ref root, SWC_DESKTOP, ref hwnd, SWFO_NEEDDISPATCH));
            dynamic document = Track(desktop.Document);
            application = Track(document.Application);
        }
        catch { Dispose(); throw; }
    }

    public dynamic StoreItem()
    {
        dynamic apps = Track(application.NameSpace("shell:AppsFolder"));
        object? item = apps.ParseName(AppId);
        return Track(item ?? throw new FileNotFoundException("未找到 TranslucentTB 商店应用。"));
    }

    public void Open(string exe) => application.ShellExecute(exe, "", Path.GetDirectoryName(exe), "open", 1);

    public void Dispose()
    {
        while (references.TryPop(out var value)) Marshal.ReleaseComObject(value);
    }
}
