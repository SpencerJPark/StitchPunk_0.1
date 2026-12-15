using Unity.Entities;
using Unity.Mathematics;

// Camp build mode (OpenWorldSlice_System.md OS-D13/OS-D14).
public enum BuildCellState : byte
{
    Free,
    Blocked,
    OutsideZone,
    FootprintValid,
    FootprintBlocked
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
    public bool hasRay;
}

public struct OnBuildPlaceInput : IComponentData, IEnableableComponent
{
    public bool keepPlacing; // Shift held: stay in build mode with the same building
}

public struct OnBuildRotateInput : IComponentData, IEnableableComponent { }

public struct OnBuildCycleInput : IComponentData, IEnableableComponent
{
    public int direction; // +1 / -1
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
    public int2 overlayOriginCell;
    public int overlayWindowCells;
}

public struct BuildPreviewFootprintCell : IBufferElementData
{
    public int2 cell;
    public bool isValid;
}

// Row-major (index = z * overlayWindowCells + x) window starting at BuildPreview.overlayOriginCell.
public struct BuildOverlayCell : IBufferElementData
{
    public BuildCellState state;
    public float groundHeight;
}
