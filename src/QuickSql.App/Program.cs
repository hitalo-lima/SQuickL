using System.Windows.Forms;
using QuickSql.App.Forms;
using QuickSql.Core.Sql;
using QuickSql.Core.Storage;

namespace QuickSql.App;

internal static class Program
{
    private const string MutexName = @"Local\SQuickL.SingleInstance.Mutex";
    private const string WakeEventName = @"Local\SQuickL.WakeUp.Event";

    [STAThread]
    private static void Main()
    {
        using var mutex = new Mutex(initiallyOwned: true, MutexName, out bool isFirstInstance);
        using var wakeEvent = new EventWaitHandle(false, EventResetMode.AutoReset, WakeEventName);

        if (!isFirstInstance)
        {
            // Signal the running tray instance to pop up and focus
            wakeEvent.Set();
            return;
        }

        ApplicationConfiguration.Initialize();
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);

        var settingsStore = new SettingsStore();
        var cacheStore = new QueryCacheStore();
        var sqlService = new SqlExecutionService();
        var schemaService = new SchemaMetadataService();

        using var mainForm = new MainForm(settingsStore, cacheStore, sqlService, schemaService);

        using var cts = new CancellationTokenSource();
        var wakeListener = Task.Run(() =>
        {
            while (!cts.IsCancellationRequested)
            {
                if (WaitHandle.WaitAny([wakeEvent, cts.Token.WaitHandle]) == 0)
                {
                    try
                    {
                        if (!mainForm.IsDisposed && mainForm.IsHandleCreated)
                        {
                            mainForm.BeginInvoke(mainForm.ShowAndFocus);
                        }
                    }
                    catch
                    {
                        // Ignore during shutdown
                    }
                }
            }
        }, cts.Token);

        Application.Run(mainForm);

        cts.Cancel();
        try
        {
            wakeListener.Wait(TimeSpan.FromMilliseconds(300));
        }
        catch
        {
            // Ignore shutdown wait timeout
        }
    }
}
