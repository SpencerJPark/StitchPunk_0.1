using Unity.Entities;
using Unity.Mathematics;

namespace DotsMovementToolkit
{
    // Baked by NavGridAuthoring.Baker. The root MovementSystemGroup requires this singleton
    // to update at all: no config baked in the world means the whole toolkit idles — the
    // generic, game-agnostic replacement for a scene-gate tag.
    public struct NavGridSettings : IComponentData
    {
        public int width;
        public int height;
        public int layerCount;
        public float cellSize;
        public float layerHeight;

        // World position of cell (0,0)'s corner. NavGridAuthoring derives it from its own transform,
        // optionally centring the footprint on it rather than extending only into +X/+Z.
        public float3 gridOrigin;

        public uint wallLayerMask;
        public uint heavyLayerMask;
        public uint groundLayerMask;
        public byte wallCost;
        public byte heavyCost;
        public byte defaultCost;

        // A* agents whose targets lie within crowdTargetRadius of each other share one flow field
        // once there are at least crowdFlowFieldThreshold of them. 0 turns the switch off.
        public int crowdFlowFieldThreshold;
        public float crowdTargetRadius;
        // A trip shorter than this stays on A*: a whole-grid field search to walk a few metres costs more than the short path. 0 = no minimum.
        public float crowdMinimumTravelDistance;

        // Flow fields kept alive at once; each costs width * height * 12 bytes, so a big grid wants few. 0 = FlowFieldSystem default.
        public int flowFieldMapCount;

        // True when something else owns the cost map (a streaming window): NavGridSystem then starts it
        // all wallCost and never rebuilds it from physics bodies.
        public bool externalCostRegions;
    }
}
