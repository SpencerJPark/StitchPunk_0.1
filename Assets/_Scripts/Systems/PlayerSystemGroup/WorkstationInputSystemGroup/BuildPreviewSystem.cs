using DotsMovementToolkit;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;

[UpdateInGroup(typeof(WorkstationInputSystemGroup))]
[UpdateAfter(typeof(BuildModeControlSystem))]
[BurstCompile]
public partial struct BuildPreviewSystem : ISystem
{
    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        bool hasLibrary = SystemAPI.TryGetSingleton<BuildingLibrary>(out BuildingLibrary buildingLibrary)
            && buildingLibrary.library.IsCreated
            && buildingLibrary.library.Value.definitions.Length > 0;

        bool hasPhysicsWorld = SystemAPI.TryGetSingleton<PhysicsWorldSingleton>(out PhysicsWorldSingleton physicsWorldSingleton);
        CollisionWorld collisionWorld = hasPhysicsWorld ? physicsWorldSingleton.CollisionWorld : default;
        bool hasNavGridSettings = SystemAPI.TryGetSingleton<NavGridSettings>(out NavGridSettings navGridSettings);
        uint groundLayerMask = BuildCellValidation.ResolveGroundLayerMask(hasNavGridSettings, navGridSettings.groundLayerMask);
        CollisionFilter groundFilter = BuildCellValidation.GroundFilter(groundLayerMask);
        CollisionFilter obstructionFilter = BuildCellValidation.ObstructionFilter(groundLayerMask);

        NativeHashSet<int2> occupiedCells = new NativeHashSet<int2>(64, Allocator.Temp);
        NativeList<int2> footprintCells = new NativeList<int2>(16, Allocator.Temp);
        if (hasLibrary)
        {
            NativeArray<PlacedBuilding> placedBuildings = SystemAPI.QueryBuilder().WithAll<PlacedBuilding>().Build()
                .ToComponentDataArray<PlacedBuilding>(Allocator.Temp);
            BuildCellValidation.CollectOccupiedCells(placedBuildings, ref buildingLibrary.library.Value, occupiedCells);
            placedBuildings.Dispose();
        }
        NativeList<RiverSegment> riverSegments = new NativeList<RiverSegment>(64, Allocator.Temp);
        foreach (DynamicBuffer<RiverSegment> river in SystemAPI.Query<DynamicBuffer<RiverSegment>>()) riverSegments.AddRange(river.AsNativeArray());

        foreach ((
            RefRO<PlayerBuildMode> buildMode,
            RefRO<BuildCursorInput> cursorInput,
            RefRW<BuildPreview> preview,
            DynamicBuffer<BuildPreviewFootprintCell> footprintBuffer,
            DynamicBuffer<BuildGridCornerHeight> cornerHeights)
            in SystemAPI.Query<
                RefRO<PlayerBuildMode>,
                RefRO<BuildCursorInput>,
                RefRW<BuildPreview>,
                DynamicBuffer<BuildPreviewFootprintCell>,
                DynamicBuffer<BuildGridCornerHeight>>()
            .WithAll<Player>())
        {
            footprintBuffer.Clear();
            preview.ValueRW.hasPreview = false;

            RefreshCornerHeightsIfStale(ref preview.ValueRW, cornerHeights, buildMode.ValueRO.campCentre,
                hasPhysicsWorld, in collisionWorld, groundFilter);

            if (!hasLibrary || !cursorInput.ValueRO.hasRay)
            {
                continue;
            }

            float3 groundPoint;
            if (!TryGetGroundPoint(cursorInput.ValueRO, buildMode.ValueRO.campCentre, hasPhysicsWorld, in collisionWorld, groundFilter, out groundPoint))
            {
                continue;
            }

            ref BuildingLibraryBlob library = ref buildingLibrary.library.Value;
            int selectedIndex = BuildGridMath.WrapDefinitionIndex(buildMode.ValueRO.selectedDefinitionIndex, library.definitions.Length);
            BuildingPlacementRule placementRule = library.definitions[selectedIndex].placement;
            if (placementRule == BuildingPlacementRule.Wire) continue; // BuildWireSystem draws its own preview

            int2 footprintSize = library.definitions[selectedIndex].footprintCells;
            int quarterTurns = placementRule == BuildingPlacementRule.BesideRiver
                ? RiverRules.QuarterTurnsFacingWater(riverSegments.AsArray(), groundPoint.xz)
                : BuildGridMath.NormalizeQuarterTurns(buildMode.ValueRO.rotationQuarterTurns);
            int2 rotatedSize = BuildGridMath.RotatedFootprintSize(footprintSize, quarterTurns);
            int2 originCell = BuildGridMath.OriginCellForCursor(groundPoint, rotatedSize, ConstGameData.Building.CELL_SIZE_METRES);
            BuildGridMath.FootprintCells(originCell, footprintSize, quarterTurns, footprintCells);

            float3 zoneCentre = buildMode.ValueRO.campCentre;
            bool isValid = true;
            bool hasValidHeight = false;
            float ghostHeight = groundPoint.y;
            for (int cellIndex = 0; cellIndex < footprintCells.Length; cellIndex++)
            {
                float groundHeight;
                BuildCellState cellState = BuildCellValidation.EvaluateCell(footprintCells[cellIndex], zoneCentre, in occupiedCells,
                    hasPhysicsWorld, in collisionWorld, groundFilter, obstructionFilter, out groundHeight);
                bool cellValid = cellState == BuildCellState.Free
                    && RiverRules.CellFits(riverSegments.AsArray(), footprintCells[cellIndex], originCell, rotatedSize, placementRule);
                isValid &= cellValid;
                if (cellValid)
                {
                    ghostHeight = hasValidHeight ? math.max(ghostHeight, groundHeight) : groundHeight;
                    hasValidHeight = true;
                }
                footprintBuffer.Add(new BuildPreviewFootprintCell { cell = footprintCells[cellIndex], isValid = cellValid, groundHeight = groundHeight });
            }

            preview.ValueRW.definitionIndex = selectedIndex;
            preview.ValueRW.originCell = originCell;
            preview.ValueRW.rotationQuarterTurns = quarterTurns;
            preview.ValueRW.isValid = isValid;
            preview.ValueRW.ghostPosition = BuildGridMath.FootprintCentre(originCell, rotatedSize, ConstGameData.Building.CELL_SIZE_METRES, ghostHeight);
            preview.ValueRW.ghostRotation = BuildGridMath.RotationForQuarterTurns(quarterTurns);
            preview.ValueRW.hasPreview = true;
        }

