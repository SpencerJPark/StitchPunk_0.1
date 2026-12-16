using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Audio;

// ECS decides, this plays: drives a pool of AudioSources from the ResolvedVoices the ECS mix produced.
// Loops are kept alive by stableVoiceKey and stopped when they drop out of the list.
public class AudioManager : PersistentSingleton<AudioManager>
{
    [Header("Mixer")]
    public AudioMixer mixer;
    public AudioMixerGroup sfxGroup;
    public AudioMixerGroup ambientGroup;
    public AudioMixerGroup musicGroup;

    [Header("Exposed mixer volume params (dB)")]
    public string masterParam  = "MasterVolume";
    public string musicParam   = "MusicVolume";
    public string sfxParam     = "SFXVolume";
    public string ambientParam = "AmbientVolume";

    [Header("Library + pool")]
    [Tooltip("Same SoundLibrarySO baked into the blob — used here for the managed AudioClip registry.")]
    public SoundLibrarySO soundLibrary;
    public int poolSize = 32;

    [Header("Listener / view")]
    [Tooltip("Minimum/fallback world radius around the camera ground point treated as 'on screen' " +
             "for WorldMood + visibility culling. The actual radius is computed each frame from the " +
             "camera's ground-projected frustum corners (so zoom + map cam adapt automatically); " +
             "this value is the floor, and the fallback when no corner ray hits the ground plane.")]
    public float cameraViewRadius = 25f;

    [Tooltip("Ceiling on the computed view radius — keeps near-horizontal frustum corner rays from " +
             "declaring the whole map 'on screen'.")]
    public float maxCameraViewRadius = 120f;

    [Header("Music stems")]
    public AudioClip exploreMusic;
    public AudioClip tensionMusic;
    public AudioClip combatMusic;
    public float musicCrossfadeSpeed = 1.5f;

    private readonly Dictionary<SoundType, AudioClip[]> _clipsByType = new Dictionary<SoundType, AudioClip[]>();
    private readonly List<AudioSource> _pool = new List<AudioSource>();
    private readonly Dictionary<int, AudioSource> _loopVoices = new Dictionary<int, AudioSource>();
    private readonly HashSet<int> _seenLoopKeys = new HashSet<int>();
    private readonly List<int> _staleLoopKeys = new List<int>();
    private int _oneShotCursor;

    private AudioSource _exploreSource;
    private AudioSource _tensionSource;
    private AudioSource _combatSource;

    private EntityManager _entityManager;
    private bool _worldReady;
    private EntityQuery _resolvedQuery;
    private EntityQuery _listenerQuery;
    private EntityQuery _cameraViewQuery;
    private EntityQuery _cameraSidePlanesQuery;
    private readonly Plane[] _frustumPlanes = new Plane[6];
    private EntityQuery _musicQuery;

    protected override void Awake()
    {
        base.Awake();
        BuildClipRegistry();
        BuildPool();
        BuildMusicSources();
    }

    private void BuildClipRegistry()
    {
        _clipsByType.Clear();
        if (soundLibrary == null) return;
        foreach (SoundSO so in soundLibrary.sounds)
        {
            if (so != null)
                _clipsByType[so.type] = so.clipVariations;
        }
    }

    private void BuildPool()
    {
        for (int i = 0; i < poolSize; i++)
        {
            GameObject go = new GameObject($"Voice_{i}");
            go.transform.SetParent(transform, false);
            AudioSource source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 1f; // 3D
            // VoiceSelectionSystem already put distance into the volume, measured from what the camera looks at. Unity only pans.
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = ConstGameData.Sound.UNITY_ROLLOFF_STARTS_AT_METRES;
            source.maxDistance = ConstGameData.Sound.UNITY_ROLLOFF_STARTS_AT_METRES * 2f;
            source.dopplerLevel = 0f; // the camera swinging past would bend every pitch
            _pool.Add(source);
        }
    }

    private void BuildMusicSources()
    {
        _exploreSource = CreateMusicSource("Music_Explore", exploreMusic);
        _tensionSource = CreateMusicSource("Music_Tension", tensionMusic);
        _combatSource  = CreateMusicSource("Music_Combat", combatMusic);
    }

    private AudioSource CreateMusicSource(string label, AudioClip clip)
    {
        GameObject go = new GameObject(label);
        go.transform.SetParent(transform, false);
        AudioSource source = go.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = true;
        source.spatialBlend = 0f; // 2D
        source.outputAudioMixerGroup = musicGroup;
        source.clip = clip;
        source.volume = 0f;
        if (clip != null) source.Play();
        return source;
    }

    private void LateUpdate()
    {
        if (!EnsureWorld()) return;

        WriteListenerAndView();
        ApplyMixerVolumes();
        UpdateMusic();
        UpdateVoices();
    }

