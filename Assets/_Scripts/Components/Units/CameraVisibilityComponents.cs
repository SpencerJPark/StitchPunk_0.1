using Unity.Entities;
using Unity.Mathematics;

// Camera-visibility gate (PRESENTATION ONLY). Enabled = the entity is on screen (or within the
// hysteresis padding of it); disabled = safely off screen. Flipped by CameraVisibilitySystem
// (GameManagerSystemGroup) from the CameraView singleton — on character rig roots directly, and
// propagated to every BodyPart child so part-level presentation jobs can chunk-filter on it.
//
// ⚠ HARD RULE: only presentation-side systems (animation sampling/apply, image-index push,
// billboard) may gate on this tag. Simulation systems (AI, movement, combat, health) must NEVER
// filter on it — the world keeps running off screen, or behavior becomes camera-dependent.
// The one named exception: CaravanOffScreenTravelSystem slides an unseen NPC wagon along its lane
// (CaravanLanes CL-D6, owner 2026-12-11).
//
// Baked ENABLED by CharacterRigAuthoring (roots), BodyPartAuthoring (parts), and
// ImageIndexAuthoring (standalone image-index quads — never flipped, they belong to no rig, the
// tag just keeps them matching the gated presentation queries).
public struct CameraVisible : IComponentData, IEnableableComponent { }

// The camera's four side planes (PRESENTATION ONLY, same hard rule as CameraVisible). The CameraView circle alone
// called every unit within 49 m on screen in the close view, where the real view is a narrow wedge holding a tenth of them.
// Each plane is (inward normal, distance): a point is inside when dot(normal, point) + distance >= 0.
public struct CameraSidePlanes : IComponentData
{
    public float4 leftPlane;
    public float4 rightPlane;
    public float4 bottomPlane;
    public float4 topPlane;
    // False until a camera has written once; the circle decides alone until then.
    public bool hasBeenWritten;

    // A negative result is how far outside the nearest side plane the point is, in metres.
    public readonly float SignedDistanceInsideMetres(float3 worldPoint)
    {
        float4 homogeneousPoint = new float4(worldPoint, 1f);
        return math.min(
            math.min(math.dot(leftPlane, homogeneousPoint), math.dot(rightPlane, homogeneousPoint)),
            math.min(math.dot(bottomPlane, homogeneousPoint), math.dot(topPlane, homogeneousPoint)));
    }
}
