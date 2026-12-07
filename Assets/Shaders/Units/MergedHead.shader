// A whole head in one draw: every piece is a quad of one mesh, and UV1.x names its slot.
// Each slot reads its own texture array at a per-instance slice, so no art is repacked.
// Slots: 0 head, 1 hair, 2 ear, 3 nose, 4 facial hair, 5 mouth, 6 eyes, 7 eyebrows. Slice < 0 hides a slot.
Shader "StitchPunk/Units/MergedHead"
{
    Properties
    {
        [NoScaleOffset] _HeadSdfArray ("Head shape (SDF)", 2DArray) = "" {}
        [NoScaleOffset] _HairSdfArray ("Hair (SDF)", 2DArray) = "" {}
        [NoScaleOffset] _EarArray ("Ear", 2DArray) = "" {}
        [NoScaleOffset] _NoseArray ("Nose", 2DArray) = "" {}
        [NoScaleOffset] _FacialHairArray ("Facial hair", 2DArray) = "" {}
        [NoScaleOffset] _MouthArray ("Mouth", 2DArray) = "" {}
        [NoScaleOffset] _EyeArray ("Eyes", 2DArray) = "" {}
        [NoScaleOffset] _EyebrowArray ("Eyebrows", 2DArray) = "" {}

        _HeadSlicesA ("Slices: head, hair, ear, nose", Vector) = (0, 0, 0, 0)
        _HeadSlicesB ("Slices: facial hair, mouth, eyes, eyebrows", Vector) = (0, 0, 0, 0)
        _BaseColor ("Skin tint", Color) = (0.953, 0.820, 0.753, 1)
        _HairColor ("Hair tint", Color) = (0.129, 0.114, 0.114, 1)
        _SecondaryColor ("Head second layer (bloody mouth), alpha = strength", Color) = (0.6, 0.05, 0.05, 0)
        _TertiaryColor ("Head third layer, alpha = strength", Color) = (0.15, 0.3, 0.8, 0)
        _UseAltShape ("Hair alternate shape", Range(0, 1)) = 0
        _OutlineGrow ("SDF outline grow (texels)", Float) = 0

        _AmbientTint ("Ambient tint", Color) = (1, 1, 1, 1)
        _ShadowStrength ("Shadow strength", Range(0, 1)) = 0.6
        _NdotLInfluence ("N.L influence", Range(0, 1)) = 0.15
        _PointLightBoost ("Point light boost", Float) = 1
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" }
        Cull Back

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D_ARRAY(_HeadSdfArray);
        TEXTURE2D_ARRAY(_HairSdfArray);
        TEXTURE2D_ARRAY(_EarArray);
        TEXTURE2D_ARRAY(_NoseArray);
        TEXTURE2D_ARRAY(_FacialHairArray);
        TEXTURE2D_ARRAY(_MouthArray);
        TEXTURE2D_ARRAY(_EyeArray);
        TEXTURE2D_ARRAY(_EyebrowArray);
        SAMPLER(sampler_HeadSdfArray);
        SAMPLER(sampler_EarArray);

        CBUFFER_START(UnityPerMaterial)
            float4 _HeadSlicesA;
            float4 _HeadSlicesB;
            half4 _BaseColor;
            half4 _HairColor;
            half4 _SecondaryColor;
            half4 _TertiaryColor;
            float _UseAltShape;
            float _OutlineGrow;
            half4 _AmbientTint;
            float _ShadowStrength;
            float _NdotLInfluence;
            float _PointLightBoost;
        CBUFFER_END

        #ifdef UNITY_DOTS_INSTANCING_ENABLED
        UNITY_DOTS_INSTANCING_START(MaterialPropertyMetadata)
            UNITY_DOTS_INSTANCED_PROP(float4, _HeadSlicesA)
            UNITY_DOTS_INSTANCED_PROP(float4, _HeadSlicesB)
            UNITY_DOTS_INSTANCED_PROP(float4, _BaseColor)
            UNITY_DOTS_INSTANCED_PROP(float4, _HairColor)
            UNITY_DOTS_INSTANCED_PROP(float4, _SecondaryColor)
            UNITY_DOTS_INSTANCED_PROP(float4, _TertiaryColor)
            UNITY_DOTS_INSTANCED_PROP(float, _UseAltShape)
        UNITY_DOTS_INSTANCING_END(MaterialPropertyMetadata)
        #define _HeadSlicesA UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _HeadSlicesA)
        #define _HeadSlicesB UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _HeadSlicesB)
        #define _BaseColor UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _BaseColor)
        #define _HairColor UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _HairColor)
        #define _SecondaryColor UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _SecondaryColor)
        #define _TertiaryColor UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _TertiaryColor)
        #define _UseAltShape UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _UseAltShape)
        #endif

        // Must equal bakedSpreadTexels in Nodes/Sprite/SdfChannelSharpen.hlsl.
        static const float MergedHeadBakedSpreadTexels = 4.0;

        float4 SharpenDistanceSample(float4 distanceSample, float4 changePerPixel)
        {
            float thresholdShift = _OutlineGrow / (2.0 * MergedHeadBakedSpreadTexels);
            float4 edgeThreshold = float4(0.5 + thresholdShift, 0.5 + thresholdShift, 0.5 + thresholdShift, 0.5 - thresholdShift);
            return saturate((distanceSample - edgeThreshold) / max(changePerPixel, 0.0001) + 0.5);
        }

        // Returns colour before lighting and alpha. Same maths as the per-piece graphs:
        // head = sharpen + PackedChannelRecolor, hair = sharpen + PackedChannelSwitch, the rest = sample * tint.
        void SampleHeadSlot(float2 uv, float slotValue, out half3 color, out half alpha)
        {
            int slot = (int)round(slotValue);
            float4 slicesA = _HeadSlicesA;
            float4 slicesB = _HeadSlicesB;
            float slice = slot < 4 ? slicesA[slot] : slicesB[slot - 4];
            float2 uvDdx = ddx(uv);
            float2 uvDdy = ddy(uv);
            float4 texel = float4(0, 0, 0, 0);

            // Gradients are taken outside the branch so only one array is read per pixel.
            UNITY_BRANCH
            if (slot == 0) { texel = SAMPLE_TEXTURE2D_ARRAY_GRAD(_HeadSdfArray, sampler_HeadSdfArray, uv, slice, uvDdx, uvDdy); }
            else if (slot == 1) { texel = SAMPLE_TEXTURE2D_ARRAY_GRAD(_HairSdfArray, sampler_HeadSdfArray, uv, slice, uvDdx, uvDdy); }
            else if (slot == 2) { texel = SAMPLE_TEXTURE2D_ARRAY_GRAD(_EarArray, sampler_EarArray, uv, slice, uvDdx, uvDdy); }
            else if (slot == 3) { texel = SAMPLE_TEXTURE2D_ARRAY_GRAD(_NoseArray, sampler_EarArray, uv, slice, uvDdx, uvDdy); }
            else if (slot == 4) { texel = SAMPLE_TEXTURE2D_ARRAY_GRAD(_FacialHairArray, sampler_EarArray, uv, slice, uvDdx, uvDdy); }
            else if (slot == 5) { texel = SAMPLE_TEXTURE2D_ARRAY_GRAD(_MouthArray, sampler_EarArray, uv, slice, uvDdx, uvDdy); }
            else if (slot == 6) { texel = SAMPLE_TEXTURE2D_ARRAY_GRAD(_EyeArray, sampler_EarArray, uv, slice, uvDdx, uvDdy); }
            else { texel = SAMPLE_TEXTURE2D_ARRAY_GRAD(_EyebrowArray, sampler_EarArray, uv, slice, uvDdx, uvDdy); }

            float4 changePerPixel = fwidth(texel);
            half4 skinTint = _BaseColor;
            half4 hairTint = _HairColor;

            if (slot == 0)
            {
                float4 sharpened = SharpenDistanceSample(texel, changePerPixel);
                half4 secondLayer = _SecondaryColor;
                half4 thirdLayer = _TertiaryColor;
                half3 composite = skinTint.rgb * sharpened.r;
                composite = lerp(composite, secondLayer.rgb, sharpened.g * secondLayer.a);
                composite = lerp(composite, thirdLayer.rgb, sharpened.b * thirdLayer.a);
                color = composite;
                alpha = sharpened.a;
            }
            else if (slot == 1)
            {
                float4 sharpened = SharpenDistanceSample(texel, changePerPixel);
                float altBlend = saturate(_UseAltShape);
                color = hairTint.rgb * lerp(sharpened.r, sharpened.g, altBlend);
                alpha = lerp(sharpened.a, sharpened.b, altBlend);
            }
            else
            {
                half4 tint = half4(1, 1, 1, 1);
                if (slot == 2 || slot == 3) { tint = skinTint; }
                else if (slot == 4 || slot == 7) { tint = hairTint; }
                color = texel.rgb * tint.rgb;
                alpha = texel.a * tint.a;
            }

            if (slice < 0.0) { alpha = 0.0; }
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            AlphaToMask On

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
            #include "Assets/Shaders/Terrain/Include/PaintedGroundCore.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                float2 slot : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                nointerpolation float slot : TEXCOORD3;
                half fogFactor : TEXCOORD4;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.positionWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionCS = TransformWorldToHClip(OUT.positionWS);
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.uv = IN.uv;
                OUT.slot = IN.slot.x;
                OUT.fogFactor = ComputeFogFactor(OUT.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);
                half3 color;
                half alpha;
                SampleHeadSlot(IN.uv, IN.slot, color, alpha);
                clip(alpha - 0.5);

                // Eyes are drawn unshaded in the per-piece materials (shadow strength 0, N.L 0).
                bool isEyes = (int)round(IN.slot) == 6;
                float2 screenUV = GetNormalizedScreenSpaceUV(IN.positionCS);
                float3 lighting;
                PaintedLighting_float(IN.positionWS, normalize(IN.normalWS), screenUV, _AmbientTint.rgb,
                    isEyes ? 0.0 : _ShadowStrength, isEyes ? 0.0 : _NdotLInfluence, _PointLightBoost, lighting);
                half3 lit = color * lighting;
                lit = MixFog(lit, IN.fogFactor);
                return half4(lit, alpha);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ColorMask 0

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

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float2 slot : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; nointerpolation float slot : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };

            Varyings vert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                float3 positionWS = TransformObjectToWorld(IN.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(IN.normalOS);
            #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                float3 lightDirWS = normalize(_LightPosition - positionWS);
            #else
                float3 lightDirWS = _LightDirection;
            #endif
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirWS));
            #if UNITY_REVERSED_Z
                positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
            #else
                positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
            #endif
                OUT.positionCS = positionCS;
                OUT.uv = IN.uv;
                OUT.slot = IN.slot.x;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                half3 color;
                half alpha;
                SampleHeadSlot(IN.uv, IN.slot, color, alpha);
                clip(alpha - 0.5);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ DOTS_INSTANCING_ON

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; float2 slot : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; nointerpolation float slot : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = IN.uv;
                OUT.slot = IN.slot.x;
                return OUT;
            }

            half frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                half3 color;
                half alpha;
                SampleHeadSlot(IN.uv, IN.slot, color, alpha);
                clip(alpha - 0.5);
                return IN.positionCS.z;
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
