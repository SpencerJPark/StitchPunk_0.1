// Copyright (c) 2026 Spencer Park. All rights reserved.

// Editor-only preview of fused shape-set corners: the texture slice varies per vertex (TEXCOORD2.x).
Shader "Hidden/DotsAnimationToolkit/ShapeSetPreview"
{
    Properties
    {
        _MainTexArray ("Array", 2DArray) = "" {}
        _Cutoff ("Cutoff", Range(0, 1)) = 0.1
        _SliceReadMode ("Read Mode", Float) = 0
        _BaseColor ("Base Tint", Color) = (1, 1, 1, 1)
        _SecondaryColor ("Second Layer Tint", Color) = (1, 1, 1, 1)
        _TertiaryColor ("Third Layer Tint", Color) = (1, 1, 1, 1)
    }

    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Cull Off
            ZWrite On

            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma require 2darray
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.dotsanimationtoolkit/Shaders/Nodes/ToolkitSliceReadMode.hlsl"

            TEXTURE2D_ARRAY(_MainTexArray);
            SAMPLER(sampler_MainTexArray);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float4 _SecondaryColor;
                float4 _TertiaryColor;
                float _Cutoff;
                float _SliceReadMode;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                float4 sliceData : TEXCOORD2;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float slice : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                output.slice = input.sliceData.x;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                half4 texel = SAMPLE_TEXTURE2D_ARRAY(_MainTexArray, sampler_MainTexArray, input.uv, round(input.slice));
                float3 surfaceColour;
                float surfaceAlpha;
                ToolkitSliceReadMode(
                    texel, _SliceReadMode, _BaseColor, _SecondaryColor, _TertiaryColor, 0.0, surfaceColour, surfaceAlpha);
                clip(surfaceAlpha - _Cutoff);

                // abs() lights back faces the same as front faces, since the preview is double-sided.
                float lambert = abs(dot(normalize(input.normalWS), normalize(float3(0.3, 0.6, -0.7))));
                float light = 0.55 + 0.45 * saturate(lambert);
                return half4(surfaceColour * light, 1);
            }
            ENDHLSL
        }
    }
}
