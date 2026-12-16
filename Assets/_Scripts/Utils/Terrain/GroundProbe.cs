using Unity.Mathematics;
using Unity.Physics;

// Ground height under a point by one ray against the ground layer. Works with or without streamed terrain. Burst-callable.
public static class GroundProbe
{
    private const float ProbeAboveMetres = 5f;
    private const float ProbeBelowMetres = 20f;

    public static bool TryFindGroundHeight(in CollisionWorld collisionWorld, uint groundLayerMask, float3 position, out float groundHeight)
    {
        RaycastInput groundRay = new RaycastInput
        {
            Start = position + new float3(0f, ProbeAboveMetres, 0f),
            End = position - new float3(0f, ProbeBelowMetres, 0f),
            Filter = BuildCellValidation.GroundFilter(groundLayerMask),
        };
        bool foundGround = collisionWorld.CastRay(groundRay, out RaycastHit groundHit);
        groundHeight = foundGround ? groundHit.Position.y : position.y;
        return foundGround;
    }
}
