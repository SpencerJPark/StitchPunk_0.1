// ToolkitVatBoneSkinPoseRow — VAT Bone Skin plus the pose-row read a merged unit uses while it
// ragdolls or lies dead: Pose Row >= 0 takes every bone matrix from that row of the global
// _ToolkitPoseRowTex, and the baked animation is ignored. VERTEX STAGE ONLY.
//
// VAT Enabled below 0.5 returns the position untouched, so one graph can draw both a layered
// piece (no bone data) and a merged group mesh.

#include "ShaderApiReflectionSupport.hlsl"
#include "Packages/com.dotsanimationtoolkit/Shaders/Includes/ToolkitVat.hlsl"

///<funchints>
///     <sg:ProviderKey>DotsAnimationToolkit.ToolkitVatBoneSkinPoseRow</sg:ProviderKey>
///     <sg:DisplayName>VAT Bone Skin (Pose Row)</sg:DisplayName>
///     <sg:SearchCategory>DOTS Animation Toolkit</sg:SearchCategory>
///</funchints>
///<paramhints name = "vatTexture">
///     <sg:DisplayName>VAT Texture</sg:DisplayName>
///</paramhints>
///<paramhints name = "vatSampler">
///     <sg:DisplayName>VAT Sampler</sg:DisplayName>
///</paramhints>
///<paramhints name = "positionOS">
///     <sg:DisplayName>Position (Object)</sg:DisplayName>
///</paramhints>
///<paramhints name = "boneIndices">
///     <sg:DisplayName>Bone Indices</sg:DisplayName>
///</paramhints>
///<paramhints name = "boneWeights">
///     <sg:DisplayName>Bone Weights</sg:DisplayName>
///</paramhints>
///<paramhints name = "globalFrameA">
///     <sg:DisplayName>Frame A</sg:DisplayName>
///     <sg:Default>0</sg:Default>
///</paramhints>
///<paramhints name = "globalFrameB">
///     <sg:DisplayName>Frame B</sg:DisplayName>
///     <sg:Default>0</sg:Default>
///</paramhints>
///<paramhints name = "blendWeight">
///     <sg:DisplayName>Blend Weight</sg:DisplayName>
///     <sg:Range>0, 1</sg:Range>
///     <sg:Default>0</sg:Default>
///</paramhints>
///<paramhints name = "vatTexelParams">
///     <sg:DisplayName>Texel Params</sg:DisplayName>
///</paramhints>
///<paramhints name = "poseRow">
///     <sg:DisplayName>Pose Row</sg:DisplayName>
///     <sg:Default>-1</sg:Default>
///</paramhints>
///<paramhints name = "boneColumn">
///     <sg:DisplayName>Bone Column</sg:DisplayName>
///     <sg:Default>0</sg:Default>
///</paramhints>
///<paramhints name = "vatEnabled">
///     <sg:DisplayName>VAT Enabled</sg:DisplayName>
///     <sg:Default>1</sg:Default>
///</paramhints>
UNITY_EXPORT_REFLECTION
void ToolkitVatBoneSkinPoseRow(
    UnityTexture2D vatTexture,
    UnitySamplerState vatSampler,
    float3 positionOS,
    float4 boneIndices,
    float4 boneWeights,
    float globalFrameA,
    float globalFrameB,
    float blendWeight,
    float4 vatTexelParams,
    float poseRow,
    float boneColumn,
    float vatEnabled,
    out float3 skinnedPositionOS)
{
#if defined(SHADERGRAPH_PREVIEW)
    skinnedPositionOS = positionOS;
#else
    // One graph serves layered pieces and merged meshes; a layered piece has no bone data and must pass through.
    if (vatEnabled < 0.5)
    {
        skinnedPositionOS = positionOS;
        return;
    }

    // The pose-row texture is the global _ToolkitPoseRowTex, so it is not a node input.
    skinnedPositionOS = VatBoneSkinWithPoseRow(
        vatTexture.tex,
        vatSampler.samplerstate,
        positionOS,
        boneIndices,
        boneWeights,
        globalFrameA,
        globalFrameB,
        blendWeight,
        vatTexelParams,
        _ToolkitPoseRowTex,
        float4(0.0, 0.0, 0.0, 0.0), // the row read uses Load, so it needs no texel size
        poseRow,
        boneColumn);
#endif
}
