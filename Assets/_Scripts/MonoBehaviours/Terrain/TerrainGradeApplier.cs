using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

[ExecuteAlways]
// Runs after TerrainLightingBridge (order 0), which rewrites _TerrainAmbientColor every Update.
[DefaultExecutionOrder(100)]
public class TerrainGradeApplier : MonoBehaviour
{
    static readonly int AmbientColorPropertyId = Shader.PropertyToID("_TerrainAmbientColor");
    static readonly int CloudDapplePropertyId = Shader.PropertyToID("_TerrainCloudDapple");
    static readonly int CloudWindPropertyId = Shader.PropertyToID("_TerrainCloudWind");
    static readonly int CliffFaceColourPropertyId = Shader.PropertyToID("_CliffFaceColour");
    static readonly int CliffFaceShadePropertyId = Shader.PropertyToID("_CliffFaceShade");
    static readonly int CliffLipColourPropertyId = Shader.PropertyToID("_CliffLipColour");
    static readonly int CliffFootColourPropertyId = Shader.PropertyToID("_CliffFootColour");
    static readonly int CliffSnowColourPropertyId = Shader.PropertyToID("_CliffSnowColour");
    static readonly int CliffSnowCoverPropertyId = Shader.PropertyToID("_CliffSnowCover");

    static readonly int CliffGradeColoursEnabledPropertyId = Shader.PropertyToID("_CliffGradeColoursEnabled");
    static readonly int CliffGradeFaceAtlasPropertyId = Shader.PropertyToID("_CliffGradeFaceAtlas");
    static readonly int CliffGradeFaceAtlasEnabledPropertyId = Shader.PropertyToID("_CliffGradeFaceAtlasEnabled");
    static readonly int CliffGradeFaceAtlasMetresPropertyId = Shader.PropertyToID("_CliffGradeFaceAtlasMetres");
    static readonly int CliffWarmPlaneTintPropertyId = Shader.PropertyToID("_CliffWarmPlaneTint");
    static readonly int CliffLowBankPropertyId = Shader.PropertyToID("_CliffLowBank");
    static readonly int CliffPaintedStepPropertyId = Shader.PropertyToID("_CliffPaintedStep");
    static readonly int CliffRimInkOffPropertyId = Shader.PropertyToID("_CliffRimInkOff");
    static readonly int CliffRimInkFlattenPropertyId = Shader.PropertyToID("_CliffRimInkFlatten");
    static readonly int CliffWallShapePropertyId = Shader.PropertyToID("_CliffWallShape");
    static readonly int CliffSnowDroopPropertyId = Shader.PropertyToID("_CliffSnowDroop");

    static readonly int CliffFaceAtlasForMarginPropertyId = Shader.PropertyToID("_CliffFaceAtlasForMargin");
    static readonly int CliffFaceAtlasForMarginEnabledPropertyId = Shader.PropertyToID("_CliffFaceAtlasForMarginEnabled");
    static readonly int CliffFaceAtlasForMarginBodyTileMetresPropertyId = Shader.PropertyToID("_CliffFaceAtlasForMarginBodyTileMetres");
    static readonly int WallMaterialFaceAtlasPropertyId = Shader.PropertyToID("_FaceAtlas");
    static readonly int WallMaterialBodyTileMetresPropertyId = Shader.PropertyToID("_BodyTileMetres");

