using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

// The design entity (UnitDesignRef.designEntity) carries PersistedDesign, CharacterPalette, ChangeDesignRequestPayload
// and the RandomTagOption buffer; the root keeps BodyPart, RandomizeDesign and the ChangeDesignRequest flag.

// Shape offset within the part's tag pool, so a tag swap keeps the shape. Colour lives in CharacterPalette.
public struct DesignSlot
{
    public int target;      // (int)AnimationTarget
    public int shapeIndex;  // offset into the part's tag pool (see DesignApplyUtil.SliceAtOffset)
}

// No Entity/Blob fields, so PersistRegistry auto-discovers it for saves. Format changes break old saves.
public struct PersistedDesign : IComponentData, IPersist
{
    public FixedList512Bytes<DesignSlot> slots;
}

// Explicit shape swap that bypasses randomization.
public struct ShapeOverride
{
    public int target;      // (int)AnimationTarget
    public int shapeIndex;  // offset into the part's tag pool
}

public enum AlternateColorMode : byte
{
    Unchanged,  // leave CharacterPalette.useAlternateColors as-is
    Enable,     // switch every palette slot to its alternative colour (zombify)
    Disable,    // back to the primary colours (revert)
}

// Root-side one-shot flag; the change itself is ChangeDesignRequestPayload on UnitDesignRef.designEntity.
// Write the payload first, then enable this. DesignChangeSystem applies it and disables the flag.
public struct ChangeDesignRequest : IComponentData, IEnableableComponent { }

// Lives on the design entity. Zombify = paletteChanges { "Skin", "Zombie" } + alternateColorMode Enable. Not IPersist.
public struct ChangeDesignRequestPayload : IComponentData
{
    public FixedList512Bytes<PaletteEntry> paletteChanges;
    public FixedList128Bytes<ShapeOverride> shapeOverrides;
    public AlternateColorMode alternateColorMode;
}

// On the unit root. The design entity is a baker additional entity in the root's LinkedEntityGroup, so it is
// instantiated, remapped and destroyed with the root. Not IPersist (holds an Entity).
public struct UnitDesignRef : IComponentData
{
    public Entity designEntity;
}

// Tags a random spawn may roll, per group. Designs whose tag is in no entry (e.g. "Zombie") are reachable only via ChangeDesignRequest.
[InternalBufferCapacity(0)]
public struct RandomTagOption : IBufferElementData
{
    public FixedString32Bytes group;
    public FixedString32Bytes tag;
}

// Pre-placed subscene units skip UnitSpawnerSystem, so DesignReloadBakingSystem enables NewlySpawned on
// flagged ones to roll a design once on load. Bake-time only.
[BakingType]
public struct DesignReloadOnBake : IComponentData { }

public struct NeckLength : IComponentData
{
    public float3 headPosition;
}

public struct UnitHeight : IComponentData
{
    public float scale;
}
