using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

[ExecuteAlways]
public class TerrainPlateau : MonoBehaviour
{
    // Tile (0,0) is centred on the origin, so tile edges sit at -50 + n * TileSizeMetres (see TerrainTileData.WorldMinCorner).
    private const float TileOriginOffsetMetres = 50f;
    private const float TileMarginMetres = 4f;
    // Measured 2026-12-12: the detail stages reach 0.16 m past the smoothed control polygon at worst; TerrainOutlineDetailTests pins it.
    public const float DetailedOutlineMaxReachBeyondSmoothedControlMetres = 1.5f;

    public List<Vector2> controlPointsLocal = new List<Vector2>();
    public float heightMetres = 6f;
    public TerrainCliffStyle cliffStyle;
    public TerrainPlateau parent;
    public uint detailSeed = 1u;
    public float ledgeMetres = 3f;

    [Tooltip("Off: the top keeps the ground it was lifted out of. On: the top is repainted with topLayer wherever this plateau goes.")]
    public bool paintsTop;
    public TerrainSplatLayer topLayer = TerrainSplatLayer.Stone;

    private List<float2> cachedDetailedOutlineWorld;
    private int cachedDetailedOutlineSignature;
    private Vector3 lastPosition;
    private Quaternion lastRotation;
    private readonly HashSet<Vector2Int> lastTiles = new HashSet<Vector2Int>();

    private void Reset()
    {
        controlPointsLocal = new List<Vector2>
        {
            new Vector2(10f, 0f),
            new Vector2(5f, 8.5f),
            new Vector2(-5.5f, 9f),
            new Vector2(-10f, 0.5f),
            new Vector2(-4.5f, -8f),
            new Vector2(6f, -9.5f),
        };
        detailSeed = (uint)UnityEngine.Random.Range(1, int.MaxValue);
    }

    public float2 LocalToWorldXZ(float2 localPoint)
    {
        float yawRadians = transform.eulerAngles.y * Mathf.Deg2Rad;
        float sine = Mathf.Sin(yawRadians);
        float cosine = Mathf.Cos(yawRadians);
        Vector3 position = transform.position;
        return new float2(
            position.x + localPoint.x * cosine + localPoint.y * sine,
            position.z - localPoint.x * sine + localPoint.y * cosine);
    }

    private List<float2> ControlOutlineLocalCounterClockwise()
    {
        List<float2> controlPoints = new List<float2>(controlPointsLocal.Count);
        for (int pointIndex = 0; pointIndex < controlPointsLocal.Count; pointIndex++)
        {
            controlPoints.Add(new float2(controlPointsLocal[pointIndex].x, controlPointsLocal[pointIndex].y));
        }

        if (controlPoints.Count >= 3 && TerrainOutlineDetail.SignedArea(controlPoints) < 0f)
        {
            controlPoints.Reverse();
        }

        return controlPoints;
    }

    public List<float2> ControlOutlineWorld()
    {
        List<float2> outline = ControlOutlineLocalCounterClockwise();
        for (int pointIndex = 0; pointIndex < outline.Count; pointIndex++)
        {
            outline[pointIndex] = LocalToWorldXZ(outline[pointIndex]);
        }

        return outline;
    }

    // Authored order, not normalised; TerrainRamp edge indices refer to this order.
    public List<float2> ControlPointsWorldInAuthoredOrder()
    {
        List<float2> points = new List<float2>(controlPointsLocal.Count);
        for (int pointIndex = 0; pointIndex < controlPointsLocal.Count; pointIndex++)
        {
            points.Add(LocalToWorldXZ(new float2(controlPointsLocal[pointIndex].x, controlPointsLocal[pointIndex].y)));
        }

        return points;
    }

    // Every tile build asks every plateau for this, and a river channel has hundreds of control points (450 ms a tile uncached),
    // so the last answer is kept until the shape or the pose changes. Callers get their own copy.
    public List<float2> BuildDetailedOutlineWorld()
    {
        int signature = OutlineSignature();
        if (cachedDetailedOutlineWorld == null || signature != cachedDetailedOutlineSignature)
        {
            cachedDetailedOutlineWorld = BuildDetailedOutlineWorldUncached();
            cachedDetailedOutlineSignature = signature;
        }

        return new List<float2>(cachedDetailedOutlineWorld);
    }

    private int OutlineSignature()
    {
        unchecked
        {
            Vector3 position = transform.position;
            int signature = (int)detailSeed;
            signature = signature * 486187739 + position.x.GetHashCode();
            signature = signature * 486187739 + position.z.GetHashCode();
            signature = signature * 486187739 + transform.eulerAngles.y.GetHashCode();
            signature = signature * 486187739 + controlPointsLocal.Count;
            for (int pointIndex = 0; pointIndex < controlPointsLocal.Count; pointIndex++)
            {
                signature = signature * 486187739 + controlPointsLocal[pointIndex].x.GetHashCode();
                signature = signature * 486187739 + controlPointsLocal[pointIndex].y.GetHashCode();
            }

            return signature;
        }
    }

