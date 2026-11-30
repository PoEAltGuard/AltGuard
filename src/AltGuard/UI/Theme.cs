using System.Drawing.Drawing2D;
using AltGuard.Core.Gate;
using AltGuard.Native;

namespace AltGuard.UI;

/// <summary>
/// Central look of AltGuard: an original dark and gold palette (no game assets, logos or fonts). Tokens, fonts, drawing helpers and
/// <see cref="Apply"/>, which styles a control tree and every control added to it later.
/// </summary>
internal static class Theme
{
    // Surfaces
    public static readonly Color WindowBg = Color.FromArgb(0x0E, 0x0C, 0x0A);
    public static readonly Color PanelBg = Color.FromArgb(0x17, 0x13, 0x0F);
    public static readonly Color RaisedBg = Color.FromArgb(0x21, 0x1B, 0x15);
    public static readonly Color Border = Color.FromArgb(0x3A, 0x2F, 0x22);
    // Accents and text
    public static readonly Color Gold = Color.FromArgb(0xC8, 0xA7, 0x5D);
    public static readonly Color GoldBright = Color.FromArgb(0xE2, 0xC6, 0x7E);
    public static readonly Color Text = Color.FromArgb(0xCF, 0xC6, 0xB4);
    public static readonly Color Muted = Color.FromArgb(0x8C, 0x82, 0x70);
    // States
    public static readonly Color StateOpen = Color.FromArgb(0x6F, 0xB3, 0x6F);
    public static readonly Color StateWait = Color.FromArgb(0xD2, 0xA6, 0x46);
    public static readonly Color StateMatch = Color.FromArgb(0xD2, 0x61, 0x2C);
    public static readonly Color StateBlocked = Color.FromArgb(0xC0, 0x50, 0x3A);
    public static readonly Color StateInfo = Color.FromArgb(0x7F, 0xA7, 0xC9);

    private static readonly string HeadingFamily = PickFamily("Palatino Linotype", "Georgia", "Segoe UI");
    private static readonly int Dpi = NativeMethods.SystemDpi();

    /// <summary>Body font (Segoe UI 9.5 pt).</summary>
    public static Font Body { get; } = new("Segoe UI", 9.5f);
    public static Font BodyBold { get; } = new("Segoe UI", 9.5f, FontStyle.Bold);
    public static Font Small { get; } = new("Segoe UI", 8.5f);

    public static Font Heading(float points, FontStyle style = FontStyle.Regular) => new(HeadingFamily, points, style);

