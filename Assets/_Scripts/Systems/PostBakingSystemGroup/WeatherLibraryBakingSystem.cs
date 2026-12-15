using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

[BakingVersion("stitchpunk", 3)]
[WorldSystemFilter(WorldSystemFilterFlags.BakingSystem)]
[UpdateInGroup(typeof(PostBakingSystemGroup))]
public partial struct WeatherLibraryBakingSystem : ISystem
{
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<WeatherLibraryReference>();
    }

    public void OnUpdate(ref SystemState state)
    {
        WeatherLibrarySO librarySO = null;
        foreach (RefRO<WeatherLibraryReference> reference in SystemAPI.Query<RefRO<WeatherLibraryReference>>())
        {
            librarySO = reference.ValueRO.library.Value;
            break;
        }

        if (librarySO == null) return;

        Dictionary<int, WeatherPresetSO> soByIndex =
            BlobLibraryUtils.BuildEnumLookup(librarySO.presets, so => (int)so.type);
        int typeCount = BlobLibraryUtils.EnumCount<WeatherPresetType>();

        using BlobBuilder builder = new BlobBuilder(Allocator.Temp);
        ref WeatherLibraryBlob root = ref builder.ConstructRoot<WeatherLibraryBlob>();
        BlobBuilderArray<WeatherPresetBlob> presetsBuilder = builder.Allocate(ref root.presets, typeCount);

        for (int typeIndex = 0; typeIndex < typeCount; typeIndex++)
        {
            if (soByIndex.TryGetValue(typeIndex, out WeatherPresetSO presetSO))
                presetsBuilder[typeIndex] = presetSO.ToBlob();
            else
                presetsBuilder[typeIndex] = WeatherPresetSO.DefaultBlob();
        }

        BlobBuilderArray<float> weightsBuilder = builder.Allocate(ref root.presetWeights, typeCount);
        for (int typeIndex = 0; typeIndex < typeCount; typeIndex++)
            weightsBuilder[typeIndex] = 0f;
        if (librarySO.presetWeights != null)
        {
            foreach (WeatherLibrarySO.WeatherPresetWeight presetWeight in librarySO.presetWeights)
            {
                int typeIndex = (int)presetWeight.preset;
                // A weight for a preset the library has no asset for is dropped, so the schedule never asks for a missing preset.
                if (typeIndex < 0 || typeIndex >= typeCount || !soByIndex.ContainsKey(typeIndex)) continue;
                weightsBuilder[typeIndex] = math.max(presetWeight.weight, 0f);
            }
        }

        root.minMinutesBetweenChanges = math.max(math.min(librarySO.minutesBetweenChanges.x, librarySO.minutesBetweenChanges.y), 0.05f);
        root.maxMinutesBetweenChanges = math.max(math.max(librarySO.minutesBetweenChanges.x, librarySO.minutesBetweenChanges.y), root.minMinutesBetweenChanges);
        root.blendSeconds = math.max(librarySO.blendSeconds, 0f);
        root.secondsToSoakInFullRain = math.max(librarySO.secondsToSoakInFullRain, 0.01f);
        root.secondsToDryOut = math.max(librarySO.secondsToDryOut, 0.01f);
        root.strikeRollRadiusMetres = math.max(librarySO.strikeRollRadiusMetres, 0f);
        root.rodCatchRadiusMetres = math.max(librarySO.rodCatchRadiusMetres, 0f);
        root.rodCatchChance01 = math.saturate(librarySO.rodCatchChance01);
        root.electricityPerRodStrike = math.max(librarySO.electricityPerRodStrike, 0);
        root.lightningRodScrapCost = math.max(librarySO.lightningRodScrapCost, 0);
        root.strikeDamageRadiusMetres = math.max(librarySO.strikeDamageRadiusMetres, 0f);
        root.strikeDamage = math.max(librarySO.strikeDamage, 0);
        root.strikeStunSeconds = math.max(librarySO.strikeStunSeconds, 0f);
        root.strikeRagdollForce = math.max(librarySO.strikeRagdollForce, 0f);
        root.strikeLaunchForceY = math.max(librarySO.strikeLaunchForceY, 0f);
        root.strikeLaunchForceX = math.max(librarySO.strikeLaunchForceX, 0f);
        root.corpseRiseChance01 = math.saturate(librarySO.corpseRiseChance01);

        BlobAssetReference<WeatherLibraryBlob> blobRef =
            builder.CreateBlobAssetReference<WeatherLibraryBlob>(Allocator.Persistent);

        foreach (RefRW<WeatherLibrary> holder in SystemAPI.Query<RefRW<WeatherLibrary>>())
        {
            if (holder.ValueRO.library.IsCreated)
                holder.ValueRW.library.Dispose();

            holder.ValueRW.library = blobRef;
        }
    }

    public void OnDestroy(ref SystemState state)
    {
        foreach (RefRW<WeatherLibrary> holder in SystemAPI.Query<RefRW<WeatherLibrary>>())
        {
            if (holder.ValueRO.library.IsCreated)
                holder.ValueRW.library.Dispose();
        }
    }
}
