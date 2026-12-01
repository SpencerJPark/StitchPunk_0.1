using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace StitchPunk.Tests
{
    // World Builder phase 1: the generated river holds water along its whole length, and roads stop at both banks.
    [TestFixture]
    public sealed class TerrainWorldBuilderRiverTests
    {
        private static readonly int[] SeedsWithARiver = { 20261132, 20261129, 20261135 };
        private const float RoadCurveToleranceMetres = 0.75f;

        private TerrainGenerationProfile profile;
        private TerrainWaterProfile waterProfile;
        private Scene previewScene;
        private GameObject waterRoot;

        [SetUp]
        public void CreateProfilesAndScene()
        {
            profile = ScriptableObject.CreateInstance<TerrainGenerationProfile>();
            waterProfile = ScriptableObject.CreateInstance<TerrainWaterProfile>();
            TerrainRandomWorldBuilder.ConfigureRockBankedWaterProfile(waterProfile);
            // Preview scene: objects made in the active scene leak into whichever world scene is saved next.
            previewScene = EditorSceneManager.NewPreviewScene();
            waterRoot = new GameObject("TerrainWorldBuilderRiverTestsRoot");
            SceneManager.MoveGameObjectToScene(waterRoot, previewScene);
        }

        [TearDown]
        public void DestroyProfilesAndScene()
        {
            if (previewScene.IsValid()) EditorSceneManager.ClosePreviewScene(previewScene);
            UnityEngine.Object.DestroyImmediate(waterProfile);
            UnityEngine.Object.DestroyImmediate(profile);
        }

        [Test]
        public void WaterStandsAboveTheBedAndBelowTheBanksAlongTheWholeRiver()
        {
            foreach (int seed in SeedsWithARiver)
            {
                TerrainWorldRecipe recipe = TerrainWorldRecipeBuilder.Build(seed, 5, profile);
                Assert.GreaterOrEqual(recipe.river.Count, 2, "seed " + seed + " should have a river");

                TerrainRiver river;
                using (IDisposable rebakeSuppression = TerrainRebakeGate.Suppress())
                using (IDisposable lockSuppression = TerrainGeneratedLockWatcher.SuppressLocking())
                {
                    river = TerrainRandomWorldBuilder.CreateRiverWithRockBanks(recipe, waterRoot.transform, waterProfile);
                }
                TerrainRiverStamp stamp = TerrainWaterBaker.StampFromRiver(river,
                    (worldX, worldZ) => TerrainProceduralGenerator.AnalyticHeightAt(profile, worldX, worldZ));
                TerrainRiverBankChannel[] channels = river.GetComponentsInChildren<TerrainRiverBankChannel>();

                float[] metresAlong = new float[stamp.points.Length];
                for (int pointIndex = 1; pointIndex < stamp.points.Length; pointIndex++)
                {
                    Vector3 step = stamp.points[pointIndex] - stamp.points[pointIndex - 1];
                    metresAlong[pointIndex] = metresAlong[pointIndex - 1] + new Vector2(step.x, step.z).magnitude;
                }
                float riverLengthMetres = metresAlong[metresAlong.Length - 1];

                for (int pointIndex = 0; pointIndex < stamp.points.Length; pointIndex++)
                {
                    string where = "seed " + seed + " at " + metresAlong[pointIndex].ToString("F0") + " m of " + riverLengthMetres.ToString("F0");
                    float fractionOfRiver = metresAlong[pointIndex] / riverLengthMetres;
                    TerrainRiverBankChannel channelHere = null;
                    foreach (TerrainRiverBankChannel channel in channels)
                    {
                        if (fractionOfRiver >= channel.startFractionOfRiver - 0.001f && fractionOfRiver <= channel.endFractionOfRiver + 0.001f) channelHere = channel;
                    }
                    Assert.IsNotNull(channelHere, "no channel cuts a bed here, so the water is under the ground: " + where);

                    float groundHeight = TerrainProceduralGenerator.AnalyticHeightAt(profile, stamp.points[pointIndex].x, stamp.points[pointIndex].z);
                    float bedHeight = groundHeight - channelHere.channelDepthMetres;
                    Assert.Greater(stamp.waterLevels[pointIndex], bedHeight + 0.1f, "water is under the bed: " + where);
                    Assert.Less(stamp.waterLevels[pointIndex], groundHeight - 0.1f, "water stands over the banks: " + where);
                }

                UnityEngine.Object.DestroyImmediate(river.gameObject);
            }
        }

        [Test]
        public void EveryRoadStopsShortOfBothRiverBanks()
        {
            int crossingsFound = 0;
            for (int seed = 20261129; seed < 20261141; seed++)
            {
                TerrainWorldRecipe recipe = TerrainWorldRecipeBuilder.Build(seed, seed % 2 == 0 ? 5 : 7, profile);
                if (recipe.river.Count < 2) continue;
                crossingsFound += recipe.riverCrossings.Count;

                foreach (List<Vector3> road in recipe.roads)
                {
                    foreach (Vector2 pointOnRoad in TerrainWorldRecipeBuilder.SampleSplineThroughKnots(road, 1f))
                    {
                        Assert.GreaterOrEqual(TerrainWorldRecipeBuilder.DistanceToRiverBankRim(recipe, pointOnRoad),
                            TerrainWorldRecipeBuilder.RoadEndClearanceMetres - RoadCurveToleranceMetres, "road too near the bank, seed " + seed + " at " + pointOnRoad);
                    }
                }
            }
            Assert.Greater(crossingsFound, 2, "these seeds should hold several road crossings, or the test proves nothing");
        }
    }
}
