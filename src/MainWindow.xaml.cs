using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace MeiryoSet;

public partial class MainWindow : Window
{
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(2) };
    readonly string[] fonts;
    bool waitingForMeiryo;

    public MainWindow()
    {
        InitializeComponent();
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        fonts = Desktop.Fonts();
        Face.ItemsSource = fonts;
        Points.ItemsSource = Enumerable.Range(6, 27);
        var config = new Settings();
        if (Registration.Enabled) Notice.Text = "已启用登录自启";
        try { if (File.Exists(Settings.FileName)) config = Settings.Load(); }
        catch (Exception) { Notice.Text = "配置读取失败，请重新选择"; }
        TaskbarPath.IsKeyboardFocusWithinChanged += (_, _) => UpdatePathSummary();
        TaskbarPath.TextChanged += (_, _) => UpdatePathSummary();
        TaskbarPath.SizeChanged += (_, _) => UpdatePathSummary();
        MeiryoPath.Text = config.Meiryo;
        TaskbarPath.Text = config.Translucent;
        Points.SelectedItem = config.Points;
        Face.Text = config.Face;
        Force.IsChecked = config.ForceTitle;
        Face.AddHandler(System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent,
            new TextChangedEventHandler((_, _) => UpdatePreview()));
        Face.SelectionChanged += (_, _) => Dispatcher.InvokeAsync(UpdatePreview);
        Points.SelectionChanged += (_, _) => UpdatePreview();
        UpdatePreview();
        Refresh();
        timer.Tick += (_, _) => Refresh();
        timer.Start();
        Closed += (_, _) => timer.Stop();
    }

    void UpdatePathSummary()
    {
        var path = TaskbarPath.Text;
        if (!TaskbarPath.IsKeyboardFocusWithin && Settings.IsStore(path) &&
            path.EndsWith(@"\TranslucentTB.exe", StringComparison.OrdinalIgnoreCase))
        {
            string prefix = TaskbarPath.ActualWidth < 325 ? Path.GetPathRoot(path)! : Path.GetDirectoryName(Path.GetDirectoryName(path))!;
            PathSummary.Text = Path.Combine(prefix, "…", "TranslucentTB.exe");
            PathSummary.Visibility = Visibility.Visible;
            TaskbarPath.Foreground = Brushes.Transparent;
        }
        else
        {
            PathSummary.Visibility = Visibility.Collapsed;
            TaskbarPath.ClearValue(ForegroundProperty);
        }
    }

    void OpenOptions(object sender, RoutedEventArgs e)
    {
        var menu = Status.ContextMenu!;
        menu.PlacementTarget = Status;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    string? SelectedFont() => fonts.FirstOrDefault(name =>
        name.Equals(Face.Text.Trim(), StringComparison.CurrentCultureIgnoreCase));

    void UpdatePreview()
    {
        if (Points.SelectedItem is not int size) return;
        Sample.FontSize = size * 96.0 / 72;
        var name = SelectedFont();
        Sample.FontFamily = name == null ? FontFamily : new FontFamily(name);
        Sample.Text = name == null ? "请选择已安装的字体" : "桌面与文件夹　Aa Bb Cc　0123456789";
    }

    void Refresh()
    {
        bool enabled = Registration.Enabled;
        bool active = Registration.Running;
        if (waitingForMeiryo && (!enabled || !active || !Desktop.HasProcess("noMeiryoUI")))
        {
            waitingForMeiryo = false;
            if (enabled && active) Notice.Text = "已启用登录自启";
        }
        StatusLabel.Text = enabled ? active ? "监听中" : "已注册 · 未运行" : active ? "正在停止" : "未注册";
        StatusDot.Fill = enabled ? active ? Brushes.MediumSeaGreen : Brushes.DarkOrange : Brushes.Gray;
        Remove.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
        RegisterButton.Content = enabled ? active ? "保存并应用" : "启动监听" : "注册监听";
    }

    void BrowseMeiryo(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "选择包含 noMeiryoUI.exe 的文件夹" };
        if (Directory.Exists(MeiryoPath.Text)) dialog.InitialDirectory = MeiryoPath.Text;
        if (dialog.ShowDialog(this) == true) MeiryoPath.Text = dialog.FolderName;
    }

    void BrowseTaskbar(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "选择 TranslucentTB.exe", Filter = "TranslucentTB|TranslucentTB.exe" };
        if (dialog.ShowDialog(this) == true) TaskbarPath.Text = dialog.FileName;
    }

    async void Register(object sender, RoutedEventArgs e)
    {
        try
        {
            var font = SelectedFont() ?? throw new ArgumentException("请从下拉菜单中选择已安装的字体。");
            if (Points.SelectedItem is not int pts) throw new ArgumentException("请选择字号。");
            var settings = new Settings(MeiryoPath.Text.Trim().Trim('"'), TaskbarPath.Text.Trim().Trim('"'), font, pts, Force.IsChecked == true);
            RegisterButton.IsEnabled = Remove.IsEnabled = false;
            Registration.Register(settings);
            Notice.Text = "正在启动监听…";
            for (int i = 0; i < 40 && !Registration.Running; i++) await Task.Delay(100);
            waitingForMeiryo = Registration.Running && Desktop.HasProcess("noMeiryoUI");
            Notice.Text = !Registration.Running ? "启动超时，点击查看日志"
                : waitingForMeiryo ? "等待 noMeiryoUI 关闭"
                : "已启用登录自启";
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "无法注册监听", MessageBoxButton.OK, MessageBoxImage.Warning); }
        finally { RegisterButton.IsEnabled = Remove.IsEnabled = true; Refresh(); }
    }

    void Unregister(object sender, RoutedEventArgs e)
    {
        try
        {
            Registration.Unregister();
            Notice.Text = "已关闭登录自启";
            Refresh();
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "无法取消注册"); }
    }

    void ShowLogs(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!File.Exists(Settings.LogFile)) { Notice.Text = "暂无日志"; return; }
            using var log = Process.Start(new ProcessStartInfo(Settings.LogFile) { UseShellExecute = true });
        }
        catch (Exception) { MessageBox.Show(this, Settings.LogFile, "日志位置"); }
    }
}
