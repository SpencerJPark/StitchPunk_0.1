using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Shared bullet spawn (AiShootSystem, player firing). planarDirection must already be a unit vector on the XZ plane.
public static class ProjectileSpawnUtil
{
    // Main-thread overload: reads the prefab's Projectile first so fields not set here (radius) keep the prefab value.
    // A prefab without Lifetime gets no lifetime, as before.
    public static void SpawnProjectile(EntityManager entityManager, Entity projectilePrefab, in float3 muzzlePosition,
        in float3 planarDirection, float speed, Entity shooter, DamageSource damageSource, float lifetimeSeconds)
    {
        Entity projectileEntity = entityManager.Instantiate(projectilePrefab);
        entityManager.SetComponentData(projectileEntity,
            LocalTransform.FromPositionRotation(muzzlePosition, quaternion.LookRotationSafe(planarDirection, math.up())));

        Projectile projectile = entityManager.GetComponentData<Projectile>(projectileEntity);
        projectile.velocity     = planarDirection * speed;
        projectile.shooter      = shooter;
        projectile.origin       = muzzlePosition;
        projectile.damageSource = damageSource;
        entityManager.SetComponentData(projectileEntity, projectile);

        if (entityManager.HasComponent<Lifetime>(projectileEntity))
        {
            entityManager.SetComponentData(projectileEntity, new Lifetime { secondsRemaining = lifetimeSeconds });
            entityManager.SetComponentEnabled<Lifetime>(projectileEntity, true);
        }
    }

    // ECB overload cannot read the prefab, so the caller supplies radius and the prefab must carry Projectile and Lifetime.
    public static void SpawnProjectile(EntityCommandBuffer commandBuffer, Entity projectilePrefab, in float3 muzzlePosition,
        in float3 planarDirection, float speed, Entity shooter, DamageSource damageSource, float lifetimeSeconds,
        float radius = 0f)
    {
        Entity projectileEntity = commandBuffer.Instantiate(projectilePrefab);
        commandBuffer.SetComponent(projectileEntity,
            LocalTransform.FromPositionRotation(muzzlePosition, quaternion.LookRotationSafe(planarDirection, math.up())));
        commandBuffer.SetComponent(projectileEntity, new Projectile
        {
            velocity     = planarDirection * speed,
            shooter      = shooter,
            origin       = muzzlePosition,
            damageSource = damageSource,
            radius       = radius,
        });
        commandBuffer.SetComponent(projectileEntity, new Lifetime { secondsRemaining = lifetimeSeconds });
        commandBuffer.SetComponentEnabled<Lifetime>(projectileEntity, true);
    }
}
