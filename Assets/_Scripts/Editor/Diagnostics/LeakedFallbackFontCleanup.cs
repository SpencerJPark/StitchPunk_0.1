using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.TextCore.Text;

// Unity 6.5 leaks its OS fallback fonts on every domain reload. The text system builds them lazily (a hidden
// "Arial - Regular SDF" whose fallback table lists the other OS fonts) and keeps them only in non-serialized fields,
// so each reload builds a fresh set and the old copies stay alive in native memory with nothing pointing at them:
// 16 a reload here, 1,616 (144 MB, mostly atlases) after one session on 2026-12-14. Gotchas.md has the entry.
//
// A font is freed only when all three hold:
//   - it already existed when this domain loaded, so an earlier domain made it and no code here was handed it,
//   - its name is one of the OS fallback set, read from a root's fallback table (Inter, Roboto Mono and Verdana are
//     hidden runtime fonts too, but Unity reuses one copy of each across reloads, so they are never touched), and
//   - nothing reachable from a TextSettings or a text-system static holds it.
[InitializeOnLoad]
public static class LeakedFallbackFontCleanup
{
    private const string EnabledMenuPath = "Stitch Punk/Dev/Free Leaked Fallback Fonts";
    private const string RunNowMenuPath = "Stitch Punk/Dev/Free Leaked Fallback Fonts Now";
    private const string EnabledPrefKey = "StitchPunk.FreeLeakedFallbackFonts";
    // SessionState outlives a domain reload, so names learned in one domain cover a domain that has not built its set yet.
    private const string LearnedNamesSessionKey = "StitchPunk.OSFallbackFontNames";
    private const double SecondsAfterReload = 10.0;

    private static readonly HashSet<FontAsset> fontsFromEarlierDomains = new HashSet<FontAsset>();
    private static double sweepAtTime;

    static LeakedFallbackFontCleanup()
    {
        if (Application.isBatchMode || !EditorPrefs.GetBool(EnabledPrefKey, true))
            return;
        foreach (FontAsset font in Resources.FindObjectsOfTypeAll<FontAsset>())
            if (IsHiddenOperatingSystemFont(font))
                fontsFromEarlierDomains.Add(font);
        sweepAtTime = EditorApplication.timeSinceStartup + SecondsAfterReload;
        EditorApplication.update += SweepOnceAfterReload;
    }

    private static void SweepOnceAfterReload()
    {
        if (EditorApplication.timeSinceStartup < sweepAtTime)
            return;
        if (EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isPlaying)
            return;
        EditorApplication.update -= SweepOnceAfterReload;

        SweepResult result = FreeStaleFallbackFonts();
        if (result.freedFonts > 0)
            Debug.Log($"[FontLeak] Freed {result.freedFonts} OS fallback font copies left by earlier reloads ({result.freedBytes / (1024f * 1024f):F1} MB).");
    }

    [MenuItem(RunNowMenuPath, false, 2101)]
    private static void RunNow()
    {
        SweepResult result = FreeStaleFallbackFonts();
        Debug.Log($"[FontLeak] Freed {result.freedFonts} OS fallback font copies ({result.freedBytes / (1024f * 1024f):F1} MB); "
            + $"{result.learnedNames} OS fallback names known, {result.liveFonts} fonts reachable.");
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
        public int learnedNames;
    }

    public static SweepResult FreeStaleFallbackFonts()
    {
        SweepResult result = default;
        HashSet<string> fallbackSetNames = LearnOperatingSystemFallbackNames();
        result.learnedNames = fallbackSetNames.Count;
        if (fallbackSetNames.Count == 0)
            return result;

        HashSet<FontAsset> liveFonts = CollectReachableFonts();
        result.liveFonts = liveFonts.Count;
        HashSet<Object> objectsLiveFontsOwn = new HashSet<Object>();
        foreach (FontAsset liveFont in liveFonts)
        {
            if (liveFont.material != null)
                objectsLiveFontsOwn.Add(liveFont.material);
            if (liveFont.atlasTextures != null)
                foreach (Texture2D atlas in liveFont.atlasTextures)
                    if (atlas != null)
                        objectsLiveFontsOwn.Add(atlas);
        }

        foreach (FontAsset font in fontsFromEarlierDomains)
        {
            if (font == null || liveFonts.Contains(font) || !fallbackSetNames.Contains(font.name))
                continue;
            result.freedBytes += DestroyFontAndWhatOnlyItOwns(font, objectsLiveFontsOwn);
            result.freedFonts++;
        }
        fontsFromEarlierDomains.Clear();
        return result;
    }

    private static bool IsHiddenOperatingSystemFont(FontAsset font)
    {
        return font != null
            && !EditorUtility.IsPersistent(font)
            && (font.hideFlags & HideFlags.DontSave) != 0
            && font.atlasPopulationMode == AtlasPopulationMode.DynamicOS;
    }

