#if UNITY_EDITOR
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Stitch Punk > Terrain > Edge Recreations: terrain laid out from the traced outlines in Tools/terrain_edge_mock/edge_recreations.py
public static class EdgeRecreationScenes
{
    const float ReferenceWidthPixels = 2000f;
    const float ReferenceHeightPixels = 1125f;
    const float CameraFieldOfViewDegrees = 30f;
    const float CameraPitchDegrees = 52f;
    const float WorldLimitMetres = 150f;
    const string ScenesFolder = "Assets/Scenes/EdgeRecreations";
    const string CliffStyleFolder = "Assets/ScriptableObjects/Terrain/CliffStyles/";
    const uint FixedDetailSeed = 1201u;
    internal static readonly Vector3 FrameCentre = new Vector3(100f, 0f, 100f);

    // Look round 4 retrace: a taller back-left tier (its east face shows at x 700-760) and a lower front block whose rim
    // runs diagonally from the jut corner at x 775 and then flattens to the right edge.
    // 7 m drew ~520 px rim-to-foot against the reference's ~430 px, so the cliff was ~20 % too tall.
    // Look round 1: wall heights are fitted to the reference's rim-to-foot pixel gaps (about 50 px per metre here); the reference wall
    // grows taller toward the right, so one plateau per wall (nested steps read as separate towers and were removed).
    const float Edges1MainHeightMetres = 6.5f;
    const float Edges1LeftTierExtraMetres = 2.0f;
    // 4 m spans about 200 px at this camera, the reference wall height; 8.5 m spanned 460 px (measured round 5).
    const float Edges2OutcropHeightMetres = 3f;
    // The traced step above the main rim is ~40 px at ~50 px per metre (D-41 reduced).
    const float Edges2OutcropUpperExtraMetres = 0.8f;
    // With the DirtBank lean this slope spans ~2 m, the reference's 30-50 px bank band at the back-left of the frame (0.6 m drew ~17 px, round 9a).
    // Round 14 (observer): the bank read as a wide even dark band; 0.75 m narrows the slope toward the reference's thin curvy step.
    const float Edges2BankRidgeHeightMetres = 0.4f;
    // Round 18C: verifier saw both sides at the same tone and a 15-25 px lip, so it stays a ridge but thinner (was 0.6 m x 0.9 m: 60-80 px face band).
    const float Edges2BankRidgeWidthMetres = 0.5f;

    // Rim control points sit on the reference's soft rim lobes (look_outlines.json, 2000 x 1125 pixel space).
    static readonly Vector2[] Edges1LeftTierRim =
    {
        new Vector2(0, 262), new Vector2(110, 276), new Vector2(230, 268), new Vector2(360, 284), new Vector2(490, 279), new Vector2(620, 292), new Vector2(755, 293)
    };

    // Round 17B: the tier is L-shaped. From the front corner (755,293) its east edge runs north (thin, near edge-on, reference x 753-762), then the
    // outline turns west along a soft ledge edge (reference curve (747,173) to (603,133)) and rounds a concave corner at about (600,130) into the
    // taller block's east side, which runs north off the frame at x 597-630 (the reference's dark 35-47 px wall, visible y 0-130).
    // The area east of that wall and north of the curve is main top (tree base at 703,157); the ledge south of the curve is tier height.
    static readonly Vector2[] Edges1LeftTierEastSide =
    {
        new Vector2(749, 240), new Vector2(750, 205), new Vector2(740, 180), new Vector2(715, 168), new Vector2(680, 160), new Vector2(645, 150),
        new Vector2(618, 141), new Vector2(603, 128), new Vector2(597, 100), new Vector2(600, 60), new Vector2(609, 20), new Vector2(621, -30),
        new Vector2(630, -70)
    };

    static readonly Vector2[] Edges1Rim =
    {
        new Vector2(770, 336), new Vector2(923, 360), new Vector2(1077, 406), new Vector2(1231, 451), new Vector2(1386, 492), new Vector2(1463, 517),
        new Vector2(1541, 520), new Vector2(1617, 493), new Vector2(1693, 470), new Vector2(1774, 466), new Vector2(1852, 478), new Vector2(1931, 493),
        new Vector2(2000, 503)
    };

    // Round 13B: the bank is a thin low ridge (reference: ledge 15-25 px wide, ground both sides, dirt face on its lower-right), not a lowered region.
    // Points are the reference's wandering centreline; the ridge top lies Edges2BankRidgeWidthMetres west of it.
    static readonly Vector2[] Edges2Bank =
    {
        new Vector2(535, 0), new Vector2(520, 60), new Vector2(468, 160), new Vector2(405, 262), new Vector2(372, 330), new Vector2(300, 358),
        new Vector2(262, 372), new Vector2(190, 470), new Vector2(122, 588), new Vector2(88, 670), new Vector2(40, 740), new Vector2(0, 790)
    };

    // Round 20B: ridge width per Edges2Bank point (0.2-0.5 m, so the visible band varies 8-30 px along its length; reference band is uneven).
    static readonly float[] Edges2BankRidgeWidthsMetres = { 0.35f, 0.2f, 0.45f, 0.25f, 0.5f, 0.18f, 0.4f, 0.22f, 0.5f, 0.25f, 0.4f, 0.3f };

    // Look round 1: control points on the reference's lobed front (look_outlines.json): a small recess at the cave, then a long soft swell to the east end.
    static readonly Vector2[] Edges2Rim =
    {
        new Vector2(1234, 0), new Vector2(1246, 48), new Vector2(1261, 100), new Vector2(1290, 144), new Vector2(1284, 173), new Vector2(1312, 196),
        new Vector2(1350, 206), new Vector2(1395, 222), new Vector2(1440, 240), new Vector2(1490, 258), new Vector2(1570, 262), new Vector2(1610, 275),
        new Vector2(1650, 277), new Vector2(1700, 277), new Vector2(1750, 288), new Vector2(1800, 295), new Vector2(1824, 312), new Vector2(1834, 330)
    };

    // Round 20B (D-41 reduced): the low upper block on the right part, rim lobes from the agreed trace (hidden behind trees between x 1600 and 1700).
    static readonly Vector2[] Edges2OutcropUpperRim =
    {
        new Vector2(1562, 240), new Vector2(1562, 214), new Vector2(1585, 205), new Vector2(1620, 203), new Vector2(1665, 200), new Vector2(1705, 192),
        new Vector2(1735, 181), new Vector2(1765, 181), new Vector2(1785, 205), new Vector2(1792, 240)
    };
    static readonly Vector2[] Edges2OutcropUpperEastSide =
    {
        new Vector2(1794, 200), new Vector2(1796, 120), new Vector2(1797, 40), new Vector2(1798, -30)
    };

    // The outcrop ends at x ~1850 and its east side runs straight back north, seen nearly edge-on; the round 9 diagonal side
    // faced the camera and read as a dark board at x 1890-1990.
    static readonly Vector2[] Edges2OutcropEastSide =
    {
        new Vector2(1846, 320), new Vector2(1856, 270), new Vector2(1860, 200), new Vector2(1858, 110), new Vector2(1858, 40), new Vector2(1860, -30)
    };

    // Edges3 heights (look round 4): deep water over a floor at 0 so the shelves read as crisp slabs, not depth-fade blobs.
    // Water was lowered to 0.75 m in round 20 to judge the edges; restored in World Look round 13 so the shelves lie just under the surface (1.6 m).
    const float Edges3WaterAboveShelfMetres = 0.25f;
    const float Edges3WaterLevelMetres = Edges3ShelfHeightMetres + Edges3WaterAboveShelfMetres;
    // A 6 cm step over the water reads as a wet edge; 15 cm read as a kerb; 3 cm z-fights with the water surface in blocks (round 7).
    // Raised to 3.6 in World Look round 15 on a misreading (the reference's grey band under the sand is the rock MARGIN on the top, not a wall); restored to 1.66 in round 17.
    const float Edges3SandHeightMetres = 1.66f;
    const float Edges3ShelfHeightMetres = 1.35f;
    // 0.3 m under: faint but visible top-left ledges (0.4 m vanished under the deep colour, round 8).
    // Round 14 (observer): at 0.3 m under it read as a pale slab; the reference shows only a faint dark shape there.
    const float Edges3LeftShelfHeightMetres = 1.22f;
    const float Edges3NeedlesHeightMetres = Edges3SandHeightMetres + 0.35f;
    // A submerged foot makes the needles wall a ~1 m step (63 degree lean); that slope reaches ~2 m out, so the foot extends 2 m.
    // Round 16 (D-32): back to an absolute 1.0 m; the round 15 relative 2.94 m stood out of the water as a dark block.
    const float Edges3NeedlesFootHeightMetres = 1.0f;
    const float Edges3NeedlesFootOutsetMetres = 2.0f;

    // Traced from the owner's yellow geometry lines (sheet_edges3_groundGeometry.png, 2026-11-29); regenerate with
    // Tools/terrain_edge_mock/trace_owner_geometry.py. The ragged detail in the reference is texture, not outline.
    static readonly Vector2[] Edges3SandOutline =
    {
        new Vector2(1693, 380), new Vector2(1658, 348), new Vector2(1617, 251), new Vector2(1597, 229),
        new Vector2(1545, 221), new Vector2(1466, 180), new Vector2(1435, 113), new Vector2(1423, 101),
        new Vector2(1423, 77), new Vector2(1399, 36), new Vector2(1397, 12), new Vector2(1354, 0),
        new Vector2(1202, 0), new Vector2(1178, 8), new Vector2(1142, 38), new Vector2(1073, 47),
        new Vector2(1045, 63), new Vector2(1014, 69), new Vector2(891, 152), new Vector2(769, 176),
        new Vector2(753, 192), new Vector2(698, 223), new Vector2(680, 243), new Vector2(668, 302),
        new Vector2(630, 346), new Vector2(609, 411), new Vector2(589, 441), new Vector2(589, 502),
        new Vector2(613, 512), new Vector2(704, 522), new Vector2(1018, 508), new Vector2(1087, 532),
        new Vector2(1188, 532), new Vector2(1217, 526), new Vector2(1302, 547), new Vector2(1362, 549),
        new Vector2(1423, 508), new Vector2(1451, 478), new Vector2(1535, 445), new Vector2(1595, 418),
        new Vector2(1640, 405), new Vector2(1672, 403), new Vector2(1691, 397)
    };

    static readonly Vector2[] Edges3ConnectorOutline =
    {
        new Vector2(1682, 496), new Vector2(1636, 484), new Vector2(1540, 486), new Vector2(1496, 540),
        new Vector2(1464, 565), new Vector2(1379, 607), new Vector2(1364, 603), new Vector2(1360, 551),
        new Vector2(1425, 508), new Vector2(1443, 484), new Vector2(1547, 433), new Vector2(1571, 431),
        new Vector2(1626, 405), new Vector2(1666, 401), new Vector2(1694, 417)
    };

    static readonly Vector2[] Edges3ShelfOutline =
    {
        new Vector2(1840, 838), new Vector2(1812, 856), new Vector2(1763, 866), new Vector2(1704, 866),
        new Vector2(1662, 856), new Vector2(1589, 854), new Vector2(1504, 889), new Vector2(1291, 872),
        new Vector2(1223, 856), new Vector2(1000, 862), new Vector2(953, 874), new Vector2(917, 874),
        new Vector2(885, 864), new Vector2(866, 838), new Vector2(879, 759), new Vector2(895, 721),
        new Vector2(907, 662), new Vector2(905, 590), new Vector2(912, 500), new Vector2(930, 410), new Vector2(1100, 395),
        new Vector2(1280, 410), new Vector2(1380, 460), new Vector2(1395, 540), new Vector2(1409, 597),
        new Vector2(1486, 551), new Vector2(1545, 486), new Vector2(1642, 486), new Vector2(1737, 543),
        new Vector2(1731, 646), new Vector2(1749, 652), new Vector2(1755, 674), new Vector2(1765, 684),
        new Vector2(1769, 729), new Vector2(1791, 745), new Vector2(1826, 751), new Vector2(1830, 789),
        new Vector2(1846, 814)
    };

    static readonly Vector2[] Edges3LeftShelfOutline =
    {
        new Vector2(120, 55), new Vector2(230, 45), new Vector2(330, 52), new Vector2(420, 40), new Vector2(520, 60), new Vector2(600, 85),
        new Vector2(660, 95), new Vector2(700, 135), new Vector2(690, 250), new Vector2(640, 272), new Vector2(600, 300), new Vector2(540, 288),
        new Vector2(470, 262), new Vector2(400, 252), new Vector2(330, 232), new Vector2(270, 242), new Vector2(200, 232), new Vector2(150, 238),
        new Vector2(116, 205), new Vector2(104, 160), new Vector2(102, 108), new Vector2(110, 72)
    };

    static readonly Vector2[] Edges3NeedlesOutline =
    {
        new Vector2(1440, 0), new Vector2(1470, 80), new Vector2(1560, 180), new Vector2(1680, 280), new Vector2(1720, 340),
        new Vector2(2000, 340), new Vector2(2000, 0)
    };

    const string TreePrefabPath = "Assets/Prefabs/Terrain/Features/tree1.prefab";
    const string TreesRootName = "Trees";

    // x, y = trunk base pixel in the 2000 x 1125 reference; z = height of the plane the tree stands on.
    static readonly Vector3[] Edges1TreeBases =
    {
        new Vector3(700, 145, Edges1MainHeightMetres + Edges1LeftTierExtraMetres), new Vector3(815, 50, Edges1MainHeightMetres),
        new Vector3(945, 140, Edges1MainHeightMetres), new Vector3(1175, 55, Edges1MainHeightMetres), new Vector3(1295, 200, Edges1MainHeightMetres)
    };

