using UnityEngine;
using UnityEngine.Serialization;

[CreateAssetMenu(fileName = "Item", menuName = "Items/Item")]
public class ItemSO : ScriptableObject
{
    [SearchableEnum] public ItemType     itemType;
    [SearchableEnum] public ItemCategory category;

    [Header("Weapon")]
    [Tooltip("Attack this weapon enables when wielded. Damage / range / timing live on the AttackSO.")]
    [SearchableEnum] public DamageSource weaponAttack;

    [Tooltip("A melee weapon (torch, pitchfork): while a unit holds it, its melee swings use Weapon Attack instead of the unit's own attack.")]
    public bool meleeUsesWeaponAttack;

    [Tooltip("Optional on-hit effect (poison, fire, etc). Leave None for vanilla damage.")]
    [SearchableEnum] public EffectType onHitEffect;

    [Header("Consumable")]
    [Tooltip("Effect applied when the item is consumed. EffectSO carries value / behaviours.")]
    [SearchableEnum] public EffectType consumeEffect;

    [Header("Pickup")]
    [Tooltip("How close the unit must be to pick up / consume the item.")]
    public float pickupRange = 1.5f;

    [Tooltip("Seconds spent picking up / consuming.")]
    public float consumeDuration = 1f;

    [Tooltip("Base desirability of seeking this item; scales the awareness utility.")]
    public float baseUtility = 1f;

    [Header("Throw")]
    [Tooltip("How fast the item travels when thrown (units/sec).")]
    public float throwSpeed = 10f;

    [Tooltip("Initial upward velocity when thrown (controls arc height).")]
    public float throwArc = 4f;

    [Tooltip("Damage dealt to a health entity when the thrown item hits it.")]
    public int throwDamage = 10;

    [Tooltip("Scales ragdoll violence when this item kills on impact. 1 = baseline (sword). 2+ = heavy/explosive.")]
    public float throwRagdollForce = 1f;

    [Tooltip("Direct upward launch velocity (units/s) when this item kills on impact. 0 = no arc.")]
    public float throwLaunchForceY = 0f;

    [Tooltip("Direct sideways launch velocity (units/s) when this item kills on impact. 0 = no drift.")]
    public float throwLaunchForceX = 0f;

    [Header("AI Ranged")]
    [Tooltip("AI units throw or shoot this only when the target is at least this far away.")]
    [FormerlySerializedAs("aiThrowMinRange")]
    public float aiRangedMinRange = 0f;
    [Tooltip("AI units throw or shoot this only when the target is within this range. 0 = AI never throws or shoots it.")]
    [FormerlySerializedAs("aiThrowMaxRange")]
    public float aiRangedMaxRange = 0f;
    [Tooltip("Whether the AI throws this item (it leaves the hand) or shoots a projectile from it.")]
    public RangedKind rangedKind = RangedKind.None;
    [Tooltip("Bullet speed in m/s. Shoot only.")]
    public float projectileSpeed = 0f;
    [Tooltip("Seconds between this weapon's shots or throws.")]
    public float rangedCooldownSeconds = 0f;
    [Tooltip("Weapon grab picks the highest value; gun > rock.")]
    public float aiWeaponValue = 0f;
    [Tooltip("Projectile spawned on a shot. Shoot only; baked into the ItemProjectilePrefab buffer because a prefab cannot live in a blob.")]
    public GameObject projectilePrefab;
    [Tooltip("Seconds the unit visibly winds up (swell + flash) before releasing. 0 = the WindUp command's FloatParam.")]
    public float aiWindUpSeconds = 0f;

    [Header("Player gun")]
    [Tooltip("Rounds per magazine for the player. Pistol 6, blunderbuss 1, rifle 1.")]
    public int magazineSize;
    [Tooltip("Seconds the player's reload takes. Pistol 0.9, blunderbuss 1.4, rifle 1.6.")]
    public float reloadSeconds;
    [Tooltip("Seconds between the player's shots. Separate from the AI's rangedCooldownSeconds.")]
    public float playerFireCooldownSeconds;
    [Tooltip("Projectiles per shot. Blunderbuss 7; 1 otherwise.")]
    public int pelletCount;
    [Tooltip("Half of the pellet spread cone in degrees. Blunderbuss 18.")]
    public float spreadHalfAngleDegrees;
    [Tooltip("Resource the player spends as ammo.")]
    public ResourceType ammoResource;
    [Tooltip("Damage source of the player's normal shot.")]
    public DamageSource playerAttack;
    [Tooltip("Rifle aim lines start this wide (half angle, degrees).")]
    public float aimLinesStartHalfAngleDegrees;
    [Tooltip("Seconds the rifle aim lines take to close to the power-shot angle.")]
    public float aimLinesCloseSeconds;
    [Tooltip("Damage source of the rifle's power shot.")]
    public DamageSource powerShotAttack;
    [Tooltip("Aim lines at or below this half angle (degrees) count as a power shot.")]
    public float powerShotMaxHalfAngleDegrees;
    [Tooltip("How far the player's projectile travels. Blunderbuss 7; pistol and rifle about 25.")]
    public float playerProjectileRange;
}
