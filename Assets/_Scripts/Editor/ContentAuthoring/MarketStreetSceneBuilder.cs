#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace StitchPunk.Editor.ContentAuthoring
{
    public static class MarketStreetSceneBuilder
    {
        public const string MainScenePath = "Assets/Scenes/Sandbox/MarketStreet.unity";
        public const string SubScenePath = "Assets/Scenes/SubScenes/MarketStreet_Sub.unity";

        const string SourceMainScenePath = "Assets/Scenes/Sandbox/TestArea.unity";
        const string SourceSubScenePath = "Assets/Scenes/SubScenes/DOTSTestScene.unity";
        internal const string RoleLibraryPath = "Assets/ScriptableObjects/AI/Roles/_CitizenRoleLibrary.asset";
        const string StoryNpcPrefabPath = "Assets/Prefabs/Units/MaleCitizen.prefab";
        const string ObjectPrefix = "MarketStreet";
        const int DistrictIdentifier = 1;
        const float StreetZ = 10f;
        const string ShopToLetName = "MarketStreet_ShopToLet";
        const int GeneralStoreStallIndex = 2;
        const int GunsmithStallIndex = 3;

        [MenuItem("Stitch Punk/Content/Build Market Street Test Scene")]
        public static void BuildMarketStreetTestScene()
        {
            if (!CopySceneIfMissing(SourceMainScenePath, MainScenePath) || !CopySceneIfMissing(SourceSubScenePath, SubScenePath))
            {
                return;
            }

            for (int sceneIndex = 0; sceneIndex < SceneManager.sceneCount; sceneIndex++)
            {
                if (SceneManager.GetSceneAt(sceneIndex).isDirty)
                {
                    Debug.LogWarning("[MarketStreet] Aborted: an open scene has unsaved changes. Save or discard them first.");
                    return;
                }
            }

            Scene mainScene = EditorSceneManager.OpenScene(MainScenePath, OpenSceneMode.Single);
            Debug.Log("[MarketStreet] Step 2: opened " + MainScenePath);
            if (!PointMainSceneAtSubScene(mainScene))
            {
                return;
            }

            Scene subScene = EditorSceneManager.OpenScene(SubScenePath, OpenSceneMode.Additive);
            Debug.Log("[MarketStreet] Step 3: opened " + SubScenePath);
            DeletePreviousMarketStreetRoots(subScene);

            GameObject streetRoot = new GameObject(ObjectPrefix);
            SceneManager.MoveGameObjectToScene(streetRoot, subScene);

            CreateSceneWideObjects(subScene);

            GameObject districtObject = CreateRootObject("MarketStreet_District", new Vector3(0f, 0f, StreetZ), subScene);
            DistrictAuthoring district = districtObject.AddComponent<DistrictAuthoring>();
            district.districtId = DistrictIdentifier;
            district.radiusMetres = 80f;
            district.mobFullSize = 40;
            district.roleQuotas = new List<DistrictRoleQuotaAuthoring>
            {
                new DistrictRoleQuotaAuthoring { roleIndex = WorldInteractionSetup.ShopperRoleIndex, wantedCount = 30 },
                new DistrictRoleQuotaAuthoring { roleIndex = WorldInteractionSetup.IdlerRoleIndex, wantedCount = 15 },
                new DistrictRoleQuotaAuthoring { roleIndex = WorldInteractionSetup.FactoryWorkerRoleIndex, wantedCount = 10 },
                new DistrictRoleQuotaAuthoring { roleIndex = WorldInteractionSetup.OldPersonRoleIndex, wantedCount = 5 },
            };
            Debug.Log("[MarketStreet] Step 5: district created with 60 filler quota");

            int postCount = 0;
            int doorCount = 0;
            int gateCount = 0;
            int benchCount = 0;
            if (!PlaceStreetSpots(subScene, district, ref postCount, ref doorCount, ref gateCount, ref benchCount))
            {
                return;
            }
            Debug.Log("[MarketStreet] Step 6: placed spots");

            CreateShepherdGroup(subScene);
            CreateStoryNpc(subScene);
            CreateWalls(streetRoot);

            EditorSceneManager.MarkSceneDirty(subScene);
            EditorSceneManager.SaveScene(subScene);
            EditorSceneManager.CloseScene(subScene, true);
            EditorSceneManager.MarkSceneDirty(mainScene);
            EditorSceneManager.SaveScene(mainScene);
            Debug.Log("[MarketStreet] Step 10: done. Posts " + postCount + ", doors " + doorCount + ", gates " + gateCount
                + ", benches " + benchCount + ". Scenes: " + MainScenePath + " and " + SubScenePath);
        }

        static bool CopySceneIfMissing(string sourcePath, string destinationPath)
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(destinationPath) != null)
            {
                Debug.Log("[MarketStreet] Step 1: " + destinationPath + " already exists, kept");
                return true;
            }
            if (!AssetDatabase.CopyAsset(sourcePath, destinationPath))
            {
                Debug.LogError("[MarketStreet] Could not copy " + sourcePath + " to " + destinationPath);
                return false;
            }
            Debug.Log("[MarketStreet] Step 1: copied " + sourcePath + " to " + destinationPath);
            return true;
        }

        static bool PointMainSceneAtSubScene(Scene mainScene)
        {
            Unity.Scenes.SubScene[] subScenes = Object.FindObjectsByType<Unity.Scenes.SubScene>(FindObjectsSortMode.None);
            if (subScenes.Length != 1)
            {
                Debug.LogError("[MarketStreet] Expected exactly one SubScene in " + MainScenePath + " but found " + subScenes.Length);
                return false;
            }
            subScenes[0].SceneAsset = AssetDatabase.LoadAssetAtPath<SceneAsset>(SubScenePath);
            EditorSceneManager.MarkSceneDirty(mainScene);
            EditorSceneManager.SaveScene(mainScene);
            Debug.Log("[MarketStreet] Step 2: SubScene now points at " + SubScenePath);
            return true;
        }

        static void DeletePreviousMarketStreetRoots(Scene subScene)
        {
            foreach (GameObject rootObject in subScene.GetRootGameObjects())
            {
                if (rootObject.name.StartsWith(ObjectPrefix))
                {
                    Object.DestroyImmediate(rootObject);
                }
            }
        }

        internal static GameObject CreateRootObject(string objectName, Vector3 position, Scene subScene)
        {
            GameObject createdObject = new GameObject(objectName);
            createdObject.transform.position = position;
            SceneManager.MoveGameObjectToScene(createdObject, subScene);
            return createdObject;
        }

        internal static T FindInScene<T>(Scene subScene) where T : Component
        {
            foreach (GameObject rootObject in subScene.GetRootGameObjects())
            {
                T found = rootObject.GetComponentInChildren<T>(true);
                if (found != null)
                {
                    return found;
                }
            }
            return null;
        }

        static void CreateSceneWideObjects(Scene subScene)
        {
            WorldClockAuthoring existingClock = FindInScene<WorldClockAuthoring>(subScene);
            if (existingClock == null)
            {
                GameObject clockObject = CreateRootObject("MarketStreet_WorldClock", Vector3.zero, subScene);
                existingClock = clockObject.AddComponent<WorldClockAuthoring>();
            }
            existingClock.secondsPerDay = 240f;

            if (FindInScene<CitizenRoleLibraryAuthoring>(subScene) == null)
            {
                CitizenRoleLibrarySO library = AssetDatabase.LoadAssetAtPath<CitizenRoleLibrarySO>(RoleLibraryPath);
                if (library == null)
                {
                    Debug.LogWarning("[MarketStreet] Role library asset missing at " + RoleLibraryPath);
                }
                GameObject libraryObject = CreateRootObject("MarketStreet_RoleLibrary", Vector3.zero, subScene);
                libraryObject.AddComponent<CitizenRoleLibraryAuthoring>().library = library;
            }

            if (FindInScene<SimulationTierSettingsAuthoring>(subScene) == null)
            {
                Debug.LogWarning("[MarketStreet] No SimulationTierSettingsAuthoring in the subscene; add one before playing.");
            }
            Debug.Log("[MarketStreet] Step 4: scene-wide objects checked");
        }

        internal static GameObject InstantiateSpot(ActionType actionType, string objectName, Vector3 position, Scene subScene)
        {
            GameObject prefab = WorldInteractionSetup.LoadSpotPrefab(actionType);
            if (prefab == null)
            {
                Debug.LogError("[MarketStreet] Missing spot prefab for " + actionType);
                return null;
            }
            GameObject spot = (GameObject)PrefabUtility.InstantiatePrefab(prefab, subScene);
            spot.name = objectName;
            spot.transform.position = position;
            return spot;
        }

        internal static void AddShopCounter(GameObject stall, string shopAssetPath)
        {
            stall.AddComponent<ShopCounterAuthoring>().shop = AssetDatabase.LoadAssetAtPath<ShopSO>(shopAssetPath);
        }

        // At the east end, with room for zombies in a row on both sides. Nobody's post, so no HeroPostAuthoring.
        static bool PlaceShopToLet(Scene subScene)
        {
            foreach (ShopCounterAuthoring shopCounter in Object.FindObjectsByType<ShopCounterAuthoring>(FindObjectsInactive.Include))
                if (shopCounter.name == ShopToLetName) return true;
            GameObject shopToLet = InstantiateSpot(ActionType.WorkAtPost, ShopToLetName, new Vector3(35f, 0f, 6f), subScene);
            if (shopToLet == null) return false;
            AddShopCounter(shopToLet, "Assets/ScriptableObjects/Trade/Shop_ToLet.asset");
            return true;
        }

        // Puts the two shops, the empty one and the shop panel into the scene as it is, without rebuilding the street.
        [MenuItem("Stitch Punk/Content/Add Shops To Market Street")]
        public static void AddShopsToMarketStreet()
        {
            for (int sceneIndex = 0; sceneIndex < SceneManager.sceneCount; sceneIndex++)
            {
                if (!SceneManager.GetSceneAt(sceneIndex).isDirty) continue;
                Debug.LogWarning("[MarketStreet] Aborted: an open scene has unsaved changes. Save or discard them first.");
                return;
            }

            Scene mainScene = EditorSceneManager.OpenScene(MainScenePath, OpenSceneMode.Single);
            TravellingCaravanWorldSetup.AddShopPanelToMainScene(mainScene);
            Scene subScene = EditorSceneManager.OpenScene(SubScenePath, OpenSceneMode.Additive);
            foreach (HeroPostAuthoring heroPost in Object.FindObjectsByType<HeroPostAuthoring>(FindObjectsInactive.Include))
            {
                if (heroPost.gameObject.scene != subScene || heroPost.GetComponent<ShopCounterAuthoring>() != null) continue;
                if (heroPost.name == "MarketStreet_Stall_" + GeneralStoreStallIndex) AddShopCounter(heroPost.gameObject, "Assets/ScriptableObjects/Trade/Shop_GeneralStore.asset");
                if (heroPost.name == "MarketStreet_Stall_" + GunsmithStallIndex) AddShopCounter(heroPost.gameObject, "Assets/ScriptableObjects/Trade/Shop_Gunsmith.asset");
            }
            PlaceShopToLet(subScene);
            EditorSceneManager.MarkSceneDirty(subScene);
            EditorSceneManager.SaveScene(subScene);
            EditorSceneManager.CloseScene(subScene, true);
        }

        static bool PlaceStreetSpots(Scene subScene, DistrictAuthoring district, ref int postCount, ref int doorCount, ref int gateCount, ref int benchCount)
        {
            float[] stallXPositions = { -25f, -15f, -5f, 5f, 15f, 25f };
            for (int stallIndex = 0; stallIndex < stallXPositions.Length; stallIndex++)
            {
                float stallX = stallXPositions[stallIndex];
                GameObject stall = InstantiateSpot(ActionType.WorkAtPost, "MarketStreet_Stall_" + stallIndex, new Vector3(stallX, 0f, 6f), subScene);
                GameObject houseDoor = InstantiateSpot(ActionType.GoHome, "MarketStreet_HouseDoor_" + stallIndex, new Vector3(stallX, 0f, 16f), subScene);
                if (stall == null || houseDoor == null)
                {
                    return false;
                }
                PopulationDoorAuthoring populationDoor = houseDoor.GetComponent<PopulationDoorAuthoring>();
                if (populationDoor == null)
                {
                    Debug.LogError("[MarketStreet] GoHome prefab has no PopulationDoorAuthoring");
                    return false;
                }
                populationDoor.district = district;

                HeroPostAuthoring heroPost = stall.AddComponent<HeroPostAuthoring>();
                heroPost.district = district;
                heroPost.homeDoor = houseDoor.GetComponent<InteractionAuthoring>();
                heroPost.roleIndex = WorldInteractionSetup.ShopkeeperRoleIndex;
                heroPost.familyRoleIndex = WorldInteractionSetup.IdlerRoleIndex;
                heroPost.minimumFamilySize = 1;
                heroPost.maximumFamilySize = 3;
                if (stallIndex == GeneralStoreStallIndex) AddShopCounter(stall, "Assets/ScriptableObjects/Trade/Shop_GeneralStore.asset");
                if (stallIndex == GunsmithStallIndex) AddShopCounter(stall, "Assets/ScriptableObjects/Trade/Shop_Gunsmith.asset");
                postCount++;
                doorCount++;
            }

            float[] gateXPositions = { -45f, 45f };
            for (int gateIndex = 0; gateIndex < gateXPositions.Length; gateIndex++)
            {
                GameObject gate = InstantiateSpot(ActionType.PassThroughGate, "MarketStreet_Gate_" + gateIndex, new Vector3(gateXPositions[gateIndex], 0f, StreetZ), subScene);
                if (gate == null)
                {
                    return false;
                }
                PopulationDoorAuthoring gateDoor = gate.GetComponent<PopulationDoorAuthoring>();
                if (gateDoor == null)
                {
                    Debug.LogError("[MarketStreet] PassThroughGate prefab has no PopulationDoorAuthoring");
                    return false;
                }
                gateDoor.district = district;
                gateCount++;
            }

            float[] benchXPositions = { -20f, -10f, 10f, 20f };
            for (int benchIndex = 0; benchIndex < benchXPositions.Length; benchIndex++)
            {
                GameObject bench = InstantiateSpot(ActionType.Loiter, "MarketStreet_Bench_" + benchIndex, new Vector3(benchXPositions[benchIndex], 0f, 12f), subScene);
                if (bench == null)
                {
                    return false;
                }
                benchCount++;
            }

            GameObject tavernTable = InstantiateSpot(ActionType.EatAtTable, "MarketStreet_TavernTable", new Vector3(0f, 0f, 13f), subScene);
            return tavernTable != null && PlaceShopToLet(subScene);
        }

        static void CreateShepherdGroup(Scene subScene)
        {
            System.Type crowdGroupType = System.Type.GetType("CrowdGroupAuthoring, StitchPunk.Authoring");
            if (crowdGroupType == null)
            {
                Debug.LogWarning("[MarketStreet] Step 7: CrowdGroupAuthoring type not found, shepherd group skipped");
                return;
            }
            GameObject groupObject = CreateRootObject("MarketStreet_ShepherdGroup", new Vector3(-35f, 0f, StreetZ), subScene);
            Component group = groupObject.AddComponent(crowdGroupType);
            SerializedObject serializedGroup = new SerializedObject(group);
            serializedGroup.FindProperty("groupId").intValue = 1;
            serializedGroup.FindProperty("memberCount").intValue = 6;
            serializedGroup.FindProperty("roleIndex").intValue = WorldInteractionSetup.ShopperRoleIndex;
            serializedGroup.ApplyModifiedPropertiesWithoutUndo();
            Debug.Log("[MarketStreet] Step 7: shepherd group created");
        }

        static void CreateStoryNpc(Scene subScene)
        {
            GameObject npcPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(StoryNpcPrefabPath);
            if (npcPrefab == null)
            {
                Debug.LogWarning("[MarketStreet] Step 8: story NPC prefab missing at " + StoryNpcPrefabPath);
                return;
            }
            GameObject npc = (GameObject)PrefabUtility.InstantiatePrefab(npcPrefab, subScene);
            npc.name = "MarketStreet_StoryNpc";
            npc.transform.position = new Vector3(0f, 0f, 4f);
            System.Type storyNpcType = System.Type.GetType("StoryNpcAuthoring, StitchPunk.Authoring");
            if (storyNpcType == null)
            {
                Debug.LogWarning("[MarketStreet] Step 8: StoryNpcAuthoring type not found, component not added");
            }
            else
            {
                npc.AddComponent(storyNpcType);
            }
            Debug.Log("[MarketStreet] Step 8: story NPC created");
        }

        static void CreateWalls(GameObject streetRoot)
        {
            int wallLayer = LayerMask.NameToLayer("PathfindingWalls");
            if (wallLayer < 0)
            {
                Debug.LogWarning("[MarketStreet] Layer PathfindingWalls not found, walls stay on Default");
            }
            Vector3[] wallPositions = { new Vector3(0f, 1.5f, 19f), new Vector3(0f, 1.5f, 1f) };
            for (int wallIndex = 0; wallIndex < wallPositions.Length; wallIndex++)
            {
                GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wall.name = "MarketStreet_Wall_" + wallIndex;
                wall.transform.SetParent(streetRoot.transform, false);
                wall.transform.position = wallPositions[wallIndex];
                wall.transform.localScale = new Vector3(100f, 3f, 1f);
                if (wallLayer >= 0)
                {
                    wall.layer = wallLayer;
                }
            }
            Debug.Log("[MarketStreet] Step 9: walls created");
        }
    }
}
#endif
