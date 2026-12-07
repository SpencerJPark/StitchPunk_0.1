// Copyright (c) 2026 Spencer Park. All rights reserved.

using NUnit.Framework;
using DotsAnimationToolkit.Authoring;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

namespace DotsAnimationToolkit.Tests.PlayMode
{
    public sealed class RagdollFreezeTests
    {
        private const float FrameDeltaTime = 1f / 60f;

        private ActorBakeFixture fixture;
        private BakingTestWorld bakingWorld;
        private double elapsedTime;

        [SetUp]
        public void SetUp()
        {
            fixture = new ActorBakeFixture();
            bakingWorld = new BakingTestWorld("RagdollFreezeTests");
            elapsedTime = 0d;
        }

        [TearDown]
        public void TearDown()
        {
            bakingWorld.Dispose();
            fixture.DestroyAll();
        }

        // Fails if RagdollFreezeSystem stops enabling RagdollFrozen at maxAwakeSeconds, or if the solver stops skipping a frozen actor.
        [Test]
        public void Freezes_AfterTheTimeLimit_AndStopsMoving()
        {
            Entity actorEntity = BakeFallingActor(0.5f);
            bakingWorld.EntityManager.SetComponentEnabled<RagdollActor>(actorEntity, true);
            UpdateSystem<RagdollCaptureSystem>();

            for (int frameIndex = 0; frameIndex < 60; frameIndex++)
            {
                RunOneRagdollFrame();
            }

            Assert.IsTrue(bakingWorld.EntityManager.IsComponentEnabled<RagdollFrozen>(actorEntity), "the time limit must freeze the actor");

            RagdollBodyState frozenBodyState = ReadFirstBodyState(actorEntity);
            for (int frameIndex = 0; frameIndex < 10; frameIndex++)
            {
                RunOneRagdollFrame();
            }
            RagdollBodyState laterBodyState = ReadFirstBodyState(actorEntity);

            Assert.IsTrue(math.all(frozenBodyState.position == laterBodyState.position), "a frozen body must not move");
            Assert.IsTrue(math.all(frozenBodyState.linearVelocity == laterBodyState.linearVelocity), "a frozen body must not integrate");
        }

        // Fails if switching the ragdoll off no longer clears RagdollFrozen and awakeSeconds, so a revived unit would start frozen.
        [Test]
        public void Unfreezes_WhenTheRagdollIsSwitchedOffAndOnAgain()
        {
            Entity actorEntity = BakeFallingActor(0.5f);
            bakingWorld.EntityManager.SetComponentEnabled<RagdollActor>(actorEntity, true);
            UpdateSystem<RagdollCaptureSystem>();
            for (int frameIndex = 0; frameIndex < 60; frameIndex++)
            {
                RunOneRagdollFrame();
            }
            Assert.IsTrue(bakingWorld.EntityManager.IsComponentEnabled<RagdollFrozen>(actorEntity));

            bakingWorld.EntityManager.SetComponentEnabled<RagdollActor>(actorEntity, false);
            UpdateSystem<RagdollFreezeSystem>();

            Assert.IsFalse(bakingWorld.EntityManager.IsComponentEnabled<RagdollFrozen>(actorEntity), "switch-off must clear the freeze");
            Assert.AreEqual(0f, bakingWorld.EntityManager.GetComponentData<RagdollState>(actorEntity).awakeSeconds, "switch-off must reset the awake clock");
        }

        // Fails if the revive job writes RagdollState for a standing actor: the write bumps the chunk change version every frame.
        [Test]
        public void StandingActor_ChunkVersionDoesNotChange_OverTwoUpdates()
        {
            Entity actorEntity = BakeFallingActor(0.5f);
            EntityManager entityManager = bakingWorld.EntityManager;
            Assert.IsFalse(entityManager.IsComponentEnabled<RagdollActor>(actorEntity));
            entityManager.SetComponentEnabled<RagdollFrozen>(actorEntity, false);
            entityManager.SetComponentData(actorEntity, new RagdollState());

            UpdateSystem<RagdollFreezeSystem>();
            uint versionAfterFirstUpdate = ReadRagdollStateChangeVersion(actorEntity);
            UpdateSystem<RagdollFreezeSystem>();
            UpdateSystem<RagdollFreezeSystem>();

            Assert.AreEqual(versionAfterFirstUpdate, ReadRagdollStateChangeVersion(actorEntity), "a standing actor must not be written");
        }

