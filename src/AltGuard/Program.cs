using AltGuard.Core.Config;
using AltGuard.Core.Gate;
using AltGuard.Core.Logging;
using AltGuard.Engine;
using AltGuard.Input;
using AltGuard.Native;
using AltGuard.UI;

namespace AltGuard;

internal static class Program
{
    private static GuardEngine? _engine;
    private static DecisionLog? _log;

    [STAThread]
    private static void Main(string[] args)
    {
        using var mutex = new Mutex(true, @"Local\AltGuard.SingleInstance", out bool created);
        if (!created)
        {
            MessageBox.Show("AltGuard is already running.", "AltGuard");
            return;
        }

        // Fallback in case the manifest/project DPI mode did not apply (-4 = PER_MONITOR_AWARE_V2).
        NativeMethods.SetProcessDpiAwarenessContext(new IntPtr(-4));
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        ApplicationConfiguration.Initialize();
        var uiContext = new WindowsFormsSynchronizationContext();
        SynchronizationContext.SetSynchronizationContext(uiContext);

        string baseDir = AppContext.BaseDirectory;
        string cfgPath = Path.Combine(baseDir, "altguard.json");
        string logPath = Path.Combine(baseDir, "altguard.log");

        var cfg = ConfigStore.Load(cfgPath);
        var log = new DecisionLog();
        _log = log;
        var gate = new ClickGate();
        var engine = new GuardEngine(gate, log, logPath, uiContext);
        _engine = engine;

        // Engine/UI crashes must never silently open the gate: fault and keep swallowing until the user disarms.
        Application.ThreadException += (_, e) => OnFatal(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => OnFatal(e.ExceptionObject as Exception);

        var hook = new MouseHook(gate, engine.ClickEvent);
        hook.Configure(cfg.Settings.GateOnlyOnPoeWindow, cfg.Settings.PoeWindowClass, cfg.Settings.GuardOnlyWhenGameActive, cfg.Settings.UnlockMouseButton);
        engine.ApplySettings(cfg.Settings);
        engine.Start();
        hook.Start();

        // "--tab <presets|calibration|settings|log>" only picks the tab shown at start (used for screenshots).
        string? startTab = null;
        int ti = Array.IndexOf(args, "--tab");
        if (ti >= 0 && ti + 1 < args.Length) startTab = args[ti + 1];
        using var form = new MainForm(cfg, cfgPath, logPath, engine, hook, startTab);
        Application.Run(form);

        hook.Stop();
        engine.Dispose();
    }

    private static void OnFatal(Exception? ex)
    {
        try
        {
            _log?.Add(Clock.NowMs(), "Fault", "", 0, 0, "UNHANDLED EXCEPTION " + ex);
            _engine?.EmergencyFault("unhandled exception");
            _log?.FlushToFile(Path.Combine(AppContext.BaseDirectory, "altguard.log"));
        }
        catch (Exception)
        {
            // Nothing more can be done; the gate keeps its current (blocking) state.
        }
    }
}

