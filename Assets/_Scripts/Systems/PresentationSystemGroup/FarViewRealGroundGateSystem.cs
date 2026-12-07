using System.Collections.Generic;
using Unity.Entities;
using Unity.Rendering;
using UnityEngine;

// Fully hidden real ground was still drawn and cast into every cascade; the stand-in already casts the same hills.
[UpdateInGroup(typeof(PresentationSystemGroup))]
public partial class FarViewRealGroundGateSystem : SystemBase
{
    private static readonly int StrategicLayerFadeId = Shader.PropertyToID("_StrategicLayerFade");
    private static readonly int StrategicProxyId = Shader.PropertyToID("_StrategicProxy");

    // Must match StrategicHandoverSpeed in Assets/Shaders/Terrain/PaintedGround.shader.
    private const float StandInHandoverSpeed = 1.6f;
    private const int RescanIntervalFrames = 30;

    private const string RealGroundShaderName = "Painted/Ground";
    private const string CliffFaceShaderName = "Painted/CliffFace";
    private const string CliffTransitionStripShaderName = "Painted/CliffTransitionStrip";

    // Decals are marks on the real ground; the stand-in has none, so they go with it.
    private const string DecalShaderName = "Painted/Decal";
    private static readonly string[] DecalPassNames = { "UniversalForward" };

    private static readonly string[] RealGroundPassNames = { "ShadowCaster", "UniversalForward", "DepthOnly", "DepthNormals" };
    private static readonly string[] ShadowOnlyPassNames = { "ShadowCaster" };
    private static readonly string[] AllGatedPassNames = { "ShadowCaster", "UniversalForward", "DepthOnly", "DepthNormals" };

    private readonly List<RenderMeshArray> renderMeshArrays = new List<RenderMeshArray>();
    private readonly HashSet<Material> gatedMaterials = new HashSet<Material>();
    private int lastScannedArrayCount = -1;
    private int lastScanFrame = int.MinValue;

    protected override void OnUpdate()
    {
        float strategicLayerFade = Shader.GetGlobalFloat(StrategicLayerFadeId);
        bool standInFullyCoversRealGround = strategicLayerFade * StandInHandoverSpeed >= 1f;
        if (!standInFullyCoversRealGround)
        {
            RestoreDisabledPasses();
            return;
        }

        EntityManager.GetAllUniqueSharedComponentsManaged(renderMeshArrays);
        bool countChanged = renderMeshArrays.Count != lastScannedArrayCount;
        bool intervalElapsed = UnityEngine.Time.frameCount - lastScanFrame >= RescanIntervalFrames;
        if (!countChanged && !intervalElapsed)
            return;

        lastScannedArrayCount = renderMeshArrays.Count;
        lastScanFrame = UnityEngine.Time.frameCount;
        for (int arrayIndex = 0; arrayIndex < renderMeshArrays.Count; arrayIndex++)
        {
            UnityObjectRef<Material>[] materialReferences = renderMeshArrays[arrayIndex].MaterialReferences;
            if (materialReferences == null)
                continue;
            for (int materialIndex = 0; materialIndex < materialReferences.Length; materialIndex++)
            {
                Material material = materialReferences[materialIndex];
                if (material == null || material.shader == null)
                    continue;
                GateMaterial(material);
            }
        }
    }

    protected override void OnStopRunning()
    {
        RestoreDisabledPasses();
    }

    protected override void OnDestroy()
    {
        RestoreDisabledPasses();
    }

    private void GateMaterial(Material material)
    {
        string shaderName = material.shader.name;
        string[] passNamesToDisable = null;
        if (shaderName == RealGroundShaderName)
        {
            bool isRealGround = material.HasProperty(StrategicProxyId) && material.GetFloat(StrategicProxyId) < 0.5f;
            if (isRealGround)
                passNamesToDisable = RealGroundPassNames;
        }
        else if (shaderName == CliffFaceShaderName || shaderName == CliffTransitionStripShaderName)
        {
            passNamesToDisable = ShadowOnlyPassNames;
        }
        else if (shaderName == DecalShaderName)
        {
            passNamesToDisable = DecalPassNames;
        }

        if (passNamesToDisable == null)
            return;

        gatedMaterials.Add(material);
        for (int passIndex = 0; passIndex < passNamesToDisable.Length; passIndex++)
        {
            string passName = passNamesToDisable[passIndex];
            if (material.GetShaderPassEnabled(passName))
                material.SetShaderPassEnabled(passName, false);
        }
    }

    private void RestoreDisabledPasses()
    {
        if (gatedMaterials.Count == 0)
            return;

        foreach (Material material in gatedMaterials)
        {
            if (material == null)
                continue;
            for (int passIndex = 0; passIndex < AllGatedPassNames.Length; passIndex++)
            {
                string passName = AllGatedPassNames[passIndex];
                if (!material.GetShaderPassEnabled(passName))
                    material.SetShaderPassEnabled(passName, true);
            }
        }
        gatedMaterials.Clear();
        lastScannedArrayCount = -1;
        lastScanFrame = int.MinValue;
    }
}
