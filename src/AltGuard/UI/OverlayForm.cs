using System.Drawing.Drawing2D;
using AltGuard.Core.Config;
using AltGuard.Core.Gate;
using AltGuard.Core.Overlay;
using AltGuard.Native;

namespace AltGuard.UI;

/// <summary>
/// Small click-through, non-activating status badge styled like a stash cell (near-black panel, dark-bronze border, small-caps serif
/// text, state diamond). It is as wide as the guarded slot (64-140 px) and about 20 px tall at 96 DPI. It is excluded from screen
/// capture when Windows allows it and, independently, is always placed outside the (inflated) slot and tooltip capture regions.
/// </summary>
internal sealed class OverlayForm : Form
{
    private const int BadgeH = 20, MinBadgeW = 64, MaxBadgeW = 140, DefaultBadgeW = 96;
    private static readonly Color BadgeBg = Color.FromArgb(0x0C, 0x0B, 0x09);
    private static readonly Color BadgeBorder = Color.FromArgb(0x5C, 0x4A, 0x2A);
    private readonly Surface _surface = new();
    private int _badgeW = DefaultBadgeW;
    private string _lastText = "";
    private Color _lastColor = Color.Empty;
    private Color _lastBorder = Color.Empty;
    private bool _lastRing;
    private bool _instructionMode;
    private static readonly Font InstructionFont = new("Segoe UI", 11f, FontStyle.Regular);
    private const int InstructionWidth = 380;
    private const int InstructionPad = 12;

    /// <summary>Result of SetWindowDisplayAffinity(WDA_EXCLUDEFROMCAPTURE) for this window; null until the handle exists.</summary>
    public bool? CaptureExcluded { get; private set; }

