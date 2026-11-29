using System.Drawing.Drawing2D;
using AltGuard.Native;

namespace AltGuard.UI;

/// <summary>Flat dark button with a 1 px gold border. Optional filled "primary" look and optional toggle behaviour.</summary>
internal sealed class GoldButton : Button
{
    private bool _hover, _down, _primary, _toggle, _checked;

    public event EventHandler? CheckedChanged;

    public GoldButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat;
        UseVisualStyleBackColor = false;
        BackColor = Theme.RaisedBg;
        Cursor = Cursors.Hand;
        Margin = new Padding(Theme.Px(4));
        MinimumSize = new Size(Theme.Px(84), Theme.Px(30));
    }

    public bool Primary { get => _primary; set { _primary = value; Invalidate(); } }
    public bool Toggle { get => _toggle; set { _toggle = value; Invalidate(); } }

    public bool Checked
    {
        get => _checked;
        set
        {
            if (_checked == value) return;
            _checked = value;
            Invalidate();
            CheckedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        if (!AutoSize) return base.GetPreferredSize(proposedSize);
        var t = TextRenderer.MeasureText(Text, Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        return new Size(Math.Max(MinimumSize.Width, t.Width + Theme.Px(30)), Math.Max(MinimumSize.Height, t.Height + Theme.Px(14)));
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _down = true; Invalidate(); } base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

    protected override void OnClick(EventArgs e)
    {
        if (_toggle) Checked = !_checked;
        base.OnClick(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.WindowBg);
        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        Color border, fore;
        bool active = Enabled && (_hover || _down);
        if (!Enabled)
        {
            using var b = new SolidBrush(Theme.Mix(Theme.RaisedBg, Theme.PanelBg, 0.5));
            g.FillRectangle(b, r);
            border = Theme.Border;
            fore = Theme.Muted;
        }
        else if (_primary)
        {
            Color top = _down ? Color.FromArgb(0x3F, 0x31, 0x15) : _hover ? Color.FromArgb(0x74, 0x5C, 0x2A) : Color.FromArgb(0x5E, 0x49, 0x20);
            Color bot = _down ? Color.FromArgb(0x2C, 0x22, 0x0F) : _hover ? Color.FromArgb(0x4A, 0x3A, 0x1A) : Color.FromArgb(0x3A, 0x2D, 0x14);
            using var br = new LinearGradientBrush(new Rectangle(0, 0, Math.Max(1, Width), Math.Max(1, Height)), top, bot, LinearGradientMode.Vertical);
            g.FillRectangle(br, r);
            border = active ? Theme.GoldBright : Theme.Gold;
            fore = Color.FromArgb(0xF3, 0xE3, 0xB0);
        }
        else
        {
            Color fill = _down ? Theme.Mix(Theme.RaisedBg, Color.Black, 0.4)
                : _checked ? Color.FromArgb(0x42, 0x34, 0x16)
                : _hover ? Theme.Mix(Theme.RaisedBg, Theme.Gold, 0.14)
                : Theme.RaisedBg;
            using var b = new SolidBrush(fill);
            g.FillRectangle(b, r);
            border = active || _checked ? Theme.GoldBright : Theme.Gold;
            fore = active || _checked ? Theme.GoldBright : Theme.Text;
        }
        using (var pen = new Pen(border)) g.DrawRectangle(pen, r);
        TextRenderer.DrawText(g, Text, Font, new Rectangle(1, 1, Width - 2, Height - 2), fore,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        if (Focused && ShowFocusCues && Enabled)
        {
            using var dash = new Pen(Theme.Muted) { DashStyle = DashStyle.Dot };
            g.DrawRectangle(dash, 3, 3, Width - 7, Height - 7);
        }
    }
}

/// <summary>Check box with a dark box and a gold tick.</summary>
internal sealed class GoldCheck : CheckBox
{
    private bool _hover;

    public GoldCheck()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        AutoSize = true;
        Cursor = Cursors.Hand;
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        var t = TextRenderer.MeasureText(Text, Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        return new Size(Theme.Px(34) + t.Width + Padding.Horizontal, Math.Max(Theme.Px(22), t.Height + Theme.Px(4)) + Padding.Vertical);
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnCheckedChanged(EventArgs e) { Invalidate(); base.OnCheckedChanged(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.WindowBg);
        int box = Theme.Px(16);
        int top = Padding.Top + (Height - Padding.Vertical - box) / 2;
        var br = new Rectangle(Padding.Left, top, box - 1, box - 1);
        using (var fill = new SolidBrush(Enabled ? Theme.RaisedBg : Theme.PanelBg)) g.FillRectangle(fill, br);
        using (var pen = new Pen(!Enabled ? Theme.Border : _hover || Focused || Checked ? Theme.Gold : Theme.Border)) g.DrawRectangle(pen, br);
        if (Checked)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var tick = new Pen(Enabled ? Theme.GoldBright : Theme.Muted, Math.Max(2f, Theme.PxF(2f))) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            float x = br.X, y = br.Y, w = br.Width;
            g.DrawLines(tick, new[] { new PointF(x + w * 0.22f, y + w * 0.52f), new PointF(x + w * 0.43f, y + w * 0.74f), new PointF(x + w * 0.80f, y + w * 0.26f) });
            g.SmoothingMode = SmoothingMode.Default;
        }
        var tr = new Rectangle(Padding.Left + Theme.Px(26), 0, Width - Padding.Horizontal - Theme.Px(26), Height);
        TextRenderer.DrawText(g, Text, Font, tr, Enabled ? ForeColor : Theme.Muted,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
    }
}

/// <summary>Drop-down list painted entirely by us (the native one is white). Items are drawn by <see cref="Theme.DrawComboItem"/>.</summary>
internal sealed class DarkComboBox : ComboBox
{
    private bool _hover;

    public DarkComboBox()
    {
        DropDownStyle = ComboBoxStyle.DropDownList;
        DrawMode = DrawMode.OwnerDrawFixed;
        FlatStyle = FlatStyle.Flat;
        BackColor = Theme.RaisedBg;
        ForeColor = Theme.Text;
        ItemHeight = Theme.Px(20);
        DrawItem += Theme.DrawComboItem;
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    protected override void OnSelectedIndexChanged(EventArgs e) { Invalidate(); base.OnSelectedIndexChanged(e); }
    protected override void OnDropDownClosed(EventArgs e) { Invalidate(); base.OnDropDownClosed(e); }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == NativeMethods.WM_ERASEBKGND) { m.Result = (IntPtr)1; return; }
        if (m.Msg == NativeMethods.WM_PAINT && IsHandleCreated)
        {
            NativeMethods.BeginPaint(Handle, out var ps);
            try
            {
                using var g = Graphics.FromHdc(ps.hdc);
                PaintSelf(g);
            }
            finally
            {
                NativeMethods.EndPaint(Handle, ref ps);
            }
            m.Result = IntPtr.Zero;
            return;
        }
        base.WndProc(ref m);
    }

    private void PaintSelf(Graphics g)
    {
        var parentBg = Parent?.BackColor ?? Theme.WindowBg;
        g.Clear(parentBg);
        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var b = new SolidBrush(Enabled ? Theme.RaisedBg : Theme.PanelBg)) g.FillRectangle(b, r);
        bool hot = _hover || Focused || DroppedDown;
        using (var pen = new Pen(!Enabled ? Theme.Border : hot ? Theme.GoldBright : Theme.Gold)) g.DrawRectangle(pen, r);
        int arrowW = Theme.Px(24);
        var textRect = new Rectangle(Theme.Px(8), 1, Width - arrowW - Theme.Px(10), Height - 2);
        string text = SelectedItem == null ? "" : GetItemText(SelectedItem) ?? "";
        TextRenderer.DrawText(g, text, Font, textRect, Enabled ? Theme.Text : Theme.Muted,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        float cx = Width - arrowW / 2f - 1, cy = Height / 2f, s = Theme.PxF(4f);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var pen = new Pen(Enabled ? Theme.Gold : Theme.Muted, Math.Max(1.5f, Theme.PxF(1.5f))) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            g.DrawLines(pen, new[] { new PointF(cx - s, cy - s / 2), new PointF(cx, cy + s / 2), new PointF(cx + s, cy - s / 2) });
        g.SmoothingMode = SmoothingMode.Default;
    }
}

/// <summary>Details list view drawn in the dark palette (the native header and grid lines are white).</summary>
internal sealed class DarkListView : ListView
{
    public DarkListView()
    {
        OwnerDraw = true;
        DoubleBuffered = true;
        View = View.Details;
        FullRowSelect = true;
        HideSelection = false;
        MultiSelect = false;
        GridLines = false;
        BorderStyle = BorderStyle.FixedSingle;
        BackColor = Theme.RaisedBg;
        ForeColor = Theme.Text;
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        FillLastColumn();
    }

    /// <summary>Stretches the last column so no unpainted header area is left on the right.</summary>
    public void FillLastColumn()
    {
        if (Columns.Count == 0 || ClientSize.Width <= 0) return;
        int used = 0;
        for (int i = 0; i < Columns.Count - 1; i++) used += Columns[i].Width;
        int w = Math.Max(Theme.Px(80), ClientSize.Width - used);
        if (Columns[^1].Width != w) Columns[^1].Width = w;
    }

    protected override void OnDrawColumnHeader(DrawListViewColumnHeaderEventArgs e)
    {
        var g = e.Graphics;
        using (var b = new SolidBrush(Theme.PanelBg)) g.FillRectangle(b, e.Bounds);
        using (var pen = new Pen(Theme.Gold)) g.DrawLine(pen, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
        using (var pen = new Pen(Theme.Border)) g.DrawLine(pen, e.Bounds.Right - 1, e.Bounds.Top + 3, e.Bounds.Right - 1, e.Bounds.Bottom - 4);
        var tr = new Rectangle(e.Bounds.X + Theme.Px(8), e.Bounds.Y, e.Bounds.Width - Theme.Px(12), e.Bounds.Height);
        TextRenderer.DrawText(g, e.Header?.Text ?? "", Theme.BodyBold, tr, Theme.GoldBright,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    protected override void OnDrawItem(DrawListViewItemEventArgs e)
    {
        // Everything is painted per sub-item (Details view calls OnDrawSubItem for every column, including the first).
    }

    protected override void OnDrawSubItem(DrawListViewSubItemEventArgs e)
    {
        var g = e.Graphics;
        bool sel = e.Item != null && e.Item.Selected;
        using (var b = new SolidBrush(sel ? Theme.Mix(Theme.RaisedBg, Theme.Gold, 0.24) : Theme.RaisedBg)) g.FillRectangle(b, e.Bounds);
        using (var pen = new Pen(Theme.Border)) g.DrawLine(pen, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
        Color fore = e.Item?.ForeColor ?? Theme.Text;
        if (sel && fore == Theme.Text) fore = Theme.GoldBright;
        var tr = new Rectangle(e.Bounds.X + Theme.Px(8), e.Bounds.Y, e.Bounds.Width - Theme.Px(12), e.Bounds.Height);
        TextRenderer.DrawText(g, e.SubItem?.Text ?? "", Font, tr, fore,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}

/// <summary>Panel with a gold 1 px top rule and a small letter-spaced heading. Child controls go into <see cref="Body"/>.</summary>
internal sealed class SectionPanel : Panel
{
    public FlowLayoutPanel Body { get; } = new()
    {
        Dock = DockStyle.Top,
        FlowDirection = FlowDirection.TopDown,
        WrapContents = false,
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
    };

    private readonly string _title;
    private readonly Font _font = Theme.Heading(10f, FontStyle.Bold);

    public SectionPanel(string title)
    {
        _title = title.ToUpperInvariant();
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Dock = DockStyle.Top;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(0, Theme.Px(30), 0, Theme.Px(12));
        Controls.Add(Body);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        using (var pen = new Pen(Theme.Gold)) g.DrawLine(pen, 0, 0, Width, 0);
        Theme.DrawSpaced(g, _title, _font, Theme.GoldBright, 0, Theme.PxF(8), Theme.PxF(1.6f));
    }
}

/// <summary>Owner-drawn tab strip with dark pages; replaces TabControl (which shows white borders).</summary>
internal sealed class NavTabs : Panel
{
    private sealed record Tab(string Title, Control Page);

    private readonly List<Tab> _tabs = new();
    private readonly List<Rectangle> _bounds = new();
    private int _sel = -1, _hover = -1;
    private readonly Font _font = Theme.Heading(11f);
    private readonly Font _fontSel = Theme.Heading(11f, FontStyle.Bold);

    public event EventHandler? SelectedChanged;

    private static int StripH => Theme.Px(40);

    public NavTabs()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = true;
        BackColor = Theme.WindowBg;
        Padding = new Padding(1, StripH, 1, 1);
    }

    public Control? Selected => _sel >= 0 ? _tabs[_sel].Page : null;

    public void Add(string title, Control page)
    {
        page.Dock = DockStyle.Fill;
        page.BackColor = Theme.PanelBg;
        page.Visible = false;
        _tabs.Add(new Tab(title, page));
        Controls.Add(page);
        if (_sel < 0) Select(0);
        else Invalidate();
    }

    public void Select(int index)
    {
        if (index < 0 || index >= _tabs.Count || index == _sel) return;
        _sel = index;
        for (int i = 0; i < _tabs.Count; i++) _tabs[i].Page.Visible = i == index;
        Invalidate();
        SelectedChanged?.Invoke(this, EventArgs.Empty);
    }

    public int SelectedIndex => _sel;

    private void ComputeTabs()
    {
        _bounds.Clear();
        int x = 0;
        for (int i = 0; i < _tabs.Count; i++)
        {
            var f = i == _sel ? _fontSel : _font;
            int w = TextRenderer.MeasureText(_tabs[i].Title, f, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width + Theme.Px(36);
            _bounds.Add(new Rectangle(x, Theme.Px(4), w, StripH - Theme.Px(4)));
            x += w;
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        ComputeTabs();
        int stripBottom = StripH - 1;
        using (var pen = new Pen(Theme.Border))
        {
            g.DrawLine(pen, 0, stripBottom, Width, stripBottom);
            g.DrawRectangle(pen, 0, stripBottom, Width - 1, Height - stripBottom - 1);
        }
        for (int i = 0; i < _tabs.Count; i++)
        {
            var b = _bounds[i];
            bool sel = i == _sel;
            if (sel)
            {
                using (var fill = new SolidBrush(Theme.PanelBg)) g.FillRectangle(fill, b.X, b.Y, b.Width, b.Height + 1);
                using (var pen = new Pen(Theme.Border))
                {
                    g.DrawLine(pen, b.X, b.Y, b.X, stripBottom);
                    g.DrawLine(pen, b.Right, b.Y, b.Right, stripBottom);
                }
                using (var gold = new Pen(Theme.Gold, Theme.PxF(2f))) g.DrawLine(gold, b.X, b.Y + 1, b.Right, b.Y + 1);
            }
            Color fore = sel ? Theme.GoldBright : i == _hover ? Theme.Text : Theme.Muted;
            TextRenderer.DrawText(g, _tabs[i].Title, sel ? _fontSel : _font, b, fore,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            if (sel && Focused && ShowFocusCues)
            {
                using var dash = new Pen(Theme.Muted) { DashStyle = DashStyle.Dot };
                g.DrawRectangle(dash, b.X + 4, b.Y + 5, b.Width - 9, b.Height - 9);
            }
        }
    }

    private int HitTest(Point p)
    {
        ComputeTabs();
        for (int i = 0; i < _bounds.Count; i++) if (_bounds[i].Contains(p)) return i;
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int h = HitTest(e.Location);
        if (h != _hover) { _hover = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        if (_hover != -1) { _hover = -1; Invalidate(); }
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        int h = HitTest(e.Location);
        if (h >= 0) { Focus(); Select(h); }
        base.OnMouseDown(e);
    }

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Left or Keys.Right || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Right) Select(Math.Min(_tabs.Count - 1, _sel + 1));
        else if (e.KeyCode == Keys.Left) Select(Math.Max(0, _sel - 1));
        base.OnKeyDown(e);
    }

    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _font.Dispose(); _fontSel.Dispose(); }
        base.Dispose(disposing);
    }
}

/// <summary>Application title strip with a gold divider and a small diamond ornament (drawn with GDI+, no images).</summary>
internal sealed class HeaderBar : Control
{
    private readonly Font _title = Theme.Heading(20f, FontStyle.Bold);

    public string Subtitle { get; set; } = "click guard";

    public HeaderBar()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Dock = DockStyle.Top;
        Height = Theme.Px(62);
        BackColor = Theme.WindowBg;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        const string name = "AltGuard";
        TextRenderer.DrawText(g, name, _title, new Point(0, Theme.Px(2)), Theme.GoldBright, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        var sz = TextRenderer.MeasureText(name, _title, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        Theme.DrawSpaced(g, Subtitle.ToUpperInvariant(), Theme.Small, Theme.Muted, sz.Width + Theme.PxF(14), Theme.PxF(15), Theme.PxF(2f));

        float y = Height - Theme.PxF(10);
        float cx = Width / 2f;
        float gap = Theme.PxF(30);
        using (var br = new LinearGradientBrush(new RectangleF(0, 0, Math.Max(1, Width), 1), Theme.Border, Theme.Border, 0f))
        {
            br.InterpolationColors = new ColorBlend(3)
            {
                Colors = new[] { Theme.Border, Theme.Gold, Theme.Border },
                Positions = new[] { 0f, 0.5f, 1f },
            };
            using var pen = new Pen(br, 1f);
            g.DrawLine(pen, 0, y, cx - gap, y);
            g.DrawLine(pen, cx + gap, y, Width, y);
        }
        using (var big = Theme.Diamond(cx, y, Theme.PxF(5f)))
        using (var fill = new SolidBrush(Theme.GoldBright)) g.FillPath(fill, big);
        foreach (float dx in new[] { -Theme.PxF(15), Theme.PxF(15) })
        {
            using var small = Theme.Diamond(cx + dx, y, Theme.PxF(2.5f));
            using var fill = new SolidBrush(Theme.Gold);
            g.FillPath(fill, small);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _title.Dispose();
        base.Dispose(disposing);
    }
}

/// <summary>Large gate-state card: coloured dot, state word, one-line reason, last click timing, counters, optional lock countdown.</summary>
internal sealed class StatusCard : Control
{
    private Color _color = Theme.Muted;
    private bool _ring;
    private string _word = "", _reason = "", _timing = "", _counters = "", _alert = "";
    private double _fraction = double.NaN;
    private readonly Font _wordFont = Theme.Heading(21f, FontStyle.Bold);
    private readonly Font _reasonFont = new("Segoe UI", 10f);

    public StatusCard()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Dock = DockStyle.Top;
        Height = Theme.Px(104);
        BackColor = Theme.PanelBg;
    }

    /// <summary>Updates the card; repaints only when something changed. <paramref name="lockFraction"/> is NaN or the remaining share (0-1) of the match lock.</summary>
    public void Set(Color color, bool ring, string word, string reason, string timing, string counters, string alert, double lockFraction)
    {
        bool fracChanged = double.IsNaN(lockFraction) != double.IsNaN(_fraction)
            || (!double.IsNaN(lockFraction) && Math.Abs(lockFraction - _fraction) > 0.004);
        if (color == _color && ring == _ring && word == _word && reason == _reason && timing == _timing && counters == _counters && alert == _alert && !fracChanged) return;
        _color = color; _ring = ring; _word = word; _reason = reason; _timing = timing; _counters = counters; _alert = alert; _fraction = lockFraction;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var pen = new Pen(Theme.Border)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        using (var pen = new Pen(Theme.Gold)) g.DrawLine(pen, 0, 0, Theme.Px(56), 0);

        int pad = Theme.Px(20);
        float d = Theme.PxF(22);
        float cy = Theme.PxF(34);
        var dot = new RectangleF(pad, cy - d / 2, d, d);
        using (var halo = new SolidBrush(Color.FromArgb(46, _color))) g.FillEllipse(halo, dot.X - Theme.PxF(6), dot.Y - Theme.PxF(6), d + Theme.PxF(12), d + Theme.PxF(12));
        if (_ring)
        {
            using var pen = new Pen(_color, Theme.PxF(2.5f));
            g.DrawEllipse(pen, dot.X + 1, dot.Y + 1, d - 2, d - 2);
        }
        else
        {
            using var fill = new SolidBrush(_color);
            g.FillEllipse(fill, dot);
        }
        g.SmoothingMode = SmoothingMode.Default;

        int right = Width - pad;
        int rightW = Theme.Px(250);
        int textX = pad + (int)d + Theme.Px(18);
        int leftW = Math.Max(Theme.Px(100), Width - rightW - textX - pad);

        var flags = TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
        TextRenderer.DrawText(g, _word, _wordFont, new Rectangle(textX, Theme.Px(12), leftW, Theme.Px(34)), _color, flags | TextFormatFlags.VerticalCenter);
        TextRenderer.DrawText(g, _reason, _reasonFont, new Rectangle(textX, Theme.Px(52), leftW, Theme.Px(20)), Theme.Text, flags | TextFormatFlags.VerticalCenter);

        if (!double.IsNaN(_fraction))
        {
            var track = new Rectangle(textX, Theme.Px(82), Math.Min(leftW, Theme.Px(260)), Theme.Px(5));
            using (var tb = new SolidBrush(Theme.Border)) g.FillRectangle(tb, track);
            int w = (int)Math.Round(track.Width * Math.Clamp(_fraction, 0, 1));
            if (w > 0) using (var fb = new SolidBrush(Theme.StateMatch)) g.FillRectangle(fb, track.X, track.Y, w, track.Height);
        }

        var rf = TextFormatFlags.Right | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter;
        TextRenderer.DrawText(g, _timing, Theme.BodyBold, new Rectangle(right - rightW, Theme.Px(14), rightW, Theme.Px(22)), Theme.GoldBright, rf);
        TextRenderer.DrawText(g, _counters, Theme.Small, new Rectangle(right - rightW, Theme.Px(40), rightW, Theme.Px(20)), Theme.Muted, rf);
        if (_alert.Length > 0)
            TextRenderer.DrawText(g, _alert, Theme.Small, new Rectangle(right - rightW, Theme.Px(62), rightW, Theme.Px(20)), Theme.StateBlocked, rf);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _wordFont.Dispose(); _reasonFont.Dispose(); }
        base.Dispose(disposing);
    }
}

/// <summary>Horizontal slider in the dark/gold palette (the native TrackBar is light). Integer values from Minimum to Maximum in steps of one.</summary>
internal sealed class GoldSlider : Control
{
    private int _min, _max = 10, _value;
    private bool _drag, _hover;

    public event EventHandler? ValueChanged;

    public GoldSlider()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = true;
        Cursor = Cursors.Hand;
        Size = new Size(Theme.Px(220), Theme.Px(28));
        Margin = new Padding(0, Theme.Px(2), Theme.Px(10), Theme.Px(2));
    }

    public int Minimum { get => _min; set { _min = value; Value = _value; Invalidate(); } }
    public int Maximum { get => _max; set { _max = Math.Max(value, _min + 1); Value = _value; Invalidate(); } }

    public int Value
    {
        get => _value;
        set
        {
            int v = Math.Clamp(value, _min, _max);
            if (v == _value) return;
            _value = v;
            Invalidate();
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private Rectangle Track => new(Theme.Px(8), Height / 2 - Theme.Px(2), Math.Max(1, Width - Theme.Px(16)), Theme.Px(4));

    private void SetFromX(int x)
    {
        var t = Track;
        double f = Math.Clamp((x - t.X) / (double)t.Width, 0, 1);
        Value = _min + (int)Math.Round(f * (_max - _min));
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && Enabled) { Focus(); _drag = true; Capture = true; SetFromX(e.X); }
        base.OnMouseDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_drag) SetFromX(e.X);
        base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        _drag = false;
        Capture = false;
        base.OnMouseUp(e);
    }

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Left or Keys.Right or Keys.Home or Keys.End || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        switch (e.KeyCode)
        {
            case Keys.Left: Value = _value - 1; break;
            case Keys.Right: Value = _value + 1; break;
            case Keys.Home: Value = _min; break;
            case Keys.End: Value = _max; break;
        }
        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.PanelBg);
        var t = Track;
        using (var b = new SolidBrush(Enabled ? Theme.RaisedBg : Theme.PanelBg)) g.FillRectangle(b, t);
        using (var pen = new Pen(Theme.Border)) g.DrawRectangle(pen, t.X, t.Y, t.Width - 1, t.Height - 1);
        double f = (_value - _min) / (double)Math.Max(1, _max - _min);
        int fillW = (int)Math.Round(t.Width * f);
        if (fillW > 0) using (var b = new SolidBrush(Enabled ? Theme.Gold : Theme.Muted)) g.FillRectangle(b, t.X, t.Y, fillW, t.Height);
        float cx = t.X + (float)(t.Width * f), cy = Height / 2f, r = Theme.PxF(7);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var dia = Theme.Diamond(cx, cy, r))
        {
            using (var fill = new SolidBrush(!Enabled ? Theme.Muted : _hover || _drag || Focused ? Theme.GoldBright : Theme.Gold)) g.FillPath(fill, dia);
            using var pen = new Pen(Theme.WindowBg);
            g.DrawPath(pen, dia);
        }
        g.SmoothingMode = SmoothingMode.Default;
    }
}
