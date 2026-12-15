using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.TextCore.Text;

// Unity 6.5 leaks its OS fallback font assets on every domain reload. TextSettings keeps them in a list that is not
// serialized (m_FallbackOSFontAssets), so after a reload it builds a fresh set and the old copies (hidden, never saved)
// stay alive in native memory with nothing pointing at them: 16 a reload here (8 OS fonts x 2 text settings), 1,072
// after a nine-hour session on 2026-12-14. See Vault/Code/Gotchas.md, "Unity leaks its OS fallback fonts on every reload".
//
// A few seconds after each reload this destroys a hidden runtime FontAsset only when both hold:
//   - nothing reachable from any TextSettings (default, fallback lists, OS fallback list, each font's own fallback
//     table) or from a static field in the TextCore assembly holds it, and
//   - a reachable font with the same name exists, so it is a stale copy of a font that has already been rebuilt.
// Its atlas textures and material go with it when they are hidden too and no live font shares them.
// Stitch Punk > Dev > Free Leaked Fallback Fonts turns it off; "... Now" runs it once and reports.
[InitializeOnLoad]
public static class LeakedFallbackFontCleanup
{
    private const string EnabledMenuPath = "Stitch Punk/Dev/Free Leaked Fallback Fonts";
    private const string RunNowMenuPath = "Stitch Punk/Dev/Free Leaked Fallback Fonts Now";
    private const string EnabledPrefKey = "StitchPunk.FreeLeakedFallbackFonts";
    // Fallback fonts are built lazily on the first text draw after a reload, so the sweep waits until they exist.
    private const double SecondsAfterReload = 10.0;

    private static double sweepAtTime;

    static LeakedFallbackFontCleanup()
    {
        if (Application.isBatchMode || !EditorPrefs.GetBool(EnabledPrefKey, true))
            return;
        sweepAtTime = EditorApplication.timeSinceStartup + SecondsAfterReload;
        EditorApplication.update += SweepOnceAfterReload;
    }

    private static void SweepOnceAfterReload()
    {
        if (EditorApplication.timeSinceStartup < sweepAtTime)
            return;
        // Play mode entry is itself a reload; waiting keeps the sweep out of the frames that start the game.
        if (EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isPlaying)
            return;
        EditorApplication.update -= SweepOnceAfterReload;

        SweepResult result = FreeStaleFallbackFonts();
        if (result.freedFonts > 0)
            Debug.Log($"[FontLeak] Freed {result.freedFonts} stale OS fallback font assets left by earlier reloads ({result.freedBytes / (1024f * 1024f):F1} MB).");
    }

    [MenuItem(RunNowMenuPath, false, 2101)]
    private static void RunNow()
    {
        SweepResult result = FreeStaleFallbackFonts();
        Debug.Log($"[FontLeak] Freed {result.freedFonts} stale font assets ({result.freedBytes / (1024f * 1024f):F1} MB); "
            + $"kept {result.liveFonts} reachable, skipped {result.unmatchedHidden} hidden ones with no live namesake.");
    }

    [MenuItem(EnabledMenuPath, false, 2100)]
    private static void ToggleEnabled()
    {
        EditorPrefs.SetBool(EnabledPrefKey, !EditorPrefs.GetBool(EnabledPrefKey, true));
    }

    [MenuItem(EnabledMenuPath, true)]
    private static bool ToggleEnabledValidate()
    {
        Menu.SetChecked(EnabledMenuPath, EditorPrefs.GetBool(EnabledPrefKey, true));
        return true;
    }

    public struct SweepResult
    {
        public int freedFonts;
        public long freedBytes;
        public int liveFonts;
        public int unmatchedHidden;
    }

