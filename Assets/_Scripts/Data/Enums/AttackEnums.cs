public enum DamageSource   // was AttackType — attack + environmental damage origins
{
    None,
    Instant,
    Punch,
    Claw,
    Throw,
    Kick,
    Slash,
    Stab,
    Swing,
    ShootOneHand,
    ShootTwoHand,
    Explode,
    // v2 environmental — sourceless / non-attack damage origins
    Fall,
    Hazard,
    Burn,
    Drown,
    Vehicle,   // run over by the caravan (CaravanCrashSystem)
    // Player combat (PlayerCombat_System.md §4): one value per stat set, because the attack library is indexed by DamageSource.
    SwordCombo1, SwordCombo2, SwordCombo3, SwordHeavy, PistolShot, BlunderbussPellet, RifleShot, RiflePowerShot,
}

public enum DamageBehaviour // attack effect behaviour
{
    None,
    SinlgeTarget,
    AreaOfEffect,
    Cone,
    Line,
    Chain,
}