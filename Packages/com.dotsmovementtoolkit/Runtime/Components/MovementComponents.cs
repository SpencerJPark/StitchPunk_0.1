using Unity.Entities;
using Unity.Mathematics;

namespace DotsMovementToolkit
{
    public struct Movement : IComponentData, IEnableableComponent
    {
        public float moveSpeed;
        public float runSpeed;
        public float rotationSpeed;
        public float3 targetPosition;
        public bool isMoving;
        public bool isRunning;
        // Crowd-tier units: no collider cast and no turn check; a step that would end in a nav-grid wall cell is refused instead.
        public bool usesNavGridCollisionOnly;
    }

    public struct Gravity : IComponentData, IEnableableComponent
    {
        public float fallSpeed;
        public float verticalVelocity;
        // Distance from entity origin down to the floor contact point.
        // 0 for units (origin at feet). Set to half-height for center-origin meshes (e.g. 0.5 for a 1x1x1 cube).
        public float groundOffset;
        // Set by UnitGravitySystem each frame. Read by ThrownItemSystem to stop horizontal movement on landing.
        public bool isGrounded;
        // Last position this entity stood on ground; UnitGravitySystem returns it there if it ever falls through the floor.
        public float3 lastGroundedPosition;
        public bool   hasLastGroundedPosition;
        // Host-written level of detail: a grounded unit probes the ground only every Nth update (staggered by entity).
        // 0 and 1 both mean every update. A unit in the air always probes.
        public byte   groundProbeEveryNthUpdate;
        // Ground slope at the last probe (rise per metre, in 64ths), so a walker follows it between probes. They fill the struct's two spare bytes.
        public sbyte  groundRisePerMetreAlongXInSixtyFourths;
        public sbyte  groundRisePerMetreAlongZInSixtyFourths;
    }

    public struct SetupUnitMoverDefaultPosition : IComponentData {
    }

    // Horde Components
    public struct HordeMembership : IComponentData, IEnableableComponent
    {
        public int hordeId;
        public Entity hordeEntity;
        public float2 formationOffset;
        public int priority;
    }

    public struct Horde : IComponentData
    {
        public int hordeId;
        public float3 targetPosition;
        public Entity targetEntity;
        public int flowFieldIndex;
        public int memberCount;
        public bool isActive;
        public bool needsPathUpdate;
        // Controls how members arrange around the horde's targetPosition.
        // Offsets are computed by FormationOffsetSystem and stored in HordeMembership.formationOffset.
        public FormationType formationType;
    }

    [InternalBufferCapacity(16)]
    public struct HordeMemberBuffer : IBufferElementData
    {
        public Entity memberEntity;
    }
}
