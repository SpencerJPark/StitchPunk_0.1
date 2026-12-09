using DotsAnimationToolkit;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace StitchPunk.Tests.PlayMode
{
    // A unit outside the camera's side planes stops being animated, and starts again when it comes back into view.
    public sealed class CameraVisibilityTests
    {
        private World testWorld;
        private EntityManager entityManager;

        [SetUp]
        public void SetUp()
        {
            testWorld = new World("CameraVisibilityTests");
            entityManager = testWorld.EntityManager;

            // A view looking down +z from the origin, 45 degrees to each side and up and down.
            float diagonal = math.sqrt(0.5f);
            Entity cameraEntity = entityManager.CreateEntity(typeof(CameraView), typeof(CameraSidePlanes));
            entityManager.SetComponentData(cameraEntity, new CameraView { center = float3.zero, viewRadius = 500f });
            entityManager.SetComponentData(cameraEntity, new CameraSidePlanes
            {
                leftPlane = new float4(diagonal, 0f, diagonal, 0f),
                rightPlane = new float4(-diagonal, 0f, diagonal, 0f),
                bottomPlane = new float4(0f, diagonal, diagonal, 0f),
                topPlane = new float4(0f, -diagonal, diagonal, 0f),
                hasBeenWritten = true,
            });
        }

        [TearDown]
        public void TearDown()
        {
            if (testWorld != null && testWorld.IsCreated)
                testWorld.Dispose();
            testWorld = null;
        }

        private void RunVisibility()
        {
            testWorld.GetOrCreateSystem<CameraVisibilitySystem>().Update(testWorld.Unmanaged);
            entityManager.CompleteAllTrackedJobs();
        }

        [Test]
        public void AUnitBehindTheCameraStopsBeingAnimatedAndStartsAgainInView()
        {
            Entity unit = entityManager.CreateEntity(typeof(LocalTransform), typeof(CameraVisible), typeof(AnimVisible));
            entityManager.AddBuffer<BodyPart>(unit);
            entityManager.SetComponentData(unit, LocalTransform.FromPosition(new float3(0f, 0f, -30f)));

            RunVisibility();
            Assert.IsFalse(entityManager.IsComponentEnabled<CameraVisible>(unit), "behind the camera, inside the circle");
            Assert.IsFalse(entityManager.IsComponentEnabled<AnimVisible>(unit), "the animation flag follows");

            entityManager.SetComponentData(unit, LocalTransform.FromPosition(new float3(0f, 0f, 30f)));
            RunVisibility();
            Assert.IsTrue(entityManager.IsComponentEnabled<CameraVisible>(unit));
            Assert.IsTrue(entityManager.IsComponentEnabled<AnimVisible>(unit));
        }
    }
}
