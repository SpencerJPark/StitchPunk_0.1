using System;
using UnityEngine;

public enum PartSheetKind
{
    Colour = 0,
    SdfRecolor = 1,
    SdfSwitch = 2,
}

public enum PartSheetTintRole
{
    None = 0,
    Skin = 1,
    Hair = 2,
    Accent = 3,
    Second = 4,
}

public enum PartSheetVariantSource
{
    RandomAtDesign = 0,
    GameState = 1,
}

[Serializable]
public struct PartSheetSheet
{
    public Texture2DArray texture;
    public PartSheetKind kind;
}

[Serializable]
public struct PartSheetSlot
{
    [Tooltip("Matches the quad's name in the posed layout.")]
    public string name;

    public int sheetIndex;

    [Tooltip("Owner: which character colour tints this slot.")]
    public PartSheetTintRole tintRole;

    [Tooltip("Owner: how many variants the sheet holds for this slot.")]
    public int variantCount;

    [Tooltip("From the sheet layout: drawings one variant has (front, side, back).")]
    public int drawingsPerVariant;

    [Tooltip("From the sheet layout: 1 for a still part; more when a clip picks a state (eye open, shut).")]
    public int statesPerVariant;

    public PartSheetVariantSource variantSource;

    [Tooltip("The state comes from a clip.")]
    public bool clipDriven;

    [Tooltip("Name of the rig target whose clip track picks this slot's state. Empty when no clip animates it.")]
    public string animatedByTargetName;

    [Tooltip("The state shown while no clip picks another.")]
    public int restFrame;

    [Tooltip("Owner: a random pick may choose none (no mustache).")]
    public bool canBeEmpty;

    [Tooltip("Off for parts drawn without shadow or shading (eyes).")]
    public bool lit;

    [Tooltip("On for a part that throws no shadow.")]
    public bool castsNoShadow;

    [Tooltip("The part's trimmed outline as points inside its unit square (0..1). Empty draws the whole square.")]
    public Vector2[] trimOutline;

    [Tooltip("Triangles over trimOutline, three indices each.")]
    public int[] trimTriangles;

    public int LayersPerVariant => Mathf.Max(1, statesPerVariant) * Mathf.Max(1, drawingsPerVariant);
}

[Serializable]
public struct PartSheetSlotPose
{
    public Vector2 centre;
    public Vector2 size;
    public float depth;
    public bool flipped;

    [Tooltip("Turn about the quad's centre, anticlockwise as posed. A mirrored facing turns it the other way.")]
    public float rotationDegrees;

    [Tooltip("Which drawing of the variant this view shows.")]
    public int drawing;
}

[Serializable]
public struct PartSheetView
{
    public string name;

    // One pose a slot, in slot order.
    public PartSheetSlotPose[] poses;
}

[Serializable]
public struct PartSheetFacing
{
    public int drawnView;
    public bool mirrored;
}

// One character part object (a head) drawn from sheet slices in one draw. Written by PartSheetBuilder;
// only the fields marked Owner are meant to be typed by hand.
[CreateAssetMenu(fileName = "_PartSheetSet", menuName = "Units/Part Sheet Set")]
public class PartSheetSet : ScriptableObject
{
    public const int MaximumSheetCount = 8;
    public const int MaximumSlotCount = 16;
    // A set may have 1, 2, 4, 6 or 8 facings; this is only what a new one starts with.
    public const int FacingCount = 6;

    public PartSheetSheet[] sheets = Array.Empty<PartSheetSheet>();
    public PartSheetSlot[] slots = Array.Empty<PartSheetSlot>();
    public PartSheetView[] views = Array.Empty<PartSheetView>();

    [Tooltip("Forward, left side, back left, back, back right, right side.")]
    public PartSheetFacing[] facingMap = new PartSheetFacing[FacingCount];

    [Tooltip("Owner: fits the posed art onto the character's part.")]
    public float layoutScale = 1f;

    [Tooltip("Owner: moves the posed art on the character's part, after the scale.")]
    public Vector2 layoutOffset;

    [Header("Built")]
    public Texture2D layoutTable;
    public Mesh mesh;
    public Material material;

    // Shader mirror: PlacePartQuad in Assets/Shaders/Units/PartSheet.shader.
    public static int SliceFor(int variant, int state, int drawing, int statesPerVariant, int drawingsPerVariant)
    {
        int drawingCount = Mathf.Max(1, drawingsPerVariant);
        int layersPerVariant = Mathf.Max(1, statesPerVariant) * drawingCount;
        return variant * layersPerVariant + state * drawingCount + drawing;
    }

