#if UNITY_EDITOR
using System;
using System.Collections.Generic;

public enum TerrainArtSlotId
{
    GroundLayerFill, CliffFaceStrip, CliffFormation, RockReliefNormal, RockReliefCavity, RockReliefTopWrap, RimTransition,
    CapEdge, EdgeFringeStrip, GroundEdgeTileSet, EdgeTuft, PlantCard, PlantAccent, RoadSurface, Decal, TreeCard, PropCard,
    WaterRipple, GradeLut, SharedNoise
}

public enum TerrainArtSizeRule { Exact, AtMost, WidthIsHeightSquared }

public sealed class TerrainArtSlotDefinition
{
    public TerrainArtSlotId id;
    public string displayName;
    public string whatItIs;
    public string folderName;
    public int width;
    public int height;
    public TerrainArtSizeRule sizeRule;
    public bool isColour;
    public bool needsAlpha;
    public bool tilesHorizontally;
    public bool tilesVertically;
    public bool pointFiltered;
    public bool compressed;
    public bool hasMips;
    public bool clampsVertically;
    public int safeAreaPixels;
    public int cellColumns = 1;
    public int cellRows = 1;
    public string[] channelMeanings = new string[4];
    public string[] rowLabels = new string[0];
    public float[] rowTopFractions = new float[0];
    public string consumer;
}

public static class TerrainArtSlots
{
    public const string RootFolder = "Assets/Textures/Terrain";
    public const string TemplateFolder = "Assets/Textures/Terrain/_Templates";
    public const string BakedFolder = "Assets/Textures/Terrain/_Baked";

    static readonly TerrainArtSlotDefinition[] definitions = BuildDefinitions();

    public static IReadOnlyList<TerrainArtSlotDefinition> All { get { return definitions; } }

    public static TerrainArtSlotDefinition Get(TerrainArtSlotId id)
    {
        for (int index = 0; index < definitions.Length; index++)
        {
            if (definitions[index].id == id) return definitions[index];
        }
        throw new ArgumentException("No terrain art slot is defined for " + id + ".");
    }

    public static string FolderPath(TerrainArtSlotDefinition definition)
    {
        return RootFolder + "/" + definition.folderName;
    }

    public static bool TryGetForAssetPath(string assetPath, out TerrainArtSlotDefinition definition)
    {
        definition = null;
        if (string.IsNullOrEmpty(assetPath)) return false;
        string normalizedPath = assetPath.Replace('\\', '/');
        for (int index = 0; index < definitions.Length; index++)
        {
            TerrainArtSlotDefinition candidate = definitions[index];
            if (!normalizedPath.StartsWith(FolderPath(candidate) + "/", StringComparison.OrdinalIgnoreCase)) continue;
            if (IsRockReliefId(candidate.id))
            {
                // Three slots share RockRelief/, so the file name picks which one.
                definition = Get(PickRockReliefIdByFileName(normalizedPath));
                return true;
            }
            definition = candidate;
            return true;
        }
        return false;
    }

    static bool IsRockReliefId(TerrainArtSlotId id)
    {
        return id == TerrainArtSlotId.RockReliefNormal || id == TerrainArtSlotId.RockReliefCavity
            || id == TerrainArtSlotId.RockReliefTopWrap;
    }

    static TerrainArtSlotId PickRockReliefIdByFileName(string normalizedPath)
    {
        if (normalizedPath.IndexOf("Normal", StringComparison.OrdinalIgnoreCase) >= 0) return TerrainArtSlotId.RockReliefNormal;
        if (normalizedPath.IndexOf("Cavity", StringComparison.OrdinalIgnoreCase) >= 0) return TerrainArtSlotId.RockReliefCavity;
        if (normalizedPath.IndexOf("TopWrap", StringComparison.OrdinalIgnoreCase) >= 0) return TerrainArtSlotId.RockReliefTopWrap;
        return TerrainArtSlotId.RockReliefNormal;
    }

    static string[] Channels(string red, string green, string blue, string alpha)
    {
        return new string[] { red, green, blue, alpha };
    }

