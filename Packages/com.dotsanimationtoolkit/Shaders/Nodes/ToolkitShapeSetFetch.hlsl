// ToolkitShapeSetFetch — places one corner of a shape set's template mesh for this instance's shape.
//
// Wire UV1 into Corner Channel, the outputs into the Position, Normal and Tangent blocks, and carry
// Shape UV and Shape Slice to the fragment stage through custom interpolators. VERTEX STAGE ONLY.
//
// Shape Slice already includes Image Index (the instance's paint offset) and the part's own frame
// offset, so round it and sample the array with it.

#include "ShaderApiReflectionSupport.hlsl"
#include "Packages/com.dotsanimationtoolkit/Shaders/Includes/ToolkitShapeSet.hlsl"

///<funchints>
///     <sg:ProviderKey>DotsAnimationToolkit.ToolkitShapeSetFetch</sg:ProviderKey>
///     <sg:DisplayName>Shape Set Fetch</sg:DisplayName>
///     <sg:SearchCategory>DOTS Animation Toolkit</sg:SearchCategory>
///</funchints>
///<paramhints name = "shapeTable">
///     <sg:DisplayName>Shape Table</sg:DisplayName>
///</paramhints>
///<paramhints name = "shapeTableParams">
///     <sg:DisplayName>Shape Table Params</sg:DisplayName>
///</paramhints>
///<paramhints name = "cornerChannel">
///     <sg:DisplayName>Corner Channel (UV1)</sg:DisplayName>
///</paramhints>
///<paramhints name = "shapeIndexA">
///     <sg:DisplayName>Shape Index</sg:DisplayName>
///     <sg:Default>0</sg:Default>
///</paramhints>
///<paramhints name = "shapeIndexB">
///     <sg:DisplayName>Shape Index B</sg:DisplayName>
///     <sg:Default>0</sg:Default>
///</paramhints>
///<paramhints name = "shapeBlend">
///     <sg:DisplayName>Shape Blend</sg:DisplayName>
///     <sg:Default>0</sg:Default>
///</paramhints>
///<paramhints name = "imageIndex">
///     <sg:DisplayName>Image Index</sg:DisplayName>
///     <sg:Default>0</sg:Default>
///</paramhints>
///<paramhints name = "poseRow">
///     <sg:DisplayName>Pose Row</sg:DisplayName>
///     <sg:Default>-1</sg:Default>
///</paramhints>
///<paramhints name = "partFramesA">
///     <sg:DisplayName>Part Frames A</sg:DisplayName>
///</paramhints>
///<paramhints name = "partFramesB">
///     <sg:DisplayName>Part Frames B</sg:DisplayName>
///</paramhints>
///<paramhints name = "partFramesC">
///     <sg:DisplayName>Part Frames C</sg:DisplayName>
///</paramhints>
///<paramhints name = "partFramesD">
///     <sg:DisplayName>Part Frames D</sg:DisplayName>
///</paramhints>
UNITY_EXPORT_REFLECTION
void ToolkitShapeSetFetch(
    UnityTexture2D shapeTable,
    float4 shapeTableParams,
    float4 cornerChannel,
    float shapeIndexA,
    float shapeIndexB,
    float shapeBlend,
    float imageIndex,
    float poseRow,
    float4 partFramesA,
    float4 partFramesB,
    float4 partFramesC,
    float4 partFramesD,
    out float3 shapePositionOS,
    out float3 shapeNormalOS,
    out float3 shapeTangentOS,
    out float2 shapeUV,
    out float shapeSlice)
{
#if defined(SHADERGRAPH_PREVIEW)
    shapePositionOS = float3(0.0, 0.0, 0.0);
    shapeNormalOS = float3(0.0, 0.0, -1.0);
    shapeTangentOS = float3(-1.0, 0.0, 0.0);
    shapeUV = float2(0.0, 0.0);
    shapeSlice = 0.0;
#else
    ToolkitShapeSetCorner corner = ToolkitShapeSetFetchCorner(
        shapeTable.tex, shapeTableParams, cornerChannel.x, shapeIndexA, shapeIndexB, shapeBlend, poseRow);

    shapePositionOS = corner.positionOS;
    shapeNormalOS = corner.normalOS;
    shapeTangentOS = ToolkitShapeSetTangent(corner.normalOS);
    shapeUV = corner.uv;
    shapeSlice = corner.slice + round(imageIndex)
        + ToolkitShapeSetPartFrame(corner.partId, partFramesA, partFramesB, partFramesC, partFramesD);
#endif
}