    private static string PickFamily(params string[] names)
    {
        var installed = new HashSet<string>(FontFamily.Families.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
        foreach (var n in names) if (installed.Contains(n)) return n;
        return "Segoe UI";
    }

    /// <summary>Scales a 96-dpi pixel value to the system DPI.</summary>
    public static int Px(int n) => (int)Math.Round(n * Dpi / 96.0);

    public static float PxF(float n) => n * Dpi / 96f;

    public static Color Mix(Color a, Color b, double t)
        => Color.FromArgb(
            (int)Math.Round(a.R + (b.R - a.R) * t),
            (int)Math.Round(a.G + (b.G - a.G) * t),
            (int)Math.Round(a.B + (b.B - a.B) * t));

    public static Color StateColor(GateState s) => s switch
    {
        GateState.Disarmed or GateState.Paused => Muted,
        GateState.Open => StateOpen,
        GateState.Arming or GateState.Waiting or GateState.Settling or GateState.ClickPending => StateWait,
        GateState.Locked => StateMatch,
        GateState.Released => Gold,
        _ => StateBlocked,
    };

    /// <summary>Draws uppercase-style letter-spaced text with GDI+ (used for small section headings).</summary>
    public static void DrawSpaced(Graphics g, string text, Font font, Color color, float x, float y, float spacing)
    {
        using var brush = new SolidBrush(color);
        using var fmt = (StringFormat)StringFormat.GenericTypographic.Clone();
        fmt.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
        var prev = g.TextRenderingHint;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        foreach (char ch in text)
        {
            string s = ch.ToString();
            g.DrawString(s, font, brush, x, y, fmt);
            x += g.MeasureString(s, font, PointF.Empty, fmt).Width + spacing;
        }
        g.TextRenderingHint = prev;
    }

    public static float MeasureSpaced(Graphics g, string text, Font font, float spacing)
    {
        using var fmt = (StringFormat)StringFormat.GenericTypographic.Clone();
        fmt.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
        float w = 0;
        foreach (char ch in text) w += g.MeasureString(ch.ToString(), font, PointF.Empty, fmt).Width + spacing;
        return w;
    }

    public static GraphicsPath Diamond(float cx, float cy, float r)
    {
        var p = new GraphicsPath();
        p.AddPolygon(new[] { new PointF(cx, cy - r), new PointF(cx + r, cy), new PointF(cx, cy + r), new PointF(cx - r, cy) });
        return p;
    }

    // ------------------------------------------------------------------ applying the theme

    /// <summary>Themes a top-level window: colours, fonts, dark title bar, and every control (now and added later).</summary>
    public static void Attach(Form f)
    {
        f.BackColor = WindowBg;
        f.ForeColor = Text;
        f.Font = Body;
        f.HandleCreated += (_, _) => NativeMethods.StyleOwnWindowChrome(f.Handle, Bgr(WindowBg), Bgr(GoldBright), Bgr(Border));
        Apply(f);
    }

    private static int Bgr(Color c) => c.B << 16 | c.G << 8 | c.R;

    public static void Apply(Control c)
    {
        Style(c);
        foreach (Control child in c.Controls) Apply(child);
        c.ControlAdded -= OnControlAdded;
        c.ControlAdded += OnControlAdded;
    }

    private static void OnControlAdded(object? sender, ControlEventArgs e)
    {
        if (e.Control != null) Apply(e.Control);
    }

    private static void Style(Control c)
    {
        switch (c)
        {
            case GoldButton or GoldCheck or DarkComboBox or DarkListView or NavTabs or SectionPanel or HeaderBar or StatusCard:
                break;
            case Button b:
                b.UseVisualStyleBackColor = false;
                b.FlatStyle = FlatStyle.Flat;
                b.BackColor = RaisedBg;
                b.ForeColor = Text;
                b.FlatAppearance.BorderColor = Gold;
                b.FlatAppearance.MouseOverBackColor = Mix(RaisedBg, Gold, 0.15);
                b.FlatAppearance.MouseDownBackColor = Mix(RaisedBg, Color.Black, 0.35);
                break;
            case TextBox tb:
                tb.BorderStyle = BorderStyle.FixedSingle;
                tb.BackColor = RaisedBg;
                tb.ForeColor = Text;
                break;
            case NumericUpDown nud:
                nud.BorderStyle = BorderStyle.FixedSingle;
                nud.BackColor = RaisedBg;
                nud.ForeColor = Text;
                break;
            case ListBox lb:
                lb.BorderStyle = BorderStyle.FixedSingle;
                lb.BackColor = RaisedBg;
                lb.ForeColor = Text;
                break;
            case ListView lv:
                lv.BorderStyle = BorderStyle.FixedSingle;
                lv.BackColor = RaisedBg;
                lv.ForeColor = Text;
                break;
            case ComboBox cb:
                StyleCombo(cb);
                break;
            case PropertyGrid pg:
                StyleGrid(pg);
                break;
            case CheckBox or RadioButton:
                ((ButtonBase)c).FlatStyle = FlatStyle.Flat;
                break;
        }
        if (NeedsDarkScrollbars(c)) HookDarkScrollbars(c);
    }

    private static void StyleCombo(ComboBox cb)
    {
        cb.FlatStyle = FlatStyle.Flat;
        cb.BackColor = RaisedBg;
        cb.ForeColor = Text;
        cb.DrawMode = DrawMode.OwnerDrawFixed;
        cb.ItemHeight = Px(20);
        cb.DrawItem -= DrawComboItem;
        cb.DrawItem += DrawComboItem;
    }

    internal static void DrawComboItem(object? sender, DrawItemEventArgs e)
    {
        if (sender is not ComboBox cb || e.Index < 0) return;
        bool sel = (e.State & DrawItemState.Selected) != 0;
        using (var bg = new SolidBrush(sel ? Mix(RaisedBg, Gold, 0.28) : RaisedBg)) e.Graphics.FillRectangle(bg, e.Bounds);
        string text = cb.GetItemText(cb.Items[e.Index]) ?? "";
        var r = new Rectangle(e.Bounds.X + Px(6), e.Bounds.Y, e.Bounds.Width - Px(8), e.Bounds.Height);
        TextRenderer.DrawText(e.Graphics, text, cb.Font, r, sel ? GoldBright : Text,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    private static void StyleGrid(PropertyGrid pg)
    {
        pg.BackColor = PanelBg;
        pg.ViewBackColor = RaisedBg;
        pg.ViewForeColor = Text;
        pg.LineColor = Border;
        pg.CategoryForeColor = GoldBright;
        pg.CategorySplitterColor = Border;
        pg.HelpBackColor = PanelBg;
        pg.HelpForeColor = Muted;
        pg.HelpBorderColor = Border;
        pg.ViewBorderColor = Border;
        pg.CommandsBackColor = PanelBg;
        pg.CommandsForeColor = Text;
        pg.CommandsBorderColor = Border;
        pg.DisabledItemForeColor = Muted;
        pg.SelectedItemWithFocusBackColor = Mix(RaisedBg, Gold, 0.35);
        pg.SelectedItemWithFocusForeColor = Color.FromArgb(0xF3, 0xE3, 0xB0);
        pg.ToolbarVisible = false;
    }

    private static bool NeedsDarkScrollbars(Control c)
        => c is ListBox or ListView or TextBoxBase or PropertyGrid
           || c is ScrollableControl { AutoScroll: true }
           || c.Parent is PropertyGrid;

    private static void HookDarkScrollbars(Control c)
    {
        if (c.IsHandleCreated) NativeMethods.UseDarkScrollbars(c.Handle);
        c.HandleCreated -= OnDarkHandle;
        c.HandleCreated += OnDarkHandle;
    }

    private static void OnDarkHandle(object? sender, EventArgs e)
    {
        if (sender is Control c) NativeMethods.UseDarkScrollbars(c.Handle);
    }
}
