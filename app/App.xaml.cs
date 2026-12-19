using Microsoft.UI.Xaml;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Taktos;

internal readonly record struct StartupPrefetchResult(
    AppStateDto? State,
    string? Error,
    PersonalizationState Personalization);

public partial class App : Application
{
    private Mutex? _instanceMutex;
    private MainWindow? _window;
    internal static Task<StartupPrefetchResult>? StartupPrefetchTask { get; private set; }

    [DllImport("user32.dll")]
    private static extern IntPtr GetThreadDesktop(uint dwThreadId);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetUserObjectInformationW(IntPtr hObj, int nIndex, byte[] pvInfo, uint nLength, out uint lpnLengthNeeded);

    private static string GetDesktopScopedMutexName()
    {
        try
        {
            IntPtr desk = GetThreadDesktop(GetCurrentThreadId());
            byte[] buf = new byte[256];
            if (desk != IntPtr.Zero && GetUserObjectInformationW(desk, 2, buf, (uint)buf.Length, out uint needed) && needed > 2)
            {
                string name = Encoding.Unicode.GetString(buf, 0, (int)needed - 2).Trim('\0');
                if (!string.IsNullOrWhiteSpace(name))
                    return $"Local\\Taktos_SingleInstance_{name}";
            }
        }
        catch { }
        return "Local\\Taktos_SingleInstance_Mutex";
    }

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, e) =>
        {
            LogDiagnostic($"UnhandledException: {e.Message}\n{e.Exception}");
            e.Handled = true;
        };
    }

    internal static void LogDiagnostic(string message)
    {
        try
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Taktos");
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, "taktos.log");
            if (File.Exists(path) && new FileInfo(path).Length > 256 * 1024)
                File.WriteAllText(path, string.Empty);
            File.AppendAllText(path, $"[{DateTime.Now:HH:mm:ss.fff}] {message}\n");
        }
        catch { }
    }

    private static (bool Background, bool Toggle, uint? SnoozeId) ParseArgs()
    {
        bool bg = false;
        bool toggle = false;
        uint? snoozeId = null;

        var raw = Environment.GetCommandLineArgs();
        for (int i = 1; i < raw.Length; i++)
        {
            string arg = raw[i];
            if (string.Equals(arg, "--background", StringComparison.OrdinalIgnoreCase)
                || string.Equals(arg, "-b", StringComparison.OrdinalIgnoreCase)
                || string.Equals(arg, "--minimized", StringComparison.OrdinalIgnoreCase)
                || string.Equals(arg, "--tray", StringComparison.OrdinalIgnoreCase))
            {
                bg = true;
            }
            else if (string.Equals(arg, "--toggle", StringComparison.OrdinalIgnoreCase))
            {
                toggle = true;
            }
            else if (string.Equals(arg, "--snooze", StringComparison.OrdinalIgnoreCase)
                && i + 1 < raw.Length
                && uint.TryParse(raw[i + 1], out uint id))
            {
                snoozeId = id;
                i++;
            }
        }

        return (bg, toggle, snoozeId);
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        var (startInBackground, toggle, snoozeId) = ParseArgs();

        _instanceMutex = new Mutex(true, GetDesktopScopedMutexName(), out bool createdNew);
        if (!createdNew)
        {
            if (snoozeId.HasValue)
            {
                SystemTrayIcon.NotifyExistingInstanceSnooze(snoozeId.Value);
            }
            else if (toggle)
            {
                SystemTrayIcon.NotifyExistingInstanceToggle();
            }
            else if (!startInBackground)
            {
                SystemTrayIcon.NotifyExistingInstanceShow();
            }

            _instanceMutex.Dispose();
            _instanceMutex = null;
            Exit();
            return;
        }

        try
        {
            // Overlap Rust core init (DLL load + config.toml + i18n TOML) and personalization.json
            // on a worker thread in parallel with WinUI 3 MainWindow XAML & HWND creation.
            string systemLocale = CultureInfo.CurrentUICulture.Name;
            StartupPrefetchTask = Task.Run(() =>
            {
                var (state, err) = CoreBridge.Init(systemLocale);
                var pers = PersonalizationStore.Load();
                return new StartupPrefetchResult(state, err, pers);
            });

            _window = new MainWindow(startInBackground);
            if (!startInBackground)
            {
                _window.Activate();
            }
        }
        catch (Exception ex)
        {
            LogDiagnostic($"OnLaunched FATAL: {ex}");
            throw;
        }
    }

    internal void ReleaseSingleInstanceMutex()
    {
        var mutex = Interlocked.Exchange(ref _instanceMutex, null);
        if (mutex is not null)
        {
            try { mutex.ReleaseMutex(); } catch { }
            try { mutex.Dispose(); } catch { }
        }
    }
}
