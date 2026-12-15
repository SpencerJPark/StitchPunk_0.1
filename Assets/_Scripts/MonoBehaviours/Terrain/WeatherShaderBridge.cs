using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

[ExecuteAlways]
// Runs before TerrainGradeApplier (order 100) so the cloud scale static is fresh when it pushes.
[DefaultExecutionOrder(-50)]
public class WeatherShaderBridge : MonoBehaviour
{
    static readonly int WindPropertyId = Shader.PropertyToID("_StitchWind");
    static readonly int WindNoisePropertyId = Shader.PropertyToID("_StitchWindNoise");
    static readonly int WetnessPropertyId = Shader.PropertyToID("_StitchWetness");

    [Header("Wind noise (always from here)")]
    public float windNoiseMetresPerCell = 12f;
    public float windNoiseScrollMetresPerSecond = 3f;
    public float windFramesPerSecond = 3f;

    [Header("Wet ground (strength at full wetness; _StitchWetness yzw)")]
    [Range(0f, 1f)] public float wetGroundDarkening = 0.25f;
    [Range(0f, 1f)] public float wetRoadDarkening = 0.35f;
    [Range(0f, 1f)] public float wetDesaturation = 0.15f;

    [Header("Fallback when no WeatherState singleton exists")]
    public float defaultWindDirectionDegrees = 20f;
    [Range(0f, 1f)] public float defaultWindStrength = 0.35f;
    [Range(0f, 1f)] public float defaultGustiness = 0.5f;

    // Editor preview of wind (x = direction degrees, y = strength, z = gustiness); null = off.
    public static Vector3? EditorWindOverride;

    World queriedWorld;
    EntityQuery weatherStateQuery;

    void Update()
    {
        PushWeatherGlobals();
    }

    void LateUpdate()
    {
        PushWeatherGlobals();
    }

    void OnDisable()
    {
        Shader.SetGlobalVector(WindPropertyId, Vector4.zero);
        Shader.SetGlobalVector(WindNoisePropertyId, Vector4.zero);
        Shader.SetGlobalVector(WetnessPropertyId, Vector4.zero);
        TerrainGradeApplier.WeatherCloudScale = Vector2.one;
        queriedWorld = null;
    }

    void PushWeatherGlobals()
    {
        float2 windDirection;
        float windStrength;
        float gustiness;
        float2 cloudScale = new float2(1f, 1f);
        float wetness01 = 0f;

        if (TryReadWeatherState(out WeatherState weatherState))
        {
            wetness01 = weatherState.wetness01;
            windDirection = weatherState.windDirection;
            windStrength = weatherState.windStrength;
            gustiness = weatherState.gustiness;
            cloudScale = new float2(weatherState.cloudCover, weatherState.cloudSpeed);
        }
        else
        {
            float radians = math.radians(defaultWindDirectionDegrees);
            windDirection = new float2(math.cos(radians), math.sin(radians));
            windStrength = defaultWindStrength;
            gustiness = defaultGustiness;
        }

        if (EditorWindOverride.HasValue)
        {
            Vector3 windOverride = EditorWindOverride.Value;
            float overrideRadians = math.radians(windOverride.x);
            windDirection = new float2(math.cos(overrideRadians), math.sin(overrideRadians));
            windStrength = windOverride.y;
            gustiness = windOverride.z;
        }

        float directionLength = math.length(windDirection);
        float2 normalisedDirection = directionLength > 1e-5f ? windDirection / directionLength : new float2(1f, 0f);

        Shader.SetGlobalVector(WindPropertyId, new Vector4(normalisedDirection.x, normalisedDirection.y, windStrength, gustiness));
        Shader.SetGlobalVector(WindNoisePropertyId, new Vector4(windNoiseMetresPerCell, windNoiseScrollMetresPerSecond, windFramesPerSecond, 0f));
        Shader.SetGlobalVector(WetnessPropertyId, new Vector4(wetness01, wetGroundDarkening, wetRoadDarkening, wetDesaturation));
        TerrainGradeApplier.WeatherCloudScale = new Vector2(cloudScale.x, cloudScale.y);
    }

    bool TryReadWeatherState(out WeatherState weatherState)
    {
        weatherState = default;
        World world = World.DefaultGameObjectInjectionWorld;
        if (world == null || !world.IsCreated)
        {
            queriedWorld = null;
            return false;
        }
        if (world != queriedWorld)
        {
            weatherStateQuery = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<WeatherState>());
            queriedWorld = world;
        }
        if (weatherStateQuery.IsEmptyIgnoreFilter)
        {
            return false;
        }
        weatherState = weatherStateQuery.GetSingleton<WeatherState>();
        return true;
    }
}
