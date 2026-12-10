using Unity.Entities;
using Unity.Mathematics;

// One-frame signal entity: something that does not move (a building, a placed prop) changed inside this world box, so the cached
// sun shadows over it must be redrawn. Consumed by CachedShadowInvalidationSystem. Tiles streaming in and out need no request.
public struct CachedShadowDirtyRequest : IComponentData
{
    public float3 centreMetres;
    public float3 halfExtentsMetres;
}
