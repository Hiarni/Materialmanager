using System.Diagnostics;
using System.Reflection;
using Materialmanager.Bridge;
using Materialmanager.Files;
using Materialmanager.Util;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Materialmanager;

public sealed class MainForm : Form
{
    private const string Origin = "https://app.local/";
    private readonly WebView2 _web;
    private readonly AppHost _host;
    private bool _ready;
    private readonly Queue<string> _outbox = new();
    private static readonly Color DarkBg = Color.FromArgb(0x16, 0x1A, 0x21);
    private readonly Tray _tray;
    private readonly bool _startHidden;
    private bool _exitRequested;
    private bool _restartAfterExit;
    private bool _trayHintShown;
    private FormWindowState _lastShownState = FormWindowState.Normal;
    private readonly EventWaitHandle _showSignal;
    private readonly RegisteredWaitHandle _showWait;

    public MainForm(bool autostarted = false)
    {
        Text = Program.AppTitle;
        MinimumSize = new Size(1080, 680);
        StartPosition = FormStartPosition.Manual;
        BackColor = DarkBg;
        AutoScaleMode = AutoScaleMode.Dpi;
        try
        {
            using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico");
            if (s != null) Icon = new Icon(s);
        }
        catch { }

        _host = new AppHost(this);
        RestoreWindowBounds();
        _lastShownState = WindowState;

        _tray = new Tray(Icon ?? SystemIcons.Application);
        _tray.OpenRequested += ShowFromTray;
        _tray.PageRequested += page => { ShowFromTray(); _host.Emit("app.navigate", page); };
        _tray.QuitRequested += ExitApp;
        _tray.UpdateRequested += () => _ = _host.InstallUpdateAndRestartAsync();
        var (trayOn, startMin) = _host.Store.Read(d => (d.Settings.TrayIcon, d.Settings.StartMinimized));
        _tray.Visible = trayOn;
        // Mit Windows gestartet: still im Hintergrund (Infobereich) oder minimiert in der Taskleiste
        if (autostarted && startMin)
        {
            _startHidden = trayOn;
            WindowState = FormWindowState.Minimized;
        }
        // Pfad auffrischen, falls die EXE verschoben wurde (gesperrte Registry darf den Start nicht verhindern)
        if (_host.Store.Read(d => d.Settings.Autostart)) try { Util.Autostart.RefreshPath(); } catch (Exception ex) { Log.Error("Autostart", ex); }

        // Ein zweiter Start holt dieses Fenster nach vorn
        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, Program.ShowEventName);
        _showWait = ThreadPool.RegisterWaitForSingleObject(_showSignal, (_, _) =>
        {
            try { BeginInvoke(ShowFromTray); } catch { }
        }, null, Timeout.Infinite, false);

        Resize += (_, _) =>
        {
            if (WindowState != FormWindowState.Minimized) { _lastShownState = WindowState; return; }
            if (_tray.Visible && _host.Store.Read(d => d.Settings.MinimizeToTray)) Hide();
        };

