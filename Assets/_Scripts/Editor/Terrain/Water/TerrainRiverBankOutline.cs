#if UNITY_EDITOR
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Splines;

// A river gets banks the same way a cliff gets its edge: a shallow channel plateau (negative height) follows the spline, so the
// surface mesher raises low walls along both sides and the low-step rim cap draws rock over them. This class only traces the outline.
public static class TerrainRiverBankOutline
{
    public const float SampleSpacingMetres = 3f;
    public const float BankWobbleMetres = 0.5f;
    public const float BankWobbleWavelengthMetres = 7f;

    // Closed outline in world XZ: down the left bank, back up the right. Each bank sits bankMarginMetres outside the water ribbon's edge
    // (use a negative margin: the ribbon must reach under both banks, or it stands proud of a dry channel floor) and wanders a little,
    // so the two banks are not parallel rails.
    public static List<Vector2> Build(TerrainRiver river, float bankMarginMetres)
    {
        return Build(river, bankMarginMetres, 0f, 1f);
    }

    // A stretch of the river only (fractions of its length), so a channel can stop either side of a road crossing.
    public static List<Vector2> Build(TerrainRiver river, float bankMarginMetres, float startFractionOfLength, float endFractionOfLength)
    {
        SplineContainer container = river != null ? river.GetComponent<SplineContainer>() : null;
        if (container == null || river.profile == null || endFractionOfLength <= startFractionOfLength)
            return null;

        float lengthMetres = container.CalculateLength() * (endFractionOfLength - startFractionOfLength);
        int intervalCount = Mathf.Max(2, Mathf.CeilToInt(lengthMetres / SampleSpacingMetres));
        List<Vector2> leftBank = new List<Vector2>(intervalCount + 1);
        List<Vector2> rightBank = new List<Vector2>(intervalCount + 1);
        for (int sampleIndex = 0; sampleIndex <= intervalCount; sampleIndex++)
        {
            float fractionOfLength = Mathf.Lerp(startFractionOfLength, endFractionOfLength, sampleIndex / (float)intervalCount);
            float3 centre = container.EvaluatePosition(fractionOfLength);
            float3 tangent = container.EvaluateTangent(fractionOfLength);
            float2 forward = math.normalizesafe(new float2(tangent.x, tangent.z), new float2(1f, 0f));
            float2 leftward = new float2(-forward.y, forward.x);
            float halfWidthMetres = river.profile.WidthAt(fractionOfLength) * 0.5f + bankMarginMetres;
            float2 centreXZ = new float2(centre.x, centre.z);
            float leftWobble = (BankNoise01(centreXZ, 11.7f) - 0.5f) * 2f * BankWobbleMetres;
            float rightWobble = (BankNoise01(centreXZ, 53.1f) - 0.5f) * 2f * BankWobbleMetres;
            float2 left = centreXZ + leftward * (halfWidthMetres + leftWobble);
            float2 right = centreXZ - leftward * (halfWidthMetres + rightWobble);
            leftBank.Add(new Vector2(left.x, left.y));
            rightBank.Add(new Vector2(right.x, right.y));
        }

        List<Vector2> outline = new List<Vector2>(leftBank.Count + rightBank.Count);
        outline.AddRange(leftBank);
        for (int sampleIndex = rightBank.Count - 1; sampleIndex >= 0; sampleIndex--)
            outline.Add(rightBank[sampleIndex]);
        return outline;
    }

    static float Hash01(float2 latticePoint)
    {
        return math.frac(math.sin(math.dot(latticePoint, new float2(127.1f, 311.7f))) * 43758.5453f);
    }

    static float BankNoise01(float2 worldXZ, float seed)
    {
        float2 scaled = worldXZ / BankWobbleWavelengthMetres + seed;
        float2 cell = math.floor(scaled);
        float2 local = scaled - cell;
        float2 eased = local * local * (3f - 2f * local);
        float lowerRow = math.lerp(Hash01(cell), Hash01(cell + new float2(1f, 0f)), eased.x);
        float upperRow = math.lerp(Hash01(cell + new float2(0f, 1f)), Hash01(cell + new float2(1f, 1f)), eased.x);
        return math.lerp(lowerRow, upperRow, eased.y);
    }
}
#endif
