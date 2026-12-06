#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;

public enum TerrainBakeSetKind
{
    TextureArray,
    Atlas,
    PackedChannels
}

[CreateAssetMenu(menuName = "Stitch Punk/Terrain/Bake Set", fileName = "BakeSet_New")]
public sealed class TerrainBakeSet : ScriptableObject
{
    public TerrainBakeSetKind kind;
    public TerrainArtSlotId sourceSlot;
    public List<TerrainBakeSource> sources = new List<TerrainBakeSource>();
    public int sliceWidth = 1024;
    public int sliceHeight = 1024;
    public int atlasGutterPixels = 4;
    public bool outputIsColour = true;
    public bool pointFiltered;
    public bool bakedIsCompressed = true;
    public Texture bakedTexture;
    public List<Rect> atlasCellUvRects = new List<Rect>();
    public string bakedSourceHash;
}

[Serializable]
public sealed class TerrainBakeSource
{
    public string label;
    public Texture2D image;
    public int sourceChannel;
    public float defaultValue = 0f;
    public bool hasSlotOverride;
    public TerrainArtSlotId slotOverride;

    public TerrainArtSlotId ResolveSlot(TerrainArtSlotId setSlot)
    {
        return hasSlotOverride ? slotOverride : setSlot;
    }
}
#endif
