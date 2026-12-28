using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace Materialmanager;

/// <summary>Farbschema, wie es gerade gilt („System“ ist schon aufgelöst).</summary>
internal enum Look { Dark, Light, Warm }

/// <summary>Farben und Schriften für Menü und Hinweise, passend zur Oberfläche (Schiefergrau, Akzent aus den Einstellungen).</summary>
internal static class PopupTheme
{
    public static Look Look { get; set; } = Look.Dark;
    public static bool Dark => Look == Look.Dark;
    public static Color Accent { get; set; } = Color.FromArgb(0xF2, 0xA3, 0x3A);

    public static Color Back => Pick(0x1E232C, 0xFFFFFF, 0xFFFCF6);
    public static Color Raised => Pick(0x272D38, 0xF6F7F9, 0xFAF3E9);
    public static Color Hover => Pick(0x2C333F, 0xEEF1F5, 0xF3E7D6);
    public static Color Line => Pick(0x333A46, 0xD9DEE6, 0xE8D9C3);
    public static Color Text => Pick(0xE8EAEE, 0x1C2027, 0x2C2219);
    public static Color Muted => Pick(0x959DAB, 0x606A7A, 0x6F5D4A);
    public static Color Ok => Color.FromArgb(0x3F, 0xB9, 0x7A);
    public static Color Bad => Color.FromArgb(0xE5, 0x5B, 0x5B);
    public static Color Warn => Color.FromArgb(0xF0, 0xB4, 0x3C);

    private static Color Pick(int dark, int light, int warm) =>
        Color.FromArgb(unchecked((int)0xFF000000) | (Look switch { Look.Dark => dark, Look.Warm => warm, _ => light }));

    /// <summary>Akzent- oder Zustandsfarbe als Schrift und Symbol: auf hellem Grund abgedunkelt, sonst kaum zu lesen.</summary>
    public static Color Readable(Color c) => Dark ? c : Mix(c, Color.FromArgb(0x1C, 0x14, 0x08), 0.48f);

    /// <summary>Dunkle Schrift auf hellen Akzenten, helle auf dunklen.</summary>
    public static Color OnAccent => Accent.GetBrightness() > 0.55f || (Accent.R * 0.3 + Accent.G * 0.59 + Accent.B * 0.11) > 150
        ? Color.FromArgb(0x1A, 0x14, 0x08) : Color.White;

    private static string? _glyphFont;

    /// <summary>Symbolschrift von Windows 11 (Segoe Fluent Icons), sonst die von Windows 10.</summary>
    public static string GlyphFont => _glyphFont ??= new InstalledFontCollection().Families.Any(f => f.Name == "Segoe Fluent Icons") ? "Segoe Fluent Icons" : "Segoe MDL2 Assets";

    private static string? _uiFont;

    // Einmal nachsehen: OnPaint fragt bei jedem Bild (Hinweise blenden 20-mal je Sekunde)
    public static string UiFont => _uiFont ??= new InstalledFontCollection().Families.Any(f => f.Name == "Segoe UI Variable Text") ? "Segoe UI Variable Text" : "Segoe UI";

    public static GraphicsPath Round(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        float d = radius * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static Color Mix(Color a, Color b, float t) =>
        Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));

    /// <summary>Runde Ecken und ein feiner Rand in Linienfarbe (Windows 11).</summary>
    public static void Chrome(IntPtr hwnd)
    {
        try
        {
            int round = 2;
            Native.DwmSetWindowAttribute(hwnd, 33, ref round, 4);
            int c = Line.R | Line.G << 8 | Line.B << 16;
            Native.DwmSetWindowAttribute(hwnd, 34, ref c, 4);
        }
        catch { }
    }
}

/// <summary>Grundlage für rahmenlose Fenster am Rand: ohne Taskleiste, ohne Alt+Tab, mit Schatten.</summary>
internal abstract class PopupBase : Form
{
    protected float S => DeviceDpi / 96f;

