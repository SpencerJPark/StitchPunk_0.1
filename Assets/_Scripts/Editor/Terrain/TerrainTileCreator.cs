#if UNITY_EDITOR
using System.Collections.Generic;
using Unity.Scenes;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

// Stitch Punk > Terrain > Create Tile / Adopt Selected Ground As Tile
public static class TerrainTileCreator
{
    // Top face of every tile sits here, matching the original CampLoop Ground
    public const float GroundTopHeight = TerrainTileData.GroundTopHeightMetres;
    const string GroundLayerName = "Ground";
    const string TerrainWorldRootName = "TerrainWorld";

    public static TerrainTile FindTileAt(Vector2Int coordinate)
    {
        foreach (TerrainTile existingTile in Object.FindObjectsByType<TerrainTile>(FindObjectsInactive.Include))
            if (existingTile.tileCoordinate == coordinate) return existingTile;
        return null;
    }

    public static Vector2Int FirstFreeNeighbourOfExistingTiles()
    {
        Vector2Int[] neighbourOffsets = { Vector2Int.right, Vector2Int.left, Vector2Int.up, Vector2Int.down };
        foreach (TerrainTile existingTile in Object.FindObjectsByType<TerrainTile>(FindObjectsInactive.Include))
        {
            foreach (Vector2Int offset in neighbourOffsets)
            {
                Vector2Int candidate = existingTile.tileCoordinate + offset;
                if (FindTileAt(candidate) == null) return candidate;
            }
        }
        return Vector2Int.zero;
    }

    public static TerrainTile CreateTile(Vector2Int coordinate, TerrainSplatLayer fill)
    {
        TerrainTile existingTile = FindTileAt(coordinate);
        if (existingTile != null)
        {
            Debug.LogWarning("[Terrain] A tile already exists at " + coordinate + ": " + existingTile.name, existingTile);
            return existingTile;
        }

        GameObject tileObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Undo.RegisterCreatedObjectUndo(tileObject, "Create Terrain Tile");
        tileObject.name = "Ground_Tile_" + coordinate.x + "_" + coordinate.y;
        Vector2 center = TerrainTile.CenterOfTile(coordinate);
        tileObject.transform.position = new Vector3(center.x, GroundTopHeight - 0.5f, center.y);
        tileObject.transform.localScale = new Vector3(TerrainTile.TileSizeMetres, 1f, TerrainTile.TileSizeMetres);
        int groundLayer = LayerMask.NameToLayer(GroundLayerName);
        if (groundLayer >= 0) tileObject.layer = groundLayer;
        tileObject.isStatic = true;
        TerrainTileBuilder.ClearStaticBatching(tileObject);

        TerrainTile tile = tileObject.AddComponent<TerrainTile>();
        tile.tileCoordinate = coordinate;
        TerrainTileAssets.EnsureAssets(tile, fill);
        Selection.activeGameObject = tileObject;
        return tile;
    }

    // Creates a tile, welds its edge heights to every existing neighbour, and files it as an unloaded subscene.
    public static SubScene CreateTileScene(Vector2Int coordinate, TerrainSplatLayer fill)
    {
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(TerrainTileAssets.TileScenePath(coordinate)) != null)
        {
            Debug.LogWarning("[Terrain] A tile scene already exists at " + coordinate + "; not creating.");
            return null;
        }

        ActivatePersistentScene();
        TerrainTile tile = CreateTile(coordinate, fill);
        if (tile == null || tile.tileData == null) return null;