        riverSegments.Dispose();
        footprintCells.Dispose();
        occupiedCells.Dispose();
    }

    // No [BurstCompile] here: as a direct-call entry point Burst rejects BuildCursorInput's bool (BC1063); it inlines into OnUpdate instead.
    private static bool TryGetGroundPoint(in BuildCursorInput cursorInput, in float3 campCentre, bool hasPhysicsWorld,
        in CollisionWorld collisionWorld, in CollisionFilter groundFilter, out float3 groundPoint)
    {
        groundPoint = default;
        float3 direction = math.normalizesafe(cursorInput.rayDirection);
        if (hasPhysicsWorld)
        {
            RaycastInput raycastInput = new RaycastInput
            {
                Start = cursorInput.rayOrigin,
                End = cursorInput.rayOrigin + direction * ConstGameData.Building.CURSOR_RAY_LENGTH_METRES,
                Filter = groundFilter,
            };
            Unity.Physics.RaycastHit hit;
            if (!collisionWorld.CastRay(raycastInput, out hit))
            {
                return false;
            }
            groundPoint = hit.Position;
            return true;
        }

        if (math.abs(direction.y) < 1e-4f)
        {
            return false;
        }
        float distance = (campCentre.y - cursorInput.rayOrigin.y) / direction.y;
        if (distance < 0f)
        {
            return false;
        }
        groundPoint = cursorInput.rayOrigin + direction * distance;
        return true;
    }

    // Raycasts every zone corner once per camp centre (1764 rays at half-size 20), never per frame.
    private static void RefreshCornerHeightsIfStale(ref BuildPreview preview, DynamicBuffer<BuildGridCornerHeight> cornerHeights,
        float3 campCentre, bool hasPhysicsWorld, in CollisionWorld collisionWorld, CollisionFilter groundFilter)
    {
        int halfSizeCells = ConstGameData.Building.CAMP_ZONE_HALF_SIZE_CELLS;
        int cornersPerSide = BuildGridMath.ZoneCornersPerSide(halfSizeCells);
        bool cacheIsCurrent = preview.hasCornerHeights
            && preview.cornerHeightsCampCentre.Equals(campCentre)
            && (preview.cornerHeightsFromPhysics || !hasPhysicsWorld)
            && cornerHeights.Length == cornersPerSide * cornersPerSide;
        if (cacheIsCurrent)
        {
            return;
        }

        float cellSize = ConstGameData.Building.CELL_SIZE_METRES;
        float probeHalfHeight = ConstGameData.Building.GROUND_PROBE_HALF_HEIGHT_METRES;
        int2 zoneCentreCell = BuildGridMath.WorldToCell(campCentre, cellSize);
        cornerHeights.ResizeUninitialized(cornersPerSide * cornersPerSide);
        for (int cornerZ = 0; cornerZ < cornersPerSide; cornerZ++)
        {
            for (int cornerX = 0; cornerX < cornersPerSide; cornerX++)
            {
                int2 cornerCoordinate = new int2(cornerX, cornerZ);
                float cornerHeight = campCentre.y;
                if (hasPhysicsWorld)
                {
                    float3 corner = BuildGridMath.ZoneCornerWorldPosition(cornerCoordinate, zoneCentreCell, halfSizeCells, cellSize, campCentre.y);
                    RaycastInput groundRay = new RaycastInput
                    {
                        Start = corner + new float3(0f, probeHalfHeight, 0f),
                        End = corner - new float3(0f, probeHalfHeight, 0f),
                        Filter = groundFilter
                    };
                    if (collisionWorld.CastRay(groundRay, out Unity.Physics.RaycastHit groundHit))
                    {
                        cornerHeight = groundHit.Position.y;
                    }
                }
                cornerHeights[BuildGridMath.ZoneCornerIndex(cornerCoordinate, halfSizeCells)] = new BuildGridCornerHeight { height = cornerHeight };
            }
        }

        preview.zoneCentreCell = zoneCentreCell;
        preview.hasCornerHeights = true;
        preview.cornerHeightsFromPhysics = hasPhysicsWorld;
        preview.cornerHeightsCampCentre = campCentre;
        preview.cornerHeightsVersion++;
    }
}
