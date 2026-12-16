// Copyright (c) 2026 Spencer Park. All rights reserved.

using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace DotsAnimationToolkit
{
    /// <summary>What the playing clips ask one shape set part to draw, by name hash.</summary>
    public struct ShapeSample
    {
        public int shapeNameHash; // NoShapeHash = no clip drives this part's shape

        public int blendTargetNameHash;

        public float blend; // [0, 1); a finished blend has already become the shape
    }

    /// <summary>
    /// Samples shape tracks. Kept out of <see cref="TargetPose"/> so a part with no shape set carries and pays nothing.
    /// The runtime job and the editor preview call the same functions.
    /// </summary>
    public static class ShapeTrackSampler
    {
        /// <summary>The key at or before the time holds; a morph key blends toward the next one across the gap. A key with no name changes nothing.</summary>
        public static void SampleShapeTrack(ref ShapeTrackBlob track, float normalizedTime, ref ShapeSample sample)
        {
            ref BlobArray<ShapeKeyBlob> keys = ref track.keys;
            if (keys.Length == 0)
            {
                return;
            }

            int holdingIndex = 0;
            for (int keyIndex = 1; keyIndex < keys.Length && keys[keyIndex].normalizedTime <= normalizedTime; keyIndex++)
            {
                holdingIndex = keyIndex;
            }

            ShapeKeyBlob holdingKey = keys[holdingIndex];
            if (holdingKey.shapeNameHash == ShapeSetLookupApi.NoShapeHash)
            {
                return;
            }

            sample = new ShapeSample
            {
                shapeNameHash = holdingKey.shapeNameHash,
                blendTargetNameHash = holdingKey.shapeNameHash,
                blend = 0f
            };
            if (!holdingKey.morphToNext || holdingIndex + 1 >= keys.Length)
            {
                return;
            }

            ShapeKeyBlob nextKey = keys[holdingIndex + 1];
            float keySpan = nextKey.normalizedTime - holdingKey.normalizedTime;
            if (nextKey.shapeNameHash == ShapeSetLookupApi.NoShapeHash
                || nextKey.shapeNameHash == holdingKey.shapeNameHash
                || keySpan <= 0f)
            {
                return;
            }

            sample.blendTargetNameHash = nextKey.shapeNameHash;
            sample.blend = math.saturate((normalizedTime - holdingKey.normalizedTime) / keySpan);
        }

        public static void ApplyClipShapes(ref ClipBlob clip, int targetIndex, float normalizedTime, ref ShapeSample sample)
        {
            for (int trackIndex = 0; trackIndex < clip.shapeTracks.Length; trackIndex++)
            {
                ref ShapeTrackBlob track = ref clip.shapeTracks[trackIndex];
                if (track.targetIndex == targetIndex)
                {
                    SampleShapeTrack(ref track, normalizedTime, ref sample);
                }
            }
        }

        /// <summary>
        /// Composites every layer for one target: upper layers win, and a crossfade switches shape at its midpoint, as
        /// sprite frames do.
        /// </summary>
        /// <param name="snapBlendWeights">True to draw a morph as a hard cut at its midpoint (LOD 2), which skips the shader's second read.</param>
        public static void CompositeLayers(
            ref ClipRegistryBlob registry,
            in NativeArray<PlaybackLayer> layers,
            int targetIndex,
            bool snapBlendWeights,
            out ShapeSample sample)
        {
            sample = default;
            for (int layerIndex = 0; layerIndex < layers.Length; layerIndex++)
            {
                PlaybackLayer layer = layers[layerIndex];
                if ((layer.flags & PlaybackFlags.Active) == 0)
                {
                    continue;
                }

                bool showsOutgoingClip = (layer.flags & PlaybackFlags.Blending) != 0
                    && layer.blendDuration > 0f
                    && layer.blendElapsed < layer.blendDuration * 0.5f;
                int shownClipIndex = showsOutgoingClip ? layer.previousClipIndex : layer.clipIndex;
                if (shownClipIndex < 0 || shownClipIndex >= registry.clips.Length)
                {
                    continue;
                }

                ref ClipBlob shownClip = ref registry.clips[shownClipIndex];
                LoopMode loopMode = ClipSampler.ResolveLoopMode(
                    showsOutgoingClip ? layer.previousLoop : layer.loop, shownClip.defaultLoop);
                float normalizedTime = ClipSampler.MapTimeNormalized(
                    showsOutgoingClip ? layer.previousTime : layer.time, shownClip.duration, loopMode);
                ApplyClipShapes(ref shownClip, targetIndex, normalizedTime, ref sample);
            }

            if (snapBlendWeights)
            {
                sample.blend = AnimationLodResolver.SnapBlendWeight(sample.blend);
            }

            if (sample.blend >= 1f)
            {
                sample.shapeNameHash = sample.blendTargetNameHash;
                sample.blend = 0f;
            }
        }

        /// <returns>False when no clip drives the shape, or the set has no shape of that name; the part then keeps what it shows.</returns>
        public static bool TryResolveIndices(
            ref ShapeSetLookupBlob lookup, in ShapeSample sample, out int shapeIndex, out int blendTargetIndex, out float blend)
        {
            blendTargetIndex = -1;
            blend = 0f;
            if (sample.shapeNameHash == ShapeSetLookupApi.NoShapeHash)
            {
                shapeIndex = -1;
                return false;
            }

            if (!ShapeSetLookupApi.TryFindShapeByHash(ref lookup, sample.shapeNameHash, out shapeIndex))
            {
                return false;
            }

            if (sample.blend > 0f
                && ShapeSetLookupApi.TryFindShapeByHash(ref lookup, sample.blendTargetNameHash, out blendTargetIndex))
            {
                blend = sample.blend;
            }
            else
            {
                blendTargetIndex = shapeIndex;
            }

            return true;
        }
    }
}
