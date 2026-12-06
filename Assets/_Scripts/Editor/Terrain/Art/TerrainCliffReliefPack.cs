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

    static readonly string[] RetiredRockReliefTextureProperties = { "_RockReliefNormalTex", "_RockReliefCavityTex", "_RockReliefTopWrapTex" };

    // A material keeps a texture in m_TexEnvs after its shader drops the property, and Unity still loads it.
    [MenuItem("Stitch Punk/Terrain/Dev/Remove Retired Rock Relief Textures")]
    public static string RemoveRetiredRockReliefTextureReferencesFromEveryMaterial()
    {
        System.Text.StringBuilder report = new System.Text.StringBuilder();
        int materialsCleaned = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:Material"))
        {
            string materialPath = AssetDatabase.GUIDToAssetPath(guid);
            foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(materialPath))
            {
                Material material = asset as Material;
                if (material == null)
                {
                    continue;
                }
                string removedNames = RemoveRetiredRockReliefTextureEntries(material);
                if (removedNames.Length == 0)
                {
                    continue;
                }
                materialsCleaned++;
                report.AppendLine(material.name + " (" + materialPath + "): removed " + removedNames);
            }
        }
        AssetDatabase.SaveAssets();
        report.Insert(0, "Cleaned " + materialsCleaned + " material(s)." + System.Environment.NewLine);
        Debug.Log(report.ToString());
        return report.ToString();
    }

    public static string RemoveRetiredRockReliefTextureEntries(Material material)
    {
        SerializedObject serializedMaterial = new SerializedObject(material);
        SerializedProperty textureEnvironments = serializedMaterial.FindProperty("m_SavedProperties.m_TexEnvs");
        if (textureEnvironments == null)
        {
            return "";
        }
        System.Text.StringBuilder removedNames = new System.Text.StringBuilder();
        for (int entryIndex = textureEnvironments.arraySize - 1; entryIndex >= 0; entryIndex--)
        {
            string propertyName = textureEnvironments.GetArrayElementAtIndex(entryIndex).FindPropertyRelative("first").stringValue;
            if (System.Array.IndexOf(RetiredRockReliefTextureProperties, propertyName) < 0)
            {
                continue;
            }
            textureEnvironments.DeleteArrayElementAtIndex(entryIndex);
            removedNames.Append(propertyName).Append(' ');
        }
        if (removedNames.Length > 0)
        {
            serializedMaterial.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(material);
        }
        return removedNames.ToString().TrimEnd();
    }
}
#endif
