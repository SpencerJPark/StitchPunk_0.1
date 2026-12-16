using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Wheels and blades turn by how much electricity is being made, so a still one is visible from across the camp.
[BurstCompile]
[UpdateInGroup(typeof(BuildingsSystemGroup))]
[UpdateAfter(typeof(PowerGridSystem))]
public partial struct GeneratorSpinSystem : ISystem
{
    private ComponentLookup<LocalTransform> _transformLookup;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        _transformLookup = state.GetComponentLookup<LocalTransform>(false);
        state.RequireForUpdate<GeneratorSpin>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        _transformLookup.Update(ref state);
        state.Dependency = new GeneratorSpinJob { transformLookup = _transformLookup, deltaTime = SystemAPI.Time.DeltaTime }.Schedule(state.Dependency);
    }

    [BurstCompile]
    private partial struct GeneratorSpinJob : IJobEntity
    {
        public ComponentLookup<LocalTransform> transformLookup;
        public float deltaTime;

        private void Execute(in GeneratorSpin spin, in PowerGenerator generator)
        {
            if (generator.currentPerMinute <= 0f || !transformLookup.TryGetComponent(spin.turningPart, out LocalTransform partTransform)) return;
            float turns = generator.currentPerMinute / math.max(spin.fullPerMinute, 0.01f) * ConstGameData.Power.SPIN_TURNS_PER_SECOND_AT_FULL * deltaTime;
            partTransform.Rotation = math.normalize(math.mul(partTransform.Rotation, quaternion.RotateZ(turns * 2f * math.PI)));
            transformLookup[spin.turningPart] = partTransform;
        }
    }
}
