#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace StitchPunk.Editor.ContentAuthoring
{
    // Stitch Punk > Content > Add Travelling Caravans To Open World (TravellingCaravans_System.md). Works on whichever
    // terrain world is open: captures its roads into a road graph, builds a small town and a camp on the loop road (when
    // the world has one), a city stop and a far camp on the other roads, and parks trader, traveller and bandit wagons
    // in the bays. Everything it makes sits under one root in the world's persistent subscene, and a second run replaces it.
    public static class TravellingCaravanWorldSetup
    {
        const string RootName = "TravellingCaravans";
        const string TravellerCaravanPrefabPath = "Assets/Prefabs/Vehicles/TravellerCaravanSim.prefab";
        const string TravellerMaterialPath = "Assets/Materials/Objects/CaravanColor_Traveller.mat";
        const string HousePrefabPath = "Assets/Prefabs/Terrain/Placeholders/HamletHouse_Placeholder.prefab";
        const string BenchPrefabPath = "Assets/Prefabs/Interactions/Bench.prefab";
        const string CampfirePrefabPath = "Assets/Prefabs/Interactions/Campfire.prefab";
        const string ShopPanelObjectName = "ShopUI";
        const int DefaultCaravanCount = 6;
        const int WantedZoneCount = 4;
        // From the road centre line to the middle of a bay: clear of the carriageway, well inside the 30 m road snap.
        const float BayOffsetFromRoadCentreMetres = 14f;
        const float BaySpacingAlongRoadMetres = 16f;
        const float MinimumZoneSeparationMetres = 60f;
        // Nothing is built this close to any road's centre line.
        const float BuildingClearOfRoadsMetres = 16f;

        static readonly List<Vector3> roadPointsToKeepClearOf = new List<Vector3>();
        static bool zoneGuardActive;
        static CaravanSafeLandRect zoneGuardRect;
        const float BuildingClearOfPlayerCaravanMetres = 30f;
        static readonly List<Vector3> playerCaravanPointsToKeepClearOf = new List<Vector3>();

        struct ZoneSite
        {
            public Vector3 roadPoint;
            public Vector3 roadDirection;
            public CaravanStopZoneKind kind;
        }

        // Mostly traders and travellers, one bandit wagon, in the order the bays are filled (owner answer 1).
        static readonly CaravanCrewKind[] CrewKindsInBayOrder =
        {
            CaravanCrewKind.Trader, CaravanCrewKind.Traveller, CaravanCrewKind.Traveller,
            CaravanCrewKind.Trader, CaravanCrewKind.Trader, CaravanCrewKind.Bandit,
        };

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
            // FindObjectsByType has no fixed order: unsorted, every run laid the stops out differently.
            System.Array.Sort(roads, (TerrainRoad firstRoad, TerrainRoad secondRoad) => string.CompareOrdinal(firstRoad.name, secondRoad.name));

            string subScenePath = "Assets/Scenes/SubScenes/" + mainScene.name + "_Sub.unity";
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(subScenePath) == null)
                return "Refused: no persistent subscene at " + subScenePath + ".";
            GameObject caravanPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(TravellerCaravanPrefabPath);
            if (caravanPrefab == null) return "Refused: " + TravellerCaravanPrefabPath + " is missing.";

            SampleRoadPoints(roads);

            // Made before the subscene opens: a wagon instantiated in the same step that first saves its prefab lands at the origin.
            foreach (CaravanCrewKind crewKind in CrewKindsInBayOrder) EnsureCaravanPrefabOfKind(crewKind, caravanPrefab);

            Scene subScene = EditorSceneManager.OpenScene(subScenePath, OpenSceneMode.Additive);
            bool keepOnLand = TryReadSafeLand(subScene, out CaravanSafeLandRect safeLand);
            zoneGuardActive = keepOnLand;
            zoneGuardRect = safeLand;
            List<ZoneSite> zoneSites = PickZoneSites(roads);
            zoneGuardActive = false;
            if (zoneSites.Count < 2)
            {
                EditorSceneManager.CloseScene(subScene, true);
                return "Refused: the roads are too short for two stop zones " + MinimumZoneSeparationMetres + " m apart"
                    + (keepOnLand ? " on land inside the world edge" : "") + ".";
            }

            foreach (GameObject rootObject in subScene.GetRootGameObjects())
            {
                if (rootObject.name == RootName) Object.DestroyImmediate(rootObject);
            }

            GameObject root = new GameObject(RootName);
            SceneManager.MoveGameObjectToScene(root, subScene);

            playerCaravanPointsToKeepClearOf.Clear();
            foreach (GameObject rootObject in subScene.GetRootGameObjects())
            {
                foreach (WorkstationAuthoring playerCaravan in rootObject.GetComponentsInChildren<WorkstationAuthoring>())
                    playerCaravanPointsToKeepClearOf.Add(playerCaravan.transform.position);
            }

            TerrainRoadGraphAuthoring roadGraph = FindInScene<TerrainRoadGraphAuthoring>(subScene);
            if (roadGraph == null) roadGraph = CreateChild(root, "RoadGraph", Vector3.zero).AddComponent<TerrainRoadGraphAuthoring>();
            int capturedRoadCount = roadGraph.CaptureRoadsFromLoadedScenes();
            int keptStretchCount = 0;
            if (keepOnLand)
            {
                // An empty list would make the baker read every road at bake time, sea included.
                List<Vector3[]> runsInside = new List<Vector3[]>();
                foreach (CapturedRoadPolyline captured in roadGraph.capturedRoadPolylines)
                    CaravanWorldEdgeGuard.AppendRunsInside(captured.points, safeLand, runsInside);
                if (runsInside.Count == 0)
                {
                    EditorSceneManager.CloseScene(subScene, true);
                    return "Refused: no road stretch lies on land inside the world edge.";
                }
                roadGraph.capturedRoadPolylines.Clear();
                foreach (Vector3[] run in runsInside) roadGraph.capturedRoadPolylines.Add(new CapturedRoadPolyline { points = run });
                keptStretchCount = runsInside.Count;
            }
            EditorUtility.SetDirty(roadGraph);

            CreateChild(root, "Settings", Vector3.zero).AddComponent<TravellingCaravanSettingsAuthoring>();
            bool addedClock = false;
            if (FindInScene<WorldClockAuthoring>(subScene) == null)
            {
                CreateChild(root, "WorldClock", Vector3.zero).AddComponent<WorldClockAuthoring>();
                addedClock = true;
            }

            // The last bay of every zone stays free, so a wagon arriving always finds room.
            List<Transform> startingBays = new List<Transform>();
            int campCount = 0;
            for (int zoneIndex = 0; zoneIndex < zoneSites.Count; zoneIndex++)
            {
                ZoneSite site = zoneSites[zoneIndex];
                if (site.kind == CaravanStopZoneKind.Camp) campCount++;
                int bayCount = site.kind == CaravanStopZoneKind.Camp ? 2 : 3;
                List<Transform> zoneBays = CreateZone(root, site, zoneIndex, bayCount);
                for (int bayIndex = 0; bayIndex < zoneBays.Count - 1; bayIndex++) startingBays.Add(zoneBays[bayIndex]);
                DressZone(root, site, zoneIndex);
            }

            int placedCaravans = 0;
            for (int bayIndex = 0; bayIndex < startingBays.Count && placedCaravans < caravanCount; bayIndex++)
            {
                CaravanCrewKind crewKind = CrewKindsInBayOrder[placedCaravans % CrewKindsInBayOrder.Length];
                GameObject caravan = (GameObject)PrefabUtility.InstantiatePrefab(EnsureCaravanPrefabOfKind(crewKind, caravanPrefab), subScene);
                caravan.name = crewKind + "Caravan_" + placedCaravans;
                caravan.transform.SetParent(root.transform, true);
                caravan.transform.SetPositionAndRotation(startingBays[bayIndex].position, startingBays[bayIndex].rotation);
                placedCaravans++;
            }

            EditorSceneManager.MarkSceneDirty(subScene);
            EditorSceneManager.SaveScene(subScene);
            EditorSceneManager.CloseScene(subScene, true);
            bool addedShopPanel = AddShopPanelToMainScene(mainScene);

            return "Added to " + subScenePath + ": road graph from " + capturedRoadCount + " roads, " + zoneSites.Count + " stop zones ("
                + campCount + " camps), " + placedCaravans + " caravans"
                + (keepOnLand ? ", kept on land inside the world edge (" + keptStretchCount + " road stretches)" : "") + (addedClock ? ", and a world clock (there was none)" : "")
                + (addedShopPanel ? ", and the wagon panel in " + mainScene.path : "") + ".";
        }

        // The town and the first camp go on opposite sides of the loop road; the city stop and the far camp go wherever
        // on the other roads is furthest from everything chosen so far, so the trips between them are long.
        static List<ZoneSite> PickZoneSites(TerrainRoad[] roads)
        {
            float[] fractionsAlongRoad = { 0.1f, 0.3f, 0.5f, 0.7f, 0.9f };
            List<ZoneSite> chosen = new List<ZoneSite>();
            List<ZoneSite> candidates = new List<ZoneSite>();
            foreach (TerrainRoad road in roads)
            {
                if (road.Container == null || road.Container.Splines.Count == 0) continue;
                if (road.Container.Spline.Closed && chosen.Count == 0)
                {
                    // The town goes on the stretch of the loop furthest from every other road, the camp opposite it.
                    float townFraction = 0.05f;
                    float furthestFromOtherRoads = -1f;
                    for (float fraction = 0.05f; fraction < 1f; fraction += 0.1f)
                    {
                        float metresToOtherRoads = MetresToNearestOtherRoad((Vector3)road.Container.EvaluatePosition(0, fraction), road, roads);
                        if (metresToOtherRoads <= furthestFromOtherRoads) continue;
                        furthestFromOtherRoads = metresToOtherRoads;
                        townFraction = fraction;
                    }
                    if (TrySiteOnRoad(road, townFraction, CaravanStopZoneKind.TownParking, out ZoneSite townSite)) chosen.Add(townSite);
                    if (TrySiteOnRoad(road, Mathf.Repeat(townFraction + 0.5f, 1f), CaravanStopZoneKind.Camp, out ZoneSite campSite)) chosen.Add(campSite);
                    continue;
                }
                foreach (float fraction in fractionsAlongRoad)
                {
                    if (TrySiteOnRoad(road, fraction, CaravanStopZoneKind.Camp, out ZoneSite candidate)) candidates.Add(candidate);
                }
            }

            if (candidates.Count == 0) return chosen;
            if (chosen.Count == 0)
            {
                ZoneSite firstSite = candidates[0];
                firstSite.kind = CaravanStopZoneKind.TownParking;
                chosen.Add(firstSite);
            }
            bool hasCity = false;
            while (chosen.Count < WantedZoneCount)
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
                ZoneSite nextSite = candidates[furthestIndex];
                nextSite.kind = hasCity ? CaravanStopZoneKind.Camp : CaravanStopZoneKind.CityParking;
                hasCity = true;
                chosen.Add(nextSite);
            }
            return chosen;
        }

        // Mirrors the baker's world bounds. The coast and ridge widths are the big world builder's, the only world with an edge.
        static bool TryReadSafeLand(Scene subScene, out CaravanSafeLandRect safeLand)
        {
            safeLand = default;
            TerrainWorldAuthoring worldAuthoring = FindInScene<TerrainWorldAuthoring>(subScene);
            if (worldAuthoring == null || !worldAuthoring.bakesWorldEdge) return false;

            HashSet<Vector2Int> seenCoordinates = new HashSet<Vector2Int>();
            Vector2Int minCoordinate = new Vector2Int(int.MaxValue, int.MaxValue);
            Vector2Int maxCoordinate = new Vector2Int(int.MinValue, int.MinValue);
            foreach (TerrainTileSceneRef tile in worldAuthoring.tiles)
            {
                if (!new Unity.Entities.Hash128(tile.sceneGuid ?? string.Empty).IsValid) continue;
                if (!seenCoordinates.Add(tile.coordinate)) continue;
                minCoordinate = Vector2Int.Min(minCoordinate, tile.coordinate);
                maxCoordinate = Vector2Int.Max(maxCoordinate, tile.coordinate);
            }
            if (seenCoordinates.Count == 0) return false;

            const float TileSizeMetres = 100f;
            Unity.Mathematics.float2 landMin = new Unity.Mathematics.float2(minCoordinate.x * TileSizeMetres - TileSizeMetres * 0.5f, minCoordinate.y * TileSizeMetres - TileSizeMetres * 0.5f);
            Unity.Mathematics.float2 landMax = new Unity.Mathematics.float2(maxCoordinate.x * TileSizeMetres + TileSizeMetres * 0.5f, maxCoordinate.y * TileSizeMetres + TileSizeMetres * 0.5f);
            byte seaEdges = 0;
            if (worldAuthoring.seaOnSouthEdge) seaEdges |= TerrainWorldEdges.South;
            if (worldAuthoring.seaOnEastEdge) seaEdges |= TerrainWorldEdges.East;
            if (worldAuthoring.seaOnWestEdge) seaEdges |= TerrainWorldEdges.West;
            if (worldAuthoring.seaOnNorthEdge) seaEdges |= TerrainWorldEdges.North;
            byte horizonEdge = worldAuthoring.horizonOnNorthEdge ? TerrainWorldEdges.North : (byte)0;
            safeLand = CaravanWorldEdgeGuard.SafeLandRect(landMin, landMax, seaEdges, horizonEdge,
                CaravanWorldEdgeGuard.BigWorldCoastWidthMetres, CaravanWorldEdgeGuard.BigWorldRidgeDepthMetres, ConstGameData.CaravanDriving.ZONE_CLEAR_OF_EDGE_METRES);
            return true;
        }

        static bool TrySiteOnRoad(TerrainRoad road, float fraction, CaravanStopZoneKind kind, out ZoneSite site)
        {
            // SplineContainer.EvaluatePosition is already world space (Terrain.md).
            Vector3 roadPoint = (Vector3)road.Container.EvaluatePosition(0, fraction);
            if (zoneGuardActive && !zoneGuardRect.Contains(roadPoint))
            {
                site = default;
                return false;
            }
            Vector3 roadTangent = (Vector3)road.Container.EvaluateTangent(0, fraction);
            roadTangent.y = 0f;
            site = new ZoneSite { roadPoint = roadPoint, roadDirection = roadTangent.normalized, kind = kind };
            return roadTangent.sqrMagnitude >= 0.0001f;
        }

        // Bays stand in a row beside the road, facing along it, so a wagon pulls off, stops, and pulls back on.
        static List<Transform> CreateZone(GameObject root, ZoneSite site, int zoneIndex, int bayCount)
        {
            CaravanStopZoneKind kind = site.kind;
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

        // A town gets houses across the road from the bays and benches behind them; a camp gets a fire to sit round.
        // The crew's own AI uses the benches and the fire: nothing here tells them to.
        static void DressZone(GameObject root, ZoneSite site, int zoneIndex)
        {
            Vector3 leftOfRoad = new Vector3(-site.roadDirection.z, 0f, site.roadDirection.x);
            GameObject dressingRoot = CreateChild(root, "Dressing_" + zoneIndex + "_" + site.kind, site.roadPoint);
            if (site.kind == CaravanStopZoneKind.Camp)
            {
                PlacePrefab(dressingRoot, CampfirePrefabPath, site.roadPoint + leftOfRoad * (BayOffsetFromRoadCentreMetres + 7f), site.roadDirection);
                return;
            }

            float[] houseOffsetsAlongRoad = site.kind == CaravanStopZoneKind.CityParking
                ? new[] { -40f, -28f, -16f, -4f, 8f, 20f, 32f }
                : new[] { -24f, -10f, 6f, 20f };
            for (int houseIndex = 0; houseIndex < houseOffsetsAlongRoad.Length; houseIndex++)
            {
                // Uneven setbacks, so the row reads as a village and not a wall.
                float setbackMetres = BuildingClearOfRoadsMetres + 3f + (houseIndex % 2) * 4f;
                Vector3 housePoint = site.roadPoint + site.roadDirection * houseOffsetsAlongRoad[houseIndex] - leftOfRoad * setbackMetres;
                PlacePrefab(dressingRoot, HousePrefabPath, housePoint, leftOfRoad);
            }
            PlacePrefab(dressingRoot, BenchPrefabPath, site.roadPoint + leftOfRoad * (BayOffsetFromRoadCentreMetres + 6f) - site.roadDirection * 6f, -leftOfRoad);
            PlacePrefab(dressingRoot, BenchPrefabPath, site.roadPoint + leftOfRoad * (BayOffsetFromRoadCentreMetres + 6f) + site.roadDirection * 6f, -leftOfRoad);
        }

        static void SampleRoadPoints(TerrainRoad[] roads)
        {
            roadPointsToKeepClearOf.Clear();
            foreach (TerrainRoad road in roads)
            {
                if (road.Container == null || road.Container.Splines.Count == 0) continue;
                int sampleCount = Mathf.Max(2, Mathf.CeilToInt(road.Container.CalculateLength() / 3f));
                for (int sampleIndex = 0; sampleIndex <= sampleCount; sampleIndex++)
                    roadPointsToKeepClearOf.Add((Vector3)road.Container.EvaluatePosition(0, sampleIndex / (float)sampleCount));
            }
        }

        static float MetresToNearestOtherRoad(Vector3 worldPoint, TerrainRoad ownRoad, TerrainRoad[] roads)
        {
            float nearestMetres = float.MaxValue;
            foreach (TerrainRoad road in roads)
            {
                if (road == ownRoad || road.Container == null || road.Container.Splines.Count == 0) continue;
                for (float fraction = 0f; fraction <= 1f; fraction += 0.02f)
                {
                    Vector3 offset = (Vector3)road.Container.EvaluatePosition(0, fraction) - worldPoint;
                    offset.y = 0f;
                    nearestMetres = Mathf.Min(nearestMetres, offset.magnitude);
                }
            }
            return nearestMetres;
        }

        static void PlacePrefab(GameObject parent, string prefabPath, Vector3 worldPoint, Vector3 facing)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null) return;
            foreach (Vector3 roadPoint in roadPointsToKeepClearOf)
            {
                Vector3 offset = roadPoint - worldPoint;
                offset.y = 0f;
                if (offset.magnitude < BuildingClearOfRoadsMetres) return;
            }
            foreach (Vector3 playerCaravanPoint in playerCaravanPointsToKeepClearOf)
            {
                Vector3 offset = playerCaravanPoint - worldPoint;
                offset.y = 0f;
                if (offset.magnitude < BuildingClearOfPlayerCaravanMetres) return;
            }
            GameObject placed = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent.scene);
            placed.transform.SetParent(parent.transform, true);
            placed.transform.SetPositionAndRotation(GroundPointUnder(worldPoint), Quaternion.LookRotation(facing, Vector3.up));
        }

        // The road spline's own height when no terrain collider is loaded under the point.
        static Vector3 GroundPointUnder(Vector3 worldPoint)
        {
            Physics.SyncTransforms();
            Vector3 rayStart = new Vector3(worldPoint.x, worldPoint.y + 300f, worldPoint.z);
            return Physics.Raycast(rayStart, Vector3.down, out RaycastHit groundHit, 800f) ? groundHit.point : worldPoint;
        }

        // The trader and bandit wagons are variants of the traveller's, each with its own canvas colour, crew and cargo.
        static GameObject EnsureCaravanPrefabOfKind(CaravanCrewKind crewKind, GameObject travellerPrefab)
        {
            if (crewKind == CaravanCrewKind.Traveller)
            {
                TravellingCaravanAuthoring travellerAuthoring = travellerPrefab.GetComponent<TravellingCaravanAuthoring>();
                if (travellerAuthoring.cargo.Count == 0)
                {
                    ApplyCrewKind(travellerAuthoring, crewKind);
                    EditorUtility.SetDirty(travellerPrefab);
                    AssetDatabase.SaveAssetIfDirty(travellerPrefab);
                }
                return travellerPrefab;
            }

            string prefabPath = "Assets/Prefabs/Vehicles/" + crewKind + "CaravanSim.prefab";
            GameObject existingPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (existingPrefab != null) return existingPrefab;

            string materialPath = "Assets/Materials/Objects/CaravanColor_" + crewKind + ".mat";
            Material travellerMaterial = AssetDatabase.LoadAssetAtPath<Material>(TravellerMaterialPath);
            Material kindMaterial = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (kindMaterial == null && travellerMaterial != null)
            {
                AssetDatabase.CopyAsset(TravellerMaterialPath, materialPath);
                kindMaterial = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
                kindMaterial.SetColor("_BaseColor", crewKind == CaravanCrewKind.Trader
                    ? new Color(1f, 0.8f, 0.42f)
                    : new Color(0.5f, 0.2f, 0.2f));
                EditorUtility.SetDirty(kindMaterial);
            }

            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(travellerPrefab);
            foreach (Renderer wagonRenderer in instance.GetComponentsInChildren<Renderer>(true))
            {
                Material[] materials = wagonRenderer.sharedMaterials;
                bool changed = false;
                for (int materialIndex = 0; materialIndex < materials.Length; materialIndex++)
                {
                    if (materials[materialIndex] != travellerMaterial || kindMaterial == null) continue;
                    materials[materialIndex] = kindMaterial;
                    changed = true;
                }
                if (changed) wagonRenderer.sharedMaterials = materials;
            }
            ApplyCrewKind(instance.GetComponent<TravellingCaravanAuthoring>(), crewKind);
            GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(instance, prefabPath);
            Object.DestroyImmediate(instance);
            AssetDatabase.SaveAssets();
            return savedPrefab;
        }

        static void ApplyCrewKind(TravellingCaravanAuthoring authoring, CaravanCrewKind crewKind)
        {
            authoring.crewKind = crewKind;
            authoring.cargo.Clear();
            switch (crewKind)
            {
                case CaravanCrewKind.Trader:
                    authoring.cargo.Add(CargoRow(ResourceType.Currency, 80, 0, 0));
                    authoring.cargo.Add(CargoRow(ResourceType.Wood, 20, 4, 2));
                    authoring.cargo.Add(CargoRow(ResourceType.ScrapMetal, 12, 6, 3));
                    authoring.cargo.Add(CargoRow(ResourceType.RevivalRound, 3, 25, 12));
                    break;
                case CaravanCrewKind.Bandit:
                    authoring.crewUnitType = UnitType.Bandit;
                    authoring.faction = FactionType.Bandits;
                    authoring.crewCount = 1;
                    authoring.cargo.Add(CargoRow(ResourceType.Currency, 45, 0, 0));
                    authoring.cargo.Add(CargoRow(ResourceType.ScrapMetal, 8, 0, 0));
                    break;
                default:
                    authoring.cargo.Add(CargoRow(ResourceType.Currency, 15, 0, 0));
                    authoring.cargo.Add(CargoRow(ResourceType.Wood, 4, 0, 0));
                    break;
            }
        }

        static TravellingCaravanAuthoring.CargoRow CargoRow(ResourceType resourceType, int amount, int priceToBuyOne, int pricePaidForOne)
        {
            return new TravellingCaravanAuthoring.CargoRow
            {
                resourceType = resourceType,
                amount = amount,
                priceToBuyOne = priceToBuyOne,
                pricePaidForOne = pricePaidForOne,
            };
        }

        // The panel is a main-scene object beside the HUD, on the HUD's panel settings. The UI assembly is not referenced
        // from the editor assembly, so the component is found by name.
        internal static bool AddShopPanelToMainScene(Scene mainScene)
        {
            System.Type shopPanelType = null;
            foreach (System.Type candidateType in TypeCache.GetTypesDerivedFrom<MonoBehaviour>())
            {
                if (candidateType.Name == ShopPanelObjectName) shopPanelType = candidateType;
            }
            if (shopPanelType == null || Object.FindObjectsByType(shopPanelType, FindObjectsInactive.Include).Length > 0) return false;

            UIDocument hudDocument = null;
            foreach (UIDocument candidateDocument in Object.FindObjectsByType<UIDocument>(FindObjectsInactive.Include))
            {
                if (candidateDocument.panelSettings != null && candidateDocument.gameObject.scene == mainScene) hudDocument = candidateDocument;
            }
            // Market Street has no HUD of its own to copy from.
            PanelSettings panelSettings = hudDocument != null ? hudDocument.panelSettings : AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/UI/CampLoop/CampLoopPanelSettings.asset");
            if (panelSettings == null) return false;

            GameObject panelObject = new GameObject(ShopPanelObjectName);
            SceneManager.MoveGameObjectToScene(panelObject, mainScene);
            UIDocument panelDocument = panelObject.AddComponent<UIDocument>();
            panelDocument.panelSettings = panelSettings;
            panelDocument.sortingOrder = (hudDocument != null ? hudDocument.sortingOrder : 0f) + 5f;
            Component shopPanel = panelObject.AddComponent(shopPanelType);
            SerializedObject serializedPanel = new SerializedObject(shopPanel);
            serializedPanel.FindProperty("panelDocument").objectReferenceValue = panelDocument;
            serializedPanel.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(mainScene);
            EditorSceneManager.SaveScene(mainScene);
            return true;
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
