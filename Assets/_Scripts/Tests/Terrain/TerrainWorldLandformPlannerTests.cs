using System.Collections.Generic;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class TerrainWorldLandformPlannerTests
    {
        private const int Seed = 4242;
        private const int TilesPerSide = 7;

        private TerrainGenerationProfile profile;
        private TerrainWorldRecipe recipe;

        [SetUp]
        public void BuildRecipe()
        {
            profile = ScriptableObject.CreateInstance<TerrainGenerationProfile>();
            recipe = TerrainWorldRecipeBuilder.Build(Seed, TilesPerSide, profile);
        }

        [TearDown]
        public void DestroyProfile()
        {
            Object.DestroyImmediate(profile);
        }

        [Test]
        public void EveryGroundLandformKeepsItsWholeBodyOffTheRoadsTheRiverAndTheCamp()
        {
            Assert.Greater(recipe.plateaus.Count, 5, "a 7 x 7 world should hold a spread of plateaus");
            Assert.Greater(recipe.ponds.Count, 0);

            List<(Vector2 centre, float radius, string label)> bodies = new List<(Vector2, float, string)>();
            for (int plateauIndex = 0; plateauIndex < recipe.plateaus.Count; plateauIndex++)
            {
                TerrainRecipePlateau plateau = recipe.plateaus[plateauIndex];
                if (plateau.parentIndex >= 0) continue;
                bodies.Add((plateau.centreWorld, plateau.boundingRadiusMetres, "plateau " + plateauIndex));
            }
            for (int pondIndex = 0; pondIndex < recipe.ponds.Count; pondIndex++)
                bodies.Add((recipe.ponds[pondIndex].centreWorld, recipe.ponds[pondIndex].boundingRadiusMetres, "pond " + pondIndex));

            foreach ((Vector2 centre, float radius, string label) body in bodies)
            {
                Assert.GreaterOrEqual(body.centre.magnitude, body.radius, body.label + " covers the camp at the origin");
                Assert.IsFalse(TerrainWorldLandformPlanner.IsWithinOfPolyline(recipe.river, body.centre, body.radius), body.label + " sits on the river");
                foreach (List<Vector3> road in recipe.roads)
                    Assert.IsFalse(TerrainWorldLandformPlanner.IsWithinOfPolyline(road, body.centre, body.radius), body.label + " sits on a road");
            }

            for (int firstIndex = 0; firstIndex < bodies.Count; firstIndex++)
                for (int secondIndex = firstIndex + 1; secondIndex < bodies.Count; secondIndex++)
                    Assert.Greater(Vector2.Distance(bodies[firstIndex].centre, bodies[secondIndex].centre), bodies[firstIndex].radius + bodies[secondIndex].radius,
                        bodies[firstIndex].label + " overlaps " + bodies[secondIndex].label);
        }

        [Test]
        public void EveryRampHugsItsPlateauWallAndKeepsOffTheRiver()
        {
            int rampCount = 0;
            for (int plateauIndex = 0; plateauIndex < recipe.plateaus.Count; plateauIndex++)
            {
                TerrainRecipePlateau plateau = recipe.plateaus[plateauIndex];
                if (!plateau.hasRamp) continue;
                rampCount++;
                Assert.AreEqual(plateau.heightMetres * TerrainWorldLandformPlanner.RampRunPerMetreOfRise, plateau.rampRunMetres, 1e-4f);

                float widthMetres = TerrainWorldLandformPlanner.AlongWallRampWidthMetres;
                List<Vector2> centreLine = TerrainWorldLandformPlanner.AlongWallPathCentreLine(plateau.outlineWorld, plateau.rampControlEdgeIndex,
                    plateau.rampRunsClockwise, plateau.rampRunMetres + TerrainSurfaceField.AlongWallLandingMetres, widthMetres);
                Assert.Greater(centreLine.Count, 1);
                foreach (Vector2 pathPoint in centreLine)
                {
                    Assert.IsFalse(TerrainPlannerTestGeometry.PointInPolygon(pathPoint, plateau.outlineWorld), "path of plateau " + plateauIndex + " runs inside its own plateau");
                    Assert.Less(TerrainPlannerTestGeometry.DistanceToOutline(pathPoint, plateau.outlineWorld), widthMetres, "path of plateau " + plateauIndex + " leaves the wall");
                    Assert.IsFalse(TerrainWorldLandformPlanner.IsWithinOfPolyline(recipe.river, pathPoint, widthMetres * 0.5f),
                        "path of plateau " + plateauIndex + " runs into the river");
                }
            }
            Assert.Greater(rampCount, 0, "tall plateaus need a way up");
        }

        [Test]
        public void TheGroundRoundEveryPondIsLevelAndAboveItsWater()
        {
            foreach (TerrainRecipePond pond in recipe.ponds)
            {
                for (int sampleIndex = 0; sampleIndex < 16; sampleIndex++)
                {
                    float angleRadians = sampleIndex / 16f * Mathf.PI * 2f;
                    Vector2 rimPoint = pond.centreWorld + new Vector2(Mathf.Cos(angleRadians), Mathf.Sin(angleRadians)) * (pond.boundingRadiusMetres + 3f);
                    float groundHeight = TerrainProceduralGenerator.AnalyticHeightAt(profile, rimPoint.x, rimPoint.y);
                    Assert.AreEqual(pond.waterLevelMetres + TerrainWorldLandformPlanner.PondWaterBelowRimMetres, groundHeight, 0.01f);
                }
            }
        }

        [Test]
        public void EveryPlateauGathersInTheOnlyBiomeThatAsksForPlateaus()
        {
            TerrainBiome plateauBiome = ScriptableObject.CreateInstance<TerrainBiome>();
            TerrainBiome emptyBiome = ScriptableObject.CreateInstance<TerrainBiome>();
            TerrainGenerationProfile biomeProfile = ScriptableObject.CreateInstance<TerrainGenerationProfile>();
            try
            {
                plateauBiome.landformMix = new TerrainBiomeLandformMix { lowPlateausPerSquareKilometre = 80f };
                emptyBiome.landformMix = new TerrainBiomeLandformMix();
                biomeProfile.biomes = new List<TerrainBiome> { plateauBiome, emptyBiome };

                int chosenSeed = -1;
                for (int candidateSeed = 1; candidateSeed < 400 && chosenSeed < 0; candidateSeed++)
                {
                    bool seesPlateauBiome = false;
                    bool seesEmptyBiome = false;
                    for (int tileRow = 0; tileRow < TilesPerSide; tileRow++)
                    {
                        for (int tileColumn = 0; tileColumn < TilesPerSide; tileColumn++)
                        {
                            Vector2 tileCentre = new Vector2((tileColumn - TilesPerSide * 0.5f + 0.5f) * 100f, (tileRow - TilesPerSide * 0.5f + 0.5f) * 100f);
                            TerrainBiome cellBiome = TerrainBiomeLookup.CellBiome(biomeProfile.biomes, candidateSeed, TerrainBiomeLookup.CellOf(tileCentre));
                            if (ReferenceEquals(cellBiome, plateauBiome)) seesPlateauBiome = true;
                            if (ReferenceEquals(cellBiome, emptyBiome)) seesEmptyBiome = true;
                        }
                    }
                    if (seesPlateauBiome && seesEmptyBiome) chosenSeed = candidateSeed;
                }
                Assert.GreaterOrEqual(chosenSeed, 0, "no seed under 400 gave a 7 x 7 world with both biomes");

                TerrainWorldRecipe biomeRecipe = TerrainWorldRecipeBuilder.Build(chosenSeed, TilesPerSide, biomeProfile);
                Assert.Greater(biomeRecipe.plateaus.Count, 0);
                int plateausOutsideTheBiome = 0;
                foreach (TerrainRecipePlateau plateau in biomeRecipe.plateaus)
                {
                    TerrainBiome biomeAtCentre = TerrainBiomeLookup.BiomeAt(biomeProfile.biomes, chosenSeed, plateau.centreWorld).biome;
                    if (!ReferenceEquals(biomeAtCentre, plateauBiome)) plateausOutsideTheBiome++;
                }
                Assert.LessOrEqual(plateausOutsideTheBiome, 1);
            }
            finally
            {
                Object.DestroyImmediate(plateauBiome);
                Object.DestroyImmediate(emptyBiome);
                Object.DestroyImmediate(biomeProfile);
            }
        }

        [Test]
        public void SameSeedPlansTheSameLandforms()
        {
            TerrainGenerationProfile otherProfile = ScriptableObject.CreateInstance<TerrainGenerationProfile>();
            try
            {
                TerrainWorldRecipe second = TerrainWorldRecipeBuilder.Build(Seed, TilesPerSide, otherProfile);
                Assert.AreEqual(recipe.plateaus.Count, second.plateaus.Count);
                for (int plateauIndex = 0; plateauIndex < recipe.plateaus.Count; plateauIndex++)
                {
                    CollectionAssert.AreEqual(recipe.plateaus[plateauIndex].outlineWorld, second.plateaus[plateauIndex].outlineWorld);
                    Assert.AreEqual(recipe.plateaus[plateauIndex].rampControlEdgeIndex, second.plateaus[plateauIndex].rampControlEdgeIndex);
                }
                Assert.AreEqual(recipe.ponds.Count, second.ponds.Count);
                for (int pondIndex = 0; pondIndex < recipe.ponds.Count; pondIndex++)
                    Assert.AreEqual(recipe.ponds[pondIndex].waterLevelMetres, second.ponds[pondIndex].waterLevelMetres);
            }
            finally
            {
                Object.DestroyImmediate(otherProfile);
            }
        }
    }

    [TestFixture]
    public sealed class TerrainPlateauTopPaintTests
    {
        private const int Resolution = 64;
        private const float TileSizeMetres = 64f;
        private static readonly Color32 Untouched = new Color32(9, 9, 9, 255);
        private static readonly Color32 ParentColour = new Color32(255, 0, 0, 255);
        private static readonly Color32 ChildColour = new Color32(0, 255, 0, 255);

        private static float2[] Square(float minimum, float maximum)
        {
            return new[] { new float2(minimum, minimum), new float2(maximum, minimum), new float2(maximum, maximum), new float2(minimum, maximum) };
        }

        private static Color32 TexelAt(Color32[] mask, float worldX, float worldZ)
        {
            return mask[(int)worldZ * Resolution + (int)worldX];
        }

        [Test]
        public void TopIsPaintedInsideTheOutlineOnlyAndTheRampKeepsTheLowerGround()
        {
            List<TerrainSurfacePlateauInput> plateaus = new List<TerrainSurfacePlateauInput>
            {
                new TerrainSurfacePlateauInput { outlineWorld = Square(10f, 40f), heightMetres = 6f, parentIndex = -1, ledgeMetres = 3f },
                new TerrainSurfacePlateauInput { outlineWorld = Square(20f, 30f), heightMetres = 3f, parentIndex = 0, ledgeMetres = 3f },
            };
            List<TerrainSurfaceRampInput> ramps = new List<TerrainSurfaceRampInput>
            {
                new TerrainSurfaceRampInput { plateauIndex = 0, edgePointWorld = new float2(40f, 15f), outwardDirection = new float2(1f, 0f), widthMetres = 4f, runMetres = 10f, protrudes = true },
            };
            TerrainSurfaceField field = TerrainSurfaceField.Build(plateaus, ramps);
            Color32[] mask = new Color32[Resolution * Resolution];
            for (int texelIndex = 0; texelIndex < mask.Length; texelIndex++) mask[texelIndex] = Untouched;

            bool painted = TerrainPlateauTopPaint.PaintInto(field, new[] { true, true }, new[] { ParentColour, ChildColour }, float2.zero, TileSizeMetres, Resolution, mask);

            Assert.IsTrue(painted);
            Assert.AreEqual(ParentColour, TexelAt(mask, 12.5f, 30.5f), "parent top");
            Assert.AreEqual(ChildColour, TexelAt(mask, 25.5f, 25.5f), "stacked child paints over its parent");
            Assert.AreEqual(Untouched, TexelAt(mask, 5.5f, 5.5f), "ground outside every outline");
            Assert.AreEqual(Untouched, TexelAt(mask, 45.5f, 15.5f), "ramp run outside the plateau");
            Assert.AreEqual(Untouched, TexelAt(mask, 38.5f, 15.5f), "the ramp's notch into the top keeps the lower ground");
            Assert.AreEqual(ParentColour, TexelAt(mask, 38.5f, 30.5f), "top beside the ramp");

            // Agreement with the field's own point test on every texel, so paint and walls can never disagree about the outline.
            for (int texelZ = 0; texelZ < Resolution; texelZ++)
            {
                for (int texelX = 0; texelX < Resolution; texelX++)
                {
                    TerrainSurfaceSample sample = field.Sample(new float2(texelX + 0.5f, texelZ + 0.5f));
                    bool expectPainted = sample.topPlateauIndex >= 0 && !sample.onRamp;
                    bool isPainted = !mask[texelZ * Resolution + texelX].Equals(Untouched);
                    Assert.AreEqual(expectPainted, isPainted, "texel " + texelX + ", " + texelZ);
                }
            }
        }
    }

    internal static class TerrainPlannerTestGeometry
    {
        internal static bool PointInPolygon(Vector2 point, List<Vector2> polygon)
        {
            bool inside = false;
            for (int pointIndex = 0, previousIndex = polygon.Count - 1; pointIndex < polygon.Count; previousIndex = pointIndex++)
            {
                Vector2 current = polygon[pointIndex];
                Vector2 previous = polygon[previousIndex];
                if ((current.y > point.y) != (previous.y > point.y)
                    && point.x < (previous.x - current.x) * (point.y - current.y) / (previous.y - current.y) + current.x)
                    inside = !inside;
            }
            return inside;
        }

        internal static float DistanceToOutline(Vector2 point, List<Vector2> polygon)
        {
            float nearest = float.MaxValue;
            for (int pointIndex = 0; pointIndex < polygon.Count; pointIndex++)
                nearest = Mathf.Min(nearest, TerrainWorldRecipeBuilder.DistanceToSegment(point, polygon[pointIndex], polygon[(pointIndex + 1) % polygon.Count]));
            return nearest;
        }
    }
}
