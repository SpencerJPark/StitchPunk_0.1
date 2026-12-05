#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

// Creates plant covers (cover asset + its own shape set) and keeps the world plant set's atlas in step.
public static class TerrainLookPlantFactory
{
    public const string DefaultPlantSetPath = "Assets/ScriptableObjects/Terrain/GroundPlantSet_Default.asset";

    public static GroundPlantSet FindWorldPlantSet()
    {
        GroundPlantSet defaultSet = AssetDatabase.LoadAssetAtPath<GroundPlantSet>(DefaultPlantSetPath);
        if (defaultSet != null) return defaultSet;
        string[] guids = AssetDatabase.FindAssets("t:GroundPlantSet");
        for (int guidIndex = 0; guidIndex < guids.Length; guidIndex++)
        {
            GroundPlantSet found = AssetDatabase.LoadAssetAtPath<GroundPlantSet>(AssetDatabase.GUIDToAssetPath(guids[guidIndex]));
            if (found != null) return found;
        }
        return null;
    }

    public static bool TryCreatePlant(GroundPlantSet plantSet, string requestedName, GrassPlantKind kind,
        IReadOnlyList<Sprite> shapeSprites, out GrassCoverSettings created, out string problem)
    {
        created = null;
        problem = null;
        if (plantSet == null)
        {
            problem = "There is no plant set to add the plant to.";
            return false;
        }
        int currentCount = plantSet.covers == null ? 0 : plantSet.covers.Length;
        if (!TerrainLookPlantLogic.CanAddPlant(currentCount))
        {
            problem = TerrainLookPlantLogic.AddPlantDisabledReason(currentCount);
            return false;
        }
        if (shapeSprites == null || shapeSprites.Count == 0)
        {
            problem = "Add at least one plant shape sprite first.";
            return false;
        }

        List<string> existingNames = new List<string>();
        for (int coverIndex = 0; coverIndex < currentCount; coverIndex++)
        {
            if (plantSet.covers[coverIndex] != null) existingNames.Add(plantSet.covers[coverIndex].name);
        }
        string plantName = TerrainLookPlantLogic.MakeUniquePlantName(requestedName, existingNames);
        string folder = Path.GetDirectoryName(AssetDatabase.GetAssetPath(plantSet)).Replace('\\', '/');

        GrassCardShapeSet shapeSet = ScriptableObject.CreateInstance<GrassCardShapeSet>();
        shapeSet.shapeSprites = new Sprite[shapeSprites.Count];
        for (int spriteIndex = 0; spriteIndex < shapeSprites.Count; spriteIndex++) shapeSet.shapeSprites[spriteIndex] = shapeSprites[spriteIndex];
        shapeSet.accentSprites = new Sprite[0];
        AssetDatabase.CreateAsset(shapeSet, AssetDatabase.GenerateUniqueAssetPath(folder + "/" + plantName + "_Shapes.asset"));

        GrassCoverSettings cover = ScriptableObject.CreateInstance<GrassCoverSettings>();
        cover.shapeSet = shapeSet;
        cover.plantKind = kind;
        cover.plantSet = plantSet;
        if (kind == GrassPlantKind.Wheat)
        {
            cover.toneDark = new Color(0.55f, 0.42f, 0.12f, 1f);
            cover.toneBase = new Color(0.80f, 0.65f, 0.22f, 1f);
            cover.toneLight = new Color(0.92f, 0.80f, 0.38f, 1f);
        }
        AssetDatabase.CreateAsset(cover, AssetDatabase.GenerateUniqueAssetPath(folder + "/" + plantName + ".asset"));

        Undo.RecordObject(plantSet, "Add plant");
        GrassCoverSettings[] grown = new GrassCoverSettings[currentCount + 1];
        for (int coverIndex = 0; coverIndex < currentCount; coverIndex++) grown[coverIndex] = plantSet.covers[coverIndex];
        grown[currentCount] = cover;
        plantSet.covers = grown;
        EditorUtility.SetDirty(plantSet);
        AssetDatabase.SaveAssets();

        created = cover;
        if (!GrassCardShapeSetBuilder.RebuildAtlas(plantSet)) problem = "The atlas could not be rebuilt; see the console.";
        return true;
    }

    public static void AddCoversToSetAndRebuild(GroundPlantSet plantSet, IReadOnlyList<GrassCoverSettings> coversToAdd)
    {
        if (plantSet == null || coversToAdd == null) return;
        List<GrassCoverSettings> merged = new List<GrassCoverSettings>();
        if (plantSet.covers != null) merged.AddRange(plantSet.covers);
        bool addedAny = false;
        for (int addIndex = 0; addIndex < coversToAdd.Count; addIndex++)
        {
            GrassCoverSettings cover = coversToAdd[addIndex];
            if (cover == null) continue;
            if (!merged.Contains(cover))
            {
                if (!TerrainLookPlantLogic.CanAddPlant(merged.Count)) break;
                merged.Add(cover);
                addedAny = true;
            }
            if (cover.plantSet != plantSet)
            {
                Undo.RecordObject(cover, "Add plant to set");
                cover.plantSet = plantSet;
                EditorUtility.SetDirty(cover);
                addedAny = true;
            }
        }
        if (!addedAny) return;
        Undo.RecordObject(plantSet, "Add plants to set");
        plantSet.covers = merged.ToArray();
        EditorUtility.SetDirty(plantSet);
        AssetDatabase.SaveAssets();
        GrassCardShapeSetBuilder.RebuildAtlas(plantSet);
    }
}
#endif
