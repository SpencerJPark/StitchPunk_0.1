using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

[ExecuteAlways]
public class TerrainGradeApplier : MonoBehaviour
{
    static readonly int AmbientColorPropertyId = Shader.PropertyToID("_TerrainAmbientColor");
    static readonly int CloudDapplePropertyId = Shader.PropertyToID("_TerrainCloudDapple");
    static readonly int CloudWindPropertyId = Shader.PropertyToID("_TerrainCloudWind");
    static readonly int CliffFaceColourPropertyId = Shader.PropertyToID("_CliffFaceColour");
    static readonly int CliffLipColourPropertyId = Shader.PropertyToID("_CliffLipColour");
    static readonly int CliffFootColourPropertyId = Shader.PropertyToID("_CliffFootColour");

    public TerrainGradePreset preset;
    public Light sun;

    int lastAppliedPresetHash;
    bool hasApplied;
    VolumeProfile runtimeProfile;

    void OnEnable()
    {
        Apply();
    }

    void OnValidate()
    {
        Apply();
    }

    void Update()
    {
        if (!hasApplied || ComputePresetHash() != lastAppliedPresetHash)
        {
            Apply();
        }
    }

    void OnDisable()
    {
        Shader.SetGlobalVector(AmbientColorPropertyId, Vector4.zero);
        Shader.SetGlobalVector(CloudDapplePropertyId, Vector4.zero);
        Shader.SetGlobalVector(CloudWindPropertyId, Vector4.zero);
        hasApplied = false;
    }

    void OnDestroy()
    {
        if (runtimeProfile != null)
        {
            DestroyImmediate(runtimeProfile);
            runtimeProfile = null;
        }
    }

    int ComputePresetHash()
    {
        return preset == null ? 0 : JsonUtility.ToJson(preset).GetHashCode();
    }

    void Apply()
    {
        if (!isActiveAndEnabled || preset == null)
        {
            return;
        }
        lastAppliedPresetHash = ComputePresetHash();
        hasApplied = true;

        Shader.SetGlobalVector(AmbientColorPropertyId, new Vector4(preset.ambientTint.r, preset.ambientTint.g, preset.ambientTint.b, preset.ambientBlend));
        Shader.SetGlobalVector(CloudDapplePropertyId, new Vector4(preset.cloudStrength, preset.cloudScaleMetres, preset.cloudSpeedMetresPerSecond, 0f));
        Shader.SetGlobalVector(CloudWindPropertyId, new Vector4(preset.cloudWind.x, preset.cloudWind.y, 0f, 0f));
        Shader.SetGlobalColor(CliffFaceColourPropertyId, preset.wallFaceColour.linear);
        Shader.SetGlobalColor(CliffLipColourPropertyId, preset.wallLipColour.linear);
        Shader.SetGlobalColor(CliffFootColourPropertyId, preset.wallFootColour.linear);

        ApplySun();
        ApplyColourAdjustments();
    }

    void ApplySun()
    {
        if (sun == null)
        {
            Light[] lights = FindObjectsByType<Light>(FindObjectsInactive.Exclude);
            for (int index = 0; index < lights.Length; index++)
            {
                if (lights[index].type == LightType.Directional)
                {
                    sun = lights[index];
                    break;
                }
            }
        }
        if (sun == null)
        {
            return;
        }
        sun.color = preset.sunColour;
        sun.intensity = preset.sunIntensity;
        sun.transform.rotation = Quaternion.Euler(preset.sunEulerAngles);
    }

    void ApplyColourAdjustments()
    {
        Volume volume = GetComponent<Volume>();
        if (volume == null)
        {
            volume = gameObject.AddComponent<Volume>();
        }
        volume.isGlobal = true;
        volume.priority = 10f;

        if (runtimeProfile == null)
        {
            runtimeProfile = ScriptableObject.CreateInstance<VolumeProfile>();
            runtimeProfile.hideFlags = HideFlags.HideAndDontSave;
        }
        volume.sharedProfile = runtimeProfile;

        if (!runtimeProfile.TryGet(out ColorAdjustments colorAdjustments))
        {
            colorAdjustments = runtimeProfile.Add<ColorAdjustments>(true);
        }
        colorAdjustments.postExposure.Override(preset.postExposure);
        colorAdjustments.contrast.Override(preset.contrast);
        colorAdjustments.colorFilter.Override(preset.colourFilter);
        colorAdjustments.saturation.Override(preset.saturation);
        colorAdjustments.hueShift.Override(preset.hueShift);
    }
}
