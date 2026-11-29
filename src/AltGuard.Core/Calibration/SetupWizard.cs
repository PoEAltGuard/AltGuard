using AltGuard.Core.Config;
using AltGuard.Core.Imaging;

namespace AltGuard.Core.Calibration;

public enum WizardStep { Idle, Slot, Lit, Dim, Finish, Done }

/// <summary>
/// Pure step logic of the guided setup. The UI performs the side effects (capture, sampling, saving) and reports
/// the outcome; the wizard decides the next step and the instruction text shown on the overlay.
/// </summary>
public sealed class SetupWizard
{
    public const double MinSeparation = 8;
    public const double MaxEnvelopeOverlapPercent = 10;

    private readonly string _setupKey, _armKey, _cancelKey;
    private CalibrationProfile? _previous;
    private string _notice = "";
    private string _doneText = "";

    public SetupWizard(string setupKey, string armKey, string cancelKey)
    {
        _setupKey = setupKey;
        _armKey = armKey;
        _cancelKey = cancelKey;
    }

    public WizardStep Step { get; private set; } = WizardStep.Idle;

    /// <summary>True while a sampling run is in progress; the setup hotkey is ignored then.</summary>
    public bool Busy { get; private set; }

    public bool Active => Step is WizardStep.Slot or WizardStep.Lit or WizardStep.Dim or WizardStep.Finish;

    /// <summary>Text for the overlay.</summary>
    public string Message
    {
        get
        {
            if (Step == WizardStep.Done) return _doneText;
            if (!Active) return "";
            if (Busy) return "Sampling… hold still";
            string main = Step switch
            {
                WizardStep.Slot => "Setup 1/4 – Pick up your crafting orb (right-click it) and hover the item in your stash. Press " + _setupKey + ".",
                WizardStep.Lit => "Setup 2/4 – Type a word from the item's name into the stash search so the item lights up. Keep hovering with the orb. Press " + _setupKey + ".",
                WizardStep.Dim => "Setup 3/4 – Now type zzz into the search so the item doesn't match. Keep hovering. Press " + _setupKey + ".",
                _ => "Setup 4/4 – Paste your regex into the stash search (use Copy in AltGuard) and press " + _setupKey + " to finish.",
            };
            main += "\n(" + _cancelKey + " cancels setup)";
            return _notice.Length > 0 ? _notice + "\n\n" + main : main;
        }
    }

    /// <summary>Begins at step 1. <paramref name="previous"/> is the profile to restore on cancel.</summary>
    public void Start(CalibrationProfile? previous)
    {
        _previous = previous?.Clone();
        _notice = "";
        _doneText = "";
        Busy = false;
        Step = WizardStep.Slot;
    }

    /// <summary>Cancels and returns the profile to restore (null when there was none).</summary>
    public CalibrationProfile? Cancel()
    {
        var prev = _previous;
        _previous = null;
        _notice = "";
        Busy = false;
        Step = WizardStep.Idle;
        return prev;
    }

    /// <summary>Step 1 result: the detected slot rectangle, or null when detection failed.</summary>
    public void OnSlotResult(RectI? slot)
    {
        if (Step != WizardStep.Slot) return;
        if (slot is not { IsValid: true })
        {
            _notice = "Couldn't find the item slot. Hover the item with the orb on your cursor and press " + _setupKey + " again.";
            return;
        }
        _notice = "";
        Step = WizardStep.Lit;
    }

    /// <summary>
    /// The PoE tooltip of a hovered stash item sits directly above the item, its mod lines just above the slot.
    /// Returns the band above the slot (300x120, centred on the slot); when fewer than 40 px remain above the slot
    /// (item at the top of the screen) the band to the right of the slot, and when that is narrower than 100 px the
    /// band to the left. Always clamped to the virtual screen.
    /// </summary>
    public static RectI TooltipBandFor(RectI slot, RectI virtualScreen)
    {
        int cx = slot.X + slot.W / 2;
        var above = RectOps.Clamp(new RectI(cx - 150, slot.Y - 124, 300, 120), virtualScreen);
        if (above.W > 0 && above.H >= 40) return above;
        var right = RectOps.Clamp(new RectI(slot.X + slot.W + 4, slot.Y, 300, 120), virtualScreen);
        if (right.W >= 100 && right.H > 0) return right;
        var left = RectOps.Clamp(new RectI(slot.X - 304, slot.Y, 300, 120), virtualScreen);
        return left.W > right.W ? left : right;
    }

    /// <summary>Step 4 result: the tooltip band could not be captured. Stays on the final step with an explanation.</summary>
    public void OnTooltipUnreadable()
    {
        if (Step != WizardStep.Finish) return;
        _notice = "Couldn't read the tooltip area above the item. Keep hovering the item and press " + _setupKey + " again.";
    }

    /// <summary>Marks the start of a sampling run (steps 2 and 3).</summary>
    public void BeginSampling()
    {
        if (Step is WizardStep.Lit or WizardStep.Dim) Busy = true;
    }

    /// <summary>The slot could not be captured during sampling; stay on the same step.</summary>
    public void OnSampleFailed()
    {
        if (!Busy) return;
        Busy = false;
        _notice = "Couldn't read the screen. Keep hovering the item and press " + _setupKey + " again.";
    }

    public void OnLitSampled()
    {
        if (Step != WizardStep.Lit || !Busy) return;
        Busy = false;
        _notice = "";
        Step = WizardStep.Dim;
    }

    /// <summary>Step 3 result: null when validation passed, otherwise the plain-language reason (returns to step 2).</summary>
    public void OnDimSampled(string? validationError)
    {
        if (Step != WizardStep.Dim || !Busy) return;
        Busy = false;
        if (validationError == null)
        {
            _notice = "";
            Step = WizardStep.Finish;
        }
        else
        {
            _notice = validationError + " Going back to step 2.";
            Step = WizardStep.Lit;
        }
    }

    /// <summary>Step 4: finish. <paramref name="itemCurrentlyLit"/> adds a hint when the regex already matches.</summary>
    public void OnFinish(bool itemCurrentlyLit)
    {
        if (Step != WizardStep.Finish) return;
        _notice = "";
        _previous = null;
        _doneText = "Setup complete – press " + _armKey + " to arm" + (itemCurrentlyLit ? " (your item already matches!)" : "");
        Step = WizardStep.Done;
    }

    /// <summary>Checks the calibration built from both samples; returns null when fine, else a plain-language reason.</summary>
    public static string? Validate(SlotClassifier? classifier, SlotClass latest)
    {
        if (classifier == null)
            return "The two samples could not be compared.";
        if (classifier.Separation < MinSeparation)
            return "LIT and DIM look the same – did the search change between the two steps?";
        if (classifier.MaskMode != "border")
            return "Couldn't find the item's highlight border – keep the orb on your cursor and hover the item in both steps.";
        if (classifier.EnvelopeOverlapPercent > MaxEnvelopeOverlapPercent)
            return "The highlight flickers too much to tell apart – keep still and hover the item the whole time.";
        if (latest != SlotClass.Dim)
            return "The item doesn't look unhighlighted now – is the search really not matching it?";
        return null;
    }
}