    protected PopupBase()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        DoubleBuffered = true;
        AutoScaleMode = AutoScaleMode.None;
        BackColor = PopupTheme.Back;
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x80;          // WS_EX_TOOLWINDOW: nicht in Alt+Tab
            cp.ClassStyle |= 0x20000;    // CS_DROPSHADOW
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        PopupTheme.Chrome(Handle);
    }

    protected Font UiFont(float pt, FontStyle style = FontStyle.Regular) => new(PopupTheme.UiFont, pt, style);
    protected Font Glyphs(float pt) => new(PopupTheme.GlyphFont, pt);

    protected static void Glyph(Graphics g, string glyph, Font f, Color c, RectangleF r) =>
        TextRenderer.DrawText(g, glyph, f, Rectangle.Round(r), c, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
}

/// <summary>Menü am Symbol im Infobereich, im Stil der App: Kopf mit Zustand, Einträge mit Symbol, Hervorhebung mit Akzentstrich.</summary>
internal sealed class TrayMenu : PopupBase
{
    public sealed class Entry(string glyph, string text, Action click)
    {
        public string Glyph { get; } = glyph;
        public string Text { get; set; } = text;
        public Action Click { get; } = click;
        public bool Visible { get; set; } = true;
        public bool Bold { get; init; }
        public bool Accent { get; init; }
        public bool SeparatorBefore { get; init; }
    }

    private readonly List<Entry> _entries;
    private readonly Image? _icon;
    private string _status = "";
    private int _hover = -1;
    private List<(Entry e, RectangleF r)> _layout = [];

    public TrayMenu(List<Entry> entries, Image? icon)
    {
        _entries = entries;
        _icon = icon;
        KeyPreview = true;
    }

    public void SetStatus(string text) { _status = text; if (Visible) Invalidate(); }

    private float HeaderH => 64 * S;
    private float ItemH => 36 * S;
    private float Pad => 6 * S;

    public Size Measure()
    {
        var visible = _entries.Where(e => e.Visible).ToList();
        int seps = visible.Count(e => e.SeparatorBefore);
        return new Size((int)(272 * S), (int)(HeaderH + Pad + visible.Count * ItemH + seps * 9 * S + Pad));
    }

    /// <summary>Für Prüfbilder: Eintrag n hervorheben.</summary>
    public void Highlight(int n) => _hover = n;

    public void ShowAt(Point cursor)
    {
        BackColor = PopupTheme.Back;
        var (w, h) = (Measure().Width, Measure().Height);
        var area = Screen.FromPoint(cursor).WorkingArea;
        int x = Math.Clamp(cursor.X - w + (int)(12 * S), area.Left + 8, area.Right - w - 8);
        int y = cursor.Y - h - (int)(8 * S);
        if (y < area.Top + 8) y = Math.Min(cursor.Y + 8, area.Bottom - h - 8);
        y = Math.Min(y, area.Bottom - h - 8);
        Bounds = new Rectangle(x, y, w, h);
        _hover = -1;
        Show();
        Activate();
        Native.SetForegroundWindow(Handle);
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        Hide();
    }

    /// <summary>Alt+F4 schließt nur das Menü: es wird wiederverwendet und darf nicht freigegeben werden.</summary>
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
        base.OnFormClosing(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        var n = _layout.Count;
        if (e.KeyCode == Keys.Escape) Hide();
        else if (e.KeyCode == Keys.Down && n > 0) { _hover = (_hover + 1) % n; Invalidate(); }
        else if (e.KeyCode == Keys.Up && n > 0) { _hover = (_hover - 1 + n) % n; Invalidate(); }
        else if (e.KeyCode == Keys.Enter && _hover >= 0 && _hover < n) Run(_layout[_hover].e);
        base.OnKeyDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var i = _layout.FindIndex(x => x.r.Contains(e.Location));
        if (i != _hover) { _hover = i; Invalidate(); }
        Cursor = i >= 0 ? Cursors.Hand : Cursors.Default;
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = -1;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        var i = _layout.FindIndex(x => x.r.Contains(e.Location));
        if (i >= 0 && e.Button == MouseButtons.Left) Run(_layout[i].e);
    }

    private void Run(Entry e)
    {
        Hide();
        BeginInvoke(e.Click);
    }

