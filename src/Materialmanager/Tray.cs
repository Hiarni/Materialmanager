namespace Materialmanager;

/// <summary>Symbol im Infobereich: Klick öffnet das Fenster, Rechtsklick zeigt ein eigenes Menü im Stil der App.</summary>
internal sealed class Tray : IDisposable
{
    private readonly NotifyIcon _icon;
    private readonly TrayMenu _menu;
    private readonly TrayMenu.Entry _update;

    public event Action? OpenRequested;
    public event Action<string>? PageRequested;
    public event Action? QuitRequested;
    public event Action? UpdateRequested;

    public Tray(Icon icon)
    {
        _update = new TrayMenu.Entry("\uE896", "", () => UpdateRequested?.Invoke()) { Visible = false, Accent = true, SeparatorBefore = true };
        _labelled =
        [
            (new TrayMenu.Entry("\uE8A7", "", () => OpenRequested?.Invoke()) { Bold = true }, "Öffnen", "Open"),
            (new TrayMenu.Entry("\uE790", "", () => PageRequested?.Invoke("spools")), "Spulen", "Spools"),
            (new TrayMenu.Entry("\uE8FD", "", () => PageRequested?.Invoke("queue")), "Warteschlange", "Print queue"),
            (new TrayMenu.Entry("\uE749", "", () => PageRequested?.Invoke("printers")), "Drucker", "Printers"),
            (new TrayMenu.Entry("\uE90F", "", () => PageRequested?.Invoke("nozzles")), "Düsen", "Nozzles"),
            (new TrayMenu.Entry("\uE713", "", () => PageRequested?.Invoke("settings")), "Einstellungen", "Settings"),
            (new TrayMenu.Entry("\uE7E8", "", () => QuitRequested?.Invoke()) { SeparatorBefore = true }, "Beenden", "Quit"),
        ];
        Relabel();
        var entries = _labelled.Select(x => x.Entry).ToList();
        entries.Insert(entries.Count - 1, _update);
        _menu = new TrayMenu([.. entries], icon.ToBitmap());

        _icon = new NotifyIcon { Icon = icon, Text = "Materialmanager" };
        _icon.MouseUp += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) OpenRequested?.Invoke();
            else if (e.Button == MouseButtons.Right) _menu.ShowAt(Cursor.Position);
        };
    }

    private readonly (TrayMenu.Entry Entry, string De, string En)[] _labelled;
    private string? _updateVersion;

    /// <summary>Beschriftungen in der eingestellten Sprache (auch nach einem Sprachwechsel).</summary>
    public void Relabel()
    {
        foreach (var (e, de, en) in _labelled) e.Text = Util.Tr.T(de, en);
        _update.Text = _updateVersion != null
            ? Util.Tr.T($"Update {_updateVersion} installieren", $"Install update {_updateVersion}")
            : Util.Tr.T("Update installieren und neu starten", "Install update and restart");
    }

    public bool Visible
    {
        get => _icon.Visible;
        set => _icon.Visible = value;
    }

    public void SetTheme(bool dark, Color accent)
    {
        PopupTheme.Dark = dark;
        PopupTheme.Accent = accent;
    }

    /// <summary>Kopfzeile des Menüs und Hinweis beim Darüberfahren.</summary>
    public void SetStatus(string text)
    {
        _menu.SetStatus(text);
        // NotifyIcon.Text darf höchstens 127 Zeichen haben
        var tip = "Materialmanager\n" + text;
        _icon.Text = tip.Length > 127 ? tip[..127] : tip;
    }

    public void SetUpdate(string? version)
    {
        _update.Visible = version != null;
        _updateVersion = version;
        Relabel();
    }

    /// <summary>Eigene Hinweiskarte unten rechts. page = Seite, die ein Klick öffnet.</summary>
    public void Notify(string title, string text, string kind, string? page)
    {
        Action? open = page != null ? () => PageRequested?.Invoke(page) : () => OpenRequested?.Invoke();
        Toast.Show(title, text, kind, open, page switch
        {
            "printers" => Util.Tr.T("Zu den Druckern", "Go to printers"),
            "spools" => Util.Tr.T("Spulen ansehen", "View spools"),
            "downloads" => Util.Tr.T("Zu den Downloads", "Go to downloads"),
            "settings" => Util.Tr.T("Ansehen", "View"),
            _ => Util.Tr.T("Öffnen", "Open"),
        });
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        _menu.Dispose();
    }
}
