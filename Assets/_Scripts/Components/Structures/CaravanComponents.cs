using DotsAnimationToolkit;
using Unity.Entities;
using Unity.Mathematics;

// The drivable caravan (Caravan_System.md). It sits on the same entity as Workstation: parking IS
// making camp, and its Health is the workstation's Health.
public struct Caravan : IComponentData
{
    public float3 boardPointLocalOffset;       // stand here and press E to drive; also where parking puts the player
    public float3 interiorStartLocalOffset;    // a walk-out summon appears here, inside the back doors
    public float3 tailgateEdgeLocalOffset;     // ...walks to here
    public float3 hopLandingLocalOffset;       // ...and hops down to here
    public float3 smokeBurstSpawnLocalOffset;  // a smoke-burst summon appears here, inside the cloud
    public float3 chimneyTopLocalOffset;
}

// Which VehicleProfileSO drives this entity: its numbers live in the VehicleLibrary blob (CV-D18).
public struct Vehicle : IComponentData
{
    public VehicleType vehicleType;
}

public struct CaravanDriveState : IComponentData
{
    public float forwardSpeed;            // metres per second along the heading; the caravan has no reverse
    public float headingDegrees;          // the direction it is travelling; the body turns after it
    public float headingTurnVelocity;     // SmoothDampAngle's velocity, degrees per second
    public float yawRateDegrees;          // how fast the body turned this frame, for the presenter's lean
    public float steerInput;              // -1..1, the front axle's yaw (heading ahead of the body)
    public Direction facing;              // which of the eight views the body shows; picks the seat/puller offsets
    public VehicleGait pullerGait;        // what the puller should be playing, from speed
    public float wheelSpinRadians;        // accumulated rolling angle, wrapped to one turn
    public float pitchRadians;            // nose-up tilt that follows the ground slope under the wheelbase
    public float rollRadians;             // right-side-up tilt that follows the ground across the track
}

// Exactly one of CaravanDriving / CaravanParked is enabled once CaravanLinkSystem has run.
public struct CaravanDriving : IComponentData, IEnableableComponent
{
    public Entity driver;
}

public struct CaravanParked : IComponentData, IEnableableComponent { }

// The doors a summon leaves through (CV-D20). CaravanExitSequenceSystem overrides their zones while it plays.
public struct CaravanSummonExitDoor : IBufferElementData
{
    public Entity door;
}

public struct CaravanShake : IComponentData
{
    public float remainingSeconds;
    public float amplitude;
    public CaravanShakeKind kind;
}

// Counters the presenter compares against its last-seen value, so a one-off effect never needs an event entity.
public struct CaravanPresentationEvents : IComponentData
{
    public int smokeBurstCount;
}

// One row per unit hit recently, so a unit dragged along the bumper isn't hit every frame.
public struct CaravanRecentHit : IBufferElementData
{
    public Entity unit;
    public double hitTime;
}

public struct CaravanExitTuning : IComponentData
{
    public float walkOutSeconds;
    public float hopSeconds;
    public float hopArcHeight;
    public float shakeBeforeBurstSeconds;
    public float shakeBeforeBurstAmplitude;
    public float burstShakeSeconds;
    public float burstShakeAmplitude;
    public float smokeCoverDelaySeconds;   // burst → unit appears, once the cloud hides the spot
    public float smokeLingerSeconds;
}

// Enabled while a finished summon is leaving the caravan; the summon queue holds its next build until it ends (CV-Q3).
public struct CaravanExitSequence : IComponentData, IEnableableComponent
{
    public CaravanExitStyle style;
    public UnitType unitType;
    public float elapsedSeconds;
    public bool unitReleased;
}

public struct CaravanChimneySmoking : IComponentData, IEnableableComponent { }

// Enabled while Health is 0 (CV-D13): no driving or summoning until wood repairs it. A broken caravan is never death
// or a loss (PlayerCombat PC-D4); only the player reaching 0 hearts is (PlayerDeathSystem).
public struct CaravanBroken : IComponentData, IEnableableComponent { }

// On a summoned unit (or the player leaving the workstation) while it walks out of the back and hops down. Added at
// spawn or dismount, removed on landing; a summon only takes its rally move order once it is on the ground.
public struct CaravanExitWalker : IComponentData
{
    public Entity caravan;                // set for the player only: holds the back doors open until they land
    public float3 interiorPoint;
    public float3 tailgatePoint;
    public float3 landingPoint;
    public float walkOutSeconds;
    public float hopSeconds;
    public float hopArcHeight;
    public float elapsedSeconds;
}
