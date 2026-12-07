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
    // Classified once and kept: reading every RenderMeshArray and every shader name each frame cost 145 ms zoomed out.
    private readonly HashSet<UnityObjectRef<Material>> classifiedMaterialReferences = new HashSet<UnityObjectRef<Material>>();
    private readonly Dictionary<Material, string[]> passNamesToDisableByGateableMaterial = new Dictionary<Material, string[]>();
    private int sharedComponentCountAtLastScan = -1;
    private bool passesAreDisabled;

    protected override void OnUpdate()
    {
        float strategicLayerFade = Shader.GetGlobalFloat(StrategicLayerFadeId);
        bool standInFullyCoversRealGround = strategicLayerFade * StandInHandoverSpeed >= 1f;
        if (!standInFullyCoversRealGround)
        {
            RestoreDisabledPasses();
            return;
        }

        // A tile streaming in adds render mesh arrays, which changes this count; nothing else can bring a new material.
        int sharedComponentCount = EntityManager.GetSharedComponentCount();
        bool newMaterialsMayHaveArrived = sharedComponentCount != sharedComponentCountAtLastScan;
        if (newMaterialsMayHaveArrived)
        {
            sharedComponentCountAtLastScan = sharedComponentCount;
            ClassifyMaterialsNotSeenBefore();
        }

        if (newMaterialsMayHaveArrived || !passesAreDisabled)
            DisablePassesOfGateableMaterials();
    }

    private void ClassifyMaterialsNotSeenBefore()
    {
        EntityManager.GetAllUniqueSharedComponentsManaged(renderMeshArrays);
        for (int arrayIndex = 0; arrayIndex < renderMeshArrays.Count; arrayIndex++)
        {
            UnityObjectRef<Material>[] materialReferences = renderMeshArrays[arrayIndex].MaterialReferences;
            if (materialReferences == null)
                continue;
            for (int materialIndex = 0; materialIndex < materialReferences.Length; materialIndex++)
            {
                if (!classifiedMaterialReferences.Add(materialReferences[materialIndex]))
                    continue;
                Material material = materialReferences[materialIndex];
                if (material == null || material.shader == null)
                    continue;
                string[] passNamesToDisable = PassNamesToDisableFor(material);
                if (passNamesToDisable != null)
                    passNamesToDisableByGateableMaterial[material] = passNamesToDisable;
            }
        }
        renderMeshArrays.Clear();
    }

    private void DisablePassesOfGateableMaterials()
    {
        foreach (KeyValuePair<Material, string[]> gateable in passNamesToDisableByGateableMaterial)
        {
            Material material = gateable.Key;
            if (material == null)
                continue;
            string[] passNamesToDisable = gateable.Value;
            for (int passIndex = 0; passIndex < passNamesToDisable.Length; passIndex++)
            {
                string passName = passNamesToDisable[passIndex];
                if (material.GetShaderPassEnabled(passName))
                    material.SetShaderPassEnabled(passName, false);
            }
        }
        passesAreDisabled = true;
    }

    protected override void OnStopRunning()
    {
        RestoreDisabledPasses();
    }

    protected override void OnDestroy()
    {
        RestoreDisabledPasses();
    }

    private static string[] PassNamesToDisableFor(Material material)
    {
        string shaderName = material.shader.name;
        if (shaderName == RealGroundShaderName)
        {
            bool isRealGround = material.HasProperty(StrategicProxyId) && material.GetFloat(StrategicProxyId) < 0.5f;
            return isRealGround ? RealGroundPassNames : null;
        }
        if (shaderName == CliffFaceShaderName || shaderName == CliffTransitionStripShaderName)
            return ShadowOnlyPassNames;
        if (shaderName == DecalShaderName)
            return DecalPassNames;
        return null;
    }

    private void RestoreDisabledPasses()
    {
        if (!passesAreDisabled)
            return;

        foreach (KeyValuePair<Material, string[]> gateable in passNamesToDisableByGateableMaterial)
        {
            Material material = gateable.Key;
            if (material == null)
                continue;
            for (int passIndex = 0; passIndex < AllGatedPassNames.Length; passIndex++)
            {
                string passName = AllGatedPassNames[passIndex];
                if (!material.GetShaderPassEnabled(passName))
                    material.SetShaderPassEnabled(passName, true);
            }
        }
        passesAreDisabled = false;
    }
}