    static readonly Vector3[] Edges2TreeBases =
    {
        new Vector3(75, 70, 0f), new Vector3(210, 385, 0f), new Vector3(205, 830, 0f), new Vector3(565, 265, 0f), new Vector3(445, 580, 0f),
        new Vector3(530, 395, 0f), new Vector3(725, 340, 0f), new Vector3(860, 440, 0f), new Vector3(880, 790, 0f), new Vector3(940, 1080, 0f),
        new Vector3(1130, 900, 0f), new Vector3(1265, 835, 0f), new Vector3(1525, 900, 0f), new Vector3(1420, 1120, 0f), new Vector3(1790, 1010, 0f),
        new Vector3(1940, 1000, 0f), new Vector3(1590, 555, 0f), new Vector3(1790, 630, 0f), new Vector3(1945, 470, 0f), new Vector3(1085, 300, 0f),
        new Vector3(940, 80, 0f), new Vector3(990, 80, 0f), new Vector3(1515, 205, Edges2OutcropHeightMetres), new Vector3(1650, 230, Edges2OutcropHeightMetres),
        new Vector3(1775, 135, Edges2OutcropHeightMetres + Edges2OutcropUpperExtraMetres), new Vector3(1940, 135, 0f), new Vector3(1520, 20, Edges2OutcropHeightMetres),
        new Vector3(1790, 20, Edges2OutcropHeightMetres + Edges2OutcropUpperExtraMetres)
    };

    static readonly Vector3[] Edges3TreeBases =
    {
        new Vector3(1610, 25, Edges3NeedlesHeightMetres), new Vector3(1815, 100, Edges3NeedlesHeightMetres),
        new Vector3(1960, 80, Edges3NeedlesHeightMetres), new Vector3(1990, 20, Edges3NeedlesHeightMetres)
    };

    [MenuItem("Stitch Punk/Terrain/Dev/Edge Recreations/Build Edges1")]
    static void BuildEdges1FromMenu()
    {
        Debug.Log("[EdgeRecreations] " + Build(1));
    }

    [MenuItem("Stitch Punk/Terrain/Dev/Edge Recreations/Build Edges2")]
    static void BuildEdges2FromMenu()
    {
        Debug.Log("[EdgeRecreations] " + Build(2));
    }

    [MenuItem("Stitch Punk/Terrain/Dev/Edge Recreations/Build Edges3")]
    static void BuildEdges3FromMenu()
    {
        Debug.Log("[EdgeRecreations] " + Build(3));
    }

    public static string Build(int referenceNumber)
    {
        if (referenceNumber < 1 || referenceNumber > 3) return "Reference number must be 1, 2 or 3.";
        if (!AssetDatabase.IsValidFolder("Assets/Scenes/EdgeRecreations")) AssetDatabase.CreateFolder("Assets/Scenes", "EdgeRecreations");

        string name = "Edges" + referenceNumber;
        TerrainTestWorldBuilder.TerrainWorldBuildTarget target = new TerrainTestWorldBuilder.TerrainWorldBuildTarget
        {
            scenePath = ScenesFolder + "/" + name + ".unity",
            tileFolder = "Assets/Terrain/EdgeRecreations/" + name,
            subSceneName = name + "_Sub",
            subScenePath = ScenesFolder + "/" + name + "_Sub.unity",
            progressTitle = "Edge recreation " + referenceNumber
        };

        StringBuilder report = new StringBuilder();
        string worldReport = TerrainTestWorldBuilder.BuildWorld(target, 3, delegate(int tilesPerSide)
        {
            PopulateRecreation(referenceNumber, report);
        });
        return worldReport + " | " + report;
    }

    const string FillTextureFolder = "Assets/Textures/Terrain/Recreations/";
    const float RecreationLayerTileSizeMetres = 12f;

    // Run after Build with the scene's tile subscenes open. Plateau tops get their layer, everything else the scene's lower ground.
    public static string PaintGround(int referenceNumber)
    {
        if (referenceNumber < 1 || referenceNumber > 3) return "Reference number must be 1, 2 or 3.";
        string name = "Edges" + referenceNumber;
        TerrainPalette palette = CreateOrUpdatePalette(referenceNumber, "Assets/Terrain/EdgeRecreations/" + name + "/Palette_" + name + ".asset");

        // Edges3 sea floor is Grass, not Dirt (the stone-dirt edge-tile pair drew a pale band inside every sand edge, round 5); its Fill_SeaFloor differs from the Fill_Shelf tops.
        TerrainSplatLayer lowerGroundLayer = TerrainSplatLayer.Grass;
        // Same list and order the field is built from, so topPlateauIndex indexes it directly.
        List<TerrainPlateau> plateaus = TerrainSurfaceTileAssembly.FindLoadedPlateaus();
        Color32[] plateauTopColours = new Color32[plateaus.Count];
        for (int plateauIndex = 0; plateauIndex < plateaus.Count; plateauIndex++)
            plateauTopColours[plateauIndex] = TerrainSplatCodec.ColourOfLayer(PlateauTopLayer(referenceNumber, plateaus[plateauIndex].name));

        StringBuilder report = new StringBuilder();
        foreach (TerrainTile tile in Object.FindObjectsByType<TerrainTile>(FindObjectsInactive.Exclude))
        {
            tile.palette = palette;
            MeshRenderer tileRenderer = tile.GetComponent<MeshRenderer>();
            if (tileRenderer != null && tileRenderer.sharedMaterial != null) palette.ApplyToMaterial(tileRenderer.sharedMaterial);
            if (tile.tileData == null) TerrainTileAssets.EnsureTileData(tile);

            int resolution = TerrainTileAssets.MaskResolutionFor(tile);
            Color32[] overlay = new Color32[resolution * resolution];
            Color32 lowerColour = TerrainSplatCodec.ColourOfLayer(lowerGroundLayer);
            for (int texelIndex = 0; texelIndex < overlay.Length; texelIndex++) overlay[texelIndex] = lowerColour;

            float texelSizeMetres = TerrainTile.TileSizeMetres / resolution;
            float tileMinX = tile.tileCoordinate.x * TerrainTile.TileSizeMetres - TerrainTile.TileSizeMetres * 0.5f;
            float tileMinZ = tile.tileCoordinate.y * TerrainTile.TileSizeMetres - TerrainTile.TileSizeMetres * 0.5f;
            if (TerrainSurfaceTileAssembly.TryBuildFieldForTile(tile, out TerrainSurfaceField field))
            {
                for (int texelY = 0; texelY < resolution; texelY++)
                {
                    for (int texelX = 0; texelX < resolution; texelX++)
                    {
                        float worldX = tileMinX + (texelX + 0.5f) * texelSizeMetres;
                        float worldZ = tileMinZ + (texelY + 0.5f) * texelSizeMetres;
                        int topPlateauIndex = field.Sample(new Unity.Mathematics.float2(worldX, worldZ)).topPlateauIndex;
                        if (topPlateauIndex >= 0 && topPlateauIndex < plateauTopColours.Length)
                            overlay[texelY * resolution + texelX] = plateauTopColours[topPlateauIndex];
                    }
                }
            }

            int[] texelsPerLayer = new int[4];
            for (int texelIndex = 0; texelIndex < overlay.Length; texelIndex++)
            {
                Color32 texel = overlay[texelIndex];
                int layerIndex = texel.r > 0 ? 1 : texel.g > 0 ? 2 : texel.b > 0 ? 3 : 0;
                texelsPerLayer[layerIndex]++;
            }

            string overlayPath = TerrainTileAssets.PaintOverlayPath(tile.tileCoordinate);
            TerrainSplatCodec.WritePng(overlayPath, overlay, resolution, false);
            tile.tileData.paintOverlay = AssetDatabase.LoadAssetAtPath<Texture2D>(overlayPath);
            TerrainCompositor.Composite(tile);
            EditorUtility.SetDirty(tile);
            EditorUtility.SetDirty(tile.tileData);
            if (tile.gameObject.scene.IsValid()) EditorSceneManager.MarkSceneDirty(tile.gameObject.scene);
            report.Append(tile.name + ": dirt=" + texelsPerLayer[0] + " grass=" + texelsPerLayer[1] + " forest=" + texelsPerLayer[2]
                + " stone=" + texelsPerLayer[3] + "\n");
        }
        ApplyRecreationMaterialValues(referenceNumber);
        AssetDatabase.SaveAssets();
        return report.ToString();
    }

    // Strength 1 at 2.4 m took the shelf to .250 vs the reference .322 (round 15 probe); 0.6 at 1.8 m.
    static readonly Vector4 Edges3ShelfRimFadeLayers = new Vector4(0.6f, 0f, 0f, 0f);
    static readonly Color Edges3ShelfRimFadeMultiplier = new Color(0.55f, 0.66f, 0.74f, 1f);

    const string Edges3WaterMaterialPath = "Assets/Terrain/EdgeRecreations/Edges3/M_Water_Edges3.mat";

    // Value tables hand-tuned on the material assets; a rebuild reapplies them so they survive regeneration.
    static readonly (string propertyName, Vector4 value)[] Edges3WaterColours =
    {
        ("_WetBandColor", new Vector4(0.55f, 0.57f, 0.57f, 1f)),
        // Round 11: the reference foam is a soft pale wavy line, not froth with ink specks.
        // Round 12: one thin defined foam line (alpha 0.85).
        // Round 13: foam line alpha 0.75, softer against the shelf.
        ("_FoamLineColor", new Vector4(0.80f, 0.85f, 0.86f, 0.75f)),
        ("_FoamLineInkColor", new Vector4(0.10f, 0.17f, 0.20f, 0f)),
        ("_RippleDabColor", new Vector4(0.82f, 0.90f, 0.92f, 0.3f)),
        // Round 11: shallow water is translucent and lighter toward the shore (the sea floor shows through).
        // Round 12: shelves read as pale concrete (.393 vs .322); more water over them.
        // Round 13: shallow alpha 0.62 with depth soften 2.0 m: shelf .331 vs .322 (0.72 overshot to .235).
        ("_ShallowColor", new Vector4(0.30f, 0.35f, 0.38f, 0.58f)),
        ("_DeepColor", new Vector4(0.26f, 0.37f, 0.44f, 1.0f)),
        // Round 15: grey pebble shoals, not pale flat blobs (0.35 m islands at full alpha read as camouflage).
        // Round 18 (owner: pale outlined blobs): island strength (alpha) 0.85 -> 0 turns the islands off.
        ("_IslandColor", new Vector4(0.62f, 0.64f, 0.63f, 0f)),
        // One 3 m kelp blotch at alpha .5 read as a black hole in the left water (round 6).
        ("_KelpColor", new Vector4(0.12f, 0.20f, 0.24f, 0.3f))
    };

    static readonly (string propertyName, float value)[] Edges3WaterFloats =
    {
        // Round 12: a narrow, cleanly bounded wet band, not a noisy gradient.
        // Round 13: one thin broken foam line (offset 1.2, width 0.045, breakup 0.35, soften 2.4, max depth 0.3), not streaks along the shelf lip.
        // Round 15 (observer: lacy dotted foam): the line follows the unwobbled shore distance, cut by 3 m gap noise, width swelling 0.55-1.35x.
        ("_FoamLineSmoothSource", 1f),
        ("_WetBandWidthMetres", 0.5f), ("_WetBandWidthVariation", 0.3f), ("_FoamLineOffset", 0.4f), ("_FoamLineWidth", 0.07f),
        // Round 16 (D-33/D-34): line sits just off the waterline (offset 1.2 -> 0.25, width 0.06 -> 0.1, meander 0.8 -> 0.15 so it never crosses the shore,
        // scale 6 -> 3 m); opacity fades in over 0.3 m of shore distance so the wall meets the water softly.
        ("_ShoreSoftMetres", 0.3f),
        ("_FoamLineBreakup", 0.2f), ("_FoamLineWobbleMetres", 0.3f), ("_FoamLineWaveMetres", 0.3f), ("_FoamLineWaveScaleMetres", 1.5f),
        ("_FoamLineGapScaleMetres", 3f), ("_RippleDabFlow", 1f), ("_RippleDabFlowAngle", 15f), ("_RippleDabSizeMetres", 1.1f),
        ("_RippleDabDensity", 0.25f), ("_DepthRamp", 0.9f), ("_DepthSoftenMetres", 2.0f), ("_FoamLineMaxDepthMetres", 0f),
        ("_KelpScaleMetres", 1.2f), ("_IslandScaleMetres", 0.26f), ("_IslandReachMetres", 1.3f),
        // Round 12 (owner): the ragged shore foam band was the white froth; only the thin foam line stays. Islands were flat pale blobs.
        ("_FoamWidth", 0f)
    };

    const string WallMaterialPath = "Assets/Materials/Terrain/Terraces/M_CliffFace_Rock.mat";
    const string GradePresetFolder = "Assets/ScriptableObjects/Terrain/GradePresets/";