    // A hidden OS root whose fallback table is all hidden OS fonts names the whole set, itself included.
    private static HashSet<string> LearnOperatingSystemFallbackNames()
    {
        HashSet<string> names = new HashSet<string>();
        foreach (string savedName in SessionState.GetString(LearnedNamesSessionKey, "").Split('\n'))
            if (savedName.Length > 0)
                names.Add(savedName);

        foreach (FontAsset font in Resources.FindObjectsOfTypeAll<FontAsset>())
        {
            if (!IsHiddenOperatingSystemFont(font) || font.fallbackFontAssetTable == null || font.fallbackFontAssetTable.Count == 0)
                continue;
            bool tableIsAllOperatingSystemFonts = true;
            foreach (FontAsset fallback in font.fallbackFontAssetTable)
                tableIsAllOperatingSystemFonts &= IsHiddenOperatingSystemFont(fallback);
            if (!tableIsAllOperatingSystemFonts)
                continue;
            names.Add(font.name);
            foreach (FontAsset fallback in font.fallbackFontAssetTable)
                names.Add(fallback.name);
        }

        SessionState.SetString(LearnedNamesSessionKey, string.Join("\n", names));
        return names;
    }

    private static long DestroyFontAndWhatOnlyItOwns(FontAsset font, HashSet<Object> objectsLiveFontsOwn)
    {
        long bytes = Profiler.GetRuntimeMemorySizeLong(font);
        if (font.atlasTextures != null)
        {
            foreach (Texture2D atlas in font.atlasTextures)
            {
                if (atlas == null || EditorUtility.IsPersistent(atlas) || objectsLiveFontsOwn.Contains(atlas))
                    continue;
                bytes += Profiler.GetRuntimeMemorySizeLong(atlas);
                Object.DestroyImmediate(atlas);
            }
        }
        Material material = font.material;
        if (material != null && !EditorUtility.IsPersistent(material) && !objectsLiveFontsOwn.Contains(material))
        {
            bytes += Profiler.GetRuntimeMemorySizeLong(material);
            Object.DestroyImmediate(material);
        }
        Object.DestroyImmediate(font);
        return bytes;
    }

    // Every font the current domain can still reach. The text system's holders are internal, so they are named here.
    private static HashSet<FontAsset> CollectReachableFonts()
    {
        Stack<FontAsset> pending = new Stack<FontAsset>();
        FieldInfo osFallbackListField = typeof(TextSettings).GetField("m_FallbackOSFontAssets", BindingFlags.Instance | BindingFlags.NonPublic);

        foreach (TextSettings settings in Resources.FindObjectsOfTypeAll<TextSettings>())
            PushFontsOfSettings(pending, settings, osFallbackListField);

        System.Type[] typesHoldingFontStatics =
        {
            typeof(FontAsset),
            typeof(FontAsset).Assembly.GetType("UnityEngine.TextCore.Text.TextResourceManager"),
            typeof(UnityEngine.UIElements.VisualElement).Assembly.GetType("UnityEngine.UIElements.TextUtilities"),
            typeof(Editor).Assembly.GetType("UnityEditor.EditorTextSettings"),
            typeof(GUIStyle).Assembly.GetType("UnityEngine.IMGUITextHandle"),
        };
        foreach (System.Type type in typesHoldingFontStatics)
        {
            if (type == null)
                continue;
            foreach (FieldInfo field in type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
            {
                if (field.IsLiteral)
                    continue;
                object value;
                try { value = field.GetValue(null); }
                catch { continue; }
                if (value is TextSettings settings)
                    PushFontsOfSettings(pending, settings, osFallbackListField);
                else
                    PushAnyFonts(pending, value);
            }
        }

        HashSet<FontAsset> reachable = new HashSet<FontAsset>();
        while (pending.Count > 0)
        {
            FontAsset font = pending.Pop();
            if (reachable.Add(font))
                PushAnyFonts(pending, font.fallbackFontAssetTable);
        }
        return reachable;
    }

    private static void PushFontsOfSettings(Stack<FontAsset> pending, TextSettings settings, FieldInfo osFallbackListField)
    {
        if (settings == null)
            return;
        PushAnyFonts(pending, settings.defaultFontAsset);
        PushAnyFonts(pending, settings.fallbackFontAssets);
        if (osFallbackListField != null)
            PushAnyFonts(pending, osFallbackListField.GetValue(settings));
    }

    private static void PushAnyFonts(Stack<FontAsset> pending, object value)
    {
        switch (value)
        {
            case null:
            case string _:
                return;
            case FontAsset font:
                if (font != null)
                    pending.Push(font);
                return;
            case IDictionary dictionary:
                foreach (object entry in dictionary.Values)
                    PushAnyFonts(pending, entry);
                return;
            case IEnumerable sequence:
                foreach (object item in sequence)
                    if (item is FontAsset || (item is IEnumerable && !(item is string)))
                        PushAnyFonts(pending, item);
                return;
        }
    }
}
