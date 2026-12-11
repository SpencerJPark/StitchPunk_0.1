using NUnit.Framework;
using Unity.Collections;
using Unity.Mathematics;

namespace StitchPunk.Tests
{
    // The cases that made a wagon circle in the first play run (TravellingCaravans_System.md, Phase 1).
    [TestFixture]
    public sealed class CaravanRoadFollowMathTests
    {
        private static NativeArray<CaravanRouteWaypoint> Route(params float3[] points)
        {
            NativeArray<CaravanRouteWaypoint> waypoints = new NativeArray<CaravanRouteWaypoint>(points.Length, Allocator.Temp);
            for (int pointIndex = 0; pointIndex < points.Length; pointIndex++)
            {
                waypoints[pointIndex] = new CaravanRouteWaypoint { position = points[pointIndex] };
            }
            return waypoints;
        }

        [Test]
        public void AWagonThatStartsBesideTheFirstWaypointDoesNotTurnBackForIt()
        {
            NativeArray<CaravanRouteWaypoint> waypoints = Route(new float3(0f, 0f, 0f), new float3(0f, 0f, 50f));
            // Six metres to the side and already two metres along the first leg: further off than the reach radius.
            int nextWaypointIndex = CaravanRoadFollowMath.AdvancePastReachedWaypoints(in waypoints, 0, new float3(6f, 0f, 2f), 2.5f);
            Assert.AreEqual(1, nextWaypointIndex);
            waypoints.Dispose();
        }

        [Test]
        public void AWagonBehindTheFirstWaypointStillDrivesToIt()
        {
            NativeArray<CaravanRouteWaypoint> waypoints = Route(new float3(0f, 0f, 0f), new float3(0f, 0f, 50f));
            int nextWaypointIndex = CaravanRoadFollowMath.AdvancePastReachedWaypoints(in waypoints, 0, new float3(6f, 0f, -10f), 2.5f);
            Assert.AreEqual(0, nextWaypointIndex);
            waypoints.Dispose();
        }

        [Test]
        public void ANearMissLevelWithTheBayCountsAsArrived()
        {
            NativeArray<CaravanRouteWaypoint> waypoints = Route(new float3(0f, 0f, 0f), new float3(0f, 0f, 50f));
            float3 threeMetresWideOfTheEnd = new float3(3f, 0f, 50.5f);
            float remainingMetres = CaravanRoadFollowMath.RemainingMetres(in waypoints, 1, threeMetresWideOfTheEnd);
            Assert.IsTrue(CaravanRoadFollowMath.HasArrived(in waypoints, 1, threeMetresWideOfTheEnd, remainingMetres, 1.2f, 5f));

            float3 threeMetresWideButShort = new float3(3f, 0f, 45f);
            remainingMetres = CaravanRoadFollowMath.RemainingMetres(in waypoints, 1, threeMetresWideButShort);
            Assert.IsFalse(CaravanRoadFollowMath.HasArrived(in waypoints, 1, threeMetresWideButShort, remainingMetres, 1.2f, 5f));
            waypoints.Dispose();
        }

        [Test]
        public void TheLaneOffsetIsToTheLeftOfTravel()
        {
            NativeList<float3> points = new NativeList<float3>(Allocator.Temp);
            points.Add(new float3(0f, 0f, 0f));
            points.Add(new float3(0f, 0f, 10f));
            CaravanRoadFollowMath.ApplyLaneOffset(ref points, 2f);
            // Travelling north (+Z), left is west (-X).
            Assert.AreEqual(-2f, points[0].x, 0.001f);
            Assert.AreEqual(-2f, points[1].x, 0.001f);
            points.Dispose();
        }

        private static CaravanRouteWaypoint RoadPoint(float3 position, bool isOnRoad)
        {
            return new CaravanRouteWaypoint { position = position, isOnRoad = isOnRoad };
        }

        [Test]
        public void LaneWaypointsSitLeftOfTravelOnRoadPointsOnly()
        {
            NativeArray<CaravanRouteWaypoint> centreLine = new NativeArray<CaravanRouteWaypoint>(4, Allocator.Temp);
            centreLine[0] = RoadPoint(new float3(5f, 0f, -5f), false);
            centreLine[1] = RoadPoint(new float3(0f, 0f, 0f), true);
            centreLine[2] = RoadPoint(new float3(0f, 0f, 10f), true);
            centreLine[3] = RoadPoint(new float3(5f, 0f, 15f), false);
            NativeList<CaravanRouteWaypoint> lane = new NativeList<CaravanRouteWaypoint>(Allocator.Temp);
            lane.Add(default);

            CaravanRoadFollowMath.BuildLaneWaypoints(in centreLine, 2f, ref lane);

            Assert.AreEqual(4, lane.Length);
            Assert.AreEqual(5f, lane[0].position.x, 0.001f);
            Assert.AreEqual(-2f, lane[1].position.x, 0.001f);
            Assert.AreEqual(-2f, lane[2].position.x, 0.001f);
            Assert.AreEqual(5f, lane[3].position.x, 0.001f);
            centreLine.Dispose();
            lane.Dispose();
        }

        [Test]
        public void OpposingWagonsOnOneRoadAreTwoLaneOffsetsApart()
        {
            NativeArray<CaravanRouteWaypoint> forwards = new NativeArray<CaravanRouteWaypoint>(2, Allocator.Temp);
            forwards[0] = RoadPoint(new float3(0f, 0f, 0f), true);
            forwards[1] = RoadPoint(new float3(0f, 0f, 20f), true);
            NativeArray<CaravanRouteWaypoint> backwards = new NativeArray<CaravanRouteWaypoint>(2, Allocator.Temp);
            backwards[0] = forwards[1];
            backwards[1] = forwards[0];
            NativeList<CaravanRouteWaypoint> forwardLane = new NativeList<CaravanRouteWaypoint>(Allocator.Temp);
            NativeList<CaravanRouteWaypoint> backwardLane = new NativeList<CaravanRouteWaypoint>(Allocator.Temp);

            CaravanRoadFollowMath.BuildLaneWaypoints(in forwards, 2.5f, ref forwardLane);
            CaravanRoadFollowMath.BuildLaneWaypoints(in backwards, 2.5f, ref backwardLane);

            Assert.AreEqual(5f, math.abs(forwardLane[0].position.x - backwardLane[1].position.x), 0.001f);
            forwards.Dispose();
            backwards.Dispose();
            forwardLane.Dispose();
            backwardLane.Dispose();
        }

        [Test]
        public void TheClosestPointOnTheCurrentLegIsLevelWithTheWagon()
        {
            NativeArray<CaravanRouteWaypoint> waypoints = Route(new float3(0f, 0f, 0f), new float3(0f, 0f, 20f));
            float3 closestPoint = CaravanRoadFollowMath.ClosestPointOnCurrentLeg(in waypoints, 1, new float3(3f, 0f, 10f));
            Assert.AreEqual(0f, closestPoint.x, 0.001f);
            Assert.AreEqual(10f, closestPoint.z, 0.001f);
            waypoints.Dispose();
        }

        [Test]
        public void TrimmingTheEndShortensTheRouteByThatMuchPath()
        {
            NativeList<float3> points = new NativeList<float3>(Allocator.Temp);
            points.Add(new float3(0f, 0f, 0f));
            points.Add(new float3(0f, 0f, 30f));
            points.Add(new float3(0f, 0f, 40f));
            CaravanRoadFollowMath.TrimRouteEnd(ref points, 20f);
            Assert.AreEqual(2, points.Length);
            Assert.AreEqual(20f, points[1].z, 0.001f);
            points.Dispose();
        }
    }
}