    static TerrainArtSlotDefinition[] BuildDefinitions()
    {
        return new TerrainArtSlotDefinition[]
        {
            new TerrainArtSlotDefinition
            {
                id = TerrainArtSlotId.GroundLayerFill, displayName = "Ground layer fill",
                whatItIs = "The fill texture of one ground layer such as dirt, grass, forest, stone or special.",
                folderName = "GroundFills", width = 1024, height = 1024, sizeRule = TerrainArtSizeRule.Exact,
                isColour = true, tilesHorizontally = true, tilesVertically = true, compressed = true, hasMips = true,
                channelMeanings = Channels("colour", "colour", "colour", null),
                consumer = "one slice of the palette's ground array, read by Painted/Ground"
            },
            new TerrainArtSlotDefinition
            {
                id = TerrainArtSlotId.CliffFaceStrip, displayName = "Cliff face strip",
                whatItIs = "The rock strip of the cliff wall, with a lip at the top, a body and a foot.",
                folderName = "CliffFaceStrips", width = 2048, height = 1024, sizeRule = TerrainArtSizeRule.Exact,
                isColour = true, tilesHorizontally = true, compressed = true, hasMips = true, clampsVertically = true,
                safeAreaPixels = 16, channelMeanings = Channels("colour", "colour", "colour", null),
                rowLabels = new string[] { "lip", "body", "foot" }, rowTopFractions = new float[] { 0f, 0.2f, 0.8f },
                consumer = "read by CliffFace (_FaceAtlas)"
            },
            new TerrainArtSlotDefinition
            {
                id = TerrainArtSlotId.CliffFormation, displayName = "Cliff formation",
                whatItIs = "The drawn block formation of the cliff wall.",
                folderName = "CliffFormations", width = 4096, height = 2048, sizeRule = TerrainArtSizeRule.Exact,
                needsAlpha = true, compressed = true, tilesHorizontally = true, hasMips = true, clampsVertically = true,
                channelMeanings = Channels("tone", "ink", "lip mask", "foot mask"),
                consumer = "read by CliffFace (_FormationAtlas)"
            },
            new TerrainArtSlotDefinition
            {
                id = TerrainArtSlotId.RockReliefNormal, displayName = "Rock relief normal",
                whatItIs = "The surface direction of the rock wall, stored as n * 0.5 + 0.5.",
                folderName = "RockRelief", width = 2048, height = 1024, sizeRule = TerrainArtSizeRule.Exact,
                tilesHorizontally = true, hasMips = true, clampsVertically = true,
                channelMeanings = Channels("normal x", "normal y", "unused", null),
                consumer = "baked into the packed rock relief texture, read by CliffFace"
            },
            new TerrainArtSlotDefinition
            {
                id = TerrainArtSlotId.RockReliefCavity, displayName = "Rock relief cavity",
                whatItIs = "A grey map of where the rock wall is recessed.",
                folderName = "RockRelief", width = 2048, height = 1024, sizeRule = TerrainArtSizeRule.Exact,
                tilesHorizontally = true, hasMips = true, clampsVertically = true,
                channelMeanings = Channels("cavity", null, null, null),
                consumer = "baked into the packed rock relief texture, read by CliffFace"
            },
            new TerrainArtSlotDefinition
            {
                id = TerrainArtSlotId.RockReliefTopWrap, displayName = "Rock relief top wrap",
                whatItIs = "A grey map of how far the rim wraps over the top of the wall.",
                folderName = "RockRelief", width = 2048, height = 1024, sizeRule = TerrainArtSizeRule.Exact,
                tilesHorizontally = true, hasMips = true, clampsVertically = true,
                channelMeanings = Channels("top wrap", null, null, null),
                consumer = "baked into the packed rock relief texture, read by CliffFace"
            },
            new TerrainArtSlotDefinition
            {
                id = TerrainArtSlotId.RimTransition, displayName = "Rim transition",
                whatItIs = "The rim hang and foot fringe strip of the cliff wall.",
                folderName = "RimTransitions", width = 1024, height = 256, sizeRule = TerrainArtSizeRule.Exact,
                tilesHorizontally = true, hasMips = true, clampsVertically = true,
                channelMeanings = Channels("rim scallop", "face ramp", "foot fringe", null),
                consumer = "read by CliffFace (_RimTransitionTex)"
            },
            new TerrainArtSlotDefinition
            {
                id = TerrainArtSlotId.CapEdge, displayName = "Cap edge",
                whatItIs = "The drawn edge where the wall meets the ground.",
                folderName = "CapEdges", width = 4096, height = 1024, sizeRule = TerrainArtSizeRule.Exact,
                needsAlpha = true, compressed = true, tilesHorizontally = true, hasMips = true, clampsVertically = true, safeAreaPixels = 8,
                channelMeanings = Channels("tone", "ink", null, "cut-out"),
                rowLabels = new string[] { "foot skirt", "rim lip" }, rowTopFractions = new float[] { 0f, 0.5f },
                consumer = "read by CliffFace (_CapEdgeAtlas) and CliffTransitionStrip (_StripAtlas)"
            },
            new TerrainArtSlotDefinition
            {
                id = TerrainArtSlotId.EdgeFringeStrip, displayName = "Edge fringe strip",
                whatItIs = "The turf border strip along ground layer borders.",
                folderName = "EdgeFringes", width = 1024, height = 1024, sizeRule = TerrainArtSizeRule.Exact,
                tilesHorizontally = true, hasMips = true, clampsVertically = true, safeAreaPixels = 8,
                channelMeanings = Channels("coverage", "highlight rim", "ink", null),
                rowLabels = new string[] { "layer R", "layer G", "layer B", "cliff" },
                rowTopFractions = new float[] { 0f, 0.25f, 0.5f, 0.75f },
                consumer = "read by Painted/Ground (_FringeTex)"
            },
            new TerrainArtSlotDefinition
            {
                id = TerrainArtSlotId.GroundEdgeTileSet, displayName = "Ground edge tile set",
                whatItIs = "Drawn tiles where two ground layers meet, 16 cases.",
                folderName = "GroundEdgeTiles", width = 1024, height = 1024, sizeRule = TerrainArtSizeRule.Exact,
                isColour = true, needsAlpha = true, compressed = true, hasMips = true, clampsVertically = true,
                safeAreaPixels = 8, cellColumns = 4, cellRows = 4,
                channelMeanings = Channels("colour", "colour", "colour", "cut-out"),
                consumer = "baked into a packed array, one slice per ground pair"
            },
            new TerrainArtSlotDefinition
            {
                id = TerrainArtSlotId.EdgeTuft, displayName = "Edge tuft",
                whatItIs = "Tufts hanging off rims and rising from feet.",
                folderName = "EdgeTufts", width = 1024, height = 512, sizeRule = TerrainArtSizeRule.Exact,
                isColour = true, needsAlpha = true, compressed = true, hasMips = true, clampsVertically = true,
                safeAreaPixels = 8, cellColumns = 4, cellRows = 2,
                channelMeanings = Channels("colour", "colour", "colour", "cut-out"),
                rowLabels = new string[] { "hanging rim tufts", "rising foot tufts" }, rowTopFractions = new float[] { 0f, 0.5f },
                consumer = "read by EdgeTuft (_TuftAtlas)"
            },
            new TerrainArtSlotDefinition
            {
                id = TerrainArtSlotId.PlantCard, displayName = "Plant card",
                whatItIs = "One plant sprite at its native pixels.",
                folderName = "PlantCards", width = 64, height = 192, sizeRule = TerrainArtSizeRule.AtMost,
                isColour = true, needsAlpha = true, pointFiltered = true, hasMips = true, clampsVertically = true,
                channelMeanings = Channels("colour", "colour", "colour", "cut-out"),
                consumer = "one slice of the plant array (Painted/Grass)"
            },
            new TerrainArtSlotDefinition
            {
                id = TerrainArtSlotId.PlantAccent, displayName = "Plant accent",
                whatItIs = "A flower or seed head sprinkled inside a plant.",
                folderName = "PlantAccents", width = 64, height = 192, sizeRule = TerrainArtSizeRule.AtMost,
                isColour = true, needsAlpha = true, pointFiltered = true, hasMips = true, clampsVertically = true,
                channelMeanings = Channels("colour", "colour", "colour", "cut-out"),
                consumer = "the accent slices of the plant array (Painted/Grass)"
            },
            new TerrainArtSlotDefinition
            {
                id = TerrainArtSlotId.RoadSurface, displayName = "Road surface",
                whatItIs = "The surface texture of a road.",
                folderName = "RoadSurfaces", width = 1024, height = 1024, sizeRule = TerrainArtSizeRule.Exact,
                isColour = true, tilesHorizontally = true, tilesVertically = true, compressed = true, hasMips = true,
                channelMeanings = Channels("colour", "colour", "colour", null),
                consumer = "read by PaintedRibbon (_SurfaceTex)"
            },
            new TerrainArtSlotDefinition
            {
                id = TerrainArtSlotId.Decal, displayName = "Decal",
                whatItIs = "A ground decal such as a stain, crack or marking.",
                folderName = "DecalPictures", width = 512, height = 512, sizeRule = TerrainArtSizeRule.AtMost,
                isColour = true, needsAlpha = true, compressed = true, hasMips = true, clampsVertically = true,
                channelMeanings = Channels("colour", "colour", "colour", "cut-out"),
                consumer = "baked into an atlas with a 4 pixel gutter, read by PaintedDecal"
            },
            new TerrainArtSlotDefinition
            {
                id = TerrainArtSlotId.TreeCard, displayName = "Tree card",
                whatItIs = "A tree billboard with its trunk base at the bottom centre.",
                folderName = "TreeCards", width = 256, height = 512, sizeRule = TerrainArtSizeRule.Exact,
                isColour = true, needsAlpha = true, compressed = true, hasMips = true, clampsVertically = true,
                channelMeanings = Channels("colour", "colour", "colour", "cut-out"),
                consumer = "baked into an atlas, read by PaintedTreeCard"
            },
            new TerrainArtSlotDefinition
            {
                id = TerrainArtSlotId.PropCard, displayName = "Prop card",
                whatItIs = "A prop billboard with its base at the bottom centre.",
                folderName = "PropCards", width = 512, height = 512, sizeRule = TerrainArtSizeRule.AtMost,
                isColour = true, needsAlpha = true, compressed = true, hasMips = true, clampsVertically = true,
                channelMeanings = Channels("colour", "colour", "colour", "cut-out"),
                consumer = "baked into an atlas, read by PaintedTreeCard"
            },
            new TerrainArtSlotDefinition
            {
                id = TerrainArtSlotId.WaterRipple, displayName = "Water ripple",
                whatItIs = "Greyscale ripple noise for water.",
                folderName = "WaterRipples", width = 512, height = 512, sizeRule = TerrainArtSizeRule.Exact,
                tilesHorizontally = true, tilesVertically = true, compressed = true, hasMips = true,
                channelMeanings = Channels("ripple", null, null, null),
                consumer = "read by PaintedWater (_RippleTex)"
            },
            new TerrainArtSlotDefinition
            {
                id = TerrainArtSlotId.GradeLut, displayName = "Grade LUT",
                whatItIs = "The colour grade lookup strip.",
                folderName = "GradeLuts", width = 1024, height = 32, sizeRule = TerrainArtSizeRule.WidthIsHeightSquared,
                clampsVertically = true,
                channelMeanings = Channels("colour", "colour", "colour", null),
                consumer = "read by PaintedPost (_Lut)"
            },
            new TerrainArtSlotDefinition
            {
                id = TerrainArtSlotId.SharedNoise, displayName = "Shared noise",
                whatItIs = "A tiling greyscale noise source shared by every terrain shader.",
                folderName = "NoiseSources", width = 512, height = 512, sizeRule = TerrainArtSizeRule.Exact,
                tilesHorizontally = true, tilesVertically = true, compressed = false, hasMips = true,
                channelMeanings = Channels("noise", null, null, null),
                consumer = "baked four to a packed texture, read by every terrain shader"
            },
        };
    }
}
#endif
