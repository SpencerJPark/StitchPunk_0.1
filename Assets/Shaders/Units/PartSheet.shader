// A character part object in one draw. The mesh is N unit quads; UV1.x names the quad's slot.
// Where a slot sits in each drawn view, and which sheet it reads, come from a small table texture
// written by PartSheetBuilder, so a facing change is one per-instance number and no mesh change.
// Slice rule (C# mirror: PartSheetSet.SliceFor): variant * layersPerVariant + frame * drawingsPerVariant + drawing.
Shader "StitchPunk/Units/PartSheet"
{
    Properties
    {
        [NoScaleOffset] _Sheet0 ("Sheet 0", 2DArray) = "" {}
        [NoScaleOffset] _Sheet1 ("Sheet 1", 2DArray) = "" {}
        [NoScaleOffset] _Sheet2 ("Sheet 2", 2DArray) = "" {}
        [NoScaleOffset] _Sheet3 ("Sheet 3", 2DArray) = "" {}
        [NoScaleOffset] _Sheet4 ("Sheet 4", 2DArray) = "" {}
        [NoScaleOffset] _Sheet5 ("Sheet 5", 2DArray) = "" {}
        [NoScaleOffset] _Sheet6 ("Sheet 6", 2DArray) = "" {}
        [NoScaleOffset] _Sheet7 ("Sheet 7", 2DArray) = "" {}
        [NoScaleOffset] _SlotLayoutTable ("Slot layout table (built, do not edit)", 2D) = "black" {}

        _SlotVariantsA ("Variants: slots 0-3 (-1 hides)", Vector) = (0, 0, 0, 0)
        _SlotVariantsB ("Variants: slots 4-7", Vector) = (0, 0, 0, 0)
        _SlotVariantsC ("Variants: slots 8-11", Vector) = (0, 0, 0, 0)
        _SlotVariantsD ("Variants: slots 12-15", Vector) = (0, 0, 0, 0)
        _SlotFramesA ("Frames: slots 0-3", Vector) = (0, 0, 0, 0)
        _SlotFramesB ("Frames: slots 4-7", Vector) = (0, 0, 0, 0)
        _SlotFramesC ("Frames: slots 8-11", Vector) = (0, 0, 0, 0)
        _SlotFramesD ("Frames: slots 12-15", Vector) = (0, 0, 0, 0)
        _PartView ("x = drawn view, y = mirror sign (1 or -1)", Vector) = (0, 1, 0, 0)

        _BaseColor ("Skin tint", Color) = (0.953, 0.820, 0.753, 1)
        _HairColor ("Hair tint", Color) = (0.129, 0.114, 0.114, 1)
        _AccentColor ("Accent tint", Color) = (1, 1, 1, 1)
        _SecondaryColor ("Second layer (bloody mouth), alpha = strength", Color) = (0.6, 0.05, 0.05, 0)
        _TertiaryColor ("Third layer, alpha = strength", Color) = (0.15, 0.3, 0.8, 0)
        _UseAltShape ("Switch sheets: alternate shape", Range(0, 1)) = 0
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

        TEXTURE2D_ARRAY(_Sheet0); SAMPLER(sampler_Sheet0);
        TEXTURE2D_ARRAY(_Sheet1); SAMPLER(sampler_Sheet1);
        TEXTURE2D_ARRAY(_Sheet2); SAMPLER(sampler_Sheet2);
        TEXTURE2D_ARRAY(_Sheet3); SAMPLER(sampler_Sheet3);
        TEXTURE2D_ARRAY(_Sheet4); SAMPLER(sampler_Sheet4);
        TEXTURE2D_ARRAY(_Sheet5); SAMPLER(sampler_Sheet5);
        TEXTURE2D_ARRAY(_Sheet6); SAMPLER(sampler_Sheet6);
        TEXTURE2D_ARRAY(_Sheet7); SAMPLER(sampler_Sheet7);
        TEXTURE2D(_SlotLayoutTable);

        CBUFFER_START(UnityPerMaterial)
            float4 _SlotVariantsA;
            float4 _SlotVariantsB;
            float4 _SlotVariantsC;
            float4 _SlotVariantsD;
            float4 _SlotFramesA;
            float4 _SlotFramesB;
            float4 _SlotFramesC;
            float4 _SlotFramesD;
            float4 _PartView;
            half4 _BaseColor;
            half4 _HairColor;
            half4 _AccentColor;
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
            UNITY_DOTS_INSTANCED_PROP(float4, _SlotVariantsA)
            UNITY_DOTS_INSTANCED_PROP(float4, _SlotVariantsB)
            UNITY_DOTS_INSTANCED_PROP(float4, _SlotVariantsC)
            UNITY_DOTS_INSTANCED_PROP(float4, _SlotVariantsD)
            UNITY_DOTS_INSTANCED_PROP(float4, _SlotFramesA)
            UNITY_DOTS_INSTANCED_PROP(float4, _SlotFramesB)
            UNITY_DOTS_INSTANCED_PROP(float4, _SlotFramesC)
            UNITY_DOTS_INSTANCED_PROP(float4, _SlotFramesD)
            UNITY_DOTS_INSTANCED_PROP(float4, _PartView)
            UNITY_DOTS_INSTANCED_PROP(float4, _BaseColor)
            UNITY_DOTS_INSTANCED_PROP(float4, _HairColor)
            UNITY_DOTS_INSTANCED_PROP(float4, _AccentColor)
            UNITY_DOTS_INSTANCED_PROP(float4, _SecondaryColor)
            UNITY_DOTS_INSTANCED_PROP(float4, _TertiaryColor)
            UNITY_DOTS_INSTANCED_PROP(float, _UseAltShape)
        UNITY_DOTS_INSTANCING_END(MaterialPropertyMetadata)
        #define _SlotVariantsA UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _SlotVariantsA)
        #define _SlotVariantsB UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _SlotVariantsB)
        #define _SlotVariantsC UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _SlotVariantsC)
        #define _SlotVariantsD UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _SlotVariantsD)
        #define _SlotFramesA UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _SlotFramesA)
        #define _SlotFramesB UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _SlotFramesB)
        #define _SlotFramesC UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _SlotFramesC)
        #define _SlotFramesD UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _SlotFramesD)
        #define _PartView UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _PartView)
        #define _BaseColor UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _BaseColor)
        #define _HairColor UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _HairColor)
        #define _AccentColor UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _AccentColor)
        #define _SecondaryColor UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _SecondaryColor)
        #define _TertiaryColor UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _TertiaryColor)
        #define _UseAltShape UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _UseAltShape)
        #endif

        // Table rows, one column a slot. Must match PartSheetLayoutTable in PartSheetSet.cs.
        // Row 0: sheet, kind, tint role, lit. Row 1: layers per variant, drawings per variant, casts no shadow.
        // Row 2 + 2 * view: centre xy, size xy (negative width = flipped).
        // Row 3 + 2 * view: depth, drawing, turn in radians.
        static const int PartSheetFirstViewRow = 2;
        static const int PartSheetKindColour = 0;
        static const int PartSheetKindSdfRecolor = 1;
        static const int PartSheetKindSdfSwitch = 2;
        static const int PartSheetTintSkin = 1;
        static const int PartSheetTintHair = 2;
        static const int PartSheetTintAccent = 3;
        static const int PartSheetTintSecond = 4;

        // Must equal bakedSpreadTexels in Nodes/Sprite/SdfChannelSharpen.hlsl.
        static const float PartSheetBakedSpreadTexels = 4.0;

        float SlotValue(float4 groupA, float4 groupB, float4 groupC, float4 groupD, int slot)
        {
            float4 group = slot < 8 ? (slot < 4 ? groupA : groupB) : (slot < 12 ? groupC : groupD);
            return group[slot & 3];
        }

        // Places one corner of a slot's quad for this instance's view. slotConstants = sheet, kind, tint role, lit.
        void PlacePartQuad(float3 cornerOS, float2 cornerUV, float slotCoordinate,
            out float3 placedOS, out float2 placedUV, out float4 slotConstants, out float slice)
        {
            int slot = (int)round(slotCoordinate);
            float4 partView = _PartView;
            int drawnView = (int)round(partView.x);
            float mirrorSign = partView.y < 0.0 ? -1.0 : 1.0;

            slotConstants = LOAD_TEXTURE2D_LOD(_SlotLayoutTable, int2(slot, 0), 0);
            float4 slotBlock = LOAD_TEXTURE2D_LOD(_SlotLayoutTable, int2(slot, 1), 0);
            float4 poseRect = LOAD_TEXTURE2D_LOD(_SlotLayoutTable, int2(slot, PartSheetFirstViewRow + 2 * drawnView), 0);
            float4 poseExtra = LOAD_TEXTURE2D_LOD(_SlotLayoutTable, int2(slot, PartSheetFirstViewRow + 2 * drawnView + 1), 0);

            float variant = SlotValue(_SlotVariantsA, _SlotVariantsB, _SlotVariantsC, _SlotVariantsD, slot);
            float frame = SlotValue(_SlotFramesA, _SlotFramesB, _SlotFramesC, _SlotFramesD, slot);
            slice = round(variant) * slotBlock.x + round(frame) * slotBlock.y + poseExtra.y;

            // The centre is mirrored, the corner offset is not, so the winding survives Cull Back.
            // A negative variant is an empty slot (no mustache). A mirrored facing turns the quad the other way.
            float2 quadSize = variant < 0.0 ? float2(0.0, 0.0) : abs(poseRect.zw);
            float2 cornerOffset = cornerOS.xy * quadSize;
            float turnSine;
            float turnCosine;
            sincos(poseExtra.z * mirrorSign, turnSine, turnCosine);
            float2 turnedOffset = float2(
                cornerOffset.x * turnCosine - cornerOffset.y * turnSine,
                cornerOffset.x * turnSine + cornerOffset.y * turnCosine);
            placedOS = float3(poseRect.x * mirrorSign + turnedOffset.x, poseRect.y + turnedOffset.y, poseExtra.x);

            bool flipTexture = (poseRect.z < 0.0) != (mirrorSign < 0.0);
            placedUV = float2(flipTexture ? 1.0 - cornerUV.x : cornerUV.x, cornerUV.y);
        }

        float4 SharpenDistanceSample(float4 distanceSample, float4 changePerPixel)
        {
            float thresholdShift = _OutlineGrow / (2.0 * PartSheetBakedSpreadTexels);
            float4 edgeThreshold = float4(0.5 + thresholdShift, 0.5 + thresholdShift, 0.5 + thresholdShift, 0.5 - thresholdShift);
            return saturate((distanceSample - edgeThreshold) / max(changePerPixel, 0.0001) + 0.5);
        }

        // Colour before lighting, and alpha. Same maths as the per-piece graphs:
        // SdfRecolor = sharpen + PackedChannelRecolor, SdfSwitch = sharpen + PackedChannelSwitch, Colour = sample * tint.
        void SamplePartSlot(float2 uv, float4 slotConstants, float slice, out half3 color, out half alpha)
        {
            int sheet = (int)round(slotConstants.x);
            int kind = (int)round(slotConstants.y);
            int tintRole = (int)round(slotConstants.z);
            float2 uvDdx = ddx(uv);
            float2 uvDdy = ddy(uv);
            float4 texel = float4(0, 0, 0, 0);

            // Gradients are taken outside the branch so only one array is read per pixel.
            UNITY_BRANCH
            if (sheet == 0) { texel = SAMPLE_TEXTURE2D_ARRAY_GRAD(_Sheet0, sampler_Sheet0, uv, slice, uvDdx, uvDdy); }
            else if (sheet == 1) { texel = SAMPLE_TEXTURE2D_ARRAY_GRAD(_Sheet1, sampler_Sheet1, uv, slice, uvDdx, uvDdy); }
            else if (sheet == 2) { texel = SAMPLE_TEXTURE2D_ARRAY_GRAD(_Sheet2, sampler_Sheet2, uv, slice, uvDdx, uvDdy); }
            else if (sheet == 3) { texel = SAMPLE_TEXTURE2D_ARRAY_GRAD(_Sheet3, sampler_Sheet3, uv, slice, uvDdx, uvDdy); }
            else if (sheet == 4) { texel = SAMPLE_TEXTURE2D_ARRAY_GRAD(_Sheet4, sampler_Sheet4, uv, slice, uvDdx, uvDdy); }
            else if (sheet == 5) { texel = SAMPLE_TEXTURE2D_ARRAY_GRAD(_Sheet5, sampler_Sheet5, uv, slice, uvDdx, uvDdy); }
            else if (sheet == 6) { texel = SAMPLE_TEXTURE2D_ARRAY_GRAD(_Sheet6, sampler_Sheet6, uv, slice, uvDdx, uvDdy); }
            else { texel = SAMPLE_TEXTURE2D_ARRAY_GRAD(_Sheet7, sampler_Sheet7, uv, slice, uvDdx, uvDdy); }

            float4 changePerPixel = fwidth(texel);
            half4 skinTint = _BaseColor;
            half4 hairTint = _HairColor;
            half4 accentTint = _AccentColor;
            half4 secondLayer = _SecondaryColor;
            half4 thirdLayer = _TertiaryColor;

            half4 tint = half4(1, 1, 1, 1);
            if (tintRole == PartSheetTintSkin) { tint = skinTint; }
            else if (tintRole == PartSheetTintHair) { tint = hairTint; }
            else if (tintRole == PartSheetTintAccent) { tint = accentTint; }
            else if (tintRole == PartSheetTintSecond) { tint = half4(secondLayer.rgb, 1); }

            if (kind == PartSheetKindSdfRecolor)
            {
                float4 sharpened = SharpenDistanceSample(texel, changePerPixel);
                half3 composite = tint.rgb * sharpened.r;
                composite = lerp(composite, secondLayer.rgb, sharpened.g * secondLayer.a);
                composite = lerp(composite, thirdLayer.rgb, sharpened.b * thirdLayer.a);
                color = composite;
                alpha = sharpened.a;
            }
            else if (kind == PartSheetKindSdfSwitch)
            {
                float4 sharpened = SharpenDistanceSample(texel, changePerPixel);
                float altBlend = saturate(_UseAltShape);
                color = tint.rgb * lerp(sharpened.r, sharpened.g, altBlend);
                alpha = lerp(sharpened.a, sharpened.b, altBlend);
            }
            else
            {
                color = texel.rgb * tint.rgb;
                alpha = texel.a * tint.a;
            }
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
                nointerpolation float4 slotConstants : TEXCOORD3;
                nointerpolation float slice : TEXCOORD4;
                half fogFactor : TEXCOORD5;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                float3 placedOS;
                PlacePartQuad(IN.positionOS.xyz, IN.uv, IN.slot.x, placedOS, OUT.uv, OUT.slotConstants, OUT.slice);
                OUT.positionWS = TransformObjectToWorld(placedOS);
                OUT.positionCS = TransformWorldToHClip(OUT.positionWS);
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.fogFactor = ComputeFogFactor(OUT.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);
                half3 color;
                half alpha;
                SamplePartSlot(IN.uv, IN.slotConstants, IN.slice, color, alpha);
                clip(alpha - 0.5);

                // An unlit slot (eyes) takes no shadow and no N.L, as its per-piece material did.
                float litAmount = IN.slotConstants.w;
                float2 screenUV = GetNormalizedScreenSpaceUV(IN.positionCS);
                float3 lighting;
                PaintedLighting_float(IN.positionWS, normalize(IN.normalWS), screenUV, _AmbientTint.rgb,
                    _ShadowStrength * litAmount, _NdotLInfluence * litAmount, _PointLightBoost, lighting);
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
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; nointerpolation float4 slotConstants : TEXCOORD1; nointerpolation float slice : TEXCOORD2; UNITY_VERTEX_INPUT_INSTANCE_ID };

            Varyings vert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                float3 placedOS;
                PlacePartQuad(IN.positionOS.xyz, IN.uv, IN.slot.x, placedOS, OUT.uv, OUT.slotConstants, OUT.slice);
                float3 positionWS = TransformObjectToWorld(placedOS);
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
                // A slot that casts no shadow is thrown outside the shadow map.
                float castsNoShadow = LOAD_TEXTURE2D_LOD(_SlotLayoutTable, int2((int)round(IN.slot.x), 1), 0).z;
                OUT.positionCS = castsNoShadow > 0.5 ? float4(2.0, 2.0, 2.0, 1.0) : positionCS;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                half3 color;
                half alpha;
                SamplePartSlot(IN.uv, IN.slotConstants, IN.slice, color, alpha);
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
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; nointerpolation float4 slotConstants : TEXCOORD1; nointerpolation float slice : TEXCOORD2; UNITY_VERTEX_INPUT_INSTANCE_ID UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                float3 placedOS;
                PlacePartQuad(IN.positionOS.xyz, IN.uv, IN.slot.x, placedOS, OUT.uv, OUT.slotConstants, OUT.slice);
                OUT.positionCS = TransformObjectToHClip(placedOS);
                return OUT;
            }

            half frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                half3 color;
                half alpha;
                SamplePartSlot(IN.uv, IN.slotConstants, IN.slice, color, alpha);
                clip(alpha - 0.5);
                return IN.positionCS.z;
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
