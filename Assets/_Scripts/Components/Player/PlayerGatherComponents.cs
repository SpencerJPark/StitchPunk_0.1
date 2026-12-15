using Unity.Entities;

// Enabled while the Interact action (keyboard E) is held; PlayerInputManager.PollInteractHold raises it.
public struct InteractHeldPlayerInput : IComponentData, IEnableableComponent
{
    public float heldSeconds;
}

// Enabled while the player harvests a node or tends a smelter on foot (OS-D7, OS-D11). PlayerHarvestSystem owns it.
public struct PlayerHarvest : IComponentData, IEnableableComponent
{
    public Entity node;
    public float timer;
}
