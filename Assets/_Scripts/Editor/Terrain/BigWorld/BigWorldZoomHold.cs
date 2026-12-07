#if UNITY_EDITOR
using System.Reflection;
using UnityEditor;
using UnityEngine;

// Holds the strategic zoom at a chosen mix in play mode so a measuring tool can sample it. The view toggle steps the mix toward its
// target every frame; while held, the profile's transition time is made so long that the step is nil.
public static class BigWorldZoomHold
{
    private const float HeldTransitionSeconds = 1000000000f;

    private static StrategicZoomProfile heldProfile;
    private static float originalTransitionSeconds;

    public static bool IsHolding => heldProfile != null;

    public static bool BeginHold()
    {
        if (IsHolding)
            return true;
        StrategicViewToggle viewToggle = Object.FindFirstObjectByType<StrategicViewToggle>();
        if (viewToggle == null)
            return false;
        FieldInfo profileField = typeof(StrategicViewToggle).GetField("zoomProfile", BindingFlags.NonPublic | BindingFlags.Instance);
        StrategicZoomProfile profile = profileField.GetValue(viewToggle) as StrategicZoomProfile;
        if (profile == null)
            return false;

        heldProfile = profile;
        originalTransitionSeconds = profile.transitionSeconds;
        profile.transitionSeconds = HeldTransitionSeconds;
        // The profile is a shared asset: a value left behind by an interrupted run would survive Play mode.
        EditorApplication.playModeStateChanged += RestoreWhenLeavingPlayMode;
        return true;
    }

    public static void SetMix(float mix01)
    {
        PropertyInfo mixProperty = typeof(StrategicZoomState).GetProperty("Mix01", BindingFlags.Public | BindingFlags.Static);
        mixProperty.GetSetMethod(true).Invoke(null, new object[] { Mathf.Clamp01(mix01) });
    }

    public static void EndHold()
    {
        if (!IsHolding)
            return;
        heldProfile.transitionSeconds = originalTransitionSeconds;
        heldProfile = null;
        EditorApplication.playModeStateChanged -= RestoreWhenLeavingPlayMode;
    }

    private static void RestoreWhenLeavingPlayMode(PlayModeStateChange change)
    {
        if (change == PlayModeStateChange.ExitingPlayMode)
            EndHold();
    }
}
#endif
