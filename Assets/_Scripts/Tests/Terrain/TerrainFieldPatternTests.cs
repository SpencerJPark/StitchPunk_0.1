using System.Collections.Generic;
using NUnit.Framework;
using Unity.Mathematics;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class TerrainFieldPatternTests
    {
        private const float StripWidthMetres = 12f;
        private const float ScanStepMetres = 0.25f;
        private const float ScanLengthMetres = 600f;
        private static readonly float2 SeedOffset = new float2(12.5f, 33.1f);

        [Test]
        public void ParcelIdChangesOnlyWhereTheDistanceToTheBoundaryIsNearZero()
        {
            // A scan across the tile seam at x = 50 m too: the pattern is one world-space function, so the seam must not be a boundary.
            int changeCount = 0;
            for (float worldZ = 7f; worldZ < 60f; worldZ += 13f)
            {
                FieldParcelSample previous = TerrainFieldPattern.Sample(new float2(-ScanLengthMetres * 0.5f, worldZ), StripWidthMetres, SeedOffset);
                for (float worldX = -ScanLengthMetres * 0.5f + ScanStepMetres; worldX < ScanLengthMetres * 0.5f; worldX += ScanStepMetres)
                {
                    FieldParcelSample current = TerrainFieldPattern.Sample(new float2(worldX, worldZ), StripWidthMetres, SeedOffset);
                    if (current.parcelId != previous.parcelId)
                    {
                        changeCount++;
                        Assert.Less(previous.distanceToBoundaryMetres, ScanStepMetres * 2f, "left sample at x " + worldX);
                        Assert.Less(current.distanceToBoundaryMetres, ScanStepMetres * 2f, "right sample at x " + worldX);
                    }
                    previous = current;
                }
            }
            Assert.Greater(changeCount, 10);
        }

        [Test]
        public void SameSeedGivesTheSameParcelsAndADifferentSeedGivesOtherOnes()
        {
            int differentUnderOtherSeed = 0;
            int sampleCount = 0;
            float2 otherSeedOffset = new float2(99.1f, 4.2f);
            for (float worldZ = 5f; worldZ < 300f; worldZ += 11f)
            {
                for (float worldX = 5f; worldX < 300f; worldX += 11f)
                {
                    float2 position = new float2(worldX, worldZ);
                    FieldParcelSample first = TerrainFieldPattern.Sample(position, StripWidthMetres, SeedOffset);
                    FieldParcelSample again = TerrainFieldPattern.Sample(position, StripWidthMetres, SeedOffset);
                    Assert.AreEqual(first.parcelId, again.parcelId);
                    Assert.AreEqual(first.stripValue01, again.stripValue01);
                    if (TerrainFieldPattern.Sample(position, StripWidthMetres, otherSeedOffset).parcelId != first.parcelId) differentUnderOtherSeed++;
                    sampleCount++;
                }
            }
            Assert.Greater(differentUnderOtherSeed / (float)sampleCount, 0.9f);
        }

        [Test]
        public void RowDirectionIsOneValuePerParcelAndMostNeighbouringParcelsTurnADifferentWay()
        {
            Dictionary<uint, int> directionOfParcel = new Dictionary<uint, int>();
            int neighbourPairs = 0;
            int sameDirectionPairs = 0;
            FieldParcelSample previous = TerrainFieldPattern.Sample(new float2(0f, 20f), StripWidthMetres, SeedOffset);
            for (float worldX = ScanStepMetres; worldX < ScanLengthMetres * 2f; worldX += ScanStepMetres)
            {
                FieldParcelSample current = TerrainFieldPattern.Sample(new float2(worldX, 20f), StripWidthMetres, SeedOffset);
                if (directionOfParcel.TryGetValue(current.parcelId, out int knownDirection)) Assert.AreEqual(knownDirection, current.directionIndex);
                else directionOfParcel[current.parcelId] = current.directionIndex;
                if (current.parcelId != previous.parcelId)
                {
                    neighbourPairs++;
                    if (current.directionIndex == previous.directionIndex) sameDirectionPairs++;
                }
                previous = current;
            }
            Assert.Greater(neighbourPairs, 20);
            Assert.Less(sameDirectionPairs / (float)neighbourPairs, 0.2f);
        }

        [Test]
        public void EdgeKindDoesNotDependOnWhichParcelIsAskedAboutFirst()
        {
            for (int cellZ = -4; cellZ < 4; cellZ++)
            {
                for (int cellX = -4; cellX < 4; cellX++)
                {
                    int2 cell = new int2(cellX, cellZ);
                    int2 neighbour = cell + new int2(1, 1);
                    Assert.AreEqual(TerrainFieldPattern.EdgeKindBetween(cell, neighbour, 7), TerrainFieldPattern.EdgeKindBetween(neighbour, cell, 7));
                }
            }
        }
    }
}
