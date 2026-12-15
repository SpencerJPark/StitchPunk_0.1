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

        foreach ((
            RefRO<PlayerBuildMode> buildMode,
            RefRO<BuildCursorInput> cursorInput,
            RefRW<BuildPreview> preview,
            DynamicBuffer<BuildPreviewFootprintCell> footprintBuffer,
            DynamicBuffer<BuildOverlayCell> overlayBuffer)
            in SystemAPI.Query<
                RefRO<PlayerBuildMode>,
                RefRO<BuildCursorInput>,
                RefRW<BuildPreview>,
                DynamicBuffer<BuildPreviewFootprintCell>,
                DynamicBuffer<BuildOverlayCell>>()
            .WithAll<Player>())
        {
            footprintBuffer.Clear();
            overlayBuffer.Clear();
            preview.ValueRW.hasPreview = false;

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
            int2 footprintSize = library.definitions[selectedIndex].footprintCells;
            int quarterTurns = BuildGridMath.NormalizeQuarterTurns(buildMode.ValueRO.rotationQuarterTurns);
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
                bool cellValid = cellState == BuildCellState.Free;
                isValid &= cellValid;
                if (cellValid)
                {
                    ghostHeight = hasValidHeight ? math.max(ghostHeight, groundHeight) : groundHeight;
                    hasValidHeight = true;
                }
                footprintBuffer.Add(new BuildPreviewFootprintCell { cell = footprintCells[cellIndex], isValid = cellValid });
            }

            int2 overlayOriginCell = BuildGridMath.WorldToCell(groundPoint, ConstGameData.Building.CELL_SIZE_METRES)
                - ConstGameData.Building.OVERLAY_WINDOW_CELLS / 2;
            FillOverlay(overlayBuffer, overlayOriginCell, footprintBuffer, zoneCentre, in occupiedCells,
                hasPhysicsWorld, in collisionWorld, groundFilter, obstructionFilter);

            preview.ValueRW.definitionIndex = selectedIndex;
            preview.ValueRW.originCell = originCell;
            preview.ValueRW.rotationQuarterTurns = quarterTurns;
            preview.ValueRW.isValid = isValid;
            preview.ValueRW.ghostPosition = BuildGridMath.FootprintCentre(originCell, rotatedSize, ConstGameData.Building.CELL_SIZE_METRES, ghostHeight);
            preview.ValueRW.ghostRotation = BuildGridMath.RotationForQuarterTurns(quarterTurns);
            preview.ValueRW.overlayOriginCell = overlayOriginCell;
            preview.ValueRW.overlayWindowCells = ConstGameData.Building.OVERLAY_WINDOW_CELLS;
            preview.ValueRW.hasPreview = true;
        }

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

    private static void FillOverlay(DynamicBuffer<BuildOverlayCell> overlayBuffer, int2 overlayOriginCell,
        DynamicBuffer<BuildPreviewFootprintCell> footprintBuffer, float3 zoneCentre, in NativeHashSet<int2> occupiedCells,
        bool hasPhysicsWorld, in CollisionWorld collisionWorld, CollisionFilter groundFilter, CollisionFilter obstructionFilter)
    {
        int windowCells = ConstGameData.Building.OVERLAY_WINDOW_CELLS;
        for (int cellZ = 0; cellZ < windowCells; cellZ++)
        {
            for (int cellX = 0; cellX < windowCells; cellX++)
            {
                float groundHeight;
                BuildCellState cellState = BuildCellValidation.EvaluateCell(overlayOriginCell + new int2(cellX, cellZ), zoneCentre,
                    in occupiedCells, hasPhysicsWorld, in collisionWorld, groundFilter, obstructionFilter, out groundHeight);
                overlayBuffer.Add(new BuildOverlayCell { state = cellState, groundHeight = groundHeight });
            }
        }

        for (int footprintIndex = 0; footprintIndex < footprintBuffer.Length; footprintIndex++)
        {
            int2 local = footprintBuffer[footprintIndex].cell - overlayOriginCell;
            if (local.x < 0 || local.y < 0 || local.x >= windowCells || local.y >= windowCells)
            {
                continue;
            }
            BuildOverlayCell overlayCell = overlayBuffer[local.y * windowCells + local.x];
            overlayCell.state = footprintBuffer[footprintIndex].isValid ? BuildCellState.FootprintValid : BuildCellState.FootprintBlocked;
            overlayBuffer[local.y * windowCells + local.x] = overlayCell;
        }
    }
}
