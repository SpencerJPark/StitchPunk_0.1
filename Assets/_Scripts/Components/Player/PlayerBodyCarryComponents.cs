using Unity.Entities;

// A dead body tied up in a burlap sack (BodySacks_System.md). Its ResourceNode holds the one body, so zombies sent for bodies take sacks too;
// carried, the amount drops to 0 so nothing else goes after it.
public struct BodySack : IComponentData
{
    public Entity carrier; // Entity.Null while it lies on the ground
}

// On the unit library's entity, not the player: a loaded save replaces the player, and its links to prefabs come back empty.
public struct BodySackPrefab : IComponentData
{
    public Entity prefab;
}

// Enabled while the player holds E over a body to bag it. PlayerBagBodySystem owns it.
public struct PlayerBagging : IComponentData, IEnableableComponent
{
    public Entity body;
    public float timer;
}

// Enabled while the player carries a sack; nothing can be attacked meanwhile.
public struct PlayerBodyCarry : IComponentData, IEnableableComponent
{
    public Entity sack;
    public Entity unloadPlace; // where E would put the body right now; Entity.Null = nowhere in reach
}
