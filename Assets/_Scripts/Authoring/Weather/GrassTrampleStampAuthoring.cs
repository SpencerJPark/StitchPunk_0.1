using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

// Explicit per-prefab override of the trampling radius; other bakers use GrassTrampleStampBaking.AddDefaultStamp.
public class GrassTrampleStampAuthoring : MonoBehaviour
{
    public float radiusMetres = GrassTrampleStampBaking.DefaultRadiusMetres;

    [BakingVersion("stitchpunk", 1)]
    public class Baker : Baker<GrassTrampleStampAuthoring>
    {
        public override void Bake(GrassTrampleStampAuthoring authoring)
        {
            Entity entity = GetEntity(TransformUsageFlags.Dynamic);
            AddComponent(entity, new GrassTrampleStamp
            {
                radiusMetres = GrassTrampleStampBaking.ClampRadius(authoring.radiusMetres),
            });
        }
    }
}

public static class GrassTrampleStampBaking
{
    public const float DefaultRadiusMetres = 0.6f;

    public static float ClampRadius(float radiusMetres)
    {
        return math.clamp(radiusMetres, 0.05f, 8f);
    }

    // Skips when the explicit authoring exists on the same object: it owns the stamp, a second AddComponent would throw.
    public static void AddDefaultStamp<TAuthoring>(Baker<TAuthoring> baker, Entity entity, TAuthoring authoring, float radiusMetres)
        where TAuthoring : Component
    {
        if (baker.GetComponent<GrassTrampleStampAuthoring>(authoring) != null) return;

        baker.AddComponent(entity, new GrassTrampleStamp { radiusMetres = ClampRadius(radiusMetres) });
    }
}
