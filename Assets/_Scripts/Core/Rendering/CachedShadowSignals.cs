using System.Collections.Generic;
using UnityEngine;

// The seam between the ECS side (which knows what the still shadow casters are) and CachedSunShadowCache (which draws them).
public static class CachedShadowSignals
{
    // "Light Layer 7" in the project's rendering layers. A still caster carries this bit and NOT Default: URP skips a caster
    // only when it shares no bit with the sun's shadow mask.
    public const uint StillCasterRenderingLayerMask = 1u << 7;

    // While false nothing is marked, so a scene without the cache casts through the cascades exactly as before.
    public static bool CacheIsRunning;

    // Goes up whenever still casters arrive, leave, or are newly marked.
    public static int StillCasterSetVersion;

    public static readonly List<Bounds> ChangedWorldBoxes = new List<Bounds>();
}