    private List<float2> BuildSmoothedControlPolygonWorld()
    {
        TerrainOutlineDetailSettings settings = TerrainOutlineDetailSettings.Shared;
        List<float2> controlPoints = ControlOutlineLocalCounterClockwise();
        if (controlPoints.Count < 3)
        {
            return new List<float2>();
        }

        List<float2> smoothed = TerrainOutlineDetail.BuildSmoothedControlPolygon(controlPoints, in settings);
        for (int pointIndex = 0; pointIndex < smoothed.Count; pointIndex++)
        {
            smoothed[pointIndex] = LocalToWorldXZ(smoothed[pointIndex]);
        }

        return smoothed;
    }

    private List<float2> BuildDetailedOutlineWorldUncached()
    {
        TerrainOutlineDetailSettings settings = TerrainOutlineDetailSettings.Shared;
        List<float2> controlPoints = ControlOutlineLocalCounterClockwise();
        if (controlPoints.Count < 3)
        {
            return new List<float2>();
        }

        List<float2> outline = TerrainOutlineDetail.BuildDetailedOutline(controlPoints, in settings, detailSeed);
        for (int pointIndex = 0; pointIndex < outline.Count; pointIndex++)
        {
            outline[pointIndex] = LocalToWorldXZ(outline[pointIndex]);
        }

        return outline;
    }

    public static void CollectSurfaceInputs(IReadOnlyList<TerrainPlateau> plateaus, List<TerrainSurfacePlateauInput> plateauInputs, List<TerrainSurfaceRampInput> rampInputs)
    {
        plateauInputs.Clear();
        rampInputs.Clear();
        for (int plateauIndex = 0; plateauIndex < plateaus.Count; plateauIndex++)
        {
            TerrainPlateau plateau = plateaus[plateauIndex];
            int parentIndex = -1;
            for (int candidateIndex = 0; candidateIndex < plateaus.Count; candidateIndex++)
            {
                if (plateaus[candidateIndex] == plateau.parent)
                {
                    parentIndex = candidateIndex;
                    break;
                }
            }

            plateauInputs.Add(new TerrainSurfacePlateauInput
            {
                outlineWorld = plateau.BuildDetailedOutlineWorld().ToArray(),
                heightMetres = plateau.heightMetres,
                parentIndex = parentIndex,
                ledgeMetres = plateau.ledgeMetres,
                stableId = unchecked((int)plateau.detailSeed),
                wallSkinId = plateau.cliffStyle != null ? (int)plateau.cliffStyle.wallSkin : 0,
            });

            TerrainRamp[] ramps = plateau.GetComponentsInChildren<TerrainRamp>();
            for (int rampIndex = 0; rampIndex < ramps.Length; rampIndex++)
            {
                if (ramps[rampIndex].OwningPlateau == plateau)
                {
                    rampInputs.Add(ramps[rampIndex].ToSurfaceInput(plateauIndex));
                }
            }
        }
    }

    public void CollectOverlappedTiles(HashSet<Vector2Int> tiles)
    {
        CollectOverlappedTiles(tiles, false);
    }

    // Conservative: bound the smoothed control polygon plus the detail's reach instead of building the detailed outline.
    // Never misses a tile the exact answer has; may add a neighbour whose edge sits within the extra metre and a half.
    public void CollectOverlappedTiles(HashSet<Vector2Int> tiles, bool fromControlPointBoundsWithoutDetail)
    {
        List<float2> outline = fromControlPointBoundsWithoutDetail ? BuildSmoothedControlPolygonWorld() : BuildDetailedOutlineWorld();
        if (outline.Count == 0)
        {
            return;
        }

        float2 minimum = outline[0];
        float2 maximum = outline[0];
        for (int pointIndex = 1; pointIndex < outline.Count; pointIndex++)
        {
            minimum = math.min(minimum, outline[pointIndex]);
            maximum = math.max(maximum, outline[pointIndex]);
        }

        if (fromControlPointBoundsWithoutDetail)
        {
            minimum -= DetailedOutlineMaxReachBeyondSmoothedControlMetres;
            maximum += DetailedOutlineMaxReachBeyondSmoothedControlMetres;
        }

        TerrainRamp[] ramps = GetComponentsInChildren<TerrainRamp>();
        for (int rampIndex = 0; rampIndex < ramps.Length; rampIndex++)
        {
            if (ramps[rampIndex].OwningPlateau != this)
            {
                continue;
            }

            TerrainSurfaceRampInput rampInput = ramps[rampIndex].ToSurfaceInput(0);
            float reach = rampInput.runMetres + rampInput.widthMetres + TerrainSurfaceField.AlongWallLandingMetres;
            minimum = math.min(minimum, rampInput.edgePointWorld - reach);
            maximum = math.max(maximum, rampInput.edgePointWorld + reach);
        }

        minimum -= TileMarginMetres;
        maximum += TileMarginMetres;
        int minimumTileX = TileCoordinateOf(minimum.x);
        int maximumTileX = TileCoordinateOf(maximum.x);
        int minimumTileZ = TileCoordinateOf(minimum.y);
        int maximumTileZ = TileCoordinateOf(maximum.y);
        for (int tileX = minimumTileX; tileX <= maximumTileX; tileX++)
        {
            for (int tileZ = minimumTileZ; tileZ <= maximumTileZ; tileZ++)
            {
                tiles.Add(new Vector2Int(tileX, tileZ));
            }
        }
    }

