using UnityEngine;
using UnityEngine.Serialization;

[CreateAssetMenu(fileName = "Attack", menuName = "Units/Attack")]
public class AttackSO : ScriptableObject
{
    [Tooltip("Attack Name")]
    [FormerlySerializedAs("attackType")]
    [SearchableEnum] public DamageSource damageSource;

    [FormerlySerializedAs("attackEffect")] [Tooltip("Damage Behaviour")]
    [SearchableEnum] public DamageBehaviour damageBehaviour;

    [Tooltip("Damage dealt to target(s)")]
    public int damageAmount;

    [Tooltip("How close to perform attack")]
    public float range;

    [Header("Ragdoll Profile")]
    [Tooltip("Optional shared ragdoll response. When assigned, its values are flattened into the " +
             "AttackBlob at bake and the inline ragdoll/launch fields below are IGNORED. Leave null " +
             "to author this attack's response inline.")]
    public RagdollProfileSO ragdollProfile;

    [Tooltip("Scales ragdoll violence on kill. 1 = baseline (sword). 0.5 = weak/glancing. 2+ = heavy/explosive.")]
    public float ragdollForce = 1f;

    [Header("Launch Arc")]
    [Tooltip("Direct upward launch velocity (units/s). 0 = no arc. 5 = solid knock-up. 15+ = explosive.")]
    public float launchForceY = 0f;

    [Tooltip("Direct sideways launch velocity (units/s), away from attacker. 0 = no sideways drift.")]
    public float launchForceX = 0f;

    [Header("Hit Timing")]
    [Tooltip("Fallback/timeout only: the swing's clip fires damage on its authored 'Attack' anim event " +
             "(AttackRequestSystem, Action layer). This is the timer used only when the clip has no Attack " +
             "event, and the timeout ceiling when it does — keep it comfortably above the event's real time " +
             "so the event decides, not this timer. Temporary: deleted once every attack clip has an Attack event.")]
    public float hitTime = 0.3f;

    [Header("Attack Rate")]
    [Tooltip("Seconds between swings. Game feel, not clip sync — no longer required to be >= hitTime.")]
    public float cooldown = 1f;

    [Header("Player Combat")]
    [Tooltip("Metres a non-lethal hit shoves the victim (PlayerCombat §3.1). 0 = none.")]
    public float hitPushDistance = 0.25f;

    [Tooltip("Parry cannot stop this attack; its wind-up flashes red (PlayerCombat §3.4).")]
    public bool unparryable = false;

    [Tooltip("Half hearts one hit costs the player. 0 = the player's own setting, a whole heart.")]
    [Min(0)] public int halfHeartsFromPlayer = 0;
}
