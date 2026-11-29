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
    static readonly Vector3 FrameCentre = new Vector3(100f, 0f, 100f);

    static readonly Vector2[] Edges1Rim =
    {
        new Vector2(0, 298), new Vector2(300, 300), new Vector2(310, 296), new Vector2(750, 296), new Vector2(762, 300), new Vector2(860, 345),
        new Vector2(960, 405), new Vector2(1060, 455), new Vector2(1200, 490), new Vector2(1330, 512), new Vector2(1500, 520),
        new Vector2(1680, 515), new Vector2(1800, 535), new Vector2(2000, 548)
    };

    static readonly Vector2[] Edges2Bank =
    {
        new Vector2(505, 0), new Vector2(498, 70), new Vector2(480, 150), new Vector2(440, 230), new Vector2(330, 330), new Vector2(240, 400),
        new Vector2(170, 500), new Vector2(120, 620), new Vector2(40, 720), new Vector2(0, 790)
    };

    static readonly Vector2[] Edges2Rim =
    {
        new Vector2(1228, 8), new Vector2(1236, 120), new Vector2(1290, 182), new Vector2(1300, 240), new Vector2(1400, 242),
        new Vector2(1500, 252), new Vector2(1560, 216), new Vector2(1700, 236), new Vector2(1790, 292), new Vector2(1835, 300)
    };

    static readonly Vector2[] Edges3SandOutline =
    {
        new Vector2(1000, 0), new Vector2(900, 130), new Vector2(760, 170), new Vector2(700, 250), new Vector2(640, 330), new Vector2(600, 430),
        new Vector2(600, 500), new Vector2(800, 492), new Vector2(1000, 486), new Vector2(1200, 480), new Vector2(1400, 470),
        new Vector2(1500, 430), new Vector2(1580, 330), new Vector2(1600, 270), new Vector2(1500, 200), new Vector2(1420, 130),
        new Vector2(1400, 0)
    };

    static readonly Vector2[] Edges3ShelfOutline =
    {
        new Vector2(880, 620), new Vector2(1000, 600), new Vector2(1500, 560), new Vector2(1700, 600), new Vector2(1830, 720),
        new Vector2(1840, 860), new Vector2(1300, 882), new Vector2(900, 870), new Vector2(870, 740)
    };

    static readonly Vector2[] Edges3LeftShelfOutline =
    {
        new Vector2(300, 60), new Vector2(700, 130), new Vector2(690, 250), new Vector2(620, 330), new Vector2(580, 480), new Vector2(480, 300),
        new Vector2(330, 200)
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
        new Vector3(700, 145, 7f), new Vector3(815, 50, 7f), new Vector3(945, 140, 7f), new Vector3(1175, 55, 7f), new Vector3(1295, 200, 7f)
    };

    static readonly Vector3[] Edges2TreeBases =
    {
        new Vector3(75, 70, 0f), new Vector3(210, 385, 0f), new Vector3(205, 830, 0f), new Vector3(565, 265, 0f), new Vector3(445, 580, 0f),
        new Vector3(530, 395, 0f), new Vector3(725, 340, 0f), new Vector3(860, 440, 0f), new Vector3(880, 790, 0f), new Vector3(940, 1080, 0f),
        new Vector3(1130, 900, 0f), new Vector3(1265, 835, 0f), new Vector3(1525, 900, 0f), new Vector3(1420, 1120, 0f), new Vector3(1790, 1010, 0f),
        new Vector3(1940, 1000, 0f), new Vector3(1590, 555, 4.5f), new Vector3(1790, 630, 0f), new Vector3(1945, 470, 0f), new Vector3(1085, 300, 0f),
        new Vector3(940, 80, 0f), new Vector3(990, 80, 0f), new Vector3(1515, 205, 4.5f), new Vector3(1650, 230, 4.5f), new Vector3(1775, 135, 4.5f),
        new Vector3(1940, 135, 4.5f), new Vector3(1520, 20, 4.5f), new Vector3(1790, 20, 4.5f)
    };

    static readonly Vector3[] Edges3TreeBases =
    {
        new Vector3(1610, 25, 1.4f), new Vector3(1815, 100, 1.4f), new Vector3(1960, 80, 1.4f), new Vector3(1990, 20, 1.4f)
    };

    [MenuItem("Stitch Punk/Terrain/Edge Recreations/Build Edges1")]
    static void BuildEdges1FromMenu()
    {
        Debug.Log("[EdgeRecreations] " + Build(1));
    }

    [MenuItem("Stitch Punk/Terrain/Edge Recreations/Build Edges2")]
    static void BuildEdges2FromMenu()
    {
        Debug.Log("[EdgeRecreations] " + Build(2));
    }

    [MenuItem("Stitch Punk/Terrain/Edge Recreations/Build Edges3")]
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

    const string FillTextureFolder = "Assets/PaintedGround/Textures/Recreations/";
    const float RecreationLayerTileSizeMetres = 12f;

    // Run after Build with the scene's tile subscenes open. Plateau tops get their layer, everything else the scene's lower ground.
    public static string PaintGround(int referenceNumber)
    {
        if (referenceNumber < 1 || referenceNumber > 3) return "Reference number must be 1, 2 or 3.";
        string name = "Edges" + referenceNumber;
        TerrainPalette palette = CreateOrUpdatePalette(referenceNumber, "Assets/Terrain/EdgeRecreations/" + name + "/Palette_" + name + ".asset");

        TerrainSplatLayer lowerGroundLayer = referenceNumber == 3 ? TerrainSplatLayer.Dirt : TerrainSplatLayer.Grass;
        TerrainPlateau[] plateaus = Object.FindObjectsByType<TerrainPlateau>(FindObjectsInactive.Exclude);
        System.Array.Sort(plateaus, delegate(TerrainPlateau first, TerrainPlateau second) { return first.heightMetres.CompareTo(second.heightMetres); });
        List<List<Unity.Mathematics.float2>> outlines = new List<List<Unity.Mathematics.float2>>();
        List<TerrainSplatLayer> layers = new List<TerrainSplatLayer>();
        foreach (TerrainPlateau plateau in plateaus)
        {
            outlines.Add(plateau.BuildDetailedOutlineWorld());
            layers.Add(PlateauTopLayer(referenceNumber, plateau.name));
        }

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
            for (int plateauIndex = 0; plateauIndex < outlines.Count; plateauIndex++)
            {
                List<Unity.Mathematics.float2> outline = outlines[plateauIndex];
                if (outline.Count < 3) continue;
                Color32 topColour = TerrainSplatCodec.ColourOfLayer(layers[plateauIndex]);
                for (int texelY = 0; texelY < resolution; texelY++)
                {
                    for (int texelX = 0; texelX < resolution; texelX++)
                    {
                        float worldX = tileMinX + (texelX + 0.5f) * texelSizeMetres;
                        float worldZ = tileMinZ + (texelY + 0.5f) * texelSizeMetres;
                        if (IsInsideOutline(outline, worldX, worldZ)) overlay[texelY * resolution + texelX] = topColour;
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
        AssetDatabase.SaveAssets();
        return report.ToString();
    }

    static TerrainSplatLayer PlateauTopLayer(int referenceNumber, string plateauName)
    {
        if (referenceNumber == 2) return plateauName.Contains("DirtPit") ? TerrainSplatLayer.Dirt : TerrainSplatLayer.Stone;
        if (referenceNumber == 3)
        {
            if (plateauName.Contains("Needles")) return TerrainSplatLayer.Forest;
            if (plateauName.Contains("Sand")) return TerrainSplatLayer.Stone;
            return TerrainSplatLayer.Grass;
        }
        return TerrainSplatLayer.Stone;
    }

    static bool IsInsideOutline(List<Unity.Mathematics.float2> outline, float pointX, float pointZ)
    {
        bool inside = false;
        int previousIndex = outline.Count - 1;
        for (int pointIndex = 0; pointIndex < outline.Count; pointIndex++)
        {
            Unity.Mathematics.float2 current = outline[pointIndex];
            Unity.Mathematics.float2 previous = outline[previousIndex];
            if ((current.y > pointZ) != (previous.y > pointZ)
                && pointX < (previous.x - current.x) * (pointZ - current.y) / (previous.y - current.y) + current.x)
                inside = !inside;
            previousIndex = pointIndex;
        }
        return inside;
    }

    static TerrainPalette CreateOrUpdatePalette(int referenceNumber, string palettePath)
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

        Texture2D snowTufts = LoadTufts("EdgeTufts_Snow");
        Texture2D frostGrassTufts = LoadTufts("EdgeTufts_FrostGrass");
        Texture2D forestGrassTufts = LoadTufts("EdgeTufts_ForestGrass");
        Texture2D mossTufts = LoadTufts("EdgeTufts_Moss");

        if (referenceNumber == 1)
        {
            // Tuned in look round 3 against Edges1.png: lower ground (67,83,99), top (108,111,127).
            Color edges1LowerGroundTint = new Color(1.5f, 1.7f, 1.75f, 1f);
            Color edges1SnowTopTint = new Color(0.85f, 0.85f, 0.87f, 1f);
            palette.dirt = RecreationLayer(palette.dirt, blueGround, frostGrassTufts, 0f, edges1LowerGroundTint);
            palette.grass = RecreationLayer(palette.grass, blueGround, frostGrassTufts, 0f, edges1LowerGroundTint);
            palette.forest = RecreationLayer(palette.forest, blueGround, frostGrassTufts, 0f, edges1LowerGroundTint);
            palette.stone = RecreationLayer(palette.stone, snow, snowTufts, 0f, edges1SnowTopTint);
        }
        else if (referenceNumber == 2)
        {
            palette.dirt = RecreationLayer(palette.dirt, darkBank, null, 0f, Color.white);
            palette.grass = RecreationLayer(palette.grass, forestFloor, forestGrassTufts, 0f, Color.white);
            palette.forest = RecreationLayer(palette.forest, forestFloor, forestGrassTufts, 0f, Color.white);
            palette.stone = RecreationLayer(palette.stone, forestFloor, forestGrassTufts, 0f, Color.white);
        }
        else
        {
            // Shelves sit under water and sand has no tufts (MC-L5); the sand gets the wet rim instead.
            palette.dirt = RecreationLayer(palette.dirt, shelf, null, 0f, Color.white);
            palette.grass = RecreationLayer(palette.grass, shelf, null, 0f, Color.white);
            palette.forest = RecreationLayer(palette.forest, needles, mossTufts, 0f, Color.white);
            palette.stone = RecreationLayer(palette.stone, sand, null, 0.6f, Color.white);
        }
        EditorUtility.SetDirty(palette);
        AssetDatabase.SaveAssets();
        return palette;
    }

    static TerrainPaletteLayer RecreationLayer(TerrainPaletteLayer layer, Texture2D texture, Texture2D edgeTuftAtlas, float rimDarken, Color tint)
    {
        layer.layerTexture = texture;
        layer.edgeTuftAtlas = edgeTuftAtlas;
        layer.rimDarken = rimDarken;
        layer.tileSizeMetres = RecreationLayerTileSizeMetres;
        layer.tint = tint;
        return layer;
    }

    const string TuftTextureFolder = "Assets/PaintedGround/Textures/Tufts/";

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

        GameObject plateausRoot = new GameObject("Plateaus");
        SceneManager.MoveGameObjectToScene(plateausRoot, EditorSceneManager.GetActiveScene());
        Transform root = plateausRoot.transform;

        TerrainCliffStyle rockStyle = LoadStyle("Rock");
        TerrainCliffStyle dirtBankStyle = LoadStyle("DirtBank");
        TerrainCliffStyle shoreStyle = LoadStyle("Shore");

        if (referenceNumber == 1)
        {
            CreatePlateau("Edges1_Cliff", root, BuildEdges1Polygon(camera), 7f, rockStyle);
        }
        else if (referenceNumber == 2)
        {
            List<Vector2> rim = ProjectAll(camera, Edges2Rim, 4.5f);
            CreatePlateau("Edges2_Outcrop", root, BuildEdges2OutcropPolygon(rim), 4.5f, rockStyle);
            List<Vector2> bank = ProjectAll(camera, Edges2Bank, 0f);
            CreatePlateau("Edges2_DirtPit", root, BuildEdges2PitPolygon(bank), -0.6f, dirtBankStyle);
        }
        else
        {
            CreatePlateau("Edges3_Sand", root, ProjectAll(camera, Edges3SandOutline, 0f), 0.4f, shoreStyle);
            CreatePlateau("Edges3_Shelf", root, ProjectAll(camera, Edges3ShelfOutline, 0f), 0.2f, rockStyle);
            CreatePlateau("Edges3_LeftShelf", root, ProjectAll(camera, Edges3LeftShelfOutline, 0f), 0.2f, rockStyle);
            CreatePlateau("Edges3_Needles", root, ProjectNeedles(camera), 1.4f, rockStyle);
            CreateWaterBody(root);
        }

        PlaceTrees(referenceNumber, camera, null);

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
        report.Append("plateaus=" + root.childCount + " tilesRebuilt=" + rebuiltTiles);
    }

    static void KeepSingleDirectionalLight()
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

    [MenuItem("Stitch Punk/Terrain/Edge Recreations/Replace Trees In Open Scene")]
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
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        return "trees=" + treeCount;
    }

    // Card mesh is 7 m tall and a vertical card shows cos(pitch) of its height at about 73 px per metre.
    static float TreeScaleForPixelRow(int referenceNumber, float pixelY)
    {
        if (referenceNumber == 1) return 0.55f;
        if (referenceNumber == 3) return 1f;
        return 0.8f + 0.8f * pixelY / ReferenceHeightPixels;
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

        for (int treeIndex = 0; treeIndex < treeBases.Length; treeIndex++)
        {
            Vector3 treeBase = treeBases[treeIndex];
            Vector3 world = PixelToPlane(camera, treeBase.x, treeBase.y, treeBase.z);
            GameObject tree = (GameObject)PrefabUtility.InstantiatePrefab(treePrefab, EditorSceneManager.GetActiveScene());
            tree.name = "Tree_" + treeIndex;
            tree.transform.SetParent(treesRoot.transform, false);
            tree.transform.position = world;
            tree.transform.rotation = Quaternion.identity;
            float jitter = 0.85f + 0.3f * Mathf.Abs(Mathf.Sin(treeIndex * 12.9898f + referenceNumber * 78.233f));
            tree.transform.localScale = Vector3.one * (TreeScaleForPixelRow(referenceNumber, treeBase.y) * jitter);
        }
        return treeBases.Length;
    }

    static Camera CreateRecreationCamera(float cameraDistanceMetres)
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

    // Points on the frame's right or top edge are pushed 30 m past it so the needles bank has no visible end.
    static List<Vector2> ProjectNeedles(Camera camera)
    {
        const float OverscanMetres = 30f;
        List<Vector2> worldPoints = new List<Vector2>(Edges3NeedlesOutline.Length);
        for (int pixelIndex = 0; pixelIndex < Edges3NeedlesOutline.Length; pixelIndex++)
        {
            Vector2 pixel = Edges3NeedlesOutline[pixelIndex];
            Vector3 world = PixelToPlane(camera, pixel.x, pixel.y, 0f);
            Vector2 worldPoint = new Vector2(world.x, world.z);
            if (pixel.x >= ReferenceWidthPixels) worldPoint.x += OverscanMetres;
            if (pixel.y <= 0f) worldPoint.y += OverscanMetres;
            worldPoints.Add(worldPoint);
        }
        return worldPoints;
    }

    static List<Vector2> BuildEdges1Polygon(Camera camera)
    {
        const float SidewaysMetres = 30f;
        const float FarMetres = 70f;
        List<Vector2> rim = ProjectAll(camera, Edges1Rim, 7f);
        Vector2 first = rim[0];
        Vector2 last = rim[rim.Count - 1];
        Vector2 startDirection = (first - rim[1]).normalized;
        Vector2 endDirection = (last - rim[rim.Count - 2]).normalized;
        Vector2 extendedFirst = first + startDirection * SidewaysMetres;
        Vector2 extendedLast = last + endDirection * SidewaysMetres;

        List<Vector2> polygon = new List<Vector2>(rim.Count + 4);
        polygon.Add(extendedFirst);
        polygon.AddRange(rim);
        polygon.Add(extendedLast);
        polygon.Add(new Vector2(extendedLast.x + SidewaysMetres, extendedLast.y + FarMetres));
        polygon.Add(new Vector2(extendedFirst.x - SidewaysMetres, extendedFirst.y + FarMetres));
        return polygon;
    }

    static List<Vector2> BuildEdges2OutcropPolygon(List<Vector2> rim)
    {
        const float FarMetres = 40f;
        const float RightMetres = 30f;
        float farthestZ = float.MinValue;
        for (int pointIndex = 0; pointIndex < rim.Count; pointIndex++)
        {
            if (rim[pointIndex].y > farthestZ) farthestZ = rim[pointIndex].y;
        }
        Vector2 first = rim[0];
        Vector2 last = rim[rim.Count - 1];

        List<Vector2> polygon = new List<Vector2>(rim);
        polygon.Add(new Vector2(last.x + RightMetres, last.y));
        polygon.Add(new Vector2(last.x + RightMetres, farthestZ + FarMetres));
        polygon.Add(new Vector2(first.x, farthestZ + FarMetres));
        return polygon;
    }

    static List<Vector2> BuildEdges2PitPolygon(List<Vector2> bank)
    {
        const float FarMetres = 40f;
        const float LeftMetres = 30f;
        float farthestZ = float.MinValue;
        float leftmostX = float.MaxValue;
        for (int pointIndex = 0; pointIndex < bank.Count; pointIndex++)
        {
            if (bank[pointIndex].y > farthestZ) farthestZ = bank[pointIndex].y;
            if (bank[pointIndex].x < leftmostX) leftmostX = bank[pointIndex].x;
        }

        List<Vector2> polygon = new List<Vector2>(bank);
        polygon.Add(new Vector2(leftmostX - LeftMetres, bank[bank.Count - 1].y));
        polygon.Add(new Vector2(leftmostX - LeftMetres, farthestZ + FarMetres));
        polygon.Add(new Vector2(bank[0].x, farthestZ + FarMetres));
        return polygon;
    }

    static TerrainPlateau CreatePlateau(string plateauName, Transform parentTransform, List<Vector2> worldPoints, float heightMetres, TerrainCliffStyle style)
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
        water.waterLevelMetres = 0.35f;
        water.boundsMin = new Vector3(FrameCentre.x - HalfExtentMetres, -50f, FrameCentre.z - HalfExtentMetres);
        water.boundsMax = new Vector3(FrameCentre.x + HalfExtentMetres, 50f, FrameCentre.z + HalfExtentMetres);
        water.profile = AssetDatabase.LoadAssetAtPath<TerrainWaterProfile>("Assets/Terrain/EdgeRecreations/Edges3/WaterProfile_Edges3.asset");
    }
}
#endif
