using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;

// Dollhouse View (Tasks/Plans/DollhouseView_System.md): pieces between a view and the player fade out and switch off.

// On the player. Enabled while a view wants a clear line to the player. CoatMenuController writes it.
public struct PlayerViewCorridor : IComponentData, IEnableableComponent
{
    // Where the camera will end up, not where it is mid-blend.
    public float3 viewerPosition;
    public float3 playerChestPosition;
    public float radiusMetres;
}

// On a prop root (or a building front root). Combined bounds of every renderer in the piece, in the root's local space
// (the caravan moves and the workstation is spawned at runtime, so world bounds cannot be baked).
public struct DollhousePiece : IComponentData
{
    public Unity.Mathematics.AABB localBounds;
    // Entity.Null for a plain prop; the building for a front piece.
    public Entity interiorOwner;
}

// On the same root. Enabled = this piece should be gone; the fade follows it.
public struct DollhouseHidden : IComponentData, IEnableableComponent { }

// On the same root. 1 = fully shown, 0 = gone.
public struct DollhouseFade : IComponentData
{
    public float shown01;
}

// On every renderer entity of the piece. Copied from the root each frame it changes.
[MaterialProperty("_DollhouseFade")]
public struct DollhouseFadeMaterialProperty : IComponentData
{
    public float shown01;
}

// On every renderer entity of the piece, the root included when it draws.
public struct DollhouseRenderer : IComponentData
{
    public Entity pieceRoot;
}

// On a building. The player standing inside this box opens the dollhouse.
public struct BuildingInterior : IComponentData
{
    public Unity.Mathematics.AABB worldBounds;
}

// Baking only, on the piece root: the renderer GameObjects' entities, for DollhouseRendererBakingSystem to tag.
[BakingType]
public struct DollhouseRendererBakingElement : IBufferElementData
{
    public Entity rendererEntity;
}
