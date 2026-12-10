#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace StitchPunk.Editor.ContentAuthoring
{
    // Stitch Punk > Content > Add Travelling Caravans To Open World (TravellingCaravans_System.md). Works on whichever
    // terrain world is open: captures its roads into a road graph, places stop zones beside them and parks NPC caravans
    // in the bays. Everything it makes sits under one root in the world's persistent subscene, and a second run replaces it.
    public static class TravellingCaravanWorldSetup
    {
        const string RootName = "TravellingCaravans";
        const string TravellerCaravanPrefabPath = "Assets/Prefabs/Vehicles/TravellerCaravanSim.prefab";
        const int DefaultCaravanCount = 4;
        // From the road centre line to the middle of a bay: clear of the carriageway, well inside the 30 m road snap.
        const float BayOffsetFromRoadCentreMetres = 9f;
        const float BaySpacingAlongRoadMetres = 16f;
        const float MinimumZoneSeparationMetres = 60f;

        struct ZoneSite
        {
            public Vector3 roadPoint;
            public Vector3 roadDirection;
        }

        [MenuItem("Stitch Punk/Content/Add Travelling Caravans To Open World")]
        static void AddFromMenu()
        {
            Debug.Log("[TravellingCaravans] " + AddToOpenWorldAndReport(DefaultCaravanCount));
        }

        public static string AddToOpenWorldAndReport(int caravanCount)
        {
            for (int sceneIndex = 0; sceneIndex < SceneManager.sceneCount; sceneIndex++)
            {
                if (SceneManager.GetSceneAt(sceneIndex).isDirty)
                    return "Refused: " + SceneManager.GetSceneAt(sceneIndex).path + " has unsaved changes. Save or discard them first.";
            }

            Scene mainScene = SceneManager.GetActiveScene();
            TerrainRoad[] roads = Object.FindObjectsByType<TerrainRoad>(FindObjectsInactive.Exclude);
            if (roads.Length == 0) return "Refused: " + mainScene.path + " has no roads to drive on.";

            string subScenePath = "Assets/Scenes/SubScenes/" + mainScene.name + "_Sub.unity";
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(subScenePath) == null)
                return "Refused: no persistent subscene at " + subScenePath + ".";
            GameObject caravanPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(TravellerCaravanPrefabPath);
            if (caravanPrefab == null) return "Refused: " + TravellerCaravanPrefabPath + " is missing.";

            List<ZoneSite> zoneSites = PickZoneSites(roads);
            if (zoneSites.Count < 2) return "Refused: the roads are too short for two stop zones " + MinimumZoneSeparationMetres + " m apart.";

            Scene subScene = EditorSceneManager.OpenScene(subScenePath, OpenSceneMode.Additive);
            foreach (GameObject rootObject in subScene.GetRootGameObjects())
            {
                if (rootObject.name == RootName) Object.DestroyImmediate(rootObject);
            }

            GameObject root = new GameObject(RootName);
            SceneManager.MoveGameObjectToScene(root, subScene);

            TerrainRoadGraphAuthoring roadGraph = FindInScene<TerrainRoadGraphAuthoring>(subScene);
            if (roadGraph == null) roadGraph = CreateChild(root, "RoadGraph", Vector3.zero).AddComponent<TerrainRoadGraphAuthoring>();
            int capturedRoadCount = roadGraph.CaptureRoadsFromLoadedScenes();
            EditorUtility.SetDirty(roadGraph);

            CreateChild(root, "Settings", Vector3.zero).AddComponent<TravellingCaravanSettingsAuthoring>();
            bool addedClock = false;
            if (FindInScene<WorldClockAuthoring>(subScene) == null)
            {
                CreateChild(root, "WorldClock", Vector3.zero).AddComponent<WorldClockAuthoring>();
                addedClock = true;
            }

            // Towns and a city first, camps last: wagons start in the first bays.
            List<Transform> bayTransforms = new List<Transform>();
            int campCount = 0;
            for (int zoneIndex = 0; zoneIndex < zoneSites.Count; zoneIndex++)
            {
                CaravanStopZoneKind kind = zoneIndex == 0 ? CaravanStopZoneKind.TownParking
                    : zoneIndex == 1 ? CaravanStopZoneKind.CityParking
                    : CaravanStopZoneKind.Camp;
                if (kind == CaravanStopZoneKind.Camp) campCount++;
                int bayCount = kind == CaravanStopZoneKind.Camp ? 2 : 3;
                bayTransforms.AddRange(CreateZone(root, zoneSites[zoneIndex], kind, zoneIndex, bayCount));
            }

            int placedCaravans = 0;
            for (int bayIndex = 0; bayIndex < bayTransforms.Count && placedCaravans < caravanCount; bayIndex += 2)
            {
                GameObject caravan = (GameObject)PrefabUtility.InstantiatePrefab(caravanPrefab, subScene);
                caravan.name = "TravellerCaravan_" + placedCaravans;
                caravan.transform.SetParent(root.transform, true);
                caravan.transform.SetPositionAndRotation(bayTransforms[bayIndex].position, bayTransforms[bayIndex].rotation);
                placedCaravans++;
            }

            EditorSceneManager.MarkSceneDirty(subScene);
            EditorSceneManager.SaveScene(subScene);
            EditorSceneManager.CloseScene(subScene, true);

            return "Added to " + subScenePath + ": road graph from " + capturedRoadCount + " roads, " + zoneSites.Count + " stop zones ("
                + campCount + " camps), " + placedCaravans + " caravans" + (addedClock ? ", and a world clock (there was none)" : "") + ".";
        }

        // Candidate spots along every road, then the ones furthest from each other, so the trips between zones are long.
        static List<ZoneSite> PickZoneSites(TerrainRoad[] roads)
        {
            float[] fractionsAlongRoad = { 0.1f, 0.3f, 0.5f, 0.7f, 0.9f };
            List<ZoneSite> candidates = new List<ZoneSite>();
            foreach (TerrainRoad road in roads)
            {
                if (road.Container == null || road.Container.Splines.Count == 0) continue;
                foreach (float fraction in fractionsAlongRoad)
                {
                    Vector3 roadPoint = road.transform.TransformPoint((Vector3)road.Container.EvaluatePosition(0, fraction));
                    Vector3 roadTangent = road.transform.TransformDirection((Vector3)road.Container.EvaluateTangent(0, fraction));
                    roadTangent.y = 0f;
                    if (roadTangent.sqrMagnitude < 0.0001f) continue;
                    candidates.Add(new ZoneSite { roadPoint = roadPoint, roadDirection = roadTangent.normalized });
                }
            }

            List<ZoneSite> chosen = new List<ZoneSite>();
            if (candidates.Count == 0) return chosen;
            chosen.Add(candidates[0]);
            const int wantedZoneCount = 4;
            while (chosen.Count < wantedZoneCount)
            {
                int furthestIndex = -1;
                float furthestDistance = MinimumZoneSeparationMetres;
                for (int candidateIndex = 0; candidateIndex < candidates.Count; candidateIndex++)
                {
                    float distanceToNearestChosen = float.MaxValue;
                    foreach (ZoneSite site in chosen)
                    {
                        distanceToNearestChosen = Mathf.Min(distanceToNearestChosen, Vector3.Distance(site.roadPoint, candidates[candidateIndex].roadPoint));
                    }
                    if (distanceToNearestChosen <= furthestDistance) continue;
                    furthestDistance = distanceToNearestChosen;
                    furthestIndex = candidateIndex;
                }
                if (furthestIndex < 0) break;
                chosen.Add(candidates[furthestIndex]);
            }
            return chosen;
        }

        // Bays stand in a row beside the road, facing along it, so a wagon pulls off, stops, and pulls back on.
        static List<Transform> CreateZone(GameObject root, ZoneSite site, CaravanStopZoneKind kind, int zoneIndex, int bayCount)
        {
            Vector3 leftOfRoad = new Vector3(-site.roadDirection.z, 0f, site.roadDirection.x);
            Vector3 zoneCentre = site.roadPoint + leftOfRoad * BayOffsetFromRoadCentreMetres;
            GameObject zoneObject = CreateChild(root, "StopZone_" + zoneIndex + "_" + kind, zoneCentre);
            zoneObject.transform.rotation = Quaternion.LookRotation(site.roadDirection, Vector3.up);

            CaravanStopZoneAuthoring zone = zoneObject.AddComponent<CaravanStopZoneAuthoring>();
            zone.kind = kind;
            zone.minimumStayHours = kind == CaravanStopZoneKind.Camp ? 0.5f : 1f;
            zone.maximumStayHours = kind == CaravanStopZoneKind.Camp ? 1.5f : 4f;

            List<Transform> bayTransforms = new List<Transform>();
            for (int bayIndex = 0; bayIndex < bayCount; bayIndex++)
            {
                float alongRoadMetres = (bayIndex - (bayCount - 1) * 0.5f) * BaySpacingAlongRoadMetres;
                GameObject bayObject = CreateChild(zoneObject, "Bay_" + bayIndex, zoneCentre + site.roadDirection * alongRoadMetres);
                bayObject.transform.rotation = zoneObject.transform.rotation;
                zone.bays.Add(bayObject.transform);
                bayTransforms.Add(bayObject.transform);
            }
            return bayTransforms;
        }

        static GameObject CreateChild(GameObject parent, string objectName, Vector3 worldPosition)
        {
            GameObject child = new GameObject(objectName);
            child.transform.SetParent(parent.transform, false);
            child.transform.position = worldPosition;
            return child;
        }

        static T FindInScene<T>(Scene scene) where T : Component
        {
            foreach (GameObject rootObject in scene.GetRootGameObjects())
            {
                T found = rootObject.GetComponentInChildren<T>(true);
                if (found != null) return found;
            }
            return null;
        }
    }
}
#endif
