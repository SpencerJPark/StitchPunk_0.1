using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

// Static DESIGN config for one interchangeable part KIND (e.g. HumanHead, HumanArmLower). Baked into
// the enum-indexed PartLibrary blob by PartLibraryBakingSystem; entities never read the SO at
// runtime. One asset per UnitPartId. Purely descriptive and design-only: ragdoll/physics lives on
// the toolkit rig's ragdoll bodies (the old RagdollJointAuthoring is gone), and WHAT a random spawn may roll is
// decided by authoring (CharacterRigAuthoring.randomTags), not here.
//
// The part belongs to a shape-tag `group` (free text — e.g. "Skin", "Hair", or empty for none) and
// lists DESIGNS. Each design bundles one tagged texture-slice span with its palette slots, so shape
// and colour switch together. The character rolls one tag per group once (shared by every part in
// that group — so hair + mustache always match), then each part picks a shape within the designs
// matching that tag; the matched design's palette slots colour the part. A design's `tag` left
// empty means tag-independent (e.g. bald). Designs whose tag appears in no authoring randomTags
// entry (e.g. "Zombie") are reached only via a ChangeDesignRequest at conversion.
[CreateAssetMenu(fileName = "Unit Part", menuName = "Units/Unit Parts")]
public class UnitPartSO : ScriptableObject
{
    [SearchableEnum] public UnitPartId id;

    [Tooltip("Body type this part's art belongs to. Male is the default, so parts authored before " +
             "variants existed keep their meaning. Baked onto PartDef.variant; nothing selects on it yet.")]
    public PartVariant variant = PartVariant.Male;

    [Header("Design")]
    [Tooltip("Shared palette group this part follows — free text, e.g. \"Skin\" or \"Hair\". " +
             "Every part with the same group name shares the character's rolled tag for that group. " +
             "Leave empty for a part with no shared tag (its designs' tags are used as-is).")]
    public string group = "";

    [Tooltip("This part's texture array — only needed so designs with 'Use Full Texture Range' can " +
             "resolve 'all slices' to the array's real depth at bake. Designs with hand-authored " +
             "index spans ignore it.")]
    public Texture2DArray textureArray;

    public List<PartDesign> designs = new();

    [Header("Direction — alt views")]
    [Tooltip("Frames to step from the rolled design's rest slice for the SouthEast alt view. 0 = " +
             "this part's art does not change for that facing (it only mirrors, if at all). The " +
             "final slice composes as restSliceIndex + viewOffset + the clip's own key — three " +
             "terms, three owners (design roll, facing, animation).")]
    public int viewOffsetSouthEast;

    [Tooltip("Frames to step from the rest slice for the NorthEast alt view. 0 = no alt view.")]
    public int viewOffsetNorthEast;

    [Tooltip("Frames to step from the rest slice for the South (head-on) alt view. 0 = no alt view.")]
    public int viewOffsetSouth;

    [Tooltip("Frames to step from the rest slice for the North (head-away) alt view. 0 = no alt view.")]
    public int viewOffsetNorth;
}

[Serializable]
public class PartDesign
{
    [Tooltip("Colour/group tag. Empty = colour-independent (always available, never recoloured).")]
    public string tag = "";

    [Tooltip("This design spans the ENTIRE texture array (resolved from the part's textureArray at " +
             "bake) — no index bookkeeping needed. Untick to author a slice span by hand.")]
    public bool useFullTextureRange = true;

    [ShowWhen("useFullTextureRange", false)]
    [Tooltip("First texture-array slice (inclusive).")]
    public int minTextureIndex;

    [ShowWhen("useFullTextureRange", false)]
    [Tooltip("Last texture-array slice (inclusive).")]
    public int maxTextureIndex;

    [ShowWhen("useFullTextureRange", false)]
    [Tooltip("Stride between slices. 1 = every index (contiguous). 2 = every other (e.g. interleaved " +
             "left/right eyes: right = min 0 step 2, left = min 1 step 2). For a hand-picked set of " +
             "unrelated indices, add one range per index with min == max and the same tag.")]
    public int step = 1;
    
    
    // Not all units will have the same amount of colors, their shaders might not even have all 3 options. 
    [Tooltip("Palette feeding _BaseColor — the packed mask's R channel (base fill). None = the part's " +
             "baked tint is left untouched.")]
    public PaletteSlot primaryColor = new();
    
    [Tooltip("Palette feeding _SecondaryColor — the packed mask's G layer. Colour alpha = layer blend " +
             "strength. None = the baked value is left untouched.")]
    public PaletteSlot secondaryColor = new();

    [Tooltip("Palette feeding _TertiaryColor — the packed mask's B layer. Colour alpha = layer blend " +
             "strength. None = the baked value is left untouched.")]
    public PaletteSlot tertiaryColor = new();
}

[Serializable]
public class PaletteSlot
{
    [Tooltip("Which palette this slot draws from. None = slot unused (the part keeps its baked tint).")]
    [SearchableEnum] public ColorPaletteType palette = ColorPaletteType.None;

    [Tooltip("Use the palette's ENTIRE colour range — no index bookkeeping needed. Untick to " +
             "narrow this slot to a window (fixed colour = [n,n]).")]
    public bool useFullRange = true;

    [ShowWhen("useFullRange", false)]
    public int minColorIndex;

    [ShowWhen("useFullRange", false)]
    public int maxColorIndex;

    public bool useAlternateColor = false;
}