        _web = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = DarkBg };
        Controls.Add(_web);
        Load += async (_, _) =>
        {
            try { await InitWebAsync(); }
            catch (Exception ex)
            {
                // Ohne Oberfläche startet auch der Rest nicht (Drucker, Handy-Seite): melden statt still dunkel bleiben
                Log.Error("WebView", ex);
                MessageBox.Show(this, Tr.T($"Die Oberfläche ließ sich nicht starten:\n{ex.Message}\n\nOft hilft es, Windows neu zu starten. Einzelheiten im Protokoll:\n{AppPaths.LogFile}",
                        $"The interface could not be started:\n{ex.Message}\n\nRestarting Windows often helps. Details in the log:\n{AppPaths.LogFile}"),
                    Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
                ExitApp();
            }
        };
        FormClosing += OnClosing;
        // Kommt nur, wenn die Sitzung wirklich endet: erst dann die EXE austauschen, das Programm könnte sonst weiterlaufen
        FormClosed += (_, e) =>
        {
            if (e.CloseReason == CloseReason.WindowsShutDown)
                try { _host.Updater.ApplyOnExit(); } catch (Exception ex) { Log.Error("Update", ex); }
        };
        Shown += (_, _) =>
        {
            if (Environment.GetEnvironmentVariable("MM_POPUP_PNG") is { Length: > 0 } shots)
            {
                var look = PopupTheme.Look;
                PopupPreview.Render(shots, Icon ?? SystemIcons.Application);
                PopupTheme.Look = look;
            }
            if (_startHidden) BeginInvoke(Hide);
            if (_host.Store.LoadProblem is string problem)
                BeginInvoke(() =>
                {
                    MessageBox.Show(this, problem, Program.AppTitle, MessageBoxButtons.OK, _host.Store.ReadOnly ? MessageBoxIcon.Error : MessageBoxIcon.Warning);
                    if (_host.Store.ReadOnly) ExitApp();
                });
        };
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Files.Library.OwnerWindow = Handle;
        ApplyTheme(_host.Store.Read(d => d.Settings.Theme));
    }

    // ---------------------------------------------------------------- Fenster

    private void RestoreWindowBounds()
    {
        var (b, max) = _host.Store.Read(d => (d.Settings.WindowBounds, d.Settings.WindowMaximized));
        var screen = Screen.PrimaryScreen!.WorkingArea;
        if (b is { Length: 4 })
        {
            var r = new Rectangle(b[0], b[1], b[2], b[3]);
            // Titelleiste muss auf einem vorhandenen Bildschirm liegen (sonst nach dem Abstecken unerreichbar)
            var grip = new Point(r.X + r.Width / 2, r.Y + 10);
            if (Screen.AllScreens.Any(s => s.WorkingArea.Contains(grip)) && r.Width >= 600 && r.Height >= 400)
            {
                Bounds = r;
                if (max) WindowState = FormWindowState.Maximized;
                return;
            }
        }
        Bounds = DefaultBounds(screen);
    }

    /// <summary>Ursprüngliche Größe: ein großer Teil des Arbeitsbereichs (86 % breit, 88 % hoch), mittig.
    /// Gilt beim ersten Start und für „Fenstergröße zurücksetzen“; WorkingArea ist in echten Pixeln, darum unabhängig von der Skalierung.</summary>
    private static Rectangle DefaultBounds(Rectangle screen)
    {
        var w = Math.Min(Math.Max((int)(screen.Width * 0.86), 1080), screen.Width - 40);
        var h = Math.Min(Math.Max((int)(screen.Height * 0.88), 680), screen.Height - 40);
        return new Rectangle(screen.Left + (screen.Width - w) / 2, screen.Top + (screen.Height - h) / 2, w, h);
    }

    /// <summary>Größe und Lage zurück auf den Anfang, auf dem Bildschirm, auf dem das Fenster gerade liegt.</summary>
    public void ResetWindow() => Ui(() =>
    {
        WindowState = FormWindowState.Normal;
        Bounds = DefaultBounds(Screen.FromControl(this).WorkingArea);
        var r = Bounds;
        _host.Store.Write(d => { d.Settings.WindowBounds = [r.X, r.Y, r.Width, r.Height]; d.Settings.WindowMaximized = false; });
        return 0;
    });

    public void ShowFromTray()
    {
        if (IsDisposed) return;
        if (!Visible) Show();
        if (WindowState == FormWindowState.Minimized) WindowState = _lastShownState;
        Activate();
        Native.SetForegroundWindow(Handle);
        if (_webGone) BeginInvoke(AskRestart);
    }

    private bool _webGone;
    private bool _askingRestart;

    private void AskRestart()
    {
        if (_askingRestart) return;
        _askingRestart = true;
        var yes = MessageBox.Show(this, Tr.T("Die Anzeige ist abgestürzt (WebView2). Das Programm neu starten? Deine Daten sind gespeichert.",
            "The display has crashed (WebView2). Restart the program? Your data is saved."), Program.AppTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes;
        _askingRestart = false;
        if (yes) RestartAfterUpdate();
    }

    /// <summary>Beendet wirklich (auch wenn „Schließen“ sonst nur in den Infobereich geht).</summary>
    public void ExitApp()
    {
        if (InvokeRequired) { BeginInvoke(ExitApp); return; }
        _exitRequested = true;
        Close();
    }

    public void RestartAfterUpdate()
    {
        if (InvokeRequired) { BeginInvoke(RestartAfterUpdate); return; }
        _restartAfterExit = true;
        ExitApp();
    }

    /// <summary>Größe der ganzen Oberfläche wie beim Zoomen im Browser.</summary>
    public void ApplyZoom(double zoom)
    {
        if (!IsHandleCreated) return;
        BeginInvoke(() =>
        {
            if (_web?.CoreWebView2 != null) _web.ZoomFactor = Math.Clamp(zoom is > 0 ? zoom : 1, 0.7, 1.6);
        });
    }

    public void ApplyShellSettings()
    {
        if (!IsHandleCreated) return;
        Ui(() =>
        {
            var on = _host.Store.Read(d => d.Settings.TrayIcon);
            _tray.Visible = on;
            _tray.Relabel();
            if (!on && !Visible) ShowFromTray();   // ohne Symbol darf das Fenster nicht unsichtbar bleiben
            return 0;
        });
    }

    public void TrayStatus(string text, string? updateVersion, Util.Taskbar.State bar = Util.Taskbar.State.None, int percent = 0)
    {
        if (IsDisposed) return;
        try
        {
            BeginInvoke(() =>
            {
                _tray.SetStatus(text);
                _tray.SetUpdate(updateVersion);
                _bar = (bar, percent);
                if (IsHandleCreated) Util.Taskbar.Set(Handle, bar, percent);
            });
        }
        catch (InvalidOperationException) { }
    }

    private (Util.Taskbar.State State, int Percent) _bar;
    private static readonly int TaskbarButtonCreated = RegisterWindowMessage("TaskbarButtonCreated");

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int RegisterWindowMessage(string name);

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        // Explorer neu gestartet oder Fenster aus dem Infobereich zurück: Balken wieder setzen
        if (m.Msg == TaskbarButtonCreated && TaskbarButtonCreated != 0 && _bar.State != Util.Taskbar.State.None)
            Util.Taskbar.Set(Handle, _bar.State, _bar.Percent);
    }

    /// <summary>Hinweiskarte unten rechts. Nur, wenn das Fenster gerade nicht vorne ist, sonst reicht die Meldung in der App.
    /// kind: ok | error | warn | info | update | maint | low</summary>
    public void Notify(string title, string text, string kind = "info", string? page = null, bool always = false)
    {
        if (IsDisposed) return;
        try
        {
            BeginInvoke(() =>
            {
                if (!always && Visible && WindowState != FormWindowState.Minimized && ContainsFocus) return;
                _tray.Notify(title, text, kind, page);
            });
        }
        catch (InvalidOperationException) { }
    }

    private bool _closingDone;

    private async void OnClosing(object? sender, FormClosingEventArgs e)
    {
        if (_closingDone) return;
        // „Schließen“ kann ins Infobereich gehen; Beenden über das Menü, Windows-Abmeldung und Updates beenden wirklich.
        if (!_exitRequested && e.CloseReason == CloseReason.UserClosing && _tray.Visible && _host.Store.Read(d => d.Settings.CloseToTray))
        {
            e.Cancel = true;
            Hide();
            // Niemand sieht die Liveansicht mehr: ffmpeg, WLAN und Bilder an die versteckte Seite sparen
            try { _host.Printers.StopAllCameras(); } catch (Exception ex) { Log.Error("Kamera", ex); }
            if (!_trayHintShown)
            {
                _trayHintShown = true;
                _tray.Notify(Tr.T("Materialmanager läuft weiter", "Materialmanager keeps running"), Tr.T("Das Programm ist jetzt im Infobereich. Beenden über Rechtsklick auf das Symbol.", "The program is now in the notification area. Quit via right-click on the icon."), "info", null);
            }
            return;
        }
        var r = WindowState == FormWindowState.Normal ? Bounds : RestoreBoundsRect();
        // Aus dem Infobereich beendet ist das Fenster minimiert: dann gilt der Zustand vor dem Minimieren
        var max = (WindowState == FormWindowState.Minimized ? _lastShownState : WindowState) == FormWindowState.Maximized;
        // Beim Aufnehmen der README-Bilder hat das Fenster deren Größe, nicht die des Nutzers
        if (Environment.GetEnvironmentVariable("MM_SHOTS") is not { Length: > 0 })
            _host.Store.Write(d => { d.Settings.WindowBounds = [r.X, r.Y, r.Width, r.Height]; d.Settings.WindowMaximized = max; });
        // Windows fährt herunter oder meldet ab: nicht aufhalten (sonst „verhindert das Herunterfahren“),
        // nur sofort speichern; ein fertiges Update setzt FormClosed ein
        // Das Herunterfahren lässt sich noch abbrechen („Word verhindert das Herunterfahren“ → Abbrechen): dann läuft das
        // Programm weiter. Deshalb hier nichts abbauen (Symbol im Infobereich, Aufräumen beim nächsten Schließen);
        // endet die Sitzung wirklich, räumt Windows das Symbol selbst weg.
        if (e.CloseReason == CloseReason.WindowsShutDown)
        {
            try { _host.Store.Flush(); } catch (Exception ex) { Log.Error("Store", ex); }
            return;
        }
        e.Cancel = true;
        // Im Hintergrund: Aufnahmen beenden und Dateien auf dem NAS ansehen dauert, im Fenster-Thread fröre das Fenster
        // ein, bevor die 4 Sekunden überhaupt zu zählen beginnen
        try { await Task.Run(() => _host.DisposeAsync().AsTask()).WaitAsync(TimeSpan.FromSeconds(4)); } catch { }
        // Hat das Aufräumen länger gebraucht (Drucker, NAS): wenigstens die Daten sicher schreiben
        try { _host.Store.Flush(); } catch (Exception ex) { Log.Error("Store", ex); }
        _showWait.Unregister(null);
        _showSignal.Dispose();
        _tray.Dispose();
        // Ein fertig geladenes Update erst jetzt einsetzen, nie mitten in der Arbeit
        _host.Updater.ApplyOnExit();
        // Auch wenn der Austausch scheiterte (z. B. Virenscanner prüft die neue Datei noch): die alte Fassung neu starten,
        // statt einfach zu verschwinden
        if (_restartAfterExit && Environment.ProcessPath is { } exe)
        {
            try { Process.Start(new ProcessStartInfo(exe, "--restart") { UseShellExecute = false }); }
            catch (Exception ex) { Log.Error("Update", ex); }
        }
        _host.Updater.Dispose();
        _closingDone = true;
        Close();
    }

    private Rectangle RestoreBoundsRect() => base.RestoreBounds;

    public void ApplyTheme(string theme)
    {
        if (!IsHandleCreated) return;
        if (InvokeRequired) { BeginInvoke(() => ApplyTheme(theme)); return; }
        var look = ToLook(theme);
        // Dieselben Werte wie --bg in app.css, damit beim Start nichts umspringt
        var bg = look switch { Look.Dark => DarkBg, Look.Warm => Color.FromArgb(0xF5, 0xEC, 0xDF), _ => Color.FromArgb(0xEC, 0xEF, 0xF3) };
        _tray?.SetTheme(look, AccentColor());
        PopupTheme.Look = look;
        Native.StyleTitleBar(Handle, look == Look.Dark, bg, PopupTheme.Text);
        BackColor = bg;
    }

    public void ApplyChrome(string theme, string bgHex, string fgHex)
    {
        Ui(() =>
        {
            var look = ToLook(theme);
            bool dark = look == Look.Dark;
            var bg = ParseHex(bgHex, dark ? DarkBg : Color.White);
            var fg = ParseHex(fgHex, dark ? Color.White : Color.Black);
            Native.StyleTitleBar(Handle, dark, bg, fg);
            BackColor = bg;
            _tray.SetTheme(look, AccentColor());
            if (_web != null) _web.DefaultBackgroundColor = bg;
            return 0;
        });
    }

    private Color AccentColor() => ParseHex(_host.Store.Read(d => d.Settings.Accent), Color.FromArgb(0xF2, 0xA3, 0x3A));

    private static Color ParseHex(string hex, Color fallback)
    {
        try { return ColorTranslator.FromHtml(hex.Trim()); } catch { return fallback; }
    }

    private static Look ToLook(string theme) => theme switch
    {
        "light" => Look.Light,
        "dark" => Look.Dark,
        "warm" => Look.Warm,
        _ => SystemUsesDark() ? Look.Dark : Look.Light,
    };

    private static bool SystemUsesDark()
    {
        try
        {
            using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return k?.GetValue("AppsUseLightTheme") is int v && v == 0;
        }
        catch { return true; }
    }

    /// <summary>Führt etwas auf dem UI-Thread aus und gibt das Ergebnis zurück.</summary>
    public T Ui<T>(Func<T> f) => InvokeRequired ? (T)Invoke(f)! : f();

    // ---------------------------------------------------------------- WebView2

    private async Task ShotsAsync(CoreWebView2 core, string dir)
    {
        Directory.CreateDirectory(dir);
        var baseUrl = Environment.GetEnvironmentVariable("MM_SHOTS_URL") ?? "http://localhost:5178/";
        WindowState = FormWindowState.Normal;
        var w = int.TryParse(Environment.GetEnvironmentVariable("MM_SHOTS_W"), out var sw) ? sw : 1440;
        ClientSize = new Size((int)(w * DeviceDpi / 96f), (int)(900 * DeviceDpi / 96f));
        foreach (var spec in (Environment.GetEnvironmentVariable("MM_SHOTS_PAGES") ?? "home,spools,files,queue,printers,history,settings").Split(','))
        {
            var done = new TaskCompletionSource();
            void Handler(object? s, CoreWebView2NavigationCompletedEventArgs e) => done.TrySetResult();
            core.NavigationCompleted += Handler;
            // „name:seite&weitere=parameter“ speichert unter name.png
            var name = spec.Contains(':') ? spec[..spec.IndexOf(':')] : spec;
            var query = spec.Contains(':') ? spec[(spec.IndexOf(':') + 1)..] : spec;
            core.Navigate($"{baseUrl}?mock=1&page={query}");
            await done.Task;
            core.NavigationCompleted -= Handler;
            await Task.Delay(3500);
#if DEBUG
            // Dialog öffnen oder Ansicht vorbereiten
            if (Environment.GetEnvironmentVariable("MM_SHOTS_JS") is { Length: > 0 } js)
            {
                await core.ExecuteScriptAsync(js);
                await Task.Delay(3000);
            }
#endif
            await using var fs = File.Create(Path.Combine(dir, name + ".png"));
            await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, fs);
        }
        Log.Info("Shots", "fertig: " + dir);
        ExitApp();
    }

    private async Task InitWebAsync()
    {
        try
        {
            var options = new CoreWebView2EnvironmentOptions("--disable-features=msSmartScreenProtection --enable-features=OverlayScrollbar");
            var env = await CoreWebView2Environment.CreateAsync(null, AppPaths.WebView, options);
            await _web.EnsureCoreWebView2Async(env);
            Log.Info("WebView", $"bereit, Runtime {env.BrowserVersionString}");
        }
        catch (WebView2RuntimeNotFoundException)
        {
            MessageBox.Show(this, Tr.T("Für die Oberfläche wird die Microsoft Edge WebView2 Runtime gebraucht. Unter Windows 11 ist sie normalerweise vorhanden; bitte über Windows Update nachinstallieren.", "The interface needs the Microsoft Edge WebView2 Runtime. It is normally present on Windows 11; please install it via Windows Update."),
                Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
            ExitApp();   // Close() ließe das Programm mit eingeschaltetem Infobereich unsichtbar weiterlaufen
            return;
        }

        var core = _web.CoreWebView2;
        var dev = Environment.GetEnvironmentVariable("MM_DEVTOOLS") == "1";
        core.Settings.AreDevToolsEnabled = dev;
        core.Settings.AreDefaultContextMenusEnabled = dev;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.IsZoomControlEnabled = false;
        core.Settings.AreBrowserAcceleratorKeysEnabled = dev;
        core.Settings.IsPasswordAutosaveEnabled = false;
        core.Settings.IsGeneralAutofillEnabled = false;
        core.Settings.IsSwipeNavigationEnabled = false;
        ApplyZoom(_host.Store.Read(d => d.Settings.UiZoom));

        // Nur für README-Bilder: MM_SHOTS=<Ordner> fotografiert die Vorschau (npm run dev) mit Beispieldaten und beendet
        if (Environment.GetEnvironmentVariable("MM_SHOTS") is { Length: > 0 } shots)
        {
            await ShotsAsync(core, shots);
            return;
        }

        core.AddWebResourceRequestedFilter(Origin + "*", CoreWebView2WebResourceContext.All);
        core.WebResourceRequested += OnResource;
        core.WebMessageReceived += _host.OnWebMessage;
        core.NewWindowRequested += (_, e) =>
        {
            e.Handled = true;
            if (e.Uri.StartsWith("http://") || e.Uri.StartsWith("https://"))
                Process.Start(new ProcessStartInfo(e.Uri) { UseShellExecute = true });
        };
        // Die Oberfläche lädt nie etwas über den Browser herunter: so legt auch eine fremde Seite nichts in „Downloads“ ab
        core.DownloadStarting += (_, e) => { e.Cancel = true; e.Handled = true; };
        core.NavigationStarting += (_, e) =>
        {
            if (!e.Uri.StartsWith(Origin)) e.Cancel = true;
        };
        core.NavigationCompleted += (_, e) =>
        {
            if (!e.IsSuccess) Log.Info("WebView", $"Navigation fehlgeschlagen: {e.WebErrorStatus}");
            else if (Environment.GetEnvironmentVariable("MM_DEBUG") == "1")
                _ = Task.Delay(3000).ContinueWith(_ => BeginInvoke(async () =>
                    Log.Info("WebView", "Seite: " + await core.ExecuteScriptAsync("document.body.innerText.slice(0,300)"))));
            _ready = true;
            while (_outbox.Count > 0) core.PostWebMessageAsJson(_outbox.Dequeue());
        };

        if (Environment.GetEnvironmentVariable("MM_DEBUG") == "1")
        {
            await core.CallDevToolsProtocolMethodAsync("Runtime.enable", "{}");
            core.GetDevToolsProtocolEventReceiver("Runtime.exceptionThrown").DevToolsProtocolEventReceived += (_, a) => Log.Info("JS", a.ParameterObjectAsJson[..Math.Min(1500, a.ParameterObjectAsJson.Length)]);
            core.GetDevToolsProtocolEventReceiver("Runtime.consoleAPICalled").DevToolsProtocolEventReceived += (_, a) => Log.Info("JS-Konsole", a.ParameterObjectAsJson[..Math.Min(800, a.ParameterObjectAsJson.Length)]);
        }
        core.ProcessFailed += (_, e) =>
        {
            Log.Info("WebView", $"Prozessfehler: {e.ProcessFailedKind} {e.Reason}");
            // Abgestürzte Seite neu laden, sonst bleibt das Fenster bis zum Neustart leer. Eine nur kurz hängende Seite
            // (großes STL wird gelesen) nicht: das Neuladen würde offene, ungespeicherte Eingaben verwerfen.
            if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited)
            {
                _ready = false;
                // Die neue Seite weiß nichts von einer offenen Liveansicht: sie liefe sonst bis zum Programmende weiter
                try { _host.Printers.StopAllCameras(); } catch (Exception ex) { Log.Error("Kamera", ex); }
                try { core.Reload(); } catch (Exception ex) { Log.Error("WebView", ex); }
            }
            // Der ganze Browser ist weg: die Ansicht lässt sich nicht neu laden, nur mit dem Programm neu starten
            else if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited)
            {
                _ready = false;
                _webGone = true;
                try { _host.Printers.StopAllCameras(); } catch (Exception ex) { Log.Error("Kamera", ex); }
                if (Visible) BeginInvoke(AskRestart);
            }
        };
        // Nur lesend (Datei gesperrt oder nicht zu sichern): nichts anfangen, was aufräumt oder schreibt.
        // Das Programm beendet sich gleich nach der Meldung.
        if (!_host.Store.ReadOnly) _host.Start();
        _web.Source = new Uri(Origin + "index.html");
    }

    public void PostToWeb(string json)
    {
        if (IsDisposed) return;
        void Send()
        {
            if (_web.CoreWebView2 == null || !_ready) { if (_outbox.Count < 500) _outbox.Enqueue(json); return; }
            try { _web.CoreWebView2.PostWebMessageAsJson(json); } catch { }
        }
        if (InvokeRequired)
        {
            try { BeginInvoke(Send); } catch { }
        }
        else Send();
    }

    // ---------------------------------------------------------------- Ressourcen

    private static readonly Dictionary<string, string> Mime = new(StringComparer.OrdinalIgnoreCase)
    {
        [".html"] = "text/html; charset=utf-8", [".js"] = "text/javascript; charset=utf-8", [".css"] = "text/css; charset=utf-8",
        [".svg"] = "image/svg+xml", [".png"] = "image/png", [".jpg"] = "image/jpeg", [".jpeg"] = "image/jpeg", [".webp"] = "image/webp",
        [".woff2"] = "font/woff2", [".woff"] = "font/woff", [".json"] = "application/json", [".ico"] = "image/x-icon",
    };

    private void OnResource(object? sender, CoreWebView2WebResourceRequestedEventArgs e)
    {
        var uri = new Uri(e.Request.Uri);
        var path = Uri.UnescapeDataString(uri.AbsolutePath).TrimStart('/');
        var env = _web.CoreWebView2.Environment;

        if (path == "video")
        {
            // Im Hintergrund lesen: Aufnahmen auf einem schlafenden NAS würden sonst das Fenster einfrieren
            var deferral = e.GetDeferral();
            var vq = System.Web.HttpUtility.ParseQueryString(uri.Query);
            var rangeHeader = e.Request.Headers.Contains("Range") ? e.Request.Headers.GetHeader("Range") : null;
            Task.Run(() =>
            {
                (byte[]? data, int status, string reason, string headers) r;
                try { r = Video(vq, rangeHeader); }
                catch (Exception ex) { Log.Info("Video", ex.Message); r = (null, 404, "Not found", ""); }
                BeginInvoke(() =>
                {
                    try { e.Response = env.CreateWebResourceResponse(r.data == null ? null : new MemoryStream(r.data), r.status, r.reason, r.headers); }
                    finally { deferral.Complete(); }
                });
            });
            return;
        }

        // Dynamische Inhalte im Hintergrund erzeugen, damit die Oberfläche nicht hängt
        if (path.StartsWith("thumb/") || path.StartsWith("photo/") || path is "plate" or "model" or "file")
        {
            var deferral = e.GetDeferral();
            var query = System.Web.HttpUtility.ParseQueryString(uri.Query);
            Task.Run(() =>
            {
                (byte[]? data, string type, int status) r;
                try { r = Dynamic(path, query); }
                catch (Exception ex) { Log.Info("Res", $"{path}: {ex.Message}"); r = (null, "text/plain", 500); }
                BeginInvoke(() =>
                {
                    try
                    {
                        e.Response = r.data == null
                            ? env.CreateWebResourceResponse(null, r.status == 200 ? 404 : r.status, "Not found", "")
                            : env.CreateWebResourceResponse(new MemoryStream(r.data), 200, "OK",
                                $"Content-Type: {r.type}\r\nCache-Control: max-age=86400\r\nAccess-Control-Allow-Origin: *");
                    }
                    finally { deferral.Complete(); }
                });
            });
            return;
        }

        if (path.Length == 0) path = "index.html";
        var s = OpenAsset(path) ?? (Path.HasExtension(path) ? null : OpenAsset("index.html"));
        if (s == null)
        {
            e.Response = env.CreateWebResourceResponse(null, 404, "Not found", "");
            return;
        }
        var type = Mime.GetValueOrDefault(Path.GetExtension(path), "application/octet-stream");
        var cache = path.StartsWith("assets/") ? "Cache-Control: max-age=31536000, immutable" : "Cache-Control: no-cache";
        e.Response = env.CreateWebResourceResponse(s, 200, "OK", $"Content-Type: {type}\r\n{cache}");
    }

    // MSBuild legt Unterordner mit Backslash in den Ressourcennamen ab („wwwroot/assets\x.js“).
    private static readonly Dictionary<string, string> AssetNames = Assembly.GetExecutingAssembly().GetManifestResourceNames()
        .Where(n => n.StartsWith("wwwroot/"))
        .ToDictionary(n => n["wwwroot/".Length..].Replace('\\', '/'), n => n, StringComparer.OrdinalIgnoreCase);

    private static Stream? OpenAsset(string path) =>
        AssetNames.TryGetValue(path, out var name) ? Assembly.GetExecutingAssembly().GetManifestResourceStream(name) : null;

    /// <summary>
    /// Aufnahme oder Zeitraffer abspielen. Der Player fragt Stücke mit „Range“ an; jedes Stück höchstens 4 MB,
    /// damit auch große Dateien nie ganz in den Speicher kommen und Vorspulen geht. Läuft die Aufnahme noch, wird mitgelesen.
    /// </summary>
    private (byte[]? data, int status, string reason, string headers) Video(System.Collections.Specialized.NameValueCollection q, string? range)
    {
        var file = _host.MediaPath(q["v"], q["t"]);
        if (file == null || !File.Exists(file)) return (null, 404, "Not found", "");
        using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var total = fs.Length;
        if (VideoRange(range, total) is not var (start, end)) return (null, 416, "Range Not Satisfiable", $"Content-Range: bytes */{total}");
        var buf = new byte[end - start + 1];
        fs.Position = start;
        fs.ReadExactly(buf);
        var type = file.EndsWith(".avi", StringComparison.OrdinalIgnoreCase) ? "video/x-msvideo" : "video/mp4";
        return (buf, 206, "Partial Content",
            $"Content-Type: {type}\r\nAccept-Ranges: bytes\r\nContent-Range: bytes {start}-{end}/{total}\r\nContent-Length: {buf.Length}\r\nCache-Control: no-cache");
    }

    /// <summary>Bereich aus „Range: bytes=a-b“, „bytes=a-“ oder „bytes=-n“ (die letzten n Bytes), höchstens 4 MB je Stück.
    /// null, wenn er nicht passt (Anfang hinter dem Ende, rückwärts, leere Datei).</summary>
    public static (long Start, long End)? VideoRange(string? range, long total)
    {
        if (total <= 0) return null;
        long start = 0, end = total - 1;
        var m = range == null ? null : System.Text.RegularExpressions.Regex.Match(range, @"bytes=(\d*)-(\d*)");
        if (m is { Success: true })
        {
            var a = m.Groups[1].Value;
            var b = m.Groups[2].Value;
            if (a.Length == 0 && b.Length > 0) start = Math.Max(0, total - long.Parse(b));
            else
            {
                if (a.Length > 0) start = long.Parse(a);
                if (b.Length > 0) end = long.Parse(b);
            }
        }
        if (start >= total || end < start) return null;
        return (start, Math.Min(Math.Min(end, total - 1), start + 4 * 1024 * 1024 - 1));
    }

    private (byte[]? data, string type, int status) Dynamic(string path, System.Collections.Specialized.NameValueCollection q)
    {
        if (path.StartsWith("photo/"))
        {
            // Nur die eigenen Fotos: Name aus Druck-ID (12 Zeichen) und optional „-first“
            var key = path[6..];
            if (!System.Text.RegularExpressions.Regex.IsMatch(key, @"^[a-f0-9]{12}(-first)?$")) return (null, "", 404);
            var file = Path.Combine(AppPaths.Photos, key + ".jpg");
            if (!File.Exists(file)) return (null, "", 404);
            return (File.ReadAllBytes(file), "image/jpeg", 200);
        }
        if (path.StartsWith("thumb/"))
        {
            var key = path[6..];
            var file = key.StartsWith("job-") ? Library.JobThumbPath(key) : Library.ThumbPathForKey(key);
            if (file == null) return (null, "", 404);
            var bytes = File.ReadAllBytes(file);
            return (bytes, Sniff(bytes), 200);
        }
        var p = q["p"] ?? "";
        if (!_host.Library.IsAllowed(p) || !File.Exists(p)) return (null, "", 403);
        switch (path)
        {
            case "plate":
            {
                int.TryParse(q["n"], out var n);
                var bytes = ModelReader.Thumbnail(p, Math.Max(n, 0)) ?? (n > 0 ? null : null);
                return bytes == null ? (null, "", 404) : (bytes, Sniff(bytes), 200);
            }
            case "model":
            {
                var kind = ModelReader.KindOf(p);
                if (kind == "3mf") return (ModelReader.ThreeMfToStl(p), "application/octet-stream", 200);
                if (kind is "stl" or "obj") return (File.ReadAllBytes(p), "application/octet-stream", 200);
                return (null, "", 415);
            }
            case "file":
            {
                if (ModelReader.KindOf(p) != "image") return (null, "", 415);
                var bytes = File.ReadAllBytes(p);
                return (bytes, Sniff(bytes), 200);
            }
        }
        return (null, "", 404);
    }

    private static string Sniff(byte[] b) =>
        b.Length > 3 && b[0] == 0xFF && b[1] == 0xD8 ? "image/jpeg" :
        b.Length > 3 && b[0] == 0x89 && b[1] == 0x50 ? "image/png" :
        b.Length > 11 && b[8] == 'W' && b[9] == 'E' && b[10] == 'B' ? "image/webp" : "application/octet-stream";
}