    protected override void OnPaint(PaintEventArgs pe)
    {
        var g = pe.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.Clear(PopupTheme.Back);

        // Kopf: Symbol, Name, Zustand
        using (var head = new SolidBrush(PopupTheme.Raised)) g.FillRectangle(head, 0, 0, Width, HeaderH);
        float ix = 16 * S, iy = (HeaderH - 28 * S) / 2;
        if (_icon != null)
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(_icon, ix, iy, 28 * S, 28 * S);
        }
        using (var title = UiFont(10.5f, FontStyle.Bold))
            TextRenderer.DrawText(g, "Materialmanager", title, new Point((int)(54 * S), (int)(13 * S)), PopupTheme.Text, TextFormatFlags.NoPadding);
        using (var small = UiFont(9f))
            TextRenderer.DrawText(g, _status, small, new Rectangle((int)(54 * S), (int)(34 * S), Width - (int)(66 * S), (int)(18 * S)), PopupTheme.Muted,
                TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        using (var line = new Pen(PopupTheme.Line)) g.DrawLine(line, 0, HeaderH, Width, HeaderH);

        // Einträge
        _layout = [];
        float y = HeaderH + Pad;
        using var glyphs = Glyphs(11.5f);
        using var normal = UiFont(9.75f);
        using var bold = UiFont(9.75f, FontStyle.Bold);
        foreach (var e in _entries.Where(x => x.Visible))
        {
            if (e.SeparatorBefore)
            {
                using var line = new Pen(PopupTheme.Line);
                g.DrawLine(line, 14 * S, y + 4 * S, Width - 14 * S, y + 4 * S);
                y += 9 * S;
            }
            var r = new RectangleF(Pad, y, Width - 2 * Pad, ItemH);
            var idx = _layout.Count;
            _layout.Add((e, r));
            if (idx == _hover)
            {
                using var path = PopupTheme.Round(r, 6 * S);
                using var hb = new SolidBrush(PopupTheme.Hover);
                g.FillPath(hb, path);
                using var ab = new SolidBrush(PopupTheme.Accent);
                using var bar = PopupTheme.Round(new RectangleF(r.X + 2 * S, r.Y + 9 * S, 3 * S, r.Height - 18 * S), 1.5f * S);
                g.FillPath(ab, bar);
            }
            Glyph(g, e.Glyph, glyphs, e.Accent || idx == _hover ? PopupTheme.Readable(PopupTheme.Accent) : PopupTheme.Muted, new RectangleF(r.X + 8 * S, r.Y, 28 * S, r.Height));
            TextRenderer.DrawText(g, e.Text, e.Bold ? bold : normal, new Rectangle((int)(r.X + 44 * S), (int)r.Y, (int)(r.Width - 50 * S), (int)r.Height),
                e.Accent ? PopupTheme.Readable(PopupTheme.Accent) : PopupTheme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            y += ItemH;
        }
    }
}

/// <summary>Prüfbilder von Menü und Hinweisen ohne Taskleiste (MM_POPUP_PNG=&lt;Ordner&gt;).</summary>
internal static class PopupPreview
{
    public static void Render(string dir, Icon icon)
    {
        Directory.CreateDirectory(dir);
        foreach (var (look, suffix) in new[] { (Look.Dark, "dunkel"), (Look.Light, "hell"), (Look.Warm, "warm") })
        {
            PopupTheme.Look = look;
            using (var m = new TrayMenu(
            [
                new TrayMenu.Entry("\uE8A7", "Öffnen", () => { }) { Bold = true },
                new TrayMenu.Entry("\uE790", "Spulen", () => { }),
                new TrayMenu.Entry("\uE8FD", "Warteschlange", () => { }),
                new TrayMenu.Entry("\uE749", "Drucker", () => { }),
                new TrayMenu.Entry("\uE90F", "Düsen", () => { }),
                new TrayMenu.Entry("\uE713", "Einstellungen", () => { }),
                new TrayMenu.Entry("\uE896", "Update installieren und neu starten", () => { }) { Accent = true, SeparatorBefore = true },
                new TrayMenu.Entry("\uE7E8", "Beenden", () => { }) { SeparatorBefore = true },
            ], icon.ToBitmap()))
            {
                m.SetStatus("H3C Werkstatt: druckt, 47 %, noch 3:22 h");
                m.Highlight(2);
                m.Size = m.Measure();
                Save(m, Path.Combine(dir, $"menue-{suffix}.png"));
            }
            int i = 0;
            foreach (var (title, text, kind, btn) in new[]
            {
                ("Druck fertig", "Drache v2 auf H3C Werkstatt", "ok", "Zu den Druckern"),
                ("Spule wird knapp", "Bambu Lab PLA Basic Schwarz (85 g)", "low", "Spulen ansehen"),
                ("Druck fehlgeschlagen", "Gridfinity Box 2x3 auf H3C Werkstatt", "error", "Zu den Druckern"),
                ("Wartung fällig", "Druckplatte reinigen (H3C Werkstatt)", "maint", "Zu den Druckern"),
            })
            {
                using var t = Toast.Create(title, text, kind, () => { }, btn);
                Save(t, Path.Combine(dir, $"hinweis-{++i}-{suffix}.png"));
            }
        }
    }

