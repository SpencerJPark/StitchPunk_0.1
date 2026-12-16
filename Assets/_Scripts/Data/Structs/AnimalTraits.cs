// One animal kind's numbers. Values live in ConstGameData.Wildlife.TraitsOf.
public struct AnimalTraits
{
    public float walkSpeed;
    public float runSpeed;
    public float sightMetres;         // starts watching anything that could hurt it
    public float fleeMetres;          // runs (prey), or where a predator notices the player
    public float wanderMetres;        // how far it strays from its home spot
    public float restSecondsMin;
    public float restSecondsMax;
    public float strideMetres;        // one hop or step
    public float hopMetres;           // how high a running step lifts the body
    public float biteMetres;
    public int biteDamage;            // to anyone but the player, who always loses half hearts by their own rules
    public float extraHitRadiusMetres;// for an animal drawn wider than a person, or bullets fly through its body
    public int foodAmount;           // what the carcass gives
    public int groupSizeMin;
    public int groupSizeMax;
    public int groupsNearPlayer;
}
