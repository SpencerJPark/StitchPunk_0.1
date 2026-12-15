// Copyright (c) 2026 Spencer Park. All rights reserved.

// Editor-only preview of fused shape-set corners: the texture slice varies per vertex (TEXCOORD2.x).
Shader "Hidden/DotsAnimationToolkit/ShapeSetPreview"
{
    Properties
    {
        _MainTexArray ("Array", 2DArray) = "" {}
        _Cutoff ("Cutoff", Range(0, 1)) = 0.1
    }

    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" }

        Pass
        {
            Cull Off
            ZWrite On

            CGPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma require 2darray
            #include "UnityCG.cginc"

            UNITY_DECLARE_TEX2DARRAY(_MainTexArray);
            float _Cutoff;

            struct VertexInput
            {
                float4 position : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                float4 sliceData : TEXCOORD2;
            };

            struct VertexOutput
            {
                float4 clipPosition : SV_POSITION;
                float2 uv : TEXCOORD0;
                float slice : TEXCOORD1;
                float3 worldNormal : TEXCOORD2;
            };

            VertexOutput Vertex(VertexInput input)
            {
                VertexOutput output;
                output.clipPosition = UnityObjectToClipPos(input.position);
                output.uv = input.uv;
                output.slice = input.sliceData.x;
                output.worldNormal = UnityObjectToWorldNormal(input.normal);
                return output;
            }

            fixed4 Fragment(VertexOutput input) : SV_Target
            {
                fixed4 texel = UNITY_SAMPLE_TEX2DARRAY(_MainTexArray, float3(input.uv, round(input.slice)));
                clip(texel.a - _Cutoff);

                // abs() lights back faces the same as front faces, since the preview is double-sided.
                float lambert = abs(dot(normalize(input.worldNormal), normalize(float3(0.3, 0.6, -0.7))));
                float light = 0.55 + 0.45 * saturate(lambert);
                return fixed4(texel.rgb * light, 1);
            }
            ENDCG
        }
    }
}
