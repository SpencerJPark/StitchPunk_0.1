using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Unity.Mathematics;
using DotsAnimationToolkit;
using DotsAnimationToolkit.Authoring;
using DotsAnimationToolkit.Editor;

namespace StitchPunk.Editor.ContentAuthoring
{
    // Filler clips for A115 so the merged-VAT pipeline has something to play; real art replaces them later.
    public static class CitizenFillerClips
    {
        private const string ClipSetPath = "Assets/ScriptableObjects/Animations/NewClipSet.asset";
        private const string ProfilePath = "Assets/ScriptableObjects/Animations/MaleCitizen.profile.asset";
        private const string PrefabPath = "Assets/Prefabs/Units/MaleCitizen.prefab";
        private const string PelvisNodePath = "Visual/MaleUnitVisual/Pelvis";
        private const string GetUpName = "GetUp";
        private const float FallbackPelvisRestHeight = 0.5f;
        private const float GetUpDurationSeconds = 1.0f;
        private const float GetUpHoldNormalizedTime = 0.2f;

        [MenuItem("Stitch Punk/Content Authoring/A115 X2 - Author GetUp Clip")]
        public static void AuthorGetUpClip()
        {
            ClipSetAsset clipSet = AssetDatabase.LoadAssetAtPath<ClipSetAsset>(ClipSetPath);
            ActorProfileAsset profile = AssetDatabase.LoadAssetAtPath<ActorProfileAsset>(ProfilePath);
            if (clipSet == null || profile == null)
            {
                Debug.LogError("CitizenFillerClips: clip set or actor profile missing; run the G5 authoring steps first.");
                return;
            }

            ClipAsset getUpClip = GetOrCreateClip(clipSet, GetUpName);
            if (getUpClip == null)
            {
                Debug.LogError("CitizenFillerClips: could not create/find the GetUp clip.");
                return;
            }

            getUpClip.duration = GetUpDurationSeconds;
            getUpClip.defaultLoop = LoopMode.Once;
            getUpClip.frameRate = 30f;
            getUpClip.defaultBlendIn = 0f;
            getUpClip.defaultBlendOut = 0.1f;
            getUpClip.transformTracks.Clear();
            getUpClip.events.Clear();

            // Track keys are offsets from the rest pose, so the end key is zero and the start key is the lying-down offset.
            float pelvisRestHeight = ReadPelvisRestHeight();
            float3 lyingPosition = new float3(0f, -pelvisRestHeight, 0f);
            float3 lyingRotationDegrees = new float3(0f, 0f, 90f);

            TransformTrack pelvisTrack = new TransformTrack
            {
                tagId = TargetTags.Pelvis,
                blendOp = TrackBlendOp.Override,
                channels = AnimatedChannels.PositionXY | AnimatedChannels.Rotation,
            };
            pelvisTrack.keys.Add(MakeTransformKey(0f, lyingPosition, lyingRotationDegrees, Interpolation.Linear));
            pelvisTrack.keys.Add(MakeTransformKey(GetUpHoldNormalizedTime, lyingPosition, lyingRotationDegrees, Interpolation.EaseInOut));
            pelvisTrack.keys.Add(MakeTransformKey(1f, float3.zero, float3.zero, Interpolation.EaseInOut));
            getUpClip.transformTracks.Add(pelvisTrack);

            EditorUtility.SetDirty(getUpClip);
            EditorUtility.SetDirty(clipSet);

            uint getUpAnimationKey = MintOrReuseAnimationName(GetUpName);
            ActorLayerDefinition actionLayer = FindOrCreateLayer(profile, "Action");
            ActorAnimationDefinition getUpAnimation = FindOrCreateAnimation(actionLayer, getUpAnimationKey);
            getUpAnimation.hasDirections = true;
            getUpAnimation.directionSlots.southEast = getUpClip;
            getUpAnimation.directionSlots.targetDirections = AnimationDirections.Two;
            getUpAnimation.loop = LoopMode.Once;
            profile.EnsureStableIds();
            EditorUtility.SetDirty(profile);

            AssetDatabase.SaveAssets();
            Debug.Log("CitizenFillerClips: 'GetUp' authored on the Pelvis target, rest height " + pelvisRestHeight + ".");
        }

        private static float ReadPelvisRestHeight()
        {
            GameObject prefabRoot = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                Transform pelvisNode = prefabRoot.transform.Find(PelvisNodePath);
                if (pelvisNode == null || pelvisNode.localPosition.y <= 0.01f)
                {
                    return FallbackPelvisRestHeight;
                }
                return pelvisNode.localPosition.y;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(prefabRoot);
            }
        }

        private static ClipAsset GetOrCreateClip(ClipSetAsset clipSet, string clipName)
        {
            ClipAsset existingClip = clipSet.clips.FirstOrDefault(clip => clip != null && clip.name == clipName);
            if (existingClip != null)
            {
                return existingClip;
            }

            ClipAsset newClip = ClipAssetUtility.CreateClipInSet(clipSet);
            if (newClip == null)
            {
                return null;
            }
            ClipAssetUtility.RenameClip(newClip, clipName);
            return newClip;
        }

        private static uint MintOrReuseAnimationName(string animationName)
        {
            AnimationNameRegistry registry = VocabularyRegistryProvider.AnimationNames;
            IVocabularyRegistry vocabulary = registry;
            for (int entryIndex = 0; entryIndex < vocabulary.VocabularyEntryCount; entryIndex++)
            {
                if (vocabulary.VocabularyEntryName(entryIndex) == animationName)
                {
                    return vocabulary.VocabularyEntryId(entryIndex);
                }
            }
            uint mintedId = registry.CreateVocabularyEntry(animationName);
            VocabularyRegistryProvider.Persist(registry);
            return mintedId;
        }

        private static ActorLayerDefinition FindOrCreateLayer(ActorProfileAsset profile, string displayName)
        {
            ActorLayerDefinition existingLayer = profile.layers.FirstOrDefault(layer => layer.displayName == displayName);
            if (existingLayer != null)
            {
                return existingLayer;
            }
            ActorLayerDefinition newLayer = new ActorLayerDefinition { displayName = displayName };
            // Insert before the Override bookend (always last) so bookend positions never move.
            profile.layers.Insert(profile.layers.Count - 1, newLayer);
            return newLayer;
        }

        private static ActorAnimationDefinition FindOrCreateAnimation(ActorLayerDefinition layer, uint animationKey)
        {
            ActorAnimationDefinition existingAnimation = layer.animations.FirstOrDefault(animation => animation.animationKey == animationKey);
            if (existingAnimation != null)
            {
                return existingAnimation;
            }
            ActorAnimationDefinition newAnimation = new ActorAnimationDefinition { animationKey = animationKey };
            layer.animations.Add(newAnimation);
            return newAnimation;
        }

        private static TransformKey MakeTransformKey(float normalizedTime, float3 position, float3 rotationDegrees, Interpolation interpolation)
        {
            return new TransformKey
            {
                normalizedTime = normalizedTime,
                position = position,
                rotation = rotationDegrees,
                scale = new float3(1f, 1f, 1f),
                interpolation = interpolation,
            };
        }
    }
}
