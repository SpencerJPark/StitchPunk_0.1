using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;

namespace StitchPunk.Tests
{
    [TestFixture]
    public sealed class ScheduleQueryTests
    {
        BlobAssetReference<CitizenRoleLibraryBlob> libraryReference;

        [SetUp]
        public void SetUp()
        {
            BlobBuilder builder = new BlobBuilder(Allocator.Temp);
            ref CitizenRoleLibraryBlob root = ref builder.ConstructRoot<CitizenRoleLibraryBlob>();
            BlobBuilderArray<CitizenRoleBlob> roles = builder.Allocate(ref root.roles, 2);
            BlobBuilderArray<ScheduleEntryBlob> schedule = builder.Allocate(ref roles[0].schedule, 3);
            schedule[0] = new ScheduleEntryBlob { startTimeOfDay01 = 0.25f, block = ScheduleBlock.Work };
            schedule[1] = new ScheduleEntryBlob { startTimeOfDay01 = 0.5f, block = ScheduleBlock.Eat };
            schedule[2] = new ScheduleEntryBlob { startTimeOfDay01 = 0.9f, block = ScheduleBlock.Sleep };
            builder.Allocate(ref roles[1].schedule, 0);
            libraryReference = builder.CreateBlobAssetReference<CitizenRoleLibraryBlob>(Allocator.Persistent);
            builder.Dispose();
        }

        [TearDown]
        public void TearDown()
        {
            libraryReference.Dispose();
        }

        [Test]
        public void EntryBecomesActiveExactlyAtItsStart()
        {
            ref CitizenRoleLibraryBlob library = ref libraryReference.Value;
            Assert.AreEqual(ScheduleBlock.Sleep, ScheduleQuery.CurrentBlock(ref library, 0, 0.2499f));
            Assert.AreEqual(ScheduleBlock.Work, ScheduleQuery.CurrentBlock(ref library, 0, 0.25f));
            Assert.AreEqual(ScheduleBlock.Work, ScheduleQuery.CurrentBlock(ref library, 0, 0.4999f));
            Assert.AreEqual(ScheduleBlock.Eat, ScheduleQuery.CurrentBlock(ref library, 0, 0.5f));
            Assert.AreEqual(ScheduleBlock.Eat, ScheduleQuery.CurrentBlock(ref library, 0, 0.8999f));
            Assert.AreEqual(ScheduleBlock.Sleep, ScheduleQuery.CurrentBlock(ref library, 0, 0.9f));
            Assert.AreEqual(ScheduleBlock.Sleep, ScheduleQuery.CurrentBlock(ref library, 0, 0.9501f));
        }

        [Test]
        public void TimeBeforeFirstEntryWrapsToLastBlock()
        {
            ref CitizenRoleLibraryBlob library = ref libraryReference.Value;
            Assert.AreEqual(ScheduleBlock.Sleep, ScheduleQuery.CurrentBlock(ref library, 0, 0.1f));
        }

        [Test]
        public void EmptyScheduleAndUnknownRoleAreNeverInAnyBlock()
        {
            ref CitizenRoleLibraryBlob library = ref libraryReference.Value;
            Assert.AreEqual(ScheduleBlock.None, ScheduleQuery.CurrentBlock(ref library, 1, 0.5f));
            Assert.AreEqual(ScheduleBlock.None, ScheduleQuery.CurrentBlock(ref library, 7, 0.5f));
            Assert.IsFalse(ScheduleQuery.IsInBlock(ref library, 7, 0.5f, ScheduleBlock.None));
            Assert.IsFalse(ScheduleQuery.IsInBlock(ref library, 7, 0.5f, ScheduleBlock.Eat));
        }

        [Test]
        public void IsInBlockMatchesCurrentBlock()
        {
            ref CitizenRoleLibraryBlob library = ref libraryReference.Value;
            Assert.IsTrue(ScheduleQuery.IsInBlock(ref library, 0, 0.6f, ScheduleBlock.Eat));
            Assert.IsFalse(ScheduleQuery.IsInBlock(ref library, 0, 0.6f, ScheduleBlock.Work));
        }

        [Test]
        public void BodyWithNoRoleIsAlwaysTravelling()
        {
            ref CitizenRoleLibraryBlob library = ref libraryReference.Value;
            Assert.AreEqual(ScheduleBlock.Travel, ScheduleQuery.CurrentBlock(ref library, PopulationSlotKeys.NoRoleIndex, 0.1f));
            Assert.AreEqual(ScheduleBlock.Travel, ScheduleQuery.CurrentBlock(ref library, PopulationSlotKeys.NoRoleIndex, 0.6f));
        }

        [Test]
        public void FractionOfDayUntilNextEntryWrapsPastMidnight()
        {
            ref CitizenRoleLibraryBlob library = ref libraryReference.Value;
            // Role 0: Work from 0.25, Eat from 0.5, Sleep from 0.9.
            Assert.AreEqual(0.2f, ScheduleQuery.FractionOfDayUntilNextEntry(ref library, 0, 0.3f), 0.0001f);
            Assert.AreEqual(0.3f, ScheduleQuery.FractionOfDayUntilNextEntry(ref library, 0, 0.95f), 0.0001f);
            Assert.AreEqual(1f, ScheduleQuery.FractionOfDayUntilNextEntry(ref library, 1, 0.5f), 0.0001f);
        }
    }
}
