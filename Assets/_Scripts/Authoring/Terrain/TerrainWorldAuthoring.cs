using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

[System.Serializable]
public struct TerrainTileSceneRef
{
    public Vector2Int coordinate;
    // AssetDatabase GUID string (32 hex chars) of the tile's .unity scene.
    public string sceneGuid;
}

// Lives inside a subscene, which cannot read other scenes while baking, so the tile list is serialized and filled by an editor tool.
[AddComponentMenu("Stitch Punk/Terrain/Terrain World")]
public class TerrainWorldAuthoring : MonoBehaviour
{
    public int loadRadiusTiles = 1;
    public int unloadRadiusTiles = 2;
    public int maxLoadsPerFrame = 1;

    [Header("World edge (BigWorldTest): off = no sea, no backdrop, no camera focus limit")]
    public bool bakesWorldEdge;
    public float seaLevelMetres = 0f;
    public bool seaOnSouthEdge = true;
    public bool seaOnEastEdge = true;
    public bool seaOnWestEdge = true;
    public bool seaOnNorthEdge = false;
    [Tooltip("The ridge and its backdrop cards stand on the north edge (the camera looks north).")]
    public bool horizonOnNorthEdge = true;
    [Tooltip("Crest height above sea level; the backdrop cards are sized from it.")]
    public float horizonRidgeHeightMetres = 70f;
    [Tooltip("How far beyond the land edge the backdrop cards stand.")]
    public float horizonBackdropDistanceMetres = 300f;

    public List<TerrainTileSceneRef> tiles = new List<TerrainTileSceneRef>();

    [BakingVersion("stitchpunk", 2)]
    public class Baker : Baker<TerrainWorldAuthoring>
    {
        // Matches TerrainTileData.TileSizeMetres.
        const float TileSizeMetres = 100f;


        public override void Bake(TerrainWorldAuthoring authoring)
        {
            Entity entity = GetEntity(TransformUsageFlags.None);

            int loadRadius = math.max(0, authoring.loadRadiusTiles);
            // Unload radius must exceed load radius or units on a tile border thrash load/unload.
            int unloadRadius = math.max(loadRadius + 1, authoring.unloadRadiusTiles);
            int loadsPerFrame = math.max(1, authoring.maxLoadsPerFrame);
            if (loadRadius != authoring.loadRadiusTiles || unloadRadius != authoring.unloadRadiusTiles || loadsPerFrame != authoring.maxLoadsPerFrame)
            {
                Debug.LogWarning("TerrainWorldAuthoring '" + authoring.name + "': streaming settings were clamped (load >= 0, unload >= load + 1, loads per frame >= 1).", authoring);
            }

            AddComponent(entity, new TerrainStreamingSettings
            {
                loadRadiusTiles = loadRadius,
                unloadRadiusTiles = unloadRadius,
                maxLoadsPerFrame = loadsPerFrame
            });

            DynamicBuffer<TerrainTileEntry> buffer = AddBuffer<TerrainTileEntry>(entity);
            HashSet<Vector2Int> seenCoordinates = new HashSet<Vector2Int>();
            int2 minCoordinate = new int2(int.MaxValue, int.MaxValue);
            int2 maxCoordinate = new int2(int.MinValue, int.MinValue);
            foreach (TerrainTileSceneRef tile in authoring.tiles)
            {
                Unity.Entities.Hash128 sceneGuid = new Unity.Entities.Hash128(tile.sceneGuid ?? string.Empty);
                if (!sceneGuid.IsValid)
                {
                    Debug.LogWarning("TerrainWorldAuthoring: tile " + tile.coordinate + " has an invalid scene guid and was skipped.", authoring);
                    continue;
                }
                if (!seenCoordinates.Add(tile.coordinate))
                {
                    Debug.LogWarning("TerrainWorldAuthoring: duplicate tile coordinate " + tile.coordinate + " skipped (first entry wins).", authoring);
                    continue;
                }

                int2 coordinate = new int2(tile.coordinate.x, tile.coordinate.y);
                minCoordinate = math.min(minCoordinate, coordinate);
                maxCoordinate = math.max(maxCoordinate, coordinate);
                buffer.Add(new TerrainTileEntry
                {
                    coordinate = coordinate,
                    sceneGuid = sceneGuid,
                    state = TerrainTileState.Unloaded,
                    sceneEntity = Entity.Null
                });
            }

            if (!authoring.bakesWorldEdge)
            {
                return;
            }
            if (buffer.Length == 0)
            {
                Debug.LogWarning("TerrainWorldAuthoring '" + authoring.name + "': bakesWorldEdge is on but no valid tile was baked, so no world bounds were added.", authoring);
                return;
            }

            byte seaEdges = 0;
            if (authoring.seaOnSouthEdge) seaEdges |= TerrainWorldEdges.South;
            if (authoring.seaOnEastEdge) seaEdges |= TerrainWorldEdges.East;
            if (authoring.seaOnWestEdge) seaEdges |= TerrainWorldEdges.West;
            if (authoring.seaOnNorthEdge) seaEdges |= TerrainWorldEdges.North;

            AddComponent(entity, new TerrainWorldBounds
            {
                landMinMetres = new float2(minCoordinate.x * TileSizeMetres - TileSizeMetres * 0.5f, minCoordinate.y * TileSizeMetres - TileSizeMetres * 0.5f),
                landMaxMetres = new float2(maxCoordinate.x * TileSizeMetres + TileSizeMetres * 0.5f, maxCoordinate.y * TileSizeMetres + TileSizeMetres * 0.5f),
                seaLevelMetres = authoring.seaLevelMetres,
                seaEdges = seaEdges,
                horizonEdge = authoring.horizonOnNorthEdge ? TerrainWorldEdges.North : (byte)0,
                horizonRidgeHeightMetres = math.max(0f, authoring.horizonRidgeHeightMetres),
                horizonBackdropDistanceMetres = math.max(0f, authoring.horizonBackdropDistanceMetres)
            });
        }
    }
}
