using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using AltGuard.Capture;
using AltGuard.Core.Calibration;
using AltGuard.Core.Config;
using AltGuard.Core.Gate;
using AltGuard.Core.Imaging;
using AltGuard.Core.Logging;
using AltGuard.Engine;
using AltGuard.Input;
using AltGuard.Native;

namespace AltGuard.UI;

internal sealed class MainForm : Form
{
    private readonly AppConfig _cfg;
    private readonly string _cfgPath;
    private readonly string _logPath;
    private readonly GuardEngine _engine;
    private readonly MouseHook _hook;
    private readonly HotkeyManager _hotkeys = new();
    private readonly OverlayForm _overlay = new();
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 33 };

    // top
    private readonly HeaderBar _header = new();
    private readonly StatusCard _card = new();
    private readonly GoldButton _btnArm = new() { Text = "Arm", Primary = true, MinimumSize = new Size(Theme.Px(150), Theme.Px(34)) };
    private readonly GoldButton _btnUnlock = new() { Text = "Unlock", MinimumSize = new Size(Theme.Px(120), Theme.Px(34)), AutoSize = true };
    private readonly DarkComboBox _cmbProfile = new() { Width = Theme.Px(220) };
    private readonly Panel _actionBar = new() { Dock = DockStyle.Top, Height = Theme.Px(48) };
    private readonly NavTabs _tabs = new() { Dock = DockStyle.Fill };
    private readonly Panel _tabPresets = new() { Padding = new Padding(Theme.Px(12)) };
    private readonly Panel _tabCalib = new() { Padding = new Padding(Theme.Px(12), Theme.Px(4), Theme.Px(12), Theme.Px(12)), AutoScroll = true };
    private readonly Panel _tabSettings = new() { Padding = new Padding(Theme.Px(12)) };
    private readonly Panel _tabLog = new() { Padding = new Padding(Theme.Px(12)) };
    private volatile string _lastTiming = "";

    // setup wizard
    private readonly GoldButton _btnSetup = new() { Primary = true, Font = Theme.Heading(11f, FontStyle.Bold), MinimumSize = new Size(Theme.Px(250), Theme.Px(40)) };
    private readonly Label _lblSetup = new() { AutoSize = true, Font = new Font("Segoe UI", 10.5f), Anchor = AnchorStyles.Left, Margin = new Padding(Theme.Px(14), 0, 0, 0) };
    private readonly Label _lblWelcome = new() { Dock = DockStyle.Top, Height = Theme.Px(66), Padding = new Padding(Theme.Px(16), Theme.Px(8), Theme.Px(12), Theme.Px(8)), BackColor = Theme.PanelBg, ForeColor = Theme.Text, TextAlign = ContentAlignment.MiddleLeft };
    private readonly TableLayoutPanel _setupRow = new() { Dock = DockStyle.Top, Height = Theme.Px(52), ColumnCount = 2, RowCount = 1 };
    private SetupWizard? _wizard;
    private string _overlayMsg = "";
    private double _overlayUntil;
    private double _doneUntil;

    // presets
    private readonly DarkListView _list = new() { Dock = DockStyle.Fill };
    private readonly Label _lblPresetStatus = new() { Dock = DockStyle.Bottom, Height = Theme.Px(28), TextAlign = ContentAlignment.MiddleLeft, ForeColor = Theme.Muted };

    // calibration
    private readonly ZoomBox _slotBox = new() { Width = Theme.Px(200), Height = Theme.Px(200) };
    private readonly ZoomBox _tipBox = new() { Width = Theme.Px(360), Height = Theme.Px(200) };
    private readonly Label _lblReading = new() { AutoSize = true };
    private readonly Label _lblDist = new() { AutoSize = true };
    private readonly Label _lblSep = new() { AutoSize = true, MaximumSize = new Size(Theme.Px(820), 0) };
    private readonly Label _lblEnv = new() { AutoSize = true, MaximumSize = new Size(Theme.Px(820), 0) };
    private readonly Label _lblStab = new() { AutoSize = true };
    private readonly GoldCheck _chkShowMask = new() { Text = "Show mask" };
    private readonly Label _lblChange = new() { AutoSize = true };
    private readonly Label _lblRects = new() { AutoSize = true, MaximumSize = new Size(Theme.Px(820), 0) };
    private readonly GoldButton _btnSlotRegion = new() { Text = "Select slot region", AutoSize = true };
    private readonly GoldButton _btnTipRegion = new() { Text = "Select tooltip region", AutoSize = true };
    private readonly GoldButton _btnAnchorSet = new() { Text = "Set window anchorâ¦", AutoSize = true };
    private readonly GoldButton _btnAnchorClear = new() { Text = "Clear", AutoSize = true };
    private readonly Label _lblAnchor = new() { AutoSize = true, Anchor = AnchorStyles.Left, Text = "Window anchor: not set" };
    private readonly GoldButton _btnSampleLit = new() { Text = "Sample LIT", AutoSize = true };
    private readonly GoldButton _btnSampleDim = new() { Text = "Sample DIM", AutoSize = true };
    private readonly GoldButton _chkMeasure = new() { Text = "Measure flash", Toggle = true, AutoSize = true };
    private readonly ListBox _lstFlash = new() { Width = Theme.Px(120), Height = Theme.Px(110) };
    private readonly Label _lblSuggest = new() { AutoSize = true, Text = "Suggested hold: -" };
    private readonly GoldButton _btnApplySuggest = new() { Text = "Apply suggestion", AutoSize = true, Enabled = false };
    private bool _calibBusy;
    private readonly GoldButton _btnRecord = new() { Text = "Record next 5 clicks", AutoSize = true, MinimumSize = new Size(Theme.Px(170), Theme.Px(30)) };
    private readonly GoldButton _btnOpenDebug = new() { Text = "Open debug folder", AutoSize = true };
    private readonly Label _lblRecord = new() { AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = Theme.Muted };
    private readonly Label _lblLag = new() { AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly GoldButton _btnResetLag = new() { Text = "Reset learned lag", AutoSize = true };
    private readonly ToolTip _tips = new() { ShowAlways = true };
    private bool _captureExclusionLogged;

    // settings
    private readonly PropertyGrid _grid = new() { Dock = DockStyle.Fill };
    private Settings _editSettings;
    private readonly GoldCheck _chkAdvanced = new() { Text = "Show advanced settings" };
    private readonly GoldSlider _sldPause = new() { Minimum = 0, Maximum = 30 };
    private readonly Label _lblPause = new() { AutoSize = true, Anchor = AnchorStyles.Left, MinimumSize = new Size(Theme.Px(100), 0) };
    private readonly DarkComboBox _cmbUnlockBtn = new() { Width = Theme.Px(240) };
    private readonly GoldCheck _chkGameOnly = new() { Text = "Guard only while Path of Exile is the active window" };
    private readonly GoldCheck _chkSound = new() { Text = "Play a sound when an item matches" };
    private readonly Label _lblSoundFile = new() { AutoSize = false, Width = Theme.Px(230), Height = Theme.Px(28), TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, Anchor = AnchorStyles.Left };
    private readonly GoldSlider _sldVolume = new() { Minimum = 0, Maximum = 100 };
    private readonly Label _lblVolume = new() { AutoSize = true, Anchor = AnchorStyles.Left, MinimumSize = new Size(Theme.Px(100), 0) };
    private readonly GoldCheck _chkCloseTray = new() { Text = "Close button hides AltGuard to the tray" };
    private readonly GoldCheck _chkStartMin = new() { Text = "Start hidden in the tray" };
    private readonly GoldCheck _chkArmLaunch = new() { Text = "Arm on launch (when the profile is set up)" };
    private bool _syncingQuick;
    private readonly MatchSound _sound;
    private double _lastForegroundRefresh;
    private RectI? _hookSlot;

    // log
    private readonly TextBox _logBox = new() { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, Font = new Font("Consolas", 9f) };
    private double _lastLogRefresh;
    private LogEntry? _lastLogEntry;
    private int _lastLogCount;

    // tray, preset popup, setup check
    private TrayController? _tray;
    private PresetPopup? _popup;
    private bool _exiting;
    private bool _startupHandled;
    private string _screenMsg = "";
    private string _cardNotice = "";
    private double _cardNoticeUntil;
    private double _idleSince = double.NaN;
    private bool _idleHinted;
    private const double IdleHintMs = 8000;
    private EventHandler? _displayHandler;

    private GateState _shownState = (GateState)(-1);
    private string _shownText = "";
    private string _hotkeyError = "";
    private bool _closing;
    private readonly bool _screenshotMode;

    public MainForm(AppConfig cfg, string cfgPath, string logPath, GuardEngine engine, MouseHook hook, string? startTab = null)
    {
        _cfg = cfg;
        _cfgPath = cfgPath;
        _logPath = logPath;
        _engine = engine;
        _hook = hook;
        _editSettings = cfg.Settings.Clone();
        _screenshotMode = !string.IsNullOrEmpty(startTab);

        Text = "AltGuard";
        ClientSize = new Size(Theme.Px(980), Theme.Px(790));
        MinimumSize = new Size(Theme.Px(900), Theme.Px(700));
        StartPosition = FormStartPosition.CenterScreen;
        Padding = new Padding(Theme.Px(20), Theme.Px(8), Theme.Px(20), Theme.Px(20));
        RestoreWindowBounds();

        BuildTop();
        BuildPresetsTab();
        BuildCalibTab();
        BuildSettingsTab();
        BuildLogTab();
        _tabs.Add("Presets", _tabPresets);
        _tabs.Add("Advanced calibration", _tabCalib);
        _tabs.Add("Settings", _tabSettings);
        _tabs.Add("Log", _tabLog);
        Controls.Add(_tabs);
        PlaceTopControls();
        Controls.SetChildIndex(_tabs, 0);
        Theme.Attach(this);
        SelectStartTab(startTab);

        _sound = new MatchSound(msg => _engine.Log.Add(Clock.NowMs(), _engine.Gate.State.ToString(), "", 0, 0, msg));
        _hook.Foreground.Start();
        _hotkeys.Bind(HotkeyManager.IdArm, ToggleArm);
        _hotkeys.Bind(HotkeyManager.IdUnlock, OnUnlock);
        _hotkeys.Bind(HotkeyManager.IdCalibrate, OnSetupHotkey);
        _hotkeys.Bind(HotkeyManager.IdPresets, TogglePresets);
        _tray = new TrayController(ShowFromTray, ToggleArm, ShowPresets, ExitFromTray, () => _engine.Gate.State != GateState.Disarmed);
        _engine.HighlightLagLearned += OnHighlightLagLearned;
        _engine.Gate.ClickResolved += t =>
            _lastTiming = t.Outcome == "open" && !double.IsNaN(t.OpenMs)
                ? "open +" + Math.Round(t.OpenMs).ToString("F0", CultureInfo.InvariantCulture) + " ms"
                : t.Outcome;
        _hotkeys.Bind(HotkeyManager.IdOverlay, () =>
        {
            _cfg.Settings.ShowOverlay = !_cfg.Settings.ShowOverlay;
            _editSettings.ShowOverlay = _cfg.Settings.ShowOverlay;
            _grid.Refresh();
            SaveConfig();
        });

        EnsureProfile();
        EnsureTooltipBands();
        RefreshProfileCombo();
        RefreshPresetList();
        CheckScreen(false);
        PushAll();
        _displayHandler = (_, _) =>
        {
            try { BeginInvoke(new Action(OnDisplayChanged)); }
            catch (InvalidOperationException) { /* window already gone */ }
        };
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += _displayHandler;
        // LockedEntered is raised once per entry into Locked, on the UI thread (never from the engine or hook thread).
        _engine.LockedEntered += () =>
        {
            var ss = _cfg.Settings;
            if (ss.MatchSoundEnabled) _sound.Play(ss.MatchSoundFile, ss.MatchSoundVolume);
        };
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
        if (_cfg.Settings.ArmOnLaunch && !_screenshotMode && CurrentProfile.IsCalibrated()) TryArm();
    }

    // ------------------------------------------------------------------ construction

    private static Panel Gap(int px) => new() { Dock = DockStyle.Top, Height = Theme.Px(px) };

    private static GoldButton Btn(string text, EventHandler click)
    {
        var b = new GoldButton { Text = text, AutoSize = true };
        b.Click += click;
        return b;
    }

    private static Label Hint(string text) => new()
    {
        AutoSize = true,
        Text = text,
        ForeColor = Theme.Muted,
        MaximumSize = new Size(Theme.Px(820), 0),
        Margin = new Padding(0, 0, 0, Theme.Px(8)),
    };

    private static FlowLayoutPanel Row(params Control[] items)
    {
        var r = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
            Margin = new Padding(0, 0, 0, Theme.Px(6)),
        };
        r.Controls.AddRange(items);
        return r;
    }

    private static Control Line(Label l)
    {
        l.Margin = new Padding(0, 0, 0, Theme.Px(3));
        return l;
    }

    private void BuildTop()
    {
        var profLabel = new Label { Text = "PROFILE", AutoSize = true, ForeColor = Theme.Muted, Font = Theme.Small, Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, Theme.Px(8), 0) };
        _btnArm.Margin = new Padding(0, Theme.Px(4), Theme.Px(8), Theme.Px(4));
        _btnUnlock.Margin = new Padding(0, Theme.Px(4), Theme.Px(24), Theme.Px(4));
        _cmbProfile.Anchor = AnchorStyles.Left;
        var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        flow.Controls.Add(_btnArm);
        flow.Controls.Add(_btnUnlock);
        flow.Controls.Add(profLabel);
        flow.Controls.Add(_cmbProfile);
        _actionBar.Controls.Add(flow);

        _lblWelcome.Text = "Welcome! Run Path of Exile in windowed or borderless windowed mode and open your stash. "
            + "Then press the setup hotkey in the game (or click Start setup) and follow the instructions shown on the overlay next to your cursor.";
        _lblWelcome.Paint += (_, e) =>
        {
            using var b = new SolidBrush(Theme.Gold);
            e.Graphics.FillRectangle(b, 0, 0, Theme.Px(3), _lblWelcome.Height);
        };

        _setupRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _setupRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _setupRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _btnSetup.Anchor = AnchorStyles.Left;
        _btnSetup.Margin = new Padding(0);
        _setupRow.Controls.Add(_btnSetup, 0, 0);
        _setupRow.Controls.Add(_lblSetup, 1, 0);
        _btnSetup.Click += (_, _) => StartWizard();

        _btnArm.Click += (_, _) => ToggleArm();
        _btnUnlock.Click += (_, _) => OnUnlock();
        _cmbProfile.SelectedIndexChanged += (_, _) =>
        {
            if (_cmbProfile.SelectedItem is string name && name != _cfg.Settings.ActiveProfile)
            {
                _cfg.Settings.ActiveProfile = name;
                _editSettings.ActiveProfile = name;
                _grid.Refresh();
                PushAll();
                SaveConfig();
            }
        };
    }

    /// <summary>Adds the fixed top area (docked Top; the last control added is the topmost).</summary>
    private void PlaceTopControls()
    {
        foreach (var c in new Control[] { Gap(12), _lblWelcome, _setupRow, Gap(8), _actionBar, Gap(10), _card, _header })
            Controls.Add(c);
    }

    private void SelectStartTab(string? name)
    {
        if (string.IsNullOrEmpty(name)) return;
        switch (name.ToLowerInvariant())
        {
            case "calibration": _tabs.Select(1); break;
            case "settings": _tabs.Select(2); break;
            case "log": _tabs.Select(3); break;
            default: _tabs.Select(0); break;
        }
    }

    private void BuildPresetsTab()
    {
        _list.Columns.Add("Name", Theme.Px(170));
        _list.Columns.Add("Regex", Theme.Px(380));
        _list.Columns.Add("Chars", Theme.Px(70));
        _list.Columns.Add("Notes", Theme.Px(240));
        var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Theme.Px(48), Padding = new Padding(0, Theme.Px(8), 0, 0), WrapContents = false };
        void B(string text, EventHandler h) => bar.Controls.Add(Btn(text, h));
        B("Add", (_, _) => EditPreset(null));
        B("Edit", (_, _) => EditPreset(SelectedPreset()));
        B("Delete", (_, _) => DeletePreset());
        B("Duplicate", (_, _) => DuplicatePreset());
        B("Copy", (_, _) => CopyPreset(SelectedPreset()));
        B("Import", (_, _) => ImportPresets());
        B("Export", (_, _) => ExportPresets());
        _list.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left && _list.GetItemAt(e.X, e.Y)?.Tag is Preset hit) CopyPreset(hit);
        };
        _list.DoubleClick += (_, _) => EditPreset(SelectedPreset());
        _lblPresetStatus.Text = "Click a preset to copy its regex; double-click (or Edit) to change it.";
        _tabPresets.Controls.Add(_list);
        _tabPresets.Controls.Add(_lblPresetStatus);
        _tabPresets.Controls.Add(bar);
        _list.BringToFront();
    }

    private void BuildCalibTab()
    {
        var sections = new List<SectionPanel>();
        void Section(string title, params Control[] items)
        {
            var s = new SectionPanel(title);
            s.Body.Controls.AddRange(items);
            sections.Add(s);
        }

        var profRow = Row();
        profRow.Controls.Add(Btn("Add", (_, _) => ProfileAdd()));
        profRow.Controls.Add(Btn("Rename", (_, _) => ProfileRename()));
        profRow.Controls.Add(Btn("Duplicate", (_, _) => ProfileDuplicate()));
        profRow.Controls.Add(Btn("Delete", (_, _) => ProfileDelete()));
        Section("Profile", profRow);

        _slotBox.Margin = new Padding(0, 0, Theme.Px(12), 0);
        Section("Calibration",
            Row(_btnSlotRegion, _btnTipRegion, _btnSampleLit, _btnSampleDim),
            Hint("Hold the currency on your cursor and hover the item during the countdown."),
            Hint("LIT = stash search regex matches the item, DIM = it does not (e.g. search 'zzzz')."),
            Row(_slotBox, _tipBox),
            _chkShowMask);

        Section("Window anchor",
            Hint("Drag a box over a part of the stash window frame that never changes, such as its top border. AltGuard pauses when it disappears (stash closed) and resumes when it comes back."),
            Row(_btnAnchorSet, _btnAnchorClear, _lblAnchor));

        Section("Live readout",
            Line(_lblReading), Line(_lblDist), Line(_lblSep), Line(_lblEnv), Line(_lblStab), Line(_lblChange), Line(_lblRects));

        var side = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = new Padding(Theme.Px(12), 0, 0, 0) };
        _lblSuggest.Margin = new Padding(0, 0, 0, Theme.Px(6));
        _btnApplySuggest.Margin = new Padding(0, 0, 0, Theme.Px(6));
        side.Controls.Add(_lblSuggest);
        side.Controls.Add(_btnApplySuggest);
        side.Controls.Add(Hint("Click ~5 non-matching items while armed.\nEach flash duration is listed (ms)."));
        _chkMeasure.Anchor = AnchorStyles.Top | AnchorStyles.Left;
        Section("Flash measurement", Row(_chkMeasure, _lstFlash, side));

        Section("Diagnostics",
            Hint("Learned highlight lag: after a match, the gap between the first tooltip change and the highlight raises the reopen floor (never lowered automatically)."),
            Row(_btnResetLag, _lblLag),
            Hint("Records frames for 1 s after each of the next 5 passed clicks (arm first, make 5 non-matching clicks)."),
            Row(_btnRecord, _btnOpenDebug, _lblRecord));

        // Docked Top: the last control added is the topmost.
        for (int i = sections.Count - 1; i >= 0; i--) _tabCalib.Controls.Add(sections[i]);

        _btnSlotRegion.Click += async (_, _) => await SelectRegionAsync(true);
        _btnTipRegion.Click += async (_, _) => await SelectRegionAsync(false);
        _btnAnchorSet.Click += async (_, _) => await SetAnchorAsync();
        _btnAnchorClear.Click += (_, _) => ClearAnchor();
        _btnSampleLit.Click += async (_, _) => await SampleAsync(true);
        _btnSampleDim.Click += async (_, _) => await SampleAsync(false);
        _chkMeasure.CheckedChanged += (_, _) => ToggleMeasure();
        _btnApplySuggest.Click += (_, _) => ApplySuggestion();
        _btnRecord.Click += (_, _) => ToggleRecording();
        _btnResetLag.Click += (_, _) => ResetLearnedLag();
        _btnOpenDebug.Click += (_, _) => OpenDebugFolder();
    }

    private void BuildSettingsTab()
    {
        ShowSettingsObject();
        _chkAdvanced.CheckedChanged += (_, _) => ShowSettingsObject();
        var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = Theme.Px(36), WrapContents = false };
        top.Controls.Add(_chkAdvanced);
        var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Theme.Px(48), Padding = new Padding(0, Theme.Px(8), 0, 0), WrapContents = false };
        var save = Btn("Save", (_, _) => SaveSettings());
        save.Primary = true;
        var revert = Btn("Revert", (_, _) =>
        {
            _editSettings = _cfg.Settings.Clone();
            ShowSettingsObject();
            SyncQuickSettings();
        });
        bar.Controls.Add(save);
        bar.Controls.Add(revert);
        _tabSettings.Controls.Add(_grid);
        _tabSettings.Controls.Add(top);
        _tabSettings.Controls.Add(bar);
        _tabSettings.Controls.Add(BuildQuickSettings());
        _grid.PropertyValueChanged += (_, _) => SyncQuickSettings();
        _grid.BringToFront();
        SyncQuickSettings();
    }

    // ------------------------------------------------------------------ quick settings (match pause, unlock button, game-active guard, sound)

    private static string PauseText(int steps) => steps == 0 ? "until unlock" : (steps / 10.0).ToString("0.0", CultureInfo.InvariantCulture) + " s";

    private Control BuildQuickSettings()
    {
        var panel = new FlowLayoutPanel
        {
            Dock = DockStyle.Left,
            Width = Theme.Px(500),
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            Padding = new Padding(0, 0, Theme.Px(14), 0),
        };
        Label Cap(string t) => new()
        {
            Text = t.ToUpperInvariant(),
            AutoSize = true,
            ForeColor = Theme.GoldBright,
            Font = Theme.Small,
            Margin = new Padding(0, Theme.Px(10), 0, Theme.Px(3)),
        };

        Label QHint(string t)
        {
            var l = Hint(t);
            l.MaximumSize = new Size(Theme.Px(460), 0);
            return l;
        }

        _cmbUnlockBtn.Items.AddRange(new object[] { "None (hotkey only)", "Right-click", "Middle-click", "Mouse button 4", "Mouse button 5" });
        _lblPause.Margin = new Padding(0);
        _lblVolume.Margin = new Padding(0);
        _lblSoundFile.Margin = new Padding(0, 0, Theme.Px(8), 0);
        _chkGameOnly.Margin = new Padding(0, Theme.Px(6), 0, 0);
        _chkSound.Margin = new Padding(0, Theme.Px(6), 0, 0);

        var browse = Btn("Browse...", (_, _) => BrowseSound());
        var clear = Btn("Clear", (_, _) => { if (!_syncingQuick) { _editSettings.MatchSoundFile = ""; SyncQuickSettings(); _grid.Refresh(); } });
        var test = Btn("Test sound", (_, _) => TestSound());

        panel.Controls.Add(Cap("Match pause"));
        panel.Controls.Add(Row(_sldPause, _lblPause));
        panel.Controls.Add(QHint("How long a match blocks clicks. 0 keeps it locked until you unlock."));
        panel.Controls.Add(Cap("Unlock mouse button"));
        panel.Controls.Add(Row(_cmbUnlockBtn));
        panel.Controls.Add(QHint("Works like the unlock hotkey, only while MATCH or BLOCKED shows and the cursor is over the guarded slot. Everywhere else the button behaves normally."));
        panel.Controls.Add(_chkGameOnly);
        panel.Controls.Add(Cap("Sound"));
        panel.Controls.Add(_chkSound);
        panel.Controls.Add(Cap("Sound file (empty = built-in chime)"));
        panel.Controls.Add(Row(_lblSoundFile, browse, clear));
        panel.Controls.Add(QHint("Any .wav or .mp3 file, for example a loot filter alert sound."));
        panel.Controls.Add(Cap("Volume"));
        panel.Controls.Add(Row(_sldVolume, _lblVolume, test));
        panel.Controls.Add(Cap("Window and tray"));
        _chkCloseTray.Margin = new Padding(0, Theme.Px(2), 0, 0);
        _chkStartMin.Margin = new Padding(0, Theme.Px(6), 0, 0);
        _chkArmLaunch.Margin = new Padding(0, Theme.Px(6), 0, 0);
        panel.Controls.Add(_chkCloseTray);
        panel.Controls.Add(_chkStartMin);
        panel.Controls.Add(_chkArmLaunch);
        panel.Controls.Add(QHint("AltGuard always shows a tray icon. With the first option the X button hides the window there; Exit is in the tray menu. Windows shutdown always exits."));

        _sldPause.ValueChanged += (_, _) =>
        {
            _lblPause.Text = PauseText(_sldPause.Value);
            if (_syncingQuick) return;
            _editSettings.MatchLockMs = _sldPause.Value * 100.0;
            _grid.Refresh();
        };
        _sldVolume.ValueChanged += (_, _) =>
        {
            _lblVolume.Text = _sldVolume.Value + " %";
            if (_syncingQuick) return;
            _editSettings.MatchSoundVolume = _sldVolume.Value;
            _grid.Refresh();
        };
        _cmbUnlockBtn.SelectedIndexChanged += (_, _) =>
        {
            if (_syncingQuick || _cmbUnlockBtn.SelectedIndex < 0) return;
            _editSettings.UnlockMouseButton = (UnlockMouseButton)_cmbUnlockBtn.SelectedIndex;
            _grid.Refresh();
        };
        _chkGameOnly.CheckedChanged += (_, _) =>
        {
            if (_syncingQuick) return;
            _editSettings.GuardOnlyWhenGameActive = _chkGameOnly.Checked;
            _grid.Refresh();
        };
        _chkSound.CheckedChanged += (_, _) =>
        {
            if (_syncingQuick) return;
            _editSettings.MatchSoundEnabled = _chkSound.Checked;
            _grid.Refresh();
        };
        _chkCloseTray.CheckedChanged += (_, _) =>
        {
            if (_syncingQuick) return;
            _editSettings.CloseToTray = _chkCloseTray.Checked;
            _grid.Refresh();
        };
        _chkStartMin.CheckedChanged += (_, _) =>
        {
            if (_syncingQuick) return;
            _editSettings.StartMinimized = _chkStartMin.Checked;
            _grid.Refresh();
        };
        _chkArmLaunch.CheckedChanged += (_, _) =>
        {
            if (_syncingQuick) return;
            _editSettings.ArmOnLaunch = _chkArmLaunch.Checked;
            _grid.Refresh();
        };
        return panel;
    }

    /// <summary>Copies the edited settings into the quick controls (without writing back).</summary>
    private void SyncQuickSettings()
    {
        _syncingQuick = true;
        try
        {
            var s = _editSettings;
            _sldPause.Value = (int)Math.Clamp(Math.Round(s.MatchLockMs / 100.0), 0, 30);
            _lblPause.Text = PauseText(_sldPause.Value);
            _cmbUnlockBtn.SelectedIndex = Math.Clamp((int)s.UnlockMouseButton, 0, _cmbUnlockBtn.Items.Count - 1);
            _chkGameOnly.Checked = s.GuardOnlyWhenGameActive;
            _chkSound.Checked = s.MatchSoundEnabled;
            _chkCloseTray.Checked = s.CloseToTray;
            _chkStartMin.Checked = s.StartMinimized;
            _chkArmLaunch.Checked = s.ArmOnLaunch;
            _sldVolume.Value = Math.Clamp(s.MatchSoundVolume, 0, 100);
            _lblVolume.Text = _sldVolume.Value + " %";
            string file = s.MatchSoundFile ?? "";
            _lblSoundFile.Text = file.Length == 0 ? "(built-in chime)" : Path.GetFileName(file);
            _tips.SetToolTip(_lblSoundFile, file.Length == 0 ? "Built-in chime" : file);
        }
        finally
        {
            _syncingQuick = false;
        }
    }

    private void BrowseSound()
    {
        // Start in the current sound's folder; otherwise let Windows pick its usual default.
        string dir = "";
        string current = _editSettings.MatchSoundFile ?? "";
        try
        {
            if (current.Length > 0 && Path.GetDirectoryName(current) is { Length: > 0 } cd && Directory.Exists(cd)) dir = cd;
        }
        catch (ArgumentException) { }
        using var dlg = new OpenFileDialog
        {
            Title = "Match sound",
            InitialDirectory = dir,
            Filter = "Sound files (*.wav;*.mp3)|*.wav;*.mp3|All files|*.*",
            CheckFileExists = true,
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        _editSettings.MatchSoundFile = dlg.FileName;
        SyncQuickSettings();
        _grid.Refresh();
    }

    private void TestSound() => _sound.Play(_editSettings.MatchSoundFile ?? "", _editSettings.MatchSoundVolume);

    private void BuildLogTab()
    {
        var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Theme.Px(48), Padding = new Padding(0, Theme.Px(8), 0, 0), WrapContents = false };
        var open = Btn("Open log file", (_, _) =>
        {
            try
            {
                _engine.Log.FlushToFile(_logPath);
                if (File.Exists(_logPath)) Process.Start(new ProcessStartInfo(_logPath) { UseShellExecute = true });
                else MessageBox.Show(this, "No log file yet.", "AltGuard");
            }
            catch (Exception ex) when (ex is Win32Exception or IOException or InvalidOperationException)
            {
                MessageBox.Show(this, "Could not open log file: " + ex.Message, "AltGuard");
            }
        });
        bar.Controls.Add(open);
        _tabLog.Controls.Add(_logBox);
        _tabLog.Controls.Add(bar);
        _logBox.BringToFront();
    }

    // ------------------------------------------------------------------ window plumbing

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        bool excluded = !_screenshotMode && NativeMethods.TryExcludeFromCapture(Handle);
        _engine.Log.Add(Clock.NowMs(), "Disarmed", "", 0, 0, "capture exclusion main window: " + (excluded ? "on" : _screenshotMode ? "off (--tab start option)" : "unavailable"));
        _hook.SetUnlockTarget(Handle);
        RegisterHotkeys();
    }

    private void OnHighlightLagLearned(string profileName, double lagMs)
    {
        var p = _cfg.Profiles.FirstOrDefault(x => x.Name == profileName);
        if (p == null || lagMs <= p.ObservedHighlightLagMs) return;
        p.ObservedHighlightLagMs = lagMs;
        SaveConfig();
    }

    private void ResetLearnedLag()
    {
        CurrentProfile.ObservedHighlightLagMs = 0;
        _engine.ResetLearnedLag();
        SaveConfig();
    }

    private void RegisterHotkeys()
    {
        _hotkeyError = _hotkeys.Register(Handle, _cfg.Settings);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == NativeMethods.WM_HOTKEY && _hotkeys.Dispatch((int)m.WParam)) return;
        if (m.Msg == NativeMethods.WM_APP_UNLOCK)
        {
            // Posted by our own mouse hook when the unlock button was pressed over the slot while MATCH or BLOCKED showed.
            OnUnlock();
            return;
        }
        base.WndProc(ref m);
    }

    private static RectI ToRectI(Rectangle r) => new(r.X, r.Y, r.Width, r.Height);

    private void RestoreWindowBounds()
    {
        if (_screenshotMode) return;
        var st = _cfg.Settings;
        if (!WindowBoundsRules.IsRestorable(st.WindowBounds, Screen.AllScreens.Select(sc => ToRectI(sc.WorkingArea)))) return;
        var b = st.WindowBounds!.Value;
        StartPosition = FormStartPosition.Manual;
        Bounds = new Rectangle(b.X, b.Y, Math.Max(b.W, MinimumSize.Width), Math.Max(b.H, MinimumSize.Height));
        if (st.WindowMaximized) WindowState = FormWindowState.Maximized;
    }

    private void SaveWindowBounds()
    {
        if (_screenshotMode) return;
        var b = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
        if (b.Width <= 0 || b.Height <= 0) return;
        _cfg.Settings.WindowBounds = ToRectI(b);
        _cfg.Settings.WindowMaximized = WindowState == FormWindowState.Maximized;
    }

    /// <summary>Starts hidden in the tray when StartMinimized is set (the handle is still created so hotkeys work).</summary>
    protected override void SetVisibleCore(bool value)
    {
        if (!_startupHandled)
        {
            _startupHandled = true;
            if (value && _cfg.Settings.StartMinimized && !_screenshotMode)
            {
                if (!IsHandleCreated) CreateHandle();
                value = false;
            }
        }
        base.SetVisibleCore(value);
    }

    private void ShowFromTray()
    {
        if (_closing) return;
        Show();
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Activate();
    }

    private void ExitFromTray()
    {
        _exiting = true;
        Close();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_closing && !_exiting && e.CloseReason == CloseReason.UserClosing && _cfg.Settings.CloseToTray && !_screenshotMode)
        {
            // The X button (or Alt+F4) hides to the tray. Shutdown, logoff, task manager and Exit (tray menu) take the cleanup path below.
            e.Cancel = true;
            SaveWindowBounds();
            Hide();
            if (!_cfg.Settings.TrayHintShown)
            {
                _cfg.Settings.TrayHintShown = true;
                _editSettings.TrayHintShown = true;
                _tray?.ShowBalloon("AltGuard", "AltGuard is still running in the tray");
            }
            SaveConfig();
            base.OnFormClosing(e);
            return;
        }
        if (!_closing)
        {
            _closing = true;
            if (_displayHandler != null) Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= _displayHandler;
            ClosePopup();
            SaveWindowBounds();
            _tray?.Dispose();
            _tray = null;
            _timer.Stop();
            _hook.SetUnlockTarget(IntPtr.Zero);
            _engine.Disarm();
            Thread.Sleep(30);
            _hotkeys.UnregisterAll();
            _hook.Stop();
            _hook.Foreground.Dispose();
            _engine.Stop();
            _overlay.Close();
            _sound.Dispose();
            SaveConfig();
        }
        base.OnFormClosing(e);
    }

    private void ShowSettingsObject()
    {
        _grid.SelectedObject = _chkAdvanced.Checked ? _editSettings : new BasicSettingsView(_editSettings);
    }

    // ------------------------------------------------------------------ config helpers

    private void EnsureProfile()
    {
        if (_cfg.Profiles.Count == 0) _cfg.Profiles.Add(new CalibrationProfile { Name = "Default" });
        if (!_cfg.Profiles.Any(p => p.Name == _cfg.Settings.ActiveProfile))
            _cfg.Settings.ActiveProfile = _cfg.Profiles[0].Name;
    }

    private CalibrationProfile CurrentProfile
    {
        get
        {
            EnsureProfile();
            return _cfg.Profiles.First(p => p.Name == _cfg.Settings.ActiveProfile);
        }
    }

    private void SaveConfig()
    {
        try
        {
            ConfigStore.Save(_cfgPath, _cfg);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _lblPresetStatus.Text = "Could not save config: " + ex.Message;
        }
    }

    private void PushAll()
    {
        _engine.ApplySettings(_cfg.Settings);
        var cs = _cfg.Settings;
        _hook.Configure(cs.GateOnlyOnPoeWindow, cs.PoeWindowClass, cs.GuardOnlyWhenGameActive, cs.UnlockMouseButton);
        _hook.Foreground.Refresh();
        _engine.SetProfile(CurrentProfile);
    }

    private void RefreshProfileCombo()
    {
        _cmbProfile.Items.Clear();
        foreach (var p in _cfg.Profiles) _cmbProfile.Items.Add(p.Name);
        _cmbProfile.SelectedItem = _cfg.Settings.ActiveProfile;
    }

    private void ToggleArm()
    {
        if (_wizard is { Active: true }) return;
        if (_engine.Gate.State == GateState.Disarmed) TryArm();
        else _engine.Disarm();
    }

    private void TryArm()
    {
        if (!CurrentProfile.IsCalibrated())
        {
            ShowNotice("Not set up yet – press " + _cfg.Settings.HotkeyCalibrate, 4000);
            return;
        }
        if (!CheckScreen(true)) return;
        _hook.Foreground.Refresh();
        _engine.Arm();
    }

    // ------------------------------------------------------------------ setup check (screen resolution / DPI)

    private static ScreenInfo CurrentScreen()
    {
        var vs = SystemInformation.VirtualScreen;
        return new ScreenInfo(vs.Width, vs.Height, NativeMethods.SystemDpi());
    }

    /// <summary>
    /// Compares the active profile's recorded screen with the current one. A profile without a recorded screen is assumed valid
    /// (and stamped when <paramref name="stampUnrecorded"/>, i.e. on arm). A mismatch switches to another profile recorded for this screen,
    /// otherwise it posts the "re-run setup" message. Returns false when arming must not happen.
    /// </summary>
    private bool CheckScreen(bool stampUnrecorded)
    {
        var cur = CurrentScreen();
        var r = ProfileMatcher.Check(_cfg.Profiles, _cfg.Settings.ActiveProfile, cur);
        switch (r.Kind)
        {
            case ProfileCheckKind.Unrecorded:
                if (stampUnrecorded)
                {
                    ProfileMatcher.Stamp(CurrentProfile, cur);
                    SaveConfig();
                }
                _screenMsg = "";
                return true;
            case ProfileCheckKind.Switch:
                _cfg.Settings.ActiveProfile = r.SwitchTo!;
                _editSettings.ActiveProfile = r.SwitchTo!;
                _screenMsg = "";
                RefreshProfileCombo();
                _grid.Refresh();
                PushAll();
                SaveConfig();
                ShowNotice("Switched to profile " + r.SwitchTo + " for " + cur.Resolution, 5000);
                return true;
            case ProfileCheckKind.Mismatch:
                _screenMsg = "Screen changed (" + ProfileMatcher.ChangeText(r.Recorded!.Value, cur) + ") – re-run setup (" + _cfg.Settings.HotkeyCalibrate + ")";
                ShowNotice(_screenMsg, 10000);
                return false;
            default:
                _screenMsg = "";
                return true;
        }
    }

    /// <summary>Display settings changed: an armed guard whose profile no longer fits the screen is disarmed (visible to the user).</summary>
    private void OnDisplayChanged()
    {
        if (_closing || _wizard is { Active: true }) return;
        var r = ProfileMatcher.Check(_cfg.Profiles, _cfg.Settings.ActiveProfile, CurrentScreen());
        if (r.Kind is ProfileCheckKind.Switch or ProfileCheckKind.Mismatch && _engine.Gate.State != GateState.Disarmed)
            _engine.Disarm();
        CheckScreen(false);
    }

    private void ShowCardNotice(string text, double ms)
    {
        ShowNotice(text, ms);
        _cardNotice = text;
        _cardNoticeUntil = Clock.NowMs() + ms;
    }

    /// <summary>One hint per idle episode: the cursor has been on the slot for 8 s while the slot keeps reading Unknown.</summary>
    private void UpdateIdleHint(EngineSnapshot s, CalibrationProfile prof, double now)
    {
        bool idle = (s.State == GateState.Arming && s.Idle) || (s.State == GateState.Fault && s.Fault == FaultReason.Unreadable);
        if (!idle)
        {
            _idleSince = double.NaN;
            _idleHinted = false;
            return;
        }
        if (_idleHinted) return;
        bool inside = false;
        if (prof.SlotRect is { IsValid: true } r && NativeMethods.GetCursorPos(out var pt))
            inside = pt.X >= r.X && pt.X < r.X + r.W && pt.Y >= r.Y && pt.Y < r.Y + r.H;
        if (!inside)
        {
            _idleSince = double.NaN;
            return;
        }
        if (double.IsNaN(_idleSince))
        {
            _idleSince = now;
            return;
        }
        if (now - _idleSince < IdleHintMs) return;
        _idleHinted = true;
        ShowCardNotice("The slot doesn't look like the calibrated one – stash moved? Re-run setup (" + _cfg.Settings.HotkeyCalibrate + ")", 10000);
    }

    // ------------------------------------------------------------------ preset popup

    private void TogglePresets()
    {
        if (_popup is { IsDisposed: false }) ClosePopup();
        else ShowPresets();
    }

    private void ClosePopup()
    {
        var p = _popup;
        _popup = null;
        if (p != null && !p.IsDisposed) p.Close();
    }

    /// <summary>Shows the preset list next to the cursor without taking focus; also used by the tray menu.</summary>
    private void ShowPresets()
    {
        if (_closing) return;
        ClosePopup();
        NativeMethods.GetCursorPos(out var pt);
        var cursor = new Point(pt.X, pt.Y);
        var area = ToRectI(Screen.FromPoint(cursor).WorkingArea);
        var prof = CurrentProfile;
        var popup = new PresetPopup(_cfg.Presets, area);
        popup.PresetChosen += OnPresetChosen;
        popup.FormClosed += (_, _) =>
        {
            if (ReferenceEquals(_popup, popup)) _popup = null;
        };
        if (!popup.ShowNear(cursor, prof.SlotRect, prof.TooltipRect, area))
        {
            popup.Dispose();
            ShowNotice("No room for the preset list next to the cursor", 2500);
            return;
        }
        _popup = popup;
    }

    private void OnPresetChosen(Preset p)
    {
        ClosePopup();
        string name = string.IsNullOrWhiteSpace(p.Name) ? "(unnamed)" : p.Name;
        if (ClipboardUtil.TrySetText(p.Regex, out string error))
        {
            ShowNotice("Copied: " + name, 2000);
            _lblPresetStatus.Text = "Copied '" + name + "' (" + p.Regex.Length + " chars)";
        }
        else
        {
            ShowNotice("Clipboard unavailable: " + error, 3500);
        }
    }

    // ------------------------------------------------------------------ setup wizard

    private void ShowNotice(string text, double ms)
    {
        _overlayMsg = text;
        _overlayUntil = Clock.NowMs() + ms;
    }

    private void OnUnlock()
    {
        if (_wizard is { Active: true }) { CancelWizard(); return; }
        bool wasLocked = _engine.Gate.State == GateState.Locked;
        _engine.Unlock();
        if (wasLocked) ShowNotice("Match released – clicks pass; re-arms when the slot reads non-match", 3000);
    }

    private static RectI VirtualScreenRect()
    {
        var vs = SystemInformation.VirtualScreen;
        return new RectI(vs.X, vs.Y, vs.Width, vs.Height);
    }

    /// <summary>Profiles saved before the automatic tooltip band existed get one filled in.</summary>
    private void EnsureTooltipBands()
    {
        bool changed = false;
        var vs = VirtualScreenRect();
        foreach (var p in _cfg.Profiles) changed |= p.EnsureTooltipRect(vs);
        if (changed) SaveConfig();
    }

    private void StartWizard()
    {
        if (_calibBusy) return;
        var st = _cfg.Settings;
        _engine.Disarm();
        _engine.CancelSample();
        var w = new SetupWizard(st.HotkeyCalibrate, st.HotkeyArm, st.HotkeyUnlock);
        w.Start(CurrentProfile);
        _wizard = w;
        _overlayUntil = 0;
        _doneUntil = 0;
        if (ActiveForm == this) WindowState = FormWindowState.Minimized;
    }

    private void CancelWizard()
    {
        var w = _wizard;
        if (w == null || !w.Active) return;
        var prev = w.Cancel();
        _engine.CancelSample();
        if (prev != null)
        {
            int i = _cfg.Profiles.FindIndex(p => p.Name == prev.Name);
            if (i >= 0) _cfg.Profiles[i] = prev; else _cfg.Profiles.Add(prev);
        }
        EnsureProfile();
        PushAll();
        ShowNotice("Setup cancelled – previous settings restored.", 3000);
    }

    private void OnSetupHotkey()
    {
        var w = _wizard;
        if (w == null || !w.Active)
        {
            StartWizard();
            return;
        }
        if (w.Busy) return;
        switch (w.Step)
        {
            case WizardStep.Slot: DetectSlot(w); break;
            case WizardStep.Lit: BeginWizardSample(w, true); break;
            case WizardStep.Dim: BeginWizardSample(w, false); break;
            case WizardStep.Finish: FinishWizard(w); break;
        }
    }

    private void DetectSlot(SetupWizard w)
    {
        const int size = 400;
        NativeMethods.GetCursorPos(out var pt);
        var vs = SystemInformation.VirtualScreen;
        int cw = Math.Min(size, vs.Width), ch = Math.Min(size, vs.Height);
        int x = Math.Clamp(pt.X - cw / 2, vs.Left, vs.Right - cw);
        int y = Math.Clamp(pt.Y - ch / 2, vs.Top, vs.Bottom - ch);
        var buf = RegionCapturer.CaptureOnce(new RectI(x, y, cw, ch));
        RectI? slot = buf == null ? null : SlotDetector.Detect(buf, x, y, pt.X, pt.Y);
        w.OnSlotResult(slot);
        if (slot is { } found)
        {
            var p = CurrentProfile;
            p.SlotRect = found;
            p.TooltipRect = SetupWizard.TooltipBandFor(found, VirtualScreenRect());
            p.LitSample = null;
            p.DimSample = null;
            _engine.SetProfile(p);
        }
    }

    private void BeginWizardSample(SetupWizard w, bool lit)
    {
        w.BeginSampling();
        string name = CurrentProfile.Name;
        _engine.RequestSample(lit, (isLit, data) =>
        {
            if (!ReferenceEquals(_wizard, w) || !w.Active) return;
            var target = _cfg.Profiles.FirstOrDefault(x => x.Name == name);
            if (data == null || target == null)
            {
                w.OnSampleFailed();
                return;
            }
            if (isLit)
            {
                target.LitSample = data;
                w.OnLitSampled();
            }
            else
            {
                target.DimSample = data;
                _ = ValidateAsync(w, target);
            }
        });
    }

    private async Task ValidateAsync(SetupWizard w, CalibrationProfile target)
    {
        await Task.Delay(150); // let the engine publish a frame classified with the new samples
        if (!ReferenceEquals(_wizard, w) || !w.Active) return;
        var classifier = target.BuildClassifier(_cfg.Settings);
        w.OnDimSampled(SetupWizard.Validate(classifier, _engine.Snapshot.Reading.Class));
    }

    private void FinishWizard(SetupWizard w)
    {
        if (CurrentProfile.TooltipRect is { IsValid: true } band && RegionCapturer.CaptureOnce(band) == null)
        {
            w.OnTooltipUnreadable();
            return;
        }
        bool lit = _engine.Snapshot.Reading.Class == SlotClass.Lit;
        ProfileMatcher.Stamp(CurrentProfile, CurrentScreen());
        _screenMsg = "";
        SaveConfig();
        w.OnFinish(lit);
        _doneUntil = Clock.NowMs() + 10000;
    }

    private void UpdateSetupUi()
    {
        var st = _cfg.Settings;
        bool calibrated = CurrentProfile.IsCalibrated();
        string btn = "Start setup (" + st.HotkeyCalibrate + ")";
        if (_btnSetup.Text != btn) _btnSetup.Text = btn;
        string text = _wizard is { Active: true }
            ? "Setup in progress – follow the instructions in the game (" + st.HotkeyUnlock + " cancels)"
            : calibrated ? "Ready – press " + st.HotkeyArm + " to arm" : "Not set up – press " + st.HotkeyCalibrate + " in game";
        if (_lblSetup.Text != text) _lblSetup.Text = text;
        bool welcome = !calibrated && _wizard is not { Active: true };
        if (_lblWelcome.Visible != welcome) _lblWelcome.Visible = welcome;
    }

    // ------------------------------------------------------------------ presets

    private Preset? SelectedPreset() => _list.SelectedItems.Count > 0 ? _list.SelectedItems[0].Tag as Preset : null;

    private void RefreshPresetList()
    {
        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (var p in _cfg.Presets)
        {
            var it = new ListViewItem(new[] { p.Name, p.Regex, p.Regex.Length.ToString(CultureInfo.InvariantCulture), p.Notes }) { Tag = p };
            if (p.TooLong) it.ForeColor = Theme.StateBlocked;
            _list.Items.Add(it);
        }
        _list.EndUpdate();
    }

    private void EditPreset(Preset? existing)
    {
        if (existing == null)
        {
            using var dlg = new PresetDialog(null);
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            _cfg.Presets.Add(dlg.Result);
        }
        else
        {
            using var dlg = new PresetDialog(new Preset { Name = existing.Name, Regex = existing.Regex, Notes = existing.Notes });
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            int i = _cfg.Presets.IndexOf(existing);
            if (i >= 0) _cfg.Presets[i] = dlg.Result;
        }
        RefreshPresetList();
        SaveConfig();
    }

    private void DeletePreset()
    {
        var p = SelectedPreset();
        if (p == null) return;
        if (MessageBox.Show(this, "Delete preset '" + p.Name + "'?", "Confirm", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        _cfg.Presets.Remove(p);
        RefreshPresetList();
        SaveConfig();
    }

    private void DuplicatePreset()
    {
        var p = SelectedPreset();
        if (p == null) return;
        _cfg.Presets.Add(new Preset { Name = p.Name + " (copy)", Regex = p.Regex, Notes = p.Notes });
        RefreshPresetList();
        SaveConfig();
    }

    private void CopyPreset(Preset? p)
    {
        if (p == null) { _lblPresetStatus.Text = "Select a preset first."; return; }
        if (ClipboardUtil.TrySetText(p.Regex, out string error))
            _lblPresetStatus.Text = "Copied '" + p.Name + "' (" + p.Regex.Length + " chars)" +
                (p.TooLong ? " - WARNING: longer than " + Preset.MaxRegexLength + ", the stash search box will truncate it." : "");
        else
            _lblPresetStatus.Text = "Clipboard unavailable: " + error;
    }

    private void ImportPresets()
    {
        using var dlg = new OpenFileDialog { Filter = "JSON (*.json)|*.json|All files|*.*" };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            var list = ConfigStore.ImportPresets(dlg.FileName);
            _cfg.Presets.AddRange(list);
            RefreshPresetList();
            SaveConfig();
            _lblPresetStatus.Text = "Imported " + list.Count + " preset(s).";
        }
        catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, "Import failed: " + ex.Message, "AltGuard");
        }
    }

    private void ExportPresets()
    {
        using var dlg = new SaveFileDialog { Filter = "JSON (*.json)|*.json", FileName = "altguard-presets.json" };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            ConfigStore.ExportPresets(dlg.FileName, _cfg.Presets);
            _lblPresetStatus.Text = "Exported " + _cfg.Presets.Count + " preset(s).";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, "Export failed: " + ex.Message, "AltGuard");
        }
    }

    // ------------------------------------------------------------------ profiles

    private void ProfileAdd()
    {
        string? name = TextPrompt.Show(this, "Add profile", "Profile name:", "Profile " + (_cfg.Profiles.Count + 1));
        if (name == null) return;
        if (_cfg.Profiles.Any(p => p.Name == name)) { MessageBox.Show(this, "A profile with that name exists."); return; }
        _cfg.Profiles.Add(new CalibrationProfile { Name = name });
        _cfg.Settings.ActiveProfile = name;
        _editSettings.ActiveProfile = name;
        RefreshProfileCombo();
        PushAll();
        SaveConfig();
    }

    private void ProfileRename()
    {
        var cur = CurrentProfile;
        string? name = TextPrompt.Show(this, "Rename profile", "New name:", cur.Name);
        if (name == null || name == cur.Name) return;
        if (_cfg.Profiles.Any(p => p.Name == name)) { MessageBox.Show(this, "A profile with that name exists."); return; }
        cur.Name = name;
        _cfg.Settings.ActiveProfile = name;
        _editSettings.ActiveProfile = name;
        RefreshProfileCombo();
        SaveConfig();
    }

    private void ProfileDuplicate()
    {
        var cur = CurrentProfile;
        var copy = cur.Clone();
        string baseName = cur.Name + " (copy)";
        string name = baseName;
        int n = 2;
        while (_cfg.Profiles.Any(p => p.Name == name)) name = baseName + " " + n++;
        copy.Name = name;
        _cfg.Profiles.Add(copy);
        _cfg.Settings.ActiveProfile = name;
        _editSettings.ActiveProfile = name;
        RefreshProfileCombo();
        PushAll();
        SaveConfig();
    }

    private void ProfileDelete()
    {
        if (_cfg.Profiles.Count <= 1) { MessageBox.Show(this, "At least one profile is required."); return; }
        var cur = CurrentProfile;
        if (MessageBox.Show(this, "Delete profile '" + cur.Name + "'?", "Confirm", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        _engine.Disarm();
        _cfg.Profiles.Remove(cur);
        _cfg.Settings.ActiveProfile = _cfg.Profiles[0].Name;
        _editSettings.ActiveProfile = _cfg.Settings.ActiveProfile;
        RefreshProfileCombo();
        PushAll();
        SaveConfig();
    }

    // ------------------------------------------------------------------ calibration actions

    private void SetCalibEnabled(bool enabled)
    {
        _calibBusy = !enabled;
        _btnSlotRegion.Enabled = _btnTipRegion.Enabled = _btnSampleLit.Enabled = _btnSampleDim.Enabled = _btnAnchorSet.Enabled = _btnAnchorClear.Enabled = enabled;
    }

    private async Task Countdown(Button b)
    {
        string orig = b.Text;
        try
        {
            for (int i = Math.Max(0, _cfg.Settings.SampleDelaySeconds); i > 0; i--)
            {
                b.Text = i + "...";
                await Task.Delay(1000);
            }
        }
        finally
        {
            b.Text = orig;
        }
    }

    private async Task SelectRegionAsync(bool slot)
    {
        if (_calibBusy) return;
        SetCalibEnabled(false);
        try
        {
            _engine.Disarm();
            await Countdown(slot ? _btnSlotRegion : _btnTipRegion);
            var prevState = WindowState;
            WindowState = FormWindowState.Minimized;
            await Task.Delay(350);
            Bitmap shot;
            try { shot = ImageUtil.CaptureVirtualScreen(); }
            catch (Win32Exception ex)
            {
                WindowState = prevState;
                MessageBox.Show(this, "Screen capture failed: " + ex.Message);
                return;
            }
            var vs = SystemInformation.VirtualScreen;
            using (shot)
            using (var sel = new RegionSelectForm(shot, vs, slot ? "Select slot region" : "Select tooltip region"))
            {
                bool ok = sel.ShowDialog() == DialogResult.OK;
                WindowState = prevState == FormWindowState.Minimized ? FormWindowState.Normal : prevState;
                Activate();
                if (!ok) return;
                var p = CurrentProfile;
                if (slot)
                {
                    bool sizeChanged = p.SlotRect is not { } old || old.W != sel.Result.W || old.H != sel.Result.H;
                    p.SlotRect = sel.Result;
                    ProfileMatcher.Stamp(p, CurrentScreen());
                    _screenMsg = "";
                    if (sizeChanged) { p.LitSample = null; p.DimSample = null; }
                    p.EnsureTooltipRect(VirtualScreenRect());
                }
                else
                {
                    p.TooltipRect = sel.Result;
                }
                _engine.SetProfile(p);
                SaveConfig();
            }
        }
        finally
        {
            SetCalibEnabled(true);
        }
    }

    /// <summary>Anchor needs a usable area: at least 4 px per side and 100 px in all, so a frame edge or ornament fits but a dot does not.</summary>
    private static bool AnchorBigEnough(RectI r) => r.W >= 4 && r.H >= 4 && (long)r.W * r.H >= 100;

    private static bool Overlaps(RectI a, RectI b)
        => a.X < b.X + b.W && b.X < a.X + a.W && a.Y < b.Y + b.H && b.Y < a.Y + a.H;

    private void UpdateAnchorLabel()
    {
        var p = CurrentProfile;
        string txt = p.HasAnchor() ? "Window anchor: set (" + p.AnchorRect!.Value.W + "x" + p.AnchorRect.Value.H + ")" : "Window anchor: not set";
        if (_lblAnchor.Text != txt) _lblAnchor.Text = txt;
    }

    private void ClearAnchor()
    {
        if (_calibBusy) return;
        var p = CurrentProfile;
        p.AnchorRect = null;
        p.AnchorSample = null;
        _engine.SetProfile(p);
        SaveConfig();
        UpdateAnchorLabel();
    }

    /// <summary>
    /// Pick the anchor rectangle on a frozen screenshot of the open stash window, then record its envelope for SampleDurationMs.
    /// The window stays minimized while sampling so AltGuard itself is never inside the sampled region.
    /// </summary>
    private async Task SetAnchorAsync()
    {
        if (_calibBusy) return;
        SetCalibEnabled(false);
        bool sampling = false;
        var prevState = WindowState;
        try
        {
            _engine.Disarm();
            await Countdown(_btnAnchorSet);
            WindowState = FormWindowState.Minimized;
            await Task.Delay(350);
            Bitmap shot;
            try { shot = ImageUtil.CaptureVirtualScreen(); }
            catch (Win32Exception ex)
            {
                WindowState = prevState;
                MessageBox.Show(this, "Screen capture failed: " + ex.Message);
                return;
            }
            RectI rect;
            using (shot)
            using (var sel = new RegionSelectForm(shot, SystemInformation.VirtualScreen, "Select window anchor"))
            {
                bool ok = sel.ShowDialog() == DialogResult.OK;
                if (!ok)
                {
                    WindowState = prevState == FormWindowState.Minimized ? FormWindowState.Normal : prevState;
                    Activate();
                    return;
                }
                rect = sel.Result;
            }
            var p = CurrentProfile;
            string problem = "";
            if (!AnchorBigEnough(rect)) problem = "The box is too small. Drag a larger box over the window frame.";
            else if (p.SlotRect is { IsValid: true } slot && Overlaps(rect, slot)) problem = "The box overlaps the guarded slot. Pick a part of the window frame away from the item.";
            if (problem.Length > 0)
            {
                WindowState = prevState == FormWindowState.Minimized ? FormWindowState.Normal : prevState;
                Activate();
                MessageBox.Show(this, problem);
                return;
            }
            string profName = p.Name;
            sampling = true;
            _btnAnchorSet.Text = "Samplingâ¦";
            _engine.RequestAnchorSample(rect, (r, data) =>
            {
                _btnAnchorSet.Text = "Set window anchorâ¦";
                WindowState = prevState == FormWindowState.Minimized ? FormWindowState.Normal : prevState;
                Activate();
                SetCalibEnabled(true);
                var target = _cfg.Profiles.FirstOrDefault(x => x.Name == profName);
                if (data == null || target == null)
                {
                    MessageBox.Show(this, "Sampling failed: the anchor region could not be captured.");
                    return;
                }
                target.AnchorRect = r;
                target.AnchorSample = data;
                ProfileMatcher.Stamp(target, CurrentScreen());
                if (ReferenceEquals(target, CurrentProfile)) _engine.SetProfile(target);
                SaveConfig();
                UpdateAnchorLabel();
            });
        }
        catch (Exception)
        {
            sampling = false;
            _btnAnchorSet.Text = "Set window anchorâ¦";
            WindowState = prevState == FormWindowState.Minimized ? FormWindowState.Normal : prevState;
            throw;
        }
        finally
        {
            if (!sampling) SetCalibEnabled(true);
        }
    }

    private async Task SampleAsync(bool lit)
    {
        if (_calibBusy) return;
        var p = CurrentProfile;
        if (p.SlotRect is not { IsValid: true })
        {
            MessageBox.Show(this, "Select the slot region first.");
            return;
        }
        SetCalibEnabled(false);
        var btn = lit ? _btnSampleLit : _btnSampleDim;
        string origText = btn.Text;
        try
        {
            _engine.Disarm();
            await Countdown(btn);
            btn.Text = "Sampling…";
            string profName = p.Name;
            _engine.RequestSample(lit, (isLit, data) =>
            {
                btn.Text = origText;
                SetCalibEnabled(true);
                if (data == null)
                {
                    MessageBox.Show(this, "Sampling failed: the slot region could not be captured.");
                    return;
                }
                var target = _cfg.Profiles.FirstOrDefault(x => x.Name == profName);
                if (target == null) return;
                if (isLit) target.LitSample = data; else target.DimSample = data;
                ProfileMatcher.Stamp(target, CurrentScreen());
                SaveConfig();
            });
        }
        catch (Exception)
        {
            btn.Text = origText;
            SetCalibEnabled(true);
            throw;
        }
    }

    private void ToggleMeasure()
    {
        if (_chkMeasure.Checked)
        {
            if (_engine.Gate.State == GateState.Disarmed) ToggleArm();
            if (_engine.Gate.State == GateState.Disarmed && CurrentProfile.LitSample == null)
            {
                _chkMeasure.Checked = false;
                return;
            }
            _engine.StartMeasure();
        }
        else
        {
            _engine.StopMeasure();
        }
    }

    private void ToggleRecording()
    {
        if (_engine.Recording) _engine.StopRecording();
        else _engine.StartRecording(5);
    }

    private void OpenDebugFolder()
    {
        try
        {
            string dir = Path.Combine(AppContext.BaseDirectory, "debug");
            Directory.CreateDirectory(dir);
            Process.Start(new ProcessStartInfo("explorer.exe", "\"" + dir + "\"") { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception)
        {
            _lblRecord.Text = "Could not open the debug folder: " + ex.Message;
        }
    }

    private void ApplySuggestion()
    {
        var snap = _engine.Snapshot;
        if (snap.SuggestedHoldMs is not double hold) return;
        _cfg.Settings.MatchHoldMs = hold;
        _editSettings.MatchHoldMs = hold;
        if (_cfg.Settings.MatchHoldMs >= _cfg.Settings.TimeoutMs) _cfg.Settings.TimeoutMs = hold + 500;
        _editSettings.TimeoutMs = _cfg.Settings.TimeoutMs;
        _grid.Refresh();
        _engine.ApplySettings(_cfg.Settings);
        SaveConfig();
        _lblSuggest.Text = "Applied: match hold = " + hold.ToString("F0", CultureInfo.InvariantCulture) + " ms";
    }

    // ------------------------------------------------------------------ settings

    private void SaveSettings()
    {
        var s = _editSettings;
        var bad = new List<string>();
        foreach (var (name, spec) in new[] { ("Arm", s.HotkeyArm), ("Unlock", s.HotkeyUnlock), ("Calibrate", s.HotkeyCalibrate), ("Overlay", s.HotkeyOverlay), ("Presets", s.HotkeyPresets) })
            if (!HotkeySpec.TryParse(spec, out _, out _)) bad.Add(name + " hotkey '" + spec + "'");
        if (bad.Count > 0)
        {
            MessageBox.Show(this, "Invalid: " + string.Join(", ", bad), "AltGuard");
            return;
        }
        if (!_cfg.Profiles.Any(p => p.Name == s.ActiveProfile)) s.ActiveProfile = _cfg.Settings.ActiveProfile;
        if (s.PollIntervalMs < 1) s.PollIntervalMs = 1;
        s.MatchSoundVolume = Math.Clamp(s.MatchSoundVolume, 0, 100);
        if (!(s.MatchLockMs >= 0)) s.MatchLockMs = 0;
        s.MatchSoundFile ??= "";
        // Runtime state owned by the window, not editable here: keep the live values.
        s.WindowBounds = _cfg.Settings.WindowBounds;
        s.WindowMaximized = _cfg.Settings.WindowMaximized;
        s.TrayHintShown = _cfg.Settings.TrayHintShown;
        _cfg.Settings = s.Clone();
        _editSettings = s.Clone();
        ShowSettingsObject();
        SyncQuickSettings();
        RefreshProfileCombo();
        PushAll();
        RegisterHotkeys();
        SaveConfig();
        if (_hotkeyError.Length > 0) MessageBox.Show(this, "Hotkey problem: " + _hotkeyError, "AltGuard");
    }

    // ------------------------------------------------------------------ periodic UI refresh

    private void Tick()
    {
        if (_closing) return;
        var s = _engine.Snapshot;
        double lockFraction = double.NaN;
        if (s.State == GateState.Locked && _engine.Gate.Options.MatchLockMs > 0)
            lockFraction = 1 - (Clock.NowMs() - _engine.Gate.LockedAtMs) / _engine.Gate.Options.MatchLockMs;
        if (!double.IsNaN(lockFraction)) lockFraction = Math.Clamp(lockFraction, 0, 1);
        UpdateStatus(s, lockFraction);

        var prof = CurrentProfile;
        Rectangle? slot = prof.SlotRect is { IsValid: true } r ? new Rectangle(r.X, r.Y, r.W, r.H) : null;
        double now = Clock.NowMs();
        _tray?.Update(s.State, s.Idle, s.Fault);
        UpdateIdleHint(s, prof, now);
        if (!Equals(_hookSlot, prof.SlotRect))
        {
            _hookSlot = prof.SlotRect;
            _hook.SetSlot(_hookSlot);
        }
        if (now - _lastForegroundRefresh >= 1000)
        {
            _lastForegroundRefresh = now;
            _hook.Foreground.Refresh(); // backstop for the WinEvent notification
        }
        Rectangle? tip = prof.TooltipRect is { IsValid: true } tr ? new Rectangle(tr.X, tr.Y, tr.W, tr.H) : null;
        var position = _cfg.Settings.OverlayPosition;
        UpdateSetupUi();
        if (_wizard is { } w && (w.Active || (w.Step == WizardStep.Done && now < _doneUntil)))
        {
            NativeMethods.GetCursorPos(out var pt);
            _overlay.ShowInstruction(w.Message, w.Step == WizardStep.Slot ? null : slot, slot, tip, new Point(pt.X, pt.Y), position);
        }
        else if (now < _overlayUntil)
        {
            NativeMethods.GetCursorPos(out var pt);
            _overlay.ShowInstruction(_overlayMsg, slot, slot, tip, new Point(pt.X, pt.Y), position);
        }
        else
        {
            _overlay.UpdateState(s.State, s.Idle, s.Fault, slot, tip, position, _cfg.Settings.ShowOverlay, lockFraction);
        }
        if (!_captureExclusionLogged && _overlay.CaptureExcluded is bool ex)
        {
            _captureExclusionLogged = true;
            _engine.Log.Add(now, s.State.ToString(), "", 0, 0, "capture exclusion overlay: " + (ex ? "on" : "unavailable (placement keeps it clear of the capture regions)"));
        }

        if (!Visible || WindowState == FormWindowState.Minimized) return;
        if (_tabs.Selected == _tabCalib) UpdateCalibration(s, prof);
        else if (_tabs.Selected == _tabLog) UpdateLog();
    }

    private string HotkeyText(string spec) => spec;

    private void UpdateStatus(EngineSnapshot s, double lockFraction)
    {
        var st = _cfg.Settings;
        string unlock = UnlockMouseButtonText.UnlockHint(HotkeyText(st.HotkeyUnlock), st.UnlockMouseButton), arm = HotkeyText(st.HotkeyArm);
        bool idleCard = s.State == GateState.Arming ? s.Idle : s.State == GateState.Fault && s.Fault == FaultReason.Unreadable;
        string text = s.State switch
        {
            GateState.Disarmed => "DISARMED",
            GateState.Open => "ARMED - OPEN",
            GateState.Arming => s.Idle ? "IDLE - hover the item" : "SETTLING (arming)",
            GateState.Waiting or GateState.ClickPending => "WAITING",
            GateState.Settling => "SETTLING",
            GateState.Locked => "LOCKED - MATCH (press " + unlock + ")",
            GateState.Released => "MATCH RELEASED",
            GateState.Paused => "PAUSED - window closed",
            _ => "UNKNOWN - " + ClickGate.FaultMessage(s.Fault, unlock),
        };
        double lockMs = _engine.Gate.Options.MatchLockMs;
        string word, reason;
        switch (s.State)
        {
            case GateState.Disarmed:
                word = "DISARMED";
                reason = CurrentProfile.IsCalibrated() ? "Clicks pass. Press " + arm + " to arm." : "Clicks pass. Not set up yet - press " + HotkeyText(st.HotkeyCalibrate) + " in game.";
                break;
            case GateState.Open: word = "ARMED - OPEN"; reason = "The next click passes."; break;
            case GateState.Arming:
                if (s.Idle) { word = "IDLE"; reason = "Hover the item with your orb to resume (clicks blocked)"; }
                else { word = "ARMING"; reason = "Reading the slot..."; }
                break;
            case GateState.Waiting:
            case GateState.ClickPending: word = "WAITING"; reason = "Waiting for the server update..."; break;
            case GateState.Settling: word = "SETTLING"; reason = "Checking the item before the next click..."; break;
            case GateState.Locked:
                word = "MATCH";
                reason = lockMs > 0
                    ? "Item matches - clicks blocked for " + (lockMs / 1000).ToString("0.0", CultureInfo.InvariantCulture) + " s (" + unlock + " releases)."
                    : "Item matches - clicks blocked until you press " + unlock + ".";
                break;
            case GateState.Paused: word = "PAUSED"; reason = "Window closed - clicks pass away from the item. Resumes when the window opens again."; break;
            case GateState.Released: word = "MATCH RELEASED"; reason = "Clicks pass. Re-arms when the slot reads non-match (" + arm + " disarms)."; break;
            default:
                word = s.Fault == FaultReason.Unreadable ? "IDLE" : "BLOCKED";
                reason = ClickGate.FaultMessage(s.Fault, unlock);
                break;
        }
        if (Clock.NowMs() < _cardNoticeUntil) reason = _cardNotice;
        else if (s.State == GateState.Disarmed && _screenMsg.Length > 0) reason = _screenMsg;
        string alert = (_hotkeyError.Length > 0 ? "hotkey: " + _hotkeyError : "")
            + (_hook.Installed ? "" : (_hotkeyError.Length > 0 ? "  " : "") + "[HOOK NOT INSTALLED]")
            + (s.EngineError != null && s.State != GateState.Disarmed ? "  [engine error]" : "");
        string counters = "passed " + s.Passed + "   swallowed " + s.Swallowed + "   stale " + s.StaleSwallows;
        string timing = _lastTiming.Length > 0 ? "last: " + _lastTiming : "";
        _card.Set(idleCard ? Theme.Muted : Theme.StateColor(s.State), s.State == GateState.Released, word, reason, timing, counters, alert, lockFraction);

        if (text != _shownText || s.State != _shownState)
        {
            _shownText = text;
            _shownState = s.State;
            _tips.SetToolTip(_card, text);
            _btnArm.Text = (s.State == GateState.Disarmed ? "Arm (" : "Disarm (") + st.HotkeyArm + ")";
            _btnUnlock.Text = "Unlock (" + unlock + ")";
            Text = "AltGuard - " + text;
        }
    }

    private void UpdateCalibration(EngineSnapshot s, CalibrationProfile prof)
    {
        var c = CultureInfo.InvariantCulture;
        _lblReading.Text = "Slot: " + s.Reading.Class + "  confidence " + s.Reading.Confidence.ToString("F2", c) + (s.CaptureOk ? "" : "   (capture failed)");
        _lblDist.Text = "dLit " + s.Reading.DistLit.ToString("F1", c) + "   dDim " + s.Reading.DistDim.ToString("F1", c);

        var lit = prof.LitSample?.ToBuffer();
        var dim = prof.DimSample?.ToBuffer();
        SlotClassifier? mc = null;
        if (lit != null && dim != null && lit.Width == dim.Width && lit.Height == dim.Height)
        {
            mc = prof.BuildClassifier(_cfg.Settings)!;
            double sep = mc.Separation;
            string warn = "";
            if (sep < 8) warn = "   WARNING: too similar, classification will be unreliable";
            else if (mc.MaskMode != "border") warn = "   WARNING: no highlight border found - select the whole slot including its frame, and take samples with the same hover state";
            _lblSep.Text = "Mask: " + mc.MaskMode + ", " + mc.MaskPixelCount + " px   Sample separation: " + sep.ToString("F1", c) + warn;
            _lblSep.ForeColor = warn.Length > 0 ? Theme.StateBlocked : Theme.Text;
            double ov = mc.EnvelopeOverlapPercent;
            bool bad = ov > 10;
            _lblEnv.Text = "Envelope overlap: " + ov.ToString("F1", c) + " %"
                + (bad ? "   WARNING: pulse overlaps match/non-match - resample or lower EnvelopeMargin" : "");
            _lblEnv.ForeColor = bad ? Theme.StateBlocked : Theme.Text;
        }
        else
        {
            _lblSep.Text = "Sample separation: (need both LIT and DIM samples of the current region size)";
            _lblSep.ForeColor = Theme.Text;
            _lblEnv.Text = "Envelope overlap: -";
            _lblEnv.ForeColor = Theme.Text;
        }
        var st = s.Stability;
        if (st.Frames == 0)
        {
            _lblStab.Text = "Stability (3 s): no data";
            _lblStab.ForeColor = Theme.Text;
        }
        else
        {
            _lblStab.Text = "Stability (3 s): min conf " + st.MinConfidence.ToString("F2", c) + ", max dist " + st.MaxDist.ToString("F1", c)
                + ", unknown " + st.Unknown + "/" + st.Frames;
            _lblStab.ForeColor = st.Unknown > 0 ? Theme.StateBlocked : Theme.Text;
        }
        var slotImg = s.SlotPreview;
        if (_chkShowMask.Checked && mc != null && slotImg != null && slotImg.Width == mc.Width && slotImg.Height == mc.Height)
        {
            slotImg = slotImg.Clone();
            byte[] px = slotImg.Bgra;
            foreach (int p in mc.MaskPixels)
            {
                int i = p * 4;
                px[i] = (byte)((px[i] + 255) / 2);
                px[i + 1] = (byte)(px[i + 1] / 2);
                px[i + 2] = (byte)((px[i + 2] + 255) / 2);
            }
        }
        _slotBox.SetBuffer(slotImg);
        _tipBox.SetBuffer(s.TooltipPreview);
        _lblChange.Text = "Tooltip change score " + s.ChangeScore.ToString("F2", c) + "%   capture " + s.CaptureMs.ToString("F1", c) + " ms";
        UpdateAnchorLabel();
        _lblRects.Text = "Slot " + (prof.SlotRect is { } a ? a.X + "," + a.Y + " " + a.W + "x" + a.H : "not set")
            + "    Tooltip " + (prof.TooltipRect is { } b ? b.X + "," + b.Y + " " + b.W + "x" + b.H : "not set")
            + "    LIT " + (prof.LitSample != null ? "sampled" : "missing") + "    DIM " + (prof.DimSample != null ? "sampled" : "missing");

        if (_lstFlash.Items.Count != s.FlashSamples.Length)
        {
            _lstFlash.Items.Clear();
            foreach (var d in s.FlashSamples) _lstFlash.Items.Add(d.ToString("F0", c) + " ms");
        }
        if (s.SuggestedHoldMs is double h)
        {
            _lblSuggest.Text = "Suggested hold: " + h.ToString("F0", c) + " ms";
            _btnApplySuggest.Enabled = true;
        }
        else
        {
            _btnApplySuggest.Enabled = false;
        }
        if (!s.Measuring && _chkMeasure.Checked) _chkMeasure.Checked = false;
        _btnRecord.Text = _engine.Recording ? "Stop recording" : "Record next 5 clicks";
        _lblRecord.Text = _engine.RecorderStatus;
        var o = _engine.Gate.Options;
        double learned = prof.ObservedHighlightLagMs;
        double floor = Math.Max(_cfg.Settings.TooltipSettleMs, learned > 0 ? learned + GateOptions.HighlightLagMarginMs : 0);
        _lblLag.Text = "Learned lag " + learned.ToString("F0", c) + " ms   settle floor " + floor.ToString("F0", c) + " ms   (stable frames " + o.TooltipStableFrames + ")";
    }

    private void UpdateLog()
    {
        double now = Clock.NowMs();
        if (now - _lastLogRefresh < 250) return;
        _lastLogRefresh = now;
        var entries = _engine.Log.Snapshot();
        var last = entries.Length > 0 ? entries[^1] : null;
        if (ReferenceEquals(last, _lastLogEntry) && entries.Length == _lastLogCount) return;
        _lastLogEntry = last;
        _lastLogCount = entries.Length;
        int start = Math.Max(0, entries.Length - 300);
        var sb = new System.Text.StringBuilder();
        for (int i = start; i < entries.Length; i++) sb.AppendLine(entries[i].Format());
        _logBox.Text = sb.ToString();
        _logBox.SelectionStart = _logBox.TextLength;
        _logBox.ScrollToCaret();
    }
}

