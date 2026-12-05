#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

public static class TerrainCliffReliefPack
{
    public const string RockReliefBakeSetPath = "Assets/Textures/Terrain/_BakeSets/BakeSet_RockRelief.asset";
    public const string PackedRockReliefProperty = "_RockReliefPacked";
    private const string CliffShaderName = "Painted/CliffFace";

    public static Texture LoadPackedRockReliefTexture()
    {
        TerrainBakeSet rockReliefBakeSet = AssetDatabase.LoadAssetAtPath<TerrainBakeSet>(RockReliefBakeSetPath);
        return rockReliefBakeSet != null ? rockReliefBakeSet.bakedTexture : null;
    }

    [MenuItem("Stitch Punk/Terrain/Dev/Bind Packed Rock Relief")]
    public static int BindPackedReliefOnEveryCliffMaterial()
    {
        Texture packedTexture = LoadPackedRockReliefTexture();
        if (packedTexture == null)
        {
            Debug.LogWarning("Packed rock relief not bound: " + RockReliefBakeSetPath + " has no baked texture. Bake it first.");
            return 0;
        }
        int changedCount = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:Material"))
        {
            string materialPath = AssetDatabase.GUIDToAssetPath(guid);
            foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(materialPath))
            {
                Material material = asset as Material;
                if (material == null || material.shader == null || material.shader.name != CliffShaderName)
                {
                    continue;
                }
                if (material.GetTexture(PackedRockReliefProperty) == packedTexture)
                {
                    continue;
                }
                material.SetTexture(PackedRockReliefProperty, packedTexture);
                EditorUtility.SetDirty(material);
                changedCount++;
            }
        }
        AssetDatabase.SaveAssets();
        Debug.Log("Bound the packed rock relief on " + changedCount + " Painted/CliffFace material(s).");
        return changedCount;
    }
}
#endif
