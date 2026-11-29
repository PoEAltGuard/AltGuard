using AltGuard.Core.Config;
using AltGuard.Native;

namespace AltGuard.Input;

/// <summary>Registers global hotkeys on a window handle; the owner forwards WM_HOTKEY to <see cref="Dispatch"/>.</summary>
internal sealed class HotkeyManager
{
    public const int IdArm = 1, IdUnlock = 2, IdCalibrate = 3, IdOverlay = 4, IdPresets = 5;

    private readonly Dictionary<int, Action> _actions = new();
    private IntPtr _hwnd;

    public void Bind(int id, Action action) => _actions[id] = action;

    /// <summary>Unregisters and re-registers all hotkeys. Returns a description of failures (empty when all succeeded).</summary>
    public string Register(IntPtr hwnd, Settings s)
    {
        UnregisterAll();
        _hwnd = hwnd;
        var errors = new List<string>();
        Reg(IdArm, "Arm", s.HotkeyArm, errors);
        Reg(IdUnlock, "Unlock", s.HotkeyUnlock, errors);
        Reg(IdCalibrate, "Calibrate", s.HotkeyCalibrate, errors);
        Reg(IdOverlay, "Overlay", s.HotkeyOverlay, errors);
        Reg(IdPresets, "Presets", s.HotkeyPresets, errors);
        return string.Join("; ", errors);
    }

    private void Reg(int id, string name, string spec, List<string> errors)
    {
        if (!HotkeySpec.TryParse(spec, out uint mods, out int vk))
        {
            errors.Add(name + ": invalid hotkey '" + spec + "'");
            return;
        }
        if (!NativeMethods.RegisterHotKey(_hwnd, id, mods | NativeMethods.MOD_NOREPEAT, (uint)vk))
            errors.Add(name + ": '" + spec + "' is already in use by another program");
    }

    public void UnregisterAll()
    {
        if (_hwnd == IntPtr.Zero) return;
        for (int id = IdArm; id <= IdPresets; id++) NativeMethods.UnregisterHotKey(_hwnd, id);
    }

    public bool Dispatch(int id)
    {
        if (_actions.TryGetValue(id, out var a))
        {
            a();
            return true;
        }
        return false;
    }
}
