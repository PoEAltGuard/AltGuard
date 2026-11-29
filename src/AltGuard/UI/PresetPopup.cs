using System.Runtime.InteropServices;
using AltGuard.Core.Config;
using AltGuard.Core.Overlay;
using AltGuard.Native;

namespace AltGuard.UI;

/// <summary>Clipboard access with a few retries (another program may hold the clipboard for a moment). Only called from a user click.</summary>
internal static class ClipboardUtil
{
    public static bool TrySetText(string text, out string error)
    {
        error = "";
        if (string.IsNullOrEmpty(text))
        {
            error = "the preset has no regex";
            return false;
        }
        for (int attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                Clipboard.SetText(text);
                return true;
            }
            catch (ExternalException ex)
            {
                error = ex.Message;
                Thread.Sleep(40);
            }
        }
        return false;
    }
}

/// <summary>
/// Compact list of the presets next to the cursor. It never takes focus (WS_EX_NOACTIVATE, MA_NOACTIVATE, shown without activation),
/// so the game keeps the foreground; one left click on a row raises <see cref="PresetChosen"/>. All presets are shown at once in as
/// many columns as needed (no scrolling, so no mouse wheel is required). It stays clear of the slot and tooltip regions and is hidden from
/// screen capture when Windows allows it. It closes after the cursor stayed away from it for a moment.
/// </summary>
internal sealed class PresetPopup : Form
{
    private const int OutsideMarginPx = 40;
    private const double OutsideCloseMs = 400;
    private const double FirstEntryGraceMs = 3000;
    private const int MaxRowsPerColumn = 12;

    private static readonly Color PanelColor = Color.FromArgb(0x0C, 0x0B, 0x09);
    private static readonly Color BorderColor = Color.FromArgb(0x5C, 0x4A, 0x2A);

    private sealed record Item(string Name, string Regex, bool TooLong, Preset? Preset);

