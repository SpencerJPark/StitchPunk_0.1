using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

// List-indexed by definitionIndex (slot == position in BuildingLibrarySO.definitions), unlike the enum-indexed libraries.
[BakingVersion("stitchpunk", 2)]
[WorldSystemFilter(WorldSystemFilterFlags.BakingSystem)]
[UpdateInGroup(typeof(PostBakingSystemGroup))]
public partial struct BuildingLibraryBakingSystem : ISystem
{
    private const int MAX_FIXED_STRING_CHARACTERS = 60;

    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<BuildingLibraryReference>();
    }

    public void OnUpdate(ref SystemState state)
    {
        BuildingLibrarySO librarySO = null;
        foreach (RefRO<BuildingLibraryReference> reference in SystemAPI.Query<RefRO<BuildingLibraryReference>>())
        {
            librarySO = reference.ValueRO.library.Value;
            break;
        }

        if (librarySO == null) return;

        int slotCount = librarySO.definitions != null ? librarySO.definitions.Length : 0;

        using BlobBuilder builder = new BlobBuilder(Allocator.Temp);
        ref BuildingLibraryBlob root = ref builder.ConstructRoot<BuildingLibraryBlob>();
        BlobBuilderArray<BuildingDefinitionBlob> definitionsBuilder = builder.Allocate(ref root.definitions, slotCount);

        for (int slot = 0; slot < slotCount; slot++)
        {
            BuildingDefinitionSO definition = librarySO.definitions[slot];
            if (definition != null)
            {
                definitionsBuilder[slot].buildingId = ToFixedString(definition.buildingId);
                definitionsBuilder[slot].displayName = ToFixedString(definition.displayName);
                definitionsBuilder[slot].footprintCells = new int2(
                    math.max(1, definition.footprintCells.x),
                    math.max(1, definition.footprintCells.y));

                definitionsBuilder[slot].placement = definition.placement;

                int costLineCount = definition.cost != null ? definition.cost.Length : 0;
                BlobBuilderArray<BuildingCostBlob> costBuilder =
                    builder.Allocate(ref definitionsBuilder[slot].cost, costLineCount);
                for (int costIndex = 0; costIndex < costLineCount; costIndex++)
                {
                    costBuilder[costIndex].resourceType = definition.cost[costIndex].resourceType;
                    costBuilder[costIndex].amount = definition.cost[costIndex].amount;
                }
            }
            else
            {
                definitionsBuilder[slot].buildingId = default;
                definitionsBuilder[slot].displayName = default;
                definitionsBuilder[slot].footprintCells = new int2(1, 1);
                builder.Allocate(ref definitionsBuilder[slot].cost, 0);
            }
        }

        BlobAssetReference<BuildingLibraryBlob> blobRef =
            builder.CreateBlobAssetReference<BuildingLibraryBlob>(Allocator.Persistent);

        foreach (RefRW<BuildingLibrary> holder in SystemAPI.Query<RefRW<BuildingLibrary>>())
        {
            if (holder.ValueRO.library.IsCreated)
                holder.ValueRW.library.Dispose();

            holder.ValueRW.library = blobRef;
        }
    }

    public void OnDestroy(ref SystemState state)
    {
        foreach (RefRW<BuildingLibrary> holder in SystemAPI.Query<RefRW<BuildingLibrary>>())
        {
            if (holder.ValueRO.library.IsCreated)
                holder.ValueRW.library.Dispose();
        }
    }

    private static FixedString64Bytes ToFixedString(string text)
    {
        string safeText = text ?? "";
        if (safeText.Length > MAX_FIXED_STRING_CHARACTERS)
            safeText = safeText.Substring(0, MAX_FIXED_STRING_CHARACTERS);
        return new FixedString64Bytes(safeText);
    }
}