    private static int TileCoordinateOf(float worldMetres)
    {
        return Mathf.FloorToInt((worldMetres + TileOriginOffsetMetres) / TerrainTileData.TileSizeMetres);
    }

    // Stacked children sit on this plateau's top, so they change when it moves.
    private void CollectTilesIncludingStackedChildren(HashSet<Vector2Int> tiles, bool fromControlPointBoundsWithoutDetail = false)
    {
        CollectOverlappedTiles(tiles, fromControlPointBoundsWithoutDetail);
        TerrainPlateau[] allPlateaus = FindObjectsByType<TerrainPlateau>(FindObjectsSortMode.None);
        for (int plateauIndex = 0; plateauIndex < allPlateaus.Length; plateauIndex++)
        {
            if (allPlateaus[plateauIndex] != this && allPlateaus[plateauIndex].parent == this)
            {
                allPlateaus[plateauIndex].CollectOverlappedTiles(tiles, fromControlPointBoundsWithoutDetail);
            }
        }
    }

    private static void RaiseForTiles(HashSet<Vector2Int> tiles)
    {
        foreach (Vector2Int tile in tiles)
        {
            TerrainTerraceEvents.RaiseTerraceChanged(tile);
        }
    }

    private void RememberPoseAndTiles(bool fromControlPointBoundsWithoutDetail = false)
    {
        lastPosition = transform.position;
        lastRotation = transform.rotation;
        lastTiles.Clear();
        CollectTilesIncludingStackedChildren(lastTiles, fromControlPointBoundsWithoutDetail);
    }

    private void RaiseForOldAndNewTiles()
    {
        HashSet<Vector2Int> tiles = new HashSet<Vector2Int>(lastTiles);
        CollectTilesIncludingStackedChildren(tiles);
        RememberPoseAndTiles();
        RaiseForTiles(tiles);
        TerrainTerraceEvents.RaisePlateauChanged(this);
    }

    // For code that reshapes a plateau through its fields: OnValidate only fires for inspector edits.
    public void RaiseChangedForOldAndNewTiles()
    {
        if (!TerrainRebakeGate.SuppressRebakeEvents)
        {
            RaiseForOldAndNewTiles();
        }
    }

    private void OnEnable()
    {
        TerrainRebakeGate.RememberSerializedState(this);
        // Every scene open, domain reload and Play exit enables every plateau, and the detailed outline costs ~21 ms each
        // (5.8 s of a 7.8 s _BigWorld open, SeamlessEditor SE0 P1). Edits re-remember from the exact outline.
        RememberPoseAndTiles(true);
    }

    private void OnDisable()
    {
        if (!TerrainRebakeGate.SuppressRebakeEvents)
        {
            RaiseForTiles(lastTiles);
        }
    }

    private void OnValidate()
    {
#if UNITY_EDITOR
        if (!TerrainRebakeGate.ShouldRaiseForValidate(this))
        {
            return;
        }

        UnityEditor.EditorApplication.delayCall += () =>
        {
            if (this != null && !TerrainRebakeGate.SuppressRebakeEvents)
            {
                RaiseForOldAndNewTiles();
            }
        };
#endif
    }

    private void Update()
    {
        if (Application.isPlaying)
        {
            return;
        }

        if (transform.position == lastPosition && transform.rotation == lastRotation)
        {
            return;
        }

        RaiseForOldAndNewTiles();
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.white;
        List<float2> controlOutline = ControlPointsWorldInAuthoredOrder();
        DrawClosedPolygon(controlOutline);
        Gizmos.color = new Color(0.35f, 0.3f, 0.25f, 1f);
        DrawClosedPolygon(BuildDetailedOutlineWorld());
    }

    private void DrawClosedPolygon(List<float2> polygon)
    {
        float baseY = transform.position.y;
        for (int pointIndex = 0; pointIndex < polygon.Count; pointIndex++)
        {
            float2 from = polygon[pointIndex];
            float2 to = polygon[(pointIndex + 1) % polygon.Count];
            Gizmos.DrawLine(new Vector3(from.x, baseY, from.y), new Vector3(to.x, baseY, to.y));
        }
    }
}
