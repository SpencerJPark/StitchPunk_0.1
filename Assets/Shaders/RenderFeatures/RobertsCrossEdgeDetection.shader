Shader "Custom/RobertsCrossOutline"
{
    Properties
    {
        _MainTex ("Main Texture", 2D) = "white" {}
        _OutlineColor ("Outline Color", Color) = (0, 0, 0, 1)
        _OutlineThickness ("Outline Thickness in pixels (only when the world width is 0)", Range(0.1, 10)) = 1.0
        _InkWidthMetres ("Ink width in the world (metres, 0 = fixed pixels)", Range(0, 0.1)) = 0.012
        _InkThinnestPixels ("Ink never thinner than (pixels)", Range(0, 2)) = 1
        _InkWidestPixels ("Ink never wider than (pixels)", Range(2, 32)) = 16
        _RobertsCrossMultiplier ("Edge Sensitivity", Range(0.1, 10)) = 1.0
        _DepthThreshold ("Depth Threshold", Range(0, 1)) = 0.1
        _NormalThreshold ("Normal Threshold", Range(0, 1)) = 0.3
    }
    
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        
        Pass
        {
            Name "RobertsCrossOutline"
            
            ZWrite Off
            ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Off
            
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            
            TEXTURE2D(_NormalsTexture);
            
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_TexelSize;
                float4 _OutlineColor;
                float _OutlineThickness;
                float _InkWidthMetres;
                float _InkThinnestPixels;
                float _InkWidestPixels;
                float _RobertsCrossMultiplier;
                float _DepthThreshold;
                float _NormalThreshold;
            CBUFFER_END

            // Global from StrategicRigDriver: 0 = full outline, 1 = gone (zoomed out). Fading instead of toggling the feature avoids a pop.
            float _ZoomOutlineSuppression;
            
            // One ink width for the whole world (metres). The 2D art carries the same width: unit head sheets bake about 12 mm, wheat cards 11 mm.
            // 0 falls back to the old fixed line of _OutlineThickness pixels.
            static const float DiagonalStep = 0.70710678;
            static const float2 RingDirections[8] =
            {
                float2(1.0, 0.0), float2(-1.0, 0.0), float2(0.0, 1.0), float2(0.0, -1.0),
                float2(DiagonalStep, DiagonalStep), float2(-DiagonalStep, -DiagonalStep),
                float2(DiagonalStep, -DiagonalStep), float2(-DiagonalStep, DiagonalStep)
            };

            float4 SampleNormalAndInkMask(float2 uv)
            {
                return SAMPLE_TEXTURE2D_LOD(_NormalsTexture, sampler_PointClamp, uv, 0);
            }

            float InkWidthInPixels(float rawDepth, float screenHeightPixels)
            {
                if (_InkWidthMetres <= 0.0)
                    return _OutlineThickness;

                // unity_CameraProjection._m11 is cot(half the vertical field of view); orthographic height comes from unity_OrthoParams.
                float eyeDepth = LinearEyeDepth(rawDepth, _ZBufferParams);
                float viewHeightMetres = unity_OrthoParams.w > 0.5
                    ? 2.0 * unity_OrthoParams.y
                    : 2.0 * eyeDepth / abs(unity_CameraProjection._m11);
                // The floor keeps far-away ink readable, the way a wheat card's line never drops under a pixel.
                return clamp(_InkWidthMetres * screenHeightPixels / max(viewHeightMetres, 0.0001), _InkThinnestPixels, _InkWidestPixels);
            }

            // x = edge strength of a ring of eight taps around the pixel (an edge closer than the radius crosses a tap), y = strongest ink mask on the ring.
            float2 RingEdgeAndInkMask(float2 uv, float2 texelSize, float radiusPixels, float3 centreNormal, float centreLinearDepth)
            {
                float strongestNormalChange = 0.0;
                float strongestDepthChange = 0.0;
                float strongestInkMask = 0.0;
                for (int tap = 0; tap < 8; tap++)
                {
                    float2 tapUv = uv + RingDirections[tap] * radiusPixels * texelSize;
                    float4 tapNormalAndMask = SampleNormalAndInkMask(tapUv);
                    float3 normalChange = (tapNormalAndMask.rgb * 2.0 - 1.0) - centreNormal;
                    strongestNormalChange = max(strongestNormalChange, dot(normalChange, normalChange));
                    strongestInkMask = max(strongestInkMask, tapNormalAndMask.a);
                    // Depth edges only ever fire across a gap of a tenth of the far plane, so the four axis taps are enough.
                    if (tap < 4)
                        strongestDepthChange = max(strongestDepthChange, abs(Linear01Depth(SampleSceneDepth(tapUv), _ZBufferParams) - centreLinearDepth));
                }

                // The old 2 x 2 Roberts Cross read a straight edge on both diagonals, so its response was root two times one difference.
                float normalEdge = smoothstep(_NormalThreshold, _NormalThreshold + 0.1, sqrt(2.0 * strongestNormalChange));
                float depthEdge = smoothstep(_DepthThreshold, _DepthThreshold + 0.01, sqrt(2.0) * strongestDepthChange);
                return float2(saturate((depthEdge + normalEdge) * _RobertsCrossMultiplier), strongestInkMask);
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.texcoord;
                float2 texelSize = _MainTex_TexelSize.xy;

                float4 sceneColor = SAMPLE_TEXTURE2D(_BlitTexture, sampler_LinearClamp, uv);

                float rawDepth = SampleSceneDepth(uv);
                float centreLinearDepth = Linear01Depth(rawDepth, _ZBufferParams);
                float4 centreNormalAndMask = SampleNormalAndInkMask(uv);
                float3 centreNormal = centreNormalAndMask.rgb * 2.0 - 1.0;

                // The line is centred on the edge, half its width either side. Whole pixels inside the half width are solid;
                // the next pixel out takes the fractional rest, so the line widens smoothly as the camera closes in and fades as it pulls away.
                float halfWidthPixels = 0.5 * InkWidthInPixels(rawDepth, _MainTex_TexelSize.w);
                float solidRadiusPixels = floor(halfWidthPixels);
                float fringeCoverage = halfWidthPixels - solidRadiusPixels;

                float2 fringe = RingEdgeAndInkMask(uv, texelSize, solidRadiusPixels + 1.0, centreNormal, centreLinearDepth);
                float edge = fringe.x * fringeCoverage;
                float inkMask = max(centreNormalAndMask.a, fringe.y);

                UNITY_BRANCH
                if (solidRadiusPixels >= 1.0)
                {
                    float2 solid = RingEdgeAndInkMask(uv, texelSize, solidRadiusPixels, centreNormal, centreLinearDepth);
                    edge = max(edge, solid.x);
                    inkMask = max(inkMask, solid.y);

                    // A wide ring steps over anything thinner than its radius (spokes, planks), so a half-radius ring fills the hole it would leave.
                    UNITY_BRANCH
                    if (solidRadiusPixels >= 3.0)
                    {
                        float2 inner = RingEdgeAndInkMask(uv, texelSize, floor(solidRadiusPixels * 0.5), centreNormal, centreLinearDepth);
                        edge = max(edge, inner.x);
                        inkMask = max(inkMask, inner.y);
                    }
                }

                // Only ink where there is outlined geometry (or next to it).
                edge *= inkMask;

                return lerp(sceneColor, _OutlineColor, edge * _OutlineColor.a * (1.0 - _ZoomOutlineSuppression));
            }
            ENDHLSL
        }
    }
}