// One quad draws the whole bar: fill colour left of _HealthFill, background colour right of it.
// _HealthFill is per instance (HealthBarFill component), so every bar shares one material and batch.
Shader "StitchPunk/UI/HealthBarOverlay"
{
    Properties
    {
        _FillColor ("Fill colour", Color) = (0.66, 0.05, 0.05, 1)
        _BackgroundColor ("Background colour", Color) = (0.14, 0.12, 0.12, 1)
        _HealthFill ("Health fill (0..1)", Range(0, 1)) = 1
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
        }

        Pass
        {
            Name "Unlit"
            Tags { "LightMode" = "UniversalForward" }
            // Transparent queue: an opaque pass with no depth-only pass is rejected by the depth prepass.
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ DOTS_INSTANCING_ON

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _FillColor;
                half4 _BackgroundColor;
                float _HealthFill;
            CBUFFER_END

            #ifdef UNITY_DOTS_INSTANCING_ENABLED
            UNITY_DOTS_INSTANCING_START(MaterialPropertyMetadata)
                UNITY_DOTS_INSTANCED_PROP(float, _HealthFill)
            UNITY_DOTS_INSTANCING_END(MaterialPropertyMetadata)
            #define _HealthFill UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _HealthFill)
            #endif

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = IN.uv;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);
                float fill = saturate(_HealthFill);
                return IN.uv.x <= fill ? _FillColor : _BackgroundColor;
            }
            ENDHLSL
        }
    }
}
