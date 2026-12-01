#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

// Every wall is one rock formation; a biome only changes its colour. The tint is baked per vertex, already blended across a biome
// border, so the cliff shaders read one colour and bind no second texture.
public static class TerrainBiomeCliffTint
{
    // The shaders multiply the stored colour by this, so a tint can brighten as well as darken.
    public const float HighestTint = 4f;
    // Alpha 0 marks a tinted vertex: a mesh with no colours reads white with alpha 1, which the shaders take as "no tint".
    private const byte TintedVertexAlpha = 0;

    public static Color TintAt(IReadOnlyList<TerrainBiome> biomes, int seed, Vector2 worldXZ)
    {
        TerrainBiomeSample sample = TerrainBiomeLookup.BiomeAt(biomes, seed, worldXZ);
        if (ReferenceEquals(sample.biome, null)) return Color.white;
        if (ReferenceEquals(sample.neighbourBiome, null)) return sample.biome.cliffTint;
        // The weight is 0.5 on the border from both sides, so the two sides meet at the same colour.
        return Color.Lerp(sample.biome.cliffTint, sample.neighbourBiome.cliffTint, sample.neighbourWeight01);
    }

    public static bool AnyBiomeTintsItsCliffs(IReadOnlyList<TerrainBiome> biomes)
    {
        if (biomes == null) return false;
        for (int biomeIndex = 0; biomeIndex < biomes.Count; biomeIndex++)
        {
            TerrainBiome biome = biomes[biomeIndex];
            if (ReferenceEquals(biome, null)) continue;
            Color tint = biome.cliffTint;
            if (Mathf.Abs(tint.r - 1f) > 0.002f || Mathf.Abs(tint.g - 1f) > 0.002f || Mathf.Abs(tint.b - 1f) > 0.002f) return true;
        }
        return false;
    }

    // A mesh in a world whose biomes all leave their cliffs alone carries no colours at all.
    public static void ApplyToMesh(Mesh mesh, Matrix4x4 meshToWorld, TerrainGenerationProfile profile)
    {
        if (mesh == null) return;
        bool isTinted = profile != null && AnyBiomeTintsItsCliffs(profile.biomes);
        if (!isTinted)
        {
            if (mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Color)) mesh.colors32 = null;
            return;
        }

        List<Vector3> positions = new List<Vector3>();
        mesh.GetVertices(positions);
        Color32[] vertexColours = new Color32[positions.Count];
        for (int vertexIndex = 0; vertexIndex < positions.Count; vertexIndex++)
        {
            Vector3 worldPosition = meshToWorld.MultiplyPoint3x4(positions[vertexIndex]);
            vertexColours[vertexIndex] = EncodeTint(TintAt(profile.biomes, profile.seed, new Vector2(worldPosition.x, worldPosition.z)));
        }
        mesh.colors32 = vertexColours;
    }

    public static Color32 EncodeTint(Color tint)
    {
        return new Color32(EncodeChannel(tint.r), EncodeChannel(tint.g), EncodeChannel(tint.b), TintedVertexAlpha);
    }

    private static byte EncodeChannel(float tintChannel)
    {
        return (byte)Mathf.RoundToInt(Mathf.Clamp01(tintChannel / HighestTint) * 255f);
    }
}
#endif
