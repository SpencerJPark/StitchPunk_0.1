// Painted/EdgeTuft  -  alpha-clipped grass/snow tuft cards hanging over cliff rims and rising at cliff feet.
// Vertex data: uv0 = card uv (v = 1 at the card top), uv1.x = atlas variant column 0..3, uv1.y = 0 rim card / 1 foot card.
// Atlas: 4 columns x 2 rows; TOP row = hanging rim tufts, BOTTOM row = rising foot tufts.

Shader "Painted/EdgeTuft"
{
    Properties
    {
        [MainTexture] _TuftAtlas ("Tuft atlas (4x2)", 2D) = "white" {}
        _Cutoff ("Alpha cutoff", Range(0, 1)) = 0.5
        _Tint ("Tint", Color) = (1, 1, 1, 1)

        [Header(Wind)]
        _WindBend ("Wind Bend (m at top)", Range(0, 0.5)) = 0.06
        _WindFrameRate ("Wind Frame Rate (0 = global)", Float) = 0

        [Header(Lighting)]
        _AmbientTint     ("Ambient tint", Color) = (1, 1, 1, 1)
        _ShadowStrength  ("Main light shadow strength", Range(0, 1)) = 0.6
        _NdotLInfluence  ("Main light N.L influence", Range(0, 1)) = 0.15
        _PointLightBoost ("Point light boost", Range(0, 4)) = 1
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "TransparentCutout"
            // Transparent range (2501): kept out of the depth copy, else the Roberts depth term inks every card's silhouette against the
            // wall behind it (round 9, Edges1 rim "white bars with dashed ink"). The art carries its own edges.
            "Queue" = "AlphaTest+51"
            "RenderPipeline" = "UniversalPipeline"
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _TuftAtlas_ST;
            float4 _Tint;
            float4 _AmbientTint;
            half   _Cutoff;
            half   _ShadowStrength;
            half   _NdotLInfluence;
            half   _PointLightBoost;
            float  _WindBend;
            float  _WindFrameRate;
        CBUFFER_END

        #include "Include/StitchWeather.hlsl"

        // Sways a card vertex along the wind direction, pinned at the card base (v = 0). Step phase hashes a 4 m cell, not the vertex: the
        // mesh carries no card root, and a per-vertex phase would tear a card across step frames.
        float3 TuftApplyWind(float3 positionWS, float cardV)
        {
            float2 phaseCell = floor(positionWS.xz * 0.25);
            float random01 = frac(sin(dot(phaseCell, float2(12.9898, 78.233))) * 43758.5453);
            float steppedTime = StitchSteppedTime(_Time.y, _WindFrameRate, random01);
            float gust = StitchWindAt(positionWS.xz, steppedTime);
            float2 windDirection = StitchWindDirection();
            positionWS.xz += windDirection * (gust * _WindBend * saturate(cardV));
            return positionWS;
        }

        TEXTURE2D(_TuftAtlas); SAMPLER(sampler_TuftAtlas);

        // Rim cards use the top half of the atlas (v 0.5..1), foot cards the bottom half (v 0..0.5).
        float2 TuftAtlasUv(float2 cardUv, float2 variantAndKind)
        {
            float rowOffset = (variantAndKind.y > 0.5) ? 0.0 : 0.5;
            return float2((variantAndKind.x + cardUv.x) / 4.0, rowOffset + cardUv.y * 0.5);
        }

        half SampleTuftAlpha(float2 atlasUv)
        {
            return SAMPLE_TEXTURE2D(_TuftAtlas, sampler_TuftAtlas, atlasUv).a;
        }
        ENDHLSL

        // ------------------------------------------------------------------------------------
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma multi_compile _ DOTS_INSTANCING_ON

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Include/PaintedGroundCore.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                float2 uv1        : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float2 atlasUv    : TEXCOORD2;
                half   fogFactor  : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.positionWS = TuftApplyWind(TransformObjectToWorld(IN.positionOS.xyz), IN.uv.y);
                OUT.positionCS = TransformWorldToHClip(OUT.positionWS);
                OUT.normalWS   = normalize(TransformObjectToWorldDir(IN.normalOS));
                OUT.atlasUv    = TuftAtlasUv(IN.uv, IN.uv1);
                OUT.fogFactor  = ComputeFogFactor(OUT.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN, bool isFrontFace : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                half4 texel = SAMPLE_TEXTURE2D(_TuftAtlas, sampler_TuftAtlas, IN.atlasUv);
                clip(texel.a - _Cutoff);

                // Half world up so tufts light like the ground they grow from.
                float3 cardNormalWS = normalize(IN.normalWS) * (isFrontFace ? 1 : -1);
                float3 normalWS = normalize(lerp(cardNormalWS, float3(0, 1, 0), 0.5));

                float3 albedo = StitchWetAlbedo(texel.rgb * _Tint.rgb, 0.0);

                float3 lighting;
                PaintedLighting_float(IN.positionWS, normalWS, GetNormalizedScreenSpaceUV(IN.positionCS), _AmbientTint.rgb,
                                      _ShadowStrength, _NdotLInfluence, _PointLightBoost, lighting);

                float3 colour = MixFog(albedo * lighting, IN.fogFactor);
                return half4((half3)colour, 1);
            }
            ENDHLSL
        }

        // ------------------------------------------------------------------------------------
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ DOTS_INSTANCING_ON
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                float2 uv1        : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 atlasUv    : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                float3 positionWS = TuftApplyWind(TransformObjectToWorld(IN.positionOS.xyz), IN.uv.y);
                float3 normalWS = normalize(TransformObjectToWorldDir(IN.normalOS));
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDirectionWS = normalize(_LightPosition - positionWS);
                #else
                    float3 lightDirectionWS = _LightDirection;
                #endif
                // Two-sided card: face the normal toward the light so the bias pushes away from it.
                normalWS *= sign(dot(normalWS, lightDirectionWS) + 1e-5);
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
                #if UNITY_REVERSED_Z
                    positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                OUT.positionCS = positionCS;
                OUT.atlasUv = TuftAtlasUv(IN.uv, IN.uv1);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                clip(SampleTuftAlpha(IN.atlasUv) - _Cutoff);
                return 0;
            }
            ENDHLSL
        }

        // ------------------------------------------------------------------------------------
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ DOTS_INSTANCING_ON

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
                float2 uv1        : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 atlasUv    : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.positionCS = TransformWorldToHClip(TuftApplyWind(TransformObjectToWorld(IN.positionOS.xyz), IN.uv.y));
                OUT.atlasUv =TuftAtlasUv(IN.uv, IN.uv1);
                return OUT;
            }

            half frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                clip(SampleTuftAlpha(IN.atlasUv) - _Cutoff);
                return IN.positionCS.z;
            }
            ENDHLSL
        }

        // ------------------------------------------------------------------------------------
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ DOTS_INSTANCING_ON

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                float2 uv1        : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half3  normalWS   : TEXCOORD0;
                float2 atlasUv    : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.positionCS = TransformWorldToHClip(TuftApplyWind(TransformObjectToWorld(IN.positionOS.xyz), IN.uv.y));
                OUT.normalWS   =normalize(lerp(normalize(TransformObjectToWorldDir(IN.normalOS)), float3(0, 1, 0), 0.5));
                OUT.atlasUv    = TuftAtlasUv(IN.uv, IN.uv1);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                clip(SampleTuftAlpha(IN.atlasUv) - _Cutoff);
                return half4(normalize(IN.normalWS), 0);
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
