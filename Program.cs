using System.Threading;
using ByteSplit.Core;
using ByteSplit.UI;

namespace ByteSplit;

internal static class Program
{
    private static int _fatalErrorShown;

    [STAThread]
    private static void Main(string[] args)
    {
        if (BrowserBridge.IsNativeHostInvocation(args))
        {
            try
            {
                int exitCode = BrowserBridge.RunNativeHostAsync().GetAwaiter().GetResult();
                Environment.ExitCode = exitCode;
            }
            catch (Exception ex)
            {
                try
                {
                    string dataDir = Path.Combine(AppContext.BaseDirectory, "data");
                    Directory.CreateDirectory(dataDir);
                    File.AppendAllText(
                        Path.Combine(dataDir, "bridge.log"),
                        $"[{DateTime.Now:HH:mm:ss}] Host fatal: {ex}{Environment.NewLine}");
                }
                catch { }
                Environment.ExitCode = 1;
            }
            return;
        }

        using var singleInstanceMutex = new Mutex(true, BrowserBridge.SingleInstanceMutexName, out bool isNewInstance);
        if (!isNewInstance)
        {
            BrowserBridge.NotifyExistingInstanceToShow();
            return;
        }

        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => ShowSingleFatalError(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex)
                ShowSingleFatalError(ex);
        };

        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }

    private static void ShowSingleFatalError(Exception ex)
    {
        if (Interlocked.Exchange(ref _fatalErrorShown, 1) != 0)
            return;

        try
        {
            MessageBox.Show(
                $"Terjadi kesalahan pada ByteSplit:\n{ex.Message}",
                "ByteSplit Error",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
        catch { }
    }
}