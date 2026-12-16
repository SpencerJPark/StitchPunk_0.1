using Unity.Entities;

// Enabled while the Interact action (keyboard E) is held; PlayerInputManager.PollInteractHold raises it.
public struct InteractHeldPlayerInput : IComponentData, IEnableableComponent
{
    public float heldSeconds;
    public bool putAwayHeld; // Sneak (Shift) is down too: at a store, E puts goods away instead of loading the caravan (OS-D37)
}

// Enabled while the player harvests a node, tends a smelter or moves goods at a store on foot (OS-D7, OS-D11, OS-D37). PlayerHarvestSystem owns it.
public struct PlayerHarvest : IComponentData, IEnableableComponent
{
    public Entity node;
    public float timer;
}
