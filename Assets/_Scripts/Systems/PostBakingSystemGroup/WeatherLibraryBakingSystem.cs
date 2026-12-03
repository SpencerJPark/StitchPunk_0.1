using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

[BakingVersion("stitchpunk", 1)]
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

        for (int i = 0; i < typeCount; i++)
        {
            if (soByIndex.TryGetValue(i, out WeatherPresetSO so))
            {
                float radians = math.radians(so.windDirectionDegrees);
                presetsBuilder[i].windDirection = new float2(math.cos(radians), math.sin(radians));
                presetsBuilder[i].windStrength  = so.windStrength;
                presetsBuilder[i].gustiness     = so.gustiness;
                presetsBuilder[i].cloudCover    = so.cloudCover;
                presetsBuilder[i].cloudSpeed    = so.cloudSpeed;
            }
            else
            {
                presetsBuilder[i].windDirection = new float2(1f, 0f);
                presetsBuilder[i].windStrength  = 0.3f;
                presetsBuilder[i].gustiness     = 0.5f;
                presetsBuilder[i].cloudCover    = 1f;
                presetsBuilder[i].cloudSpeed    = 1f;
            }
        }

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