    private static void Save(Control c, string file)
    {
        using var bmp = new Bitmap(c.Width, c.Height);
        c.DrawToBitmap(bmp, new Rectangle(Point.Empty, c.Size));
        bmp.Save(file, System.Drawing.Imaging.ImageFormat.Png);
    }
}

/// <summary>Hinweis unten rechts über der Taskleiste: Symbol-Kachel, Titel, Text, Knopf. Nimmt nie den Fokus.</summary>
internal sealed class Toast : PopupBase
{
    private static readonly List<Toast> Open = [];
    private const int Seconds = 9;

    private readonly string _title, _text, _glyph;
    private readonly Color _tone;
    private readonly Action? _action;
    private readonly string _button;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 50 };
    private float _elapsed;
    private bool _hoverClose, _hoverButton, _mouseInside;
    private RectangleF _closeRect, _buttonRect;

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x08000000 | 0x8;   // WS_EX_NOACTIVATE, WS_EX_TOPMOST
            return cp;
        }
    }

    private Toast(string title, string text, string glyph, Color tone, Action? action, string button)
    {
        _title = title;
        _text = text;
        _glyph = glyph;
        _tone = tone;
        _action = action;
        _button = button;
        _timer.Tick += (_, _) =>
        {
            if (_mouseInside) return;
            _elapsed += _timer.Interval / 1000f;
            if (_elapsed >= Seconds) Close();
            else Invalidate(new Rectangle(0, Height - (int)(4 * S), Width, (int)(4 * S)));
        };
    }

    /// <summary>kind: ok | error | warn | info | update | maint | low</summary>
    public static void Show(string title, string text, string kind, Action? action, string button = "Öffnen")
    {
        // höchstens drei übereinander; der älteste geht
        while (Open.Count >= 3) Open[0].Close();
        var t = Create(title, text, kind, action, button);
        Open.Add(t);
        Restack();
        t.Show();
        t._timer.Start();
    }

    internal static Toast Create(string title, string text, string kind, Action? action, string button)
    {
        var (glyph, tone) = kind switch
        {
            "ok" => ("\uE73E", PopupTheme.Ok),
            "error" => ("\uE7BA", PopupTheme.Bad),
            "warn" or "low" => ("\uE7BA", PopupTheme.Warn),
            "update" => ("\uE896", PopupTheme.Accent),
            "maint" => ("\uE90F", PopupTheme.Accent),
            "dry" => ("\uEB42", PopupTheme.Accent),
            _ => ("\uE946", PopupTheme.Accent),
        };
        var t = new Toast(title, text, glyph, tone, action, button);
        t.Layout0();
        return t;
    }

    private void Layout0()
    {
        BackColor = PopupTheme.Back;
        var w = (int)(368 * S);
        using var f = UiFont(9.25f);
        var textW = w - (int)(64 * S) - (int)(40 * S);
        var size = TextRenderer.MeasureText(_text, f, new Size(textW, 1000), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
        var textH = Math.Min(size.Height, (int)(56 * S));
        var h = (int)(16 * S) + (int)(20 * S) + textH + (_action != null ? (int)(44 * S) : (int)(14 * S)) + (int)(4 * S);
        Size = new Size(w, Math.Max(h, (int)(80 * S)));
    }

    private static void Restack()
    {
        var area = Screen.PrimaryScreen!.WorkingArea;
        int y = area.Bottom - 12;
        for (int i = Open.Count - 1; i >= 0; i--)
        {
            var t = Open[i];
            y -= t.Height;
            t.Location = new Point(area.Right - t.Width - 12, y);
            y -= 10;
        }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _timer.Dispose();
        Open.Remove(this);
        Restack();
        base.OnFormClosed(e);
    }

    protected override void OnMouseEnter(EventArgs e) { _mouseInside = true; base.OnMouseEnter(e); }

    protected override void OnMouseLeave(EventArgs e)
    {
        _mouseInside = false;
        _hoverClose = _hoverButton = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        _mouseInside = true;
        bool c = _closeRect.Contains(e.Location), b = _buttonRect.Contains(e.Location);
        if (c != _hoverClose || b != _hoverButton) { _hoverClose = c; _hoverButton = b; Invalidate(); }
        Cursor = c || b || _action != null ? Cursors.Hand : Cursors.Default;
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        if (_closeRect.Contains(e.Location)) { Close(); return; }
        // Klick auf die Karte oder den Knopf öffnet
        if (_action != null) { Close(); _action(); }
    }

    protected override void OnPaint(PaintEventArgs pe)
    {
        var g = pe.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.Clear(PopupTheme.Back);

        // getönter Kopfstreifen links in der Farbe der Meldung
        using (var tint = new SolidBrush(PopupTheme.Mix(PopupTheme.Back, _tone, PopupTheme.Dark ? 0.10f : 0.07f)))
            g.FillRectangle(tint, 0, 0, 56 * S, Height);

        // Symbol-Kachel
        var tile = new RectangleF(12 * S, 16 * S, 34 * S, 34 * S);
        using (var tp = PopupTheme.Round(tile, 9 * S))
        using (var tb = new SolidBrush(PopupTheme.Mix(PopupTheme.Back, _tone, PopupTheme.Dark ? 0.24f : 0.16f)))
            g.FillPath(tb, tp);
        using (var gf = Glyphs(13f)) Glyph(g, _glyph, gf, PopupTheme.Readable(_tone), tile);

        float x = 64 * S;
        using (var tf = UiFont(10.25f, FontStyle.Bold))
            TextRenderer.DrawText(g, _title, tf, new Rectangle((int)x, (int)(14 * S), Width - (int)(x + 40 * S), (int)(22 * S)), PopupTheme.Text,
                TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        using (var bf = UiFont(9.25f))
            TextRenderer.DrawText(g, _text, bf, new Rectangle((int)x, (int)(37 * S), Width - (int)(x + 40 * S), (int)(56 * S)), PopupTheme.Muted,
                TextFormatFlags.NoPadding | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);

        // Schließen
        _closeRect = new RectangleF(Width - 34 * S, 10 * S, 24 * S, 24 * S);
        if (_hoverClose)
        {
            using var hp = PopupTheme.Round(_closeRect, 6 * S);
            using var hb = new SolidBrush(PopupTheme.Hover);
            g.FillPath(hb, hp);
        }
        using (var cf = Glyphs(8f)) Glyph(g, "\uE8BB", cf, _hoverClose ? PopupTheme.Text : PopupTheme.Muted, _closeRect);

        // Knopf rechts unten
        if (_action != null)
        {
            using var bf = UiFont(9f, FontStyle.Bold);
            var tw = TextRenderer.MeasureText(_button, bf).Width;
            _buttonRect = new RectangleF(Width - tw - 34 * S, Height - 40 * S, tw + 22 * S, 28 * S);
            using var bp = PopupTheme.Round(_buttonRect, 7 * S);
            var fill = _hoverButton ? PopupTheme.Mix(PopupTheme.Accent, Color.White, 0.12f) : PopupTheme.Accent;
            using var bb = new SolidBrush(fill);
            g.FillPath(bb, bp);
            TextRenderer.DrawText(g, _button, bf, Rectangle.Round(_buttonRect), PopupTheme.OnAccent,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
        else _buttonRect = RectangleF.Empty;

        // Restzeit als feiner Strich unten
        var left = 1 - Math.Clamp(_elapsed / Seconds, 0, 1);
        using var lb = new SolidBrush(PopupTheme.Mix(PopupTheme.Back, _tone, 0.7f));
        g.FillRectangle(lb, 0, Height - 3 * S, Width * left, 3 * S);
    }
}
