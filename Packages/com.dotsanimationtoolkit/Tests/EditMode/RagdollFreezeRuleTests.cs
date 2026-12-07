// Copyright (c) 2026 Spencer Park. All rights reserved.

using NUnit.Framework;

namespace DotsAnimationToolkit.Tests.EditMode
{
    public sealed class RagdollFreezeRuleTests
    {
        [Test]
        public void Freezes_WhenAsleep()
        {
            RagdollState state = new RagdollState { flags = RagdollStateFlags.Sleeping, awakeSeconds = 0.1f };
            Assert.IsTrue(RagdollFreezeRule.ShouldFreeze(in state, 4f));
        }

        [Test]
        public void Freezes_AtTheTimeLimit()
        {
            RagdollState state = new RagdollState { awakeSeconds = 3.9f };
            Assert.IsFalse(RagdollFreezeRule.ShouldFreeze(in state, 4f));
            RagdollFreezeRule.AdvanceAwakeSeconds(ref state, 0.1f);
            Assert.IsTrue(RagdollFreezeRule.ShouldFreeze(in state, 4f));
        }

        [Test]
        public void DoesNotFreeze_BeforeEither()
        {
            RagdollState state = new RagdollState { awakeSeconds = 1f };
            Assert.IsFalse(RagdollFreezeRule.ShouldFreeze(in state, 4f));
        }

        [Test]
        public void ZeroLimit_NeverFreezesAnAwakeRagdoll()
        {
            RagdollState state = new RagdollState { awakeSeconds = 9999f };
            Assert.IsFalse(RagdollFreezeRule.ShouldFreeze(in state, 0f));
        }
    }
}