    // Null when the set can be built; otherwise the first problem, naming the slot or sheet.
    public string FindFirstProblem()
    {
        if (sheets.Length > MaximumSheetCount)
        {
            return "The set has " + sheets.Length + " sheets; one part object can read " + MaximumSheetCount + ".";
        }

        if (slots.Length > MaximumSlotCount)
        {
            return "The set has " + slots.Length + " slots; one part object can hold " + MaximumSlotCount + ".";
        }

        if (views.Length == 0)
        {
            return "The set has no posed view.";
        }

        for (int slotIndex = 0; slotIndex < slots.Length; slotIndex++)
        {
            PartSheetSlot slot = slots[slotIndex];
            if (slot.sheetIndex < 0 || slot.sheetIndex >= sheets.Length || sheets[slot.sheetIndex].texture == null)
            {
                return "Slot '" + slot.name + "' has no sheet.";
            }

            for (int earlierSlotIndex = 0; earlierSlotIndex < slotIndex; earlierSlotIndex++)
            {
                if (slots[earlierSlotIndex].name == slot.name)
                {
                    return "Two slots are named '" + slot.name + "'.";
                }
            }

            Texture2DArray sheetTexture = sheets[slot.sheetIndex].texture;
            int layersNeeded = slot.variantCount * slot.LayersPerVariant;
            if (sheetTexture.depth < layersNeeded)
            {
                return "Slot '" + slot.name + "' needs " + layersNeeded + " layers (" + slot.variantCount + " variants of "
                    + slot.LayersPerVariant + ") but sheet '" + sheetTexture.name + "' has " + sheetTexture.depth + ".";
            }
        }

        for (int viewIndex = 0; viewIndex < views.Length; viewIndex++)
        {
            PartSheetView view = views[viewIndex];
            if (view.poses == null || view.poses.Length != slots.Length)
            {
                return "View '" + view.name + "' does not pose every slot.";
            }

            for (int slotIndex = 0; slotIndex < slots.Length; slotIndex++)
            {
                if (view.poses[slotIndex].drawing >= Mathf.Max(1, slots[slotIndex].drawingsPerVariant))
                {
                    return "View '" + view.name + "' shows drawing " + view.poses[slotIndex].drawing + " of slot '"
                        + slots[slotIndex].name + "', which has " + slots[slotIndex].drawingsPerVariant + ".";
                }
            }
        }

        for (int facingIndex = 0; facingIndex < facingMap.Length; facingIndex++)
        {
            if (facingMap[facingIndex].drawnView < 0 || facingMap[facingIndex].drawnView >= views.Length)
            {
                return "Facing " + facingIndex + " points at view " + facingMap[facingIndex].drawnView + ", which is not posed.";
            }
        }

        return null;
    }
}

// The table texture the shader reads. Row meanings must match PlacePartQuad in PartSheet.shader.
public static class PartSheetLayoutTable
{
    public const int Width = PartSheetSet.MaximumSlotCount;
    public const int SlotConstantsRow = 0;
    public const int SlotBlockRow = 1;
    public const int FirstViewRow = 2;
    public const int RowsPerView = 2;

    public static int HeightFor(int viewCount)
    {
        return FirstViewRow + RowsPerView * viewCount;
    }

    public static Color[] BuildPixels(PartSheetSet set)
    {
        int height = HeightFor(set.views.Length);
        Color[] pixels = new Color[Width * height];
        for (int slotIndex = 0; slotIndex < set.slots.Length; slotIndex++)
        {
            PartSheetSlot slot = set.slots[slotIndex];
            pixels[SlotConstantsRow * Width + slotIndex] = new Color(
                slot.sheetIndex, (int)set.sheets[slot.sheetIndex].kind, (int)slot.tintRole, slot.lit ? 1f : 0f);
            pixels[SlotBlockRow * Width + slotIndex] = new Color(
                slot.LayersPerVariant, Mathf.Max(1, slot.drawingsPerVariant), slot.castsNoShadow ? 1f : 0f, 0f);

            for (int viewIndex = 0; viewIndex < set.views.Length; viewIndex++)
            {
                PartSheetSlotPose pose = set.views[viewIndex].poses[slotIndex];
                Vector2 centre = pose.centre * set.layoutScale + set.layoutOffset;
                Vector2 size = pose.size * set.layoutScale;
                float signedWidth = pose.flipped ? -Mathf.Abs(size.x) : Mathf.Abs(size.x);
                int rectRow = FirstViewRow + RowsPerView * viewIndex;
                pixels[rectRow * Width + slotIndex] = new Color(centre.x, centre.y, signedWidth, Mathf.Abs(size.y));
                pixels[(rectRow + 1) * Width + slotIndex] = new Color(pose.depth * set.layoutScale, pose.drawing, pose.rotationDegrees * Mathf.Deg2Rad, 0f);
            }
        }

        return pixels;
    }
}
