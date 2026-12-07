using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;

public struct AttackRequest : IComponentData, IEnableableComponent
{
    public Entity       targetEntity;
    public DamageSource damageSource;
    public bool         hitFired;
    public float      elapsed;
}
[InternalBufferCapacity(4)]
public struct AvailableAttack : IBufferElementData
{
    public ActionType   actionType;
    public DamageSource damageSource;
}
