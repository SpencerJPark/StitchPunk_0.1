// Painted/CliffFace - movable-cliff wall: flat facets, three-step facet tone, strip atlas (foot / body / lip bands).
// uv0 = (alongMetres, heightAboveFootMetres), uv1.x = wallHeightMetres. Normals flat per facet, horizontal.
// Atlas rows: 0.00-0.20 foot (bottom 1 m), 0.20-0.80 body (tiles every _BodyTileMetres), 0.80-1.00 lip (top 0.6 m). u = along / 16.
// Creases between facets come from the outline pass, not from this shader.

Shader "Painted/CliffFace"
{
    Properties
    {
        [NoScaleOffset] _FaceAtlas ("Face strip atlas (greyscale)", 2D) = "grey" {}
        _FaceColour ("Face (body) colour", Color) = (0.20, 0.24, 0.32, 1)
        _LipColour ("Lip colour", Color) = (0.30, 0.35, 0.44, 1)
        _FootColour ("Foot colour", Color) = (0.12, 0.14, 0.20, 1)
        _BodyTileMetres ("Body tile metres", Float) = 4
        _FacetToneSteps ("Facet tone steps (away, side, toward sun)", Vector) = (0.78, 0.92, 1.06, 0)
        _BackLitSideSteps ("Back-lit facet side steps", Vector) = (0.84, 1.0, 1.16, 0)
        _SunDirectionOverride ("Sun direction toward sun (w = 1 enables)", Vector) = (0, 0, 0, 0)
        _LipBandRangeMetres ("Lip band height range metres (min, max)", Vector) = (0.12, 1.3, 0, 0)
        _FootBandRangeMetres ("Foot band height range metres (min, max)", Vector) = (0.25, 1.9, 0, 0)
        _FacetValueJitter ("Per-facet value jitter", Range(0, 0.3)) = 0.12
        _FacetToneSoftness ("Facet tone softness (0 = three hard steps, 1 = continuous)", Range(0, 1)) = 0
        _ReliefShade ("Relief shade", Range(0, 1)) = 0
        _LedgeShade ("Ledge shade", Range(0, 1)) = 0
        [NoScaleOffset] _RimTransitionTex ("Rim transition strip (R dabs, G face ramp)", 2D) = "black" {}
        _RimTransition ("Rim transition: x dab strength, y face ramp strength, z depth fraction, w metres per tile", Vector) = (0, 0, 0.4, 8)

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
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
            "RenderPipeline" = "UniversalPipeline"
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _AmbientTint;
            half4  _FaceColour;
            half4  _LipColour;
            half4  _FootColour;
            float4 _FacetToneSteps;
            float4 _BackLitSideSteps;
            float4 _SunDirectionOverride;
            float4 _LipBandRangeMetres;
            float4 _FootBandRangeMetres;
            float  _FacetValueJitter;
            float  _FacetToneSoftness;
            float  _ReliefShade;
            float  _LedgeShade;
            float4 _RimTransition;
            #define RIM_CAP_TINT_STRENGTH 0.55
            #define RIM_CAP_MAX_DEPTH_FRACTION 0.25
            float  _BodyTileMetres;
            float  _ShadowStrength;
            float  _NdotLInfluence;
            float  _PointLightBoost;
        CBUFFER_END

        // Globals set by TerrainGradeApplier; outside the material CBUFFER so the SRP batcher is unaffected.
        float4 _CliffFaceColour;
        float4 _CliffLipColour;
        float4 _CliffFootColour;
        float  _CliffGradeColoursEnabled;
        float4 _CliffSnowColour;
        float4 _CliffSnowCover;
        float4 _CliffSnowDroop;

        float  _CliffGradeFaceAtlasEnabled;
        float  _CliffGradeFaceAtlasMetres;
        float4 _CliffWarmPlaneTint;
        float4 _CliffLowBank;
        float4 _CliffPaintedStep;
        float  _CliffRimInkOff;
        float4 _CliffWallShape;

        TEXTURE2D(_FaceAtlas);
        TEXTURE2D(_CliffGradeFaceAtlas);
        TEXTURE2D(_RimTransitionTex);
        SAMPLER(sampler_linear_repeat);
        SAMPLER(sampler_trilinear_repeat_aniso8);

        static const float AtlasMetresAlongPerRepeat = 16.0;
        static const float BandSeamHalfWidthMetres = 0.025;
        ENDHLSL

        // ------------------------------------------------------------------------------------
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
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
                float2 uv2        : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float2 uv         : TEXCOORD2;
                float  wallHeight : TEXCOORD3;
                half   fogFactor  : TEXCOORD4;
                float  reliefCode : TEXCOORD5;
                float  wallSkin   : TEXCOORD6;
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
                OUT.normalWS   = TransformObjectToWorldNormal(IN.normalOS);
                OUT.uv         = IN.uv;
                OUT.wallHeight = IN.uv1.x;
                OUT.reliefCode = IN.uv1.y;
                OUT.wallSkin   = IN.uv2.x;
                OUT.fogFactor  = ComputeFogFactor(OUT.positionCS.z);
                return OUT;
            }

            // Three hard tone steps by how much the facet faces the sun in plan, so neighbouring facets differ in value.
            float FacetToneStep(float3 normalWS)
            {
                float3 towardSun = _SunDirectionOverride.w > 0.5 ? _SunDirectionOverride.xyz : GetMainLight().direction;
                float2 sunPlan = towardSun.xz;
                float2 normalPlan = normalWS.xz;
                float sunPlanLength = length(sunPlan);
                float normalPlanLength = length(normalPlan);
                if (sunPlanLength < 0.0001 || normalPlanLength < 0.0001)
                    return _FacetToneSteps.y;
                float2 sunDirectionPlan = sunPlan / sunPlanLength;
                float2 normalDirectionPlan = normalPlan / normalPlanLength;
                float facing = dot(normalDirectionPlan, sunDirectionPlan);
                // Sun behind the cliff: every visible facet is "away", so split by which side of the sun line it leans.
                float side = normalDirectionPlan.x * sunDirectionPlan.y - normalDirectionPlan.y * sunDirectionPlan.x;

                float hardTone;
                if (facing < -0.33)
                {
                    float sideMultiplier = side < -0.2 ? _BackLitSideSteps.x : (side < 0.2 ? _BackLitSideSteps.y : _BackLitSideSteps.z);
                    hardTone = _FacetToneSteps.x * sideMultiplier;
                }
                else
                {
                    hardTone = facing < 0.33 ? _FacetToneSteps.y : _FacetToneSteps.z;
                }
                if (_FacetToneSoftness <= 0.0)
                    return hardTone;

                // Continuous counterpart: flat facets differ slightly across minor creases, real juts still step.
                float facingTone = facing < 0.0 ? lerp(_FacetToneSteps.x, _FacetToneSteps.y, facing + 1.0)
                                                : lerp(_FacetToneSteps.y, _FacetToneSteps.z, facing);
                float sideMultiplierSoft = side < 0.0 ? lerp(_BackLitSideSteps.x, _BackLitSideSteps.y, side + 1.0)
                                                      : lerp(_BackLitSideSteps.y, _BackLitSideSteps.z, side);
                float backLitBlend = 1.0 - smoothstep(-0.45, -0.2, facing);
                float softTone = lerp(facingTone, _FacetToneSteps.x * sideMultiplierSoft, backLitBlend);
                return lerp(hardTone, softTone, _FacetToneSoftness);
            }

            float BandNoiseHash(float cell)
            {
                return frac(sin(cell * 127.1 + 311.7) * 43758.5453);
            }

            float BandValueNoise(float position)
            {
                float cell = floor(position);
                float local = frac(position);
                float smoothLocal = local * local * (3.0 - 2.0 * local);
                return lerp(BandNoiseHash(cell), BandNoiseHash(cell + 1.0), smoothLocal);
            }

            // Two scales (2.5 m and 0.7 m), contrast-stretched; smooth in alongMetres so the band height has no derivative jumps.
            float BandHeightNoise(float alongMetres, float seed)
            {
                float broad = BandValueNoise(alongMetres / 2.5 + seed);
                float fine = BandValueNoise(alongMetres / 0.7 + seed * 3.1 + 40.0);
                return saturate((broad * 0.65 + fine * 0.35 - 0.5) * 1.8 + 0.5);
            }

            float FacetValueHash(float3 normalWS)
            {
                float quantisedAngle = round(atan2(normalWS.z, normalWS.x) * (64.0 / 6.2831853));
                return frac(sin(quantisedAngle * 12.9898 + 78.233) * 43758.5453) * 2.0 - 1.0;
            }

            float SnowCellHash(float2 cell, float seed)
            {
                return frac(sin(dot(cell, float2(127.1, 311.7)) + seed * 17.31) * 43758.5453);
            }

            float SnowValueNoise2D(float2 position)
            {
                float2 cell = floor(position);
                float2 blend = frac(position);
                blend = blend * blend * (3.0 - 2.0 * blend);
                float lower = lerp(SnowCellHash(cell, 5.0), SnowCellHash(cell + float2(1.0, 0.0), 5.0), blend.x);
                float upper = lerp(SnowCellHash(cell + float2(0.0, 1.0), 5.0), SnowCellHash(cell + float2(1.0, 1.0), 5.0), blend.x);
                return lerp(lower, upper, blend.y);
            }

            // ~40 % of the wall gets near-zero, clump centres get up to 1.5x, so dabs gather in clusters with dark gaps.
            float SnowClumpField(float2 wallPosition)
            {
                float clumpNoise = SnowValueNoise2D(wallPosition / 1.1 + 31.7) * 0.6 + SnowValueNoise2D(wallPosition / 0.45 + 83.1) * 0.4;
                return smoothstep(0.42, 0.68, clumpNoise) * 1.5;
            }

            // Jittered grid of soft translucent dabs, a bit wider than tall (3x3 cells searched so big dabs are not clipped at cell edges).
            // Each cell has a random threshold; the dab shows when it is below coverage scaled by the clump field at the dab centre
            // (skipped within 0.15 m of the wall top so the lip stays continuous). Dab opacity is hashed per dab, fainter further below
            // the rim (rimDepth > 0 enables that; dabs near the foot climb stay full). Masks accumulate as 1-(1-a)(1-b) so overlaps blend.
            // ringTerm: ~1 on a soft lighter ring at 60-85 % of the radius, ~0.4 in the centre and on the lower third.
            float SnowDabGrid(float2 position, float cellMetres, float2 offsetMetres, float radiusMin, float radiusMax,
                              float coverage, float seed, float wallHeight, float peakOpacityMin, float peakOpacityMax,
                              float rimDepth, float footClimb, out float ringTerm)
            {
                ringTerm = 1.0;
                if (coverage <= 0.0)
                    return 0.0;
                float2 gridPosition = (position + offsetMetres) / cellMetres;
                float2 baseCell = floor(gridPosition);
                float accumulatedMask = 0.0;
                float strongestContribution = 0.0;
                for (int offsetY = -1; offsetY <= 1; offsetY++)
                {
                    for (int offsetX = -1; offsetX <= 1; offsetX++)
                    {
                        float2 cell = baseCell + float2(offsetX, offsetY);
                        float threshold = SnowCellHash(cell, seed);
                        if (threshold >= coverage * 1.5)
                            continue;
                        float2 jitter = float2(SnowCellHash(cell, seed + 10.0), SnowCellHash(cell, seed + 20.0)) - 0.5;
                        float2 centre = (cell + 0.5 + jitter * 0.6) * cellMetres;
                        float centreHeightBelowTop = wallHeight - (centre.y - offsetMetres.y);
                        float clump = centreHeightBelowTop < 0.15 ? 1.0 : SnowClumpField(centre - offsetMetres);
                        if (threshold >= coverage * clump)
                            continue;
                        float radius = lerp(radiusMin, radiusMax, SnowCellHash(cell, seed + 30.0));
                        float2 delta = (position + offsetMetres) - centre;
                        float2 squashedDelta = float2(delta.x / 1.25, delta.y);
                        float normalisedDistance = length(squashedDelta) / radius;
                        float dabMask = 1.0 - smoothstep(0.35, 1.0, normalisedDistance);

                        float peakOpacity = lerp(peakOpacityMin, peakOpacityMax, SnowCellHash(cell, seed + 40.0));
                        float depthOpacity = 1.0;
                        if (rimDepth > 0.0)
                        {
                            float rimFade = lerp(1.0, 0.45, saturate(centreHeightBelowTop / max(rimDepth, 0.001)));
                            float centreHeightAboveFoot = centre.y - offsetMetres.y;
                            float footFull = footClimb > 0.0 ? 1.0 - smoothstep(0.0, max(footClimb, 0.001), centreHeightAboveFoot) : 0.0;
                            depthOpacity = max(rimFade, footFull);
                        }
                        float contribution = dabMask * peakOpacity * depthOpacity;

                        float centreToRing = lerp(0.4, 1.0, smoothstep(0.3, 0.6, normalisedDistance));
                        float lowerThird = lerp(0.4, 1.0, smoothstep(-0.5, -0.2, delta.y / radius));
                        float dabRingTerm = centreToRing * lowerThird;

                        accumulatedMask = 1.0 - (1.0 - accumulatedMask) * (1.0 - contribution);
                        if (contribution > strongestContribution)
                        {
                            strongestContribution = contribution;
                            ringTerm = dabRingTerm;
                        }
                    }
                }
                return saturate(accumulatedMask);
            }

            // Snow spill over the rim and climb from the foot. A dab exists when its cell hash is below a coverage decided at the dab
            // centre: solid in the first 0.25 of the depth, then falling off (wandering reach along the wall, clumped mid-depth).
            // Dabs are evaluated in a space where height is divided by 1.5, so they read round under the downward camera.
            float RimAndFootDabGrid(float2 position, float cellMetres, float2 offsetMetres, float radiusMin, float radiusMax,
                                    float rimCoverage, float rimDepth, float footClimb, float seed, float wallHeight,
                                    float peakOpacityMin, float peakOpacityMax, out float ringTerm)
            {
                ringTerm = 1.0;
                if (rimCoverage <= 0.0 && footClimb <= 0.0)
                    return 0.0;
                float2 stretchedCellMetres = float2(cellMetres, cellMetres * 1.5);
                float2 gridPosition = (position + offsetMetres) / stretchedCellMetres;
                float2 baseCell = floor(gridPosition);
                float accumulatedMask = 0.0;
                float strongestContribution = 0.0;
                for (int offsetY = -1; offsetY <= 1; offsetY++)
                {
                    for (int offsetX = -1; offsetX <= 1; offsetX++)
                    {
                        float2 cell = baseCell + float2(offsetX, offsetY);
                        float threshold = SnowCellHash(cell, seed);
                        float2 jitter = float2(SnowCellHash(cell, seed + 10.0), SnowCellHash(cell, seed + 20.0)) - 0.5;
                        float2 centre = (cell + 0.5 + jitter * 0.6) * stretchedCellMetres;
                        float centreAlongMetres = centre.x - offsetMetres.x;
                        float centreHeightAboveFoot = centre.y - offsetMetres.y;
                        float centreHeightBelowTop = wallHeight - centreHeightAboveFoot;

                        float rimCoverageAtCentre = 0.0;
                        float rimDepthFraction = 1.0;
                        if (rimCoverage > 0.0)
                        {
                            float rimReach = max(rimDepth * lerp(0.6, 1.4, BandValueNoise(centreAlongMetres / 3.0 + 41.3)), 0.001);
                            rimDepthFraction = saturate(centreHeightBelowTop / rimReach);
                            rimCoverageAtCentre = rimCoverage * pow(1.0 - smoothstep(0.0, 1.0, rimDepthFraction), 1.5);
                        }
                        float footCoverageAtCentre = 0.0;
                        float footDepthFraction = 1.0;
                        if (footClimb > 0.0)
                        {
                            float footReach = max(footClimb * lerp(0.6, 1.4, BandValueNoise(centreAlongMetres / 3.0 + 77.9)), 0.001);
                            footDepthFraction = saturate(centreHeightAboveFoot / footReach);
                            footCoverageAtCentre = 0.85 * pow(1.0 - smoothstep(0.0, 1.0, footDepthFraction), 1.5);
                            if (centreHeightAboveFoot < 0.08 * footClimb)
                                footCoverageAtCentre = 1.0;
                        }
                        float baseCoverage = max(rimCoverageAtCentre, footCoverageAtCentre);
                        if (baseCoverage <= 0.0 || threshold >= baseCoverage * 1.5)
                            continue;
                        float midDepthFraction = rimCoverageAtCentre >= footCoverageAtCentre ? rimDepthFraction : footDepthFraction;
                        float clump = lerp(1.0, SnowClumpField(float2(centreAlongMetres, centreHeightAboveFoot)), smoothstep(0.2, 0.5, midDepthFraction));
                        if (threshold >= baseCoverage * clump)
                            continue;
                        float coverageFraction = saturate(baseCoverage);
                        float radius = lerp(radiusMin, radiusMax, SnowCellHash(cell, seed + 30.0)) * lerp(0.5, 1.0, coverageFraction);
                        float2 delta = (position + offsetMetres) - centre;
                        float2 stretchedDelta = float2(delta.x, delta.y / 1.5);
                        float normalisedDistance = length(stretchedDelta) / max(radius, 0.001);
                        float dabMask = 1.0 - smoothstep(0.65, 1.0, normalisedDistance);

                        float peakOpacity = lerp(peakOpacityMin, peakOpacityMax, SnowCellHash(cell, seed + 40.0));
                        float contribution = dabMask * lerp(peakOpacity, 1.0, coverageFraction * coverageFraction);

                        float centreToRing = lerp(0.4, 1.0, smoothstep(0.3, 0.6, normalisedDistance));
                        float lowerThird = lerp(0.4, 1.0, smoothstep(-0.5, -0.2, stretchedDelta.y / max(radius, 0.001)));
                        float dabRingTerm = centreToRing * lowerThird;

                        accumulatedMask = 1.0 - (1.0 - accumulatedMask) * (1.0 - contribution);
                        if (contribution > strongestContribution)
                        {
                            strongestContribution = contribution;
                            ringTerm = dabRingTerm;
                        }
                    }
                }
                return saturate(accumulatedMask);
            }

            // Hanging moss lobes along the lip. Two layers of cells (second offset half a cell), each lobe with a jittered centre,
            // hashed width and length, and a rounded-bottom depth profile. edgeFactor is 0.6 near a lobe's bottom boundary, else 1.
            float RimDroopLobeMask(float alongMetres, float heightBelowTop, float antialiasWidth, float4 droop, out float edgeFactor)
            {
                float lobeWidthMetres = max(droop.w, 0.05);
                float deepestInsideMetres = -1.0;
                float alongClump = lerp(0.15, 1.3, BandValueNoise(alongMetres / 2.0 + 11.0));
                // A torn boundary, not a clean arc (round 16: even round lobes read as a scalloped pelmet).
                float tornHeightBelowTop = heightBelowTop + 0.07 * (SnowValueNoise2D(float2(alongMetres / 0.11, heightBelowTop / 0.09)) - 0.5);
                for (int layer = 0; layer < 2; layer++)
                {
                    float layerWidthMetres = lobeWidthMetres * (layer == 0 ? 1.0 : 0.62);
                    float gridPosition = alongMetres / layerWidthMetres - 0.37 * layer;
                    float baseCell = floor(gridPosition);
                    for (int neighbour = -1; neighbour <= 1; neighbour++)
                    {
                        float cell = baseCell + neighbour;
                        float2 cellKey = float2(cell, 3.0 + layer * 7.0);
                        float presenceHash = SnowCellHash(cellKey, 71.0);
                        if (presenceHash < 0.35)
                            continue;
                        float centreCells = cell + 0.5 + (SnowCellHash(cellKey, 72.0) - 0.5) * 0.6;
                        float halfWidthCells = lerp(0.35, 0.75, SnowCellHash(cellKey, 73.0));
                        float lobeLength = lerp(droop.y, droop.z, pow(SnowCellHash(cellKey, 74.0), 1.6)) * alongClump;
                        float profile = (gridPosition - centreCells) / halfWidthCells;
                        // Lean the lobe left or right and vary blunt to pointed, so neighbours never repeat one shape.
                        profile = profile + (SnowCellHash(cellKey, 75.0) - 0.5) * 0.8 * (1.0 - abs(profile));
                        float tipSharpness = lerp(0.35, 1.8, SnowCellHash(cellKey, 76.0));
                        float lobeDepth = lobeLength * pow(saturate(1.0 - profile * profile), tipSharpness);
                        deepestInsideMetres = max(deepestInsideMetres, lobeDepth - tornHeightBelowTop);
                    }
                }
                edgeFactor = lerp(0.6, 1.0, smoothstep(0.0, 0.025, deepestInsideMetres));
                return saturate(deepestInsideMetres / max(antialiasWidth, 0.0005) * 0.5 + 0.5) * step(-antialiasWidth, deepestInsideMetres);
            }

            // Short random-angle needle strokes on a 0.10 x 0.08 m grid (3x3 cells searched so strokes cross cell borders).
            // Returns x = dark needle mask, y = lit needle mask.
            float2 BankNeedleMasks(float2 position, float edgeSoftness)
            {
                float2 cellMetres = float2(0.10, 0.08);
                float2 baseCell = floor(position / cellMetres);
                float darkMask = 0.0;
                float litMask = 0.0;
                for (int offsetY = -1; offsetY <= 1; offsetY++)
                {
                    for (int offsetX = -1; offsetX <= 1; offsetX++)
                    {
                        float2 cell = baseCell + float2(offsetX, offsetY);
                        if (SnowCellHash(cell, 61.0) >= 0.55)
                            continue;
                        float2 jitter = float2(SnowCellHash(cell, 62.0), SnowCellHash(cell, 63.0)) - 0.5;
                        float2 centre = (cell + 0.5 + jitter * 0.6) * cellMetres;
                        float strokeLength = lerp(0.05, 0.09, SnowCellHash(cell, 64.0));
                        float strokeThickness = lerp(0.006, 0.010, SnowCellHash(cell, 65.0));
                        float strokeAngle = radians(lerp(-70.0, 70.0, SnowCellHash(cell, 66.0)));
                        float2 strokeDirection = float2(cos(strokeAngle), sin(strokeAngle));
                        float2 delta = position - centre;
                        float alongStroke = dot(delta, strokeDirection);
                        float acrossStroke = dot(delta, float2(-strokeDirection.y, strokeDirection.x));
                        float alongClamped = clamp(alongStroke, -strokeLength * 0.5, strokeLength * 0.5);
                        float distanceToStroke = length(float2(alongStroke - alongClamped, acrossStroke));
                        float halfThickness = strokeThickness * 0.5;
                        float strokeMask = 1.0 - smoothstep(halfThickness - edgeSoftness * 0.5, halfThickness + edgeSoftness * 0.5, distanceToStroke);
                        if (SnowCellHash(cell, 67.0) < 0.5)
                            darkMask = max(darkMask, strokeMask);
                        else
                            litMask = max(litMask, strokeMask);
                    }
                }
                return float2(darkMask, litMask);
            }

            // Up-facing treads have near-constant wall v, so wall gradients collapse to mip 0 and alias; planar world-xz sampling keeps proper gradients there.
            float4 SampleAtlasBlendedForUpFacing(TEXTURE2D_PARAM(atlas, samplerState), float2 wallUv, float2 wallGradX, float2 wallGradY, float2 planarUv, float2 planarGradX, float2 planarGradY, float upFacing)
            {
                float4 wallValue = SAMPLE_TEXTURE2D_GRAD(atlas, samplerState, wallUv, wallGradX, wallGradY);
                float4 planarValue = SAMPLE_TEXTURE2D_GRAD(atlas, samplerState, planarUv, planarGradX, planarGradY);
                return lerp(wallValue, planarValue, upFacing);
            }

            float PaintedRaggedHash(float2 latticePoint) { return frac(sin(dot(latticePoint, float2(127.1, 311.7))) * 43758.5453); }
            float PaintedRaggedValueNoise(float2 position)
            {
                float2 cell = floor(position);
                float2 local = frac(position);
                float2 smoothLocal = local * local * (3.0 - 2.0 * local);
                float lowerRow = lerp(PaintedRaggedHash(cell), PaintedRaggedHash(cell + float2(1.0, 0.0)), smoothLocal.x);
                float upperRow = lerp(PaintedRaggedHash(cell + float2(0.0, 1.0)), PaintedRaggedHash(cell + float2(1.0, 1.0)), smoothLocal.x);
                return lerp(lowerRow, upperRow, smoothLocal.y);
            }
            float RimFillDabCoverage(float2 worldXZ, float fillFraction01)
            {
                float dabNoise = PaintedRaggedValueNoise(worldXZ / 0.7 + 331.7);
                float dabThreshold = lerp(0.72, -0.1, saturate(fillFraction01));
                return smoothstep(dabThreshold - 0.07, dabThreshold + 0.07, dabNoise);
            }

            half4 frag(Varyings IN, bool isFrontFace : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                float3 normalWS = normalize(IN.normalWS) * (isFrontFace ? 1.0 : -1.0);
                float upFacing = smoothstep(0.55, 0.8, normalWS.y);
                float atlasPlanarBlend = 0.0; // wall-uv atlas everywhere: the planar switch on the fillet made the shoulder a different, paler texture
                float2 planarUvBase = IN.positionWS.xz / 8.0;
                float2 planarGradX = ddx(planarUvBase);
                float2 planarGradY = ddy(planarUvBase);

                float heightAboveFoot = IN.uv.y;
                float wallHeight = max(IN.wallHeight, 0.01);
                float heightBelowTop = wallHeight - heightAboveFoot;
                float atlasU = IN.uv.x / AtlasMetresAlongPerRepeat;
                float bodyTile = max(_BodyTileMetres, 0.01);

                // Bands shrink on low walls so the body rows (ink hatching) still show.
                float localLipBand = lerp(_LipBandRangeMetres.x, _LipBandRangeMetres.y, BandHeightNoise(IN.uv.x, 3.7));
                float localFootBand = lerp(_FootBandRangeMetres.x, _FootBandRangeMetres.y, BandHeightNoise(IN.uv.x, 11.3));
                float lipBand = max(min(localLipBand, wallHeight * 0.3), 0.01);
                float footBand = max(min(localFootBand, wallHeight * 0.3), 0.01);
                float seamHalfWidth = min(BandSeamHalfWidthMetres, min(lipBand, footBand) * 0.25);
                float bodyHeight = max(wallHeight - lipBand - footBand, 0.01);
                bool bodyIsSqueezed = bodyHeight < bodyTile;
                float bodyTileUsed = bodyIsSqueezed ? bodyHeight : bodyTile;

                float footV = 0.2 * saturate(heightAboveFoot / footBand);
                float bodyV = 0.2 + 0.6 * (bodyIsSqueezed ? saturate((heightAboveFoot - footBand) / bodyHeight) : frac((heightAboveFoot - footBand) / bodyTile));
                float lipV  = 0.8 + 0.2 * saturate(1.0 - heightBelowTop / lipBand);

                // Explicit gradients: frac() on the body row would otherwise pick the lowest mip at each tile seam.
                float2 gradientX = float2(ddx(atlasU), ddx(heightAboveFoot));
                float2 gradientY = float2(ddy(atlasU), ddy(heightAboveFoot));
                float2 footGradX = gradientX * float2(1, 0.2 / footBand);
                float2 footGradY = gradientY * float2(1, 0.2 / footBand);
                float2 bodyGradX = gradientX * float2(1, 0.6 / bodyTileUsed);
                float2 bodyGradY = gradientY * float2(1, 0.6 / bodyTileUsed);
                float2 lipGradX  = gradientX * float2(1, 0.2 / lipBand);
                float2 lipGradY  = gradientY * float2(1, 0.2 / lipBand);

                bool useWholeFaceAtlas = _CliffGradeFaceAtlasEnabled > 0.5 && _CliffGradeFaceAtlasMetres > 0.01;
                float wholeFaceMetres = max(_CliffGradeFaceAtlasMetres, 0.01);
                float2 wholeFaceGradX = float2(ddx(atlasU), ddx(heightBelowTop) / wholeFaceMetres);
                float2 wholeFaceGradY = float2(ddy(atlasU), ddy(heightBelowTop) / wholeFaceMetres);
                // Gradients taken outside the low-bank branch so derivatives stay uniform.
                float bankEdgeSoftness = max(fwidth(heightBelowTop), 0.002);
                // Per-triangle normal: interpolated vertex normals spread a course-joint step over the whole course (round 16),
                // so ledge treads and undersides are shaded from the facet itself. Derivatives stay outside every branch.
                float3 facetNormalWS = normalize(cross(ddy(IN.positionWS), ddx(IN.positionWS)));
                facetNormalWS *= dot(facetNormalWS, normalWS) < 0.0 ? -1.0 : 1.0;
                float bankHatchSoftness = clamp(fwidth(IN.uv.x + heightAboveFoot * 0.7) / 0.12, 0.01, 0.5);

                float footValue;
                float bodyValue;
                float lipValue;
                if (_CliffGradeFaceAtlasEnabled > 0.5)
                {
                    footValue = SampleAtlasBlendedForUpFacing(TEXTURE2D_ARGS(_CliffGradeFaceAtlas, sampler_trilinear_repeat_aniso8), float2(atlasU, footV), footGradX, footGradY, planarUvBase + float2(0.0, 0.1), planarGradX, planarGradY, atlasPlanarBlend).r;
                    bodyValue = SampleAtlasBlendedForUpFacing(TEXTURE2D_ARGS(_CliffGradeFaceAtlas, sampler_trilinear_repeat_aniso8), float2(atlasU, bodyV), bodyGradX, bodyGradY, planarUvBase + float2(0.31, 0.5), planarGradX, planarGradY, atlasPlanarBlend).r;
                    lipValue  = SampleAtlasBlendedForUpFacing(TEXTURE2D_ARGS(_CliffGradeFaceAtlas, sampler_trilinear_repeat_aniso8), float2(atlasU, lipV), lipGradX, lipGradY, planarUvBase + float2(0.67, 0.9), planarGradX, planarGradY, atlasPlanarBlend).r;
                }
                else
                {
                    footValue = SampleAtlasBlendedForUpFacing(TEXTURE2D_ARGS(_FaceAtlas, sampler_trilinear_repeat_aniso8), float2(atlasU, footV), footGradX, footGradY, planarUvBase + float2(0.0, 0.1), planarGradX, planarGradY, atlasPlanarBlend).r;
                    bodyValue = SampleAtlasBlendedForUpFacing(TEXTURE2D_ARGS(_FaceAtlas, sampler_trilinear_repeat_aniso8), float2(atlasU, bodyV), bodyGradX, bodyGradY, planarUvBase + float2(0.31, 0.5), planarGradX, planarGradY, atlasPlanarBlend).r;
                    lipValue  = SampleAtlasBlendedForUpFacing(TEXTURE2D_ARGS(_FaceAtlas, sampler_trilinear_repeat_aniso8), float2(atlasU, lipV), lipGradX, lipGradY, planarUvBase + float2(0.67, 0.9), planarGradX, planarGradY, atlasPlanarBlend).r;
                }

                // Foot wins over body, seams blended over 5 cm; the lip band is removed so the body rock continues to the rim.
                float lipWeight = 0.0;
                float footWeight = (1.0 - smoothstep(footBand - seamHalfWidth, footBand + seamHalfWidth, heightAboveFoot)) * (1.0 - lipWeight);
                float bodyWeight = saturate(1.0 - lipWeight - footWeight);

                bool useGradeColours = _CliffGradeColoursEnabled > 0.5;
                float3 faceColour = useGradeColours ? _CliffFaceColour.rgb : _FaceColour.rgb;
                float3 lipColour = faceColour;
                float3 footColour = useGradeColours ? _CliffFootColour.rgb : _FootColour.rgb;

                float3 albedo = lipValue * lipWeight * lipColour
                              + footValue * footWeight * footColour
                              + bodyValue * bodyWeight * faceColour;
                if (useWholeFaceAtlas)
                {
                    float2 wholeFaceUv = float2(atlasU, 1.0 - heightBelowTop / _CliffGradeFaceAtlasMetres);
                    float4 wholeFaceSample = SampleAtlasBlendedForUpFacing(TEXTURE2D_ARGS(_CliffGradeFaceAtlas, sampler_trilinear_repeat_aniso8), wholeFaceUv, wholeFaceGradX, wholeFaceGradY, planarUvBase + float2(0.45, 0.7), planarGradX, planarGradY, atlasPlanarBlend);
                    float wholeFaceWarmth = 1.0 - wholeFaceSample.a;
                    float footFade = smoothstep(0.0, min(1.6, wallHeight * 0.45), heightAboveFoot);
                    float lipFade = 1.0 - smoothstep(0.35, 0.7, heightBelowTop);
                    float3 wholeFaceBase = lerp(footColour, faceColour, footFade);
                    wholeFaceBase = lerp(wholeFaceBase, lipColour, lipFade);
                    float3 warmPlaneTint = dot(_CliffWarmPlaneTint.rgb, 1.0) > 0.0 ? _CliffWarmPlaneTint.rgb : float3(1.0, 1.0, 1.0);
                    albedo = wholeFaceSample.r * wholeFaceBase;
                    albedo = lerp(albedo, albedo * warmPlaneTint, wholeFaceWarmth);
                }

                // The mesher tags each plateau's wall skin in uv2.x (1 = earth bank); a zero bank colour falls back to rock so unconfigured scenes do not go black.
                // The shared rim shoulder faces up on every wall, so the top 12 cm never counts as bank (it browned the Edges3 sand edge, round 10).
                bool isLowBank = IN.wallSkin > 0.5 && IN.wallSkin < 1.5 && dot(_CliffLowBank.rgb, float3(1.0, 1.0, 1.0)) > 0.0 && heightBelowTop > 0.12;
                if (isLowBank)
                {
                    float bankHeightFraction = heightAboveFoot / wallHeight;
                    float3 bankColour = _CliffLowBank.rgb * lerp(0.55, 1.0, bankHeightFraction);
                    float3 bankInkColour = bankColour * 0.25;
                    float3 bankBaseColour = bankColour;

                    // All-zero vector (old presets) keeps the original look: full pale edge, no variation, no litter.
                    float wallShapeSum = dot(abs(_CliffWallShape), float4(1.0, 1.0, 1.0, 1.0));
                    float bankWidthVariation = saturate(_CliffWallShape.x);
                    float bankNeedleLitter = saturate(_CliffWallShape.y);
                    float bankPaleEdgeStrength = wallShapeSum > 0.0 ? saturate(_CliffWallShape.z) : 1.0;

                    float raggedBoundaryNoise = BandValueNoise(IN.uv.x / 4.0 + 11.3) * 0.55
                                              + BandValueNoise(IN.uv.x / 1.2 + 27.9) * 0.30
                                              + BandValueNoise(IN.uv.x / 0.4 + 53.1) * 0.15;
                    // Summed octaves sit near 0.5; the smoothstep spreads them so the band visibly swells and thins (round 10: it read even).
                    float visibleBandDepth = wallHeight * lerp(1.0, lerp(0.08, 1.0, smoothstep(0.3, 0.7, raggedBoundaryNoise)), bankWidthVariation);
                    float bankBandEnabled = bankWidthVariation > 0.0 ? 1.0 : 0.0;
                    float belowBandMask = smoothstep(visibleBandDepth - bankEdgeSoftness, visibleBandDepth + bankEdgeSoftness, heightBelowTop) * bankBandEnabled;
                    float bandSeamBottom = visibleBandDepth + 0.015;
                    float bandSeamMask = smoothstep(visibleBandDepth, visibleBandDepth + bankEdgeSoftness, heightBelowTop)
                                       * (1.0 - smoothstep(bandSeamBottom, bandSeamBottom + bankEdgeSoftness, heightBelowTop))
                                       * bankBandEnabled;
                    float bandSeamKept = BandNoiseHash(floor(IN.uv.x / 0.35) + 5.0) < 0.7 ? 1.0 : 0.0;

                    float paleEdgeDepth = wallHeight * (0.14 + 0.10 * BandValueNoise(IN.uv.x / 0.7 + 3.1));
                    // Pale edge breaks along the run so the bank reads lumpy, not a kerb.
                    float paleEdgeMask = (1.0 - smoothstep(paleEdgeDepth - bankEdgeSoftness, paleEdgeDepth + bankEdgeSoftness, heightBelowTop))
                                       * smoothstep(0.35, 0.6, BandValueNoise(IN.uv.x / 0.9));
                    bankColour = lerp(bankColour, bankColour * 1.9, paleEdgeMask * bankPaleEdgeStrength);

                    float inkLineBottom = paleEdgeDepth + 0.015;
                    float inkLineMask = smoothstep(paleEdgeDepth, paleEdgeDepth + bankEdgeSoftness, heightBelowTop)
                                      * (1.0 - smoothstep(inkLineBottom, inkLineBottom + bankEdgeSoftness, heightBelowTop))
                                      * bankPaleEdgeStrength
                                      * smoothstep(0.45, 0.7, BandValueNoise(IN.uv.x / 1.3 + 9.1)); // ink line breaks along the run

                    // Strokes lean about 35 degrees: stripe coordinate drifts 0.7 m along per metre of height.
                    float hatchStripeCoordinate = (IN.uv.x + heightAboveFoot * 0.7) / 0.12;
                    float hatchStripeIndex = floor(hatchStripeCoordinate);
                    float hatchStripeFraction = frac(hatchStripeCoordinate);
                    float hatchStrokeMask = 1.0 - smoothstep(0.18, 0.18 + bankHatchSoftness, hatchStripeFraction);
                    float hatchStripeKept = BandNoiseHash(hatchStripeIndex) < 0.6 ? 1.0 : 0.0;
                    float hatchZoneMask = 1.0 - smoothstep(wallHeight * 0.75 - bankEdgeSoftness, wallHeight * 0.75 + bankEdgeSoftness, heightAboveFoot);
                    float hatchMask = hatchStrokeMask * hatchStripeKept * hatchZoneMask * (1.0 - bankNeedleLitter);

                    float3 bankSurface = lerp(bankColour, bankInkColour, saturate(max(inkLineMask, hatchMask)));
                    float2 needleMasks = BankNeedleMasks(float2(IN.uv.x, heightAboveFoot), bankEdgeSoftness);
                    float needleVisible = bankNeedleLitter * (1.0 - belowBandMask);
                    bankSurface = lerp(bankSurface, bankBaseColour * 0.35, needleMasks.x * needleVisible);
                    bankSurface = lerp(bankSurface, bankBaseColour * 1.45, needleMasks.y * needleVisible);

                    albedo = lerp(bankSurface, bankBaseColour * 0.28, belowBandMask);
                    albedo = lerp(albedo, bankBaseColour * 0.15, bandSeamMask * bandSeamKept);
                }

                // Rock-skin steps this low draw as one flat painted colour: no atlas columns, hatching or ink.
                bool isPaintedStep = IN.wallSkin < 0.5 && _CliffPaintedStep.w > 0.0 && wallHeight <= _CliffPaintedStep.w;
                if (isPaintedStep)
                    albedo = _CliffPaintedStep.rgb * lerp(0.9, 1.05, BandValueNoise(IN.uv.x / 2.0));

                // Relief walls (uv1.y >= 1): recesses dark, bulged column faces lifted. Flat walls carry 0 and skip this.
                // Zero relief is exactly 1.0, so a >= 1.0 test flipped per pixel on interpolation rounding (the shoulder stipple, round 12).
                if (!isPaintedStep && IN.reliefCode >= 0.5)
                {
                    float reliefFraction = saturate(IN.reliefCode - 1.0);
                    albedo *= lerp(1.0 - 0.55 * _ReliefShade, 1.0 + 0.25 * _ReliefShade, smoothstep(0.0, 1.0, reliefFraction));
                    float treadZone = step(0.45, heightBelowTop) * step(0.3, heightAboveFoot);
                    albedo *= lerp(1.0, 0.3, smoothstep(0.04, 0.3, -facetNormalWS.y) * treadZone * _LedgeShade);
                    albedo *= 1.0 + 0.5 * _LedgeShade * treadZone * smoothstep(0.35, 0.75, facetNormalWS.y);
                }

                // On the rounded rim fillet the normal tilts up and catches a highlight; light it with the wall's outward horizontal normal instead.
                float3 horizontalNormalWS = float3(normalWS.x, 0.0, normalWS.z);
                float horizontalNormalLength = length(horizontalNormalWS);
                float3 lightingNormalWS = horizontalNormalLength > 0.2
                    ? lerp(normalWS, horizontalNormalWS / horizontalNormalLength, upFacing)
                    : normalWS;
                lightingNormalWS = normalize(lightingNormalWS);
                float facetTone = isPaintedStep ? 1.0 : FacetToneStep(lightingNormalWS);
                albedo *= facetTone;
                // Jitter hash flips value across minor creases, so soft tone mutes it.
                if (!isPaintedStep)
                    albedo *= 1.0 + _FacetValueJitter * (1.0 - 0.8 * _FacetToneSoftness) * FacetValueHash(normalWS);

                // Rim transition strip: one unconditional sample (derivatives stay valid), used after the snow block and for the face ramp.
                // PNG row 0 is the rim and Unity's v = 0 is the bottom row, so v = 1 - depthFraction (the generator is not flipped).
                // depthFraction 0 sits 0.08 m above the rim so dabs wrap the fillet; the mask is zero before the clamp row.
                // Round 7A: the shader caps the strip at 25 % of wall height whatever _RimTransition.z the scene sets (D-11).
                float rimTransitionDepthSpan = max(min(_RimTransition.z * wallHeight, wallHeight * RIM_CAP_MAX_DEPTH_FRACTION), 0.01);
                float rimTransitionFilletLead = 0.08;
                float rimTransitionDepthFraction = (heightBelowTop + rimTransitionFilletLead) / (rimTransitionDepthSpan + rimTransitionFilletLead);
                float rimTransitionU = IN.uv.x / max(_RimTransition.w, 0.01);
                float rimTransitionV = 1.0 - saturate(rimTransitionDepthFraction);
                float4 rimTransitionStrip = SAMPLE_TEXTURE2D_GRAD(_RimTransitionTex, sampler_trilinear_repeat_aniso8, float2(rimTransitionU, rimTransitionV),
                                                                  float2(ddx(rimTransitionU), ddx(rimTransitionV)),
                                                                  float2(ddy(rimTransitionU), ddy(rimTransitionV)));
                float rimTransitionClampFade = 1.0 - smoothstep(0.85, 1.0, rimTransitionDepthFraction);
                float rimTransitionLowerHalfFade = 1.0;
                float3 faceAlbedoUnderRimCaps = albedo;
                if (!isPaintedStep)
                {
                    float3 marginRockValue = faceColour * 1.25;
                    albedo = lerp(albedo, marginRockValue, rimTransitionStrip.g * _RimTransition.y * 0.10);
                }

                if (!isPaintedStep && dot(_CliffSnowCover, 1.0) > 0.0)
                {
                    float rimCoverage = _CliffSnowCover.x;
                    float rimDepth = max(_CliffSnowCover.y, 0.001);
                    float footClimb = _CliffSnowCover.w;
                    float droopStrength = saturate(_CliffSnowDroop.x);

                    float2 wallPosition = float2(IN.uv.x, heightAboveFoot);
                    float ringTermA;
                    float ringTermB;
                    float ringTermC;
                    float snowDabScale = _CliffWallShape.w > 0.0 ? _CliffWallShape.w : 1.0;
                    float maskA = RimAndFootDabGrid(wallPosition, 0.32 * snowDabScale, float2(0.0, 0.0), 0.06 * snowDabScale, 0.28 * snowDabScale, 0.0, rimDepth, footClimb, 1.0, wallHeight, 0.55, 0.85, ringTermA);
                    float maskB = RimAndFootDabGrid(wallPosition, 0.23 * snowDabScale, float2(0.117, 0.083), 0.06 * snowDabScale, 0.28 * snowDabScale, 0.0, rimDepth, footClimb, 2.0, wallHeight, 0.55, 0.85, ringTermB);
                    float maskC = SnowDabGrid(wallPosition, 0.15, float2(0.051, 0.139), 0.02, 0.045, _CliffSnowCover.z * 0.06, 3.0, wallHeight, 0.5, 0.5, 0.0, 0.0, ringTermC);

                    float upFacingSnowMask = 0.0;

                    // Round 2B: no forced lip or even dab row on the rim; sparse irregular dabs (the ground shader's own noise) spill over the face rock and thin out with depth.
                    // Spill is capped to ~0.4 m below the rim with an irregular lower edge in wall coordinates: sampling world XZ alone smeared one dab down the whole column.
                    float snowMask = saturate(1.0 - (1.0 - maskA) * (1.0 - maskB) * (1.0 - maskC) * (1.0 - upFacingSnowMask));
                    float ringTerm = maskA >= maskB ? (maskA >= maskC ? ringTermA : ringTermC) : (maskB >= maskC ? ringTermB : ringTermC);
                    ringTerm = lerp(ringTerm, 1.0, upFacingSnowMask);
                    float3 snowBlueTint = _CliffSnowColour.rgb * float3(0.78, 0.84, 1.0);
                    // 0.82: unshaded rim snow on the sun-facing shoulder came out brighter than the lit ground snow beside it (round 19).
                    float3 snowAlbedo = 0.82 * lerp(snowBlueTint, _CliffSnowColour.rgb, ringTerm) * lerp(1.0, facetTone, 0.4 * smoothstep(0.3 * rimDepth, 0.45 * rimDepth, heightBelowTop));
                    albedo = lerp(albedo, snowAlbedo, snowMask);
                    // Round 7A: the droop lobes (white, torn comb edge at lobe length) sat on top of the grey strip dab: that was the two-tone bib. Droop paint is gone; the strip is the only rim cap.
                }

                if (!isPaintedStep && _RimTransition.x > 0.0001)
                {
                    float rimFillPresence = smoothstep(0.1, 0.6, RimFillDabCoverage(IN.positionWS.xz, saturate(_CliffSnowCover.x)));
                    float rimTransitionDabMask = smoothstep(0.35, 0.65, rimTransitionStrip.r) * rimFillPresence * _RimTransition.x * rimTransitionLowerHalfFade * rimTransitionClampFade * saturate(_CliffSnowCover.x * 4.0);
                    // One flat tone, lit afterwards with the face around it: no facet darkening, no brightening.
                    float3 rimTransitionFillColour = lerp(faceAlbedoUnderRimCaps, _CliffSnowColour.rgb, RIM_CAP_TINT_STRENGTH);
                    albedo = lerp(albedo, rimTransitionFillColour, saturate(rimTransitionDabMask));
                }

                float3 lighting;
                PaintedLighting_float(IN.positionWS, lightingNormalWS, GetNormalizedScreenSpaceUV(IN.positionCS), _AmbientTint.rgb,
                                      _ShadowStrength, _NdotLInfluence, _PointLightBoost, lighting);

                float3 col = MixFog(albedo * lighting, IN.fogFactor);
                return half4((half3)col, 1);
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
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                float3 positionWS = TransformObjectToWorld(IN.positionOS.xyz);
                float3 normalWS   = TransformObjectToWorldNormal(IN.normalOS);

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
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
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
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                return OUT;
            }

            half frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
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
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half3  normalWS   : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.normalWS   = TransformObjectToWorldNormal(IN.normalOS);
                return OUT;
            }

            half4 frag(Varyings IN, bool isFrontFace : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                return half4(normalize(IN.normalWS) * (isFrontFace ? 1.0 : -1.0), 0);
            }
            ENDHLSL
        }

        // ------------------------------------------------------------------------------------
        // Drawn by RobertsCrossRenderFeature over the override normals; alpha is the per-pixel outline ink mask.
        Pass
        {
            Name "OutlineNormals"
            Tags { "LightMode" = "OutlineNormals" }
            ZWrite Off
            ZTest LEqual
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
                float3 normalWS   : TEXCOORD0;
                float2 uv         : TEXCOORD1;
                float  wallHeight : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float InkNoiseHash(float cell)
            {
                return frac(sin(cell * 127.1 + 311.7) * 43758.5453);
            }

            float InkValueNoise(float position)
            {
                float cell = floor(position);
                float local = frac(position);
                float smoothLocal = local * local * (3.0 - 2.0 * local);
                return lerp(InkNoiseHash(cell), InkNoiseHash(cell + 1.0), smoothLocal);
            }

            float WallInkMask(float alongMetres, float heightAboveFoot, float wallHeight)
            {
                if (_CliffPaintedStep.w > 0.0 && wallHeight <= _CliffPaintedStep.w)
                    return 0.0;
                if (wallHeight < 0.3)
                    return 0.0;

                float footClear = max(0.45, 0.12 * wallHeight);
                if (heightAboveFoot < footClear)
                    return 0.0;
                float footFade = smoothstep(footClear, footClear + 0.15, heightAboveFoot);

                float heightBelowTop = wallHeight - heightAboveFoot;
                float rimInk = 1.0;
                if (heightBelowTop >= 0.3)
                {
                    // Unbroken full-height creases read as ruled lines; the reference cracks are uneven, broken.
                    const float bodySegmentKeepLow = 0.40;
                    const float bodySegmentKeepHigh = 0.47;
                    const float bodyFineCutThreshold = 0.22;
                    float bodyKeep = smoothstep(bodySegmentKeepLow, bodySegmentKeepHigh,
                        InkValueNoise(heightAboveFoot / 1.6 + alongMetres * 3.17 + 41.0));
                    float bodyFineCut = step(bodyFineCutThreshold,
                        InkValueNoise(heightAboveFoot / 0.45 + alongMetres * 1.93 + 7.7));
                    // Fade in over 0.3..0.5 m: the hard start at 0.3 m drew a thin dark line across the top of every wall.
                    rimInk = bodyKeep * bodyFineCut * smoothstep(0.3, 0.5, heightBelowTop);
                }
                else
                {
                    rimInk = 0.0;
                }
                return footFade * rimInk;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.normalWS   = TransformObjectToWorldNormal(IN.normalOS);
                OUT.uv         = IN.uv;
                OUT.wallHeight = IN.uv1.x;
                return OUT;
            }

            half4 frag(Varyings IN, bool isFrontFace : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                float3 normalVS = TransformWorldToViewNormal(normalize(IN.normalWS) * (isFrontFace ? 1.0 : -1.0));
                float inkMask = WallInkMask(IN.uv.x, IN.uv.y, IN.wallHeight);
                return half4((half3)(normalVS * 0.5 + 0.5), (half)inkMask);
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
