using DotsAnimationToolkit;
using Unity.Burst;
using Unity.Entities;

// Shows how full a store is by swapping its shape inside the shared set, so a full and an empty store are still one draw.
[BurstCompile]
[UpdateInGroup(typeof(PlayerResourceSystemGroup))]
[UpdateAfter(typeof(CampStoreSettleSystem))]
public partial struct CampStoreArtSystem : ISystem
{
    private ComponentLookup<ShapeIndexProperty> _shapeIndexLookup;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        _shapeIndexLookup = state.GetComponentLookup<ShapeIndexProperty>(false);
        state.RequireForUpdate<CampStoreArt>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        _shapeIndexLookup.Update(ref state);
        state.Dependency = new CampStoreArtJob { shapeIndexLookup = _shapeIndexLookup }.Schedule(state.Dependency);
    }

    [BurstCompile]
    private partial struct CampStoreArtJob : IJobEntity
    {
        public ComponentLookup<ShapeIndexProperty> shapeIndexLookup;

        private void Execute(in CampStoreArt campStoreArt, in CampStore campStore,
            in DynamicBuffer<ResourceStack> storeRows, in DynamicBuffer<StorageCapacity> capacityRows)
        {
            if (!shapeIndexLookup.TryGetComponent(campStoreArt.artEntity, out ShapeIndexProperty shownShape)) return;

            int storedAmount = 0;
            for (int rowIndex = 0; rowIndex < storeRows.Length; rowIndex++)
            {
                if (storeRows[rowIndex].resourceType == campStore.resourceType) storedAmount = storeRows[rowIndex].amount;
            }

            int capacity = 0;
            for (int rowIndex = 0; rowIndex < capacityRows.Length; rowIndex++)
            {
                if (capacityRows[rowIndex].resourceType == campStore.resourceType) capacity = capacityRows[rowIndex].cap;
            }

            int wantedShapeIndex = campStoreArt.partFullShapeIndex;
            if (storedAmount <= 0) wantedShapeIndex = campStoreArt.emptyShapeIndex;
            else if (storedAmount * 100 >= capacity * ConstGameData.Feedback.STORE_LOOKS_FULL_FROM_PERCENT) wantedShapeIndex = campStoreArt.fullShapeIndex;

            // Written only on a change, so an idle store's chunk is not uploaded again every frame.
            if (shownShape.Value != wantedShapeIndex)
            {
                shapeIndexLookup[campStoreArt.artEntity] = new ShapeIndexProperty { Value = wantedShapeIndex };
            }
        }
    }
}