    private bool EnsureWorld()
    {
        if (_worldReady) return true;

        World world = World.DefaultGameObjectInjectionWorld;
        if (world == null || !world.IsCreated) return false;

        _entityManager   = world.EntityManager;
        _resolvedQuery   = _entityManager.CreateEntityQuery(typeof(ResolvedVoices));
        _listenerQuery   = _entityManager.CreateEntityQuery(typeof(ListenerPosition));
        _cameraViewQuery = _entityManager.CreateEntityQuery(typeof(CameraView));
        _cameraSidePlanesQuery = _entityManager.CreateEntityQuery(typeof(CameraSidePlanes));
        _musicQuery      = _entityManager.CreateEntityQuery(typeof(MusicState));
        _worldReady = true;
        return true;
    }

    // Publishes the listening point, and the camera's ground point and view radius so ECS culling/WorldMood agree with what the player sees.
    private void WriteListenerAndView()
    {
        Camera cam = Camera.main;
        if (cam == null) return;

        Vector3 camPos = cam.transform.position;
        float3 ground = new float3(camPos.x, 0f, camPos.z);

        if (_listenerQuery.CalculateEntityCount() == 1)
            _listenerQuery.SetSingleton(new ListenerPosition { value = SoundMixRules.ListeningPoint(camPos, cam.transform.forward) });

        if (_cameraViewQuery.CalculateEntityCount() == 1)
            _cameraViewQuery.SetSingleton(new CameraView { center = ground, viewRadius = ComputeGroundViewRadius(cam, ground) });

        if (_cameraSidePlanesQuery.CalculateEntityCount() == 1)
        {
            // Unity's order: left, right, bottom, top, near, far; normals point into the view.
            GeometryUtility.CalculateFrustumPlanes(cam, _frustumPlanes);
            _cameraSidePlanesQuery.SetSingleton(new CameraSidePlanes
            {
                leftPlane = AsNormalAndDistance(_frustumPlanes[0]),
                rightPlane = AsNormalAndDistance(_frustumPlanes[1]),
                bottomPlane = AsNormalAndDistance(_frustumPlanes[2]),
                topPlane = AsNormalAndDistance(_frustumPlanes[3]),
                hasBeenWritten = true,
            });
        }
    }

    private static float4 AsNormalAndDistance(Plane plane)
    {
        return new float4(plane.normal.x, plane.normal.y, plane.normal.z, plane.distance);
    }

    // Farthest hit of the four viewport-corner rays on y = 0, clamped to [cameraViewRadius, maxCameraViewRadius];
    // falls back to cameraViewRadius when no ray hits (camera looking up).
    private float ComputeGroundViewRadius(Camera cam, float3 groundCenter)
    {
        float maxDistanceSq = 0f;
        bool hitGround = false;

        for (int cornerIndex = 0; cornerIndex < 4; cornerIndex++)
        {
            Vector3 viewportCorner = new Vector3(cornerIndex & 1, (cornerIndex >> 1) & 1, 0f);
            Ray cornerRay = cam.ViewportPointToRay(viewportCorner);

            if (Mathf.Abs(cornerRay.direction.y) < 0.001f)
                continue;

            float rayDistance = -cornerRay.origin.y / cornerRay.direction.y;
            if (rayDistance <= 0f)
                continue;

            Vector3 groundHit = cornerRay.origin + cornerRay.direction * rayDistance;
            float deltaX = groundHit.x - groundCenter.x;
            float deltaZ = groundHit.z - groundCenter.z;
            maxDistanceSq = Mathf.Max(maxDistanceSq, deltaX * deltaX + deltaZ * deltaZ);
            hitGround = true;
        }

        if (!hitGround)
            return cameraViewRadius;

        return Mathf.Clamp(Mathf.Sqrt(maxDistanceSq), cameraViewRadius, maxCameraViewRadius);
    }

    private void ApplyMixerVolumes()
    {
        if (mixer == null) return;

        SetMixerDb(masterParam, UserSettings.MasterVolume);
        SetMixerDb(musicParam, UserSettings.MusicVolume);
        SetMixerDb(sfxParam, UserSettings.SfxVolume);
        SetMixerDb(ambientParam, UserSettings.AmbientVolume);
    }

    private void SetMixerDb(string param, float linear)
    {
        if (string.IsNullOrEmpty(param)) return;
        float db = Mathf.Log10(Mathf.Clamp(linear, 0.0001f, 1f)) * 20f;
        mixer.SetFloat(param, db);
    }

    private void UpdateMusic()
    {
        if (_musicQuery.CalculateEntityCount() != 1) return;

        MusicState music = _musicQuery.GetSingleton<MusicState>();
        Crossfade(_exploreSource, music.exploreWeight);
        Crossfade(_tensionSource, music.tensionWeight);
        Crossfade(_combatSource, music.combatWeight);
    }

