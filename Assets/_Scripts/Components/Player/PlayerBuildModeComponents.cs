using Unity.Entities;
using Unity.Mathematics;

// Camp build mode (OpenWorldSlice_System.md OS-D13/OS-D14).
public enum BuildCellState : byte
{
    Free,
    Blocked,
    OutsideZone
}

// Enabled = build mode open. PlayerInputManager watches this bit to switch to the Build map.
public struct PlayerBuildMode : IComponentData, IEnableableComponent
{
    public int selectedDefinitionIndex;
    public int rotationQuarterTurns;
    public Entity campCaravan;
    public float3 campCentre;
    // The seat build mode was opened from (Entity.Null = on foot). Leaving build mode returns to it (OS-D17).
    public Entity enteredFromSeat;
}

// B pressed with a linked caravan: BuildModeControlSystem decides whether build mode opens.
public struct OnBuildModeEntryRequest : IComponentData, IEnableableComponent { }

// Written by PlayerInputManager while the Build map is active: the camera ray through the mouse.
public struct BuildCursorInput : IComponentData
{
    public float3 rayOrigin;
    public float3 rayDirection;
    public bool takeDownHeld; // X
    public bool hasRay;
}

public struct OnBuildPlaceInput : IComponentData, IEnableableComponent
{
    public bool keepPlacing; // Shift held: stay in build mode with the same building
}

public struct OnBuildRotateInput : IComponentData, IEnableableComponent { }

public struct OnBuildCycleInput : IComponentData, IEnableableComponent
{
    public int direction; // +1 / -1 from the wheel; the build bar sends the whole distance to the picked building
}

public struct OnBuildExitInput : IComponentData, IEnableableComponent { }

public struct BuildPreview : IComponentData
{
    public bool hasPreview;
    public bool isValid;
    public int definitionIndex;
    public int2 originCell;
    public int rotationQuarterTurns;
    public float3 ghostPosition;
    public quaternion ghostRotation;
    // The placed building under the pointer, and how long X has been held on it (BuildTakeDownSystem). Below 0 = wait for the key to come up.
    public Entity hoveredBuilding;
    public float takeDownHeldSeconds;

    // Corner-height cache (OS-D32). Not cleared per frame: BuildPreviewSystem re-samples only when build mode opens, the camp centre changes,
    // or once physics appears after a physics-less sample.
    public int2 zoneCentreCell;
    public bool hasCornerHeights;
    public bool cornerHeightsFromPhysics;
    public float3 cornerHeightsCampCentre;
    // Bumped on every re-sample so BuildGridOverlayPresenter knows to rebuild the grid mesh.
    public int cornerHeightsVersion;
}

// The wire tool while it is the chosen building (BuildWireSystem). startNode = the end already clicked.
public struct PlayerWireTool : IComponentData
{
    public bool isActive;
    public Entity startNode;
    public Entity hoveredNode;
    public float3 pointerPosition;
    public WireProblem problem;
    public bool wouldRemoveWire;
}

public struct BuildPreviewFootprintCell : IBufferElementData
{
    public int2 cell;
    public bool isValid;
    // Fallback height for a footprint cell outside the zone, where no corner heights are cached.
    public float groundHeight;
}

// Ground height at every grid corner of the camp zone, row-major (BuildGridMath.ZoneCornerIndex), 42 x 42 at half-size 20.
// Capacity 0 keeps the ~7 KB off the player's chunk.
[InternalBufferCapacity(0)]
public struct BuildGridCornerHeight : IBufferElementData
{
    public float height;
}
