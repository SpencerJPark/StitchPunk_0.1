using Unity.Entities;
using Unity.Mathematics;

// A tree that is chopped through, topples, then breaks into logs instead of shrinking (OpenWorldSlice OS-D30).
// The same entity's ResourceNode keeps the wood until the chop completes; then remaining drops to 0 (the stump) and the
// wood moves into woodForLogs, which TreeFellingSystem splits across the logs when the topple lands.
public struct TreeFelling : IComponentData
{
    public TreeFellingPhase phase;
    // Chop progress in wood units: the tree fells when this reaches the node's remaining, so a tree takes as long as harvesting it did.
    public float choppedWood;
    public float toppleElapsedSeconds;
    // Planar unit vector pointing away from whoever finished the chop.
    public float3 fallDirection;
    public int woodForLogs;
    public float fallenTrunkLengthMetres;
    public Entity logPrefab;
}

// A log on the ground (or in a zombie's arms) holding a share of a felled tree's wood. Its ResourceNode carries the same
// amount while it lies on the ground; picking it up zeroes remaining so no one else targets it, and woodAmount restores it if dropped.
public struct LogPiece : IComponentData
{
    public int woodAmount;
    // Entity.Null while it lies on the ground.
    public Entity carrier;
}