    private readonly List<Item> _items = new();
    private readonly Surface _surface;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 50 };
    private readonly int _rows;
    private readonly int _cols;
    private readonly int _colW;
    private readonly int _rowH;
    private readonly int _headerH;
    private readonly int _pad;
    private double _shownAt;
    private double _outsideSince = double.NaN;
    private bool _everInside;

    public event Action<Preset>? PresetChosen;

    /// <param name="presets">All presets, in list order.</param>
    /// <param name="workingArea">Working area of the screen the popup is shown on (limits its size).</param>
    public PresetPopup(IReadOnlyList<Preset> presets, RectI workingArea)
    {
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = BorderColor;
        Padding = new Padding(1);
        _pad = Theme.Px(6);
        _rowH = Theme.Px(40);
        _headerH = Theme.Px(28);
        bool empty = presets.Count == 0;
        _colW = Theme.Px(empty ? 330 : 270);

        int maxRowsFit = Math.Max(1, (workingArea.H - _headerH - 2 * _pad - 2) / _rowH);
        int maxCols = Math.Max(1, (workingArea.W - 2 * _pad - 2) / _colW);
        int n = Math.Max(1, presets.Count);
        int rpc = Math.Min(n, Math.Min(MaxRowsPerColumn, maxRowsFit));
        int cols = (n + rpc - 1) / rpc;
        if (cols > maxCols)
        {
            rpc = Math.Min(maxRowsFit, (n + maxCols - 1) / maxCols);
            cols = (n + rpc - 1) / rpc;
        }
        int capacity = rpc * Math.Min(cols, maxCols);
        _rows = rpc;
        _cols = Math.Min(cols, maxCols);

        if (empty)
        {
            _items.Add(new Item("No presets – add them in the Presets tab", "", false, null));
        }
        else
        {
            int shown = presets.Count > capacity ? capacity - 1 : presets.Count;
            for (int i = 0; i < shown; i++)
            {
                var p = presets[i];
                _items.Add(new Item(string.IsNullOrWhiteSpace(p.Name) ? "(unnamed)" : p.Name, p.Regex.Replace('\n', ' ').Replace('\r', ' '), p.TooLong, p));
            }
            if (shown < presets.Count) _items.Add(new Item("+" + (presets.Count - shown) + " more – see the Presets tab", "", false, null));
        }

        _surface = new Surface(this) { Dock = DockStyle.Fill };
        Controls.Add(_surface);
        int usedRows = _cols == 1 ? Math.Min(_rows, _items.Count) : _rows;
        Size = new Size(_cols * _colW + 2 * _pad + 2, _headerH + usedRows * _rowH + _pad + 2);
        _timer.Tick += (_, _) => PollCursor();
        FormClosed += (_, _) =>
        {
            _timer.Stop();
            _timer.Dispose();
        };
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_TOPMOST;
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        NativeMethods.TryExcludeFromCapture(Handle);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == NativeMethods.WM_MOUSEACTIVATE)
        {
            m.Result = new IntPtr(NativeMethods.MA_NOACTIVATE);
            return;
        }
        base.WndProc(ref m);
    }

    /// <summary>
    /// Places the popup (near the cursor, never within 8 px of the slot or tooltip regions) and shows it without activating it.
    /// Returns false when no free spot exists; nothing is shown then.
    /// </summary>
    public bool ShowNear(Point cursor, RectI? slot, RectI? tooltip, RectI screen)
    {
        var spot = OverlayPlacement.PlacePopup(Width, Height, (cursor.X, cursor.Y), slot, tooltip, screen);
        if (spot is not RectI p) return false;
        Bounds = new Rectangle(p.X, p.Y, p.W, p.H);
        _shownAt = Clock.NowMs();
        Show();
        _timer.Start();
        return true;
    }

    private void PollCursor()
    {
        NativeMethods.GetCursorPos(out var pt);
        var zone = Rectangle.Inflate(Bounds, OutsideMarginPx, OutsideMarginPx);
        double now = Clock.NowMs();
        if (zone.Contains(pt.X, pt.Y))
        {
            _everInside = true;
            _outsideSince = double.NaN;
            return;
        }
        // Until the cursor has been near the popup once (it may have been placed away from the cursor), allow a grace period.
        if (!_everInside && now - _shownAt < FirstEntryGraceMs) return;
        if (double.IsNaN(_outsideSince)) _outsideSince = now;
        else if (now - _outsideSince >= OutsideCloseMs) Close();
    }

    private void Choose(Item item)
    {
        if (item.Preset == null) return;
        PresetChosen?.Invoke(item.Preset);
    }

    private int HitTest(int x, int y)
    {
        int col = (x - _pad) / _colW;
        int row = (y - _headerH) / _rowH;
        if (x < _pad || y < _headerH || col < 0 || col >= _cols || row < 0 || row >= _rows) return -1;
        int idx = col * _rows + row;
        return idx < _items.Count ? idx : -1;
    }

    private sealed class Surface : Control
    {
        private static readonly string SerifFamily = PickFamily("Fontin SmallCaps", "Palatino Linotype", "Georgia");
        private readonly PresetPopup _owner;
        private readonly Font _headFont = new(SerifFamily, Theme.PxF(11f), FontStyle.Bold, GraphicsUnit.Pixel);
        private readonly Font _nameFont = new("Segoe UI", Theme.PxF(13f), FontStyle.Regular, GraphicsUnit.Pixel);
        private readonly Font _regexFont = new("Consolas", Theme.PxF(11f), FontStyle.Regular, GraphicsUnit.Pixel);
        private int _hover = -1;
        private int _down = -1;

        public Surface(PresetPopup owner)
        {
            _owner = owner;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = PanelColor;
        }

        private static string PickFamily(params string[] names)
        {
            var installed = new HashSet<string>(FontFamily.Families.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
            foreach (var n in names) if (installed.Contains(n)) return n;
            return "Georgia";
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NativeMethods.WM_MOUSEACTIVATE)
            {
                m.Result = new IntPtr(NativeMethods.MA_NOACTIVATE);
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            SetHover(_owner.HitTest(e.X, e.Y));
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            SetHover(-1);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            _down = e.Button == MouseButtons.Left ? _owner.HitTest(e.X, e.Y) : -1;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            int down = _down;
            _down = -1;
            if (e.Button != MouseButtons.Left || down < 0) return;
            if (_owner.HitTest(e.X, e.Y) == down) _owner.Choose(_owner._items[down]);
        }

        private void SetHover(int idx)
        {
            if (idx >= 0 && _owner._items[idx].Preset == null) idx = -1;
            if (idx == _hover) return;
            _hover = idx;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(PanelColor);
            int pad = _owner._pad, colW = _owner._colW, rowH = _owner._rowH, headH = _owner._headerH;
            Theme.DrawSpaced(g, "PRESETS", _headFont, Theme.Gold, pad + Theme.PxF(4), Theme.PxF(6), Theme.PxF(2f));
            using (var pen = new Pen(BorderColor)) g.DrawLine(pen, pad, headH - Theme.Px(3), Width - pad, headH - Theme.Px(3));
            const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.Left | TextFormatFlags.VerticalCenter;
            for (int i = 0; i < _owner._items.Count; i++)
            {
                var it = _owner._items[i];
                int col = i / _owner._rows, row = i % _owner._rows;
                var cell = new Rectangle(pad + col * colW, headH + row * rowH, colW, rowH);
                if (col > 0 && row == 0)
                {
                    using var sep = new Pen(Theme.Border);
                    g.DrawLine(sep, cell.X - 1, headH, cell.X - 1, headH + _owner._rows * rowH);
                }
                bool hover = i == _hover;
                if (hover)
                {
                    using var hb = new SolidBrush(Theme.Mix(PanelColor, Theme.Gold, 0.26));
                    g.FillRectangle(hb, cell.X + 1, cell.Y + 1, cell.Width - 2, cell.Height - 2);
                }
                int tx = cell.X + Theme.Px(10), tw = cell.Width - Theme.Px(20);
                if (it.Preset == null)
                {
                    TextRenderer.DrawText(g, it.Name, _nameFont, new Rectangle(tx, cell.Y, tw, cell.Height), Theme.Muted, flags);
                    continue;
                }
                int half = cell.Height / 2;
                TextRenderer.DrawText(g, it.Name, _nameFont, new Rectangle(tx, cell.Y + Theme.Px(2), tw, half), hover ? Theme.GoldBright : Theme.Text, flags);
                TextRenderer.DrawText(g, it.Regex, _regexFont, new Rectangle(tx, cell.Y + half - Theme.Px(2), tw, half - Theme.Px(2)),
                    it.TooLong ? Theme.StateBlocked : Theme.Muted, flags);
            }
        }
    }
}
