using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace DotsMovementToolkit
{
// Computes per-member formation offsets based on each Horde's FormationType and
// writes them to HordeMembership.formationOffset. Also updates FlowFieldFollower.targetPosition
// so each member steers toward its personal formation slot rather than the shared horde target.
//
// Runs before PathfindingCoordinatorSystem so offsets are fresh when the follower system runs.
[BurstCompile]
[UpdateInGroup(typeof(MovementCoordinatorSystemGroup))]
public partial struct FormationOffsetSystem : ISystem
{
    private ComponentLookup<HordeMembership>   membershipLookup;
    private ComponentLookup<FlowFieldFollower> followerLookup;

    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        membershipLookup = state.GetComponentLookup<HordeMembership>(false);
        followerLookup   = state.GetComponentLookup<FlowFieldFollower>(false);
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        membershipLookup.Update(ref state);
        followerLookup.Update(ref state);

        FormationOffsetJob formationOffsetJob = new FormationOffsetJob
        {
            membershipLookup = membershipLookup,
            followerLookup   = followerLookup,
        };
        // Single-threaded Schedule: members are written through lookups, so no parallel writes.
        state.Dependency = formationOffsetJob.Schedule(state.Dependency);
    }

    [BurstCompile]
    private partial struct FormationOffsetJob : IJobEntity
    {
        public ComponentLookup<HordeMembership>   membershipLookup;
        public ComponentLookup<FlowFieldFollower> followerLookup;

        private void Execute(in Horde horde, in DynamicBuffer<HordeMemberBuffer> memberBuffer)
        {
            int count = memberBuffer.Length;
            if (count == 0) return;

            FormationType formation = horde.formationType;
            float3        target    = horde.targetPosition;

            for (int i = 0; i < count; i++)
            {
                Entity member = memberBuffer[i].memberEntity;
                if (!membershipLookup.HasComponent(member)) continue;

                float2 offset = ComputeOffset(formation, i, count);

                HordeMembership membership = membershipLookup[member];
                membership.formationOffset = offset;
                membershipLookup[member] = membership;

                // Shift the FlowFieldFollower's target to the member's personal slot.
                // Line-of-sight and arrival detection in FlowFieldFollowerSystem will
                // steer the unit toward its slot position rather than the shared center.
                if (followerLookup.HasComponent(member)
                    && followerLookup.IsComponentEnabled(member))
                {
                    FlowFieldFollower follower = followerLookup[member];
                    follower.targetPosition = target + new float3(offset.x, 0f, offset.y);
                    followerLookup[member] = follower;
                }
            }
        }
    }

    // Returns a 2D (XZ) offset for member index memberIndex out of memberCount total members.
    private static float2 ComputeOffset(FormationType formation, int memberIndex, int memberCount)
    {
        switch (formation)
        {
            case FormationType.Line:
            {
                // Spread evenly along X, centered on 0.
                float spacing = 1.2f;
                float totalWidth = (memberCount - 1) * spacing;
                float x = memberIndex * spacing - totalWidth * 0.5f;
                return new float2(x, 0f);
            }

            case FormationType.Square:
            {
                int cols = (int)math.ceil(math.sqrt(memberCount));
                int col  = memberIndex % cols;
                int row  = memberIndex / cols;
                float spacing = 1.2f;
                int totalCols = cols;
                int totalRows = (int)math.ceil((float)memberCount / cols);
                float x = col * spacing - (totalCols - 1) * spacing * 0.5f;
                float z = row * spacing - (totalRows - 1) * spacing * 0.5f;
                return new float2(x, z);
            }

            case FormationType.Circle:
            {
                float radius = 0.8f * math.sqrt(memberCount);
                float angle  = memberIndex * (2f * math.PI / memberCount);
                return new float2(math.cos(angle) * radius, math.sin(angle) * radius);
            }

            default: // Blob
                return float2.zero;
        }
    }

    [BurstCompile]
    public void OnDestroy(ref SystemState state) { }
}
}
