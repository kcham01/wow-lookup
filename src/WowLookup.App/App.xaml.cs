using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace WowLookup.App;

public partial class App : Application
{
    private string? _screenshotFolder;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // "--screenshots pages-folder out-folder": pictures of pages for the build to check (see Screenshots.cs).
        if (e.Args.Length == 3 && e.Args[0] == "--screenshots")
        {
            _screenshotFolder = e.Args[2];
            DispatcherUnhandledException += OnScreenshotError;
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var code = await Screenshots.RunAsync(e.Args[1], e.Args[2]);
            Shutdown(code);
            return;
        }

        DispatcherUnhandledException += OnUnhandledException;
        var window = new MainWindow();
        MainWindow = window;
        window.Show();
    }

    private void OnScreenshotError(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        File.AppendAllText(Path.Combine(_screenshotFolder!, "error.txt"), e.Exception + Environment.NewLine);
        e.Handled = true;
    }

    private static void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(
            $"Something went wrong:\n\n{e.Exception.Message}",
            "WoW Lookup",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
    }
}
