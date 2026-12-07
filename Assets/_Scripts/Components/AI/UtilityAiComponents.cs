using Unity.Entities;
using Unity.Mathematics;
using Unity.Collections;
using Unity.Rendering;


public struct UtilityBrain : IComponentData, IEnableableComponent
{
    public UnitType unitType;
}
public struct PlayerUnitBrain : IComponentData, IEnableableComponent { }


public struct ActionRequest : IComponentData, IEnableableComponent { }
public struct ActionInterruptRequest : IComponentData, IEnableableComponent { }


// Inline capacities are sized to the measured live length (Citizen Entity Layout M2, 2026-12-07); 0 = always on the heap.
[InternalBufferCapacity(4)]
public struct UtilityActions : IBufferElementData
{
    public Entity targetEntity;
    public float3 targetPosition;     // raw position target (valid only when hasTargetPosition)
    public ActionType actionType;
    public int priority;
    public float totalUtility;
    public int actionDefIndex;
    public bool isPlayerOrdered;
    public bool hasTargetPosition;    // explicit flag — float3.zero is a legal position
}


public struct StateMachine : IComponentData
{
    public ActionType    action;
    public BehaviorType  activeBehavior;
    public Entity        targetEntity;
    public float3        targetPosition;     // raw position target (valid only when hasTargetPosition)
    public bool          hasTargetPosition;  // Approach paths here when targetEntity is Null
    public BehaviorPhase currentPhase;
    public int           CurrentCommandIndex;
    public float         CommandTimer;
    public StanceType    currentStance;    // written by Approach command; read by locomotion system
    public float         LoopTimer;        // wall time since behavior start; survives blocking commands (CommandTimer doesn't)
    public ushort        LoopIterations;   // LoopUntil jump-back count; hard cap guard

    // Preemption — WinnerSelection never clobbers a live behavior; it writes pending fields and
    // BehaviorInterruptSystem (same frame, before execution) runs interruptionCleanup then swaps.
    public int           activePriority;   // priority of the selection that started activeBehavior; player orders = int.MaxValue
    public ActionType    pendingAction;    // pendingBehavior != None marks a pending preemption
    public BehaviorType  pendingBehavior;
    public Entity        pendingTarget;
    public float3        pendingTargetPosition;
    public bool          pendingHasTargetPosition;
    public int           pendingPriority;
}

// Internal Context

public struct Awareness : IComponentData
{
    public float range;
}
// value is rolled at runtime by PersonalityRollSystem from baseValue ± variance (never in the baker).
[InternalBufferCapacity(0)]
public struct PersonalityAttributes : IBufferElementData
{
    public PersonalityTypes personality;
    public float value;
    public float baseValue;
    public float variance;
}
// Enabled at bake and on pool reuse; PersonalityRollSystem rolls the traits and disables it.
public struct PersonalityRollPending : IComponentData, IEnableableComponent { }
[InternalBufferCapacity(0)]
public struct Motivation : IBufferElementData // Shared and Common
{
    public NeedType needType;           // drives curve + spatial hash key (Interaction mode)
    public float    value;              // current urgency [-100, 100]
    public float    decayRate;          // units per second
}
public struct Faction : IComponentData
{
    public FactionType factionType;
}
[InternalBufferCapacity(0)]
public struct AttackFaction : IBufferElementData
{
    public FactionType faction;
}
[InternalBufferCapacity(4)]
public struct ThreatEntry : IBufferElementData
{
    public Entity attackerEntity;
    public float  threatScore;       // cumulative damage received from this attacker
    public float  reactionDelay;     // counts down to 0 before fight-back activates
    public float  staleTimer;        // refreshed on each hit; entry is removed once it reaches 0
}
[InternalBufferCapacity(0)]
public struct RecentWaypoint : IBufferElementData
{
    public Entity entity;
}
[InternalBufferCapacity(0)]
public struct RecentInteraction : IBufferElementData
{
    public Entity entity;
    public float  cooldownEndTime;   // ElapsedTime when this cooldown expires
}


// World Context
public struct Interaction : IComponentData, IEnableableComponent
{
    public ActionType action;
}

[MaterialProperty("_IsInteractable")]
public struct InteractableVisual : IComponentData
{
    public float value; // 0 = not interactable, 1 = interactable
}
public struct FactionRegistry : IComponentData
{
    public NativeParallelMultiHashMap<byte, Entity> entities;
}








// Talk invitation written by the RequestSocialResponse behavior command (initiator → target).
// SocialResponseSystem consumes it: accept = invitee's StateMachine is set to Talk targeting the
// initiator (direct when idle, pending fields when busy); decline = invite disabled, the initiator
// exits its WaitTime via the TargetNotEngagedWithSelf qualifier.
public struct SocialInvite : IComponentData, IEnableableComponent
{
    public Entity initiator;
}

[InternalBufferCapacity(0)]
public struct MotivationChangeRequest : IBufferElementData
{
    public NeedType             needType;
    public MotivationChangeType changeType;  // Add: += value (clamped 0–100); Set: = value (clamped 0–100)
    public float                value;
}
public struct SwapBrainRequest : IComponentData, IEnableableComponent
{
    public UnitType newUnit;
}












