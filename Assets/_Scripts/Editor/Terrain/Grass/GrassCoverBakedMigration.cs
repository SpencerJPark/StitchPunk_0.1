#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Text;
using Unity.Scenes;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// The cover grid is now baked into each tile subscene (TerrainTileGrassCoverBaker). This drops the carpet's authoring-asset list
// once every tile data it names is referenced by a tile subscene that will bake it; anything it cannot prove stays listed.
public static class GrassCoverBakedMigration
{
    const string TileSubSceneNamePrefix = "Tile_";

    [MenuItem("Stitch Punk/Terrain/Dev/Grass/Move Cover Grid Into Tile Subscenes (Open World)")]
    private static void MigrateFromMenu()
    {
        Debug.Log(MigrateOpenWorldAndReport());
    }

    public static string MigrateOpenWorldAndReport()
    {
        StringBuilder report = new StringBuilder();
        Scene worldScene = SceneManager.GetActiveScene();
        report.AppendLine("world scene: " + worldScene.path);

        GrassCarpetRenderer carpet = null;
        List<string> subSceneTexts = new List<string>();
        foreach (GameObject rootObject in worldScene.GetRootGameObjects())
        {
            if (carpet == null) carpet = rootObject.GetComponentInChildren<GrassCarpetRenderer>(true);
            foreach (SubScene subScene in rootObject.GetComponentsInChildren<SubScene>(true))
            {
                if (!subScene.name.StartsWith(TileSubSceneNamePrefix) || subScene.SceneAsset == null) continue;
                string subScenePath = AssetDatabase.GetAssetPath(subScene.SceneAsset);
                if (!string.IsNullOrEmpty(subScenePath) && File.Exists(subScenePath)) subSceneTexts.Add(File.ReadAllText(subScenePath));
            }
        }
        if (carpet == null)
        {
            report.AppendLine("REFUSED: no GrassCarpetRenderer in the active scene.");
            return report.ToString();
        }
        if (subSceneTexts.Count == 0)
        {
            report.AppendLine("REFUSED: the active scene has no Tile_x_z subscenes, so nothing would bake the cover.");
            return report.ToString();
        }

        List<TerrainTileData> stillListed = new List<TerrainTileData>();
        int movedCount = 0;
        TerrainTileData[] listed = carpet.coverTileData ?? new TerrainTileData[0];
        foreach (TerrainTileData tileData in listed)
        {
            if (tileData == null) continue;
            string assetGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(tileData));
            bool hostedBySubScene = false;
            foreach (string subSceneText in subSceneTexts)
            {
                if (subSceneText.Contains(assetGuid)) { hostedBySubScene = true; break; }
            }
            if (!tileData.HasGrassCoverGrid)
            {
                report.AppendLine("KEPT " + tileData.name + ": no baked cover grid in the asset (run the grass world setup first)");
                stillListed.Add(tileData);
            }
            else if (!hostedBySubScene)
            {
                report.AppendLine("KEPT " + tileData.name + ": no tile subscene references it");
                stillListed.Add(tileData);
            }
            else
            {
                movedCount++;
            }
        }

        carpet.coverTileData = stillListed.ToArray();
        EditorUtility.SetDirty(carpet);
        EditorSceneManager.MarkSceneDirty(worldScene);
        bool saved = EditorSceneManager.SaveScene(worldScene);
        report.AppendLine("cover moved to subscene bake for " + movedCount + " tile(s), still listed on the carpet " + stillListed.Count + ", scene saved: " + saved);
        report.AppendLine("next: reimport or reopen the tile subscenes so they bake TerrainTileGrassCover (BakingVersion bump does this on import).");
        return report.ToString();
    }
}
#endif
