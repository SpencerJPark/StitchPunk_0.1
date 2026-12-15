using System;
using Unity.Entities;
using UnityEngine;

public enum WeatherKind
{
    Clear,
    Cloudy,
    Storm,
}

// Time of day (from the shared WorldClock) and weather (from the ECS WeatherState when one exists, else the fields below) drive the camera background, ground exposure, lightning and rain.
// It does not touch the sun Light or RenderSettings ambient: lighting is authored in the scene.
public class WorldAtmosphereDriver : MonoBehaviour
{
    [Serializable]
    public struct WeatherLook
    {
        public float ambientScale;
        [Range(0f, 1f)] public float saturation;
        public float rainParticlesPerSecond;
        public float lightningMinSeconds;
        public float lightningMaxSeconds;
    }

    private static readonly int GroundExposureBoostId = Shader.PropertyToID("_TerrainGroundExposureBoost");
    private const string DebugToggleName = "Atmosphere";
    private const float WeatherEasePerSecond = 0.4f;
    private const float RainBoxMetresAtGround = 70f;
    private const float RainBoxMetresZoomedOut = 900f;
    private const float RainFallMetresPerSecond = 45f;
    private const float RainLifetimeSeconds = 0.7f;
    private const float RainMaximumPerSecond = 9000f;
    private const float RainParticlesPerSecondAtFullRain = 6500f;
    private const float RainWindMetresPerSecond = 12f;
    private const float DebugForcedBlendSeconds = 5f;

    [SerializeField] private TerrainLightingBridge lightingBridge;
    [SerializeField] private Material rainMaterial;

    [Header("Time of day (0 = midnight)")]
    public Gradient backgroundColour = BuildBackgroundColour();
    [Tooltip("Ground-only brightness: the painted ground albedo is dark, so it is lifted without blowing out units and props.")]
    public float groundExposureBoost = 0.7f;

    // These weather fields are only used when the scene bakes no WeatherAuthoring (no WeatherState singleton).
    [Header("Weather")]
    public WeatherKind weather = WeatherKind.Clear;
    public WeatherLook clearLook = new WeatherLook { ambientScale = 1f, saturation = 1f };
    public WeatherLook cloudyLook = new WeatherLook { ambientScale = 1.15f, saturation = 0.75f };
    public WeatherLook stormLook = new WeatherLook
    {
        ambientScale = 0.7f, saturation = 0.55f,
        rainParticlesPerSecond = 6500f, lightningMinSeconds = 4f, lightningMaxSeconds = 11f,
    };
    public bool autoWeather = true;
    public Vector2 autoWeatherMinutesRange = new Vector2(5f, 12f);

    [Header("Debug override")]
    public bool useManualTimeOfDay;
    [Range(0f, 1f)] public float manualTimeOfDay01 = 0.7f;

    private WeatherLook blendedLook;
    private float secondsUntilLightning;
    private float secondsUntilSecondFlash = -1f;
    private float secondsUntilWeatherChange;
    private ParticleSystem rain;
    private Camera cachedCamera;
    private World cachedWorld;
    private EntityQuery clockQuery;
    private EntityQuery weatherStateQuery;
    private EntityQuery weatherScheduleQuery;

    private void Awake()
    {
        DebugMenuVisibility.RegisterToggle(DebugToggleName);
        blendedLook = LookFor(weather);
        secondsUntilWeatherChange = RollWeatherChangeSeconds();
        CreateRain();
    }

    private void OnDisable()
    {
        Shader.SetGlobalFloat(GroundExposureBoostId, 0f);
    }

    private void Update()
    {
        DebugMenuVisibility.PollToggleAction();
        WeatherLook targetLook;
        Vector3 rainWindVelocityAtGround;
        if (TryReadWeatherState(out WeatherState weatherState))
        {
            targetLook = LookFromWeatherState(weatherState);
            // WeatherBlendSystem already blends the state, so no second ease here.
            blendedLook = targetLook;
            rainWindVelocityAtGround = new Vector3(weatherState.windDirection.x, 0f, weatherState.windDirection.y) * (weatherState.windStrength * RainWindMetresPerSecond);
        }
        else
        {
            targetLook = LookFor(weather);
            blendedLook = Lerp(blendedLook, targetLook, 1f - Mathf.Exp(-WeatherEasePerSecond * Time.unscaledDeltaTime * 4f));
            TickAutoWeather();
            rainWindVelocityAtGround = Vector3.zero;
        }

        TickLightning(targetLook);
        ApplyLighting(ReadTimeOfDay01());
        UpdateRain(rainWindVelocityAtGround);
    }

