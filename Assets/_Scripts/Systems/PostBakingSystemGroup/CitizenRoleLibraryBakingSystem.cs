using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

[BakingVersion("stitchpunk", 2)]
[WorldSystemFilter(WorldSystemFilterFlags.BakingSystem)]
[UpdateInGroup(typeof(PostBakingSystemGroup))]
public partial struct CitizenRoleLibraryBakingSystem : ISystem
{
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<CitizenRoleLibraryReference>();
    }

    public void OnUpdate(ref SystemState state)
    {
        CitizenRoleLibrarySO librarySO = null;
        foreach (RefRO<CitizenRoleLibraryReference> reference in SystemAPI.Query<RefRO<CitizenRoleLibraryReference>>())
        {
            librarySO = reference.ValueRO.library.Value;
            break;
        }

        if (librarySO == null) return;

        int roleCount = librarySO.roles != null ? librarySO.roles.Count : 0;

        using BlobBuilder builder = new BlobBuilder(Allocator.Temp);
        ref CitizenRoleLibraryBlob root = ref builder.ConstructRoot<CitizenRoleLibraryBlob>();
        BlobBuilderArray<CitizenRoleBlob> rolesBuilder = builder.Allocate(ref root.roles, roleCount);

        for (int roleIndex = 0; roleIndex < roleCount; roleIndex++)
        {
            CitizenRoleSO role = librarySO.roles[roleIndex];
            if (role == null)
            {
                rolesBuilder[roleIndex].isHeroRole = false;
                builder.Allocate(ref rolesBuilder[roleIndex].schedule, 0);
                continue;
            }

            rolesBuilder[roleIndex].isHeroRole = role.isHeroRole;

            // Sort a copy so the asset's own list order is never changed.
            List<ScheduleEntryAuthoring> sortedEntries = role.schedule != null
                ? new List<ScheduleEntryAuthoring>(role.schedule)
                : new List<ScheduleEntryAuthoring>();
            sortedEntries.Sort((ScheduleEntryAuthoring first, ScheduleEntryAuthoring second) =>
                first.startHour.CompareTo(second.startHour));

            BlobBuilderArray<ScheduleEntryBlob> scheduleBuilder =
                builder.Allocate(ref rolesBuilder[roleIndex].schedule, sortedEntries.Count);
            for (int entryIndex = 0; entryIndex < sortedEntries.Count; entryIndex++)
            {
                scheduleBuilder[entryIndex].startTimeOfDay01 = math.saturate(sortedEntries[entryIndex].startHour / 24f);
                scheduleBuilder[entryIndex].block = sortedEntries[entryIndex].block;
            }
        }

        BlobAssetReference<CitizenRoleLibraryBlob> blobRef =
            builder.CreateBlobAssetReference<CitizenRoleLibraryBlob>(Allocator.Persistent);

        foreach (RefRW<CitizenRoleLibrary> holder in SystemAPI.Query<RefRW<CitizenRoleLibrary>>())
        {
            if (holder.ValueRO.library.IsCreated)
                holder.ValueRW.library.Dispose();

            holder.ValueRW.library = blobRef;
        }
    }

    public void OnDestroy(ref SystemState state)
    {
        foreach (RefRW<CitizenRoleLibrary> holder in SystemAPI.Query<RefRW<CitizenRoleLibrary>>())
        {
            if (holder.ValueRO.library.IsCreated)
                holder.ValueRW.library.Dispose();
        }
    }
}
