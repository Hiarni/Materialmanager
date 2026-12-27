using System.Runtime.InteropServices;

// System-DLLs (dwmapi, user32, shell32) nur aus System32 laden, nie aus dem Programmordner
[assembly: System.Runtime.InteropServices.DefaultDllImportSearchPaths(System.Runtime.InteropServices.DllImportSearchPath.System32)]

namespace Materialmanager;

internal static class Program
{
    public const string AppTitle = "Materialmanager";

    /// <summary>Ein zweiter Start meldet sich hierüber beim laufenden Programm (auch wenn dessen Fenster im Infobereich versteckt ist).</summary>
    public const string ShowEventName = "Materialmanager.Show.7d1f";

    [STAThread]
    private static void Main(string[] args)
    {
        Mutex mutex;
        bool created;
        try { mutex = new Mutex(true, "Materialmanager.SingleInstance.7d1f", out created); }
        catch (UnauthorizedAccessException) { RunsAsAdmin(); return; }
        using var _ = mutex;
        if (!created)
        {
            // Nach einem Update wartet der neue Prozess, bis der alte beendet ist.
            bool owned = false;
            if (args.Contains("--restart"))
            {
                try { owned = mutex.WaitOne(TimeSpan.FromSeconds(20)); }
                catch (AbandonedMutexException) { owned = true; }
            }
            if (!owned)
            {
                try { using var show = EventWaitHandle.OpenExisting(ShowEventName); show.Set(); }
                catch (WaitHandleCannotBeOpenedException) { }
                catch (UnauthorizedAccessException) { RunsAsAdmin(); }
                return;
            }
        }

        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => Log.Error("UI", e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Error("App", e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) => { Log.Error("Task", e.Exception); e.SetObserved(); };

        Application.Run(new MainForm(autostarted: args.Contains(Util.Autostart.Flag)));
    }

    /// <summary>Das laufende Programm hat Adminrechte: von hier aus ist es nicht erreichbar, also wenigstens sagen, warum nichts aufgeht.</summary>
    private static void RunsAsAdmin()
    {
        if (System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "de") Util.Tr.Set("en");
        MessageBox.Show(Util.Tr.T("Der Materialmanager läuft schon, aber als Administrator. Bitte über das Symbol im Infobereich öffnen oder dort beenden und normal starten.",
            "Materialmanager is already running, but as administrator. Open it from its icon in the notification area, or quit it there and start it normally."), AppTitle);
    }
}

internal static class Native
{
    [DllImport("user32.dll")]
    public static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("dwmapi.dll")]
    internal static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    /// <summary>Dunkle/helle Titelleiste in der Farbe der Oberfläche (Windows 11).</summary>
    public static void StyleTitleBar(IntPtr hwnd, bool dark, Color caption, Color text)
    {
        try
        {
            int d = dark ? 1 : 0;
            DwmSetWindowAttribute(hwnd, 20, ref d, 4);          // DWMWA_USE_IMMERSIVE_DARK_MODE
            int c = caption.R | caption.G << 8 | caption.B << 16;
            DwmSetWindowAttribute(hwnd, 35, ref c, 4);          // DWMWA_CAPTION_COLOR
            int t = text.R | text.G << 8 | text.B << 16;
            DwmSetWindowAttribute(hwnd, 36, ref t, 4);          // DWMWA_TEXT_COLOR
            int round = 2;
            DwmSetWindowAttribute(hwnd, 33, ref round, 4);      // DWMWA_WINDOW_CORNER_PREFERENCE = round
        }
        catch { /* ältere Windows-Versionen: Standard-Titelleiste */ }
    }
}

internal static class AppPaths
{
    public static readonly string Data = Ensure(Root(Environment.SpecialFolder.ApplicationData, "Data"));
    public static readonly string Local = Ensure(Root(Environment.SpecialFolder.LocalApplicationData, "Local"));
    public static readonly string Thumbs = Ensure(Path.Combine(Local, "thumbs"));
    public static readonly string WebView = Ensure(Path.Combine(Local, "WebView2"));
    public static readonly string Backups = Ensure(Path.Combine(Data, "Sicherungen"));
    public static readonly string Photos = Ensure(Path.Combine(Local, "fotos"));
    public static readonly string LogFile = Path.Combine(Local, "log.txt");

    private static string Root(Environment.SpecialFolder folder, string test)
    {
        // Tests: eigener Ordner, nie die echten Daten. Nur aus dem eigenen Prozess setzbar, darum in jedem Bau aktiv
        if (AppContext.GetData("Materialmanager.DataDir") is string { Length: > 0 } own) return Path.Combine(own, test);
#if DEBUG
        // Vorschau über die Umgebung
        if (Environment.GetEnvironmentVariable("MM_DATA_DIR") is { Length: > 0 } dir) return Path.Combine(dir, test);
#endif
        return Path.Combine(Environment.GetFolderPath(folder), "Materialmanager");
    }

    private static string Ensure(string p) { Directory.CreateDirectory(p); return p; }
}

internal static class Log
{
    private static readonly object Gate = new();

    public static void Info(string area, string msg) => Write($"INFO  [{area}] {msg}");

    public static void Error(string area, Exception? ex) => Write($"ERROR [{area}] {ex}");

    private static void Write(string line)
    {
        try
        {
            lock (Gate)
            {
                var fi = new FileInfo(AppPaths.LogFile);
                if (fi.Exists && fi.Length > 2_000_000) fi.Delete();
                File.AppendAllText(AppPaths.LogFile, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {line}{Environment.NewLine}");
            }
        }
        catch { }
    }
}
