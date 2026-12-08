#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace StitchPunk.Editor.ContentAuthoring
{
    // Creates the Simulation Tiers world-spot assets and placeholder prefabs. Safe to run twice: assets are created only when
    // missing, fields are rewritten every run, list entries are added only when absent, existing prefabs are left alone.
    public static class WorldInteractionSetup
    {
        public const int FactoryWorkerRoleIndex = 0;
        public const int ShopkeeperRoleIndex = 1;
        public const int OldPersonRoleIndex = 2;
        public const int IdlerRoleIndex = 3;
        public const int ShopperRoleIndex = 6;

        const string InteractionFolder = "Assets/ScriptableObjects/Interactions";
        const string BehaviourFolder = "Assets/ScriptableObjects/AI/Behaviours";
        const string ActionFolder = "Assets/ScriptableObjects/AI/Actions";
        const string ModuleFolder = "Assets/ScriptableObjects/AI/Modules";
        const string BrainPath = "Assets/ScriptableObjects/AI/Brains/HumanBaseBrain.asset";
        const string RoleFolder = "Assets/ScriptableObjects/AI/Roles";
        const string PrefabFolder = "Assets/Prefabs/Interactions";

        struct SpotDefinition
        {
            public string fileName;
            public ActionType actionType;
            public ScheduleBlock scheduleBlock;
            public bool isLongStay;
            public bool hidesOccupant;
            public int maxOccupants;
            public float duration;
            public bool addsPopulationDoor;
        }

        struct RoleDefinition
        {
            public string fileName;
            public bool isHeroRole;
            public float[] startHours;
            public ScheduleBlock[] blocks;
        }

        static readonly SpotDefinition[] SpotDefinitions =
        {
            new SpotDefinition { fileName = "WorkPost", actionType = ActionType.WorkAtPost, scheduleBlock = ScheduleBlock.Work, isLongStay = true, hidesOccupant = false, maxOccupants = 1, duration = 20f },
            new SpotDefinition { fileName = "HomeDoor", actionType = ActionType.GoHome, scheduleBlock = ScheduleBlock.Sleep, isLongStay = false, hidesOccupant = true, maxOccupants = 0, duration = 4f, addsPopulationDoor = true },
            new SpotDefinition { fileName = "TavernTable", actionType = ActionType.EatAtTable, scheduleBlock = ScheduleBlock.Eat, isLongStay = false, hidesOccupant = false, maxOccupants = 4, duration = 15f },
            new SpotDefinition { fileName = "Bench", actionType = ActionType.Loiter, scheduleBlock = ScheduleBlock.Leisure, isLongStay = false, hidesOccupant = false, maxOccupants = 3, duration = 12f },
            new SpotDefinition { fileName = "TownGate", actionType = ActionType.PassThroughGate, scheduleBlock = ScheduleBlock.Travel, isLongStay = false, hidesOccupant = true, maxOccupants = 0, duration = 2f, addsPopulationDoor = true },
            new SpotDefinition { fileName = "FishingSpot", actionType = ActionType.Fish, scheduleBlock = ScheduleBlock.Work, isLongStay = true, hidesOccupant = false, maxOccupants = 1, duration = 20f },
            new SpotDefinition { fileName = "Campfire", actionType = ActionType.RestAtCampfire, scheduleBlock = ScheduleBlock.Leisure, isLongStay = false, hidesOccupant = false, maxOccupants = 6, duration = 15f },
        };

        static readonly RoleDefinition[] RoleDefinitions =
        {
            new RoleDefinition { fileName = "FactoryWorker", startHours = new float[] { 6, 12, 13, 18, 22 },
                blocks = new ScheduleBlock[] { ScheduleBlock.Work, ScheduleBlock.Eat, ScheduleBlock.Work, ScheduleBlock.Leisure, ScheduleBlock.Sleep } },
            new RoleDefinition { fileName = "Shopkeeper", isHeroRole = true, startHours = new float[] { 7, 19, 22 },
                blocks = new ScheduleBlock[] { ScheduleBlock.Work, ScheduleBlock.Leisure, ScheduleBlock.Sleep } },
            new RoleDefinition { fileName = "OldPerson", startHours = new float[] { 8, 12, 13, 20 },
                blocks = new ScheduleBlock[] { ScheduleBlock.Leisure, ScheduleBlock.Eat, ScheduleBlock.Leisure, ScheduleBlock.Sleep } },
            new RoleDefinition { fileName = "Idler", startHours = new float[] { 9, 13, 14, 23 },
                blocks = new ScheduleBlock[] { ScheduleBlock.Leisure, ScheduleBlock.Eat, ScheduleBlock.Leisure, ScheduleBlock.Sleep } },
            new RoleDefinition { fileName = "Child", startHours = new float[] { 8, 12, 13, 19 },
                blocks = new ScheduleBlock[] { ScheduleBlock.Leisure, ScheduleBlock.Eat, ScheduleBlock.Leisure, ScheduleBlock.Sleep } },
            new RoleDefinition { fileName = "NightWorker", startHours = new float[] { 20, 2, 3, 8 },
                blocks = new ScheduleBlock[] { ScheduleBlock.Work, ScheduleBlock.Eat, ScheduleBlock.Work, ScheduleBlock.Sleep } },
            new RoleDefinition { fileName = "Shopper", startHours = new float[] { 9, 10, 12, 13, 18, 20 },
                blocks = new ScheduleBlock[] { ScheduleBlock.Travel, ScheduleBlock.Leisure, ScheduleBlock.Eat, ScheduleBlock.Leisure, ScheduleBlock.Travel, ScheduleBlock.Sleep } },
            new RoleDefinition { fileName = "Fisherman", startHours = new float[] { 5, 12, 13, 17, 21 },
                blocks = new ScheduleBlock[] { ScheduleBlock.Work, ScheduleBlock.Eat, ScheduleBlock.Work, ScheduleBlock.Leisure, ScheduleBlock.Sleep } },
        };

        static int createdCount;
        static int updatedCount;

        [MenuItem("Stitch Punk/Content/Create World Interaction Assets")]
        public static void CreateWorldInteractionAssets()
        {
            createdCount = 0;
            updatedCount = 0;

            List<InteractionSO> interactions = CreateInteractionAssets();
            BehaviorSO useSpotBehaviour = CreateUseSpotBehaviour();
            List<UtilityActionSO> actions = CreateActions(useSpotBehaviour);
            CreateModuleAndAttachToBrain(actions);
            CreateRoles();
            CreateSpotPrefabs();

            Debug.Log("World interaction setup: " + createdCount + " assets created, " + updatedCount + " updated ("
                + interactions.Count + " interactions, " + actions.Count + " actions).");
        }

        public static GameObject LoadSpotPrefab(ActionType actionType)
        {
            foreach (SpotDefinition definition in SpotDefinitions)
            {
                if (definition.actionType == actionType)
                {
                    return AssetDatabase.LoadAssetAtPath<GameObject>(PrefabFolder + "/" + definition.fileName + ".prefab");
                }
            }
            return null;
        }

        static T LoadOrCreate<T>(string assetPath) where T : ScriptableObject
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(assetPath);
            if (asset != null)
            {
                updatedCount++;
                return asset;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(assetPath));
            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, assetPath);
            createdCount++;
            return asset;
        }

        static void SaveAsset(Object asset)
        {
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssetIfDirty(asset);
        }

        static List<InteractionSO> CreateInteractionAssets()
        {
            InteractionLibrarySO library = LoadOrCreate<InteractionLibrarySO>(InteractionFolder + "/_InteractionLibrary.asset");
            List<InteractionSO> interactions = new List<InteractionSO>();
            foreach (SpotDefinition definition in SpotDefinitions)
            {
                InteractionSO interaction = LoadOrCreate<InteractionSO>(InteractionFolder + "/" + definition.fileName + ".asset");
                interaction.interactionActionType = definition.actionType;
                interaction.priority = 1;
                interaction.range = 1.5f;
                interaction.factionsThatCanInteractWith = new FactionType[] { FactionType.Citizens, FactionType.Bandits };
                interaction.scheduleBlock = definition.scheduleBlock;
                interaction.isLongStay = definition.isLongStay;
                interaction.hidesOccupant = definition.hidesOccupant;
                interaction.maxOccupants = definition.maxOccupants;
                interaction.duration = definition.duration;
                SaveAsset(interaction);
                if (!library.interactions.Contains(interaction))
                {
                    library.interactions.Add(interaction);
                }
                interactions.Add(interaction);
            }
            SaveAsset(library);
            return interactions;
        }

        static BehaviorSO CreateUseSpotBehaviour()
        {
            BehaviorSO behaviour = LoadOrCreate<BehaviorSO>(BehaviourFolder + "/UseSpotBehaviour.asset");
            behaviour.behaviorType = BehaviorType.UseSpot;
            behaviour.executionSequence = new List<BehaviorCommandAuthoring>
            {
                new BehaviorCommandAuthoring { type = BehaviorCommandType.Approach, FloatParam = 1.35f, IntParam = 0 },
                new BehaviorCommandAuthoring { type = BehaviorCommandType.WaitTime, Duration = 12f },
                new BehaviorCommandAuthoring { type = BehaviorCommandType.ReleaseInteraction, FloatParam = 30f },
            };
            behaviour.interruptionCleanup = new List<BehaviorCommandAuthoring>
            {
                new BehaviorCommandAuthoring { type = BehaviorCommandType.ReleaseInteraction, FloatParam = 30f },
            };
            SaveAsset(behaviour);

            BehaviorLibrarySO library = LoadOrCreate<BehaviorLibrarySO>(BehaviourFolder + "/_BehaviorLibrary.asset");
            if (!library.behaviors.Contains(behaviour))
            {
                library.behaviors.Add(behaviour);
            }
            SaveAsset(library);
            return behaviour;
        }

        static ConsiderationAuthoring BuildDistanceConsideration()
        {
            UtilityActionSO sitAction = AssetDatabase.LoadAssetAtPath<UtilityActionSO>(ActionFolder + "/SitAction.asset");
            if (sitAction != null)
            {
                foreach (ConsiderationAuthoring source in sitAction.considerations)
                {
                    if (source.input != ConsiderationType.Motivation)
                    {
                        return new ConsiderationAuthoring
                        {
                            input = source.input,
                            needType = source.needType,
                            traitType = source.traitType,
                            weight = source.weight,
                            curve = new AnimationCurve(source.curve.keys),
                        };
                    }
                }
            }
            Debug.LogWarning("World interaction setup: SitAction has no non-motivation consideration, using a linear distance curve.");
            return new ConsiderationAuthoring
            {
                input = ConsiderationType.DistanceToTarget,
                curve = AnimationCurve.Linear(0f, 1f, 1f, 0.2f),
            };
        }

        static List<UtilityActionSO> CreateActions(BehaviorSO useSpotBehaviour)
        {
            List<UtilityActionSO> actions = new List<UtilityActionSO>();
            foreach (SpotDefinition definition in SpotDefinitions)
            {
                UtilityActionSO action = LoadOrCreate<UtilityActionSO>(ActionFolder + "/" + definition.actionType + "Action.asset");
                action.actionType = definition.actionType;
                action.priority = AIPriorityTier.Ambient;
                action.behavior = useSpotBehaviour;
                action.considerations = new List<ConsiderationAuthoring> { BuildDistanceConsideration() };
                SaveAsset(action);
                actions.Add(action);
            }
            return actions;
        }

        static void CreateModuleAndAttachToBrain(List<UtilityActionSO> actions)
        {
            BehaviourModuleSO module = LoadOrCreate<BehaviourModuleSO>(ModuleFolder + "/WorldSpotsModule.asset");
            module.displayName = "World Spots";
            module.actions = new List<UtilityActionSO>(actions);
            SaveAsset(module);

            BrainSO brain = AssetDatabase.LoadAssetAtPath<BrainSO>(BrainPath);
            if (brain == null)
            {
                Debug.LogWarning("World interaction setup: " + BrainPath + " not found, module not attached.");
                return;
            }
            if (!brain.modules.Contains(module))
            {
                brain.modules.Add(module);
                SaveAsset(brain);
            }
        }

        static void CreateRoles()
        {
            CitizenRoleLibrarySO library = LoadOrCreate<CitizenRoleLibrarySO>(RoleFolder + "/_CitizenRoleLibrary.asset");
            library.roles = new List<CitizenRoleSO>();
            foreach (RoleDefinition definition in RoleDefinitions)
            {
                CitizenRoleSO role = LoadOrCreate<CitizenRoleSO>(RoleFolder + "/" + definition.fileName + ".asset");
                role.isHeroRole = definition.isHeroRole;
                role.schedule = new List<ScheduleEntryAuthoring>();
                for (int entryIndex = 0; entryIndex < definition.startHours.Length; entryIndex++)
                {
                    role.schedule.Add(new ScheduleEntryAuthoring { startHour = definition.startHours[entryIndex], block = definition.blocks[entryIndex] });
                }
                SaveAsset(role);
                library.roles.Add(role);
            }
            SaveAsset(library);
        }

        static void CreateSpotPrefabs()
        {
            Directory.CreateDirectory(PrefabFolder);
            foreach (SpotDefinition definition in SpotDefinitions)
            {
                string prefabPath = PrefabFolder + "/" + definition.fileName + ".prefab";
                if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) != null)
                {
                    continue;
                }

                GameObject root = new GameObject(definition.fileName);
                InteractionAuthoring interactionAuthoring = root.AddComponent<InteractionAuthoring>();
                interactionAuthoring.actionType = definition.actionType;
                interactionAuthoring.playerInteractable = false;
                if (definition.addsPopulationDoor)
                {
                    root.AddComponent<PopulationDoorAuthoring>();
                }

                GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Cube);
                marker.name = "Marker";
                Object.DestroyImmediate(marker.GetComponent<Collider>());
                marker.transform.SetParent(root.transform, false);
                marker.transform.localScale = new Vector3(0.6f, 1.0f, 0.6f);
                marker.transform.localPosition = new Vector3(0f, 0.5f, 0f);

                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                Object.DestroyImmediate(root);
                createdCount++;
            }
        }
    }
}
#endif
