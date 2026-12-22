using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MeiryoSet;

static class Tests
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern uint GetPrivateProfileString(string section, string key, string fallback, StringBuilder buffer, uint max, string file);

    static void Check(bool value, string description)
    {
        if (!value) throw new Exception(description);
        Console.WriteLine("PASS " + description);
    }

    [STAThread]
    static void Main(string[] args)
    {
        string folder = Path.GetFullPath(".build/test output");
        Directory.CreateDirectory(folder);
        var settings = new Settings();
        var assembly = typeof(Settings).Assembly;
        var info = System.Diagnostics.FileVersionInfo.GetVersionInfo(assembly.Location);
        Check(assembly.GetName().Name == "TMSetter" && info.FileDescription == "TMSetter" &&
              info.ProductName == "TMSetter", "TMSetter assembly, description and product");
        Check(settings.MeiryoExe() == @"C:\Program Files (x86)\noMeiryoUI\noMeiryoUI.exe", "Default path");
        Check(Settings.IsStore(settings.TaskbarExe()) &&
              Settings.IsStore(settings.TaskbarExe().Replace("2026.4.0.0", "2027.1.0.0")) &&
              !Settings.IsStore(@"C:\Apps\TranslucentTB.exe"), "Store vs standalone");
        var test = settings with { Face = "微软雅黑", Points = 12, ForceTitle = true };
        var file = Path.Combine(folder, "中文 字体.ini");
        Settings.Save(file, test.FontProfile(), Encoding.Unicode);
        string[] sections = ["TitleFont", "IconFont", "PaletteFont", "HintFont", "MessageFont", "MenuFont"];
        var buffer = new StringBuilder(64);
        foreach (var section in sections)
        {
            foreach (var key in "FaceName Height Width Escapement Orientation Weight Italic Underline StrikeOut CharSet OutPrecision ClipPrecision Quality PitchAndFamily".Split(' '))
            {
                GetPrivateProfileString(section, key, "", buffer, 64, file);
                var want = key switch { "FaceName" => test.Face, "Height" => "12", "Weight" => "400", "CharSet" => "1", _ => "0" };
                if (buffer.ToString() != want) throw new Exception($"INI: {section}/{key}");
            }
        }
        Check(test.FontCommand(file).ArgumentList.SequenceEqual([file, "-set", "-force"]) &&
              settings.FontCommand(file).ArgumentList.SequenceEqual([file, "-set"]), "Win32 INI (84 keys) and CLI");
        var s = new Schedule();
        Check(!s.ShellReady(0, 0) && !s.ShellReady(121, 5000) && s.ShellReady(121, 8000), "Wait for desktop");
        Check(!s.TakeFontRequest(true) && s.TakeFontRequest(false) && !s.TakeFontRequest(false), "Avoid concurrent or duplicate apply");
        Check(s.ShellReady(121, 12000) && !s.FontPending && !s.ShellReady(122, 15000) &&
              s.ShellReady(122, 18000) && s.TakeFontRequest(false), "Explorer PID changed between checks");
        Check(!s.ShellReady(0, 19000) && !s.ShellReady(122, 23000) && s.ShellReady(122, 26000) &&
              s.TakeFontRequest(false), "Explorer exits then reappears");
        Check(!s.NeedTaskbar(true, 0) && s.NeedTaskbar(false, 3000) && !s.NeedTaskbar(false, 8000) &&
              s.NeedTaskbar(false, 13000) && !s.NeedTaskbar(false, 24000), "Launch and backoff");
        Check(!s.NeedTaskbar(true, 27000) && !s.NeedTaskbar(true, 43000) && s.NeedTaskbar(false, 46000), "Restart after stable run");
        if (args.Contains("--local"))
        {
            settings.CheckPaths();
            var families = Desktop.Fonts();
            Console.WriteLine($"Fonts: {families.Length}, shell PID: {Desktop.ShellPid()}, TB: {Desktop.HasProcess("TranslucentTB")}");
            Check(families.Contains(settings.Face), "GDI default face");
            using var shell = new DesktopShell();
            string appId = shell.StoreItem().Path;
            Check(appId == DesktopShell.AppId, "Explorer desktop and Store shortcut (no activation)");
            Settings.Save(Path.Combine(folder, "preview.ini"), (settings with { Face = "Consolas", Points = 13 }).FontProfile(), Encoding.Unicode);
        }
        if (!args.Contains("--render")) return;
#pragma warning disable WPF0001
        var app = new Application { ThemeMode = args.Contains("--dark") ? ThemeMode.Dark : ThemeMode.Light };
#pragma warning restore WPF0001
        var window = new MainWindow();
        int width = (int)(args.Contains("--small") ? window.MinWidth : window.Width) - 16;
        int height = (int)window.Height - 39;
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.ShowInTaskbar = window.ShowActivated = false;
        window.Left = window.Top = -9000;
        window.WindowStyle = WindowStyle.None;
        window.ResizeMode = ResizeMode.NoResize;
        window.MinWidth = 0;
        window.MinHeight = 0;
        window.Width = width;
        window.Height = height;
        window.Show();
        window.Dispatcher.Invoke(() => {}, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        var view = (FrameworkElement)window.Content;
        if (args.Contains("--small"))
        {
            window.StatusLabel.Text = "监听中";
            window.StatusDot.Fill = Brushes.MediumSeaGreen;
            window.Notice.Text = "已启用登录自启";
            window.Remove.Visibility = Visibility.Visible;
            window.RegisterButton.Content = "保存并应用";
            window.Points.SelectedItem = 12;
        }
        ((System.Windows.Controls.Panel)view).Background = args.Contains("--dark")
            ? new SolidColorBrush(Color.FromRgb(32,32,32)) : new SolidColorBrush(Color.FromRgb(244,245,248));
        view.Measure(new Size(width, height));
        view.Arrange(new Rect(0, 0, width, height));
        view.UpdateLayout();
        var image = new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
        image.Render(view);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        var path = Path.Combine(folder, args.Contains("--dark") ? "dark.png" : "light.png");
        using var output = File.Create(path);
        encoder.Save(output);
        Console.WriteLine(path);
        window.Face.SelectedItem = "Consolas";
        window.Points.SelectedItem = 14;
        window.Dispatcher.Invoke(() => {}, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        Check(window.Sample.FontFamily.Source == "Consolas" && Math.Abs(window.Sample.FontSize - 14 * 96d/72) < .001, "Live preview");
        window.Close();
    }
}
