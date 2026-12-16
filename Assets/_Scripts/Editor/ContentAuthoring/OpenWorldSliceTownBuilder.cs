#if UNITY_EDITOR
using System.Collections.Generic;
using DotsAnimationToolkit.Authoring;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace StitchPunk.Editor.ContentAuthoring
{
    // The small town west of the start: a general store, a gunsmith and an empty shop for the player (Shops_System.md SH-7).
    // Everything it places is under names starting with "Town", so building again replaces the town and nothing else.
    public static class OpenWorldSliceTownBuilder
    {
        const string SubScenePath = "Assets/Scenes/SubScenes/OpenWorldSlice_Sub.unity";
        const string TierSettingsPath = "Assets/ScriptableObjects/AI/SimulationTierSettings.asset";
        const string SliceTierSettingsPath = "Assets/ScriptableObjects/AI/SimulationTierSettings_OpenWorldSlice.asset";
        const string ObjectPrefix = "Town ";
        const float GroundHeight = -0.03f;
        const float StallZ = 6f;
        const float StreetZ = 2f;
        const float HouseZ = 12f;
        // Clear of the house's walls, or the pathfinding grid calls the doorstep blocked.
        const float HouseDoorStepMetres = 3f;

        [MenuItem("Stitch Punk/Content/Build Open World Slice Town")]
        public static void BuildTown()
        {
            for (int sceneIndex = 0; sceneIndex < SceneManager.sceneCount; sceneIndex++)
            {
                if (!SceneManager.GetSceneAt(sceneIndex).isDirty) continue;
                Debug.LogWarning("[Town] Aborted: an open scene has unsaved changes. Save or discard them first.");
                return;
            }

            Scene subScene = EditorSceneManager.OpenScene(SubScenePath, OpenSceneMode.Additive);
            foreach (GameObject rootObject in subScene.GetRootGameObjects())
            {
                if (rootObject.name.StartsWith(ObjectPrefix)) Object.DestroyImmediate(rootObject);
            }

            CreateSceneWideObjects(subScene);
            DistrictAuthoring district = CreateDistrict(subScene);

            PlaceKeepersShop(subScene, district, "General Store", -48f, "Assets/ScriptableObjects/Trade/Shop_GeneralStore.asset", new Color32(96, 122, 84, 255), new Color32(148, 172, 120, 255));
            PlaceKeepersShop(subScene, district, "Gunsmith", -38f, "Assets/ScriptableObjects/Trade/Shop_Gunsmith.asset", new Color32(128, 66, 56, 255), new Color32(176, 104, 84, 255));
            GameObject shopToLet = PlaceStall(subScene, "Shop To Let", -28f, "Assets/ScriptableObjects/Trade/Shop_ToLet.asset");
            PaintStall(shopToLet, new Color32(116, 112, 108, 255), new Color32(152, 148, 142, 255));
            PlaceHouse(subScene, district, "House", -55f);

            PlaceGate(subScene, district, "Gate West", new Vector3(-60f, GroundHeight, StreetZ));
            PlaceGate(subScene, district, "Gate North", new Vector3(-39f, GroundHeight, 20f));
            PlaceSpotWithArt(subScene, ActionType.Loiter, "Bench 1", new Vector3(-43f, GroundHeight, -1f), "TownBench");
            PlaceSpotWithArt(subScene, ActionType.Loiter, "Bench 2", new Vector3(-31f, GroundHeight, -1f), "TownBench");
            PlaceSpotWithArt(subScene, ActionType.EatAtTable, "Table", new Vector3(-50f, GroundHeight, -1f), "TownTable");

            EditorSceneManager.MarkSceneDirty(subScene);
            EditorSceneManager.SaveScene(subScene);
            EditorSceneManager.CloseScene(subScene, true);
            Debug.Log("[Town] Built in " + SubScenePath);
        }

        static void CreateSceneWideObjects(Scene subScene)
        {
            if (MarketStreetSceneBuilder.FindInScene<CitizenRoleLibraryAuthoring>(subScene) == null)
            {
                GameObject libraryObject = MarketStreetSceneBuilder.CreateRootObject(ObjectPrefix + "Role Library", Vector3.zero, subScene);
                libraryObject.AddComponent<CitizenRoleLibraryAuthoring>().library = AssetDatabase.LoadAssetAtPath<CitizenRoleLibrarySO>(MarketStreetSceneBuilder.RoleLibraryPath);
            }
            if (MarketStreetSceneBuilder.FindInScene<SimulationTierSettingsAuthoring>(subScene) == null)
            {
                GameObject settingsObject = MarketStreetSceneBuilder.CreateRootObject(ObjectPrefix + "Simulation Tier Settings", Vector3.zero, subScene);
                settingsObject.AddComponent<SimulationTierSettingsAuthoring>().settings = LoadOrCreateSliceTierSettings();
            }
        }

        // Households need these settings, but the slice is small: everyone keeps thinking wherever the player is, so a raid on the camp
        // or a wolf pack far away behaves as it did before there was a town.
        static SimulationTierSettingsSO LoadOrCreateSliceTierSettings()
        {
            SimulationTierSettingsSO existing = AssetDatabase.LoadAssetAtPath<SimulationTierSettingsSO>(SliceTierSettingsPath);
            if (existing != null) return existing;

            AssetDatabase.CopyAsset(TierSettingsPath, SliceTierSettingsPath);
            SimulationTierSettingsSO settings = AssetDatabase.LoadAssetAtPath<SimulationTierSettingsSO>(SliceTierSettingsPath);
            settings.fullRadiusMetres = 300f;
            settings.puppetRadiusMetres = 400f;
            settings.strategicMixAtWhichRadiiReachZero = 10f;
            settings.maximumFullBrainCost = 1000f;
            settings.pullInOnAttack = false;
            settings.pullInOnTalkApproach = false;
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssetIfDirty(settings);
            return settings;
        }

        static DistrictAuthoring CreateDistrict(Scene subScene)
        {
            DistrictAuthoring district = MarketStreetSceneBuilder.CreateRootObject(ObjectPrefix + "District", new Vector3(-40f, GroundHeight, 4f), subScene).AddComponent<DistrictAuthoring>();
            district.districtId = 1;
            district.radiusMetres = 22f;
            district.mobFullSize = 12;
            district.roleQuotas = new List<DistrictRoleQuotaAuthoring>
            {
                new DistrictRoleQuotaAuthoring { roleIndex = WorldInteractionSetup.ShopperRoleIndex, wantedCount = 5 },
                new DistrictRoleQuotaAuthoring { roleIndex = WorldInteractionSetup.IdlerRoleIndex, wantedCount = 3 },
                new DistrictRoleQuotaAuthoring { roleIndex = WorldInteractionSetup.OldPersonRoleIndex, wantedCount = 2 },
            };
            return district;
        }

        static void PlaceKeepersShop(Scene subScene, DistrictAuthoring district, string shopName, float stallX, string shopAssetPath, Color baseColour, Color secondColour)
        {
            GameObject stall = PlaceStall(subScene, shopName, stallX, shopAssetPath);
            PaintStall(stall, baseColour, secondColour);
            GameObject homeDoor = PlaceHouse(subScene, district, shopName + " House", stallX + 4.5f);
            HeroPostAuthoring heroPost = stall.AddComponent<HeroPostAuthoring>();
            heroPost.district = district;
            heroPost.homeDoor = homeDoor.GetComponent<InteractionAuthoring>();
            heroPost.roleIndex = WorldInteractionSetup.ShopkeeperRoleIndex;
            heroPost.familyRoleIndex = WorldInteractionSetup.IdlerRoleIndex;
            heroPost.minimumFamilySize = 1;
            heroPost.maximumFamilySize = 2;
        }

        // Customers come to a counter's +z, and the stall is turned to face the camera, so they stand on the street side.
        static GameObject PlaceStall(Scene subScene, string shopName, float stallX, string shopAssetPath)
        {
            GameObject stall = PlaceSpotWithArt(subScene, ActionType.WorkAtPost, shopName, new Vector3(stallX, GroundHeight, StallZ), "ShopStall");
            stall.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            stall.transform.Find("ShopStall").localRotation = Quaternion.Euler(0f, 180f, 0f);
            MarketStreetSceneBuilder.AddShopCounter(stall, shopAssetPath);
            return stall;
        }

        static void PaintStall(GameObject stall, Color baseColour, Color secondColour)
        {
            ShapeSetRendererAuthoring stallRenderer = stall.GetComponentInChildren<ShapeSetRendererAuthoring>();
            stallRenderer.baseColour = baseColour;
            stallRenderer.secondColour = secondColour;
        }

        static GameObject PlaceHouse(Scene subScene, DistrictAuthoring district, string houseName, float houseX)
        {
            GameObject house = InstantiateTownPrefab("TownHouse", subScene);
            house.name = ObjectPrefix + houseName;
            house.transform.position = new Vector3(houseX, GroundHeight, HouseZ);
            GameObject walls = new GameObject("Walls") { layer = LayerMask.NameToLayer("PathfindingWalls") };
            walls.transform.SetParent(house.transform, false);
            BoxCollider wallCollider = walls.AddComponent<BoxCollider>();
            wallCollider.center = new Vector3(0f, 1.2f, 0f);
            wallCollider.size = new Vector3(4f, 2.4f, 3f);

            GameObject homeDoor = PlaceSpot(subScene, ActionType.GoHome, houseName + " Door", new Vector3(houseX, GroundHeight, HouseZ - HouseDoorStepMetres));
            homeDoor.GetComponent<PopulationDoorAuthoring>().district = district;
            return homeDoor;
        }

        static void PlaceGate(Scene subScene, DistrictAuthoring district, string gateName, Vector3 position)
        {
            PlaceSpot(subScene, ActionType.PassThroughGate, gateName, position).GetComponent<PopulationDoorAuthoring>().district = district;
        }

        static GameObject PlaceSpotWithArt(Scene subScene, ActionType actionType, string spotName, Vector3 position, string townPrefabName)
        {
            GameObject spot = PlaceSpot(subScene, actionType, spotName, position);
            GameObject art = InstantiateTownPrefab(townPrefabName, subScene);
            art.name = townPrefabName;
            art.transform.SetParent(spot.transform, false);
            return spot;
        }

        static GameObject PlaceSpot(Scene subScene, ActionType actionType, string spotName, Vector3 position)
        {
            GameObject spot = MarketStreetSceneBuilder.InstantiateSpot(actionType, ObjectPrefix + spotName, position, subScene);
            spot.transform.Find("Marker").gameObject.SetActive(false);
            return spot;
        }

        static GameObject InstantiateTownPrefab(string prefabName, Scene subScene)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(WorldCardArtLayouts.TownFolder + prefabName + ".prefab");
            return (GameObject)PrefabUtility.InstantiatePrefab(prefab, subScene);
        }
    }
}
#endif
