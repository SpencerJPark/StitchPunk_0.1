using Unity.Mathematics;
using UnityEngine;

// Farm parcels ride in the cover grid's area byte: bit 7 set, bits 5-6 the crop tone, bits 0-4 the row direction in 32 steps over 180 degrees.
// Real area ids (TerrainArea) stay below 128, so a grid baked before parcels existed never decodes as one.
public static class GrassParcelCode
{
    public const byte ParcelFlag = 0x80;
    public const int DirectionSteps = 32;
    public const float WheatRowSpacingMetres = 0.8f;
    public const float WheatRowJitterMetres = 0.08f;

    public static byte Encode(int directionIndex, int toneIndex)
    {
        return (byte)(ParcelFlag | ((toneIndex & 3) << 5) | (directionIndex & (DirectionSteps - 1)));
    }

    public static bool TryDecode(byte areaByte, out int directionIndex, out int toneIndex)
    {
        directionIndex = areaByte & (DirectionSteps - 1);
        toneIndex = (areaByte >> 5) & 3;
        return (areaByte & ParcelFlag) != 0;
    }

    public static float2 RowDirectionOf(int directionIndex)
    {
        float radians = directionIndex * (math.PI / DirectionSteps);
        return new float2(math.cos(radians), math.sin(radians));
    }

    // Multiplies the wheat card tone, so it can only darken or shift it; tone 0 leaves the plant's own tone untouched.
    public static Color32 TintOf(int toneIndex)
    {
        // A switch, not a static array: Burst cannot read managed statics.
        switch (toneIndex & 3)
        {
            case 0: return new Color32(255, 255, 255, 0);
            case 1: return new Color32(220, 255, 180, 0);
            case 2: return new Color32(150, 235, 125, 0);
            default: return new Color32(105, 180, 100, 0);
        }
    }

    public static float2 SnapOntoRow(float2 worldXZ, float2 rowDirection, float jitterMinusHalfToHalf)
    {
        float2 acrossDirection = new float2(-rowDirection.y, rowDirection.x);
        float acrossMetres = math.dot(worldXZ, acrossDirection);
        float rowCentreMetres = (math.floor(acrossMetres / WheatRowSpacingMetres) + 0.5f) * WheatRowSpacingMetres;
        float snappedAcrossMetres = rowCentreMetres + jitterMinusHalfToHalf * 2f * WheatRowJitterMetres;
        return worldXZ + acrossDirection * (snappedAcrossMetres - acrossMetres);
    }
}
