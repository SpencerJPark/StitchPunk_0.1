using System.Collections.Generic;
using DotsAnimationToolkit;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

// Root of a character rig. Replaced the old AnimatorAuthoring + DesignAuthoring pair (ragdoll root config is the toolkit's now) in
// a single component on the body root:
//   • design state on a linked design entity (PersistedDesign, CharacterPalette, payload, RandomTagOption); root keeps
//     RandomizeDesign + ChangeDesignRequest flag + UnitDesignRef,
//   • an empty BodyPart buffer that CharacterRigBakingSystem / BodyPartInitSystem fill from descendants.
// Animation and ragdoll baking (starting layers, AnimationCommand buffer, RagdollActor/RagdollLaunch)
// is the toolkit's own ActorAuthoring component, added directly to the rig root alongside this one —
// see the Animation Toolkit Migration spec. The toolkit adds RagdollActor/RagdollLaunch automatically
// once the rig declares any ragdoll body; there is nothing for this baker to add.
public class CharacterRigAuthoring : MonoBehaviour
{
    [Header("Design")]
    [Tooltip("Pre-placed (subscene-baked) units never pass through the runtime spawner, so the design " +
             "pipeline never runs on them. Check this to enable NewlySpawned at bake so they roll + apply " +
             "a random design once on load. Leave unchecked for prefabs spawned at runtime.")]
    public bool reloadDesign;

    [Tooltip("What a random spawn may roll, per shape-tag group: the character picks ONE tag per group " +
             "from these lists (e.g. Skin: Pale/Tan/Dark). Designs whose tag is listed nowhere (e.g. " +
             "\"Zombie\") are reachable only via ChangeDesignRequest. Authoring decides randomness — " +
             "the UnitPartSO assets stay purely descriptive.")]
    public List<RandomTagGroup> randomTags = new();

    [System.Serializable]
    public class RandomTagGroup
    {
        [Tooltip("Shape-tag group name, matching UnitPartSO.group (e.g. \"Skin\", \"Hair\").")]
        public string group = "";

        [Tooltip("The tags a random spawn may roll for this group.")]
        public List<string> tags = new();
    }

    [BakingVersion("stitchpunk", 2)]
    public class Baker : Baker<CharacterRigAuthoring>
    {
        public override void Bake(CharacterRigAuthoring authoring)
        {
            Entity entity = GetEntity(TransformUsageFlags.Dynamic);

            // --- Unified body-part registry (assembled by CharacterRigBakingSystem / BodyPartInitSystem) ---
            AddBuffer<BodyPart>(entity);
            AddComponent<CharacterRigConfig>(entity);

            // Facing (DirectionFacing_System.md §4): derived state, written only by UnitFacingSystem.
            // South = facing the camera, the same head-on default the rest pose already reads as.
            AddComponent(entity, new UnitFacing { current = Direction.South });

            // Camera-visibility gate (starts visible; CameraVisibilitySystem flips it from CameraView).
            AddComponent<CameraVisible>(entity);
            SetComponentEnabled<CameraVisible>(entity, true);

            // --- Design ---
            AddComponent<RandomizeDesign>(entity);
            SetComponentEnabled<RandomizeDesign>(entity, true);
            AddComponent<ChangeDesignRequest>(entity);
            SetComponentEnabled<ChangeDesignRequest>(entity, false);

            // Design state lives off the root to save root chunk memory; it rides in the root's LinkedEntityGroup.
            Entity designEntity = CreateAdditionalEntity(TransformUsageFlags.None, false, "Design");
            AddComponent(entity, new UnitDesignRef { designEntity = designEntity });
            AddComponent(designEntity, new PersistedDesign());
            AddComponent(designEntity, new CharacterPalette());
            AddComponent(designEntity, new ChangeDesignRequestPayload());

            // Authoring-decided random roll pool: one entry per (group, tag) a spawn may roll.
            DynamicBuffer<RandomTagOption> randomTagOptions = AddBuffer<RandomTagOption>(designEntity);
            foreach (RandomTagGroup tagGroup in authoring.randomTags)
            {
                if (tagGroup == null || string.IsNullOrEmpty(tagGroup.group)) continue;

                foreach (string tagName in tagGroup.tags)
                {
                    if (string.IsNullOrEmpty(tagName)) continue;

                    RandomTagOption option = default;
                    option.group.CopyFromTruncated(tagGroup.group);
                    option.tag.CopyFromTruncated(tagName);
                    randomTagOptions.Add(option);
                }
            }

            if (authoring.reloadDesign)
                AddComponent<DesignReloadOnBake>(entity);
        }
    }
}