        CopyNeighbourSeamHeights(tile.tileData, coordinate);
        EditorUtility.SetDirty(tile.tileData);
        AssetDatabase.SaveAssets();
        TerrainTileBuilder.Rebuild(tile);
        return ConvertToTileScene(tile, false);
    }

    public static int CreateTileScenes(IReadOnlyList<Vector2Int> coordinates, TerrainSplatLayer fill)
    {
        List<Vector2Int> pendingCoordinates = new List<Vector2Int>();
        foreach (Vector2Int coordinate in coordinates)
            if (!pendingCoordinates.Contains(coordinate) && !TileSceneAssetExists(coordinate))
                pendingCoordinates.Add(coordinate);

        int totalCount = pendingCoordinates.Count;
        int createdCount = 0;
        List<Vector2Int> createdCoordinates = new List<Vector2Int>();
        try
        {
            while (pendingCoordinates.Count > 0)
            {
                Vector2Int next = TakeTileTouchingExistingTileFirst(pendingCoordinates);
                bool cancelled = EditorUtility.DisplayCancelableProgressBar("Create Tiles",
                    "Tile " + next.x + ", " + next.y + " (" + (createdCount + 1) + " of " + totalCount + ")",
                    createdCount / (float)totalCount);
                if (cancelled) break;

                if (CreateTileScene(next, fill) != null)
                {
                    createdCount++;
                    createdCoordinates.Add(next);
                }
            }
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }

        if (createdCount > 0)
        {
            TerrainWorldAuthoring world = Object.FindFirstObjectByType<TerrainWorldAuthoring>(FindObjectsInactive.Include);
            if (world != null) TerrainWorldIndexBuilder.Refresh(world);
            TerrainGenerateTool.GenerateNewTilesInsideRegions(createdCoordinates);
        }
        return createdCount;
    }

    static bool TileSceneAssetExists(Vector2Int coordinate)
    {
        return AssetDatabase.LoadAssetAtPath<SceneAsset>(TerrainTileAssets.TileScenePath(coordinate)) != null;
    }

    // Prefers a tile whose 8-neighbourhood already has a tile so the seam weld in CreateTileScene always has something to match.
    static Vector2Int TakeTileTouchingExistingTileFirst(List<Vector2Int> pendingCoordinates)
    {
        int chosenIndex = 0;
        for (int index = 0; index < pendingCoordinates.Count; index++)
        {
            if (TouchesExistingTile(pendingCoordinates[index])) { chosenIndex = index; break; }
        }
        Vector2Int chosen = pendingCoordinates[chosenIndex];
        pendingCoordinates.RemoveAt(chosenIndex);
        return chosen;
    }

    static bool TouchesExistingTile(Vector2Int coordinate)
    {
        for (int offsetX = -1; offsetX <= 1; offsetX++)
        {
            for (int offsetZ = -1; offsetZ <= 1; offsetZ++)
            {
                if (offsetX == 0 && offsetZ == 0) continue;
                if (TileSceneAssetExists(coordinate + new Vector2Int(offsetX, offsetZ))) return true;
            }
        }
        return false;
    }

    // ConvertToTileScene parents its SubScene into the ACTIVE scene, which may be an open tile scene.
    static void ActivatePersistentScene()
    {
        Scene persistentScene = default(Scene);
        for (int sceneIndex = 0; sceneIndex < SceneManager.sceneCount; sceneIndex++)
        {
            Scene candidate = SceneManager.GetSceneAt(sceneIndex);
            if (!candidate.isLoaded) continue;
            foreach (GameObject rootObject in candidate.GetRootGameObjects())
            {
                if (rootObject.name == TerrainWorldRootName)
                {
                    persistentScene = candidate;
                    break;
                }
            }
            if (persistentScene.IsValid()) break;
        }

        if (!persistentScene.IsValid())
        {
            foreach (SubScene subScene in Object.FindObjectsByType<SubScene>(FindObjectsInactive.Include))
            {
                if (subScene.name.StartsWith("Tile_"))
                {
                    persistentScene = subScene.gameObject.scene;
                    break;
                }
            }
        }

        if (persistentScene.IsValid() && persistentScene.isLoaded) SceneManager.SetActiveScene(persistentScene);
    }

    static void CopyNeighbourSeamHeights(TerrainTileData newData, Vector2Int coordinate)
    {
        int last = TerrainTileData.HeightSamplesPerSide - 1;
        TerrainTileData eastData = LoadNeighbourData(coordinate + Vector2Int.right);
        TerrainTileData westData = LoadNeighbourData(coordinate + Vector2Int.left);
        TerrainTileData northData = LoadNeighbourData(coordinate + Vector2Int.up);
        TerrainTileData southData = LoadNeighbourData(coordinate + Vector2Int.down);

        for (int sample = 0; sample <= last; sample++)
        {
            if (eastData != null) MatchSample(newData, last, sample, eastData, 0, sample);
            if (westData != null) MatchSample(newData, 0, sample, westData, last, sample);
            if (northData != null) MatchSample(newData, sample, last, northData, sample, 0);
            if (southData != null) MatchSample(newData, sample, 0, southData, sample, last);
        }

        // A corner touched only by a diagonal neighbour is not covered by the four sides above.
        MatchDiagonalCorner(newData, coordinate, new Vector2Int(1, 1), last, last, 0, 0, eastData, northData);
        MatchDiagonalCorner(newData, coordinate, new Vector2Int(-1, 1), 0, last, last, 0, westData, northData);
        MatchDiagonalCorner(newData, coordinate, new Vector2Int(1, -1), last, 0, 0, last, eastData, southData);
        MatchDiagonalCorner(newData, coordinate, new Vector2Int(-1, -1), 0, 0, last, last, westData, southData);
    }

    static void MatchDiagonalCorner(TerrainTileData newData, Vector2Int coordinate, Vector2Int offset, int newX, int newZ, int neighbourX, int neighbourZ, TerrainTileData firstSide, TerrainTileData secondSide)
    {
        if (firstSide != null || secondSide != null) return;
        TerrainTileData diagonalData = LoadNeighbourData(coordinate + offset);
        if (diagonalData != null) MatchSample(newData, newX, newZ, diagonalData, neighbourX, neighbourZ);
    }

    static TerrainTileData LoadNeighbourData(Vector2Int coordinate)
    {
        return AssetDatabase.LoadAssetAtPath<TerrainTileData>(TerrainTileAssets.TileDataPath(coordinate));
    }

    static void MatchSample(TerrainTileData newData, int newX, int newZ, TerrainTileData neighbourData, int neighbourX, int neighbourZ)
    {
        newData.SetHandHeightDelta(newX, newZ, 0f);
        float baselineHeight = newData.HeightAt(newX, newZ);
        newData.SetHandHeightDelta(newX, newZ, neighbourData.HeightAt(neighbourX, neighbourZ) - baselineHeight);
    }

    [MenuItem("Stitch Punk/Terrain/Dev/Create Tile...")]
    static void OpenCreateTileWindow()
    {
        TerrainTileCreatorWindow.Open();
    }

    // Turns an existing ground object (collider + mesh) into a tile on the grid
    [MenuItem("Stitch Punk/Terrain/Dev/Adopt Selected Ground As Tile")]
    static void AdoptSelectedGround()
    {
        GameObject groundObject = Selection.activeGameObject;
        if (groundObject == null || groundObject.GetComponent<MeshRenderer>() == null)
        {
            EditorUtility.DisplayDialog("Terrain", "Select a ground object with a MeshRenderer.", "OK");
            return;
        }

        TerrainTile tile = groundObject.GetComponent<TerrainTile>();
        if (tile == null) tile = Undo.AddComponent<TerrainTile>(groundObject);

        Vector2Int coordinate = TerrainTile.CoordinateContaining(groundObject.transform.position);
        TerrainTile occupant = FindTileAt(coordinate);
        if (occupant != null && occupant != tile)
        {
            EditorUtility.DisplayDialog("Terrain", "Tile " + coordinate + " is already " + occupant.name + ".", "OK");
            return;
        }

        Undo.RecordObject(groundObject.transform, "Adopt Ground As Tile");
        Vector2 center = TerrainTile.CenterOfTile(coordinate);
        groundObject.transform.position = new Vector3(center.x, groundObject.transform.position.y, center.y);
        tile.tileCoordinate = coordinate;
        TerrainTileAssets.EnsureAssets(tile, TerrainSplatLayer.Grass);
        EditorSceneDirty(groundObject);
    }

    [MenuItem("Stitch Punk/Terrain/Dev/Convert Selected Tile To Subscene")]
    static void ConvertSelectedTileToSubscene()
    {
        TerrainTile tile = Selection.activeGameObject != null ? Selection.activeGameObject.GetComponent<TerrainTile>() : null;
        if (tile == null)
        {
            EditorUtility.DisplayDialog("Terrain", "Select a terrain tile.", "OK");
            return;
        }
        ConvertToTileScene(tile);
    }

    // autoLoadScene stays true only until tile streaming exists in a later phase
    public static SubScene ConvertToTileScene(TerrainTile tile, bool autoLoadScene = true)
    {
        string scenePath = TerrainTileAssets.TileScenePath(tile.tileCoordinate);
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePath) != null)
        {
            Debug.LogWarning("[Terrain] A tile scene already exists at " + scenePath + "; not overwriting.", tile);
            return null;
        }

        EnsureFolderExistsForAsset(TerrainTileAssets.FolderOf(tile.tileCoordinate));

        Scene originalScene = tile.gameObject.scene;
        Scene tileScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        tile.transform.SetParent(null, true);
        SceneManager.MoveGameObjectToScene(tile.gameObject, tileScene);
        EditorSceneManager.SaveScene(tileScene, scenePath);
        EditorSceneManager.CloseScene(tileScene, true);
        if (originalScene.IsValid()) EditorSceneManager.MarkSceneDirty(originalScene);

        Scene activeScene = SceneManager.GetActiveScene();
        GameObject worldRoot = null;
        foreach (GameObject rootObject in activeScene.GetRootGameObjects())
        {
            if (rootObject.name == TerrainWorldRootName)
            {
                worldRoot = rootObject;
                break;
            }
        }
        if (worldRoot == null)
        {
            worldRoot = new GameObject(TerrainWorldRootName);
            Undo.RegisterCreatedObjectUndo(worldRoot, "Create TerrainWorld");
        }

        GameObject subSceneObject = new GameObject("Tile_" + tile.tileCoordinate.x + "_" + tile.tileCoordinate.y);
        Undo.RegisterCreatedObjectUndo(subSceneObject, "Create Tile Subscene");
        subSceneObject.transform.SetParent(worldRoot.transform, false);
        SubScene subScene = subSceneObject.AddComponent<SubScene>();
        subScene.SceneAsset = AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePath);
        subScene.AutoLoadScene = autoLoadScene;
        EditorSceneManager.MarkSceneDirty(activeScene);
        return subScene;
    }

    static void EnsureFolderExistsForAsset(string folderPath)
    {
        string[] segments = folderPath.Split('/');
        string builtPath = segments[0];
        for (int index = 1; index < segments.Length; index++)
        {
            string nextPath = builtPath + "/" + segments[index];
            if (!AssetDatabase.IsValidFolder(nextPath)) AssetDatabase.CreateFolder(builtPath, segments[index]);
            builtPath = nextPath;
        }
    }

    static void EditorSceneDirty(GameObject tileObject)
    {
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(tileObject.scene);
    }
}

public class TerrainTileCreatorWindow : EditorWindow
{
    public static void Open()
    {
        TerrainTileCreatorWindow window = GetWindow<TerrainTileCreatorWindow>(true, "Create Terrain Tile");
        window.minSize = new Vector2(320f, 110f);
    }

    void CreateGUI()
    {
        Vector2IntField coordinateField = new Vector2IntField("Tile (x, z)");
        coordinateField.value = TerrainTileCreator.FirstFreeNeighbourOfExistingTiles();
        EnumField fillField = new EnumField("Fill", TerrainSplatLayer.Grass);
        Button createButton = new Button(() =>
        {
            TerrainTileCreator.CreateTile(coordinateField.value, (TerrainSplatLayer)fillField.value);
            Close();
        });
        createButton.text = "Create Tile";
        createButton.style.height = 28f;
        createButton.style.marginTop = 8f;

        rootVisualElement.style.paddingLeft = 8f;
        rootVisualElement.style.paddingRight = 8f;
        rootVisualElement.style.paddingTop = 8f;
        rootVisualElement.Add(coordinateField);
        rootVisualElement.Add(fillField);
        rootVisualElement.Add(createButton);
    }
}
#endif
