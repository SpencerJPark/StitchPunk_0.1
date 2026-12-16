using DotsAnimationToolkit;
using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;

// The smelter's fire glows only while it is smelting, so a starved smelter is visible from across the camp.
[BurstCompile]
[UpdateInGroup(typeof(BuildingsSystemGroup))]
[UpdateAfter(typeof(SmelterSystem))]
public partial struct SmelterArtSystem : ISystem
{
    private ComponentLookup<ShapeThirdColourProperty> _thirdColourLookup;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        _thirdColourLookup = state.GetComponentLookup<ShapeThirdColourProperty>(false);
        state.RequireForUpdate<SmelterArt>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        _thirdColourLookup.Update(ref state);
        state.Dependency = new SmelterArtJob { thirdColourLookup = _thirdColourLookup }.Schedule(state.Dependency);
    }

    [BurstCompile]
    private partial struct SmelterArtJob : IJobEntity
    {
        public ComponentLookup<ShapeThirdColourProperty> thirdColourLookup;

        private void Execute(in SmelterArt smelterArt, in Smelter smelter)
        {
            if (!thirdColourLookup.TryGetComponent(smelterArt.artEntity, out ShapeThirdColourProperty shownColour)) return;

            float4 wantedColour = smelter.cycleTimer > 0f ? smelterArt.litFireColour : smelterArt.coldFireColour;
            if (math.any(shownColour.Value != wantedColour))
            {
                thirdColourLookup[smelterArt.artEntity] = new ShapeThirdColourProperty { Value = wantedColour };
            }
        }
    }
}
