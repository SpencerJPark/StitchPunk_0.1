using Unity.Entities;
using Unity.Mathematics;

// Player-side workstation state (CampLoop_System.md §4).
public struct WorkstationPrefabReference : IComponentData
{
    public Entity prefab;
}

// Entity.Null = no workstation deployed.
public struct PlayerWorkstationLink : IComponentData
{
    public Entity workstation;
}

// Deploy key pressed this frame; toggles the placement preview.
public struct OnDeployWorkstationInput : IComponentData, IEnableableComponent { }

// Enabled = previewing a placement.
public struct PlayerWorkstationPlacement : IComponentData, IEnableableComponent
{
    public float3 position;
    public quaternion rotation;
    public bool isValid;
}

// Enabled = mounted. PlayerInputManager watches this bit to switch the action map and camera.
public struct WorkstationMounted : IComponentData, IEnableableComponent
{
    public Entity workstation;
    public int healthWhenMounted;
}

public struct WorkstationDismountRequest : IComponentData, IEnableableComponent { }

// Enabled = driving the caravan (Caravan_System.md). PlayerInputManager watches this bit to switch to the Vehicle map.
public struct DrivingCaravan : IComponentData, IEnableableComponent
{
    public Entity caravan;
}

// Who is close enough to talk to, refreshed every frame by ShopTalkSystem. person is Entity.Null when nobody is; with a shop
// still set, the player stands at a counter with nobody serving.
public struct PlayerTalkTarget : IComponentData
{
    public Entity person;
    public Entity shop;   // their wagon or ShopCounter
}

// The Vehicle map's Steer stick: y = throttle/brake, x = turn. Written by PlayerInputManager.
public struct CaravanDriveInput : IComponentData
{
    public float2 steer;
}

// ExitVehicle pressed this frame (E while driving): park and step out.
public struct OnExitVehicleInput : IComponentData, IEnableableComponent { }

// Singleton baked disabled by CampLoopRulesAuthoring; enabled when the stationary hut is destroyed or the player dies.
public struct CampLoopGameOver : IComponentData, IEnableableComponent
{
    public GameOverReason reason;
}
