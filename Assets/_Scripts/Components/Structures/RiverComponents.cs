using Unity.Entities;
using Unity.Mathematics;

// One stretch of water between two measured points. One entity a river, made by RiverCoursePublisher.
[InternalBufferCapacity(0)]
public struct RiverSegment : IBufferElementData
{
    public float2 startXZ;
    public float2 endXZ;
    public float startHalfWidth;
    public float endHalfWidth;
}
