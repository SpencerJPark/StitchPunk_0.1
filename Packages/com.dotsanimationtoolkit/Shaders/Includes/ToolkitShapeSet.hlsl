#ifndef DOTS_ANIMATION_TOOLKIT_SHAPE_SET_INCLUDED
#define DOTS_ANIMATION_TOOLKIT_SHAPE_SET_INCLUDED

// =====================================================================================
// DOTS Animation Toolkit — shape sets: many fused shapes, one template mesh, one draw.
//
// The template mesh is a plain triangle list whose corners carry only their own index (UV1.x).
// Where a corner sits, what it samples and which piece it belongs to come from the shape table,
// so one per-instance number (_ShapeIndex) changes the whole mesh without leaving the batch.
//
// TABLE LAYOUT (must match ShapeSetTableMath on the CPU):
//   Shape s owns `rowsPerShape` consecutive rows. Corner c takes three texels, elements c*3 + k:
//     k = 0  position xyz, part id
//     k = 1  uv xy, array slice
//     k = 2  normal xyz
//   Element e sits at column e % width, row s * rowsPerShape + e / width.
//   shapeTableParams = (width, height, rowsPerShape, elementsPerShape).
//
// Includes ToolkitVat.hlsl for the pose-row texture: part bones and merged rigs share it.
// =====================================================================================

#include "Packages/com.dotsanimationtoolkit/Shaders/Includes/ToolkitVat.hlsl"

#define TOOLKIT_SHAPE_SET_TEXELS_PER_CORNER 3
#define TOOLKIT_SHAPE_SET_PART_FRAME_COUNT 16

struct ToolkitShapeSetCorner
{
    float3 positionOS;
    float3 normalOS;
    float2 uv;
    float slice;
    int partId;
};

int3 ToolkitShapeSetTexel(int cornerIndex, int texelInCorner, int shapeIndex, float4 shapeTableParams)
{
    uint width = (uint)max(shapeTableParams.x, 1.0);
    uint elementIndex = (uint)(cornerIndex * TOOLKIT_SHAPE_SET_TEXELS_PER_CORNER + texelInCorner);
    uint row = (uint)shapeIndex * (uint)(shapeTableParams.z + 0.5) + elementIndex / width;
    return int3((int)(elementIndex % width), (int)row, 0);
}

ToolkitShapeSetCorner ToolkitShapeSetReadCorner(
    Texture2D shapeTable, int cornerIndex, int shapeIndex, float4 shapeTableParams)
{
    float4 positionTexel = shapeTable.Load(ToolkitShapeSetTexel(cornerIndex, 0, shapeIndex, shapeTableParams));
    float4 uvTexel = shapeTable.Load(ToolkitShapeSetTexel(cornerIndex, 1, shapeIndex, shapeTableParams));
    float4 normalTexel = shapeTable.Load(ToolkitShapeSetTexel(cornerIndex, 2, shapeIndex, shapeTableParams));

    ToolkitShapeSetCorner corner;
    corner.positionOS = positionTexel.xyz;
    corner.partId = (int)(positionTexel.w + 0.5);
    corner.uv = uvTexel.xy;
    corner.slice = uvTexel.z;
    corner.normalOS = normalTexel.xyz;
    return corner;
}

// Part id = bone index in the instance's pose row. A negative pose row leaves the corner at rest.
void ToolkitShapeSetApplyPartBone(inout ToolkitShapeSetCorner corner, float poseRow)
{
    if (poseRow >= 0.0)
    {
        float3x4 partMatrix = ToolkitVatReadPoseRowBoneMatrix(
            _ToolkitPoseRowTex, float4(0.0, 0.0, 0.0, 0.0), poseRow, 0.0, (float)corner.partId);
        corner.positionOS = mul(partMatrix, float4(corner.positionOS, 1.0));
        corner.normalOS = mul((float3x3)partMatrix, corner.normalOS);
    }
}

float ToolkitShapeSetPartFrame(
    int partId, float4 partFramesA, float4 partFramesB, float4 partFramesC, float4 partFramesD)
{
    float4 partFrames = partId < 8
        ? (partId < 4 ? partFramesA : partFramesB)
        : (partId < 12 ? partFramesC : partFramesD);
    return partId < TOOLKIT_SHAPE_SET_PART_FRAME_COUNT ? round(partFrames[partId & 3]) : 0.0;
}

// Positions and normals blend; uv and slice switch from A to B at halfway, so one texture read is enough.
// Each shape's corner follows its own part's bone before the blend.
ToolkitShapeSetCorner ToolkitShapeSetFetchCorner(
    Texture2D shapeTable, float4 shapeTableParams, float cornerChannel,
    float shapeIndexA, float shapeIndexB, float shapeBlend, float poseRow)
{
    int cornerIndex = (int)(cornerChannel + 0.5);
    ToolkitShapeSetCorner corner = ToolkitShapeSetReadCorner(
        shapeTable, cornerIndex, (int)(shapeIndexA + 0.5), shapeTableParams);
    ToolkitShapeSetApplyPartBone(corner, poseRow);

    float blend = saturate(shapeBlend);
    if (blend > 0.0)
    {
        ToolkitShapeSetCorner cornerB = ToolkitShapeSetReadCorner(
            shapeTable, cornerIndex, (int)(shapeIndexB + 0.5), shapeTableParams);
        ToolkitShapeSetApplyPartBone(cornerB, poseRow);

        corner.positionOS = lerp(corner.positionOS, cornerB.positionOS, blend);
        corner.normalOS = lerp(corner.normalOS, cornerB.normalOS, blend);
        if (blend >= 0.5)
        {
            corner.uv = cornerB.uv;
            corner.slice = cornerB.slice;
            corner.partId = cornerB.partId;
        }
    }

    // Opposite normals cancel halfway through a blend; face the viewer rather than return NaN.
    float normalLengthSquared = dot(corner.normalOS, corner.normalOS);
    corner.normalOS = normalLengthSquared > 1e-8
        ? corner.normalOS * rsqrt(normalLengthSquared)
        : float3(0.0, 0.0, -1.0);
    return corner;
}

// Any unit vector across the normal: the template mesh has no tangents, and a lit pass needs one that is not zero.
float3 ToolkitShapeSetTangent(float3 normalOS)
{
    float3 reference = abs(normalOS.y) < 0.99 ? float3(0.0, 1.0, 0.0) : float3(1.0, 0.0, 0.0);
    return normalize(cross(reference, normalOS));
}

#endif // DOTS_ANIMATION_TOOLKIT_SHAPE_SET_INCLUDED
