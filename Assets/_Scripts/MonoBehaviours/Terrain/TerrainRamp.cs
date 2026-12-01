using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

[ExecuteAlways]
public class TerrainRamp : MonoBehaviour
{
    public int controlEdgeIndex;

    [Range(0f, 1f)]
    public float alongEdge01 = 0.5f;

    [Min(0.5f)]
    public float widthMetres = 6f;

    [Min(0.5f)]
    public float runMetres = 9f;

    public bool protrudes = true;

    [Tooltip("Outward: a tongue straight out from the wall. AlongWall: a footpath that hugs the wall and climbs as it goes, with a flat landing at the top.")]
    public TerrainRampKind kind = TerrainRampKind.Outward;

    [Tooltip("AlongWall only: which way round the plateau the path climbs.")]
    public bool runsClockwise;

    public TerrainPlateau OwningPlateau => GetComponentInParent<TerrainPlateau>();

    public TerrainSurfaceRampInput ToSurfaceInput(int plateauIndex)
    {
        TerrainSurfaceRampInput input = new TerrainSurfaceRampInput
        {
            plateauIndex = plateauIndex,
            widthMetres = widthMetres,
            runMetres = runMetres,
            protrudes = protrudes,
            kind = kind,
            runsClockwise = runsClockwise,
            outwardDirection = new float2(0f, 1f),
        };

        TerrainPlateau plateau = OwningPlateau;
        if (plateau == null)
        {
            return input;
        }

        List<float2> points = plateau.ControlPointsWorldInAuthoredOrder();
        if (points.Count < 3)
        {
            input.edgePointWorld = new float2(plateau.transform.position.x, plateau.transform.position.z);
            return input;
        }

        int edgeIndex = ((controlEdgeIndex % points.Count) + points.Count) % points.Count;
        float2 edgeStart = points[edgeIndex];
        float2 edgeEnd = points[(edgeIndex + 1) % points.Count];
        float2 edgeDirection = math.normalizesafe(edgeEnd - edgeStart, new float2(1f, 0f));
        // Right of travel is outward for a counter-clockwise polygon; flip it for a clockwise one.
        float2 rightOfTravel = new float2(edgeDirection.y, -edgeDirection.x);
        bool authoredCounterClockwise = TerrainOutlineDetail.SignedArea(points) >= 0f;
        input.edgePointWorld = math.lerp(edgeStart, edgeEnd, alongEdge01);
        input.outwardDirection = authoredCounterClockwise ? rightOfTravel : -rightOfTravel;
        return input;
    }

    private void OnEnable()
    {
        TerrainRebakeGate.RememberSerializedState(this);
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
                TerrainPlateau plateau = OwningPlateau;
                if (plateau == null)
                {
                    return;
                }

                HashSet<Vector2Int> tiles = new HashSet<Vector2Int>();
                plateau.CollectOverlappedTiles(tiles);
                foreach (Vector2Int tile in tiles)
                {
                    TerrainTerraceEvents.RaiseTerraceChanged(tile);
                }
            }
        };
#endif
    }
}
