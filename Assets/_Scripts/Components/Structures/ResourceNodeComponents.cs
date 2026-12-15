using Unity.Collections;
using Unity.Entities;

// A harvestable world object: tree (Wood), wreckage (ScrapMetal). Corpses are gathered without one —
// any dead non-player unit counts as a one-load Corpse node (CampLoop Phase 4, CL-D26).
public struct ResourceNode : IComponentData
{
    public ResourceType resourceType;
    public int remaining;
    public float harvestSeconds;
    public int loadPerTrip;
}

// What the screen shows about a node (OpenWorldSlice P1b §3a items 1-2). Empty strings = ResourceNodeFeedbackRules defaults by resource type.
public struct ResourceNodePresentation : IComponentData
{
    public FixedString32Bytes nodeName;
    public FixedString32Bytes interactVerb;
    public int fullAmount;
    public float fullScale;
    public float emptyScale;
    // 1 = the node has no HarvestedNodeVisualPart children, so ResourceNodeVisualStepSystem scales the node's own LocalTransform.
    public byte scalesRoot;
}

// The node's placed uniform scale, captured on its first frame, so the visual step multiplies it rather than replacing it.
public struct ResourceNodeRestingScale : IComponentData
{
    public float restingScale;
}
