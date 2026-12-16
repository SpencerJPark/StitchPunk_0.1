using UnityEngine;

// Written by PlayerInputManager, read by BuildBarPresenter: whether the build-bar key (Space) is down in build mode.
public static class BuildBarInputState
{
    public static bool IsKeyHeld { get; private set; }

    public static void SetKeyHeld(bool keyHeld)
    {
        IsKeyHeld = keyHeld;
    }

    // Enter Play Mode without a domain reload keeps statics: start every session lowered.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        IsKeyHeld = false;
    }
}
