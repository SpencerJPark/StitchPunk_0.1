using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;

public static class BuildCellValidation
{
    public static uint ResolveGroundLayerMask(bool hasNavGridSettings, uint navGridGroundLayerMask)
    {
        if (hasNavGridSettings && navGridGroundLayerMask != 0u)
        {
            return navGridGroundLayerMask;
        }
        return 1u << ConstGameData.GROUND_LAYER;
    }

    public static CollisionFilter GroundFilter(uint groundLayerMask)
    {
        return new CollisionFilter { BelongsTo = ~0u, CollidesWith = groundLayerMask, GroupIndex = 0 };
    }

    public static CollisionFilter ObstructionFilter(uint groundLayerMask)
    {
        return new CollisionFilter { BelongsTo = ~0u, CollidesWith = ~groundLayerMask, GroupIndex = 0 };
    }

    public static void CollectOccupiedCells(NativeArray<PlacedBuilding> placed, ref BuildingLibraryBlob library, NativeHashSet<int2> occupiedOut)
    {
        NativeList<int2> footprintCells = new NativeList<int2>(16, Allocator.Temp);
        for (int placedIndex = 0; placedIndex < placed.Length; placedIndex++)
        {
            PlacedBuilding building = placed[placedIndex];
            if (building.definitionIndex < 0 || building.definitionIndex >= library.definitions.Length)
            {
                continue;
            }

            BuildGridMath.FootprintCells(
                building.originCell,
                library.definitions[building.definitionIndex].footprintCells,
                building.rotationQuarterTurns,
                footprintCells);
            for (int cellIndex = 0; cellIndex < footprintCells.Length; cellIndex++)
            {
                occupiedOut.Add(footprintCells[cellIndex]);
            }
        }
        footprintCells.Dispose();
    }

    public static BuildCellState EvaluateCell(
        int2 cell,
        float3 zoneCentre,
        in NativeHashSet<int2> occupied,
        bool hasPhysicsWorld,
        in CollisionWorld collisionWorld,
        CollisionFilter groundFilter,
        CollisionFilter obstructionFilter,
        out float groundHeight)
    {
        groundHeight = zoneCentre.y;
        float cellSize = ConstGameData.Building.CELL_SIZE_METRES;

        int2 zoneCentreCell = BuildGridMath.WorldToCell(zoneCentre, cellSize);
        if (!BuildGridMath.IsCellInsideZone(cell, zoneCentreCell, ConstGameData.Building.CAMP_ZONE_HALF_SIZE_CELLS))
        {
            return BuildCellState.OutsideZone;
        }
        if (occupied.Contains(cell))
        {
            return BuildCellState.Blocked;
        }
        if (!hasPhysicsWorld)
        {
            return BuildCellState.Free;
        }

        float3 cellCentre = BuildGridMath.CellCentre(cell, cellSize, zoneCentre.y);
        float probeHalfHeight = ConstGameData.Building.GROUND_PROBE_HALF_HEIGHT_METRES;
        RaycastInput groundRay = new RaycastInput
        {
            Start = cellCentre + new float3(0f, probeHalfHeight, 0f),
            End = cellCentre - new float3(0f, probeHalfHeight, 0f),
            Filter = groundFilter
        };
        if (!collisionWorld.CastRay(groundRay, out RaycastHit groundHit)
            || groundHit.SurfaceNormal.y < ConstGameData.Building.MAXIMUM_SLOPE_NORMAL_Y)
        {
            return BuildCellState.Blocked;
        }
        groundHeight = groundHit.Position.y;

        float halfExtent = cellSize * 0.5f - ConstGameData.Building.OBSTRUCTION_CELL_INSET_METRES;
        float bottom = groundHeight + ConstGameData.Building.OBSTRUCTION_GROUND_CLEARANCE_METRES;
        OverlapAabbInput obstructionQuery = new OverlapAabbInput
        {
            Aabb = new Aabb
            {
                Min = new float3(cellCentre.x - halfExtent, bottom, cellCentre.z - halfExtent),
                Max = new float3(cellCentre.x + halfExtent, bottom + ConstGameData.Building.OBSTRUCTION_HEIGHT_METRES, cellCentre.z + halfExtent)
            },
            Filter = obstructionFilter
        };
        NativeList<int> obstructionBodyIndices = new NativeList<int>(8, Allocator.Temp);
        bool obstructed = collisionWorld.OverlapAabb(obstructionQuery, ref obstructionBodyIndices) && obstructionBodyIndices.Length > 0;
        obstructionBodyIndices.Dispose();
        return obstructed ? BuildCellState.Blocked : BuildCellState.Free;
    }
}
