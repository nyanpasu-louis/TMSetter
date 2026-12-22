global using System.IO;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace MeiryoSet;

public sealed record Settings(
    string Meiryo = @"C:\Program Files (x86)\noMeiryoUI\",
    string Translucent = @"C:\Program Files\WindowsApps\28017CharlesMilette.TranslucentTB_2026.4.0.0_x64__v826wp6bftszj\TranslucentTB.exe",
    string Face = "Microsoft YaHei UI", int Points = 9, bool ForceTitle = false)
{
    public static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MeiryoSet");
    public static readonly string FileName = Path.Combine(Folder, "settings.json");
    public static readonly string LogFile = Path.Combine(Folder, "watch.log");
    public static readonly string FontFile = Path.Combine(Folder, "fonts.ini");

    public static string Executable(string input, string expected)
    {
        string path = Environment.ExpandEnvironmentVariables(input.Trim().Trim('"'));
        if (!Path.IsPathFullyQualified(path))
            throw new ArgumentException($"请为 {expected} 选择完整的安装路径。");
        if (!path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            path = Path.Combine(path, expected);
        if (!Path.GetFileName(path).Equals(expected, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException($"请选择 {expected} 或其所在文件夹。");
        return Path.GetFullPath(path);
    }

    public string MeiryoExe() => Executable(Meiryo, "noMeiryoUI.exe");
    public string TaskbarExe() => Executable(Translucent, "TranslucentTB.exe");

    public static bool IsStore(string path)
    {
        var package = Path.GetDirectoryName(path)!;
        return Path.GetFileName(Path.GetDirectoryName(package))?.Equals("WindowsApps", StringComparison.OrdinalIgnoreCase) == true
            && Path.GetFileName(package).StartsWith("28017CharlesMilette.TranslucentTB_", StringComparison.OrdinalIgnoreCase)
            && package.EndsWith("__v826wp6bftszj", StringComparison.OrdinalIgnoreCase);
    }

    public void CheckPaths()
    {
        if (!File.Exists(MeiryoExe())) throw new FileNotFoundException("找不到 noMeiryoUI.exe，请检查安装路径。");
        var tb = TaskbarExe();
        if (!IsStore(tb) && !File.Exists(tb)) throw new FileNotFoundException("找不到 TranslucentTB.exe，请检查安装路径。");
    }

    public string FontProfile()
    {
        if (string.IsNullOrWhiteSpace(Face) || Face.Length > 31 || Face.Any(char.IsControl) || Points is < 6 or > 32)
            throw new ArgumentException("字体名称或字号无效。");
        string[] sections = ["TitleFont", "IconFont", "PaletteFont", "HintFont", "MessageFont", "MenuFont"];
        var ini = new StringBuilder();
        foreach (var section in sections)
        {
            ini.AppendLine($"[{section}]").AppendLine($"FaceName={Face}").AppendLine($"Height={Points}")
               .AppendLine("Width=0").AppendLine("Escapement=0").AppendLine("Orientation=0")
               .AppendLine("Weight=400").AppendLine("Italic=0").AppendLine("Underline=0")
               .AppendLine("StrikeOut=0").AppendLine("CharSet=1").AppendLine("OutPrecision=0")
               .AppendLine("ClipPrecision=0").AppendLine("Quality=0").AppendLine("PitchAndFamily=0").AppendLine();
        }
        return ini.ToString();
    }

    public ProcessStartInfo FontCommand(string ini)
    {
        var exe = MeiryoExe();
        var start = new ProcessStartInfo(exe) { WorkingDirectory = Path.GetDirectoryName(exe)! };
        start.ArgumentList.Add(ini);
        start.ArgumentList.Add("-set");
        if (ForceTitle) start.ArgumentList.Add("-force");
        return start;
    }

    public static Settings Load() =>
        JsonSerializer.Deserialize<Settings>(File.ReadAllText(FileName)) ?? throw new InvalidDataException("配置为空。");

    public static void Save(string file, string data, Encoding encoding)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, data, encoding);
            File.Move(temp, file, true);
        }
        finally { File.Delete(temp); }
    }

    public static void Log(string message)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            if (File.Exists(LogFile) && new FileInfo(LogFile).Length >= 256 * 1024)
                File.Move(LogFile, LogFile + ".old", true);
            File.AppendAllText(LogFile, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {message}{Environment.NewLine}");
        }
        catch (Exception) { /* Logging must never stop either monitor. */ }
    }
}

internal static class Registration
{
    const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Name = "MeiryoSet";
    const string Signal = @"Local\MeiryoSet.ConfigChanged";
    public const string Instance = @"Local\MeiryoSet.Watcher";
    static string PathToApp => Environment.ProcessPath!;
    static string Command => $"\"{PathToApp}\" --watch";

    static string? Current()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(Key);
            return key?.GetValue(Name) as string;
        }
        catch (System.Security.SecurityException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    public static bool Enabled => Current() != null;
    public static bool IsOwner => string.Equals(Current(), Command, StringComparison.OrdinalIgnoreCase);
    public static bool Running
    {
        get
        {
            if (!Mutex.TryOpenExisting(Instance, out var mutex)) return false;
            mutex.Dispose();
            return true;
        }
    }

    public static EventWaitHandle ChangeEvent() => new(false, EventResetMode.AutoReset, Signal);

    public static void Register(Settings settings)
    {
        settings.CheckPaths();
        _ = settings.FontProfile();
        if (Command.Length > 260 || Settings.FontFile.Length >= 260)
            throw new InvalidOperationException("路径过长，请将程序移到较短的路径。");
        using var key = Registry.CurrentUser.CreateSubKey(Key);
        var previous = Current();
        var oldConfig = File.Exists(Settings.FileName) ? File.ReadAllText(Settings.FileName) : null;
        Settings.Save(Settings.FileName, JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }), Encoding.UTF8);
        try
        {
            key.SetValue(Name, Command);
            using var changed = ChangeEvent();
            changed.Set();
            if (!Running || !string.Equals(previous, Command, StringComparison.OrdinalIgnoreCase))
            {
                using var child = Process.Start(new ProcessStartInfo(PathToApp) { ArgumentList = { "--watch" } })
                    ?? throw new InvalidOperationException("无法启动后台监听。");
            }
        }
        catch
        {
            if (previous != null) key.SetValue(Name, previous);
            else key.DeleteValue(Name, false);
            if (oldConfig != null) Settings.Save(Settings.FileName, oldConfig, Encoding.UTF8);
            else File.Delete(Settings.FileName);
            throw;
        }
    }

    public static void Unregister()
    {
        using var key = Registry.CurrentUser.OpenSubKey(Key, writable: true);
        key?.DeleteValue(Name, false);
        using var changed = ChangeEvent();
        changed.Set();
    }
}