    private void Crossfade(AudioSource source, float target)
    {
        if (source == null) return;
        source.volume = Mathf.MoveTowards(source.volume, target, musicCrossfadeSpeed * Time.deltaTime);
        if (source.volume > 0f && source.clip != null && !source.isPlaying) source.Play();
    }

    private void UpdateVoices()
    {
        if (_resolvedQuery.CalculateEntityCount() != 1) return;

        ResolvedVoices resolved = _resolvedQuery.GetSingleton<ResolvedVoices>();
        if (!resolved.voices.IsCreated) return;

        NativeList<ResolvedVoice> voices = resolved.voices;
        _seenLoopKeys.Clear();

        for (int i = 0; i < voices.Length; i++)
        {
            ResolvedVoice voice = voices[i];
            if (voice.loop)
            {
                HandleLoop(voice);
                _seenLoopKeys.Add(voice.stableVoiceKey);
            }
            else
            {
                HandleOneShot(voice);
            }
        }

        // Stop loops that dropped out of the resolved set (component disabled / entity gone / culled).
        _staleLoopKeys.Clear();
        foreach (KeyValuePair<int, AudioSource> kv in _loopVoices)
        {
            if (!_seenLoopKeys.Contains(kv.Key))
            {
                kv.Value.Stop();
                kv.Value.clip = null;
                _staleLoopKeys.Add(kv.Key);
            }
        }
        for (int i = 0; i < _staleLoopKeys.Count; i++)
            _loopVoices.Remove(_staleLoopKeys[i]);
    }

    private void HandleOneShot(ResolvedVoice voice)
    {
        AudioClip clip = ResolveClip(voice);
        if (clip == null) return;

        AudioSource source = GetOneShotSource();
        if (source == null) return;

        source.transform.position = voice.pos;
        source.pitch = voice.pitch;
        source.spatialBlend = voice.heardEverywhere ? 0f : 1f;
        source.outputAudioMixerGroup = GroupFor(voice.bus);
        source.PlayOneShot(clip, Mathf.Clamp01(voice.volume));
    }

    private void HandleLoop(ResolvedVoice voice)
    {
        AudioClip clip = ResolveClip(voice);
        if (clip == null) return;

        if (!_loopVoices.TryGetValue(voice.stableVoiceKey, out AudioSource source))
        {
            source = GetFreeLoopSource();
            if (source == null) return;
            _loopVoices[voice.stableVoiceKey] = source;
            source.loop = true;
        }

        if (source.clip != clip) source.clip = clip;
        source.transform.position = voice.pos;
        source.pitch = voice.pitch;
        source.volume = Mathf.Clamp01(voice.volume);
        source.spatialBlend = voice.heardEverywhere ? 0f : 1f;
        source.outputAudioMixerGroup = GroupFor(voice.bus);
        if (!source.isPlaying) source.Play();
    }

    // A silent source first: reusing one that still plays would move and re-pitch the sound already on it.
    private AudioSource GetOneShotSource()
    {
        for (int i = 0; i < _pool.Count; i++)
        {
            _oneShotCursor = (_oneShotCursor + 1) % _pool.Count;
            AudioSource candidate = _pool[_oneShotCursor];
            if (!candidate.isPlaying && !IsLoopHeld(candidate)) return candidate;
        }
        for (int i = 0; i < _pool.Count; i++)
        {
            _oneShotCursor = (_oneShotCursor + 1) % _pool.Count;
            AudioSource candidate = _pool[_oneShotCursor];
            if (!IsLoopHeld(candidate)) return candidate;
        }
        return null;
    }

    private AudioSource GetFreeLoopSource()
    {
        for (int i = 0; i < _pool.Count; i++)
        {
            AudioSource candidate = _pool[i];
            if (!IsLoopHeld(candidate) && !candidate.isPlaying) return candidate;
        }
        return null;
    }

    private bool IsLoopHeld(AudioSource source)
    {
        foreach (AudioSource held in _loopVoices.Values)
            if (held == source) return true;
        return false;
    }

    private AudioClip ResolveClip(ResolvedVoice voice)
    {
        if (!_clipsByType.TryGetValue(voice.type, out AudioClip[] variations) || variations == null || variations.Length == 0)
            return null;
        int index = Mathf.Clamp(voice.variationIndex, 0, variations.Length - 1);
        return variations[index];
    }

    private AudioMixerGroup GroupFor(SoundBus bus)
    {
        switch (bus)
        {
            case SoundBus.Music:   return musicGroup;
            case SoundBus.Ambient: return ambientGroup;
            default:               return sfxGroup;
        }
    }
}
