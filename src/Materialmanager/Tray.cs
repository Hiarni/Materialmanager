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
        _update = new TrayMenu.Entry("\uE896", "Update installieren und neu starten", () => UpdateRequested?.Invoke()) { Visible = false, Accent = true, SeparatorBefore = true };
        _menu = new TrayMenu(
        [
            new TrayMenu.Entry("\uE8A7", "Öffnen", () => OpenRequested?.Invoke()) { Bold = true },
            new TrayMenu.Entry("\uE790", "Spulen", () => PageRequested?.Invoke("spools")),
            new TrayMenu.Entry("\uE8FD", "Warteschlange", () => PageRequested?.Invoke("queue")),
            new TrayMenu.Entry("\uE749", "Drucker", () => PageRequested?.Invoke("printers")),
            new TrayMenu.Entry("\uE90F", "Düsen", () => PageRequested?.Invoke("nozzles")),
            new TrayMenu.Entry("\uE713", "Einstellungen", () => PageRequested?.Invoke("settings")),
            _update,
            new TrayMenu.Entry("\uE7E8", "Beenden", () => QuitRequested?.Invoke()) { SeparatorBefore = true },
        ], icon.ToBitmap());

        _icon = new NotifyIcon { Icon = icon, Text = "Materialmanager" };
        _icon.MouseUp += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) OpenRequested?.Invoke();
            else if (e.Button == MouseButtons.Right) _menu.ShowAt(Cursor.Position);
        };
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
        if (version != null) _update.Text = $"Update {version} installieren";
    }

    /// <summary>Eigene Hinweiskarte unten rechts. page = Seite, die ein Klick öffnet.</summary>
    public void Notify(string title, string text, string kind, string? page)
    {
        Action? open = page != null ? () => PageRequested?.Invoke(page) : () => OpenRequested?.Invoke();
        Toast.Show(title, text, kind, open, page switch
        {
            "printers" => "Zu den Druckern",
            "spools" => "Spulen ansehen",
            "downloads" => "Zu den Downloads",
            "settings" => "Ansehen",
            _ => "Öffnen",
        });
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        _menu.Dispose();
    }
}
