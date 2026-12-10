using System.Collections.Generic;
using Unity.Entities;
using Unity.Rendering;
using UnityEngine;

// Switches shader passes off on the terrain's materials by zoom. Up close the real ground does not cast (it was 78% of the frame's
// triangles for no visible shadow); far out, where the stand-in covers it, it is not drawn at all and walls and decals go with it.
[UpdateInGroup(typeof(PresentationSystemGroup))]
public partial class FarViewRealGroundGateSystem : SystemBase
{
    // Hills then stop shadowing valleys; cliff walls, trees, buildings and units still cast. Set true to compare.
    public static bool RealGroundCastsShadowsUpClose = false;

    private static readonly int StrategicLayerFadeId = Shader.PropertyToID("_StrategicLayerFade");
    private static readonly int StrategicProxyId = Shader.PropertyToID("_StrategicProxy");

    // Must match StrategicHandoverSpeed in Assets/Shaders/Terrain/PaintedGround.shader.
    private const float StandInHandoverSpeed = 1.6f;
    // A tile streaming in changes the shared component count several frames running; one scan covers the burst.
    private const int FramesBetweenScans = 15;
    // A material that never loads (a deleted asset) must not keep the scan running forever.
    private const int RetryScansAfterCountChange = 40;

    private const string RealGroundShaderName = "Painted/Ground";
    private const string CliffFaceShaderName = "Painted/CliffFace";
    private const string CliffTransitionStripShaderName = "Painted/CliffTransitionStrip";
    private const string DecalShaderName = "Painted/Decal";

    private static readonly string[] AllGatedPassNames = { "ShadowCaster", "UniversalForward", "DepthOnly", "DepthNormals" };
    private static readonly string[] NoPassNames = { };
    private static readonly string[] ShadowOnlyPassNames = { "ShadowCaster" };
    // Decals are marks on the real ground; the stand-in has none, so they go with it.
    private static readonly string[] DecalPassNames = { "UniversalForward" };

    private enum GatedKind { RealGround, StandInGround, CliffWall, Decal }
    private enum ZoomBand { NothingApplied, UpClose, StandInFadingIn, StandInCoversRealGround }

    private readonly List<RenderMeshArray> renderMeshArrays = new List<RenderMeshArray>();
    // Classified once and kept: reading every RenderMeshArray and every shader name each frame cost 145 ms zoomed out.
    private readonly HashSet<UnityObjectRef<Material>> classifiedMaterialReferences = new HashSet<UnityObjectRef<Material>>();
    private readonly Dictionary<Material, GatedKind> kindByGatedMaterial = new Dictionary<Material, GatedKind>();
    private int sharedComponentCountAtLastScan = -1;
    // Not int.MinValue: frameCount minus it overflows, and the first scan then never ran.
    private int frameOfLastScan = -FramesBetweenScans;
    private int retryScansLeftForUnresolvedMaterials;
    private ZoomBand appliedZoomBand = ZoomBand.NothingApplied;
    private bool appliedRealGroundCastsShadowsUpClose;

    protected override void OnUpdate()
    {
        float strategicLayerFade = Shader.GetGlobalFloat(StrategicLayerFadeId);
        ZoomBand zoomBand = ZoomBand.UpClose;
        if (strategicLayerFade * StandInHandoverSpeed >= 1f)
            zoomBand = ZoomBand.StandInCoversRealGround;
        else if (strategicLayerFade > 0.0001f)
            zoomBand = ZoomBand.StandInFadingIn;

        // A tile streaming in adds render mesh arrays, which changes this count; nothing else can bring a new material.
        int sharedComponentCount = EntityManager.GetSharedComponentCount();
        bool newMaterialsArrived = false;
        bool countChanged = sharedComponentCount != sharedComponentCountAtLastScan;
        if ((countChanged || retryScansLeftForUnresolvedMaterials > 0) && UnityEngine.Time.frameCount - frameOfLastScan >= FramesBetweenScans)
        {
            if (countChanged)
                retryScansLeftForUnresolvedMaterials = RetryScansAfterCountChange;
            sharedComponentCountAtLastScan = sharedComponentCount;
            frameOfLastScan = UnityEngine.Time.frameCount;
            newMaterialsArrived = ClassifyMaterialsNotSeenBefore(out bool someMaterialsUnresolved);
            retryScansLeftForUnresolvedMaterials = someMaterialsUnresolved ? retryScansLeftForUnresolvedMaterials - 1 : 0;
        }

        bool settingChanged = appliedRealGroundCastsShadowsUpClose != RealGroundCastsShadowsUpClose;
        if (newMaterialsArrived || settingChanged || zoomBand != appliedZoomBand)
            ApplyPassesFor(zoomBand);
    }

    protected override void OnStopRunning()
    {
        RestoreEveryPass();
    }

    protected override void OnDestroy()
    {
        RestoreEveryPass();
    }

