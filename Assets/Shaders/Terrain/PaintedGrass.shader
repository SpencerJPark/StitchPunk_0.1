// Painted/Grass  -  instanced alpha-clipped grass/wheat cards, expanded in the vertex stage on the camera right and up axes.
// Vertex data: POSITION = card root (same on all four verts), uv0 = corner (x -0.5..0.5, y 0..1),
// uv1 = (array slice, size scale, random 0..1, plant id 0..15), COLOR.rgb = multiply tint.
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
        [NoScaleOffset] _CardShapesSdf ("Card shapes distance field (array, set by the renderer)", 2DArray) = "" {}
        _PlantOutlineColour ("Plant outline colour", Color) = (0.02, 0.02, 0.02, 1)
        _PlantOutlineFadeBelowPixels ("Plant outline fades when thinner than (pixels, 0 = never); gone at half", Range(0, 2)) = 0.4
        _Cutoff ("Alpha cutoff", Range(0, 1)) = 0.5
        [HideInInspector] _StitchSrcBlend ("src", Float) = 1
        [HideInInspector] _StitchDstBlend ("dst", Float) = 0
        [HideInInspector] _StitchZWriteFlag ("zw", Float) = 1

        [Header(Card)]
        _CardLean ("Card lean (0 world up, 1 camera up)", Range(0, 1)) = 1
        _FakePerspective ("Fake perspective squish", Range(0, 1)) = 0.3

        [Header(Distance)]
        _ShrinkBand ("Shrink band at survive threshold", Range(0.001, 1)) = 0.1
        [Toggle] _FarViewMesh ("Far-view tile mesh (drawn outside the close ring)", Float) = 0
        _FarViewShareOfPresence ("Far-view mesh: share of the far presence it holds", Range(0.01, 1)) = 0.5

        [Header(Wind)]
        _SwayDegrees ("Sway (degrees)", Range(0, 30)) = 4
        _SwaySpeed ("Sway speed", Float) = 6
        _TrampleBendDegrees ("Trample bend (degrees)", Range(0, 90)) = 60

        [Header(Tone)]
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
            float4 _AmbientTint;
            float4 _PlantOutlineColour;
            float4 _CardShapesSdf_TexelSize;
            float  _PlantOutlineFadeBelowPixels;
            float  _Cutoff;
            float  _CardLean;
            float  _FakePerspective;
            float  _ShrinkBand;
            float  _FarViewMesh;
            float  _FarViewShareOfPresence;
            float  _SwayDegrees;
            float  _SwaySpeed;
            float  _TrampleBendDegrees;
            float  _AccentBrightness;
            float  _ShadowStrength;
            float  _NdotLInfluence;
            float  _PointLightBoost;
        CBUFFER_END

        #include "Include/StitchWeather.hlsl"
        #include "Include/StitchGrassTones.hlsl"
        #include "Include/StitchPlantScale.hlsl"
        #include "Include/StitchDollhouse.hlsl"
        // Per-plant rows pushed by the C# grass renderer, indexed by plant id.
        float4 _StitchPlantSize[STITCH_PLANT_CAPACITY];     // x card width m, y card height m, z max wind bend degrees, w wind frame rate (0 = global)
        float4 _StitchPlantPress[STITCH_PLANT_CAPACITY];    // x press channel (0 fast, 1 slow), y press shade, z pressed height kept, w press knee
        float4 _StitchPlantPressLie[STITCH_PLANT_CAPACITY]; // x lie flat (0/1), y lie spread degrees, z far view presence (share kept at full zoom-out), w outline width in atlas texels (0 = none)
        float4 _StitchPlantAtlas[STITCH_PLANT_CAPACITY];    // x uvScale.x, y uvScale.y, z atlas slice start, w accent slice start (1000 = no accents)
        float4 _StitchPlantFarShape[STITCH_PLANT_CAPACITY]; // x card width multiplier at full zoom-out, y card height multiplier at full zoom-out, z first far view slice (from the plant's slice start), w far view slice count (0 = none)

        TEXTURE2D_ARRAY(_CardShapes); SAMPLER(sampler_CardShapes);
        TEXTURE2D_ARRAY(_CardShapesSdf); SAMPLER(sampler_CardShapesSdf);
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
            // Set by the grass renderer when the plant set holds a distance atlas; a plant draws an outline only when its table width is above 0.
            #pragma multi_compile_local _ _STITCH_PLANT_OUTLINE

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
#if defined(_STITCH_PLANT_OUTLINE)
                nointerpolation float  outlineTexels : TEXCOORD5;
