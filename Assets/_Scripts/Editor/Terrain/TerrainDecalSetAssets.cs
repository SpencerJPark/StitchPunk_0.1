using UnityEditor;

public static class TerrainDecalSetAssets
{
    // First TerrainDecalSet in the project, else the default set built from the rows the code carries.
    public static TerrainDecalSet LoadOrCreateDefault()
    {
        string[] guids = AssetDatabase.FindAssets("t:TerrainDecalSet");
        if (guids.Length > 0)
        {
            TerrainDecalSet found = AssetDatabase.LoadAssetAtPath<TerrainDecalSet>(AssetDatabase.GUIDToAssetPath(guids[0]));
            if (found != null) return found;
        }
        return TerrainDecalScatterer.CreateDefaultDecalSetAsset();
    }
}
