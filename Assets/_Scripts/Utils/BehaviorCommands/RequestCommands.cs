using Unity.Burst;
using Unity.Entities;

// RequestAttack / RequestSocialResponse / ModifyMotivation — all fire-and-advance. ModifyMotivation
// takes its dependencies directly (not BehaviorCommandContext): BehaviorInterruptSystem's
// interruptionCleanup pass reuses it and doesn't carry the execution job's full lookup set.
[BurstCompile]
public static class RequestCommands
{
    public static void RunRequestAttack(
        ref BehaviorCommandContext        context,
        Entity                             unit,
        ref StateMachine                   stateMachine,
        in DynamicBuffer<AvailableAttack>  availableAttacks)
    {
        // AttackRequestSystem reads targetEntity/damageSource and the swing timer, so a fresh
        // request must be written each swing — enabling alone would reuse stale hitFired/elapsed.
        if (!context.attackRequestLookup.HasComponent(unit)) return;

        DamageSource damageSource = DamageSource.None;
        for (int i = 0; i < availableAttacks.Length; i++)
        {
            if (availableAttacks[i].actionType != stateMachine.action) continue;
            damageSource = availableAttacks[i].damageSource;
            break;
        }

        bool isMeleeAction = stateMachine.action == ActionType.MeleeContinuous
                          || stateMachine.action == ActionType.MeleeSingle
                          || stateMachine.action == ActionType.Swing;
        if (damageSource != DamageSource.None && isMeleeAction)
        {
            DamageSource heldWeaponAttack = HeldMeleeWeaponAttack(ref context, unit);
            if (heldWeaponAttack != DamageSource.None) damageSource = heldWeaponAttack;
        }

        if (damageSource != DamageSource.None && stateMachine.targetEntity != Entity.Null)
        {
            context.attackRequestLookup[unit] = new AttackRequest
            {
                targetEntity = stateMachine.targetEntity,
                damageSource = damageSource,
                hitFired     = false,
                elapsed      = 0f,
            };
            context.attackRequestLookup.SetComponentEnabled(unit, true);

            // Via ECB: the context has no MeleeWindUp lookup or attack blob. AttackRequestSystem fills
            // expectedSeconds/unparryable from the blob on its first mirrored frame. Every unit with Health bakes MeleeWindUp.
            if (isMeleeAction)
            {
                context.ecb.SetComponent(context.entityIndex, unit, new MeleeWindUp
                {
                    elapsed         = 0f,
                    expectedSeconds = 0f,
                    unparryable     = false,
                });
                context.ecb.SetComponentEnabled<MeleeWindUp>(context.entityIndex, unit, true);
            }
        }
        else if (context.loggingEnabled)
        {
            LogUtil.Log(ref context.ecb, context.entityIndex,
                $"[BehaviorExecution] RequestAttack skipped — no attack mapped to {stateMachine.action.Name()} or no target",
                LogLevel.Warning, context.timestamp, category: LogCategory.StateMachine);
        }
    }

    static DamageSource HeldMeleeWeaponAttack(ref BehaviorCommandContext context, Entity unit)
    {
        if (!context.itemLibrary.IsCreated) return DamageSource.None;
        if (!context.unitEquipLookup.HasComponent(unit)) return DamageSource.None;

        Entity heldItemEntity = context.unitEquipLookup[unit].equipItemEntity;
        if (heldItemEntity == Entity.Null || !context.itemLookup.HasComponent(heldItemEntity)) return DamageSource.None;

        int itemIndex = (int)context.itemLookup[heldItemEntity].itemType;
        ref BlobArray<ItemBlob> items = ref context.itemLibrary.Value.items;
        if (itemIndex < 0 || itemIndex >= items.Length) return DamageSource.None;

        if (!items[itemIndex].meleeUsesWeaponAttack) return DamageSource.None;
        return items[itemIndex].weaponAttack;
    }

    public static void RunRequestSocialResponse(
        ref BehaviorCommandContext context,
        Entity                     unit,
        in StateMachine            stateMachine)
    {
        // Written via ECB, not a lookup: multiple initiators may target the same invitee
        // in one frame, so the "one owner" rule that makes the other lookups safe doesn't
        // hold. SocialResponseSystem consumes the invite next frame.
        if (stateMachine.targetEntity != Entity.Null
            && context.socialInviteLookup.HasComponent(stateMachine.targetEntity))
        {
            context.ecb.SetComponent(context.entityIndex, stateMachine.targetEntity,
                new SocialInvite { initiator = unit });
            context.ecb.SetComponentEnabled<SocialInvite>(context.entityIndex, stateMachine.targetEntity, true);
        }
    }

    public static void RunModifyMotivation(
        EntityCommandBuffer.ParallelWriter ecb,
        int                                 entityIndex,
        Entity                              unit,
        in BehaviorCommand                  cmd)
    {
        ecb.AppendToBuffer(entityIndex, unit, new MotivationChangeRequest
        {
            needType   = (NeedType)cmd.IntParam,
            changeType = MotivationChangeType.Add,
            value      = cmd.FloatParam,
        });
    }
}
