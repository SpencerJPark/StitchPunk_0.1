using Unity.Entities;

// Main-thread read of the baked TerrainWorldBounds for the camera limit, the sea and the backdrop. False in worlds without an edge.
public static class TerrainWorldBoundsLookup
{
    private static World cachedWorld;
    private static EntityQuery worldBoundsQuery;

    public static bool TryGetWorldBounds(out TerrainWorldBounds worldBounds)
    {
        worldBounds = default;
        World defaultWorld = World.DefaultGameObjectInjectionWorld;
        if (defaultWorld == null || !defaultWorld.IsCreated)
            return false;
        if (cachedWorld != defaultWorld)
        {
            cachedWorld = defaultWorld;
            worldBoundsQuery = defaultWorld.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<TerrainWorldBounds>());
        }
        return worldBoundsQuery.TryGetSingleton(out worldBounds);
    }
}
