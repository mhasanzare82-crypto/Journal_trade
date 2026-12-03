using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Threading;

namespace JournalTrade;

public partial class App : Application
{
    private static readonly object LogLock = new();
    private static string LogDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "JournalTrade", "logs");
    private static string LogFile => Path.Combine(LogDirectory, "startup.log");

    protected override void OnStartup(StartupEventArgs e)
    {
        RegisterGlobalExceptionHandlers();
        WriteLog("--------------------------------------------------");
        WriteLog($"Application startup. OS: {Environment.OSVersion}; 64-bit OS: {Environment.Is64BitOperatingSystem}; 64-bit process: {Environment.Is64BitProcess}");
        WriteLog($"Runtime: {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}");

        try
        {
            WriteLog("Creating MainWindow.");
            var window = new MainWindow();
            MainWindow = window;
            WriteLog("MainWindow created. Showing window.");
            window.Show();
            WriteLog("MainWindow shown successfully.");
            base.OnStartup(e);
        }
        catch (Exception ex)
        {
            WriteException("Fatal startup exception", ex);
            MessageBox.Show(
                "Journal Trade نتوانست اجرا شود. گزارش خطا در مسیر زیر ذخیره شده است:\n\n" +
                LogFile + "\n\n" + ex.Message,
                "خطا در اجرای Journal Trade",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(-1);
        }
    }

    private void RegisterGlobalExceptionHandlers()
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex)
                WriteException("AppDomain unhandled exception", ex);
            else
                WriteLog("AppDomain unhandled exception: " + args.ExceptionObject);
        };
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            WriteException("Unobserved task exception", args.Exception);
            args.SetObserved();
        };
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        WriteException("WPF dispatcher unhandled exception", e.Exception);
        MessageBox.Show(
            "یک خطای پیش‌بینی‌نشده در برنامه رخ داد. جزئیات در گزارش زیر ذخیره شد:\n\n" +
            LogFile + "\n\n" + e.Exception.Message,
            "خطای Journal Trade",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
    }

    private static void WriteException(string title, Exception exception)
    {
        WriteLog(title + Environment.NewLine + exception);
    }

    private static void WriteLog(string message)
    {
        try
        {
            lock (LogLock)
            {
                Directory.CreateDirectory(LogDirectory);
                File.AppendAllText(LogFile,
                    $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {message}{Environment.NewLine}",
                    Encoding.UTF8);
            }
        }
        catch
        {
            // Diagnostics must never cause or mask an application startup failure.
        }
    }
}
