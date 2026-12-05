// Painted/Grass  -  instanced alpha-clipped grass/wheat cards, expanded in the vertex stage on the camera right and up axes.
// Vertex data: POSITION = card root (same on all four verts), uv0 = corner (x -0.5..0.5, y 0..1),
// uv1 = (array slice, size scale, random 0..1, plant kind), COLOR.rgb = multiply tint.
// One lighting evaluation per card, at the root. Only a ForwardLit pass: no shadow caster, no depth passes.
//
// Wind and per-card stepped sway ported from Dylearn's 3D Pixel Art Grass demo (Grass.gdshader). MIT License. Copyright (c) 2026 Dylearn.
// Permission is hereby granted, free of charge, to any person obtaining a copy of this software
// and associated documentation files, to deal in the software without restriction, including
// without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense,
// and/or sell copies, subject to the above copyright notice and this permission notice being
// included in all copies or substantial portions of the software. The software is provided
// "as is", without warranty of any kind.

Shader "Painted/Grass"
{
    Properties
    {
        [NoScaleOffset] _CardShapes ("Card shapes (array)", 2DArray) = "" {}
        _Cutoff ("Alpha cutoff", Range(0, 1)) = 0.5
        [HideInInspector] _StitchSrcBlend ("src", Float) = 1
        [HideInInspector] _StitchDstBlend ("dst", Float) = 0
        [HideInInspector] _StitchZWriteFlag ("zw", Float) = 1

        [Header(Card)]
        _CardSize ("Card size (width, height metres)", Vector) = (0.7, 0.55, 0, 0)
        _CardSliceStart ("Atlas slice start", Float) = 0
        _CardUvScale ("Atlas uv scale", Vector) = (1, 1, 0, 0)
        _CardLean ("Card lean (0 world up, 1 camera up)", Range(0, 1)) = 1
        _FakePerspective ("Fake perspective squish", Range(0, 1)) = 0.3

        [Header(Distance)]
        _ReferenceDistance ("Reference distance", Float) = 40
        _MaxScale ("Max distance scale", Float) = 3
        _ShrinkBand ("Shrink band at survive threshold", Range(0.001, 1)) = 0.1
        _FadeOutDistance ("Carpet fade out distance", Float) = 120
        _ZoomOutKeepShare ("Far view: share of cards kept", Range(0, 1)) = 0
        _ZoomOutGrowth ("Far view: growth of the cards kept", Range(0, 3)) = 0.5

        [Header(Wind)]
        _MaxBendDegrees ("Max wind bend (degrees)", Range(0, 90)) = 60
        _SwayDegrees ("Sway (degrees)", Range(0, 30)) = 4
        _SwaySpeed ("Sway speed", Float) = 6
        _WindFrameRate ("Wind Frame Rate (0 = global)", Float) = 0
        _PressChannel ("Press channel (0 fast, 1 slow)", Range(0, 1)) = 0
        _TrampleBendDegrees ("Trample bend (degrees)", Range(0, 90)) = 60
        _PressShade ("Press shade (colour multiplier at full press)", Range(0, 1)) = 0.82
        _PressKnee ("Press knee (stored press below this rises)", Range(0.01, 1)) = 0.3
        _PressedHeightKeep ("Pressed height kept (fraction at full press)", Range(0.0, 1)) = 0.35
        _PressLieFlat ("Pressed cards lie flat (0 shrink, 1 lie flat)", Range(0, 1)) = 0
        _PressLieSpreadDegrees ("Lie flat direction spread (degrees)", Range(0, 90)) = 18

        [Header(Tone)]
        _AccentSliceStart ("Accent slice start (1000 = off)", Float) = 1000
        _AccentBrightness ("Accent brightness", Range(0, 3)) = 1.0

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
            "Queue" = "AlphaTest+51"
            "RenderPipeline" = "UniversalPipeline"
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _CardSize;
            float  _CardSliceStart;
            float4 _CardUvScale;
            float4 _AmbientTint;
            float  _Cutoff;
            float  _CardLean;
            float  _FakePerspective;
            float  _ReferenceDistance;
            float  _MaxScale;
            float  _ShrinkBand;
            float  _FadeOutDistance;
            float  _ZoomOutKeepShare;
            float  _ZoomOutGrowth;
            float  _MaxBendDegrees;
            float  _SwayDegrees;
            float  _SwaySpeed;
            float  _WindFrameRate;
            float  _PressChannel;
            float  _TrampleBendDegrees;
            float  _PressShade;
            float  _PressKnee;
            float  _PressedHeightKeep;
            float  _PressLieFlat;
            float  _PressLieSpreadDegrees;
            float  _AccentSliceStart;
            float  _AccentBrightness;
            float  _ShadowStrength;
            float  _NdotLInfluence;
            float  _PointLightBoost;
        CBUFFER_END

        #include "Include/StitchWeather.hlsl"
        #include "Include/StitchGrassTones.hlsl"
        float4 _StitchGrassAccentTone[2];

        TEXTURE2D_ARRAY(_CardShapes); SAMPLER(sampler_CardShapes);
        ENDHLSL

        // ------------------------------------------------------------------------------------
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite [_StitchZWriteFlag]
            Blend [_StitchSrcBlend] [_StitchDstBlend]
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag

            // Per-pixel (nointerpolation root) lighting: _SHADOWS_SOFT is a fragment-only variant, so the vertex stage took one hard shadow tap
            // and cards in a cast shadow went near black while the ground (soft PCF) stayed moderate. Define it as 1 to light in the vertex stage.
            #define GRASS_LIGHT_IN_VERTEX 0
            // Root sits exactly on the ground plane; lift the shadow sample so it does not self-shadow.
            #define GRASS_ROOT_SHADOW_LIFT_METRES 0.05

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma multi_compile _ DOTS_INSTANCING_ON
            #pragma multi_compile_local _ _STITCH_GRASS_OVERDRAW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Include/PaintedGroundCore.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 corner     : TEXCOORD0;
                float4 cardData   : TEXCOORD1;
                float4 color      : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 cardUv     : TEXCOORD0;
                nointerpolation float  slice     : TEXCOORD1;
                nointerpolation float3 flatColour : TEXCOORD2;
                nointerpolation float  fogFactor : TEXCOORD3;
#if !GRASS_LIGHT_IN_VERTEX
                nointerpolation float3 rootWS    : TEXCOORD4;
#endif
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                float3 rootWS = TransformObjectToWorld(IN.positionOS.xyz);
                float sliceIndex = IN.cardData.x;
                float sizeScale = IN.cardData.y;
                float random01 = IN.cardData.z;
                int plantKind = (int)round(IN.cardData.w);

                // Distance rule: far cards grow, and a shrinking share of them survive so coverage stays constant.
                // Zooming out to the far view: the carpet is measured from where the close camera would be, a growing share of the cards
                // drops out one by one (the same thinning the distance rule uses), and the ones left grow a little to hold the cover.
                float3 distanceMeasuredFrom = lerp(_WorldSpaceCameraPos, _StitchGrassCloseViewCamera.xyz, saturate(_StitchGrassCloseViewCamera.w));
                float cameraDistance = distance(rootWS, distanceMeasuredFrom);
                float distanceScale = clamp(cameraDistance / max(_ReferenceDistance, 0.001), 1.0, max(_MaxScale, 1.0));
                float zoomedOut = saturate(_StitchGrassZoomOut.x);
                float zoomOutThinned = zoomedOut * (1.0 - saturate(_ZoomOutKeepShare));
                float surviveThreshold = (1.0 - zoomOutThinned) / (distanceScale * distanceScale);
                float surviveFactor = saturate((surviveThreshold - random01) / max(_ShrinkBand, 0.0001));
                float fadeStart = _FadeOutDistance * 0.9;
                float carpetFade = 1.0 - saturate((cameraDistance - fadeStart) / max(_FadeOutDistance - fadeStart, 0.0001));
                float sizeMultiplier = distanceScale * surviveFactor * carpetFade * sizeScale * (1.0 + _ZoomOutGrowth * zoomedOut);

                float3 cameraRight = UNITY_MATRIX_V[0].xyz;
                float3 cameraUp = UNITY_MATRIX_V[1].xyz;
                float3 cardUp = normalize(lerp(float3(0.0, 1.0, 0.0), cameraUp, _CardLean));

                // Wind bend plus per-card sway, both as an angle that tilts the up axis toward the wind direction.
                float steppedTime = StitchSteppedTime(_Time.y, _WindFrameRate, random01);
                float gust = StitchWindAt(rootWS.xz, steppedTime);
                float swayAngle = sin(steppedTime * _SwaySpeed + random01 * 6.2831853) * radians(_SwayDegrees) * saturate(_StitchWind.z);
                // StitchWindAt already multiplies by strength, so a 0.35 wind gave ~0.09 x 60 = 5 degrees: invisible.
                // Undo that and re-apply strength through a steeper ramp so 0.35 reads as roughly 15 degrees.
                float windStrength = saturate(_StitchWind.z);
                float gustNormalised = gust / max(windStrength, 0.001);
                float windBendAmount = gustNormalised * saturate(windStrength * 2.5);
                float swayAngle2 = swayAngle * 3.0;
                float bendAngle = windBendAmount * radians(_MaxBendDegrees) + swayAngle2;

                float4 trample = StitchTrampleAt(rootWS.xz);
                float storedPress = lerp(trample.z, trample.w, _PressChannel);
                float pressAmount = smoothstep(0.0, max(_PressKnee, 0.01), storedPress);
                // Wind (signed) fades out as the card is pressed; the trample tilt is added as a vector so a negative gust still sums correctly.
                float windAngle = bendAngle * (1.0 - pressAmount);
                float pressHeightScale = lerp(1.0, _PressedHeightKeep, pressAmount);

                float2 windDirection = StitchWindDirection();
                float3 windDirectionWS = float3(windDirection.x, 0.0, windDirection.y);
                float2 trampleDirection = trample.xy;
                if (_PressChannel > 0.5) trampleDirection = StitchTrampleHeldDirectionAt(rootWS.xz);
                float trampleDirectionLength = length(trampleDirection);
                float3 trampleDirectionWS = (trampleDirectionLength > 1e-4)
                    ? float3(trampleDirection.x, 0.0, trampleDirection.y) / trampleDirectionLength
                    : windDirectionWS;
                float pressAngle = radians(_TrampleBendDegrees) * pressAmount * ((_PressLieFlat > 0.5) ? 0.0 : 1.0);
                float3 tiltVector = windDirectionWS * windAngle + trampleDirectionWS * pressAngle;
                float totalAngle = length(tiltVector);
                float3 tiltDirection = tiltVector / max(totalAngle, 1e-5);
                float3 bentUp = normalize(cardUp * cos(totalAngle) + tiltDirection * sin(totalAngle));

                float3 widthAxis = cameraRight - bentUp * dot(cameraRight, bentUp);
                widthAxis = normalize(widthAxis + float3(1e-5, 0.0, 0.0));

                float perspectiveSquish = lerp(1.0, saturate(1.0 - totalAngle / radians(90.0)), _FakePerspective);

                // Lie-flat mode: the wind-bent standing basis (already scaled by 1 - press) rotates onto the ground along the stored direction, full length.
                float lieLiftMetres = 0.0;
                if (_PressLieFlat > 0.5)
                {
                    float spreadAngle = (random01 - 0.5) * 2.0 * radians(_PressLieSpreadDegrees);
                    float spreadCos = cos(spreadAngle);
                    float spreadSin = sin(spreadAngle);
                    float3 lyingAxis = float3(
                        trampleDirectionWS.x * spreadCos + trampleDirectionWS.z * spreadSin,
                        0.0,
                        -trampleDirectionWS.x * spreadSin + trampleDirectionWS.z * spreadCos);
                    lyingAxis = normalize(lyingAxis + float3(1e-6, 0.0, 0.0));
                    float3 lyingRight = normalize(float3(lyingAxis.z, 0.0, -lyingAxis.x));

                    float3 blendedUp = lerp(bentUp, lyingAxis, pressAmount);
                    // Opposite axes cancel at the midpoint; fall back to world up so the card still has a direction.
                    blendedUp = (length(blendedUp) < 1e-3) ? float3(0.0, 1.0, 0.0) : normalize(blendedUp);
                    float3 blendedRight = lerp(widthAxis, lyingRight, pressAmount);
                    blendedRight = (length(blendedRight) < 1e-3) ? widthAxis : normalize(blendedRight);

                    bentUp = blendedUp;
                    widthAxis = blendedRight;
                    pressHeightScale = 1.0;
                    perspectiveSquish = 1.0;
                    lieLiftMetres = pressAmount * (0.03 + 0.05 * random01);
                }

                float2 cardSizeMetres = _CardSize.xy * sizeMultiplier;
                float3 positionWS = rootWS + float3(0.0, lieLiftMetres, 0.0)
                    + widthAxis * (IN.corner.x * cardSizeMetres.x * perspectiveSquish)
                    + bentUp * (IN.corner.y * cardSizeMetres.y * pressHeightScale);
                // Zero-size cards collapse to the root: degenerate triangles, clipped.
                positionWS = (sizeMultiplier <= 0.0001) ? rootWS : positionWS;

                float3 patchTone = StitchGrassToneAt(rootWS.xz, plantKind);
                float3 accentTone = _StitchGrassAccentTone[clamp(plantKind, 0, 1)].rgb * _AccentBrightness;
                float3 toneColour = (sliceIndex >= _AccentSliceStart) ? accentTone : patchTone;
                float3 baseColour = toneColour * IN.color.rgb * lerp(1.0, _PressShade, pressAmount);

                float4 rootCS = TransformWorldToHClip(rootWS);
                OUT.positionCS = TransformWorldToHClip(positionWS);
                OUT.cardUv = float2(0.5 + IN.corner.x * _CardUvScale.x, IN.corner.y * _CardUvScale.y);
                OUT.slice = sliceIndex + _CardSliceStart;
                OUT.fogFactor = ComputeFogFactor(rootCS.z);

#if GRASS_LIGHT_IN_VERTEX
                float3 lighting;
                PaintedLighting_float(rootWS + float3(0.0, GRASS_ROOT_SHADOW_LIFT_METRES, 0.0), float3(0.0, 1.0, 0.0), GetNormalizedScreenSpaceUV(rootCS), _AmbientTint.rgb,
                                      _ShadowStrength, _NdotLInfluence, _PointLightBoost, lighting);
                OUT.flatColour = baseColour * lighting;
#else
                OUT.flatColour = baseColour;
                OUT.rootWS = rootWS;
#endif
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                float4 texel = SAMPLE_TEXTURE2D_ARRAY(_CardShapes, sampler_CardShapes, IN.cardUv, IN.slice);
                clip(texel.a - _Cutoff);
#if defined(_STITCH_GRASS_OVERDRAW)
                return half4(0.1h, 0.1h, 0.1h, 1.0h);
#endif

#if GRASS_LIGHT_IN_VERTEX
                float3 litColour = IN.flatColour;
#else
                float3 lighting;
                PaintedLighting_float(IN.rootWS + float3(0.0, GRASS_ROOT_SHADOW_LIFT_METRES, 0.0), float3(0.0, 1.0, 0.0), GetNormalizedScreenSpaceUV(IN.positionCS), _AmbientTint.rgb,
                                      _ShadowStrength, _NdotLInfluence, _PointLightBoost, lighting);
                float3 litColour = IN.flatColour * lighting;
#endif
                float3 colour = MixFog(litColour, IN.fogFactor);
                return half4((half3)colour, 1);
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
