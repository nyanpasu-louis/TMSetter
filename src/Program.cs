using System.Windows;

namespace MeiryoSet;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        bool background = args is ["--watch"];
        try
        {
            if (background) { Watcher.Run(); return; }
#pragma warning disable WPF0001
            var app = new Application { ThemeMode = ThemeMode.System };
#pragma warning restore WPF0001
            app.Run(new MainWindow());
        }
        catch (Exception ex)
        {
            Settings.Log(ex.ToString());
            if (!background) MessageBox.Show(ex.Message, "MeiryoSet", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
