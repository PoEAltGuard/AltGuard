namespace AltGuard.Core.Gate;

public sealed class GateOptions
{
    /// <summary>Safety margin added to the learned highlight lag when computing the settle floor (ms).</summary>
    public const double HighlightLagMarginMs = 60;

    public double MatchHoldMs { get; set; } = 250;
    public double TimeoutMs { get; set; } = 1500;
    /// <summary>How long a match blocks clicks before the gate releases (ms). 0 = stay locked until the unlock hotkey.</summary>
    public double MatchLockMs { get; set; } = 1200;
    public int ConfirmFrames { get; set; } = 2;
    public double TooltipSettleMs { get; set; } = 40;
    /// <summary>Consecutive frames the tooltip must be unchanged (frame to frame) before the gate may reopen.</summary>
    public int TooltipStableFrames { get; set; } = 2;
    /// <summary>Largest delay seen between the first tooltip change and the first LIT frame of a match (ms, 0 = none yet).</summary>
    public double ObservedHighlightLagMs { get; set; }
    public double StaleFrameMs { get; set; } = 250;
    /// <summary>The gate may pause when the window anchor disappears (set by the engine: setting on and an anchor configured).</summary>
    public bool PauseEnabled { get; set; }
    /// <summary>How long the slot must read Unknown with the anchor absent before the gate pauses (ms).</summary>
    public double PauseDelayMs { get; set; } = 500;
    /// <summary>While paused: how long the cursor must have rested near the item before a click there may pass (ms).</summary>
    public double PauseHoverSettleMs { get; set; } = 100;

    /// <summary>max(TooltipSettleMs, ObservedHighlightLagMs + margin): minimum time from the first tooltip change to reopening.</summary>
    public double EffectiveSettleMs
        => Math.Max(TooltipSettleMs, ObservedHighlightLagMs > 0 ? ObservedHighlightLagMs + HighlightLagMarginMs : 0);

    public GateOptions Clone() => (GateOptions)MemberwiseClone();

    /// <summary>Clamps values to a safe consistent range (MatchHoldMs below TimeoutMs, ConfirmFrames at least 1).</summary>
    public void Validate()
    {
        if (ConfirmFrames < 1) ConfirmFrames = 1;
        if (TooltipStableFrames < 1) TooltipStableFrames = 1;
        if (TimeoutMs < 100) TimeoutMs = 100;
        if (MatchHoldMs < 1) MatchHoldMs = 1;
        if (MatchHoldMs >= TimeoutMs) MatchHoldMs = TimeoutMs - 1;
        if (!(TooltipSettleMs >= 0)) TooltipSettleMs = 0;
        if (!(ObservedHighlightLagMs >= 0)) ObservedHighlightLagMs = 0;
        if (!(MatchLockMs >= 0)) MatchLockMs = 0;
        if (StaleFrameMs < 10) StaleFrameMs = 10;
        if (!(PauseDelayMs >= 0)) PauseDelayMs = 0;
        if (!(PauseHoverSettleMs >= 0)) PauseHoverSettleMs = 0;
    }
}
