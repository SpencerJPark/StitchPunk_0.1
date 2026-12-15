using UnityEngine;

// PlayerInputManager writes it (Space held in ControlUnits, Shift, wheel while the bar is up); RaiseBarPresenter reads it.
public static class RaiseBarInputState
{
    public static bool IsBarHeld { get; private set; }
    public static bool IsMultiRaiseModifierHeld { get; private set; }

    // Wheel notches taken from the camera zoom while the bar is up: +1 per notch up, -1 per notch down.
    private static int pendingScrollNotches;

    public static void SetHeld(bool barHeld, bool multiRaiseModifierHeld)
    {
        IsBarHeld = barHeld;
        IsMultiRaiseModifierHeld = barHeld && multiRaiseModifierHeld;
        if (!barHeld)
            pendingScrollNotches = 0;
    }

    public static void AddScrollNotch(float wheelValue)
    {
        if (wheelValue > 0f)
            pendingScrollNotches++;
        else if (wheelValue < 0f)
            pendingScrollNotches--;
    }

    public static int ConsumeScrollNotches()
    {
        int notches = pendingScrollNotches;
        pendingScrollNotches = 0;
        return notches;
    }

    // Enter Play Mode without a domain reload keeps statics: start every session lowered.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        IsBarHeld = false;
        IsMultiRaiseModifierHeld = false;
        pendingScrollNotches = 0;
    }
}