    public OverlayForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Opacity = 0.92;
        Size = BadgeSize();
        BackColor = BadgeBorder; // the 1 px border
        Padding = new Padding(1);
        _surface.Dock = DockStyle.Fill;
        Controls.Add(_surface);
    }

    private Size BadgeSize()
    {
        double k = Math.Max(96, DeviceDpi) / 96.0;
        return new Size(_badgeW, (int)Math.Round(BadgeH * k));
    }

    protected override bool ShowWithoutActivation => true;

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        CaptureExcluded = NativeMethods.TryExcludeFromCapture(Handle);
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= NativeMethods.WS_EX_LAYERED | NativeMethods.WS_EX_TRANSPARENT | NativeMethods.WS_EX_TOOLWINDOW
                          | NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOPMOST;
            return cp;
        }
    }

    private static RectI? ToRect(Rectangle? r) => r is Rectangle q && q.Width > 0 && q.Height > 0 ? new RectI(q.X, q.Y, q.Width, q.Height) : null;

    private static RectI ToRect(Rectangle r) => new(r.X, r.Y, r.Width, r.Height);

    /// <summary>
    /// Multi-line instruction panel (setup wizard and notices). With a known slot (<paramref name="anchorSlot"/>) it is placed like the
    /// badge; before that it sits up-left of the cursor. It never intersects the known slot or tooltip regions; when nothing fits it is hidden.
    /// </summary>
    public void ShowInstruction(string text, Rectangle? anchorSlot, Rectangle? knownSlot, Rectangle? knownTooltip, Point cursor, OverlayPosition position)
    {
        if (!_instructionMode || text != _lastText)
        {
            _instructionMode = true;
            _lastText = text;
            _lastColor = Color.Empty;
            _lastBorder = Color.Empty;
            BackColor = Theme.Gold;
            Padding = new Padding(1);
            _surface.SetInstruction(text, InstructionFont, InstructionPad);
            var measured = TextRenderer.MeasureText(text, InstructionFont,
                new Size(InstructionWidth - 2 * InstructionPad, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
            Size = new Size(InstructionWidth, measured.Height + 2 * InstructionPad + 8);
        }
        var screen = ToRect((anchorSlot ?? knownSlot) is Rectangle sr ? Screen.FromRectangle(sr).WorkingArea : Screen.FromPoint(cursor).WorkingArea);
        var spot = OverlayPlacement.PlaceInstruction(position, Width, Height, ToRect(knownSlot), ToRect(knownTooltip),
            (cursor.X, cursor.Y), anchorSlot != null, screen);
        if (spot is not RectI p)
        {
            if (Visible) Hide();
            return;
        }
        if (Location.X != p.X || Location.Y != p.Y) Location = new Point(p.X, p.Y);
        if (!Visible) Show();
    }

    private void LeaveInstructionMode()
    {
        if (!_instructionMode) return;
        _instructionMode = false;
        _lastText = "";
        _lastColor = Color.Empty;
        _lastBorder = Color.Empty;
        Size = BadgeSize();
        _surface.SetBadge("", Theme.Gold, false, double.NaN, BadgeBorder);
    }

    /// <summary>Updates the compact badge. Hides it when disarmed, switched off, or when no spot outside the capture regions fits.</summary>
    /// <param name="idle">The gate is in Arming and the slot reads Unknown (nothing hovered / unreadable): shown as IDLE.</param>
    /// <param name="fault">Reason of the fault when <paramref name="state"/> is Fault (Unreadable shows IDLE, the others BLOCKED).</param>
    /// <param name="lockFraction">Remaining share (0-1) of the timed match lock, or NaN when there is no countdown.</param>
    public void UpdateState(GateState state, bool idle, FaultReason fault, Rectangle? slot, Rectangle? tooltip, OverlayPosition position, bool visible, double lockFraction = double.NaN)
    {
        LeaveInstructionMode();
        // Paused: the stash is closed, so a badge here would float over the game world.
        if (!visible || state == GateState.Disarmed || state == GateState.Paused)
        {
            if (Visible) Hide();
            return;
        }
        Color color;
        Color border = BadgeBorder;
        bool ring = false;
        string shown;
        switch (state)
        {
            case GateState.Open: color = Theme.StateOpen; shown = "OPEN"; break;
            case GateState.Locked: color = Theme.GoldBright; border = Theme.GoldBright; shown = "MATCH"; break;
            case GateState.Released: color = Theme.Gold; ring = true; shown = "MATCH"; break;
            case GateState.Fault when fault == FaultReason.Unreadable: color = Theme.Muted; shown = "IDLE"; break;
            case GateState.Fault: color = Theme.StateBlocked; shown = "BLOCKED"; break;
            case GateState.Arming when idle: color = Theme.Muted; shown = "IDLE"; break;
            default: color = Theme.StateWait; shown = "WAIT"; break;
        }
        if (state != GateState.Locked) lockFraction = double.NaN;
        int slotW = slot is Rectangle sw && sw.Width > 0 ? Math.Clamp(sw.Width, MinBadgeW, MaxBadgeW) : DefaultBadgeW;
        if (shown != _lastText || color != _lastColor || border != _lastBorder || ring != _lastRing || slotW != _badgeW)
        {
            _lastText = shown;
            _lastColor = color;
            _lastBorder = border;
            _lastRing = ring;
            _badgeW = slotW;
            Size = BadgeSize();
            BackColor = border;
            Padding = new Padding(1);
        }
        _surface.SetBadge(shown, color, ring, lockFraction, border);
        var area = slot is Rectangle s ? Screen.FromRectangle(s).WorkingArea : Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1080);
        var spot = OverlayPlacement.Place(position, Width, Height, ToRect(slot), ToRect(tooltip), ToRect(area), centerBelow: true);
        if (spot is not RectI p)
        {
            if (Visible) Hide();
            return;
        }
        if (Location.X != p.X || Location.Y != p.Y) Location = new Point(p.X, p.Y);
        if (!Visible) Show();
    }

    /// <summary>Paints the badge (state diamond, uppercase serif word, optional countdown bar) or the instruction text on the dark panel.</summary>
    private sealed class Surface : Control
    {
        private static readonly string BadgeFamily = PickFamily("Fontin SmallCaps", "Palatino Linotype", "Georgia");
        private static readonly Font[] BadgeFonts = new[] { 12f, 11f, 10f, 9f }
            .Select(px => new Font(BadgeFamily, Theme.PxF(px), FontStyle.Bold, GraphicsUnit.Pixel)).ToArray();
        private string _text = "";
        private Color _color = Theme.Gold;
        private bool _ring;
        private double _fraction = double.NaN;
        private bool _instruction;
        private Font _font = BadgeFonts[0];
        private Color _border = BadgeBorder;
        private int _pad;

        public Surface()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = BadgeBg;
        }

        private static string PickFamily(params string[] names)
        {
            var installed = new HashSet<string>(FontFamily.Families.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
            foreach (var n in names) if (installed.Contains(n)) return n;
            return "Georgia";
        }

        public void SetInstruction(string text, Font font, int pad)
        {
            _instruction = true;
            _text = text;
            _font = font;
            _pad = pad;
            Invalidate();
        }

        public void SetBadge(string text, Color color, bool ring, double fraction, Color border)
        {
            bool fracChanged = double.IsNaN(fraction) != double.IsNaN(_fraction) || (!double.IsNaN(fraction) && Math.Abs(fraction - _fraction) > 0.01);
            if (!_instruction && text == _text && color == _color && ring == _ring && border == _border && !fracChanged) return;
            _instruction = false;
            _text = text;
            _color = color;
            _border = border;
            _ring = ring;
            _fraction = fraction;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            if (_instruction)
            {
                g.Clear(Theme.PanelBg);
                TextRenderer.DrawText(g, _text, _font, new Rectangle(_pad, _pad, Width - 2 * _pad, Height - 2 * _pad), Theme.Text,
                    TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.Left | TextFormatFlags.Top);
                return;
            }
            g.Clear(BadgeBg);
            string word = _text.ToUpperInvariant();
            var flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
            float d = Theme.PxF(7);
            float gap = Theme.PxF(5);
            Font font = BadgeFonts[^1];
            Size tsz = Size.Empty;
            foreach (var f in BadgeFonts)
            {
                font = f;
                tsz = TextRenderer.MeasureText(word, f, new Size(int.MaxValue, int.MaxValue), flags);
                if (d + gap + tsz.Width <= Width - Theme.PxF(6)) break;
            }
            float total = d + gap + tsz.Width;
            float x = (Width - total) / 2f;
            float barH = double.IsNaN(_fraction) ? 0 : Math.Max(2, Theme.PxF(2));
            float cy = (Height - barH) / 2f;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var dia = Theme.Diamond(x + d / 2f, cy, d / 2f + 0.5f))
            {
                if (_ring)
                {
                    using var pen = new Pen(_color, Math.Max(1.2f, Theme.PxF(1.3f)));
                    g.DrawPath(pen, dia);
                }
                else
                {
                    using var b = new SolidBrush(_color);
                    g.FillPath(b, dia);
                }
            }
            g.SmoothingMode = SmoothingMode.Default;
            TextRenderer.DrawText(g, word, font, new Rectangle((int)Math.Round(x + d + gap), (int)Math.Round(cy - tsz.Height / 2f), tsz.Width + 2, tsz.Height), _color,
                flags | TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            if (barH > 0)
            {
                float trackY = Height - barH;
                using (var tb = new SolidBrush(Theme.Border)) g.FillRectangle(tb, 0, trackY, Width, barH);
                using var fb = new SolidBrush(Theme.GoldBright);
                g.FillRectangle(fb, 0, trackY, (float)(Width * Math.Clamp(_fraction, 0, 1)), barH);
            }
        }
    }
}