        private uint ReadRagdollStateChangeVersion(Entity actorEntity)
        {
            ComponentTypeHandle<RagdollState> typeHandle = bakingWorld.EntityManager.GetComponentTypeHandle<RagdollState>(true);
            return bakingWorld.EntityManager.GetChunk(actorEntity).GetChangeVersion(ref typeHandle);
        }

        // Fails if the solver or probes treat a missing RagdollFrozen as frozen (the opt-in read breaks existing actors).
        [Test]
        public void ActorWithoutFrozenComponent_StillSimulates()
        {
            Entity actorEntity = BakeFallingActor(0.5f);
            bakingWorld.EntityManager.RemoveComponent<RagdollFrozen>(actorEntity);
            bakingWorld.EntityManager.SetComponentEnabled<RagdollActor>(actorEntity, true);
            UpdateSystem<RagdollCaptureSystem>();

            RagdollBodyState startBodyState = ReadFirstBodyState(actorEntity);
            for (int frameIndex = 0; frameIndex < 60; frameIndex++)
            {
                RunOneRagdollFrame();
            }
            RagdollBodyState laterBodyState = ReadFirstBodyState(actorEntity);

            Assert.Less(laterBodyState.position.y, startBodyState.position.y - 0.5f, "an actor without RagdollFrozen must keep falling");
        }

        private Entity BakeFallingActor(float maxAwakeSeconds)
        {
            RigAsset rig = fixture.CreateRig("Rig");
            ClipSetAsset clipSet = fixture.CreateClipSet("Set", 0x4700UL);
            rig.ragdollBodies.Add(new RagdollBodyDefinition
            {
                displayName = "Whole Actor",
                stableId = 100u,
                address = new RigNodeAddress { kind = RigNodeAddressKind.HierarchyPath, hierarchyPath = string.Empty }
            });
            GameObject actorGameObject = fixture.CreateStandardActor("Actor", rig, clipSet, false);

            bakingWorld.Bake(actorGameObject);
            bakingWorld.AssertNoUnexpectedToolkitErrors();

            // Sleep is out of reach and the ground is far below, so only the time limit can freeze it.
            bakingWorld.EntityManager.CreateSingleton(
                new RagdollConfig
                {
                    worldGravity = new float3(0f, -9.81f, 0f),
                    sleepLinearSpeed = 0.1f,
                    sleepAngularSpeed = 0.1f,
                    sleepDelaySeconds = 100f,
                    maxAwakeSeconds = maxAwakeSeconds,
                    maxSubstepsPerFrame = 8,
                    fallbackGroundHeight = -1000f,
                    contactProbeRadius = 0.02f
                },
                "RagdollConfig");

            Entity actorEntity = bakingWorld.GetPrimaryEntity(actorGameObject);
            bakingWorld.EntityManager.SetComponentData(actorEntity, LocalTransform.FromPosition(new float3(0f, 50f, 0f)));
            return actorEntity;
        }

        private RagdollBodyState ReadFirstBodyState(Entity actorEntity)
        {
            return bakingWorld.EntityManager.GetBuffer<RagdollBody>(actorEntity)[0].state;
        }

        private void RunOneRagdollFrame()
        {
            elapsedTime += FrameDeltaTime;
            bakingWorld.World.SetTime(new TimeData(elapsedTime, FrameDeltaTime));

            UpdateSystem<RagdollProbeFallbackSystem>();
            UpdateSystem<RagdollSolveSystem>();
            UpdateSystem<RagdollApplySystem>();
            UpdateSystem<RagdollFreezeSystem>();
        }

        private void UpdateSystem<TSystem>() where TSystem : unmanaged, ISystem
        {
            SystemHandle systemHandle = bakingWorld.World.GetOrCreateSystem<TSystem>();
            systemHandle.Update(bakingWorld.World.Unmanaged);
            bakingWorld.EntityManager.CompleteAllTrackedJobs();
        }
    }
}
