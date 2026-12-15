using DotsMovementToolkit;
using Unity.Burst;
using Unity.Entities;
using Unity.Transforms;

// Cancels this frame's step for a unit under HitStop (PlayerCombat_System §3.1) by snapping LocalTransform back
// to LocalToWorld, which TransformSystemGroup last wrote before UnitMoverSystem ran. Nothing is stored and
// Movement.targetPosition is never touched, so an AI's destination survives the stop; isMoving also stays as the
// mover left it, so the locomotion clip is not swapped for idle under the frozen pose.
// HitPushSystem already suppresses its shove during HitStop; running before it keeps that ordering explicit.
[BurstCompile]
[UpdateInGroup(typeof(MovementExecutionSystemGroup))]
[UpdateAfter(typeof(UnitMoverSystem))]
[UpdateBefore(typeof(HitPushSystem))]
[RequireMatchingQueriesForUpdate]
public partial struct HitStopMovementFreezeSystem : ISystem
{
    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        state.Dependency = new HitStopMovementFreezeJob().ScheduleParallel(state.Dependency);
    }
}

// HitStop as WithAll is an enabled filter: the hundreds of units carrying it disabled are skipped per chunk.
// WithNone(Parent): LocalToWorld equals LocalTransform only for root entities.
[BurstCompile]
[WithAll(typeof(HitStop))]
[WithNone(typeof(Parent))]
public partial struct HitStopMovementFreezeJob : IJobEntity
{
    public void Execute(ref LocalTransform unitTransform, in LocalToWorld unitLocalToWorld)
    {
        unitTransform.Position = unitLocalToWorld.Position;
        unitTransform.Rotation = unitLocalToWorld.Rotation;
    }
}
