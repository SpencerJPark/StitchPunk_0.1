using System;
using Unity.Collections;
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
    private static readonly int TerrainFocusPositionId = Shader.PropertyToID("_TerrainFocusPosition");
    private static readonly int WindNoisePropertyId = Shader.PropertyToID("_StitchWindNoise");
    private const string DebugToggleName = "Atmosphere";
    private const float WeatherEasePerSecond = 0.4f;
    private const float RainBoxMetresAtGround = 70f;
    private const float RainBoxMetresZoomedOut = 900f;
    private const float BoltReferenceCameraHeightMetres = 80f;
    private const float RainFallMetresPerSecond = 45f;
    private const float RainLifetimeSeconds = 0.7f;
    private const float RainMaximumPerSecond = 9000f;
    private const float RainParticlesPerSecondAtFullRain = 6500f;
    private const float RainWindMetresPerSecond = 12f;
    private const float DebugForcedBlendSeconds = 5f;
    // Same fallback as StitchSteppedTime in StitchWeather.hlsl when no WeatherShaderBridge pushes _StitchWindNoise.
    private const float FallbackWindFramesPerSecond = 3f;
    private const int MaximumPendingThunderClaps = 4;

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

    [Header("Lightning bolt")]
    [Tooltip("Strike distance from the focus when the camera is 80 m up; scales with camera height so strikes land in view at every zoom.")]
    public float lightningStrikeRadiusMetres = 50f;
    [Tooltip("Lowest cloud height; the bolt starts at least as high as the camera so its top leaves the top of the screen.")]
    public float lightningCloudHeightMetres = 80f;
    [Tooltip("Core width at the ground when the camera is 80 m above the strike; scales with camera height so the line keeps its screen width at every zoom. Narrows to 0.7 of this at the cloud.")]
    public float lightningCoreWidthMetres = 0.2f;
    [Tooltip("The bolt stays drawn for this many of the wind's stepped frames (random between x and y, inclusive).")]
    public Vector2Int lightningHoldSteppedFrames = new Vector2Int(2, 3);

    [Header("Weather audio (optional: with no asset nothing plays)")]
    public WeatherAudioSO weatherAudio;
    public float thunderFullVolumeWithinMetres = 40f;
    public float thunderSilentBeyondMetres = 1200f;

    [Header("Debug override")]
    public bool useManualTimeOfDay;
    [Range(0f, 1f)] public float manualTimeOfDay01 = 0.7f;

    private WeatherLook blendedLook;
    private float secondsUntilLightning;
    private float secondsUntilSecondFlash = -1f;
    private float secondsUntilWeatherChange;
    private ParticleSystem rain;
    private float lastRainSteppedTimeSeconds = -1f;
    private LightningBoltRenderer lightningBolt;
    private AudioSource thunderSource;
    private AudioSource rainLoopSource;
    private AudioSource windLoopSource;
    private readonly float[] pendingThunderSecondsLeft = new float[MaximumPendingThunderClaps];
    private readonly float[] pendingThunderVolumes = new float[MaximumPendingThunderClaps];
    private readonly AudioClip[] pendingThunderClips = new AudioClip[MaximumPendingThunderClaps];
    private Camera cachedCamera;
    private World cachedWorld;
    private EntityQuery clockQuery;
    private EntityQuery weatherStateQuery;
    private EntityQuery weatherScheduleQuery;
    private EntityQuery lightningStrikeQuery;
    private int lastShownLightningStrikeSequence = -1;

    private void Awake()
    {
        DebugMenuVisibility.RegisterToggle(DebugToggleName);
        blendedLook = LookFor(weather);
        secondsUntilWeatherChange = RollWeatherChangeSeconds();
        CreateRain();
        CreateLightningBolt();
        for (int clapIndex = 0; clapIndex < MaximumPendingThunderClaps; clapIndex++)
        {
            pendingThunderSecondsLeft[clapIndex] = -1f;
        }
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
        float ambienceRain01;
        float ambienceWindStrength;
        if (TryReadWeatherState(out WeatherState weatherState))
        {
            ambienceRain01 = weatherState.rain01;
            ambienceWindStrength = weatherState.windStrength;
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
            ambienceRain01 = Mathf.Clamp01(blendedLook.rainParticlesPerSecond / RainParticlesPerSecondAtFullRain);
            ambienceWindStrength = 0f;
        }

        TickLightning(targetLook);
        TickPendingThunder();
        TickAmbienceLoops(ambienceRain01, ambienceWindStrength);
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
            lightningStrikeQuery = defaultWorld.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<LightningStrike>());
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
        bool strikesComeFromEcs = EnsureWorldQueries() && !weatherStateQuery.IsEmptyIgnoreFilter;
        if (lightingBridge == null || (!strikesComeFromEcs && targetLook.lightningMaxSeconds <= 0f))
        {
            secondsUntilSecondFlash = -1f;
            return;
        }
        float delta = Time.unscaledDeltaTime;
        if (strikesComeFromEcs)
        {
            ShowNewEcsLightningStrikes();
        }
        else
        {
            secondsUntilLightning -= delta;
            if (secondsUntilLightning <= 0f)
            {
                FlashAndStrike(PickFallbackStrikePoint());
                secondsUntilLightning = UnityEngine.Random.Range(targetLook.lightningMinSeconds, targetLook.lightningMaxSeconds);
            }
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

    private void ShowNewEcsLightningStrikes()
    {
        NativeArray<LightningStrike> strikes = lightningStrikeQuery.ToComponentDataArray<LightningStrike>(Allocator.Temp);
        for (int strikeIndex = 0; strikeIndex < strikes.Length; strikeIndex++)
        {
            LightningStrike strike = strikes[strikeIndex];
            // A strike entity outlives its frame, so Update can see it twice; the sequence stops a repeated flash.
            if (strike.strikeSequence == lastShownLightningStrikeSequence)
            {
                continue;
            }
            FlashAndStrike(new Vector3(strike.position.x, strike.position.y, strike.position.z));
            lastShownLightningStrikeSequence = strike.strikeSequence;
        }
        strikes.Dispose();
    }

    private void FlashAndStrike(Vector3 strikePoint)
    {
        lightingBridge.TriggerLightning(UnityEngine.Random.Range(1.1f, 1.7f), 0.25f);
        StrikeBoltAndQueueThunder(strikePoint);
        secondsUntilSecondFlash = UnityEngine.Random.Range(0.12f, 0.25f);
    }

    private Vector3 PickFallbackStrikePoint()
    {
        Vector3 focusPosition = ReadFocusPosition();
        float cameraScale = ReadCameraHeightAboveFocus(focusPosition) / BoltReferenceCameraHeightMetres;
        return LightningStrikeMath.StrikePointAroundFocus(focusPosition, lightningStrikeRadiusMetres * cameraScale,
            UnityEngine.Random.value, UnityEngine.Random.value);
    }

    private float ReadCameraHeightAboveFocus(Vector3 focusPosition)
    {
        if (cachedCamera == null)
        {
            cachedCamera = Camera.main;
        }
        return cachedCamera != null
            ? Mathf.Max(1f, cachedCamera.transform.position.y - focusPosition.y)
            : BoltReferenceCameraHeightMetres * RainZoomScale();
    }

    private void CreateLightningBolt()
    {
        GameObject boltObject = new GameObject("LightningBolt");
        boltObject.transform.SetParent(transform, false);
        lightningBolt = boltObject.AddComponent<LightningBoltRenderer>();
    }

    // Called on the first flash of each strike so the drawn bolt and the flash always coincide.
    private void StrikeBoltAndQueueThunder(Vector3 strikePoint)
    {
        // Sized from the camera, not the rain box: the rain-box scale put strikes ~270 m out and the cloud ~4x above the camera at
        // mid zoom, so bolts landed off-screen or showed as a few perspective-stretched segments.
        Vector3 focusPosition = ReadFocusPosition();
        float cameraHeightAboveFocus = ReadCameraHeightAboveFocus(focusPosition);
        float cameraScale = cameraHeightAboveFocus / BoltReferenceCameraHeightMetres;

        if (lightningBolt != null)
        {
            int holdFrames = UnityEngine.Random.Range(lightningHoldSteppedFrames.x, lightningHoldSteppedFrames.y + 1);
            float holdSeconds = Mathf.Max(1, holdFrames) / ReadWindFramesPerSecond();
            float cloudHeightMetres = Mathf.Max(lightningCloudHeightMetres, cameraHeightAboveFocus);
            lightningBolt.Strike(strikePoint, cloudHeightMetres, lightningCoreWidthMetres * cameraScale, holdSeconds);
        }
        QueueThunder(Vector3.Distance(focusPosition, strikePoint));
    }

    // Heard from the view focus, not the camera: the camera's height is a zoom artefact and would delay even an overhead strike.
    private void QueueThunder(float distanceMetres)
    {
        if (weatherAudio == null)
        {
            return;
        }
        AudioClip thunderClip = weatherAudio.ThunderClipForDistance(distanceMetres);
        float distanceVolume01 = LightningStrikeMath.ThunderVolume01(distanceMetres, thunderFullVolumeWithinMetres, thunderSilentBeyondMetres);
        if (thunderClip == null || distanceVolume01 <= 0f)
        {
            return;
        }
        float volume01 = Mathf.Lerp(weatherAudio.thunderVolumeRange.x, weatherAudio.thunderVolumeRange.y, distanceVolume01);
        for (int clapIndex = 0; clapIndex < MaximumPendingThunderClaps; clapIndex++)
        {
            if (pendingThunderSecondsLeft[clapIndex] < 0f)
            {
                pendingThunderSecondsLeft[clapIndex] = LightningStrikeMath.ThunderDelaySeconds(distanceMetres);
                pendingThunderVolumes[clapIndex] = volume01;
                pendingThunderClips[clapIndex] = thunderClip;
                return;
            }
        }
    }

    private void TickPendingThunder()
    {
        float delta = Time.unscaledDeltaTime;
        for (int clapIndex = 0; clapIndex < MaximumPendingThunderClaps; clapIndex++)
        {
            if (pendingThunderSecondsLeft[clapIndex] < 0f)
            {
                continue;
            }
            pendingThunderSecondsLeft[clapIndex] -= delta;
            if (pendingThunderSecondsLeft[clapIndex] < 0f && pendingThunderClips[clapIndex] != null)
            {
                EnsureThunderSource().PlayOneShot(pendingThunderClips[clapIndex], pendingThunderVolumes[clapIndex]);
                pendingThunderClips[clapIndex] = null;
            }
        }
    }

    private AudioSource EnsureThunderSource()
    {
        if (thunderSource == null)
        {
            GameObject thunderObject = new GameObject("Thunder");
            thunderObject.transform.SetParent(transform, false);
            thunderSource = thunderObject.AddComponent<AudioSource>();
            thunderSource.playOnAwake = false;
            thunderSource.spatialBlend = 0f;
        }
        return thunderSource;
    }

    // Loops are made on first need and fade to silence (then stop) when the asset or its clip goes away.
    private void TickAmbienceLoops(float rain01, float windStrength)
    {
        float smoothingSeconds = weatherAudio != null ? Mathf.Max(0.01f, weatherAudio.loopVolumeSmoothingSeconds) : 0.5f;
        float easeFraction = 1f - Mathf.Exp(-Time.unscaledDeltaTime * 3f / smoothingSeconds);

        AudioClip rainClip = weatherAudio != null ? weatherAudio.rainLoopClip : null;
        float rainTargetVolume = rainClip != null
            ? Mathf.Lerp(weatherAudio.rainVolumeRange.x, weatherAudio.rainVolumeRange.y, Mathf.Clamp01(rain01))
            : 0f;
        TickLoop(ref rainLoopSource, "RainLoop", rainClip, rainTargetVolume, easeFraction);

        AudioClip windClip = weatherAudio != null ? weatherAudio.windLoopClip : null;
        float windTargetVolume = windClip != null
            ? Mathf.Lerp(weatherAudio.windVolumeRange.x, weatherAudio.windVolumeRange.y,
                Mathf.Clamp01(windStrength / Mathf.Max(0.01f, weatherAudio.windStrengthForFullVolume)))
            : 0f;
        TickLoop(ref windLoopSource, "WindLoop", windClip, windTargetVolume, easeFraction);
    }

    private void TickLoop(ref AudioSource loopSource, string objectName, AudioClip clip, float targetVolume, float easeFraction)
    {
        if (loopSource == null)
        {
            if (clip == null || targetVolume <= 0f)
            {
                return;
            }
            GameObject loopObject = new GameObject(objectName);
            loopObject.transform.SetParent(transform, false);
            loopSource = loopObject.AddComponent<AudioSource>();
            loopSource.playOnAwake = false;
            loopSource.loop = true;
            loopSource.spatialBlend = 0f;
            loopSource.volume = 0f;
        }

        if (clip != null && loopSource.clip != clip)
        {
            loopSource.clip = clip;
            loopSource.Play();
        }
        loopSource.volume = Mathf.Lerp(loopSource.volume, targetVolume, easeFraction);
        if (clip == null && loopSource.volume < 0.001f && loopSource.isPlaying)
        {
            loopSource.Stop();
            loopSource.clip = null;
        }
        else if (clip != null && !loopSource.isPlaying)
        {
            loopSource.Play();
        }
    }

    private static float ReadWindFramesPerSecond()
    {
        float framesPerSecond = Shader.GetGlobalVector(WindNoisePropertyId).z;
        return framesPerSecond > 0f ? framesPerSecond : FallbackWindFramesPerSecond;
    }

    private static float RainZoomScale()
    {
        return Mathf.Lerp(RainBoxMetresAtGround, RainBoxMetresZoomedOut, StrategicZoomState.Mix01) / RainBoxMetresAtGround;
    }

    private Vector3 ReadFocusPosition()
    {
        Vector4 focus = Shader.GetGlobalVector(TerrainFocusPositionId);
        return focus.sqrMagnitude > 0f ? new Vector3(focus.x, focus.y, focus.z) : transform.position;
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
        float scale = RainZoomScale();
        float boxMetres = RainBoxMetresAtGround * scale;
        float rate = Mathf.Min(blendedLook.rainParticlesPerSecond * Mathf.Sqrt(scale), RainMaximumPerSecond);

        Vector3 focusPosition = ReadFocusPosition();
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
        // A zero rate replaces StopEmitting: the drops already falling finish on the stepped clock.
        bool raining = rate > 1f;
        emission.rateOverTime = raining ? rate : 0f;
        StepRainOnWindFrames(raining);
    }

    // The grass moves on the wind's stepped frames (_StitchWindNoise.z); the rain advances on the same clock instead of every frame.
    // Simulate pauses the system, so it never also updates on its own between steps.
    private void StepRainOnWindFrames(bool raining)
    {
        float framesPerSecond = ReadWindFramesPerSecond();
        float steppedTimeSeconds = Mathf.Floor(Time.time * framesPerSecond) / framesPerSecond;
        float stepSeconds = steppedTimeSeconds - lastRainSteppedTimeSeconds;
        bool firstStepOrClockWentBack = lastRainSteppedTimeSeconds < 0f || stepSeconds < 0f;
        if (!firstStepOrClockWentBack && stepSeconds <= 0f)
        {
            return;
        }
        lastRainSteppedTimeSeconds = steppedTimeSeconds;
        if (firstStepOrClockWentBack || (!raining && rain.particleCount == 0))
        {
            return;
        }
        // CreateRain leaves the system stopped; Play right before Simulate (same call, so no smooth frame slips in) starts emission once.
        if (raining && !rain.isEmitting)
        {
            rain.Play(true);
        }
        // After a hitch nothing older than one lifetime would still be alive, so a longer step only costs time.
        rain.Simulate(Mathf.Min(stepSeconds, RainLifetimeSeconds), true, false, false);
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
