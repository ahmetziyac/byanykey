using System.Diagnostics;
using System.Runtime.InteropServices;

namespace HizliSS;

internal static class Program
{
    private const string SingleInstanceMutex = @"Local\HizliSS.SingleInstance";
    private const string ShowWindowEvent = @"Local\HizliSS.ShowWindow";

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processId);

    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();

        using var mutex = new Mutex(true, SingleInstanceMutex, out bool firstInstance);
        using var showWindow = new EventWaitHandle(false, EventResetMode.AutoReset, ShowWindowEvent);

        if (!firstInstance)
        {
            // A copy is already running in the notification area: bring its window up instead of
            // starting a second tray icon with a clashing shortcut.
            AllowForegroundSwitch();
            showWindow.Set();
            return;
        }

        using var app = new TrayApp(showWindow);
        Application.Run(app);
    }

    // Windows only lets the foreground process pull a window to the front, so pass that right on
    // to the running copy before poking it.
    private static void AllowForegroundSwitch()
    {
        string processName = Process.GetCurrentProcess().ProcessName;
        foreach (Process process in Process.GetProcessesByName(processName))
        {
            using (process)
            {
                if (process.Id != Environment.ProcessId)
                {
                    AllowSetForegroundWindow(process.Id);
                }
            }
        }
    }
}
