// Copyright (c) 2026 Spencer Park. All rights reserved.

using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;
using UnityEngine;

namespace DotsAnimationToolkit.Editor
{
    /// <summary>Reads and writes authored shape tracks at a point in time, holding keys as <c>ShapeTrackSampler</c> does.</summary>
    public static class ClipShapeEditing
    {
        /// <summary>The index of the key at a time, or -1 when none is close enough.</summary>
        public static int FindKeyIndexAt(ShapeTrack track, float normalizedTime)
        {
            for (int keyIndex = 0; track != null && track.keys != null && keyIndex < track.keys.Count; keyIndex++)
            {
                if (Mathf.Abs(track.keys[keyIndex].normalizedTime - normalizedTime) <= ClipTransformEditing.KeyTimeTolerance)
                {
                    return keyIndex;
                }
            }
            return -1;
        }

        /// <summary>The key holding at a time, or -1 for an empty track. Before the first key, the first key holds.</summary>
        public static int FindEffectiveKeyIndex(ShapeTrack track, float normalizedTime)
        {
            if (track == null || track.keys == null || track.keys.Count == 0)
            {
                return -1;
            }

            int holdingIndex = 0;
            for (int keyIndex = 1; keyIndex < track.keys.Count && track.keys[keyIndex].normalizedTime <= normalizedTime; keyIndex++)
            {
                holdingIndex = keyIndex;
            }
            return holdingIndex;
        }

        /// <summary>Writes a shape into the key at a time, creating a snapping key if there is none.</summary>
        /// <returns>The index of the key written.</returns>
        public static int SetShapeAt(ShapeTrack track, float normalizedTime, string shapeName)
        {
            int existingIndex = FindKeyIndexAt(track, normalizedTime);
            if (existingIndex >= 0)
            {
                ShapeKey existingKey = track.keys[existingIndex];
                existingKey.shapeName = shapeName;
                track.keys[existingIndex] = existingKey;
                return existingIndex;
            }

            if (track.keys == null)
            {
                track.keys = new List<ShapeKey>();
            }
            track.keys.Add(new ShapeKey { normalizedTime = normalizedTime, shapeName = shapeName });
            track.keys.Sort((ShapeKey firstKey, ShapeKey secondKey) => firstKey.normalizedTime.CompareTo(secondKey.normalizedTime));
            return FindKeyIndexAt(track, normalizedTime);
        }

        /// <summary>The Shape Set Renderer a rig part carries in the rig's prefab, or null.</summary>
        public static ShapeSetRendererAuthoring FindShapeRendererOfTarget(RigAsset rig, uint targetId)
        {
            if (rig == null || rig.sourcePrefab == null || rig.targets == null)
            {
                return null;
            }
            foreach (RigTargetDefinition target in rig.targets)
            {
                if (target != null && target.Id.Value == targetId && !string.IsNullOrEmpty(target.sourceNodePath))
                {
                    Transform sourceNode = rig.sourcePrefab.transform.Find(target.sourceNodePath);
                    return sourceNode != null ? sourceNode.GetComponent<ShapeSetRendererAuthoring>() : null;
                }
            }
            return null;
        }

        public static ShapeSetAsset FindShapeSetOfTarget(RigAsset rig, uint targetId)
        {
            ShapeSetRendererAuthoring shapeRenderer = FindShapeRendererOfTarget(rig, targetId);
            return shapeRenderer != null ? shapeRenderer.shapeSet : null;
        }
    }
}