#endif
                nointerpolation float2 farShapeSquash : TEXCOORD6;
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
                int plantId = clamp((int)round(IN.cardData.w), 0, STITCH_PLANT_CAPACITY - 1);
                float4 plantSize = _StitchPlantSize[plantId];
                float4 plantPress = _StitchPlantPress[plantId];
                float4 plantPressLie = _StitchPlantPressLie[plantId];
                float4 plantAtlas = _StitchPlantAtlas[plantId];

                // Distance rule: far cards grow, and a shrinking share of them survive so coverage stays constant.
                // Zooming out to the far view: the carpet is measured from where the close camera would be, a growing share of the cards
                // drops out one by one (the same thinning the distance rule uses), and the ones left grow a little to hold the cover.
                float3 distanceMeasuredFrom = lerp(_WorldSpaceCameraPos, _StitchGrassCloseViewCamera.xyz, saturate(_StitchGrassCloseViewCamera.w));
                float cameraDistance = distance(rootWS, distanceMeasuredFrom);
                float distanceScale = StitchPlantDistanceScale(cameraDistance, _StitchGrassDistanceRule.x, _StitchGrassDistanceRule.w);
                float zoomedOut = saturate(_StitchGrassZoomOut.x);
                float zoomShare = StitchPlantZoomShare(plantPressLie.z, zoomedOut);
                float surviveThreshold = StitchPlantShareKept(plantPressLie.z, zoomedOut, distanceScale);
                float surviveFactor = saturate((surviveThreshold - random01) / max(_ShrinkBand, 0.0001));
                float fadeOutDistance = _StitchGrassDistanceRule.y;
                float fadeStart = fadeOutDistance * 0.9;
                float carpetFade = 1.0 - saturate((cameraDistance - fadeStart) / max(fadeOutDistance - fadeStart, 0.0001));
                // Far-view tile meshes hold only the cards kept at full zoom-out: every one stands at the far size, they fill the ground
                // outside the close ring (the exact complement of its fade, so nothing doubles), and they grow in as the camera pulls back.
                float farViewMesh = step(0.5, _FarViewMesh);
                // The mesh holds a share of the cards the ring keeps at full zoom-out; each grows by the root of that share so the cover holds.
                float farDistanceScale = 1.0 / sqrt(max(_FarViewShareOfPresence, 0.01));
                distanceScale = lerp(distanceScale, farDistanceScale, farViewMesh);
                surviveFactor = lerp(surviveFactor, 1.0, farViewMesh);
                // The ring retires far out (_StitchGrassZoomOut.z, 0 to 1): its cards shrink to nothing while the far cards close the hole it leaves.
                float ringRetired = saturate(_StitchGrassZoomOut.z);
                float ringCardFade = carpetFade * (1.0 - ringRetired);
                float farCardFade = lerp(1.0 - carpetFade, 1.0, ringRetired) * zoomedOut;
                carpetFade = lerp(ringCardFade, farCardFade, farViewMesh);
                float sizeMultiplier = StitchPlantSizeOfKept(distanceScale, _StitchGrassDistanceRule.z, zoomShare) * surviveFactor * carpetFade * sizeScale;

                float3 cameraRight = UNITY_MATRIX_V[0].xyz;
                float3 cameraUp = UNITY_MATRIX_V[1].xyz;
                float3 cardUp = normalize(lerp(float3(0.0, 1.0, 0.0), cameraUp, _CardLean));

                // Wind bend plus per-card sway, both as an angle that tilts the up axis toward the wind direction.
                float steppedTime = StitchSteppedTime(_Time.y, plantSize.w, random01);
                float gust = StitchWindAt(rootWS.xz, steppedTime);
                float swayAngle = sin(steppedTime * _SwaySpeed + random01 * 6.2831853) * radians(_SwayDegrees) * saturate(_StitchWind.z);
                // StitchWindAt already multiplies by strength, so a 0.35 wind gave ~0.09 x 60 = 5 degrees: invisible.
                // Undo that and re-apply strength through a steeper ramp so 0.35 reads as roughly 15 degrees.
                float windStrength = saturate(_StitchWind.z);
                float gustNormalised = gust / max(windStrength, 0.001);
                float windBendAmount = gustNormalised * saturate(windStrength * 2.5);
                float swayAngle2 = swayAngle * 3.0;
                float bendAngle = windBendAmount * radians(plantSize.z) + swayAngle2;

                float4 trample = StitchTrampleAt(rootWS.xz);
                float storedPress = lerp(trample.z, trample.w, plantPress.x);
                float pressAmount = smoothstep(0.0, max(plantPress.w, 0.01), storedPress);
                // Wind (signed) fades out as the card is pressed; the trample tilt is added as a vector so a negative gust still sums correctly.
                float windAngle = bendAngle * (1.0 - pressAmount);
                float pressHeightScale = lerp(1.0, plantPress.z, pressAmount);

                float2 windDirection = StitchWindDirection();
                float3 windDirectionWS = float3(windDirection.x, 0.0, windDirection.y);
                float2 trampleDirection = trample.xy;
                if (plantPress.x > 0.5) trampleDirection = StitchTrampleHeldDirectionAt(rootWS.xz);
                float trampleDirectionLength = length(trampleDirection);
                float3 trampleDirectionWS = (trampleDirectionLength > 1e-4)
                    ? float3(trampleDirection.x, 0.0, trampleDirection.y) / trampleDirectionLength
                    : windDirectionWS;
                float pressAngle = radians(_TrampleBendDegrees) * pressAmount * ((plantPressLie.x > 0.5) ? 0.0 : 1.0);
                float3 tiltVector = windDirectionWS * windAngle + trampleDirectionWS * pressAngle;
                float totalAngle = length(tiltVector);
                float3 tiltDirection = tiltVector / max(totalAngle, 1e-5);
                float3 bentUp = normalize(cardUp * cos(totalAngle) + tiltDirection * sin(totalAngle));

                float3 widthAxis = cameraRight - bentUp * dot(cameraRight, bentUp);
                widthAxis = normalize(widthAxis + float3(1e-5, 0.0, 0.0));

                float perspectiveSquish = lerp(1.0, saturate(1.0 - totalAngle / radians(90.0)), _FakePerspective);

                // Lie-flat mode: the wind-bent standing basis (already scaled by 1 - press) rotates onto the ground along the stored direction, full length.
                float lieLiftMetres = 0.0;
                if (plantPressLie.x > 0.5)
                {
                    float spreadAngle = (random01 - 0.5) * 2.0 * radians(plantPressLie.y);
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

                // Far out a card may squash or widen (tall wheat reads as tall as the trees otherwise); a zero row means an unset plant.
                float4 plantFarShape = _StitchPlantFarShape[plantId];
                float2 farShape = plantFarShape.xy;
                farShape = lerp(float2(1.0, 1.0), (farShape.x > 0.0) ? farShape : float2(1.0, 1.0), zoomedOut);
                float2 cardSizeMetres = plantSize.xy * farShape * sizeMultiplier;
                float3 positionWS = rootWS + float3(0.0, lieLiftMetres, 0.0)
                    + widthAxis * (IN.corner.x * cardSizeMetres.x * perspectiveSquish)
                    + bentUp * (IN.corner.y * cardSizeMetres.y * pressHeightScale);
                // Zero-size cards collapse to the root: degenerate triangles, clipped.
                positionWS = (sizeMultiplier <= 0.0001) ? rootWS : positionWS;

                float3 patchTone = StitchPlantToneAt(rootWS.xz, plantId);
                float3 accentTone = _StitchPlantAccentTone[plantId].rgb * _AccentBrightness;
                float3 toneColour = (sliceIndex >= plantAtlas.w) ? accentTone : patchTone;
                float3 baseColour = toneColour * IN.color.rgb * lerp(1.0, plantPress.y, pressAmount);
                // Same wet darkening as the ground tone under the card, so the two stay matched in rain.
                baseColour = StitchWetAlbedo(baseColour, 0.0);

                float4 rootCS = TransformWorldToHClip(rootWS);
                OUT.positionCS = TransformWorldToHClip(positionWS);
                OUT.cardUv = float2(0.5 + IN.corner.x * plantAtlas.x, IN.corner.y * plantAtlas.y);
                // Far out a card swaps to the plant's chunky far view sprite; each card has its own swap point so the field never changes at once.
                float farSpriteSwapPoint = lerp(0.45, 0.8, frac(random01 * 37.31));
                float drawsFarSprite = step(0.5, plantFarShape.w) * step(farSpriteSwapPoint, zoomedOut) * step(sliceIndex, plantAtlas.w - 0.5);
                float farSliceIndex = plantFarShape.z + fmod(sliceIndex, max(plantFarShape.w, 1.0));
                OUT.slice = lerp(sliceIndex, farSliceIndex, drawsFarSprite) + plantAtlas.z;
                OUT.fogFactor = ComputeFogFactor(rootCS.z);
                OUT.farShapeSquash = min(farShape, float2(1.0, 1.0));
#if defined(_STITCH_PLANT_OUTLINE)
                OUT.outlineTexels = plantPressLie.w;
#endif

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

                StitchDollhouseDitherClip(StitchDollhouseCardShown01(IN.rootWS), IN.positionCS.xy);

                // A card squashed for the far view is sampled at the mip its full size would get: a smaller mip drops thin stalks under the cutoff
                // and the field goes to specks.
                float2 cardUvDdx = ddx(IN.cardUv) * IN.farShapeSquash;
                float2 cardUvDdy = ddy(IN.cardUv) * IN.farShapeSquash;
#if defined(_STITCH_PLANT_OUTLINE)
                // Explicit gradients: the two samples sit in a branch on a per-card value, where implicit derivatives are not allowed.
                float outlineInk = 0.0;
                float texelsPerPixel = max(max(length(cardUvDdx * _CardShapesSdf_TexelSize.zw), length(cardUvDdy * _CardShapesSdf_TexelSize.zw)), 0.0001);
                float outlineWidthPixels = IN.outlineTexels / texelsPerPixel;
                // Far out the line is thinner than a pixel and the small mips of the field thin the card itself (a zoomed-out wheat field lost a quarter
                // of its gold). So the outline fades as it gets thin, and below half the fade width the card is drawn the plain way.
                float outlineGoneBelowPixels = _PlantOutlineFadeBelowPixels * 0.5;
                UNITY_BRANCH
                if (outlineWidthPixels > outlineGoneBelowPixels)
                {
                    float outlineStrength = saturate((outlineWidthPixels - outlineGoneBelowPixels) / max(_PlantOutlineFadeBelowPixels - outlineGoneBelowPixels, 0.0001));
                    // 0.5 is the shape edge and the field spans 4 texels either side (SignedDistanceFieldMath.SpreadInOutputTexels).
                    float fieldValue = SAMPLE_TEXTURE2D_ARRAY_GRAD(_CardShapesSdf, sampler_CardShapesSdf, IN.cardUv, IN.slice, cardUvDdx, cardUvDdy).r;
                    float distanceTexels = (fieldValue - 0.5) * 8.0;
                    clip(distanceTexels + IN.outlineTexels * outlineStrength);
                    outlineInk = saturate(0.5 - distanceTexels / texelsPerPixel) * outlineStrength;
                }
                else
                {
                    float4 texel = SAMPLE_TEXTURE2D_ARRAY_GRAD(_CardShapes, sampler_CardShapes, IN.cardUv, IN.slice, cardUvDdx, cardUvDdy);
                    clip(texel.a - _Cutoff);
                }
#else
                float4 texel = SAMPLE_TEXTURE2D_ARRAY_GRAD(_CardShapes, sampler_CardShapes, IN.cardUv, IN.slice, cardUvDdx, cardUvDdy);
                clip(texel.a - _Cutoff);
#endif
#if defined(_STITCH_GRASS_OVERDRAW)
                return half4(0.1h, 0.1h, 0.1h, 1.0h);
#endif

#if GRASS_LIGHT_IN_VERTEX
                float3 litColour = IN.flatColour;
#else
                float3 litColour = _PlantOutlineColour.rgb;
    #if defined(_STITCH_PLANT_OUTLINE)
                // A pixel that is all outline needs no lighting; the band around every card would otherwise pay for it.
                UNITY_BRANCH
                if (outlineInk < 0.999)
    #endif
                {
                    float3 lighting;
                    PaintedLighting_float(IN.rootWS + float3(0.0, GRASS_ROOT_SHADOW_LIFT_METRES, 0.0), float3(0.0, 1.0, 0.0), GetNormalizedScreenSpaceUV(IN.positionCS), _AmbientTint.rgb,
                                          _ShadowStrength, _NdotLInfluence, _PointLightBoost, lighting);
                    litColour = IN.flatColour * lighting;
                }
#endif
#if defined(_STITCH_PLANT_OUTLINE)
                litColour = lerp(litColour, _PlantOutlineColour.rgb, outlineInk);
#endif
                float3 colour = MixFog(litColour, IN.fogFactor);
                return half4((half3)colour, 1);
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