    public static SweepResult FreeStaleFallbackFonts()
    {
        SweepResult result = default;
        HashSet<FontAsset> liveFonts = CollectReachableFonts();
        result.liveFonts = liveFonts.Count;

        HashSet<string> liveNames = new HashSet<string>();
        HashSet<Object> liveOwnedObjects = new HashSet<Object>();
        foreach (FontAsset liveFont in liveFonts)
        {
            liveNames.Add(liveFont.name);
            if (liveFont.material != null)
                liveOwnedObjects.Add(liveFont.material);
            if (liveFont.atlasTextures != null)
                foreach (Texture2D atlas in liveFont.atlasTextures)
                    if (atlas != null)
                        liveOwnedObjects.Add(atlas);
        }

        foreach (FontAsset font in Resources.FindObjectsOfTypeAll<FontAsset>())
        {
            if (font == null || EditorUtility.IsPersistent(font) || liveFonts.Contains(font))
                continue;
            if ((font.hideFlags & HideFlags.DontSave) == 0)
                continue;
            if (!liveNames.Contains(font.name))
            {
                result.unmatchedHidden++;
                continue;
            }

            result.freedBytes += Profiler.GetRuntimeMemorySizeLong(font);
            if (font.atlasTextures != null)
            {
                foreach (Texture2D atlas in font.atlasTextures)
                {
                    if (atlas == null || EditorUtility.IsPersistent(atlas) || liveOwnedObjects.Contains(atlas))
                        continue;
                    result.freedBytes += Profiler.GetRuntimeMemorySizeLong(atlas);
                    Object.DestroyImmediate(atlas);
                }
            }
            Material material = font.material;
            if (material != null && !EditorUtility.IsPersistent(material) && !liveOwnedObjects.Contains(material))
            {
                result.freedBytes += Profiler.GetRuntimeMemorySizeLong(material);
                Object.DestroyImmediate(material);
            }
            Object.DestroyImmediate(font);
            result.freedFonts++;
        }
        return result;
    }

    // Every font the current domain can still reach. Anything outside this set is held by no managed code.
    private static HashSet<FontAsset> CollectReachableFonts()
    {
        HashSet<FontAsset> reachable = new HashSet<FontAsset>();
        Stack<FontAsset> pending = new Stack<FontAsset>();
        FieldInfo osFallbackField = typeof(TextSettings).GetField("m_FallbackOSFontAssets", BindingFlags.Instance | BindingFlags.NonPublic);

        foreach (TextSettings settings in Resources.FindObjectsOfTypeAll<TextSettings>())
        {
            if (settings == null)
                continue;
            Push(pending, settings.defaultFontAsset);
            PushAll(pending, settings.fallbackFontAssets);
            if (osFallbackField != null)
                PushAll(pending, osFallbackField.GetValue(settings) as IEnumerable);
        }

        // The TextCore font caches (s_FontAssetCache and friends) are statics; whatever they hold is in use.
        foreach (System.Type type in typeof(FontAsset).Assembly.GetTypes())
        {
            if (type.ContainsGenericParameters)
                continue;
            foreach (FieldInfo field in type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
            {
                if (field.IsLiteral)
                    continue;
                object value;
                try { value = field.GetValue(null); }
                catch { continue; }
                if (value is FontAsset font)
                    Push(pending, font);
                else if (value is IDictionary dictionary)
                    PushAll(pending, dictionary.Values);
                else if (value is IEnumerable sequence && !(value is string))
                    PushAll(pending, sequence);
            }
        }

        while (pending.Count > 0)
        {
            FontAsset font = pending.Pop();
            if (!reachable.Add(font))
                continue;
            PushAll(pending, font.fallbackFontAssetTable);
        }
        return reachable;
    }

    private static void Push(Stack<FontAsset> pending, FontAsset font)
    {
        if (font != null)
            pending.Push(font);
    }

    private static void PushAll(Stack<FontAsset> pending, IEnumerable fonts)
    {
        if (fonts == null)
            return;
        foreach (object item in fonts)
        {
            if (item is FontAsset font)
                Push(pending, font);
            else if (item is IEnumerable nested && !(item is string))
                foreach (object inner in nested)
                    if (inner is FontAsset innerFont)
                        Push(pending, innerFont);
        }
    }
}
