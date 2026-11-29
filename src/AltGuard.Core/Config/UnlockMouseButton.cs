namespace AltGuard.Core.Config;

/// <summary>Mouse button that unlocks the gate (same as the unlock hotkey) when pressed over the guarded slot while MATCH or BLOCKED shows.</summary>
public enum UnlockMouseButton
{
    None,
    Right,
    Middle,
    XButton1,
    XButton2,
}

public static class UnlockMouseButtonText
{
    /// <summary>Short name used next to the unlock hotkey ("F7 / Right-click"); empty for None.</summary>
    public static string Name(UnlockMouseButton b) => b switch
    {
        UnlockMouseButton.Right => "Right-click",
        UnlockMouseButton.Middle => "Middle-click",
        UnlockMouseButton.XButton1 => "Mouse button 4",
        UnlockMouseButton.XButton2 => "Mouse button 5",
        _ => "",
    };

    /// <summary>The unlock hotkey, followed by " / button" when a mouse button is configured.</summary>
    public static string UnlockHint(string hotkey, UnlockMouseButton b)
        => b == UnlockMouseButton.None ? hotkey : hotkey + " / " + Name(b);
}