    // One wall material serves every scene, so its values are the same for all three; per-scene wall looks ride on the grade preset.
    // Hue solved from the open-wall median ((81,70,54) at (.86,.76,.66) vs reference (80,76,72); the dusk ambient is yellow, so blue
    // sits highest), then x0.6 linear for the face region (.352 vs .274) once the atlas contrast was pulled in (round 8b).
    // Then x1.12 for the face region (.247 vs .274) once rolled notches were off (round 8 final).
    // Round 9: bluer again on the whole-face atlas, which rendered yellow-beige (b/r 0.75 vs the reference's grey ~0.9).
    // Round 10: x1.45-1.5 once the broken-rock atlas was contrast-compressed (wall-only face .212 vs .311, rgb (58,53,45) vs (89,77,67)).
    // Round 11: x1.16 toward the reference wall-only face (rgb (76,67,57) vs (89,77,67)).
    // Round 12: main capture medians (100,89,77)/(105,93,81) vs reference (103,86,73)/(77,73,69), upper quartile ~15 % too light; x0.82.
    // Round 12 recheck: x0.82 overshot (medians (69-80,62-70,52-62), face .249 vs .311), so x0.9 of the round 11 value.
    // Round 13: stacked-rock atlas (mean 0.425) measured face .265 vs reference .311.
    // Round 14: the high-contrast stacked atlas plus the lighter relief shade measured .395 vs .311 at x0.9 and .234 at x0.56;
    // capture luminance is near linear in this multiplier, so x0.72 of the round 13 value.
    // Round 16: course ledges + ledge shade measured .242 vs .311 at this value x1; x1.285 by the linear fit.
    // Round 5B: x0.35 (value only) so the face sits below the lit ground, as the reference's does; lip follows it (no separate lip band).
    // Drawn formation (2026-11-29): warm grey-tan face, paler head, dark earth foot, read off the owner's Edges2ZoomOutline.png.
    static readonly Color Edges2WallFaceColour = new Color(0.33f, 0.295f, 0.26f); // round 14: x1.89 (hue kept) -> face luminance ~0.7 of the lit lower ground, was 0.17 (D-24)
    // The lip is the face's own stone (observer, round 11: the paler lip read as a cream parapet).
    // Round 14: the reference lip is a thin cool grey stone under the moss, lighter than the warm face but not cream.
    static readonly Color Edges2WallLipColour = new Color(0.47f, 0.43f, 0.37f);
    static readonly Color Edges2WallFootColour = new Color(0.235f, 0.205f, 0.185f);
    const float Edges2FaceAtlasMetresTall = 8f;
    // 1.35 turned the bright warm masses cream (round 10); the reference's warm planes are a gentle shift.
    static readonly Color Edges2WarmPlaneTint = new Color(1.15f, 1.05f, 0.92f);
    // Round 14: lighter toward the reference bank body (103,89,74).
    static readonly Color Edges2LowBankColour = new Color(0.38f, 0.31f, 0.24f);

    const string RimTransitionStripPath = "Assets/Textures/Terrain/RimTransitions/RimTransitionStrip.png";
    // x dab strength, y face ramp strength, z depth fraction, w metres per tile.
    static readonly Vector4 RimTransitionValues = new Vector4(1f, 1f, 0.4f, 8f);

    const string MarginClusterMaskPath = "Assets/Textures/Terrain/NoiseSources/MarginClusterMask.png";
    // Plain RGB = n * 0.5 + 0.5 data (not a Unity normal-map import); the wall shader unpacks it by hand.
    const string RockReliefNormalPath = "Assets/Textures/Terrain/RockRelief/RockRelief_Normal.png";
    const string RockReliefCavityPath = "Assets/Textures/Terrain/RockRelief/RockRelief_Cavity.png";
    const string RockReliefTopWrapPath = "Assets/Textures/Terrain/RockRelief/RockRelief_TopWrap.png";

    static void EnsureDataMaskImportSettings(string texturePath, TextureWrapMode wrapModeV)
    {
        TextureImporter importer = AssetImporter.GetAtPath(texturePath) as TextureImporter;
        if (importer == null)
        {
            Debug.LogWarning("[EdgeRecreations] Missing data mask texture " + texturePath);
            return;
        }
        bool differs = importer.sRGBTexture
            || importer.wrapModeU != TextureWrapMode.Repeat
            || importer.wrapModeV != wrapModeV
            || importer.filterMode != FilterMode.Trilinear
            || importer.textureCompression != TextureImporterCompression.Uncompressed
            || !importer.mipmapEnabled;
        if (!differs) return;
        importer.sRGBTexture = false;
        importer.wrapModeU = TextureWrapMode.Repeat;
        importer.wrapModeV = wrapModeV;
        importer.filterMode = FilterMode.Trilinear;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.mipmapEnabled = true;
        importer.SaveAndReimport();
    }

    static void ApplyRecreationWallValues()
    {
        Material wallMaterial = AssetDatabase.LoadAssetAtPath<Material>(WallMaterialPath);
        if (wallMaterial == null) return;
        // Minor facet creases inside a straight run read as curtain folds with hard tone steps (round 7).
        if (wallMaterial.HasProperty("_FacetToneSoftness")) wallMaterial.SetFloat("_FacetToneSoftness", 0.85f);
        // The jitter hashes the quantised normal angle; smoothed minor-crease normals turn it into vertical stripes (round 8).
        if (wallMaterial.HasProperty("_FacetValueJitter")) wallMaterial.SetFloat("_FacetValueJitter", 0f);
        // Every wall carries the shared formation (MC-D14); uv1.y >= 1 marks it: recesses darken, bulging columns lift.
        // Round 14 (observer): 0.8 darkened every relief groove into a hanging-drape fold and buried the face atlas.
        // Round 19: 0.45 with the quartered relief still drew fold shadows; the references' faces are one calm painted mass.
        if (wallMaterial.HasProperty("_ReliefShade")) wallMaterial.SetFloat("_ReliefShade", 0.15f);
        // Round 19: ledge shade off; at 0.6 it drew wavy horizontal strata bands and the references only have vertical cracks.
        if (wallMaterial.HasProperty("_LedgeShade")) wallMaterial.SetFloat("_LedgeShade", 0f);
        EnsureDataMaskImportSettings(RimTransitionStripPath, TextureWrapMode.Clamp);
        Texture2D rimTransitionStrip = AssetDatabase.LoadAssetAtPath<Texture2D>(RimTransitionStripPath);
        if (rimTransitionStrip != null && wallMaterial.HasProperty("_RimTransitionTex")) wallMaterial.SetTexture("_RimTransitionTex", rimTransitionStrip);
        if (wallMaterial.HasProperty("_RimTransition")) wallMaterial.SetVector("_RimTransition", RimTransitionValues);
        // Material properties (not globals) so the bindings survive a scene reopen.
        EnsureDataMaskImportSettings(MarginClusterMaskPath, TextureWrapMode.Repeat);
        EnsureDataMaskImportSettings(RockReliefNormalPath, TextureWrapMode.Clamp);
        EnsureDataMaskImportSettings(RockReliefCavityPath, TextureWrapMode.Clamp);
        EnsureDataMaskImportSettings(RockReliefTopWrapPath, TextureWrapMode.Clamp);
        Texture2D marginClusterTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(MarginClusterMaskPath);
        Texture2D rockReliefNormalTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(RockReliefNormalPath);
        Texture2D rockReliefCavityTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(RockReliefCavityPath);
        Texture2D rockReliefTopWrapTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(RockReliefTopWrapPath);
        if (wallMaterial.HasProperty("_MarginClusterTex")) wallMaterial.SetTexture("_MarginClusterTex", marginClusterTexture);
        if (wallMaterial.HasProperty("_RockReliefNormalTex")) wallMaterial.SetTexture("_RockReliefNormalTex", rockReliefNormalTexture);
        if (wallMaterial.HasProperty("_RockReliefCavityTex")) wallMaterial.SetTexture("_RockReliefCavityTex", rockReliefCavityTexture);
        if (wallMaterial.HasProperty("_RockReliefTopWrapTex")) wallMaterial.SetTexture("_RockReliefTopWrapTex", rockReliefTopWrapTexture);
        if (wallMaterial.HasProperty(TerrainCliffReliefPack.PackedRockReliefProperty)) wallMaterial.SetTexture(TerrainCliffReliefPack.PackedRockReliefProperty, TerrainCliffReliefPack.LoadPackedRockReliefTexture());
        if (wallMaterial.HasProperty("_RockReliefTopWrapEnabled")) wallMaterial.SetFloat("_RockReliefTopWrapEnabled", rockReliefTopWrapTexture != null ? 1f : 0f);
        if (wallMaterial.HasProperty("_RockReliefEnabled")) wallMaterial.SetFloat("_RockReliefEnabled", rockReliefNormalTexture != null && rockReliefCavityTexture != null ? 1f : 0f);
        if (wallMaterial.HasProperty("_RockReliefCavityDark")) wallMaterial.SetFloat("_RockReliefCavityDark", 0.45f);
        if (wallMaterial.HasProperty("_RockReliefNormalStrength")) wallMaterial.SetFloat("_RockReliefNormalStrength", 1f);
        TerrainSurfaceTileAssembly.BindDrawnFormation(wallMaterial);
        EditorUtility.SetDirty(wallMaterial);
        TerrainGradeApplier.BindMarginAtlasFromWallMaterial(wallMaterial);

        TerrainGradePreset nightBlue = AssetDatabase.LoadAssetAtPath<TerrainGradePreset>(GradePresetFolder + "Grade_NightBlue.asset");
        if (nightBlue != null)
        {
            // Round 11: face .157 vs the reference .167; lip equals face so the shoulder is no paler band.
            // Drawn formation (2026-11-29): dark navy face, a paler stone lip under the snow, a deep blue foot.
            nightBlue.wallFaceColour = new Color(0.27f, 0.30f, 0.47f);
            nightBlue.wallLipColour = new Color(0.50f, 0.55f, 0.74f);
            nightBlue.wallFootColour = new Color(0.20f, 0.23f, 0.37f);
            // Soft dabs (round 8) need a deeper spill: the reference scatters them over the upper ~40 % of the 7 m face.
            // Round 9: deeper spill and more specks so sparse dabs reach the lower two thirds.
            // Round 10 (observer): the dabs covered most of the top third; fewer, smaller, sparse below the lip.
            // Round 13: no white roll on the tucked shoulder.
            // Round 15: foot climb 1.6 -> 0.9 m; its dabs smeared into pale streaks over the flared skirt (observer: white teeth).
            // Round 19: the dab grids now thin with depth (solid at the rim, clusters, then dots), so the spill can run deep without covering the face.
            nightBlue.wallSnowCover = new Vector4(0.85f, 2.6f, 0.45f, 1.3f);
            nightBlue.wallSnowDabSizeScale = 1.3f;
            // Dapple placement is world-noise luck: picked by a 68-capture sweep scored on region luminance plus pattern correlation (round 7).
            nightBlue.cloudScaleMetres = 30f;
            nightBlue.cloudWind = new Vector2(0.342f, 0.940f);
            nightBlue.cloudStretchAlongWind = 2f;
            // The back-lit face sees mostly ambient; a higher share carries the diagonal dapple band across it (round 9).
            nightBlue.cloudAmbientShare = 0.9f;
            // Round 18: no dashed rim ink at the wall top; the edge is drawn by the band ramp alone.
            nightBlue.wallRimInkOff = 1f;
            // Look round 10: walls ignore the shadow map; one face shade sets the top/face ratio (estimate, retune from a capture).
            // Round 11: shade now scales ambient + sun (assumed 75 % ambient); 0.40 -> 0.61 targets top/face 1.45 from the measured 1.04.
            nightBlue.wallFaceShade01 = 0.40f;
            EditorUtility.SetDirty(nightBlue);
        }

        TerrainGradePreset duskOlive = AssetDatabase.LoadAssetAtPath<TerrainGradePreset>(GradePresetFolder + "Grade_DuskOlive.asset");
        if (duskOlive != null)
        {
            // Warm grey-brown on the big-plane plateau atlas; the blue-heavy round 7 values read as lavender plaster.
            duskOlive.wallFaceColour = Edges2WallFaceColour;
            duskOlive.wallLipColour = Edges2WallLipColour;
            duskOlive.wallFootColour = Edges2WallFootColour;
            Texture2D plateauAtlas = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/Terrain/CliffFaceStrips/CliffFace_Plateau.png");
            if (plateauAtlas != null) duskOlive.wallFaceAtlas = plateauAtlas;
            // Whole-face rock blocks at 128 px per metre; the banded strip squeezed them into plaster on a 4 m wall (round 9).
            duskOlive.wallFaceAtlasMetresTall = Edges2FaceAtlasMetresTall;
            duskOlive.wallWarmPlaneTint = Edges2WarmPlaneTint;
            // The 0.6 m pit wall leans into a slope; the reference bank is a brown band with a pale top edge (measured (103,89,74)).
            duskOlive.wallLowBankMaxHeightMetres = 1.3f;
            duskOlive.wallLowBankColour = Edges2LowBankColour;
            // A low dirt step, not a kerb (round 10): visible width varies along the run, faint top edge, hatching kept.
            // Round 14: a broken pale top edge, as in the reference.
            duskOlive.wallLowBankShape = new Vector3(0.85f, 0f, 0.6f);
            // The face's cover dabs are the moss top draping over the rim and the forest floor lapping onto the foot (round 11).
            // Round 14: deeper moss droop over the grey lip (A13).
            // Round 15: thicker still (observer: thin lip/moss droop). A pure-red probe showed the dabs render but only as thin sparse
            // streaks on the lip (linear falloff x clump cut), so bigger dabs and a deeper spill.
            duskOlive.wallSnowCover = new Vector4(0.95f, 2.0f, 0f, 0.5f);
            duskOlive.wallSnowDabSizeScale = 1.8f;
            // Round 16: dabs could not make moss droop read (sliced at a per-pixel coverage line); the rim cover hangs as 0.3-1.2 m lobes.
            duskOlive.wallSnowDroop = new Vector4(1f, 0.3f, 1.2f, 0.7f);
            // Round 18: no dashed rim ink at the wall top.
            duskOlive.wallRimInkOff = 1f;
            duskOlive.wallFaceShade01 = 0.60f; // round 13A (D-24): 0.34 -> 0.60
            EditorUtility.SetDirty(duskOlive);
        }

        TerrainGradePreset rainGrey = AssetDatabase.LoadAssetAtPath<TerrainGradePreset>(GradePresetFolder + "Grade_RainGrey.asset");
        if (rainGrey != null)
        {
            // The sand's 6 cm step shows only its lip band: wet-sand grey instead of dark brown, so no ink line (round 8).
            // Round 11: lean by height turns the 0.4 m shelf walls into 63 degree lips seen through the water; the reference shelf
            // lip is a pale rounded band, so the RainGrey wall is the shelf's own grey (dark values drew black bars).
            // Drawn formation (2026-11-29): the wet rock the sand ends on, darker than the sand, read off the Edges3 reference.
            rainGrey.wallFaceColour = new Color(0.31f, 0.33f, 0.355f);
            rainGrey.wallLipColour = rainGrey.wallFaceColour; // was (0.55,0.57,0.58): a paler lip band
            rainGrey.wallFootColour = new Color(0.24f, 0.26f, 0.285f);
            // The needles bank leans into a dark wet slope with hatching; the sand step also takes it but shows only its pale top edge.
            // The needles slope is a 2.17 m wall down to the sea floor (mesh uv1, round 10 probe); only leaned walls take the bank look.
            rainGrey.wallLowBankMaxHeightMetres = 2.4f;
            // Round 10 (observer): a brown dirt slope in the needles' own colour family with needle litter, not a grey stone band.
            rainGrey.wallLowBankColour = new Color(0.24f, 0.19f, 0.15f);
            rainGrey.wallLowBankShape = new Vector3(1f, 1f, 0.15f);
            // Round 18: no rim ink. Round 20 (2026-11-29): water lowered so the steps are exposed and the flat colour read as a strap;
            // restore 1.9 only if the shelves go back under water.
            rainGrey.wallRimInkOff = 1f;
            rainGrey.wallFaceShade01 = 0.44f; // round 12A (D-20): 0.62 -> 0.44, final
            rainGrey.wallRimInkStrength01 = 0f; // the Edges3 reference has no outline stroke on the sand's rim
            rainGrey.wallPaintedStepMaxHeightMetres = 0f;
            rainGrey.wallPaintedStepColour = new Color(0.22f, 0.23f, 0.24f);
            EditorUtility.SetDirty(rainGrey);
        }
    }

