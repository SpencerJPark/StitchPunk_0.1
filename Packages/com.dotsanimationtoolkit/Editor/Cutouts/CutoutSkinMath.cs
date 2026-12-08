// Copyright (c) 2026 Spencer Park. All rights reserved.

using System.Collections.Generic;
using UnityEngine;

namespace DotsAnimationToolkit.Editor
{
    // A bendable cutout: joints form one chain, bone N runs from joint N to joint N + 1,
    // and every outline vertex follows its nearest bone, shared with the neighbour bone close to a joint.
    public static class CutoutSkinMath
    {
        // The share of a bone's length, at each end, over which a vertex is handed to the neighbour bone.
        private const float JointBlendShareOfBone = 0.35f;

        public static int BoneCount(IReadOnlyList<Vector2> joints)
        {
            return joints == null ? 0 : Mathf.Max(0, joints.Count - 1);
        }

        public static void ComputeWeights(
            IReadOnlyList<Vector2> points, IReadOnlyList<Vector2> joints,
            List<int> nearestBone, List<int> neighbourBone, List<float> nearestBoneWeight)
        {
            nearestBone.Clear();
            neighbourBone.Clear();
            nearestBoneWeight.Clear();
            int boneCount = BoneCount(joints);
            for (int pointIndex = 0; pointIndex < points.Count; pointIndex++)
            {
                int bestBone = 0;
                float bestDistance = float.MaxValue;
                float bestAlong = 0f;
                for (int boneIndex = 0; boneIndex < boneCount; boneIndex++)
                {
                    Vector2 boneStart = joints[boneIndex];
                    Vector2 boneVector = joints[boneIndex + 1] - boneStart;
                    float lengthSquared = Mathf.Max(boneVector.sqrMagnitude, 0.0001f);
                    float along = Mathf.Clamp01(Vector2.Dot(points[pointIndex] - boneStart, boneVector) / lengthSquared);
                    float distance = (points[pointIndex] - (boneStart + boneVector * along)).sqrMagnitude;
                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        bestBone = boneIndex;
                        bestAlong = along;
                    }
                }

                int neighbour = bestBone;
                float weight = 1f;
                if (bestAlong < JointBlendShareOfBone && bestBone > 0)
                {
                    neighbour = bestBone - 1;
                    weight = 0.5f + 0.5f * Mathf.SmoothStep(0f, 1f, bestAlong / JointBlendShareOfBone);
                }
                else if (bestAlong > 1f - JointBlendShareOfBone && bestBone < boneCount - 1)
                {
                    neighbour = bestBone + 1;
                    weight = 0.5f + 0.5f * Mathf.SmoothStep(0f, 1f, (1f - bestAlong) / JointBlendShareOfBone);
                }

                nearestBone.Add(bestBone);
                neighbourBone.Add(neighbour);
                nearestBoneWeight.Add(weight);
            }
        }

        // boneTurnDegrees is each bone's turn about its own start joint, on top of its parent's.
        public static void PoseJoints(IReadOnlyList<Vector2> joints, IReadOnlyList<float> boneTurnDegrees, List<Vector2> posedJoints, List<float> boneWorldTurnDegrees)
        {
            posedJoints.Clear();
            boneWorldTurnDegrees.Clear();
            if (joints == null || joints.Count == 0)
            {
                return;
            }

            posedJoints.Add(joints[0]);
            float accumulatedTurn = 0f;
            for (int boneIndex = 0; boneIndex < joints.Count - 1; boneIndex++)
            {
                accumulatedTurn += boneIndex < boneTurnDegrees.Count ? boneTurnDegrees[boneIndex] : 0f;
                boneWorldTurnDegrees.Add(accumulatedTurn);
                posedJoints.Add(posedJoints[boneIndex] + Turn(joints[boneIndex + 1] - joints[boneIndex], accumulatedTurn));
            }
        }

        public static void Deform(
            IReadOnlyList<Vector2> points, IReadOnlyList<Vector2> joints, IReadOnlyList<float> boneTurnDegrees, List<Vector2> deformedPoints)
        {
            deformedPoints.Clear();
            List<int> nearestBone = new List<int>();
            List<int> neighbourBone = new List<int>();
            List<float> nearestBoneWeight = new List<float>();
            List<Vector2> posedJoints = new List<Vector2>();
            List<float> boneWorldTurnDegrees = new List<float>();
            ComputeWeights(points, joints, nearestBone, neighbourBone, nearestBoneWeight);
            PoseJoints(joints, boneTurnDegrees, posedJoints, boneWorldTurnDegrees);
            for (int pointIndex = 0; pointIndex < points.Count; pointIndex++)
            {
                int first = nearestBone[pointIndex];
                int second = neighbourBone[pointIndex];
                Vector2 byFirst = posedJoints[first] + Turn(points[pointIndex] - joints[first], boneWorldTurnDegrees[first]);
                Vector2 bySecond = posedJoints[second] + Turn(points[pointIndex] - joints[second], boneWorldTurnDegrees[second]);
                deformedPoints.Add(Vector2.LerpUnclamped(bySecond, byFirst, nearestBoneWeight[pointIndex]));
            }
        }

        public static Vector2 Turn(Vector2 vector, float degrees)
        {
            float radians = degrees * Mathf.Deg2Rad;
            float sine = Mathf.Sin(radians);
            float cosine = Mathf.Cos(radians);
            return new Vector2(vector.x * cosine - vector.y * sine, vector.x * sine + vector.y * cosine);
        }
    }
}
