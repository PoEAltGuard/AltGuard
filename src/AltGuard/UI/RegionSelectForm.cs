using AltGuard.Core.Config;

namespace AltGuard.UI;

/// <summary>Full virtual-screen form showing a frozen screenshot; the user drags a rectangle. Esc cancels.</summary>
internal sealed class RegionSelectForm : Form
{
    private readonly Bitmap _shot;
    private readonly Rectangle _virtualScreen;
    private Point _start;
    private Point _current;
    private bool _dragging;
    private bool _hasRect;

    public RectI Result { get; private set; }

    public RegionSelectForm(Bitmap screenshot, Rectangle virtualScreen, string title)
    {
        _shot = screenshot;
        _virtualScreen = virtualScreen;
        Text = title;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        ShowInTaskbar = false;
        DoubleBuffered = true;
        Cursor = Cursors.Cross;
        KeyPreview = true;
        Bounds = virtualScreen;
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Bounds = _virtualScreen;
        Activate();
    }

    private Rectangle Selection()
    {
        int x = Math.Min(_start.X, _current.X), y = Math.Min(_start.Y, _current.Y);
        return new Rectangle(x, y, Math.Abs(_current.X - _start.X), Math.Abs(_current.Y - _start.Y));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.DrawImage(_shot, 0, 0, _shot.Width, _shot.Height);
        using (var dim = new SolidBrush(Color.FromArgb(110, Theme.WindowBg)))
            g.FillRectangle(dim, ClientRectangle);
        if (_hasRect)
        {
            var r = Selection();
            if (r.Width > 0 && r.Height > 0)
            {
                g.DrawImage(_shot, r, r, GraphicsUnit.Pixel);
                using var pen = new Pen(Theme.Gold, 1);
                g.DrawRectangle(pen, r);
                string txt = r.Width + " x " + r.Height;
                using var bg = new SolidBrush(Color.FromArgb(230, Theme.PanelBg));
                var sz = TextRenderer.MeasureText(g, txt, Theme.Body, Size.Empty, TextFormatFlags.NoPadding);
                int bw = sz.Width + Theme.Px(12), bh = sz.Height + Theme.Px(6);
                int ty = r.Y > bh + 4 ? r.Y - bh - 2 : r.Bottom + 2;
                g.FillRectangle(bg, r.X, ty, bw, bh);
                using (var bp = new Pen(Theme.Border)) g.DrawRectangle(bp, r.X, ty, bw - 1, bh - 1);
                TextRenderer.DrawText(g, txt, Theme.Body, new Rectangle(r.X, ty, bw, bh), Theme.GoldBright, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }
        const string hint = "Drag to select a region. Enter or release to confirm, Esc to cancel.";
        var hs = TextRenderer.MeasureText(g, hint, Theme.Body, Size.Empty, TextFormatFlags.NoPadding);
        var hr = new Rectangle(Theme.Px(16), Theme.Px(16), hs.Width + Theme.Px(28), hs.Height + Theme.Px(18));
        using (var hb = new SolidBrush(Color.FromArgb(235, Theme.PanelBg))) g.FillRectangle(hb, hr);
        using (var hp = new Pen(Theme.Gold)) g.DrawRectangle(hp, hr.X, hr.Y, hr.Width - 1, hr.Height - 1);
        TextRenderer.DrawText(g, hint, Theme.Body, hr, Theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        _start = _current = e.Location;
        _dragging = true;
        _hasRect = true;
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (!_dragging) return;
        _current = e.Location;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (!_dragging || e.Button != MouseButtons.Left) return;
        _dragging = false;
        _current = e.Location;
        Confirm();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape)
        {
            DialogResult = DialogResult.Cancel;
            Close();
        }
        else if (e.KeyCode == Keys.Enter && _hasRect)
        {
            Confirm();
        }
        base.OnKeyDown(e);
    }

    private void Confirm()
    {
        var r = Selection();
        if (r.Width < 2 || r.Height < 2) return;
        Result = new RectI(_virtualScreen.X + r.X, _virtualScreen.Y + r.Y, r.Width, r.Height);
        DialogResult = DialogResult.OK;
        Close();
    }
}
