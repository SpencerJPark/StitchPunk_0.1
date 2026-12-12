using Unity.Entities;
using Unity.Mathematics;

public struct HitFlash   : IComponentData, IEnableableComponent { public float remaining; public float4 color; }
public struct HitPush    : IComponentData, IEnableableComponent { public float3 velocity; public float remaining; }
public struct HitStop    : IComponentData, IEnableableComponent { public float remaining; }
public struct MeleeWindUp: IComponentData, IEnableableComponent { public float elapsed; public float expectedSeconds; public bool unparryable; }
public struct Staggered  : IComponentData, IEnableableComponent { public float remaining; }
public struct ParryMarked: IComponentData, IEnableableComponent { public float remaining; }
public struct CameraShake : IComponentData { public float trauma; }   // singleton; systems add, CameraShakeDriver decays
public struct HitFeedbackConfig : IComponentData                     // singleton, created by HitFeedbackSystem.OnCreate
{
    public float flashSeconds, pushSeconds;
    public float hitStopPlayerHitSeconds, hitStopHeavySeconds, hitStopParrySeconds, hitStopPlayerHurtSeconds;
    public float traumaPlayerHit, traumaPlayerHurt, traumaHeavy, traumaParry;
}
