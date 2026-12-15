using NUnit.Framework;
using Unity.Mathematics;

namespace StitchPunk.Tests
{
    // The HUD and the cursor both read this palette; the 1..4 order is the squad numbers the player presses.
    [TestFixture]
    public sealed class SquadPaletteTests
    {
        private static readonly float4 Red = new float4(0.85f, 0.25f, 0.25f, 1f);
        private static readonly float4 Blue = new float4(0.3f, 0.5f, 0.95f, 1f);
        private static readonly float4 Green = new float4(0.3f, 0.8f, 0.4f, 1f);
        private static readonly float4 Yellow = new float4(0.95f, 0.85f, 0.3f, 1f);

        [Test]
        public void SquadZero_IsNeutral()
        {
            Assert.AreEqual(ConstGameData.Squads.NEUTRAL_COLOUR, ConstGameData.Squads.GetSquadColour(0));
        }

        [Test]
        public void SquadsOneToFour_AreRedBlueGreenYellow()
        {
            Assert.AreEqual(Red, ConstGameData.Squads.GetSquadColour(1));
            Assert.AreEqual(Blue, ConstGameData.Squads.GetSquadColour(2));
            Assert.AreEqual(Green, ConstGameData.Squads.GetSquadColour(3));
            Assert.AreEqual(Yellow, ConstGameData.Squads.GetSquadColour(4));
        }

        [TestCase(-1)]
        [TestCase(5)]
        [TestCase(99)]
        public void OutOfRangeSquad_IsNeutral(int squadIndex)
        {
            Assert.AreEqual(ConstGameData.Squads.NEUTRAL_COLOUR, ConstGameData.Squads.GetSquadColour(squadIndex));
        }

        [Test]
        public void EverySquadColour_IsDistinctFromTheOthersAndFromNeutral()
        {
            for (int first = 0; first <= ConstGameData.Squads.SQUAD_COUNT; first++)
            {
                for (int second = first + 1; second <= ConstGameData.Squads.SQUAD_COUNT; second++)
                {
                    Assert.AreNotEqual(
                        ConstGameData.Squads.GetSquadColour(first),
                        ConstGameData.Squads.GetSquadColour(second),
                        $"squads {first} and {second} share a colour");
                }
            }
        }
    }
}
