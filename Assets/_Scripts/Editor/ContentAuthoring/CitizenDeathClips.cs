using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using DotsAnimationToolkit;
using DotsAnimationToolkit.Authoring;
using DotsAnimationToolkit.Editor;

namespace StitchPunk.Editor.ContentAuthoring
{
    // Generates the 24 baked death clips for the citizen and registers each as a one-shot animation so HealthAuthoring can bake their keys.
    public static class CitizenDeathClips
    {
        private const string RigPath = "Assets/ScriptableObjects/Animations/NewRig.asset";
        private const string ClipSetPath = "Assets/ScriptableObjects/Animations/NewClipSet.asset";
        private const string ProfilePath = "Assets/ScriptableObjects/Animations/MaleCitizen.profile.asset";
        // A merged group draws one layer only (its VAT driving layer, the Base layer here): a death on Action would not show.
        private const string DeathLayerName = "Base";
        private const int DirectionCount = 8;
        private const int VariantCount = 3;
        private const float DeathSeconds = 1.5f;
        private const float FramesPerSecond = 30f;
        private const float LaunchSpeed = 4f;

        [MenuItem("Stitch Punk/Content Authoring/A115 - Generate Citizen Death Clips")]
        public static void GenerateAndRegisterDeathClipsMenu()
        {
            Debug.Log(GenerateAndRegisterDeathClips());
        }

        public static string GenerateAndRegisterDeathClips()
        {
            RigAsset rig = AssetDatabase.LoadAssetAtPath<RigAsset>(RigPath);
            ClipSetAsset clipSet = AssetDatabase.LoadAssetAtPath<ClipSetAsset>(ClipSetPath);
            ActorProfileAsset profile = AssetDatabase.LoadAssetAtPath<ActorProfileAsset>(ProfilePath);
            if (rig == null || clipSet == null || profile == null)
            {
                return "CitizenDeathClips: rig, clip set or actor profile missing; nothing written.";
            }

            List<ClipAsset> writtenClips = DeathClipWriter.WriteDeathClips(rig, clipSet, DirectionCount, VariantCount, DeathSeconds, FramesPerSecond, LaunchSpeed);
            ActorLayerDefinition deathLayer = FindOrCreateLayer(profile, DeathLayerName);

            int animationsAdded = 0;
            int animationsUpdated = 0;
            for (int clipIndex = 0; clipIndex < writtenClips.Count; clipIndex++)
            {
                ClipAsset deathClip = writtenClips[clipIndex];
                if (deathClip == null) continue;

                uint animationKey = MintOrReuseAnimationName(deathClip.name);
                ActorAnimationDefinition existingAnimation = FindAnimationInProfile(profile, animationKey);
                bool isNew = existingAnimation == null;
                ActorAnimationDefinition animation = existingAnimation ?? new ActorAnimationDefinition { animationKey = animationKey };
                if (!deathLayer.animations.Contains(animation))
                {
                    for (int layerIndex = 0; layerIndex < profile.layers.Count; layerIndex++) profile.layers[layerIndex].animations.Remove(animation);
                    deathLayer.animations.Add(animation);
                }

                animation.hasDirections = false;
                animation.clip = deathClip;
                animation.loop = LoopMode.Hold; // Once would deactivate the layer at the end and the sampled head would snap back to rest
                if (isNew) animationsAdded++;
                else animationsUpdated++;
            }

            profile.EnsureStableIds();
            EditorUtility.SetDirty(profile);
            EditorUtility.SetDirty(clipSet);
            AssetDatabase.SaveAssets();
            return "CitizenDeathClips: " + writtenClips.Count + " clips written, " + animationsAdded + " animations added, " + animationsUpdated + " updated.";
        }

        private static ActorAnimationDefinition FindAnimationInProfile(ActorProfileAsset profile, uint animationKey)
        {
            for (int layerIndex = 0; layerIndex < profile.layers.Count; layerIndex++)
            {
                ActorAnimationDefinition match = profile.layers[layerIndex].animations.FirstOrDefault(animation => animation.animationKey == animationKey);
                if (match != null) return match;
            }
            return null;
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
            if (existingLayer != null) return existingLayer;
            ActorLayerDefinition newLayer = new ActorLayerDefinition { displayName = displayName };
            // Insert before the Override bookend (always last) so bookend positions never move.
            profile.layers.Insert(profile.layers.Count - 1, newLayer);
            return newLayer;
        }
    }
}