    private bool ClassifyMaterialsNotSeenBefore(out bool someMaterialsUnresolved)
    {
        bool foundGatedMaterial = false;
        someMaterialsUnresolved = false;
        EntityManager.GetAllUniqueSharedComponentsManaged(renderMeshArrays);
        for (int arrayIndex = 0; arrayIndex < renderMeshArrays.Count; arrayIndex++)
        {
            UnityObjectRef<Material>[] materialReferences = renderMeshArrays[arrayIndex].MaterialReferences;
            if (materialReferences == null)
                continue;
            for (int materialIndex = 0; materialIndex < materialReferences.Length; materialIndex++)
            {
                if (classifiedMaterialReferences.Contains(materialReferences[materialIndex]))
                    continue;
                // A reference can resolve to nothing while its tile is still loading: leave it unclassified so a later scan retries.
                Material material = materialReferences[materialIndex];
                if (material == null || material.shader == null)
                {
                    someMaterialsUnresolved = true;
                    continue;
                }
                classifiedMaterialReferences.Add(materialReferences[materialIndex]);
                if (TryClassify(material, out GatedKind kind))
                {
                    kindByGatedMaterial[material] = kind;
                    foundGatedMaterial = true;
                }
            }
        }
        renderMeshArrays.Clear();
        return foundGatedMaterial;
    }

    private static bool TryClassify(Material material, out GatedKind kind)
    {
        kind = GatedKind.RealGround;
        string shaderName = material.shader.name;
        if (shaderName == RealGroundShaderName)
        {
            if (!material.HasProperty(StrategicProxyId))
                return false;
            kind = material.GetFloat(StrategicProxyId) < 0.5f ? GatedKind.RealGround : GatedKind.StandInGround;
            return true;
        }
        if (shaderName == CliffFaceShaderName || shaderName == CliffTransitionStripShaderName)
        {
            kind = GatedKind.CliffWall;
            return true;
        }
        if (shaderName == DecalShaderName)
        {
            kind = GatedKind.Decal;
            return true;
        }
        return false;
    }

    private static string[] PassNamesSwitchedOff(GatedKind kind, ZoomBand zoomBand)
    {
        if (zoomBand == ZoomBand.StandInCoversRealGround)
        {
            if (kind == GatedKind.RealGround) return AllGatedPassNames;
            if (kind == GatedKind.CliffWall) return ShadowOnlyPassNames;
            if (kind == GatedKind.Decal) return DecalPassNames;
            return NoPassNames;
        }
        if (RealGroundCastsShadowsUpClose)
            return NoPassNames;
        if (kind == GatedKind.RealGround)
            return ShadowOnlyPassNames;
        // The stand-in is invisible up close but still cast the same hills into every cascade (442k triangles).
        // It casts again from the first step of the zoom, so hill shadows grow in with it and do not pop at the hand-over.
        if (kind == GatedKind.StandInGround && zoomBand == ZoomBand.UpClose)
            return ShadowOnlyPassNames;
        return NoPassNames;
    }

    private void ApplyPassesFor(ZoomBand zoomBand)
    {
        foreach (KeyValuePair<Material, GatedKind> gated in kindByGatedMaterial)
        {
            Material material = gated.Key;
            if (material == null)
                continue;
            string[] passNamesSwitchedOff = PassNamesSwitchedOff(gated.Value, zoomBand);
            for (int passIndex = 0; passIndex < AllGatedPassNames.Length; passIndex++)
            {
                string passName = AllGatedPassNames[passIndex];
                bool wantedEnabled = System.Array.IndexOf(passNamesSwitchedOff, passName) < 0;
                if (material.GetShaderPassEnabled(passName) != wantedEnabled)
                    material.SetShaderPassEnabled(passName, wantedEnabled);
            }
        }
        appliedZoomBand = zoomBand;
        appliedRealGroundCastsShadowsUpClose = RealGroundCastsShadowsUpClose;
    }

    // The cached sun shadow rings are drawn outside the zoom bands: an inner ring wants the real ground and the walls casting,
    // an outer ring wants the stand-in casting, whatever the zoom is. RestorePassesAfterCachedShadowCapture puts the band back.
    public void ApplyShadowCasterPassesForCachedShadowCapture(bool realGroundAndWallsCast)
    {
        foreach (KeyValuePair<Material, GatedKind> gated in kindByGatedMaterial)
        {
            Material material = gated.Key;
            if (material == null || gated.Value == GatedKind.Decal)
                continue;
            bool wantedEnabled = gated.Value == GatedKind.StandInGround ? !realGroundAndWallsCast : realGroundAndWallsCast;
            if (material.GetShaderPassEnabled("ShadowCaster") != wantedEnabled)
                material.SetShaderPassEnabled("ShadowCaster", wantedEnabled);
        }
    }

    public void RestorePassesAfterCachedShadowCapture()
    {
        if (appliedZoomBand != ZoomBand.NothingApplied)
            ApplyPassesFor(appliedZoomBand);
    }

    // These are asset materials: a pass left off would survive Play mode in the Editor.
    private void RestoreEveryPass()
    {
        if (appliedZoomBand == ZoomBand.NothingApplied)
            return;

        foreach (KeyValuePair<Material, GatedKind> gated in kindByGatedMaterial)
        {
            Material material = gated.Key;
            if (material == null)
                continue;
            for (int passIndex = 0; passIndex < AllGatedPassNames.Length; passIndex++)
            {
                string passName = AllGatedPassNames[passIndex];
                if (!material.GetShaderPassEnabled(passName))
                    material.SetShaderPassEnabled(passName, true);
            }
        }
        appliedZoomBand = ZoomBand.NothingApplied;
    }
}