    public TerrainGradePreset preset;
    [Tooltip("The cliff wall material (Painted/CliffFace); its face atlas feeds the ground rock margin when the grade has no atlas.")]
    public Material wallMaterialForMarginAtlas;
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
        else if (isActiveAndEnabled && preset != null)
        {
            PushShaderGlobals();
        }
    }

    void OnDisable()
    {
        Shader.SetGlobalVector(AmbientColorPropertyId, Vector4.zero);
        Shader.SetGlobalVector(CloudDapplePropertyId, Vector4.zero);
        Shader.SetGlobalVector(CloudWindPropertyId, Vector4.zero);
        Shader.SetGlobalVector(CliffSnowCoverPropertyId, Vector4.zero);
        Shader.SetGlobalFloat(CliffGradeColoursEnabledPropertyId, 0f);
        Shader.SetGlobalFloat(CliffGradeFaceAtlasEnabledPropertyId, 0f);
        Shader.SetGlobalVector(CliffPaintedStepPropertyId, Vector4.zero);
        Shader.SetGlobalFloat(CliffRimInkOffPropertyId, 0f);
        Shader.SetGlobalFloat(CliffRimInkFlattenPropertyId, 0f);
        if (wallMaterialForMarginAtlas != null)
        {
            Shader.SetGlobalFloat(CliffFaceAtlasForMarginEnabledPropertyId, 0f);
        }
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

        PushShaderGlobals();
        ApplySun();
        ApplyColourAdjustments();
    }

    void PushShaderGlobals()
    {
        Shader.SetGlobalVector(AmbientColorPropertyId, new Vector4(preset.ambientTint.r, preset.ambientTint.g, preset.ambientTint.b, preset.ambientBlend));
        Shader.SetGlobalVector(CloudDapplePropertyId, new Vector4(preset.cloudStrength, preset.cloudScaleMetres, preset.cloudSpeedMetresPerSecond, 0f));
        Shader.SetGlobalVector(CloudWindPropertyId, new Vector4(preset.cloudWind.x, preset.cloudWind.y, preset.cloudStretchAlongWind, preset.cloudAmbientShare));
        Shader.SetGlobalVector(CliffFaceColourPropertyId, (Vector4)preset.wallFaceColour.linear);
        Shader.SetGlobalFloat(CliffFaceShadePropertyId, preset.wallFaceShade01);
        Shader.SetGlobalVector(CliffLipColourPropertyId, (Vector4)preset.wallLipColour.linear);
        Shader.SetGlobalVector(CliffFootColourPropertyId, (Vector4)preset.wallFootColour.linear);
        Shader.SetGlobalVector(CliffSnowColourPropertyId, (Vector4)preset.wallSnowColour.linear);
        Shader.SetGlobalVector(CliffSnowCoverPropertyId, preset.wallSnowCover);
        Shader.SetGlobalFloat(CliffGradeColoursEnabledPropertyId, 1f);
        Shader.SetGlobalFloat(CliffGradeFaceAtlasMetresPropertyId, preset.wallFaceAtlas != null ? preset.wallFaceAtlasMetresTall : 0f);
        Shader.SetGlobalVector(CliffWarmPlaneTintPropertyId, (Vector4)preset.wallWarmPlaneTint.linear);
        Color lowBankLinear = preset.wallLowBankColour.linear;
        Shader.SetGlobalVector(CliffLowBankPropertyId, new Vector4(lowBankLinear.r, lowBankLinear.g, lowBankLinear.b, preset.wallLowBankMaxHeightMetres));
        Color stepLinear = preset.wallPaintedStepColour.linear;
        Shader.SetGlobalVector(CliffPaintedStepPropertyId, new Vector4(stepLinear.r, stepLinear.g, stepLinear.b, preset.wallPaintedStepMaxHeightMetres));
        Shader.SetGlobalFloat(CliffRimInkOffPropertyId, preset.wallRimInkOff);
        Shader.SetGlobalFloat(CliffRimInkFlattenPropertyId, 1f - preset.wallRimInkStrength01);
        Shader.SetGlobalVector(CliffWallShapePropertyId, new Vector4(preset.wallLowBankShape.x, preset.wallLowBankShape.y, preset.wallLowBankShape.z, preset.wallSnowDabSizeScale));
        Shader.SetGlobalVector(CliffSnowDroopPropertyId, preset.wallSnowDroop);
        if (preset.wallFaceAtlas != null)
        {
            Shader.SetGlobalTexture(CliffGradeFaceAtlasPropertyId, preset.wallFaceAtlas);
            Shader.SetGlobalFloat(CliffGradeFaceAtlasEnabledPropertyId, 1f);
        }
        else
        {
            Shader.SetGlobalFloat(CliffGradeFaceAtlasEnabledPropertyId, 0f);
        }
        if (wallMaterialForMarginAtlas != null)
        {
            BindMarginAtlasFromWallMaterial(wallMaterialForMarginAtlas);
        }
    }

    static readonly int MarginClusterMaskGlobalPropertyId = Shader.PropertyToID("_MarginClusterTex");

    // Global must be re-applied after a domain reload; the wall shader reads it for rim clumps.
    public static void BindMarginClusterMaskGlobal(Texture marginClusterMask)
    {
        if (marginClusterMask != null) Shader.SetGlobalTexture(MarginClusterMaskGlobalPropertyId, marginClusterMask);
    }

    static readonly int RockReliefNormalGlobalPropertyId = Shader.PropertyToID("_RockReliefNormalTex");
    static readonly int RockReliefCavityGlobalPropertyId = Shader.PropertyToID("_RockReliefCavityTex");
    static readonly int RockReliefEnabledGlobalPropertyId = Shader.PropertyToID("_RockReliefEnabled");
    static readonly int RockReliefCavityDarkGlobalPropertyId = Shader.PropertyToID("_RockReliefCavityDark");
    static readonly int RockReliefNormalStrengthGlobalPropertyId = Shader.PropertyToID("_RockReliefNormalStrength");

    // Globals read by the wall shader's rock relief; _RockReliefEnabled = 0 (a missing texture) keeps the pre-relief look. Re-apply after a domain reload.
    public static void BindRockReliefGlobals(Texture rockReliefNormal, Texture rockReliefCavity, float cavityDarkest = 0.45f, float normalStrength = 1f)
    {
        bool bothBound = rockReliefNormal != null && rockReliefCavity != null;
        if (bothBound)
        {
            Shader.SetGlobalTexture(RockReliefNormalGlobalPropertyId, rockReliefNormal);
            Shader.SetGlobalTexture(RockReliefCavityGlobalPropertyId, rockReliefCavity);
        }
        Shader.SetGlobalFloat(RockReliefCavityDarkGlobalPropertyId, cavityDarkest);
        Shader.SetGlobalFloat(RockReliefNormalStrengthGlobalPropertyId, normalStrength);
        Shader.SetGlobalFloat(RockReliefEnabledGlobalPropertyId, bothBound ? 1f : 0f);
    }

    public static void BindMarginAtlasFromWallMaterial(Material wallMaterial)
    {
        Texture wallAtlas = wallMaterial != null && wallMaterial.HasProperty(WallMaterialFaceAtlasPropertyId) ? wallMaterial.GetTexture(WallMaterialFaceAtlasPropertyId) : null;
        if (wallAtlas == null)
        {
            Shader.SetGlobalFloat(CliffFaceAtlasForMarginEnabledPropertyId, 0f);
            return;
        }
        Shader.SetGlobalTexture(CliffFaceAtlasForMarginPropertyId, wallAtlas);
        Shader.SetGlobalFloat(CliffFaceAtlasForMarginBodyTileMetresPropertyId, wallMaterial.HasProperty(WallMaterialBodyTileMetresPropertyId) ? wallMaterial.GetFloat(WallMaterialBodyTileMetresPropertyId) : 4f);
        Shader.SetGlobalFloat(CliffFaceAtlasForMarginEnabledPropertyId, 1f);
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
