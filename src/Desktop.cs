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

    [ComImport, Guid("2e941141-7f97-4756-ba1d-9decde894a3d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IApplicationActivationManager
    {
        void ActivateApplication([MarshalAs(UnmanagedType.LPWStr)] string id,
            [MarshalAs(UnmanagedType.LPWStr)] string? args, uint options, out uint processId);
    }

    internal static IApplicationActivationManager CreateActivationManager()
    {
        var type = Type.GetTypeFromCLSID(new Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C"), true)!;
        return (IApplicationActivationManager)Activator.CreateInstance(type)!;
    }

    public static void StartTaskbar(string exe)
    {
        if (Settings.IsStore(exe))
        {
            // Activate by AppUserModelID even if a Store update replaced the versioned directory.
            try
            {
                var manager = CreateActivationManager();
                try { manager.ActivateApplication("28017CharlesMilette.TranslucentTB_v826wp6bftszj!TranslucentTB", null, 0, out _); }
                finally { Marshal.FinalReleaseComObject(manager); }
                return;
            }
            catch (COMException) when (File.Exists(exe)) { /* Try the configured path. */ }
        }
        using var process = Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = Path.GetDirectoryName(exe)! });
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
