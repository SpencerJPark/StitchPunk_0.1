using Unity.Entities;
using UnityEngine;

public class WeatherAuthoring : MonoBehaviour
{
    public WeatherLibrarySO library;
    public WeatherPresetType startingPreset = WeatherPresetType.Calm;

    [BakingVersion("stitchpunk", 2)]
    public class Baker : Baker<WeatherAuthoring>
    {
        public override void Bake(WeatherAuthoring authoring)
        {
            WeatherPresetBlob startingPreset = WeatherPresetSO.DefaultBlob();

            if (authoring.library != null)
            {
                DependsOn(authoring.library);
                if (authoring.library.presets != null)
                {
                    foreach (WeatherPresetSO preset in authoring.library.presets)
                    {
                        if (preset == null) continue;
                        DependsOn(preset);
                        if (preset.type != authoring.startingPreset) continue;
                        startingPreset = preset.ToBlob();
                        break;
                    }
                }
            }

            WeatherState startingState = new WeatherState
            {
                windDirection = startingPreset.windDirection,
                windStrength = startingPreset.windStrength,
                gustiness = startingPreset.gustiness,
                cloudCover = startingPreset.cloudCover,
                cloudSpeed = startingPreset.cloudSpeed,
                rain01 = startingPreset.rain01,
                lightningMinSeconds = startingPreset.lightningMinSeconds,
                lightningMaxSeconds = startingPreset.lightningMaxSeconds,
                ambientScale = startingPreset.ambientScale,
                saturation = startingPreset.saturation,
                wetness01 = 0f,
            };

            Entity entity = GetEntity(TransformUsageFlags.None);
            AddComponent(entity, new WeatherLibraryReference { library = authoring.library });
            AddComponent(entity, new WeatherLibrary());
            AddComponent(entity, new WeatherBlend());
            AddComponent(entity, startingState);
            AddComponent(entity, new WeatherSchedule
            {
                currentPreset = authoring.startingPreset,
                lastSeenTotalWorldSeconds = -1d,
            });
        }
    }
}
