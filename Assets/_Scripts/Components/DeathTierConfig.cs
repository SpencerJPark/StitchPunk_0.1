using Unity.Entities;

// Singleton: how many real toolkit ragdolls may be live at once; deaths past it take the baked death clip.
public struct DeathTierConfig : IComponentData
{
    public int maxLiveRagdolls;
}

// This unit's death went to the baked tier: no real ragdoll, the baked clip plus the fake root arc instead.
public struct BakedDeath : IComponentData, IEnableableComponent { }

// DeathTierSelectionSystem has already ruled on this death; a refused real ragdoll is the only reason to look again.
public struct DeathTierDecided : IComponentData, IEnableableComponent { }

// Death clip keys "Death_<direction>_<variant>" at index direction * 3 + variant; a missing buffer or a 0 key means no clip.
[InternalBufferCapacity(0)]
public struct BakedDeathClipKey : IBufferElementData
{
    public uint animationKey;
}