    public void SetWeather(WeatherKind kind)
    {
        weather = kind;
        secondsUntilLightning = 0.5f;
    }

    private WeatherLook LookFor(WeatherKind kind)
    {
        return kind == WeatherKind.Storm ? stormLook : kind == WeatherKind.Cloudy ? cloudyLook : clearLook;
    }

    private static WeatherLook Lerp(WeatherLook from, WeatherLook to, float amount)
    {
        return new WeatherLook
        {
            ambientScale = Mathf.Lerp(from.ambientScale, to.ambientScale, amount),
            saturation = Mathf.Lerp(from.saturation, to.saturation, amount),
            rainParticlesPerSecond = Mathf.Lerp(from.rainParticlesPerSecond, to.rainParticlesPerSecond, amount),
            lightningMinSeconds = to.lightningMinSeconds,
            lightningMaxSeconds = to.lightningMaxSeconds,
        };
    }

    private float ReadTimeOfDay01()
    {
        if (useManualTimeOfDay)
        {
            return manualTimeOfDay01;
        }
        if (!EnsureWorldQueries())
        {
            return manualTimeOfDay01;
        }
        return clockQuery.TryGetSingleton(out WorldClock clock) ? clock.timeOfDay01 : manualTimeOfDay01;
    }

    private bool EnsureWorldQueries()
    {
        World defaultWorld = World.DefaultGameObjectInjectionWorld;
        if (defaultWorld == null || !defaultWorld.IsCreated)
        {
            return false;
        }
        if (cachedWorld != defaultWorld)
        {
            cachedWorld = defaultWorld;
            clockQuery = defaultWorld.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<WorldClock>());
            weatherStateQuery = defaultWorld.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<WeatherState>());
            weatherScheduleQuery = defaultWorld.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<WeatherSchedule>());
        }
        return true;
    }

    private bool TryReadWeatherState(out WeatherState weatherState)
    {
        weatherState = default;
        if (!EnsureWorldQueries() || weatherStateQuery.IsEmptyIgnoreFilter)
        {
            return false;
        }
        weatherState = weatherStateQuery.GetSingleton<WeatherState>();
        return true;
    }

    private static WeatherLook LookFromWeatherState(WeatherState weatherState)
    {
        return new WeatherLook
        {
            ambientScale = weatherState.ambientScale,
            saturation = weatherState.saturation,
            rainParticlesPerSecond = weatherState.rain01 * RainParticlesPerSecondAtFullRain,
            lightningMinSeconds = weatherState.lightningMinSeconds,
            lightningMaxSeconds = weatherState.lightningMaxSeconds,
        };
    }

    private void ApplyLighting(float timeOfDay01)
    {
        Shader.SetGlobalFloat(GroundExposureBoostId, groundExposureBoost);
        float saturation = blendedLook.saturation;

        if (cachedCamera == null)
        {
            cachedCamera = Camera.main;
        }
        bool clearsToBackgroundColour = cachedCamera != null && (cachedCamera.clearFlags == CameraClearFlags.SolidColor
            || (cachedCamera.clearFlags == CameraClearFlags.Skybox && RenderSettings.skybox == null));
        if (clearsToBackgroundColour)
        {
            cachedCamera.backgroundColor = Desaturate(backgroundColour.Evaluate(timeOfDay01), saturation) * blendedLook.ambientScale;
        }
    }

    private static Color Desaturate(Color colour, float saturation)
    {
        float grey = colour.grayscale;
        return new Color(Mathf.Lerp(grey, colour.r, saturation), Mathf.Lerp(grey, colour.g, saturation), Mathf.Lerp(grey, colour.b, saturation), 1f);
    }

    private void TickAutoWeather()
    {
        if (!autoWeather)
        {
            return;
        }
        secondsUntilWeatherChange -= Time.unscaledDeltaTime;
        if (secondsUntilWeatherChange > 0f)
        {
            return;
        }
        secondsUntilWeatherChange = RollWeatherChangeSeconds();
        float roll = UnityEngine.Random.value;
        SetWeather(roll < 0.55f ? WeatherKind.Clear : roll < 0.85f ? WeatherKind.Cloudy : WeatherKind.Storm);
    }

    private float RollWeatherChangeSeconds()
    {
        return UnityEngine.Random.Range(autoWeatherMinutesRange.x, autoWeatherMinutesRange.y) * 60f;
    }

    private void TickLightning(WeatherLook targetLook)
    {
        if (lightingBridge == null || targetLook.lightningMaxSeconds <= 0f)
        {
            secondsUntilSecondFlash = -1f;
            return;
        }
        float delta = Time.unscaledDeltaTime;
        secondsUntilLightning -= delta;
        if (secondsUntilLightning <= 0f)
        {
            lightingBridge.TriggerLightning(UnityEngine.Random.Range(1.1f, 1.7f), 0.25f);
            secondsUntilSecondFlash = UnityEngine.Random.Range(0.12f, 0.25f);
            secondsUntilLightning = UnityEngine.Random.Range(targetLook.lightningMinSeconds, targetLook.lightningMaxSeconds);
        }
        if (secondsUntilSecondFlash >= 0f)
        {
            secondsUntilSecondFlash -= delta;
            if (secondsUntilSecondFlash < 0f)
            {
                lightingBridge.TriggerLightning(UnityEngine.Random.Range(0.6f, 1.1f), 0.2f);
            }
        }
    }

    private void CreateRain()
    {
        if (rainMaterial == null)
        {
            return;
        }
        GameObject rainObject = new GameObject("Rain");
        rainObject.transform.SetParent(transform, false);
        rain = rainObject.AddComponent<ParticleSystem>();
        rain.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        ParticleSystem.MainModule main = rain.main;
        main.loop = true;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = RainLifetimeSeconds;
        main.startSpeed = 0f;
        main.maxParticles = 12000;

        ParticleSystem.ShapeModule shape = rain.shape;
        shape.shapeType = ParticleSystemShapeType.Box;

        ParticleSystem.VelocityOverLifetimeModule velocity = rain.velocityOverLifetime;
        velocity.enabled = true;
        velocity.space = ParticleSystemSimulationSpace.World;

        ParticleSystemRenderer particleRenderer = rain.GetComponent<ParticleSystemRenderer>();
        particleRenderer.renderMode = ParticleSystemRenderMode.Stretch;
        particleRenderer.lengthScale = 3f;
        particleRenderer.velocityScale = 0.01f;
        particleRenderer.sharedMaterial = rainMaterial;
        particleRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        particleRenderer.receiveShadows = false;
    }

    private void UpdateRain(Vector3 windVelocityAtGround)
    {
        if (rain == null)
        {
            return;
        }
        float zoom = StrategicZoomState.Mix01;
        float boxMetres = Mathf.Lerp(RainBoxMetresAtGround, RainBoxMetresZoomedOut, zoom);
        float scale = boxMetres / RainBoxMetresAtGround;
        float rate = Mathf.Min(blendedLook.rainParticlesPerSecond * Mathf.Sqrt(scale), RainMaximumPerSecond);

        Vector4 focus = Shader.GetGlobalVector("_TerrainFocusPosition");
        Vector3 focusPosition = focus.sqrMagnitude > 0f ? new Vector3(focus.x, focus.y, focus.z) : transform.position;
        float fallMetres = RainFallMetresPerSecond * scale * 0.5f;
        Vector3 horizontalVelocity = windVelocityAtGround * scale;
        // Start the drops upwind so the slanted streaks land centred on the focus.
        rain.transform.position = focusPosition + Vector3.up * (fallMetres * RainLifetimeSeconds) - horizontalVelocity * RainLifetimeSeconds;

        ParticleSystem.ShapeModule shape = rain.shape;
        shape.scale = new Vector3(boxMetres, 0.1f, boxMetres);
        ParticleSystem.VelocityOverLifetimeModule velocity = rain.velocityOverLifetime;
        velocity.x = horizontalVelocity.x;
        velocity.y = -fallMetres;
        velocity.z = horizontalVelocity.z;
        ParticleSystem.MainModule main = rain.main;
        main.startSize = Mathf.Lerp(0.03f, 0.16f, zoom);
        ParticleSystem.EmissionModule emission = rain.emission;
        emission.rateOverTime = rate;

        if (rate > 1f && !rain.isPlaying)
        {
            rain.Play();
        }
        else if (rate <= 1f && rain.isPlaying)
        {
            rain.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }
    }

    private void OnGUI()
    {
        if (!DebugMenuVisibility.IsToggleOn(DebugToggleName))
        {
            return;
        }
        GUILayout.BeginArea(new Rect(10f, 730f, 420f, 170f), GUI.skin.box);
        GUILayout.Label("Atmosphere (debug)");
        if (TryReadWeatherState(out _))
        {
            DrawEcsWeatherControls();
        }
        else
        {
            GUILayout.BeginHorizontal();
            foreach (WeatherKind kind in (WeatherKind[])Enum.GetValues(typeof(WeatherKind)))
            {
                if (GUILayout.Button(kind.ToString()))
                {
                    autoWeather = false;
                    SetWeather(kind);
                }
            }
            GUILayout.EndHorizontal();
            autoWeather = GUILayout.Toggle(autoWeather, "Auto weather");
        }
        useManualTimeOfDay = GUILayout.Toggle(useManualTimeOfDay, "Manual time of day");
        manualTimeOfDay01 = GUILayout.HorizontalSlider(manualTimeOfDay01, 0f, 1f);
        GUILayout.EndArea();
    }

    private void DrawEcsWeatherControls()
    {
        if (weatherScheduleQuery.IsEmptyIgnoreFilter)
        {
            GUILayout.Label("Weather: ECS");
        }
        else
        {
            WeatherSchedule schedule = weatherScheduleQuery.GetSingleton<WeatherSchedule>();
            GUILayout.Label("Weather: " + schedule.currentPreset + "  next change in " + Mathf.CeilToInt(schedule.secondsUntilNextChange) + " s (game time)");
        }
        GUILayout.BeginHorizontal();
        foreach (WeatherPresetType presetType in (WeatherPresetType[])Enum.GetValues(typeof(WeatherPresetType)))
        {
            if (GUILayout.Button(presetType.ToString()))
            {
                EntityManager entityManager = cachedWorld.EntityManager;
                Entity requestEntity = entityManager.CreateEntity(typeof(WeatherChangeRequest));
                entityManager.SetComponentData(requestEntity, new WeatherChangeRequest { preset = presetType, blendSeconds = DebugForcedBlendSeconds });
            }
        }
        GUILayout.EndHorizontal();
    }

    private static Gradient BuildBackgroundColour()
    {
        return BuildGradient(
            (0.00f, new Color(0.05f, 0.08f, 0.20f)),
            (0.22f, new Color(0.05f, 0.08f, 0.20f)),
            (0.27f, new Color(0.62f, 0.50f, 0.44f)),
            (0.50f, new Color(0.60f, 0.70f, 0.60f)),
            (0.68f, new Color(0.66f, 0.68f, 0.52f)),
            (0.75f, new Color(0.70f, 0.50f, 0.38f)),
            (0.80f, new Color(0.30f, 0.26f, 0.36f)),
            (0.85f, new Color(0.05f, 0.08f, 0.20f)));
    }

    private static Gradient BuildGradient(params (float time, Color colour)[] keys)
    {
        GradientColorKey[] colourKeys = new GradientColorKey[keys.Length];
        for (int index = 0; index < keys.Length; index++)
        {
            colourKeys[index] = new GradientColorKey(keys[index].colour, keys[index].time);
        }
        Gradient gradient = new Gradient();
        gradient.SetKeys(colourKeys, new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
        return gradient;
    }
}
