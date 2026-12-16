using Unity.Entities;
using Unity.Mathematics;

public struct PlayerCombatSettings : IComponentData
{
    public float comboChainWindowSeconds, heavyChargeStartSeconds, heavyChargeFullSeconds;
    public float swordAssistRange, swordAssistHalfAngleDegrees, swordArcHalfAngleDegrees, lungeDistance, heavyLungeDistance, lungeSeconds;
    public float parryWindowSeconds, parryRecoverySeconds, parryFrontHalfAngleDegrees, staggerSeconds, parryMarkSeconds, bulletDeflectSpeedMultiplier;
    public int   halfHeartsPerHit, halfHeartsPerHeal;
    public float hurtInvulnerableSeconds, bandageChannelSeconds, deathToGameOverSeconds;
    public float gunAssistHalfAngleDegrees, scopedMoveSpeedMultiplier, onFootOrderRange;
}
// inputs (routed by PlayerInputManager)
public struct AttackHeldPlayerInput      : IComponentData, IEnableableComponent { public float heldSeconds; }
public struct OnAttackReleasedPlayerInput: IComponentData, IEnableableComponent { public float heldSeconds; }
public struct FireHeldPlayerInput        : IComponentData, IEnableableComponent { public float heldSeconds; }
public struct OnFireReleasedPlayerInput  : IComponentData, IEnableableComponent { public float heldSeconds; }
public struct OnFirePressedPlayerInput   : IComponentData, IEnableableComponent { }
public struct ScopePlayerInput           : IComponentData, IEnableableComponent { }
public struct OnParryPlayerInput         : IComponentData, IEnableableComponent { }
public struct OnReloadPlayerInput        : IComponentData, IEnableableComponent { }
public struct BandageHeldPlayerInput     : IComponentData, IEnableableComponent { public float heldSeconds; }
public struct CommandLayerPlayerInput    : IComponentData, IEnableableComponent { }
public struct OnOrderPlayerInput         : IComponentData, IEnableableComponent { public QuickCommandType command; }
public struct OnSquadSelectPlayerInput   : IComponentData, IEnableableComponent { public int squadIndex; public int cycleDelta; } // squadIndex 0 = use cycleDelta
public struct PlayerAimPoint             : IComponentData { public float3 worldPoint; public bool hasCursorPoint; }       // KBM cursor / scope point on the ground
// state
public struct PlayerMeleeCombo   : IComponentData { public byte step; public float chainWindowRemaining; public bool charging; public float chargeSeconds; }
public struct PlayerMeleeArcSwing: IComponentData, IEnableableComponent { public DamageSource damageSource; public float3 direction; public float elapsed; public bool hitFired; }
public struct PlayerLunge        : IComponentData, IEnableableComponent { public float3 direction; public float distance; public float elapsed; public float duration; public float restoreMoveSpeed; }
public struct PlayerParry        : IComponentData, IEnableableComponent { public float elapsed; }
public struct ParryLanded        : IComponentData, IEnableableComponent { public Entity attacker; }
public struct HurtInvulnerable   : IComponentData, IEnableableComponent { public float remaining; }
public struct PlayerDeath        : IComponentData, IEnableableComponent { public float elapsed; }
// Also runs while eating: spending says whether a Bandage or Food goes.
public struct PlayerBandageChannel : IComponentData, IEnableableComponent { public float elapsed; public ResourceType spending; }
public struct PlayerArsenal      : IComponentData, IPersist { public bool hasPistol, hasBlunderbuss, hasRifle; public ItemType equippedGun; }
public struct PlayerGunMagazines : IComponentData, IPersist { public int pistolLoaded, blunderbussLoaded, rifleLoaded; }
public struct PlayerReload       : IComponentData, IEnableableComponent { public ItemType gun; public float remaining; }
public struct PlayerGunCooldown  : IComponentData, IEnableableComponent { public float remaining; }
public struct PlayerRifleCharge  : IComponentData, IEnableableComponent { public float elapsed; }
