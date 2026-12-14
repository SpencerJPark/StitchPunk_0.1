using System;

// Character-rig part identity + config enums. Feeds the PartLibrary blob (Data-Blob-Pointer pattern,
// same shape as ItemType → ItemLibraryBlob). One UnitPartId value per interchangeable body SLOT — the
// L/R instances of a limb share a slot (LowerLeftArm and LowerRightArm both point at ArmLower). The
// body type (Male, Female, ...) is the separate PartVariant dimension. Unity serializes this enum as an
// int: members are renamed in place, never inserted, removed or reordered.

public enum UnitPartId : short
{
    None,
    Head,
    Torso,
    ArmUpper,
    ArmLower,
    Hand,
    LegUpper,
    LegLower,
    Foot,
    Hair,
    Mustache,
    RightEye,
    LeftEye,
    RightEyebrow,
    LeftEyebrow,
    Mouth,
    Nose,
    Ear,
}

// Which body type a part's art belongs to. Authored on UnitPartSO.variant and baked onto PartDef.variant.
// Male is the first value so every existing part asset keeps its meaning with no edit. Append-only.
public enum PartVariant : byte
{
    Male,
    Female,
    Child,
    Rotter,
}

// Palette groups are now free-text string tags (authored on PartDefinitionSO.group and stored per
// character in CharacterPalette), not an enum — so new groups can be added without code changes.
// A part follows its group's rolled tag; e.g. group "Skin" → tag "Zombie" recolours all skin parts.

// Role flags carried per BodyPart entry so the root buffer describes each part's capabilities
// without a separate lookup. HasQuad = renders (has ImageIndex/pose); DesignSlot = randomizable
// shape; ItemSocket = an equip attach point. (Bit 2 was RagdollJoint, dropped with Ragdoll2D; ragdoll bodies live on the rig now.)
[Flags]
public enum BodyPartFlags : byte
{
    None       = 0,
    HasQuad    = 1 << 0,
    DesignSlot = 1 << 1,
    ItemSocket = 1 << 3,
}