    // A 2.1x, 0.55 m lane read as a planter kerb (round 8c).
    // Round 11: the wide pale lane read as a cream parapet; the reference lip is a thin chipped grey edge under the moss.
    static readonly Color Edges2RimLipMultiplier = new Color(1f, 1f, 1f, 1f);

    // Round 12: every wall gets a rock band on the top surface (in from the rim) and a rubble band on the lower surface (out from the foot).
    static readonly Vector4 RecreationRockMargin = new Vector4(1f, 1f, 0.35f, 1f);
    // Round 11B: x contact strength, y contact width m, z cast strength, w cast length as a fraction of wall height.
    static readonly Vector4 RecreationWallFootShadow = new Vector4(0.35f, 0.4f, 0.30f, 0.6f);
    // Wall-face bottom contact: x strength, y width m.
    static readonly Vector2 RecreationWallFaceFootContact = new Vector2(0.35f, 0.5f);
    const float FootFringeLightenMultiplier = 1.25f;
    const int TopFillPaletteLayerIndex = 3; // stone
    const int FootFringeAverageResolution = 16;

    static Color AverageLayerTextureColour(Texture layerTexture)
    {
        RenderTexture averageTarget = RenderTexture.GetTemporary(FootFringeAverageResolution, FootFringeAverageResolution, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        RenderTexture previousActive = RenderTexture.active;
        Graphics.Blit(layerTexture, averageTarget);
        RenderTexture.active = averageTarget;
        Texture2D readback = new Texture2D(FootFringeAverageResolution, FootFringeAverageResolution, TextureFormat.RGBA32, false, false);
        readback.ReadPixels(new Rect(0f, 0f, FootFringeAverageResolution, FootFringeAverageResolution), 0, 0);
        RenderTexture.active = previousActive;
        RenderTexture.ReleaseTemporary(averageTarget);
        Color[] pixels = readback.GetPixels();
        Object.DestroyImmediate(readback);
        // The readback is sRGB-encoded; the ground and wall shaders work in linear (project colour space Linear) and the ground applies no
        // per-layer tint (albedo = layer texture), so the linear average IS the fill colour the ground draws. Returned LINEAR, for every scene (D-42).
        Color linearSum = Color.black;
        foreach (Color pixel in pixels) linearSum += pixel.linear;
        return linearSum / pixels.Length;
    }
    // Round 9B (D-16): top lit brighter than the shaded face; round 8 measured top/face 0.83-0.90, reference ~1.4-1.7 (Edges1/3), target ~1.3.
    const float RecreationRockMarginTopLightGain = 1.0f;
    // Mid grey-blue rock: the rock margin reuses this colour, so it sits between the snow fill and the dark face.
    static readonly Color Edges1TopBandColour = new Color(0.34f, 0.37f, 0.46f);

    static void ApplyEdgeBandValues(Material groundMaterial, int referenceNumber, Texture2D slabTexture, Texture2D talusTexture)
    {
        Vector4 bandTopLayers = new Vector4(0f, 0f, 0f, 1f);
        Vector4 bandFootLayers;
        Vector4 widthPerWallMetre;
        Vector4 widthClamp;
        Color topColour;
        Color footColour;
        Vector4 ink;
        Vector4 topRamp;
        Vector4 widthShape;
        float dabCoreRatio;
        if (referenceNumber == 1)
        {
            bandFootLayers = new Vector4(1f, 1f, 1f, 0f);
            // Round 15: a wider slab band so rock reads between the snow dabs (A4); the foot rubble is dark, not pale cobbles.
            widthPerWallMetre = new Vector4(0.28f, 0.14f, 0f, 0f);
            widthClamp = new Vector4(0.12f, 2.8f, 0f, 0f);
            // Round 19 (owner: "missing the edges where the snowy top turns into the cliff side"): the slab band was too dark to read as flagstone.
            topColour = Edges1TopBandColour;
            footColour = new Color(0.40f, 0.44f, 0.55f);
            // Round 18: no ink along the band edge; a soft top ramp fades the band into the fill.
            ink = new Vector4(1.5f, 0f, 0.8f, 0.35f);
            topRamp = new Vector4(0.6f, 0.25f, 1f, 0f);
            // Round 19: minimum 0.15 -> 0.7 so the slab band runs the whole rim instead of fading in and out.
            widthShape = new Vector4(9f, 0.7f, 1.3f, 0.35f);
            // Round 16 (observer: the rim ended in bare rock): more of the top's snow dabs survive on the slab band, out to the edge.
            dabCoreRatio = 2.6f;
        }
        else if (referenceNumber == 2)
        {
            bandFootLayers = new Vector4(1f, 1f, 1f, 0f);
            // Round 18: a thin chipped lip (x 0.12 -> 0.06), no ink, soft top ramp.
            widthPerWallMetre = new Vector4(0.06f, 0.12f, 0f, 0f);
            widthClamp = new Vector4(0.12f, 1.6f, 0f, 0f);
            topColour = new Color(0.44f, 0.42f, 0.38f);
            footColour = new Color(0.34f, 0.30f, 0.25f);
            ink = new Vector4(1.5f, 0f, 0f, 0.3f);
            topRamp = new Vector4(0.5f, 0.2f, 0.6f, 0f);
            widthShape = new Vector4(8f, 0.1f, 1.5f, 0.3f);
            dabCoreRatio = 2.4f;
        }
        else
        {
            // Round 13: mottled wet rock (the dark cobble band swallowed the sand), long thin and long wide stretches, ~0-2.2 m.
            // The sand step is only ~1.7 m tall and the reference rock band is ~1-2 m, hence the wider top band.
            // Round 18: no talus cobbles at the sand foot (bandFootLayers (1,1,0,0) -> zero), no ink, wide soft top ramp.
            bandFootLayers = Vector4.zero;
            // Round 17: with edge tiles on, the band width is measured against a fixed 4 m wall, so these are scaled to the 1.7 m step.
            // Round 18a (observer: the pale band read as a raised grey tray): a dark wet-rock wash ~0.4-1.1 m wide all round (18b at ~1-2.5 m ate the sand).
            widthPerWallMetre = new Vector4(0.2f, 0.1f, 0f, 0f);
            widthClamp = new Vector4(0.35f, 2.5f, 0f, 0f);
            topColour = new Color(0.30f, 0.31f, 0.32f);
            footColour = new Color(0.45f, 0.47f, 0.48f);
            ink = new Vector4(1.5f, 0f, 0f, 0.25f);
            topRamp = new Vector4(0.8f, 0.25f, 0.5f, 0f);
            // Round 14 (observer: the band ringed the sand evenly): wide only where noise peaks. Round 18a: minimum 0.35, not negative (zero stretches left a pale tray edge).
            widthShape = new Vector4(11f, 0.5f, 1.4f, 0.3f);
            dabCoreRatio = 2.4f;
        }
        if (groundMaterial.HasProperty("_EdgeBandSlabTex")) groundMaterial.SetTexture("_EdgeBandSlabTex", slabTexture);
        if (groundMaterial.HasProperty("_EdgeBandTalusTex")) groundMaterial.SetTexture("_EdgeBandTalusTex", talusTexture);
        if (groundMaterial.HasProperty("_EdgeBandTileMetres")) groundMaterial.SetFloat("_EdgeBandTileMetres", 3f);
        if (groundMaterial.HasProperty("_EdgeBandTop")) groundMaterial.SetVector("_EdgeBandTop", bandTopLayers);
        if (groundMaterial.HasProperty("_EdgeBandFoot")) groundMaterial.SetVector("_EdgeBandFoot", bandFootLayers);
        if (groundMaterial.HasProperty("_EdgeBandWidthPerWallMetre")) groundMaterial.SetVector("_EdgeBandWidthPerWallMetre", widthPerWallMetre);
        if (groundMaterial.HasProperty("_EdgeBandWidthClamp")) groundMaterial.SetVector("_EdgeBandWidthClamp", widthClamp);
        if (groundMaterial.HasProperty("_EdgeBandTopColour")) groundMaterial.SetColor("_EdgeBandTopColour", topColour);
        if (groundMaterial.HasProperty("_EdgeBandFootColour")) groundMaterial.SetColor("_EdgeBandFootColour", footColour);
        if (groundMaterial.HasProperty("_EdgeBandInk")) groundMaterial.SetVector("_EdgeBandInk", ink);
        if (groundMaterial.HasProperty("_EdgeBandTopRamp")) groundMaterial.SetVector("_EdgeBandTopRamp", topRamp);
        if (groundMaterial.HasProperty("_EdgeBandWidthShape")) groundMaterial.SetVector("_EdgeBandWidthShape", widthShape);
        if (groundMaterial.HasProperty("_EdgeBandDabCoreRatio")) groundMaterial.SetFloat("_EdgeBandDabCoreRatio", dabCoreRatio);
        // Round 16 (observer: the Edges1 foot lost its snow): the foot drift dabs are drawn again over the rubble band.
        if (groundMaterial.HasProperty("_EdgeBandFootKeepDrift")) groundMaterial.SetFloat("_EdgeBandFootKeepDrift", referenceNumber == 1 ? 1f : 0f);
    }

    internal static void ApplyRecreationMaterialValues(int referenceNumber)
    {
        (string propertyName, float value)[] groundFloats;
        if (referenceNumber == 1)
            // Width 2.6 at full strength blew out to white where a sunlit cloud gap crossed the drift (round 10 blob at x ~900, y ~915).
            groundFloats = new[] { ("_FootDriftWidth", 1.8f), ("_FootDriftSourceLayer", 3f) };
        else if (referenceNumber == 2)
            groundFloats = new[] { ("_FootHatchWidth", 1.2f), ("_FootHatchStripDarken", 0.6f), ("_RimDarkenWidth", 0.001f), ("_RimDarkenRaggedness", 1f) };
        else
            // The needles bank sheds its own fill onto the sand as a sloped dirt band instead of a hatched step.
            // A wide ragged wet rim replaces the sand's hard bottom edge (round 8).
            // Round 12 (owner: textures end cleanly at the edge): rim darken, wet margin and wet dapple are off; the rock band carries the edge.
            // Round 15: the rim lane (Dirt = the shelf tops only) fades the shelves toward deep water, as the reference's do.
            groundFloats = new[] { ("_RimDarkenRaggedness", 1f), ("_RimDarkenWidth", 0.001f), ("_FootDriftWidth", 1.3f), ("_FootDriftSourceLayer", 2f),
                ("_RimWetDappleReach", 2.9f), ("_RimWetMarginWidth", 0.6f) };

        Texture2D slabTexture = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/Terrain/EdgeBands/EdgeBand_Slab.png");
        Texture2D talusTexture = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/Terrain/EdgeBands/EdgeBand_Talus.png");
        // Edges3's wet rock band is mottled, not paved; falls back to the slab until the PNG is imported.
        if (referenceNumber == 3)
        {
            Texture2D mottleTexture = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/Terrain/EdgeBands/EdgeBand_Mottle.png");
            if (mottleTexture != null) slabTexture = mottleTexture;
            // Round 18: a smooth dark wash band, no plates; falls back to the mottle when missing.
            Texture2D wetRockTexture = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/Terrain/EdgeBands/EdgeBand_WetRock.png");
            if (wetRockTexture != null) slabTexture = wetRockTexture;
        }
        else
        {
            // Round 18: big plates with few cracks instead of the busy slab; falls back to the old slab when missing.
            Texture2D snowSlabTexture = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/Terrain/EdgeBands/EdgeBand_SnowSlab.png");
            if (snowSlabTexture != null) slabTexture = snowSlabTexture;
        }
        EnsureDataMaskImportSettings(MarginClusterMaskPath, TextureWrapMode.Repeat);
        Texture2D marginClusterMask = AssetDatabase.LoadAssetAtPath<Texture2D>(MarginClusterMaskPath);
        // Lower ground under the walls: Edges1/2 Grass layer (palette layer 1), Edges3 sand = Stone layer (palette layer 3).
        int footFringePaletteLayerIndex = referenceNumber == 3 ? 3 : 1;
        bool footFringeColourRead = false;
        // Plateau tops are the Stone layer in every recreation scene (PlateauTopLayer): its average is the top's fill, which the rim clumps must equal.
        bool topFillColourRead = false;
        Color topFillColourLinear = Color.white;
        // Alpha is the fringe strength: stays 0 (fringe off, never white) unless a lower-ground layer colour is read; Edges3 has no tuft fringe.
        Color footFringeColour = new Color(0f, 0f, 0f, 0f);
        foreach (TerrainTile tile in Object.FindObjectsByType<TerrainTile>(FindObjectsInactive.Exclude))
        {
            MeshRenderer tileRenderer = tile.GetComponent<MeshRenderer>();
            if (tileRenderer == null || tileRenderer.sharedMaterial == null) continue;
            Material groundMaterial = tileRenderer.sharedMaterial;
            if (!topFillColourRead && tile.palette != null)
            {
                Texture topFillLayerTexture = tile.palette.GetLayer(TopFillPaletteLayerIndex).layerTexture;
                if (topFillLayerTexture != null)
                {
                    topFillColourLinear = AverageLayerTextureColour(topFillLayerTexture);
                    topFillColourRead = true;
                }
            }
            if (!footFringeColourRead && tile.palette != null)
            {
                Texture footFringeLayerTexture = tile.palette.GetLayer(footFringePaletteLayerIndex).layerTexture;
                if (footFringeLayerTexture != null)
                {
                    Color layerColour = AverageLayerTextureColour(footFringeLayerTexture);
                    footFringeColour = new Color(
                        Mathf.Min(1f, layerColour.r * FootFringeLightenMultiplier),
                        Mathf.Min(1f, layerColour.g * FootFringeLightenMultiplier),
                        Mathf.Min(1f, layerColour.b * FootFringeLightenMultiplier), referenceNumber == 3 ? 0f : 1f);
                    footFringeColourRead = true;
                }
            }
            if (groundMaterial.HasProperty("_WallFootShadow"))
                groundMaterial.SetVector("_WallFootShadow", RecreationWallFootShadow);
            foreach ((string propertyName, float value) in groundFloats)
                if (groundMaterial.HasProperty(propertyName)) groundMaterial.SetFloat(propertyName, value);
            // Snow top's fill drifts onto the lower ground in dabs (Edges1 only).
            if (groundMaterial.HasProperty("_FootDrift"))
                groundMaterial.SetVector("_FootDrift", referenceNumber == 1 ? new Vector4(0f, 0.65f, 0f, 0f) : referenceNumber == 3 ? new Vector4(0f, 0f, 0f, 1f) : Vector4.zero);
            // Round 12 (owner: clean termination): the round 9/11 wet dapple and noisy wet margin are off for every scene.
            // Round 16: off everywhere; on the Edges3 sand it lifted every below-mean fill pixel to the mean away from the rim (spread .088 -> .080).
            if (groundMaterial.HasProperty("_RimWetDapple"))
                groundMaterial.SetVector("_RimWetDapple", Vector4.zero);
            if (groundMaterial.HasProperty("_RimWetMargin"))
                groundMaterial.SetVector("_RimWetMargin", Vector4.zero);
            if (groundMaterial.HasProperty("_RockMargin"))
            {
                Vector4 rockMargin = RecreationRockMargin;
                groundMaterial.SetVector("_RockMargin", rockMargin);
            }
            if (groundMaterial.HasProperty("_RockMarginTopLightGain"))
                groundMaterial.SetFloat("_RockMarginTopLightGain", RecreationRockMarginTopLightGain);
            if (marginClusterMask != null && groundMaterial.HasProperty("_MarginClusterTex"))
                groundMaterial.SetTexture("_MarginClusterTex", marginClusterMask);
            if (groundMaterial.HasProperty("_RimWetMarginColor"))
                groundMaterial.SetColor("_RimWetMarginColor", new Color(0.62f, 0.64f, 0.67f, 1f));
            // Edges2 uses the rim lane to lighten: above-1 multipliers turn the dark forest floor into a warm grey rock lip.
            if (referenceNumber == 2 && groundMaterial.HasProperty("_RimDarkenColor"))
                groundMaterial.SetColor("_RimDarkenColor", Edges2RimLipMultiplier);
            if (referenceNumber == 3)
            {
                // Round 5B: shelf rim fade off (0.6 -> 0), width 1.8 -> 0.001; it drew the inner contour ring parallel to the rim.
                if (groundMaterial.HasProperty("_RimDarken")) groundMaterial.SetVector("_RimDarken", Vector4.zero);
                if (groundMaterial.HasProperty("_RimDarkenColor")) groundMaterial.SetColor("_RimDarkenColor", Edges3ShelfRimFadeMultiplier);
            }
            ApplyEdgeBandValues(groundMaterial, referenceNumber, slabTexture, talusTexture);
            SilenceGroundSideWallEdgeEffects(groundMaterial);
            EditorUtility.SetDirty(groundMaterial);
        }
        Shader.SetGlobalVector("_CliffFootContactShadow", new Vector4(RecreationWallFaceFootContact.x, RecreationWallFaceFootContact.y, 0f, 0f));
        Shader.SetGlobalVector("_CliffFootFringeColour", new Vector4(footFringeColour.r, footFringeColour.g, footFringeColour.b, footFringeColour.a));
        ApplyRecreationWallValues();
        // D-42: the wall's cap/snow colour (rim clumps, cover dabs) is the top fill layer's linear average, not an authored constant.
        // The applier pushes preset.wallSnowColour.linear every frame, so the preset stores the gamma-encoded value to round-trip.
        TerrainGradeApplier gradeApplier = Object.FindFirstObjectByType<TerrainGradeApplier>();
        if (topFillColourRead && gradeApplier != null && gradeApplier.preset != null)
        {
            gradeApplier.preset.wallSnowColour = topFillColourLinear.gamma;
            EditorUtility.SetDirty(gradeApplier.preset);
        }

        if (referenceNumber != 3) return;
        Material waterMaterial = AssetDatabase.LoadAssetAtPath<Material>(Edges3WaterMaterialPath);
        if (waterMaterial == null)
        {
            Debug.LogWarning("[EdgeRecreations] Missing water material " + Edges3WaterMaterialPath);
            return;
        }
        foreach ((string propertyName, Vector4 value) in Edges3WaterColours)
            if (waterMaterial.HasProperty(propertyName)) waterMaterial.SetColor(propertyName, value);
        foreach ((string propertyName, float value) in Edges3WaterFloats)
            if (waterMaterial.HasProperty(propertyName)) waterMaterial.SetFloat(propertyName, value);
        EditorUtility.SetDirty(waterMaterial);
    }

    // The cliff transition strips (TerrainCliffTransitionStripBuilder) now draw the rock lip on the top and the apron at the foot.
    // The older ground-shader versions of the same thing sat on a world grid or a noise cut and would show through beside the strips.
    static void SilenceGroundSideWallEdgeEffects(Material groundMaterial)
    {
        string[] vectorProperties = { "_RockMargin", "_RimDarken", "_FootHatch", "_EdgeBandTop", "_EdgeBandFoot", "_FootDrift" };
        foreach (string propertyName in vectorProperties)
            if (groundMaterial.HasProperty(propertyName)) groundMaterial.SetVector(propertyName, Vector4.zero);
        // The skirt covers the contact line; the wall's cast shadow (z) stays.
        if (groundMaterial.HasProperty("_WallFootShadow"))
        {
            Vector4 wallFootShadow = groundMaterial.GetVector("_WallFootShadow");
            wallFootShadow.x = 0f;
            groundMaterial.SetVector("_WallFootShadow", wallFootShadow);
        }
    }

    static TerrainSplatLayer PlateauTopLayer(int referenceNumber, string plateauName)
    {
        if (referenceNumber == 2) return plateauName.Contains("DirtPit") ? TerrainSplatLayer.Dirt : TerrainSplatLayer.Stone;
        if (referenceNumber == 3)
        {
            // The foot is a 2 m outset of the needles that reaches into the retraced sand's edge band; it must paint as sand, not needles.
            if (plateauName.Contains("NeedlesFoot")) return TerrainSplatLayer.Stone;
            if (plateauName.Contains("Needles")) return TerrainSplatLayer.Forest;
            if (plateauName.Contains("Sand")) return TerrainSplatLayer.Stone;
            return TerrainSplatLayer.Dirt;
        }
        return TerrainSplatLayer.Stone;
    }

    internal static TerrainPalette CreateOrUpdatePalette(int referenceNumber, string palettePath)
    {
        TerrainPalette palette = AssetDatabase.LoadAssetAtPath<TerrainPalette>(palettePath);
        if (palette == null)
        {
            palette = ScriptableObject.CreateInstance<TerrainPalette>();
            AssetDatabase.CreateAsset(palette, palettePath);
        }

        Texture2D snow = LoadFill("Fill_Snow");
        Texture2D blueGround = LoadFill("Fill_BlueGround");
        Texture2D forestFloor = LoadFill("Fill_ForestFloor");
        Texture2D darkBank = LoadFill("Fill_DarkBank");
        Texture2D sand = LoadFill("Fill_Sand");
        Texture2D shelf = LoadFill("Fill_Shelf");
        Texture2D needles = LoadFill("Fill_Needles");
        Texture2D seaFloor = LoadFill("Fill_SeaFloor");

        Texture2D snowTufts = LoadTufts("EdgeTufts_Snow");
        Texture2D snowPileTufts = LoadTufts("EdgeTufts_SnowPiles");
        Texture2D forestGrassTufts = LoadTufts("EdgeTufts_ForestGrass");
        Texture2D mossTufts = LoadTufts("EdgeTufts_Moss");
        Texture2D frostGrassTufts = LoadTufts("EdgeTufts_FrostGrass");

        // Layer tint never reaches the ground material (TerrainPaletteLayer.tint is authoring/strategic only), so values live in the fills.
        if (referenceNumber == 1)
        {
            // Round 15 (observer: pale blocky white teeth at the foot): the scalloped snow-pile cards are off; the ground's
            // foot drift dabs and the dark rubble band carry the foot, as the reference's soft dabs over dark rubble.
            // World Look round 28 (owner: put the drawn edge images back): the lower ground's drawn frost-grass tufts climb the foot
            // (cards only grow from the lower layer at a foot; the snow top keeps the wall shader's authored rim dabs, so no second overhang).
            palette.dirt = WithTuftShape(RecreationLayer(palette.dirt, blueGround, frostGrassTufts, 0f, 0f), 1.0f, 0.6f);
            palette.grass = WithTuftShape(RecreationLayer(palette.grass, blueGround, frostGrassTufts, 0f, 0f), 1.0f, 0.6f);
            palette.forest = WithTuftShape(RecreationLayer(palette.forest, blueGround, frostGrassTufts, 0f, 0f), 1.0f, 0.6f);
            // Round 14: snow rim tuft cards lined up into a flat pale strip on the long straight runs (MC-D15 outlines);
            // the wall shader's rim snow dabs carry the soft turnover instead.
            palette.stone = RecreationLayer(palette.stone, snow, null, 0f, 0f);
            // Reference snow dabs are about 0.5 m across; the fill's dabs come out that size at 8 m per repeat.
            palette.stone.tileSizeMetres = 8f;
        }
        else if (referenceNumber == 2)
        {
            // Dirt is the pit floor beyond the bank; its hatching is the only part of the bank this camera can see (A13).
            palette.dirt = RecreationLayer(palette.dirt, darkBank, null, 0f, 1f);
            // Round 28: tuft atlases back at their pre-run size and coverage (round 5B had them off for evenly spaced teeth); TerrainEdgeTuftPlacement
            // already jitters step position, picks a random atlas cell and width per card and leaves gaps from clump noise, so no even comb returns.
            palette.grass = WithTuftShape(RecreationLayer(palette.grass, forestFloor, forestGrassTufts, 0f, 0f), 1.6f, 0.85f);
            palette.forest = WithTuftShape(RecreationLayer(palette.forest, forestFloor, forestGrassTufts, 0f, 0f), 1.6f, 0.85f);
            // The outcrop top's rim lane lightens into a rounded rock lip (round 8).
            // Round 9: its own cooler, darker moss-and-needle fill (top measured (43,41,30) on the forest floor vs reference (35,40,39)).
            // Round 10: a heavier drooping moss drape over the lip (A13 "grass cap droops over a paler lip").
            palette.stone = WithTuftShape(RecreationLayer(palette.stone, LoadFill("Fill_OutcropTop"), LoadTufts("EdgeTufts_MossCap"), 1f, 0f), 4.0f, 0.95f);
        }
        else
        {
            // Shelves sit under water and sand has no tufts (MC-L5); the sand gets the wet rim instead.
            palette.dirt = RecreationLayer(palette.dirt, shelf, null, 0f, 0f);
            palette.grass = RecreationLayer(palette.grass, seaFloor, null, 0f, 0f);
            // Moss tufts read as pale blobs on the needles rim (round 10); the brown bank litter carries that edge instead.
            palette.forest = RecreationLayer(palette.forest, needles, null, 0f, 0f);
            // The needles bank hatches the sand at its foot.
            palette.stone = RecreationLayer(palette.stone, sand, null, 0.8f, 0f);
        }
        EditorUtility.SetDirty(palette);
        AssetDatabase.SaveAssets();
        return palette;
    }

    static TerrainPaletteLayer RecreationLayer(TerrainPaletteLayer layer, Texture2D texture, Texture2D edgeTuftAtlas, float rimDarken, float footHatch)
    {
        layer.layerTexture = texture;
        layer.edgeTuftAtlas = edgeTuftAtlas;
        layer.rimDarken = rimDarken;
        layer.footHatch = footHatch;
        layer.edgeTuftSizeScale = 0f;
        layer.edgeTuftCoverageMin = 0f;
        layer.tileSizeMetres = RecreationLayerTileSizeMetres;
        layer.tint = Color.white;
        return layer;
    }

    static TerrainPaletteLayer WithTuftShape(TerrainPaletteLayer layer, float tuftSizeScale, float tuftCoverageMin)
    {
        layer.edgeTuftSizeScale = tuftSizeScale;
        layer.edgeTuftCoverageMin = tuftCoverageMin;
        return layer;
    }

    const string TuftTextureFolder = "Assets/Textures/Terrain/EdgeTufts/";

    static Texture2D LoadTufts(string atlasName)
    {
        string atlasPath = TuftTextureFolder + atlasName + ".png";
        TextureImporter importer = AssetImporter.GetAtPath(atlasPath) as TextureImporter;
        if (importer != null && (importer.wrapMode != TextureWrapMode.Clamp || !importer.alphaIsTransparency))
        {
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.alphaIsTransparency = true;
            importer.SaveAndReimport();
        }
        Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(atlasPath);
        if (texture == null) Debug.LogWarning("[EdgeRecreations] Missing tuft atlas " + atlasPath);
        return texture;
    }

    static Texture2D LoadFill(string fillName)
    {
        string fillPath = FillTextureFolder + fillName + ".png";
        TextureImporter importer = AssetImporter.GetAtPath(fillPath) as TextureImporter;
        if (importer != null && importer.wrapMode != TextureWrapMode.Repeat)
        {
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.SaveAndReimport();
        }
        Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(fillPath);
        if (texture == null) Debug.LogWarning("[EdgeRecreations] Missing fill texture " + fillPath);
        return texture;
    }

    static void PopulateRecreation(int referenceNumber, StringBuilder report)
    {
        // Matched to the references' scale: a 1.5 m character stands about 110 px tall there (about 73 px per metre).
        float cameraDistanceMetres = referenceNumber == 1 ? 30f : referenceNumber == 2 ? 30f : 26f;
        Camera camera = CreateRecreationCamera(cameraDistanceMetres);

        CreatePlateaus(referenceNumber, camera);
        PlaceTrees(referenceNumber, camera, null);
        if (referenceNumber == 3) PlaceEdges3Props(camera, null);

        // New tile subscenes are created closed, so their TerrainTile objects are not loaded until opened.
        List<Unity.Scenes.SubScene> tileSubScenes = new List<Unity.Scenes.SubScene>();
        foreach (Unity.Scenes.SubScene subScene in Object.FindObjectsByType<Unity.Scenes.SubScene>(FindObjectsInactive.Include))
            if (subScene.name.StartsWith("Tile_")) tileSubScenes.Add(subScene);
        Unity.Scenes.Editor.SubSceneUtility.EditScene(tileSubScenes.ToArray());

        int rebuiltTiles = 0;
        foreach (TerrainTile tile in Object.FindObjectsByType<TerrainTile>(FindObjectsInactive.Exclude))
        {
            TerrainTileBuilder.Rebuild(tile);
            rebuiltTiles++;
        }
        if (referenceNumber == 3) TerrainWaterBaker.RebakeAllWater(false);
        KeepSingleDirectionalLight();
        report.Append("tilesRebuilt=" + rebuiltTiles);
    }

    internal const string PlateausRootName = "Plateaus";

    // Replaces only the plateaus, water body and trees of the open recreation scene, so its hand-set light, grade and camera survive.
    public static string RelayoutOpenScene(int referenceNumber)
    {
        if (referenceNumber < 1 || referenceNumber > 3) return "Reference number must be 1, 2 or 3.";
        GameObject cameraObject = GameObject.Find("RecreationCamera");
        if (cameraObject == null) return "No RecreationCamera in the open scene.";
        Camera camera = cameraObject.GetComponent<Camera>();

        GameObject existingPlateaus = GameObject.Find(PlateausRootName);
        if (existingPlateaus != null) Object.DestroyImmediate(existingPlateaus);
        int plateauCount = CreatePlateaus(referenceNumber, camera);
        string treeReport = ReplaceTreesInOpenScene(referenceNumber);
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
        return "plateaus=" + plateauCount + " " + treeReport;
    }

    static int CreatePlateaus(int referenceNumber, Camera camera)
    {
        GameObject plateausRoot = new GameObject(PlateausRootName);
        SceneManager.MoveGameObjectToScene(plateausRoot, EditorSceneManager.GetActiveScene());
        Transform root = plateausRoot.transform;

        TerrainCliffStyle dirtBankStyle = LoadStyle("DirtBank");

        if (referenceNumber == 1)
        {
            List<Vector2> leftTierRim = ProjectAll(camera, Edges1LeftTierRim, Edges1MainHeightMetres + Edges1LeftTierExtraMetres);
            TerrainCliffStyle snowRockStyle = LoadOrCreateStyleCopy(Edges1SnowRockStyleName, "Rock");
            CreatePlateau("Edges1_Cliff", root, BuildEdges1MainPolygon(camera, leftTierRim), Edges1MainHeightMetres, snowRockStyle);
            // Standing on the base ground, not a child; "Edges1_LeftTier" sorts after "Edges1_Cliff" so it wins where the two overlap.
            float tierHeight = Edges1MainHeightMetres + Edges1LeftTierExtraMetres;
            List<Vector2> tierEastSide = ProjectAll(camera, Edges1LeftTierEastSide, tierHeight);
            CreatePlateau("Edges1_LeftTier", root, BuildEdges1LeftTierPolygon(leftTierRim, tierEastSide), tierHeight, snowRockStyle);
        }
        else if (referenceNumber == 2)
        {
            TerrainCliffStyle sharedRockStyle = LoadOrCreateStyleCopy(Edges1SnowRockStyleName, "Rock");
            List<Vector2> rim = ProjectAll(camera, Edges2Rim, Edges2OutcropHeightMetres);
            CreatePlateau("Edges2_Outcrop", root, BuildEdges2OutcropPolygon(rim, ProjectAll(camera, Edges2OutcropEastSide, Edges2OutcropHeightMetres)),
                Edges2OutcropHeightMetres, sharedRockStyle);
            float upperBlockHeight = Edges2OutcropHeightMetres + Edges2OutcropUpperExtraMetres;
            CreatePlateau("Edges2_OutcropUpper", root,
                BuildEdges2OutcropPolygon(ProjectAll(camera, Edges2OutcropUpperRim, upperBlockHeight), ProjectAll(camera, Edges2OutcropUpperEastSide, upperBlockHeight)),
                upperBlockHeight, sharedRockStyle);
            PlaceEdges2CaveMouth(camera, root);
            List<Vector2> bank = ProjectAll(camera, Edges2Bank, Edges2BankRidgeHeightMetres);
            CreatePlateau("Edges2_DirtPit", root, BuildEdges2BankRidgePolygon(bank), Edges2BankRidgeHeightMetres, dirtBankStyle);
        }
        else
        {
            TerrainCliffStyle sharedRockStyle = LoadOrCreateStyleCopy(Edges1SnowRockStyleName, "Rock");
            CreatePlateau("Edges3_Sand", root, ProjectAll(camera, Edges3SandOutline, Edges3SandHeightMetres), Edges3SandHeightMetres, sharedRockStyle);
            // Overlaps resolve to the later plateau in name-sorted path order, so the shelves sort before "Edges3_Sand" and the sand wins where they overlap.
            CreatePlateau("Edges3_AShelf", root, ProjectAll(camera, Edges3ShelfOutline, Edges3ShelfHeightMetres), Edges3ShelfHeightMetres, sharedRockStyle);
            CreatePlateau("Edges3_AConnector", root, ProjectAll(camera, Edges3ConnectorOutline, Edges3ShelfHeightMetres), Edges3ShelfHeightMetres, sharedRockStyle);
            CreatePlateau("Edges3_ALeftShelf", root, ProjectAll(camera, Edges3LeftShelfOutline, Edges3LeftShelfHeightMetres), Edges3LeftShelfHeightMetres, sharedRockStyle);
            List<Vector2> needlesPoints = ProjectNeedles(camera);
            // "Edges3_ANeedlesFoot" sorts before AShelf, Needles and Sand, so it loses every overlap to them.
            CreatePlateau("Edges3_ANeedlesFoot", root, OffsetPolygonOutward(needlesPoints, Edges3NeedlesFootOutsetMetres), Edges3NeedlesFootHeightMetres, dirtBankStyle);
            CreatePlateau("Edges3_Needles", root, needlesPoints, Edges3NeedlesHeightMetres, dirtBankStyle);
            CreateWaterBody(root);
        }
        return root.childCount;
    }

    internal static void KeepSingleDirectionalLight()
    {
        List<Light> directionalLights = new List<Light>();
        foreach (Light light in Object.FindObjectsByType<Light>(FindObjectsInactive.Include))
            if (light.type == LightType.Directional) directionalLights.Add(light);
        if (directionalLights.Count < 2) return;

        // The template's "Directional Light" sits inactive under View/Lighting1; keeping it by name alone left the scene unlit.
        Light keptLight = directionalLights[0];
        foreach (Light light in directionalLights)
            if (light.gameObject.activeInHierarchy) { keptLight = light; break; }
        foreach (Light light in directionalLights)
            if (light != keptLight) Object.DestroyImmediate(light.gameObject);
        keptLight.gameObject.SetActive(true);
        RenderSettings.sun = keptLight;
    }

    [MenuItem("Stitch Punk/Terrain/Dev/Edge Recreations/Replace Trees In Open Scene")]
    static void ReplaceTreesInOpenSceneFromMenu()
    {
        string sceneName = EditorSceneManager.GetActiveScene().name;
        int referenceNumber = sceneName.StartsWith("Edges") && sceneName.Length > 5 ? sceneName[5] - '0' : 0;
        Debug.Log("[EdgeRecreations] " + ReplaceTreesInOpenScene(referenceNumber));
    }

    public static string ReplaceTreesInOpenScene(int referenceNumber)
    {
        if (referenceNumber < 1 || referenceNumber > 3) return "Reference number must be 1, 2 or 3.";
        GameObject cameraObject = GameObject.Find("RecreationCamera");
        if (cameraObject == null) return "No RecreationCamera in the open scene.";
        Camera camera = cameraObject.GetComponent<Camera>();

        GameObject existingRoot = GameObject.Find(TreesRootName);
        if (existingRoot != null) Object.DestroyImmediate(existingRoot);
        int treeCount = PlaceTrees(referenceNumber, camera, null);
        GameObject existingProps = GameObject.Find(PropsRootName);
        if (existingProps != null) Object.DestroyImmediate(existingProps);
        int propCount = referenceNumber == 3 ? PlaceEdges3Props(camera, null) : 0;
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        return "trees=" + treeCount + " props=" + propCount;
    }

    // Card mesh is 7 m tall and a vertical card shows cos(pitch) of its height at about 73 px per metre.
    static float TreeScaleForPixelRow(int referenceNumber, float pixelY)
    {
        if (referenceNumber == 1) return 0.55f;
        if (referenceNumber == 3) return 1f;
        return 1.1f * (0.8f + 0.8f * pixelY / ReferenceHeightPixels);
    }

    const string Edges2AssetFolder = "Assets/Terrain/EdgeRecreations/Edges2/";
    const string TestTreeMaterialPath = "Assets/Materials/Objects/TestTree.mat";

    const string Edges3AssetFolder = "Assets/Terrain/EdgeRecreations/Edges3/";
    const string Edges1AssetFolder ="Assets/Terrain/EdgeRecreations/Edges1/";
    // Pine_Snow carries its own snow; a tint above 1 on the dense dark cards turned them into saturated blue cones (round 7).
    static readonly Color Edges1SnowTreeTint = Color.white;
    // Round 10 cards are painted to the reference's khaki p98 (211,184,135); the dusk light still lifts the lit leaves ~10 %
    // ((185,158,119) vs (163,147,115) over non-fire khaki trees) and yellows the blue-grey ones ((106,103,83) vs (94,100,99)).
    static readonly Color Edges2KhakiPineTint = new Color(0.90f, 0.93f, 0.96f);
    static readonly Color Edges2BlueGreyPineTint = new Color(0.88f, 0.97f, 1.2f);

    static Texture2D LoadTreeCard(string cardName)
    {
        string cardPath = FillTextureFolder + cardName + ".png";
        TextureImporter importer = AssetImporter.GetAtPath(cardPath) as TextureImporter;
        if (importer != null && (importer.wrapMode != TextureWrapMode.Clamp || !importer.alphaIsTransparency))
        {
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.alphaIsTransparency = true;
            importer.SaveAndReimport();
        }
        Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(cardPath);
        if (texture == null) Debug.LogWarning("[EdgeRecreations] Missing tree card " + cardPath);
        return texture;
    }

    static Material LoadOrCreateTreeTintMaterial(string folder, string materialName, Color baseColor, Texture2D mainTexture)
    {
        string materialPath = folder + materialName + ".mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
        if (material == null)
        {
            Material source = AssetDatabase.LoadAssetAtPath<Material>(TestTreeMaterialPath);
            if (source == null)
            {
                Debug.LogWarning("[EdgeRecreations] Missing " + TestTreeMaterialPath);
                return null;
            }
            material = new Material(source);
            AssetDatabase.CreateAsset(material, materialPath);
        }
        material.SetColor("_BaseColor", baseColor);
        if (mainTexture != null) material.SetTexture("_MainTex", mainTexture);
        EditorUtility.SetDirty(material);
        return material;
    }

    // Indices into Edges2TreeBases whose lit leaves measure blue-grey in the reference (b - r >= -5); 13 of 28.
    static readonly HashSet<int> Edges2BlueGreyTreeIndices = new HashSet<int> { 0, 1, 14, 15, 16, 17, 18, 22, 23, 24, 25, 26, 27 };
    static readonly string[] PineCardVariants = { "A", "B", "C", "D" };

    static float TreeHash(int treeIndex, int referenceNumber, float salt)
    {
        return Mathf.Abs(Mathf.Sin(treeIndex * 12.9898f + referenceNumber * 78.233f + salt * 37.719f)) % 1f;
    }

    static void TintTreeRenderers(GameObject tree, Material testTreeMaterial, Material tintMaterial)
    {
        foreach (Renderer renderer in tree.GetComponentsInChildren<Renderer>())
        {
            Material[] materials = renderer.sharedMaterials;
            bool changed = false;
            for (int materialIndex = 0; materialIndex < materials.Length; materialIndex++)
            {
                if (materials[materialIndex] != testTreeMaterial) continue;
                materials[materialIndex] = tintMaterial;
                changed = true;
            }
            if (changed) renderer.sharedMaterials = materials;
        }
    }

    static int PlaceTrees(int referenceNumber, Camera camera, Transform parent)
    {
        GameObject treePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(TreePrefabPath);
        if (treePrefab == null)
        {
            Debug.LogWarning("[EdgeRecreations] Tree prefab not found at " + TreePrefabPath);
            return 0;
        }

        Vector3[] treeBases = referenceNumber == 1 ? Edges1TreeBases : referenceNumber == 2 ? Edges2TreeBases : Edges3TreeBases;
        GameObject treesRoot = new GameObject(TreesRootName);
        SceneManager.MoveGameObjectToScene(treesRoot, EditorSceneManager.GetActiveScene());
        if (parent != null) treesRoot.transform.SetParent(parent, true);

        Material testTreeMaterial = null;
        Material[] khakiMaterials = new Material[PineCardVariants.Length];
        Material[] blueGreyMaterials = new Material[PineCardVariants.Length];
        Material snowMaterial = null;
        if (referenceNumber == 1 || referenceNumber == 2)
        {
            testTreeMaterial = AssetDatabase.LoadAssetAtPath<Material>(TestTreeMaterialPath);
            if (referenceNumber == 2)
            {
                // Four card variants per colour (D is mirrored) so neighbouring pines are not copies; the cards carry their own colour.
                for (int variantIndex = 0; variantIndex < PineCardVariants.Length; variantIndex++)
                {
                    string variant = PineCardVariants[variantIndex];
                    khakiMaterials[variantIndex] = LoadOrCreateTreeTintMaterial(Edges2AssetFolder, "M_Tree_Khaki_" + variant, Edges2KhakiPineTint, LoadTreeCard("Pine_Khaki_" + variant));
                    blueGreyMaterials[variantIndex] = LoadOrCreateTreeTintMaterial(Edges2AssetFolder, "M_Tree_BlueGrey_" + variant, Edges2BlueGreyPineTint, LoadTreeCard("Pine_BlueGrey_" + variant));
                }
            }
            else
            {
                snowMaterial = LoadOrCreateTreeTintMaterial(Edges1AssetFolder, "M_Tree_Snow", Edges1SnowTreeTint, LoadTreeCard("Pine_Snow"));
            }
            AssetDatabase.SaveAssets();
        }

        for (int treeIndex = 0; treeIndex < treeBases.Length; treeIndex++)
        {
            Vector3 treeBase = treeBases[treeIndex];
            Vector3 world = PixelToPlane(camera, treeBase.x, treeBase.y, treeBase.z);
            GameObject tree = (GameObject)PrefabUtility.InstantiatePrefab(treePrefab, EditorSceneManager.GetActiveScene());
            tree.name = "Tree_" + treeIndex;
            tree.transform.SetParent(treesRoot.transform, false);
            tree.transform.position = world;
            tree.transform.rotation = Quaternion.identity;
            float sizeJitterRange = referenceNumber == 2 ? 0.5f : 0.3f;
            float jitter = 1f - sizeJitterRange * 0.5f + sizeJitterRange * TreeHash(treeIndex, referenceNumber, 0f);
            tree.transform.localScale = Vector3.one * (TreeScaleForPixelRow(referenceNumber, treeBase.y) * jitter);
            if ((referenceNumber == 1 || referenceNumber == 2) && testTreeMaterial != null)
            {
                Material tintMaterial = snowMaterial;
                if (referenceNumber == 2)
                {
                    int variantIndex = Mathf.Min((int)(TreeHash(treeIndex, referenceNumber, 1f) * PineCardVariants.Length), PineCardVariants.Length - 1);
                    tintMaterial = Edges2BlueGreyTreeIndices.Contains(treeIndex) ? blueGreyMaterials[variantIndex] : khakiMaterials[variantIndex];
                }
                if (tintMaterial != null) TintTreeRenderers(tree, testTreeMaterial, tintMaterial);
            }
        }
        return treeBases.Length;
    }

    const string PropsRootName = "Props";
    // The tree prefab's card mesh is 7 m tall and half as wide; the prop cards (256 x 512) fill it the same way.
    const float PropCardHeightMetres = 7f;
    const float PropCardWidthMetres = 3.5f;

    // x, y = base pixel in the 2000 x 1125 reference; sizeMetres is the width, or the height when sizeIsHeight.
    static readonly (string cardName, Vector2 pixel, float planeMetres, float sizeMetres, bool sizeIsHeight)[] Edges3Props =
    {
        ("Prop_RockPile", new Vector2(809, 333), Edges3SandHeightMetres, 2.4f, false),
        ("Prop_RockPile", new Vector2(1446, 342), Edges3SandHeightMetres, 2.4f, false),
        ("Prop_RockPile", new Vector2(976, 249), Edges3SandHeightMetres, 2.4f, false),
        ("Prop_Barrel", new Vector2(911, 347), Edges3SandHeightMetres, 2.8f, false),
        ("Prop_RockStack", new Vector2(1600, 640), Edges3ShelfHeightMetres, 2.5f, false)
    };

    // The rain-grey ambient lifts the stone cards to pale pillows; the reference stones are dark and wet (round 9).
    static readonly Color Edges3StonePropTint = new Color(0.66f, 0.66f, 0.68f);

    static int PlaceEdges3Props(Camera camera, Transform parent)
    {
        GameObject treePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(TreePrefabPath);
        Material testTreeMaterial = AssetDatabase.LoadAssetAtPath<Material>(TestTreeMaterialPath);
        if (treePrefab == null || testTreeMaterial == null)
        {
            Debug.LogWarning("[EdgeRecreations] Tree prefab or TestTree material missing; Edges3 props not placed.");
            return 0;
        }

        GameObject propsRoot = new GameObject(PropsRootName);
        SceneManager.MoveGameObjectToScene(propsRoot, EditorSceneManager.GetActiveScene());
        if (parent != null) propsRoot.transform.SetParent(parent, true);

        int placedCount = 0;
        for (int propIndex = 0; propIndex < Edges3Props.Length; propIndex++)
        {
            (string cardName, Vector2 pixel, float planeMetres, float sizeMetres, bool sizeIsHeight) prop = Edges3Props[propIndex];
            Texture2D card = LoadTreeCard(prop.cardName);
            if (card == null) continue;
            Color propTint = prop.cardName == "Prop_Barrel" ? Color.white : Edges3StonePropTint;
            Material tintMaterial = LoadOrCreateTreeTintMaterial(Edges3AssetFolder, "M_" + prop.cardName, propTint, card);
            if (tintMaterial == null) continue;

            GameObject propObject = (GameObject)PrefabUtility.InstantiatePrefab(treePrefab, EditorSceneManager.GetActiveScene());
            propObject.name = prop.cardName + "_" + propIndex;
            propObject.transform.SetParent(propsRoot.transform, false);
            propObject.transform.position = PixelToPlane(camera, prop.pixel.x, prop.pixel.y, prop.planeMetres);
            propObject.transform.rotation = Quaternion.identity;
            propObject.transform.localScale = Vector3.one * (prop.sizeMetres / (prop.sizeIsHeight ? PropCardHeightMetres : PropCardWidthMetres));
            TintTreeRenderers(propObject, testTreeMaterial, tintMaterial);
            placedCount++;
        }
        AssetDatabase.SaveAssets();
        return placedCount;
    }

    // A dark irregular hole ringed by moss and shadow, painted flat on the face; the masonry arch card read as a culvert (round 8).
    static void PlaceEdges2CaveMouth(Camera camera, Transform plateausRoot)
    {
        const float WidthMetres = 3.4f;
        const float HeightMetres = 2.9f;
        const float InFrontOfWallMetres = 0.15f;
        const float MouthCentrePixelX = 1345f;

        // The wall runs diagonally here (traced rim (1334,202)-(1393,221)); a south-facing card half sank into it (round 8).
        Vector3 rimWest = PixelToPlane(camera, 1334f, 202f, Edges2OutcropHeightMetres);
        Vector3 rimEast = PixelToPlane(camera, 1393f, 221f, Edges2OutcropHeightMetres);
        Vector3 wallDirection = new Vector3(rimEast.x - rimWest.x, 0f, rimEast.z - rimWest.z).normalized;
        Vector3 outwardNormal = new Vector3(wallDirection.z, 0f, -wallDirection.x);
        if (outwardNormal.z > 0f) outwardNormal = -outwardNormal;
        float alongFraction = (MouthCentrePixelX - 1334f) / (1393f - 1334f);
        Vector3 wallFoot = Vector3.Lerp(rimWest, rimEast, alongFraction);
        wallFoot.y = 0f;

        // The face leans back (MC-L1): its foot sits height x tan(lean) out from the outline, so the card stands there and tilts with it.
        float leanRadians = Mathf.Deg2Rad * TerrainSurfaceTileMeshBuilder.FaceLeanDegreesForWallHeight(Edges2OutcropHeightMetres);
        // The mesh shoulder pushes the face below the rim out by its width and block relief up to its amplitude (round 10).
        float meshOutwardMetres = TerrainSurfaceTileMeshBuilder.SharedFormationOutwardMetres(Edges2OutcropHeightMetres);
        Vector3 leanedFoot = wallFoot + outwardNormal * (Edges2OutcropHeightMetres * Mathf.Tan(leanRadians) + meshOutwardMetres + InFrontOfWallMetres);
        Vector3 cardUp = Vector3.up * Mathf.Cos(leanRadians) - outwardNormal * Mathf.Sin(leanRadians);
        Vector3 cardForward = -outwardNormal * Mathf.Cos(leanRadians) - Vector3.up * Mathf.Sin(leanRadians);

        GameObject mouthObject = new GameObject("Edges2_CaveMouth");
        mouthObject.transform.SetParent(plateausRoot, false);
        mouthObject.transform.position = leanedFoot;
        mouthObject.transform.rotation = Quaternion.LookRotation(cardForward, cardUp);

        Mesh mouthMesh = new Mesh { name = "Edges2_CaveMouthQuad" };
        mouthMesh.vertices = new Vector3[]
        {
            new Vector3(-WidthMetres * 0.5f, 0f, 0f), new Vector3(-WidthMetres * 0.5f, HeightMetres, 0f),
            new Vector3(WidthMetres * 0.5f, HeightMetres, 0f), new Vector3(WidthMetres * 0.5f, 0f, 0f)
        };
        mouthMesh.uv = new Vector2[] { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) };
        mouthMesh.normals = new Vector3[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
        mouthMesh.triangles = new int[] { 0, 1, 2, 0, 2, 3 };
        mouthMesh.RecalculateBounds();
        mouthObject.AddComponent<MeshFilter>().sharedMesh = mouthMesh;
        mouthObject.AddComponent<MeshRenderer>().sharedMaterial = LoadOrCreateCaveMouthMaterial();
    }

    static Material LoadOrCreateCaveMouthMaterial()
    {
        string materialPath = Edges2AssetFolder + "M_CaveMouth.mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
        if (material == null)
        {
            Shader cardShader = Shader.Find("Painted/Card");
            if (cardShader == null)
            {
                Debug.LogWarning("[EdgeRecreations] Shader Painted/Card not found.");
                return null;
            }
            material = new Material(cardShader);
            AssetDatabase.CreateAsset(material, materialPath);
        }

        string texturePath = FillTextureFolder + "CaveMouth.png";
        Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
        if (texture == null) Debug.LogWarning("[EdgeRecreations] Missing cave mouth texture " + texturePath);
        else material.SetTexture("_MainTex", texture);
        material.SetColor("_Tint", Color.white);
        material.SetFloat("_Cutoff", 0.5f);
        EditorUtility.SetDirty(material);
        return material;
    }

    internal static Camera CreateRecreationCamera(float cameraDistanceMetres)
    {
        GameObject cameraObject = new GameObject("RecreationCamera");
        SceneManager.MoveGameObjectToScene(cameraObject, EditorSceneManager.GetActiveScene());
        Quaternion rotation = Quaternion.Euler(CameraPitchDegrees, 0f, 0f);
        cameraObject.transform.rotation = rotation;
        cameraObject.transform.position = FrameCentre - rotation * Vector3.forward * cameraDistanceMetres;
        Camera camera = cameraObject.AddComponent<Camera>();
        camera.fieldOfView = CameraFieldOfViewDegrees;
        camera.aspect = ReferenceWidthPixels / ReferenceHeightPixels;
        camera.enabled = false;
        return camera;
    }

    // Owner rule (round 10): every wall is the same rock formation, only textures differ per region; the formation itself is
    // shared in the mesher, and every rock wall here uses this one style so the outline generator is shared too.
    internal const string Edges1SnowRockStyleName = "RecreationRock";

    // A recreation-only copy of a game style, created once; its overrides live in ApplyRecreationWallValues.
    internal static TerrainCliffStyle LoadOrCreateStyleCopy(string copyStyleName, string sourceStyleName)
    {
        string copyPath = CliffStyleFolder + "CliffStyle_" + copyStyleName + ".asset";
        TerrainCliffStyle copy = AssetDatabase.LoadAssetAtPath<TerrainCliffStyle>(copyPath);
        if (copy != null) return copy;
        TerrainCliffStyle source = LoadStyle(sourceStyleName);
        if (source == null) return null;
        copy = Object.Instantiate(source);
        AssetDatabase.CreateAsset(copy, copyPath);
        AssetDatabase.SaveAssets();
        return copy;
    }

    static TerrainCliffStyle LoadStyle(string styleName)
    {
        TerrainCliffStyle style = AssetDatabase.LoadAssetAtPath<TerrainCliffStyle>(CliffStyleFolder + "CliffStyle_" + styleName + ".asset");
        if (style == null) Debug.LogWarning("[EdgeRecreations] Cliff style " + styleName + " not found.");
        return style;
    }

    static Vector3 PixelToPlane(Camera camera, float pixelX, float pixelY, float planeY)
    {
        camera.aspect = ReferenceWidthPixels / ReferenceHeightPixels;
        Ray ray = camera.ViewportPointToRay(new Vector3(pixelX / ReferenceWidthPixels, 1f - pixelY / ReferenceHeightPixels, 0f));
        float distanceAlongRay = (planeY - ray.origin.y) / ray.direction.y;
        return ray.origin + ray.direction * distanceAlongRay;
    }

    static List<Vector2> ProjectAll(Camera camera, Vector2[] pixels, float planeY)
    {
        List<Vector2> worldPoints = new List<Vector2>(pixels.Length);
        for (int pixelIndex = 0; pixelIndex < pixels.Length; pixelIndex++)
        {
            Vector3 world = PixelToPlane(camera, pixels[pixelIndex].x, pixels[pixelIndex].y, planeY);
            worldPoints.Add(new Vector2(world.x, world.z));
        }
        return worldPoints;
    }

    static List<Vector2> OffsetPolygonOutward(List<Vector2> polygon, float outsetMetres)
    {
        int count = polygon.Count;
        float signedArea = 0f;
        for (int index = 0; index < count; index++)
        {
            Vector2 current = polygon[index];
            Vector2 next = polygon[(index + 1) % count];
            signedArea += current.x * next.y - next.x * current.y;
        }
        // Counter-clockwise (positive area) has outward on the right of each edge direction.
        float windingSign = signedArea >= 0f ? 1f : -1f;
        List<Vector2> offset = new List<Vector2>(count);
        for (int index = 0; index < count; index++)
        {
            Vector2 previous = polygon[(index + count - 1) % count];
            Vector2 current = polygon[index];
            Vector2 next = polygon[(index + 1) % count];
            Vector2 incomingDirection = (current - previous).normalized;
            Vector2 outgoingDirection = (next - current).normalized;
            Vector2 incomingNormal = new Vector2(incomingDirection.y, -incomingDirection.x) * windingSign;
            Vector2 outgoingNormal = new Vector2(outgoingDirection.y, -outgoingDirection.x) * windingSign;
            Vector2 bisector = incomingNormal + outgoingNormal;
            if (bisector.sqrMagnitude < 0.0001f)
            {
                offset.Add(current + incomingNormal * outsetMetres);
                continue;
            }
            bisector.Normalize();
            float cosineHalfAngle = Mathf.Max(Vector2.Dot(bisector, incomingNormal), 0.0001f);
            float miterLength = Mathf.Min(outsetMetres / cosineHalfAngle, outsetMetres * 2.5f);
            offset.Add(current + bisector * miterLength);
        }
        return offset;
    }

    // Points on the frame's right or top edge are pushed 30 m past it so the needles bank has no visible end.
    static List<Vector2> ProjectNeedles(Camera camera)
    {
        const float OverscanMetres = 30f;
        List<Vector2> worldPoints = new List<Vector2>(Edges3NeedlesOutline.Length);
        for (int pixelIndex = 0; pixelIndex < Edges3NeedlesOutline.Length; pixelIndex++)
        {
            Vector2 pixel = Edges3NeedlesOutline[pixelIndex];
            Vector3 world = PixelToPlane(camera, pixel.x, pixel.y, Edges3NeedlesHeightMetres);
            Vector2 worldPoint = new Vector2(world.x, world.z);
            if (pixel.x >= ReferenceWidthPixels) worldPoint.x += OverscanMetres;
            if (pixel.y <= 0f) worldPoint.y += OverscanMetres;
            worldPoints.Add(worldPoint);
        }
        return worldPoints;
    }

    const float Edges1SidewaysMetres = 30f;
    const float Edges1FarMetres = 70f;

    // The main block's left front sits behind the tier's front, inside the taller tier, so the only face along the left is
    // the tier's own; at x 745-775 the outline jogs north, giving the east-facing jut face.
    static List<Vector2> BuildEdges1MainPolygon(Camera camera, List<Vector2> leftTierRim)
    {
        const float MainFrontSetBackNorthOfTierMetres = 1.5f;
        List<Vector2> rim = ProjectAll(camera, Edges1Rim, Edges1MainHeightMetres);
        List<Vector2> leftFront = new List<Vector2>(leftTierRim.Count);
        foreach (Vector2 tierPoint in leftTierRim) leftFront.Add(tierPoint + new Vector2(0f, MainFrontSetBackNorthOfTierMetres));
        // The last point sits exactly on the tier's corner so the main front continues the tier's front; a set-back there left a base-ground notch.
        leftFront[leftFront.Count - 1] = leftTierRim[leftTierRim.Count - 1];

        Vector2 first = leftFront[0];
        Vector2 last = rim[rim.Count - 1];
        Vector2 extendedFirst = first + Vector2.left * Edges1SidewaysMetres;
        Vector2 extendedLast = last + (last - rim[rim.Count - 2]).normalized * Edges1SidewaysMetres;

        List<Vector2> polygon = new List<Vector2>(rim.Count + leftFront.Count + 4);
        polygon.Add(extendedFirst);
        polygon.AddRange(leftFront);
        // Skip rim[0]: the main front starts exactly at the tier's corner, so tier wall and main wall are one face with no jog or seam.
        for (int rimIndex = 1; rimIndex < rim.Count; rimIndex++) polygon.Add(rim[rimIndex]);
        polygon.Add(extendedLast);
        polygon.Add(new Vector2(extendedLast.x + Edges1SidewaysMetres, extendedLast.y + Edges1FarMetres));
        polygon.Add(new Vector2(extendedFirst.x - Edges1SidewaysMetres, extendedFirst.y + Edges1FarMetres));
        return polygon;
    }

    static List<Vector2> BuildEdges1LeftTierPolygon(List<Vector2> leftTierRim, List<Vector2> eastSide)
    {
        Vector2 first = leftTierRim[0];
        Vector2 northEnd = eastSide[eastSide.Count - 1];
        Vector2 extendedFirst = first + Vector2.left * Edges1SidewaysMetres;

        List<Vector2> polygon = new List<Vector2>(leftTierRim.Count + eastSide.Count + 4);
        polygon.Add(extendedFirst);
        polygon.AddRange(leftTierRim);
        polygon.AddRange(eastSide);
        polygon.Add(new Vector2(northEnd.x, northEnd.y + Edges1FarMetres));
        polygon.Add(new Vector2(extendedFirst.x, northEnd.y + Edges1FarMetres));
        return polygon;
    }

    static List<Vector2> BuildEdges2OutcropPolygon(List<Vector2> rim, List<Vector2> eastSide)
    {
        const float FarMetres = 40f;
        float farthestZ = float.MinValue;
        for (int pointIndex = 0; pointIndex < rim.Count; pointIndex++)
        {
            if (rim[pointIndex].y > farthestZ) farthestZ = rim[pointIndex].y;
        }
        for (int pointIndex = 0; pointIndex < eastSide.Count; pointIndex++)
        {
            if (eastSide[pointIndex].y > farthestZ) farthestZ = eastSide[pointIndex].y;
        }
        Vector2 first = rim[0];
        Vector2 northEnd = eastSide[eastSide.Count - 1];

        List<Vector2> polygon = new List<Vector2>(rim);
        polygon.AddRange(eastSide);
        polygon.Add(new Vector2(northEnd.x + (northEnd.x - eastSide[eastSide.Count - 2].x), farthestZ + FarMetres));
        polygon.Add(new Vector2(first.x, farthestZ + FarMetres));
        return polygon;
    }

    static float WidthMetresAt(int pointIndex, int pointCount)
    {
        if (pointCount != Edges2BankRidgeWidthsMetres.Length) return Edges2BankRidgeWidthMetres;
        return Edges2BankRidgeWidthsMetres[pointIndex];
    }

    // A thin ridge: the bank line plus a copy Edges2BankRidgeWidthMetres to its west, both ends run on past the frame.
    static List<Vector2> BuildEdges2BankRidgePolygon(List<Vector2> bank)
    {
        const float PastFrameMetres = 12f;
        Vector2 northDirection = (bank[0] - bank[1]).normalized;
        Vector2 southWestDirection = (bank[bank.Count - 1] - bank[bank.Count - 2]).normalized;
        Vector2 firstWidthOffset = new Vector2(-WidthMetresAt(0, bank.Count), 0f);
        Vector2 lastWidthOffset = new Vector2(-WidthMetresAt(bank.Count - 1, bank.Count), 0f);

        List<Vector2> polygon = new List<Vector2>(bank.Count * 2 + 4);
        polygon.Add(bank[0] + northDirection * PastFrameMetres);
        polygon.AddRange(bank);
        polygon.Add(bank[bank.Count - 1] + southWestDirection * PastFrameMetres);
        polygon.Add(bank[bank.Count - 1] + southWestDirection * PastFrameMetres + lastWidthOffset);
        for (int pointIndex = bank.Count - 1; pointIndex >= 0; pointIndex--)
        {
            polygon.Add(bank[pointIndex] + new Vector2(-WidthMetresAt(pointIndex, bank.Count), 0f));
        }
        polygon.Add(bank[0] + northDirection * PastFrameMetres + firstWidthOffset);
        return polygon;
    }

    internal static TerrainPlateau CreatePlateau(string plateauName, Transform parentTransform, List<Vector2> worldPoints, float heightMetres, TerrainCliffStyle style)
    {
        Vector2 centroid = Vector2.zero;
        for (int pointIndex = 0; pointIndex < worldPoints.Count; pointIndex++)
        {
            worldPoints[pointIndex] = new Vector2(
                Mathf.Clamp(worldPoints[pointIndex].x, -WorldLimitMetres, WorldLimitMetres),
                Mathf.Clamp(worldPoints[pointIndex].y, -WorldLimitMetres, WorldLimitMetres));
            centroid += worldPoints[pointIndex];
        }
        centroid /= worldPoints.Count;

        GameObject plateauObject = new GameObject(plateauName);
        plateauObject.transform.SetParent(parentTransform, false);
        plateauObject.transform.position = new Vector3(centroid.x, 0f, centroid.y);
        TerrainPlateau plateau = plateauObject.AddComponent<TerrainPlateau>();
        plateau.controlPointsLocal = new List<Vector2>(worldPoints.Count);
        for (int pointIndex = 0; pointIndex < worldPoints.Count; pointIndex++)
        {
            plateau.controlPointsLocal.Add(worldPoints[pointIndex] - centroid);
        }
        plateau.heightMetres = heightMetres;
        plateau.cliffStyle = style;
        plateau.detailSeed = FixedDetailSeed;
        return plateau;
    }

    static void CreateWaterBody(Transform parentTransform)
    {
        const float HalfExtentMetres = 60f;
        GameObject waterObject = new GameObject("Edges3_Water");
        waterObject.transform.SetParent(parentTransform, false);
        TerrainWaterBody water = waterObject.AddComponent<TerrainWaterBody>();
        water.waterLevelMetres = Edges3WaterLevelMetres;
        water.boundsMin = new Vector3(FrameCentre.x - HalfExtentMetres, -50f, FrameCentre.z - HalfExtentMetres);
        water.boundsMax = new Vector3(FrameCentre.x + HalfExtentMetres, 50f, FrameCentre.z + HalfExtentMetres);
        water.profile = AssetDatabase.LoadAssetAtPath<TerrainWaterProfile>("Assets/Terrain/EdgeRecreations/Edges3/WaterProfile_Edges3.asset");
    }
}
#endif
