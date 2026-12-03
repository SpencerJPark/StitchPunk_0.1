using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

public class WeatherAuthoring : MonoBehaviour
{
    public WeatherLibrarySO library;
    public WeatherPresetType startingPreset = WeatherPresetType.Calm;

    [BakingVersion("stitchpunk", 1)]
    public class Baker : Baker<WeatherAuthoring>
    {
        public override void Bake(WeatherAuthoring authoring)
        {
            WeatherState startingState = new WeatherState
            {
                windDirection = new float2(1f, 0f),
                windStrength = 0.3f,
                gustiness = 0.5f,
                cloudCover = 1f,
                cloudSpeed = 1f,
            };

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

                        float windRadians = math.radians(preset.windDirectionDegrees);
                        startingState = new WeatherState
                        {
                            windDirection = new float2(math.cos(windRadians), math.sin(windRadians)),
                            windStrength = preset.windStrength,
                            gustiness = preset.gustiness,
                            cloudCover = preset.cloudCover,
                            cloudSpeed = preset.cloudSpeed,
                        };
                        break;
                    }
                }
            }

            Entity entity = GetEntity(TransformUsageFlags.None);
            AddComponent(entity, new WeatherLibraryReference { library = authoring.library });
            AddComponent(entity, new WeatherLibrary());
            AddComponent(entity, new WeatherBlend());
            AddComponent(entity, startingState);
        }
    }
}
