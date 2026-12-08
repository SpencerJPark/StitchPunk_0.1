#if UNITY_EDITOR
using System;
using System.Reflection;
using UnityEditor;
using UnityEditorInternal;

// Keeps the Editor working while another application has focus, so an agent never has to pull Unity to the front.
// Unfocused, edit mode ticks at about 10 Hz, repaints nothing and never runs EditorApplication.delayCall (measured 2026-12-07);
// play mode is unaffected. From execute_code: BackgroundEditorPump.KeepAwakeForMinutes(30).
[InitializeOnLoad]
public static class BackgroundEditorPump
{
    private const string AwakeUntilSessionKey = "BackgroundEditorPump.AwakeUntilUtcTicks";
    private const string AlwaysAwakePreferenceKey = "StitchPunk.BackgroundEditorPump.AlwaysAwake";
    private const string AlwaysAwakeMenuPath = "Stitch Punk/Dev/Keep Editor Awake In Background";

    private static readonly MethodInfo callDelayFunctionsMethod =
        typeof(EditorApplication).GetMethod("Internal_CallDelayFunctions", BindingFlags.Static | BindingFlags.NonPublic);

    static BackgroundEditorPump()
    {
        EditorApplication.update += PumpWhileUnfocused;
    }

    public static string KeepAwakeForMinutes(double minutes)
    {
        DateTime awakeUntil = DateTime.UtcNow.AddMinutes(minutes);
        SessionState.SetString(AwakeUntilSessionKey, awakeUntil.Ticks.ToString());
        return "awake in the background until " + awakeUntil.ToLocalTime().ToString("HH:mm:ss");
    }

    public static void StopKeepingAwake()
    {
        SessionState.EraseString(AwakeUntilSessionKey);
    }

    public static bool IsKeepingAwake
    {
        get
        {
            if (EditorPrefs.GetBool(AlwaysAwakePreferenceKey, false)) return true;
            long awakeUntilTicks;
            if (!long.TryParse(SessionState.GetString(AwakeUntilSessionKey, ""), out awakeUntilTicks)) return false;
            return DateTime.UtcNow.Ticks < awakeUntilTicks;
        }
    }

    [MenuItem(AlwaysAwakeMenuPath)]
    private static void ToggleAlwaysAwake()
    {
        EditorPrefs.SetBool(AlwaysAwakePreferenceKey, !EditorPrefs.GetBool(AlwaysAwakePreferenceKey, false));
    }

    [MenuItem(AlwaysAwakeMenuPath, true)]
    private static bool ToggleAlwaysAwakeValidate()
    {
        Menu.SetChecked(AlwaysAwakeMenuPath, EditorPrefs.GetBool(AlwaysAwakePreferenceKey, false));
        return true;
    }

    private static void PumpWhileUnfocused()
    {
        if (InternalEditorUtility.isApplicationActive || !IsKeepingAwake) return;
        // Asking for the next tick and a repaint from inside this one lifts the unfocused rate from about 10 Hz to about 50 Hz.
        EditorApplication.QueuePlayerLoopUpdate();
        InternalEditorUtility.RepaintAllViews();
        // Unity only drains delayCall when it has focus; draining it here is the same call Unity makes itself.
        if (!EditorApplication.isPlaying && callDelayFunctionsMethod != null) callDelayFunctionsMethod.Invoke(null, null);
    }
}
#endif
