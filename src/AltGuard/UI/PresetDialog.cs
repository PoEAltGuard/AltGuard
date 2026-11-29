using AltGuard.Core.Config;

namespace AltGuard.UI;

internal sealed class PresetDialog : Form
{
    private readonly TextBox _name = new() { Dock = DockStyle.Fill };
    private readonly TextBox _regex = new() { Dock = DockStyle.Fill, Font = new Font("Consolas", 10f), Margin = new Padding(0, 3, 0, 3) };
    private readonly TextBox _notes = new() { Dock = DockStyle.Fill, Multiline = true, Height = 80, ScrollBars = ScrollBars.Vertical };
    private readonly Label _counter = new() { AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = Theme.Muted };

    public Preset Result { get; private set; }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        AltGuard.Native.NativeMethods.TryExcludeFromCapture(Handle);
    }

    public PresetDialog(Preset? existing)
    {
        Text = existing == null ? "Add preset" : "Edit preset";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(Theme.Px(560), Theme.Px(320));
        Result = existing ?? new Preset();
        _name.Text = Result.Name;
        _regex.Text = Result.Regex;
        _notes.Text = Result.Notes;

        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 5, Padding = new Padding(Theme.Px(16)) };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Theme.Px(72)));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        t.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.Px(36)));
        t.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.Px(36)));
        t.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.Px(26)));
        t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        t.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.Px(48)));
        t.Controls.Add(new Label { Text = "Name", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        t.Controls.Add(_name, 1, 0);
        t.Controls.Add(new Label { Text = "Regex", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
        t.Controls.Add(_regex, 1, 1);
        t.Controls.Add(_counter, 1, 2);
        t.Controls.Add(new Label { Text = "Notes", AutoSize = true, Anchor = AnchorStyles.Top | AnchorStyles.Left }, 0, 3);
        t.Controls.Add(_notes, 1, 3);

        var ok = new GoldButton { Text = "OK", DialogResult = DialogResult.OK, Primary = true, AutoSize = true };
        var cancel = new GoldButton { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(ok);
        t.Controls.Add(buttons, 1, 4);
        Controls.Add(t);
        AcceptButton = ok;
        CancelButton = cancel;

        Theme.Attach(this);
        _regex.TextChanged += (_, _) => UpdateCounter();
        UpdateCounter();
        ok.Click += (_, _) =>
        {
            Result = new Preset { Name = _name.Text.Trim(), Regex = _regex.Text, Notes = _notes.Text };
        };
    }

    private void UpdateCounter()
    {
        int n = _regex.Text.Length;
        _counter.Text = n + " / " + Preset.MaxRegexLength + (n > Preset.MaxRegexLength ? "  (too long for the stash search box)" : "");
        _counter.ForeColor = n > Preset.MaxRegexLength ? Theme.StateBlocked : Theme.Muted;
    }
}

/// <summary>Minimal single-line text prompt.</summary>
internal static class TextPrompt
{
    public static string? Show(IWin32Window owner, string title, string label, string initial)
    {
        using var f = new Form
        {
            Text = title,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent,
            MaximizeBox = false,
            MinimizeBox = false,
            ClientSize = new Size(Theme.Px(400), Theme.Px(130)),
        };
        var l = new Label { Text = label, Left = Theme.Px(16), Top = Theme.Px(14), AutoSize = true };
        var tb = new TextBox { Left = Theme.Px(16), Top = Theme.Px(40), Width = Theme.Px(368), Text = initial };
        var ok = new GoldButton { Text = "OK", Left = Theme.Px(214), Top = Theme.Px(82), Width = Theme.Px(80), Height = Theme.Px(32), Primary = true, DialogResult = DialogResult.OK };
        var cancel = new GoldButton { Text = "Cancel", Left = Theme.Px(304), Top = Theme.Px(82), Width = Theme.Px(80), Height = Theme.Px(32), DialogResult = DialogResult.Cancel };
        f.Controls.AddRange(new Control[] { l, tb, ok, cancel });
        f.AcceptButton = ok;
        f.CancelButton = cancel;
        Theme.Attach(f);
        return f.ShowDialog(owner) == DialogResult.OK && tb.Text.Trim().Length > 0 ? tb.Text.Trim() : null;
    }
}
