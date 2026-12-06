#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;

public static class TerrainFeatureDrape
{
    public static List<Vector3> DrapePolyline(
        IReadOnlyList<Vector3> splineSamplesWorld, Func<float, float, float> groundHeightAt, float stepMetres)
    {
        List<Vector3> draped = new List<Vector3>();
        if (splineSamplesWorld == null || splineSamplesWorld.Count == 0 || groundHeightAt == null)
        {
            return draped;
        }
        if (stepMetres <= 0f)
        {
            stepMetres = 1f;
        }

        Vector3 first = splineSamplesWorld[0];
        draped.Add(new Vector3(first.x, groundHeightAt(first.x, first.z), first.z));
        for (int sampleIndex = 1; sampleIndex < splineSamplesWorld.Count; sampleIndex++)
        {
            Vector3 from = splineSamplesWorld[sampleIndex - 1];
            Vector3 to = splineSamplesWorld[sampleIndex];
            float chordLengthXZ = new Vector2(to.x - from.x, to.z - from.z).magnitude;
            int pieceCount = Mathf.Max(1, Mathf.CeilToInt(chordLengthXZ / stepMetres - 0.0001f));
            for (int pieceIndex = 1; pieceIndex <= pieceCount; pieceIndex++)
            {
                float blend = pieceIndex / (float)pieceCount;
                float pointX = Mathf.Lerp(from.x, to.x, blend);
                float pointZ = Mathf.Lerp(from.z, to.z, blend);
                draped.Add(new Vector3(pointX, groundHeightAt(pointX, pointZ), pointZ));
            }
        }
        return draped;
    }

    // Solved through the inverse so a rotated or scaled feature transform still lands the knot on the ground.
    public static float ReprojectKnotLocalY(
        Vector3 knotLocalPosition, Matrix4x4 featureLocalToWorld, Func<float, float, float> groundHeightAt)
    {
        Vector3 world = featureLocalToWorld.MultiplyPoint3x4(knotLocalPosition);
        world.y = groundHeightAt(world.x, world.z);
        return featureLocalToWorld.inverse.MultiplyPoint3x4(world).y;
    }

    public static void ReprojectKnotsToGround(
        IList<Vector3> knotLocalPositions, Matrix4x4 featureLocalToWorld, Func<float, float, float> groundHeightAt)
    {
        for (int knotIndex = 0; knotIndex < knotLocalPositions.Count; knotIndex++)
        {
            Vector3 knot = knotLocalPositions[knotIndex];
            knot.y = ReprojectKnotLocalY(knot, featureLocalToWorld, groundHeightAt);
            knotLocalPositions[knotIndex] = knot;
        }
    }
}
#endif
