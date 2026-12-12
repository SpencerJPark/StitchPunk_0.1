using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;
using Unity.Entities;
using UnityEngine;

// Adds the health/life components every unit needs. The NUMBERS here are a fallback, not the
// authority: UnitHealthInitSystem overwrites both from UnitSO.maxHealth at spawn, so a spawned unit
// always carries the blob's value and per-prefab tuning would silently do nothing. They still
// matter for an entity that never passes through the spawner — a unit placed directly in a subscene
// — which is the only reason they are still serialized.
public class HealthAuthoring : MonoBehaviour {

    [Tooltip("Fallback only — a spawned unit gets UnitSO.maxHealth instead. Used by units placed " +
             "directly in a scene, which never run the spawn-init health stamp.")]
    public int healthAmount;

    [Tooltip("Fallback only — see Health Amount.")]
    public int healthAmountMax;

    [BakingVersion("stitchpunk", 2)]
    public class Baker : Baker<HealthAuthoring> {
        public override void Bake(HealthAuthoring authoring) {
            Entity entity = GetEntity(TransformUsageFlags.Dynamic);
            AddComponent(entity, new Health {
                healthAmount = authoring.healthAmount,
                healthAmountMax = authoring.healthAmountMax,
            });
            AddComponent<Dead>(entity);
            SetComponentEnabled<Dead>(entity, false);
            AddComponent<BakedDeath>(entity);
            SetComponentEnabled<BakedDeath>(entity, false);
            AddComponent<DeathTierDecided>(entity);
            SetComponentEnabled<DeathTierDecided>(entity, false);
            DynamicBuffer<BakedDeathClipKey> deathClipKeys = AddBuffer<BakedDeathClipKey>(entity);
            BakeDeathClipKeys(deathClipKeys);
            AddComponent<HealRequest>(entity);
            SetComponentEnabled<HealRequest>(entity, false);
            AddComponent<HitFlash>(entity);
            SetComponentEnabled<HitFlash>(entity, false);
            AddComponent<HitPush>(entity);
            SetComponentEnabled<HitPush>(entity, false);
            AddComponent<HitStop>(entity);
            SetComponentEnabled<HitStop>(entity, false);
            AddComponent<MeleeWindUp>(entity);
            SetComponentEnabled<MeleeWindUp>(entity, false);
            AddComponent<Staggered>(entity);
            SetComponentEnabled<Staggered>(entity, false);
            AddComponent<ParryMarked>(entity);
            SetComponentEnabled<ParryMarked>(entity, false);
        }

        // Resolve returns 0 for unregistered names, so all 24 clips must be in the profile or the buffer stays empty and the game falls back.
        private void BakeDeathClipKeys(DynamicBuffer<BakedDeathClipKey> deathClipKeys) {
            ActorAuthoring actorAuthoring = GetComponentInParent<ActorAuthoring>();
            if (actorAuthoring == null || actorAuthoring.profile == null) return;
            ActorProfileAsset profile = actorAuthoring.profile;
            DependsOn(profile);

            HashSet<uint> profileAnimationKeys = new HashSet<uint>();
            for (int layerIndex = 0; layerIndex < profile.layers.Count; layerIndex++) {
                for (int animationIndex = 0; animationIndex < profile.layers[layerIndex].animations.Count; animationIndex++) {
                    profileAnimationKeys.Add(profile.layers[layerIndex].animations[animationIndex].animationKey);
                }
            }

            uint[] resolvedKeys = new uint[DeathDirectionCount * DeathVariantCount];
            for (int directionIndex = 0; directionIndex < DeathDirectionCount; directionIndex++) {
                for (int variantIndex = 0; variantIndex < DeathVariantCount; variantIndex++) {
                    uint animationKey = AnimationNameKeys.Resolve("Death_" + directionIndex + "_" + variantIndex);
                    if (animationKey == 0 || !profileAnimationKeys.Contains(animationKey)) return;
                    resolvedKeys[directionIndex * DeathVariantCount + variantIndex] = animationKey;
                }
            }
            for (int keyIndex = 0; keyIndex < resolvedKeys.Length; keyIndex++) {
                deathClipKeys.Add(new BakedDeathClipKey { animationKey = resolvedKeys[keyIndex] });
            }
        }

        private const int DeathDirectionCount = 8;
        private const int DeathVariantCount = 3;

    }

}
