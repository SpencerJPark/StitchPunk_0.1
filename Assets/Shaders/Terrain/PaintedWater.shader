// Painted/Water  -  flat, painted-looking water for URP (Unity 6.1+)
//
// What it does
//   - Reads the camera depth texture to find where the ground meets the water plane and
//     draws (a) a thin bright shoreline stroke, (b) a ragged foam band behind it, (c) a
//     shallow -> deep colour ramp. This is what gives the white "wet edge" along beaches.
//   - Painted ripple: two scrolling samples of a brushy noise, thresholded into light
//     streaks, instead of normal-map refraction. Reads as ink and gouache, not shader water.
//   - Optional distortion of the shoreline by the same noise so the edge wobbles.
//   - Fog + main light colour only. No specular, no N.L.
//
// Setup
//   - URP asset (or the camera): Depth Texture = ON. Without it the whole surface is "deep".
//   - Material queue is Transparent so it renders after the ground's DepthOnly pass.
//   - Assign PaintedGround_Brush.png as Ripple noise (sRGB off, Repeat).
//   - Put it on a flat quad/plane at the water height, scaled to cover the map. World-space
//     UVs are used so the plane's scale and UVs do not matter.

Shader "Painted/Water"
{
    Properties
    {
        [Header(Colour)]
        _ShallowColor ("Shallow colour", Color) = (0.42, 0.55, 0.58, 0.55)
        _DeepColor    ("Deep colour",    Color) = (0.10, 0.17, 0.24, 0.92)
        _DepthRamp    ("Shallow to deep distance (m)", Range(0.05, 10)) = 2.5

        [Header(Shoreline)]
        _ShoreColor ("Shoreline stroke colour", Color) = (0.92, 0.95, 0.93, 1)
        _ShoreWidth ("Stroke width (m)", Range(0.0, 1.0)) = 0.10
        _FoamColor  ("Foam colour", Color) = (0.80, 0.86, 0.84, 1)
        _FoamWidth  ("Foam band width (m)", Range(0.0, 3.0)) = 0.7
        _FoamRaggedness ("Foam raggedness", Range(0, 1)) = 0.6
        _EdgeWobble ("Shoreline wobble (m)", Range(0, 0.5)) = 0.12

        [Header(Ripple)]
        [NoScaleOffset] _RippleTex ("Ripple noise (tileable)", 2D) = "gray" {}
        _RippleSize   ("Ripple size (m)", Float) = 9
        _RippleSpeed  ("Ripple speed", Range(0, 1)) = 0.06
        _RippleCut    ("Ripple threshold", Range(0.3, 0.9)) = 0.62
        _RippleColor  ("Ripple colour (A = strength)", Color) = (0.75, 0.82, 0.85, 0.35)

        [Header(Foam line)]
        _FoamLineColor    ("Foam line colour (A = strength, 0 = off)", Color) = (0.85, 0.9, 0.9, 0)
        _FoamLineOffset   ("Foam line offset from shore (m)", Range(0, 6)) = 0.45
        _FoamLineWobbleMetres ("Foam line wobble (m)", Range(0, 1)) = 0.25
        _FoamLineWidth    ("Foam line width (m)", Range(0.01, 1)) = 0.07
        _FoamLineBreakup  ("Foam line breakup", Range(0, 1)) = 0.35
        _FoamLineInkColor ("Foam line ink colour (A = strength, 0 = off)", Color) = (0.12, 0.2, 0.24, 0)
        _FoamLineWaveMetres ("Foam line meander amplitude (m)", Range(0, 3)) = 0
        _FoamLineWaveScaleMetres ("Foam line meander scale (m)", Float) = 6
        _FoamLineGapScaleMetres ("Foam line gap noise scale (m, 0 = fine mix)", Float) = 0
        _FoamLineSmoothSource ("Foam line ignores fine wobble (0/1)", Range(0, 1)) = 0
        _DepthSoftenMetres ("Depth soften radius (m, 0 = off)", Range(0, 4)) = 0
        _FoamLineMaxDepthMetres ("Foam line max water depth (m, 0 = off)", Range(0, 3)) = 0
        _ShoreSoftMetres ("Opacity fades in over this horizontal shore distance (m, 0 = off)", Range(0, 2)) = 0

        [Header(Ripple dabs)]
        _RippleDabColor      ("Ripple dab colour (A = strength, 0 = off)", Color) = (0.8, 0.88, 0.9, 0)
        _RippleDabSizeMetres ("Ripple dab cell size (m)", Range(0.1, 3)) = 0.6
        _RippleDabDensity    ("Ripple dab density", Range(0, 1)) = 0.35
        _RippleDabFlow       ("Ripple dab flowing blob shape (above 0.5 = on)", Range(0, 1)) = 0
        _RippleDabFlowAngle  ("Ripple dab flow angle (degrees)", Float) = 15

        [Header(Kelp)]
        _KelpColor       ("Kelp colour (A = strength, 0 = off)", Color) = (0.08, 0.16, 0.2, 0)
        _KelpScaleMetres ("Kelp blotch scale (m)", Range(0.5, 12)) = 3

        [Header(Shore islands)]
        _IslandColor       ("Island colour (A = strength, 0 = off)", Color) = (0.78, 0.72, 0.6, 0)
        _IslandScaleMetres ("Island noise scale (m)", Range(0.1, 3)) = 0.5
        _IslandReachMetres ("Island reach from shore (m)", Range(0.1, 5)) = 1.2

        [Header(Wet band)]
        _WetBandColor ("Wet band colour (A = strength, 0 = off)", Color) = (0.32, 0.34, 0.35, 0)
        _WetBandWidthMetres ("Wet band width (m)", Range(0, 3)) = 1.2
        _WetBandWidthVariation ("Wet band width variation (0 = even ring, gradient edge when above 0)", Range(0, 1)) = 0

        [Header(Glints)]
        _GlintAmount ("Glint amount", Range(0, 1)) = 0.3

        [Header(Lighting)]
        _SunInfluence ("Sun influence", Range(0, 1)) = 1
        _LightingMax  ("Lighting max", Range(0.5, 2)) = 2
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma multi_compile _ DOTS_INSTANCING_ON

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Include/PaintedGroundCore.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _ShallowColor;
                half4 _DeepColor;
                half4 _ShoreColor;
                half4 _FoamColor;
                half4 _RippleColor;
                float _DepthRamp;
                float _ShoreWidth;
                float _FoamWidth;
                half  _FoamRaggedness;
                float _EdgeWobble;
                float _RippleSize;
                float _RippleSpeed;
                half  _RippleCut;
                half4 _FoamLineColor;
                float _FoamLineOffset;
                float _FoamLineWidth;
                float _FoamLineWobbleMetres;
                half  _FoamLineBreakup;
                half  _SunInfluence;
                half  _LightingMax;
                half4 _WetBandColor;
                float _WetBandWidthMetres;
                half  _GlintAmount;
                half4 _FoamLineInkColor;
                half4 _RippleDabColor;
                float _RippleDabSizeMetres;
                half  _RippleDabDensity;
                half4 _KelpColor;
                float _KelpScaleMetres;
                half4 _IslandColor;
                float _IslandScaleMetres;
                float _IslandReachMetres;
                half  _WetBandWidthVariation;
                half  _RippleDabFlow;
                float _RippleDabFlowAngle;
                float _FoamLineWaveMetres;
                float _FoamLineWaveScaleMetres;
                float _FoamLineGapScaleMetres;
                float _DepthSoftenMetres;
                float _FoamLineMaxDepthMetres;
                float _FoamLineSmoothSource;
                float _ShoreSoftMetres;
            CBUFFER_END

            #ifdef UNITY_DOTS_INSTANCING_ENABLED
            UNITY_DOTS_INSTANCING_START(MaterialPropertyMetadata)
                UNITY_DOTS_INSTANCED_PROP(float4, _ShallowColor)
            UNITY_DOTS_INSTANCING_END(MaterialPropertyMetadata)
            #define _ShallowColor UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _ShallowColor)
            #endif

            TEXTURE2D(_RippleTex);
            SAMPLER(sampler_RippleTex);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 shoreUv    : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half   fogFactor  : TEXCOORD1;
                float2 shoreUv    : TEXCOORD2;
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
                OUT.fogFactor  = ComputeFogFactor(OUT.positionCS.z);
                OUT.shoreUv    = IN.shoreUv;
                return OUT;
            }

            // Linear eye depth for both perspective and orthographic cameras
            // (top-down games are often orthographic, where LinearEyeDepth alone is wrong).
            float DepthToEye(float rawDepth)
            {
            #if UNITY_REVERSED_Z
                float ortho01 = 1.0 - rawDepth;
            #else
                float ortho01 = rawDepth;
            #endif
                float orthoEye = lerp(_ProjectionParams.y, _ProjectionParams.z, ortho01);
                float perspEye = LinearEyeDepth(rawDepth, _ZBufferParams);
                return lerp(perspEye, orthoEye, unity_OrthoParams.w);
            }

            // Vertical water depth under a point on the water plane, same maths as the centre sample.
            // Returns the fallback when the point projects off-screen or behind the camera.
            float WaterDepthAtWorldPoint(float3 positionWS, float verticalScale, float fallbackDepth)
            {
                float4 clip = TransformWorldToHClip(positionWS);
                if (clip.w <= 0.0001)
                    return fallbackDepth;
                float4 screenPos = ComputeScreenPos(clip);
                float2 tapUV = screenPos.xy / screenPos.w;
                if (tapUV.x < 0.0 || tapUV.x > 1.0 || tapUV.y < 0.0 || tapUV.y > 1.0)
                    return fallbackDepth;
                float tapSceneEye = DepthToEye(SampleSceneDepth(tapUV));
                float tapWaterEye = DepthToEye(clip.z / clip.w);
                return max(tapSceneEye - tapWaterEye, 0.0) * verticalScale;
            }

            // Centre plus two rings of 6 taps (radius and radius * 0.5) averaged, so a depth step becomes a soft gradient.
            float SoftenedWaterDepth(float3 positionWS, float verticalScale, float centreDepth, float radiusMetres)
            {
                float sum = centreDepth;
                [unroll]
                for (int tapIndex = 0; tapIndex < 6; tapIndex++)
                {
                    float angle = tapIndex * 1.0471976;
                    float2 direction = float2(cos(angle), sin(angle));
                    float2 innerDirection = float2(cos(angle + 0.5235988), sin(angle + 0.5235988));
                    sum += WaterDepthAtWorldPoint(positionWS + float3(direction.x, 0.0, direction.y) * radiusMetres, verticalScale, centreDepth);
                    sum += WaterDepthAtWorldPoint(positionWS + float3(innerDirection.x, 0.0, innerDirection.y) * radiusMetres * 0.5, verticalScale, centreDepth);
                }
                return sum / 13.0;
            }

            float HashCell(float2 cell)
            {
                float2 scrambled = frac(cell * float2(123.34, 456.21));
                scrambled += dot(scrambled, scrambled + 45.32);
                return frac(scrambled.x * scrambled.y);
            }

            float ValueNoise(float2 position)
            {
                float2 cell = floor(position);
                float2 local = frac(position);
                float2 smoothLocal = local * local * (3.0 - 2.0 * local);
                float bottom = lerp(HashCell(cell), HashCell(cell + float2(1, 0)), smoothLocal.x);
                float top = lerp(HashCell(cell + float2(0, 1)), HashCell(cell + float2(1, 1)), smoothLocal.x);
                return lerp(bottom, top, smoothLocal.y);
            }

            // Bilinear lattice noise with no smoothing: straight facets with distinct corners at lattice lines.
            float AngularNoise(float2 position)
            {
                float2 cell = floor(position);
                float2 local = frac(position);
                float bottom = lerp(HashCell(cell), HashCell(cell + float2(1, 0)), local.x);
                float top = lerp(HashCell(cell + float2(0, 1)), HashCell(cell + float2(1, 1)), local.x);
                return lerp(bottom, top, local.y);
            }

            // Irregular flowing teardrop blob: fully jittered centre, flow-aligned axis, lumpy domain-warped outline.
            float FlowingDabShape(float2 scaled, float2 cell)
            {
                float2 center = cell + float2(HashCell(cell + 11.7), HashCell(cell + 29.3));
                float angleRadians = radians(_RippleDabFlowAngle) + (HashCell(cell + 41.1) - 0.5) * 2.0 * radians(25.0);
                float2 axisAlong = float2(cos(angleRadians), sin(angleRadians));
                float2 axisAcross = float2(-axisAlong.y, axisAlong.x);

                float sizeRoll = HashCell(cell + 53.9);
                float sizeFactor = sizeRoll < 0.8
                    ? lerp(0.3, 0.6, sizeRoll / 0.8)
                    : lerp(0.8, 1.5, (sizeRoll - 0.8) / 0.2);
                float halfHeight = 0.18 * sizeFactor;
                float halfWidth = min(halfHeight * lerp(1.6, 3.2, HashCell(cell + 71.5)), 2.0);

                float2 offset = scaled - center;
                float2 local = float2(dot(offset, axisAlong) / halfWidth, dot(offset, axisAcross) / halfHeight);
                float alongFraction = saturate(local.x * 0.5 + 0.5);
                local.y /= lerp(1.0, 0.45, alongFraction);

                float2 noiseSeed = cell * 7.31;
                float2 warp = float2(ValueNoise(local * 1.5 + noiseSeed), ValueNoise(local * 1.5 + noiseSeed + 5.2)) - 0.5;
                float lumpy = ValueNoise((local + warp * 1.2) * 1.8 + noiseSeed * 1.3) * 2.0 - 1.0;
                float edgeDistance = length(local) / max(1.0 + 0.3 * lumpy, 0.3);
                return 1.0 - smoothstep(0.85, 1.0, edgeDistance);
            }

            // One candidate dab per cell: skewed sizes, squashed into dashes, torn outlines, rows snapped inside clusters.
            half RippleDabMask(float2 worldXZ)
            {
                float cellSize = max(_RippleDabSizeMetres, 0.05);
                float2 scaled = worldXZ / cellSize;
                float2 baseCell = floor(scaled);
                // Contrast-stretched so roughly half the sea has no dabs at all.
                float clusterNoise = smoothstep(0.5, 0.72, ValueNoise(worldXZ / 12.0));
                float presenceLimit = saturate(_RippleDabDensity * 2.4 * clusterNoise);
                float mask = 0.0;
                for (int offsetY = -1; offsetY <= 1; offsetY++)
                {
                    for (int offsetX = -2; offsetX <= 2; offsetX++)
                    {
                        float2 cell = baseCell + float2(offsetX, offsetY);
                        float presence = HashCell(cell + 3.1);
                        if (presence >= presenceLimit) continue;

                        if (_RippleDabFlow > 0.5h)
                        {
                            mask = max(mask, FlowingDabShape(scaled, cell));
                            continue;
                        }

                        // Cells in the same 4-wide run share a row band, so neighbours line up into a broken streak.
                        float sharedRow = HashCell(float2(cell.y, floor(cell.x / 4.0)) + 17.9);
                        float freeRow = HashCell(cell + 29.3);
                        float rowPosition = lerp(freeRow, 0.5 + (sharedRow - 0.5) * 0.3, 0.75);
                        float2 center = cell + float2(HashCell(cell + 11.7), rowPosition);

                        float sizeRoll = HashCell(cell + 53.9);
                        float sizeFactor = sizeRoll < 0.85
                            ? lerp(0.25, 0.5, sizeRoll / 0.85)
                            : lerp(0.8, 1.6, (sizeRoll - 0.85) / 0.15);
                        float halfHeight = 0.18 * sizeFactor;
                        float squash = lerp(4.0, 8.0, HashCell(cell + 71.5));
                        // Capped at 2 cells so the 5-wide X search below always reaches every dash.
                        float halfWidth = min(halfHeight * squash, 2.0);
                        float2 delta = (scaled - center) / float2(halfWidth, halfHeight);

                        float2 noiseSeed = cell * 7.31;
                        // Gentle wobble on the long edges, stronger tearing only near the dash ends.
                        float edgeWobble = ValueNoise(delta * float2(2.5, 0.8) + noiseSeed) * 2.0 - 1.0;
                        float endTear = ValueNoise(delta * float2(4.0, 3.0) + noiseSeed * 1.7) * 2.0 - 1.0;
                        float endWeight = smoothstep(0.45, 1.0, abs(delta.x));
                        float tornRadius = 1.0 + 0.12 * edgeWobble + 0.3 * endWeight * endTear;
                        float edgeDistance = length(delta) / max(tornRadius, 0.3);
                        float dabMask = 1.0 - smoothstep(0.9, 1.0, edgeDistance);

                        // Most dabs are cut along X into 2 or 3 dashes by hash-placed gaps.
                        float pieceCount = HashCell(cell + 63.7) < 0.5 ? 2.0 : 3.0;
                        float pieceCoord = (delta.x * 0.5 + 0.5) * pieceCount
                            + (HashCell(cell + 19.1) - 0.5) * 0.2;
                        float nearestBoundary = round(pieceCoord);
                        float isInnerBoundary = step(0.5, nearestBoundary) * step(nearestBoundary, pieceCount - 0.5);
                        float gapDistance = abs(pieceCoord - nearestBoundary);
                        float splitGate = step(HashCell(cell + 91.3), 0.7);
                        float gapMask = smoothstep(0.03, 0.07, gapDistance);
                        dabMask *= lerp(1.0, lerp(1.0, gapMask, isInnerBoundary), splitGate);

                        mask = max(mask, dabMask);
                    }
                }
                return (half)mask;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                float2 wxz = IN.positionWS.xz;
                float  t   = _Time.y * _RippleSpeed;

                // ---- painted ripple: two drifting samples, thresholded --------------------
                half n1 = SAMPLE_TEXTURE2D(_RippleTex, sampler_RippleTex, wxz / _RippleSize + float2(t, t * 0.6)).r;
                half n2 = SAMPLE_TEXTURE2D(_RippleTex, sampler_RippleTex, wxz / (_RippleSize * 1.7) - float2(t * 0.7, t * 0.3) + 0.5).g;
                half ripple = smoothstep(_RippleCut - 0.04h, _RippleCut + 0.04h, (n1 + n2) * 0.5h);
                half wobble = (n1 - 0.5h) * 2.0h;

                // sparse glints: a low-frequency mask keeps ripples to patches; skipped at full amount
                if (_GlintAmount < 0.999h)
                {
                    half glintNoise = SAMPLE_TEXTURE2D(_RippleTex, sampler_RippleTex, wxz / (_RippleSize * 3.0) + 0.27).r;
                    half glintCut = lerp(0.75h, 0.25h, _GlintAmount);
                    ripple *= smoothstep(glintCut - 0.05h, glintCut + 0.05h, glintNoise);
                }

                // shoreUv.y = 1 marks a mesh with baked horizontal shore distance (x); older meshes read 0
                bool shoreChannelValid = IN.shoreUv.y > 0.5;
                float shoreDistanceWobbled = IN.shoreUv.x + wobble * _FoamLineWobbleMetres;
                half wetBand = 0.0h;
                float wetBandLocalWidth = _WetBandWidthMetres;
                if (shoreChannelValid && _WetBandColor.a > 0.0h && _WetBandWidthMetres > 0.001)
                {
                    if (_WetBandWidthVariation > 0.0h)
                    {
                        float widthNoise = ValueNoise(wxz / 4.0) * 0.55 + ValueNoise(wxz / 1.2 + 4.3) * 0.3 + ValueNoise(wxz / 0.4 + 8.9) * 0.15;
                        widthNoise = lerp(0.25, 1.4, widthNoise);
                        wetBandLocalWidth = _WetBandWidthMetres * lerp(1.0, widthNoise, _WetBandWidthVariation);
                        wetBand = (half)pow(1.0 - saturate(shoreDistanceWobbled / max(wetBandLocalWidth, 0.001)), 1.6);
                    }
                    else
                        wetBand = 1.0h - smoothstep(_WetBandWidthMetres * 0.75, _WetBandWidthMetres, shoreDistanceWobbled);
                }
                ripple *= (1.0h - wetBand);

                // ---- depth of what is under this pixel ------------------------------------
                float2 screenUV = GetNormalizedScreenSpaceUV(IN.positionCS);
                float  rawDepth = SampleSceneDepth(screenUV);
                float  sceneEye = DepthToEye(rawDepth);
                float  waterEye = DepthToEye(IN.positionCS.z);
                float  eyeDiff  = max(sceneEye - waterEye, 0.0);

                // Convert the view-depth difference to a vertical (world) depth so the shoreline
                // width stays constant however the camera is tilted.
                float3 viewDir = GetWorldSpaceNormalizeViewDir(IN.positionWS);
                float  vertical = eyeDiff * max(abs(viewDir.y), 0.05);

                float d = vertical + wobble * _EdgeWobble;

                // ---- bands ----------------------------------------------------------------
                // width 0 must switch the stroke / band off entirely (negative wobbled d would otherwise still paint)
                half shore = _ShoreWidth > 0.001 ? 1.0h - smoothstep(0.0, _ShoreWidth, d) : 0.0h;
                half foamEdge = _FoamWidth * lerp(1.0h, n2 * 1.6h, _FoamRaggedness);
                half foam  = _FoamWidth > 0.001 ? (1.0h - smoothstep(_ShoreWidth, _ShoreWidth + max(foamEdge, 0.01), d)) * (1.0h - shore) : 0.0h;
                // softened depth drives only the colour ramp; bands and the foam line gate keep the sharp value
                float colourDepth = vertical;
                if (_DepthSoftenMetres > 0.0)
                    colourDepth = SoftenedWaterDepth(IN.positionWS, max(abs(viewDir.y), 0.05), vertical, _DepthSoftenMetres);
                half deep  = smoothstep(0.0, _DepthRamp, colourDepth);

                half4 col = lerp((half4)_ShallowColor, _DeepColor, deep);

                // Soft water edge: against a vertical wall the vertical depth jumps at once, so fade opacity in from the horizontal shore distance.
                if (_ShoreSoftMetres > 0.0 && shoreChannelValid)
                {
                    half shoreSoftOpacity = (half)smoothstep(0.0, _ShoreSoftMetres, max(IN.shoreUv.x, 0.0));
                    col.a *= lerp(0.12h, 1.0h, shoreSoftOpacity);
                }

                // kelp blotches: soft rounded dark patches, kept off the shallows next to the shore
                if (_KelpColor.a > 0.0h)
                {
                    float kelpNoise = ValueNoise(wxz / max(_KelpScaleMetres, 0.1)) * 0.7 + ValueNoise(wxz / max(_KelpScaleMetres * 0.4, 0.05) + 9.3) * 0.3;
                    float kelpShoreFade = shoreChannelValid ? smoothstep(0.6, 1.0, IN.shoreUv.x) : 1.0;
                    half kelpMask = (half)(smoothstep(0.5, 0.62, kelpNoise) * kelpShoreFade) * _KelpColor.a;
                    col.rgb = lerp(col.rgb, _KelpColor.rgb, kelpMask);
                    col.a   = lerp(col.a, 1.0h, kelpMask * 0.5h);
                }

                // pebble / sand islands just off the sand edge, with a thin dark ink rim where noise is just under the cut
                if (_IslandColor.a > 0.0h && shoreChannelValid && IN.shoreUv.x > 0.0 && IN.shoreUv.x < _IslandReachMetres)
                {
                    float islandNoise = ValueNoise(wxz / max(_IslandScaleMetres, 0.05)) * 0.7 + ValueNoise(wxz / max(_IslandScaleMetres * 0.4, 0.02) + 7.1) * 0.3;
                    float reachFraction = IN.shoreUv.x / max(_IslandReachMetres, 0.01);
                    float islandThreshold = lerp(0.5, 0.78, reachFraction);
                    float edgeFade = smoothstep(0.0, 0.1, IN.shoreUv.x);
                    half islandMask = (half)(smoothstep(islandThreshold, islandThreshold + 0.025, islandNoise) * edgeFade);
                    half rimMask = (half)(smoothstep(islandThreshold - 0.06, islandThreshold - 0.03, islandNoise) * (1.0 - smoothstep(islandThreshold - 0.005, islandThreshold + 0.01, islandNoise)) * edgeFade);
                    col.rgb = lerp(col.rgb, _IslandColor.rgb * 0.35h, rimMask * _IslandColor.a);
                    col.a   = lerp(col.a, 1.0h, rimMask * _IslandColor.a);
                    col.rgb = lerp(col.rgb, _IslandColor.rgb, islandMask * _IslandColor.a);
                    col.a   = lerp(col.a, 1.0h, islandMask * _IslandColor.a);
                }

                // pale ripple dabs (hash scatter); drift with the ripple speed, static when it is 0
                if (_RippleDabColor.a > 0.0h)
                {
                    half dabMask = RippleDabMask(wxz + float2(t, t * 0.6)) * (1.0h - wetBand) * _RippleDabColor.a;
                    col.rgb = lerp(col.rgb, _RippleDabColor.rgb, dabMask);
                    col.a   = lerp(col.a, 1.0h, dabMask * 0.6h);
                }

                col.rgb = lerp(col.rgb, col.rgb + _RippleColor.rgb * _RippleColor.a, ripple * (1.0h - foam));
                col.rgb = lerp(col.rgb, _FoamColor.rgb, foam * 0.85h);
                col.a   = lerp(col.a, 1.0h, foam * 0.6h);
                col.rgb = lerp(col.rgb, _ShoreColor.rgb, shore);
                col.a   = lerp(col.a, 1.0h, shore);

                // dark wet sand between the sand top and the foam line, with a broken ink edge at its outer boundary
                if (wetBand > 0.0h || (shoreChannelValid && _WetBandColor.a > 0.0h))
                {
                    half3 wetColor = _WetBandColor.rgb;
                    half bandStrength = wetBand * _WetBandColor.a;
                    col.rgb = lerp(col.rgb, wetColor, bandStrength);
                    col.a   = lerp(col.a, 1.0h, bandStrength);

                    float inkDistance = abs(shoreDistanceWobbled - wetBandLocalWidth * 0.875);
                    half inkKeep = smoothstep(_FoamLineBreakup - 0.1h, _FoamLineBreakup + 0.1h, n2);
                    half inkStrength = _WetBandWidthVariation > 0.0h ? 0.4h : 1.0h;
                    half ink = (1.0h - smoothstep(0.015, 0.03, inkDistance)) * inkKeep * _WetBandColor.a * inkStrength;
                    col.rgb = lerp(col.rgb, wetColor * 0.6h, ink);
                    col.a   = lerp(col.a, 1.0h, ink);
                }

                // broken pale line a little offshore; ripple noise removes part of it so it reads as dashes
                float lineSource = shoreChannelValid ? shoreDistanceWobbled : d;
                if (_FoamLineSmoothSource > 0.5 && shoreChannelValid)
                    lineSource = IN.shoreUv.x;
                float lineOffsetMetres = _FoamLineOffset;
                if (_FoamLineWaveMetres > 0.0 && _FoamLineSmoothSource > 0.5)
                    lineOffsetMetres += (AngularNoise(wxz / max(_FoamLineWaveScaleMetres, 0.1)) - 0.5) * 2.0 * _FoamLineWaveMetres;
                else if (_FoamLineWaveMetres > 0.0)
                    lineOffsetMetres += (ValueNoise(wxz / max(_FoamLineWaveScaleMetres, 0.1)) - 0.5) * 2.0 * _FoamLineWaveMetres;
                float lineDistance = abs(lineSource - lineOffsetMetres);
                float lineWidthMetres = _FoamLineWidth;
                if (_FoamLineSmoothSource > 0.0)
                    lineWidthMetres *= lerp(0.55, 1.35, ValueNoise(wxz / max(_FoamLineWaveScaleMetres * 0.5, 0.1) + 11.3));
                half foamLine = 1.0h - smoothstep(lineWidthMetres * 0.5, lineWidthMetres, lineDistance);
                // with the ink line on, a finer noise cuts dashes of roughly 0.3 to 2 m; both lines share the same cut
                half lineNoise = n2;
                if (_FoamLineGapScaleMetres > 0.0)
                    lineNoise = (half)ValueNoise(wxz / _FoamLineGapScaleMetres);
                else if (_FoamLineInkColor.a > 0.0h)
                    lineNoise = (half)(ValueNoise(wxz / 1.1) * 0.6 + ValueNoise(wxz / 0.45 + 3.7) * 0.4);
                half lineKeep = smoothstep(_FoamLineBreakup - 0.1h, _FoamLineBreakup + 0.1h, lineNoise);
                half lineGate = lineKeep * (shoreChannelValid ? 1.0h : (1.0h - shore));
                // only draw the line over shallow shelves; deeper water beside the shore gets none
                if (_FoamLineMaxDepthMetres > 0.0)
                    lineGate *= (half)(1.0 - smoothstep(_FoamLineMaxDepthMetres - 0.1, _FoamLineMaxDepthMetres + 0.1, vertical));
                if (_FoamLineInkColor.a > 0.0h)
                {
                    float inkDistanceFromLine = abs(lineSource - (lineOffsetMetres + _FoamLineWidth * 1.1));
                    half inkLine = (1.0h - smoothstep(_FoamLineWidth * 0.5, _FoamLineWidth, inkDistanceFromLine)) * lineGate * _FoamLineInkColor.a;
                    col.rgb = lerp(col.rgb, _FoamLineInkColor.rgb, inkLine);
                    col.a   = lerp(col.a, 1.0h, inkLine);
                }
                foamLine *= lineGate * _FoamLineColor.a;
                col.rgb = lerp(col.rgb, _FoamLineColor.rgb, foamLine);
                col.a   = lerp(col.a, 1.0h, foamLine);

                // main light colour + ambient only, so it sits with the ground's flat lighting
                Light mainLight = GetMainLight();
                half3 lighting = SampleSH(half3(0, 1, 0)) + mainLight.color * (_SunInfluence * StitchCloudSunMultiplier(IN.positionWS, mainLight.direction));
                lighting = min(lighting, (half3)_LightingMax);
                col.rgb *= lighting;

                col.rgb = MixFog(col.rgb, IN.fogFactor);                return col;
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
