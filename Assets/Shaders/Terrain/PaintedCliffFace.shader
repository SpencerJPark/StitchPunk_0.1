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

        [Header(Rock relief, set on the material so it survives scene and domain reloads)]
        [NoScaleOffset] _RockReliefPacked ("Rock relief packed (R normal x, G normal y as n * 0.5 + 0.5, B cavity, A top wrap; linear)", 2D) = "white" {}
        [HideInInspector][NoScaleOffset] _RockReliefNormalTex ("Rock relief normal (RGB = n * 0.5 + 0.5, not a Unity normal map)", 2D) = "bump" {}
        [HideInInspector][NoScaleOffset] _RockReliefCavityTex ("Rock relief cavity (R)", 2D) = "white" {}
        [HideInInspector][NoScaleOffset] _RockReliefTopWrapTex ("Rock relief top wrap (R, 1 at the rim to 0 at each pillar's dome depth)", 2D) = "black" {}
        _RockReliefTopWrapEnabled ("Top wrap map bound (0 = pre-wrap look)", Float) = 0
        [NoScaleOffset] _MarginClusterTex ("Rock margin fill-priority mask (R, 12 m tile)", 2D) = "white" {}
        _RockReliefEnabled ("Rock relief enabled (0 = pre-relief look)", Float) = 0
        _RockReliefCavityDark ("Crevice bottom form shade", Float) = 0.45
        _RockReliefNormalStrength ("Relief slope multiplier", Float) = 1
        [NoScaleOffset] _FormationAtlas ("Drawn block formation (R tone, G ink, B lip mask, A foot mask)", 2D) = "grey" {}
        _DrawnFormation ("Drawn block formation enabled", Float) = 0
        [NoScaleOffset] _CapEdgeAtlas ("Rim cap drawn edge (CliffTransition_Drawn: bottom half, G ink, A cutout)", 2D) = "white" {}
        _FormationInkColour ("Formation ink colour (a = strength)", Color) = (0.07, 0.06, 0.06, 0.9)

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
            #define RIM_CAP_MAX_DEPTH_FRACTION 0.25
            // Must match the ground's rim-end fill threshold (PaintedGround.shader rockMarginFillThreshold at the rim): 62nd percentile of MarginClusterMask.png (round 17A).
            #define PAINTED_MARGIN_RIM_FILL_THRESHOLD 0.635
            float  _BodyTileMetres;
            float  _ShadowStrength;
            float  _NdotLInfluence;
            float  _PointLightBoost;
            float  _RockReliefEnabled;        // 0 = unbound: the shader falls back to the pre-relief look
            float  _RockReliefTopWrapEnabled; // 0 = top wrap map unbound: roll and paint carry-down use the old normal-turn terms
            float  _RockReliefCavityDark;     // form shade at the bottom of a crevice (default 0.45)
            float  _RockReliefNormalStrength; // multiplier on the detail slope (default 1)
            float  _DrawnFormation;
            float4 _FormationInkColour;
        CBUFFER_END

        // Globals set by TerrainGradeApplier; outside the material CBUFFER so the SRP batcher is unaffected.
        float4 _CliffFaceColour;
        float4 _CliffLipColour;
        float4 _CliffFootColour;
        float4 _CliffFootFringeColour; // rgb lower ground's own fill colour at the foot, a fringe strength 0-1; default 0 = fringe off
        float4 _CliffFootContactShadow; // x strength 0-1, y width metres; default 0 = off
        float  _CliffGradeColoursEnabled;
        float  _CliffFaceShade;
        float4 _CliffSnowColour;
        float4 _CliffSnowCover;
        float4 _CliffSnowDroop;

        float  _CliffGradeFaceAtlasEnabled;
        float  _CliffGradeFaceAtlasMetres;
        float4 _CliffWarmPlaneTint;
        float4 _CliffLowBank;
        float4 _CliffPaintedStep;
        float  _CliffRimInkOff;
        float  _CliffRimInkFlatten; // 0 = full rim ink (default / unset), 1 = rim normals blended to up so the edge detect draws no rim stroke; = 1 - wallRimInkStrength01 pushed by TerrainGradeApplier
        float4 _CliffWallShape;
        float  _CliffDebugView; // global, outside the CBUFFER; 0 = normal rendering, 1-7 = debug colours (see the end of the forward pass)

        TEXTURE2D(_FaceAtlas);
        TEXTURE2D(_CliffGradeFaceAtlas);
        TEXTURE2D(_RimTransitionTex);
        // The ground's rock-margin fill mask (12 m tile); a material property on the wall.
        TEXTURE2D(_MarginClusterTex);
        // Authored rock relief maps (Tools/terrain_edge_mock/rock_relief_map.py), material properties.
        // Normal map is plain RGB = n * 0.5 + 0.5 (R along +u, G up the wall, B outward), NOT a Unity normal-map import. Cavity: 0 in crevice bottoms, 1 on fronts.
        // The three old maps are packed into _RockReliefPacked (BakeSet_RockRelief): R normal x, G normal y, B cavity, A top wrap. The old properties stay declared for one release.
        TEXTURE2D(_RockReliefPacked);
        // Tools/terrain_edge_mock/rock_block_formation.py: same u / zone-row layout as the mesh relief, so drawn cracks sit on the mesh steps.
        TEXTURE2D(_FormationAtlas);
        // The rim cap (wall mesh rows lying on the plateau top, uv1.y >= 10) ends in this drawn edge.
        TEXTURE2D(_CapEdgeAtlas);
        SAMPLER(sampler_linear_repeat);
        SAMPLER(sampler_trilinear_repeat);
        SAMPLER(sampler_trilinear_repeat_aniso8);

        // Rock relief texture coordinate. x = along-wall u, UNWRAPPED (repeat sampler wraps it; keeps ddx continuous). y = Unity v: PNG row 0 (top, the rim) is v = 1,
        // so v = 1 - row / 1024. Zones per the map header with Z = min(2, 0.3 H): top rows 0..255 by metres below the rim, face rows 256..767 stretched, bottom rows 768..1023 by metres above the foot.
        float2 RockReliefUv(float alongWallMetres, float heightAboveFoot, float wallHeight)
        {
            float uScale = clamp(wallHeight / 6.0, 0.5, 1.0);
            float zoneMetres = max(min(2.0, 0.3 * wallHeight), 0.01);
            float metresBelowRim = wallHeight - heightAboveFoot;
            float rowTopZone = 256.0 * metresBelowRim / zoneMetres;
            float rowBottomZone = 768.0 + 256.0 * (zoneMetres - heightAboveFoot) / zoneMetres;
            float rowFaceZone = 256.0 + 512.0 * ((wallHeight - zoneMetres) - heightAboveFoot) / max(wallHeight - 2.0 * zoneMetres, 0.01);
            float row = metresBelowRim < zoneMetres ? rowTopZone : (heightAboveFoot < zoneMetres ? rowBottomZone : rowFaceZone);
            row = clamp(row, 0.5, 1023.5); // manual clamp in v: the sampler repeats
            return float2(alongWallMetres / (uScale * 16.0), 1.0 - row / 1024.0);
        }

        // Detail normal (world space) and cavity from the relief maps. Calls ddx/ddy and a gradient sample: call at the top level of the fragment, outside branches.
        // Slope rescale versus the 9 m wall the normal map was computed for: u by amp / uScale; v by amp * 5 / (H - 2Z) on the face zone, amp * 2 / Z in the top and bottom zones
        // (9 m wall: face 5/512 m per row, zones 1/128 m per row); amp = clamp(H / 5, 0.04, 1). Low walls fade to the smooth normal / cavity 1 by k = smoothstep(0.8, 3, H).
        void RockReliefSurface(float3 smoothNormalWS, float3 positionWS, float2 wallUv, float wallHeight, out float3 detailNormalWS, out float cavity, out float3 referenceNormalWS, out float3 debugUnpackedMapNormal, out float2 debugReliefUv, out float topWrap)
        {
            float2 reliefUv = RockReliefUv(wallUv.x, wallUv.y, wallHeight);
            float2 reliefGradX = float2(ddx(reliefUv.x), ddx(reliefUv.y));
            float2 reliefGradY = float2(ddy(reliefUv.x), ddy(reliefUv.y));
            float4 packedRelief = SAMPLE_TEXTURE2D_GRAD(_RockReliefPacked, sampler_trilinear_repeat_aniso8, reliefUv, reliefGradX, reliefGradY);
            // Normal z is rebuilt: the stored normal is unit length and outward-facing, so z = sqrt(1 - x^2 - y^2) matches the old stored blue channel up to 8-bit rounding.
            float2 packedNormalXY = packedRelief.rg * 2.0 - 1.0;
            float3 mapNormal = float3(packedNormalXY, sqrt(saturate(1.0 - dot(packedNormalXY, packedNormalXY))));
            float cavitySample = packedRelief.b;
            float topWrapSample = packedRelief.a;

            float uScale = clamp(wallHeight / 6.0, 0.5, 1.0);
            float amplitudeScale = clamp(wallHeight / 5.0, 0.04, 1.0);
            float zoneMetres = max(min(2.0, 0.3 * wallHeight), 0.01);
            // The v rescale differs per zone (face 5 / (H - 2Z), end zones 2 / Z); a hard switch stepped the slope at both zone edges, so the two scales blend over a short range.
            float zoneBlendHalfMetres = 0.15 * zoneMetres + 0.05;
            float metresBelowRim = wallHeight - wallUv.y;
            float endZoneWeight = 1.0 - smoothstep(zoneMetres - zoneBlendHalfMetres, zoneMetres + zoneBlendHalfMetres, min(metresBelowRim, wallUv.y));
            float faceScaleV = 5.0 / max(wallHeight - 2.0 * zoneMetres, 0.01);
            float endScaleV = 2.0 / zoneMetres;
            float slopeScaleU = amplitudeScale / uScale;
            float slopeScaleV = amplitudeScale * lerp(faceScaleV, endScaleV, endZoneWeight);
            float lowWallBlend = smoothstep(0.8, 3.0, wallHeight);

            debugUnpackedMapNormal = mapNormal;
            debugReliefUv = reliefUv;
            float2 slope = mapNormal.xy / max(mapNormal.z, 0.25);
            slope *= float2(slopeScaleU, slopeScaleV) * lowWallBlend * _RockReliefNormalStrength;

            // Analytic frame, no per-triangle quantity: outward = horizontal part of the interpolated smooth normal, T = up x outward (along the wall), B = up the leaning face.
            // The reference normal is the 8 degree lean the map is relative to. ddx/ddy only decide the SIGN of T (which way u runs), a constant per wall piece, never its direction.
            float2 outwardXZ = smoothNormalWS.xz;
            float outwardLength = length(outwardXZ);
            outwardXZ = outwardLength > 1e-4 ? outwardXZ / outwardLength : float2(0.0, 1.0);
            float3 outwardWS = float3(outwardXZ.x, 0.0, outwardXZ.y);
            referenceNormalWS = normalize(outwardWS * 0.9903 + float3(0.0, 0.1392, 0.0));
            float3 tangentUnsignedWS = cross(float3(0.0, 1.0, 0.0), outwardWS);
            float3 bitangentWS = normalize(cross(referenceNormalWS, tangentUnsignedWS));
            float2 wallUvDdx = ddx(wallUv);
            float2 wallUvDdy = ddy(wallUv);
            float uvDeterminant = wallUvDdx.x * wallUvDdy.y - wallUvDdy.x * wallUvDdx.y;
            float safeDeterminant = abs(uvDeterminant) > 1e-7 ? uvDeterminant : (uvDeterminant >= 0.0 ? 1e-7 : -1e-7);
            float3 positionPerMetreAlongWall = (ddx(positionWS) * wallUvDdy.y - ddy(positionWS) * wallUvDdx.y) / safeDeterminant;
            float3 tangentWS = tangentUnsignedWS * (dot(positionPerMetreAlongWall, tangentUnsignedWS) >= 0.0 ? 1.0 : -1.0);
            float3 detailLocal = normalize(float3(slope, 1.0));
            float3 perturbedWS = tangentWS * detailLocal.x + bitangentWS * detailLocal.y + referenceNormalWS * detailLocal.z;

            // The mesh's own (interpolated, row-kinked) normal counts only where the surface meets the plateau top and the ground, so the face shows the map alone:
            // piecewise-linear vertex normals across the 16 mesh rows would otherwise print a faint tone step at every row.
            float meshNormalWeight = max(1.0 - smoothstep(0.05, 0.45, min(metresBelowRim, wallUv.y)), 1.0 - lowWallBlend);
            float3 combinedNormalWS = normalize(perturbedWS + meshNormalWeight * (smoothNormalWS - referenceNormalWS));

            detailNormalWS = lerp(smoothNormalWS, combinedNormalWS, saturate(_RockReliefEnabled));
            cavity = lerp(1.0, lerp(1.0, cavitySample, lowWallBlend), saturate(_RockReliefEnabled));
            // Low walls fade the wrap out with the same k as the other maps; 0 when the relief or the wrap map is unbound.
            topWrap = topWrapSample * lowWallBlend * saturate(_RockReliefEnabled) * saturate(_RockReliefTopWrapEnabled);
        }

        static const float AtlasMetresAlongPerRepeat = 16.0;
        static const float BandSeamHalfWidthMetres = 0.025;
        static const float WallCreviceConvexityLow = 0.2;  // rad per metre along the wall where a crevice starts to read
        static const float WallCreviceConvexityHigh = 2.0; // rad per metre for a full crevice

        // 0 on a swell or flat, 1 in a crevice: the normal's turn rate along the wall (uv.x metres), signed against the wall's own tangent. Derivatives, so call outside branches.
        float WallCreviceAmount(float3 smoothNormalWS, float3 positionWS, float2 wallUv)
        {
            float2 wallUvDdx = ddx(wallUv);
            float2 wallUvDdy = ddy(wallUv);
            float uvDeterminant = wallUvDdx.x * wallUvDdy.y - wallUvDdy.x * wallUvDdx.y;
            float safeDeterminant = abs(uvDeterminant) > 1e-7 ? uvDeterminant : (uvDeterminant >= 0.0 ? 1e-7 : -1e-7);
            float3 normalPerMetreAlongWall = (ddx(smoothNormalWS) * wallUvDdy.y - ddy(smoothNormalWS) * wallUvDdx.y) / safeDeterminant;
            float3 positionPerMetreAlongWall = (ddx(positionWS) * wallUvDdy.y - ddy(positionWS) * wallUvDdx.y) / safeDeterminant;
            float tangentLength = max(length(positionPerMetreAlongWall), 1e-4);
            float convexityPerMetre = dot(normalPerMetreAlongWall, positionPerMetreAlongWall / tangentLength);
            return smoothstep(WallCreviceConvexityLow, WallCreviceConvexityHigh, -convexityPerMetre);
        }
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
                half4  color      : COLOR;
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
                half3  biomeTint  : TEXCOORD7;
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
                // TerrainBiomeCliffTint: a quarter of the biome's rock tint, alpha 0. A mesh with no colours reads white with alpha 1 = no tint.
                OUT.biomeTint  = lerp(IN.color.rgb * 4.0, half3(1.0, 1.0, 1.0), IN.color.a);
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

                // Body-only face: one continuous mirrored repeat in height, so no horizontal seam or band shows.
                float bodyCoordinate = heightAboveFoot / bodyTile;
                float mirroredBodyCoordinate = 1.0 - abs(1.0 - fmod(bodyCoordinate, 2.0));
                float bodyV = 0.2 + 0.6 * mirroredBodyCoordinate;

                // Explicit gradients: fmod() on the body row would otherwise pick the lowest mip at each tile seam.
                float2 gradientX = float2(ddx(atlasU), ddx(heightAboveFoot));
                float2 gradientY = float2(ddy(atlasU), ddy(heightAboveFoot));
                float2 bodyGradX = gradientX * float2(1, 0.6 / bodyTile);
                float2 bodyGradY = gradientY * float2(1, 0.6 / bodyTile);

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

                float bodyValue;
                if (_CliffGradeFaceAtlasEnabled > 0.5)
                    bodyValue = SampleAtlasBlendedForUpFacing(TEXTURE2D_ARGS(_CliffGradeFaceAtlas, sampler_trilinear_repeat_aniso8), float2(atlasU, bodyV), bodyGradX, bodyGradY, planarUvBase + float2(0.31, 0.5), planarGradX, planarGradY, atlasPlanarBlend).r;
                else
                    bodyValue = SampleAtlasBlendedForUpFacing(TEXTURE2D_ARGS(_FaceAtlas, sampler_trilinear_repeat_aniso8), float2(atlasU, bodyV), bodyGradX, bodyGradY, planarUvBase + float2(0.31, 0.5), planarGradX, planarGradY, atlasPlanarBlend).r;

                bool useGradeColours = _CliffGradeColoursEnabled > 0.5;
                float3 faceColour = useGradeColours ? _CliffFaceColour.rgb : _FaceColour.rgb;
                faceColour *= IN.biomeTint;

                // Drawn block formation: the whole look comes from one atlas laid out like the relief map. The lip and foot regions
                // take the colour AND the lighting of the ground strips they continue into (CliffTransitionStrips), so neither end shows a seam.
                float2 capFractionGradient = float2(ddx(IN.reliefCode), ddy(IN.reliefCode));
                if (_DrawnFormation > 0.5)
                {
                    // Rim cap: the wall carried over the rim onto the top. Its atlas rows mirror about the rim, so every crack crosses the rim unbroken.
                    bool formationIsCap = IN.reliefCode > 9.5;
                    float formationCapFraction = clamp(IN.reliefCode - 10.0, 0.004, 0.996);
                    heightBelowTop = abs(heightBelowTop);
                    heightAboveFoot = wallHeight - heightBelowTop;
                    float formationZoneMetres = min(2.0, 0.3 * wallHeight);
                    float formationUScale = clamp(wallHeight / 4.0, 0.75, 1.0);
                    float formationFaceSpanMetres = max(wallHeight - 2.0 * formationZoneMetres, 0.001);
                    float formationRow;
                    float formationRowsPerMetre;
                    if (heightBelowTop <= formationZoneMetres)
                    {
                        formationRow = 0.25 * heightBelowTop / formationZoneMetres;
                        formationRowsPerMetre = 0.25 / formationZoneMetres;
                    }
                    else if (heightAboveFoot <= formationZoneMetres)
                    {
                        formationRow = 0.75 + 0.25 * (formationZoneMetres - heightAboveFoot) / formationZoneMetres;
                        formationRowsPerMetre = 0.25 / formationZoneMetres;
                    }
                    else
                    {
                        formationRow = 0.25 + 0.5 * ((wallHeight - formationZoneMetres) - heightAboveFoot) / formationFaceSpanMetres;
                        formationRowsPerMetre = 0.5 / formationFaceSpanMetres;
                    }
                    float formationAlongScale = AtlasMetresAlongPerRepeat / (formationUScale * 16.0);
                    float2 formationUv = float2(IN.uv.x / (formationUScale * 16.0), 1.0 - clamp(formationRow, 0.003, 0.997));
                    float2 formationGradX = float2(gradientX.x * formationAlongScale, gradientX.y * formationRowsPerMetre);
                    float2 formationGradY = float2(gradientY.x * formationAlongScale, gradientY.y * formationRowsPerMetre);
                    float4 formation = SAMPLE_TEXTURE2D_GRAD(_FormationAtlas, sampler_trilinear_repeat_aniso8, formationUv, formationGradX, formationGradY);

                    if (formationIsCap)
                    {
                        float capAlongU = IN.uv.x / 8.0;
                        float2 capEdgeUv = float2(capAlongU, 0.5 - 0.5 * formationCapFraction);
                        float4 capEdge = SAMPLE_TEXTURE2D_GRAD(_CapEdgeAtlas, sampler_trilinear_repeat_aniso8, capEdgeUv,
                            float2(gradientX.x * AtlasMetresAlongPerRepeat / 8.0, -0.5 * capFractionGradient.x), float2(gradientY.x * AtlasMetresAlongPerRepeat / 8.0, -0.5 * capFractionGradient.y));
                        clip(capEdge.a - 0.5);
                        formation.g = max(formation.g, capEdge.g);
                        formation.a = 0.0;
                    }
                    // The foot is the face rock itself, never a second paint or a darker one; the foot skirt uses the same colour (PaintedCliffTransitionStrip).
                    float3 formationFootColour = faceColour;
                    float3 formationAlbedo = faceColour * (formation.r * 2.0);
                    formationAlbedo = lerp(formationAlbedo, formationFootColour, formation.a);
                    formationAlbedo = lerp(formationAlbedo, _FormationInkColour.rgb, formation.g * _FormationInkColour.a);

                    float formationFaceShade = useGradeColours ? saturate(_CliffFaceShade) : 1.0;
                    float3 formationFaceLighting;
                    PaintedLightingUnshadowedFace_float(IN.positionWS, normalWS, GetNormalizedScreenSpaceUV(IN.positionCS), _AmbientTint.rgb,
                                                        _NdotLInfluence, _PointLightBoost, formationFaceShade, formationFaceLighting);
                    float3 formationGroundLighting;
                    // The head is the same rock as the face: it only catches the top's light as the surface turns up (mesh normal), never a paler paint.
                    float formationHeadTurn = formationIsCap ? 1.0 : smoothstep(0.25, 0.8, normalWS.y) * (1.0 - smoothstep(0.0, formationZoneMetres, heightBelowTop));
                    // Sampled a little above the rim for the head and the cap alike, so both sides of the rim take one light.
                    float formationLightLiftMetres = ((formationIsCap ? 0.0 : heightBelowTop) + 0.3) * formationHeadTurn;
                    PaintedLighting_float(IN.positionWS + float3(0.0, formationLightLiftMetres, 0.0), float3(0.0, 1.0, 0.0), GetNormalizedScreenSpaceUV(IN.positionCS), _AmbientTint.rgb,
                                          _ShadowStrength, _NdotLInfluence, _PointLightBoost, formationGroundLighting);
                    // The foot keeps the face's own light (owner: the foot is the wall texture, no change in brightness); only the head and cap take the top's.
                    float3 formationLighting = lerp(formationFaceLighting, formationGroundLighting, formationHeadTurn);
                    return half4((half3)MixFog(formationAlbedo * formationLighting, IN.fogFactor), 1);
                }
                float3 albedo = bodyValue * faceColour;
                if (useWholeFaceAtlas)
                {
                    float wholeFaceDepthCoordinate = heightBelowTop / wholeFaceMetres;
                    float mirroredWholeFaceCoordinate = 1.0 - abs(1.0 - fmod(wholeFaceDepthCoordinate, 2.0));
                    float2 wholeFaceUv = float2(atlasU, 1.0 - mirroredWholeFaceCoordinate);
                    float4 wholeFaceSample = SampleAtlasBlendedForUpFacing(TEXTURE2D_ARGS(_CliffGradeFaceAtlas, sampler_trilinear_repeat_aniso8), wholeFaceUv, wholeFaceGradX, wholeFaceGradY, planarUvBase + float2(0.45, 0.7), planarGradX, planarGradY, atlasPlanarBlend);
                    float wholeFaceWarmth = 1.0 - wholeFaceSample.a;
                    float3 wholeFaceBase = faceColour;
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
                    float3 bankColour = _CliffLowBank.rgb * lerp(0.93, 1.0, bankHeightFraction);
                    // Atlas body value is ~0.59 with cracks ~0.31 (150/255, 78/255), so the crack mask keys on 0.30-0.46.
                    // Atlas is sRGB-imported: body 150/255 samples ~0.31, crack 78/255 samples ~0.08 (linear).
                    float bankCrackMask = 1.0 - smoothstep(0.12, 0.22, bodyValue);
                    albedo = lerp(bankColour, bankColour * 0.35, bankCrackMask);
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
                }

                // On the rounded rim fillet the normal tilts up and catches a highlight; light it with the wall's outward horizontal normal instead.
                float3 horizontalNormalWS = float3(normalWS.x, 0.0, normalWS.z);
                float horizontalNormalLength = length(horizontalNormalWS);
                // Round 21 form shading: the lit value follows the real smooth normal through wide continuous ramps (no N.L banding, no tone steps). The light call below gets an
                // up normal (constant = the ground's own banded N.L value, so nothing steps with the normal) and the per-pixel form shade replaces the old uniform face shade.
                float3 lightingNormalWS = float3(0.0, 1.0, 0.0);
                float facetTone = 1.0;
                albedo *= facetTone;
                // Rock relief: every form term below keys on the detail normal (smooth normal when the maps are unbound).
                float3 reliefNormalWS;
                float reliefCavity;
                float3 reliefReferenceNormalWS;
                float3 debugUnpackedMapNormal;
                float2 debugReliefUv;
                float reliefTopWrap;
                RockReliefSurface(normalWS, IN.positionWS, IN.uv, wallHeight, reliefNormalWS, reliefCavity, reliefReferenceNormalWS, debugUnpackedMapNormal, debugReliefUv, reliefTopWrap);
                // Roll toward up measures how far the surface is turned up beyond the lean's own 0.139 (the 8 degree face): 1 on the top surface, 0 on the face. The map tilts a dome up
                // only in its first ~0.3-0.6 m (G 0.45 -> 0.1), so the old smoothstep(0.15, 0.85, N.y) ignored nearly all of it; this one reaches 1 at N.y = 0.74 and lets each pillar carry its own depth of lit top.
                // Wrap map bound: roll = max(smooth-mesh-normal roll limited to the top 0.15 m, sampled top wrap). Outside the top zone (reliefTopWrap == 0) the relief normal
                // only rolls through a dead zone, smoothstep(0.339, 0.739, N.y) = 0.2 above the lean's 0.139, so residual normal noise draws no horizontal structure.
                float meshNormalRollTopLimited = smoothstep(0.0, 0.6, normalWS.y - 0.1392) * (1.0 - smoothstep(0.1, 0.15, heightBelowTop));
                float reliefDeadZoneRoll = smoothstep(0.1392 + 0.2, 0.1392 + 0.2 + 0.4, reliefNormalWS.y) * (1.0 - step(0.001, reliefTopWrap));
                float wallRollTowardUp = _RockReliefTopWrapEnabled > 0.5 ? max(max(meshNormalRollTopLimited, reliefTopWrap), reliefDeadZoneRoll)
                                                                         : smoothstep(0.0, 0.6, reliefNormalWS.y - 0.1392);
                float2 keyLightDirectionXZ = _MainLightPosition.xz;
                float keyLightLengthXZ = length(keyLightDirectionXZ);
                keyLightDirectionXZ = keyLightLengthXZ > 0.001 ? keyLightDirectionXZ / keyLightLengthXZ : float2(0.0, 1.0);
                // Sun term from the wall's own facing (smooth); pillar roundness from how far the map turned the normal sideways, lit from screen-left like the offline preview:
                // a flank at +-35 degrees (delta ~0.57) gives about -+18 %. Both continuous in the normal, nothing per row or per triangle.
                float columnWrappedLight = 0.5 + 0.5 * dot(reliefReferenceNormalWS.xz, keyLightDirectionXZ);
                // View-independent: fixed key direction from the main light's XZ (direction toward the light); a 30 degree flank gives about +-18 %.
                float3 keyLightDirectionXZWS = float3(keyLightDirectionXZ.x, 0.0, keyLightDirectionXZ.y);
                float wallFlankTone = _RockReliefEnabled > 0.5 ? clamp(1.0 + 1.4 * dot(reliefNormalWS - reliefReferenceNormalWS, keyLightDirectionXZWS), 0.45, 1.6) : 1.0;
                float wallColumnTone = min(lerp(0.82, 1.12, columnWrappedLight) * wallFlankTone, 1.3);
                float wallCrevice = WallCreviceAmount(normalWS, IN.positionWS, IN.uv);
                float legacyCreviceTone = lerp(1.0, 0.62, wallCrevice);
                // Cavity: sharpened so a narrow core goes dark and the flanks stay light; the map's contact term darkens the face just under each dome.
                float cavitySharpened = smoothstep(0.05, 0.65, reliefCavity);
                float reliefCavityTone = lerp(_RockReliefCavityDark, 1.0, cavitySharpened);
                float wallCreviceTone = _RockReliefEnabled > 0.5 ? reliefCavityTone : legacyCreviceTone;
                // Top roll: how far the surface is still turned up (domed head) pulls the paint's depth measure down, so a higher dome carries the top's paint further.
                float rimDomeTurnUp = smoothstep(0.3, 0.9, reliefNormalWS.y) * (1.0 - smoothstep(0.5 * min(2.0, 0.3 * wallHeight), min(2.0, 0.3 * wallHeight), heightBelowTop));
                float rimPaintCarryDown = _RockReliefTopWrapEnabled > 0.5 ? reliefTopWrap : rimDomeTurnUp; // same value that drives the roll
                float rimPaintDepth = heightBelowTop * (1.0 - 0.7 * rimPaintCarryDown);

                // Rim hang (round 15A, D-29; mask read at the rim point, D-44): the ground's own fill mask (12 m world tile) decides where fill reached the rim, so every hanging
                // clump continues a patch on the top. Hang depth 0.15-0.6 m by how far the mask exceeds the rim threshold, capped at a fraction of wall height.
                // Strip R is the scalloped lower edge (fraction of the hang depth); strip PNG row 0 is the rim and Unity's v = 0 is the bottom row, so v = 1 - depthFraction.
                // D-44: the ground reads _MarginClusterTex at the rim; reconstruct the rim point = this pixel pulled back along the horizontal outward normal by its outward offset from the rim line.
                // Offset = shoulder roll (mesher: width 0.1 x min(wallHeight,12), outward = width x sqrt(1-(1-r)^2), r = min(depth,width)/width, mean chip variation 0.925) + lean (tan 8 deg = 0.1405 x depth).
                // Round 21: the shoulder is the irregular envelope of rock heads (radius ~0.16 x H, 0.18-1.3 m), so the pull-back is driven by how far the normal has turned
                // (1 - N.y: 0 at the top weld, 1 on the face), at 0.8 x the nominal radius (conservative). Residual error: about +-0.25 x radius plus column relief (<= 0.07 x H, <= 0.5 m).
                float rimShoulderRadiusMetres = clamp(0.16 * wallHeight, 0.18, 1.3);
                float rimTurnedFraction = saturate(1.0 - reliefNormalWS.y);
                float rimOutwardOffsetMetres = rimShoulderRadiusMetres * 0.8 * smoothstep(0.0, 1.0, rimTurnedFraction);
                float2 rimOutwardDirectionXZ = horizontalNormalLength > 0.05 ? horizontalNormalWS.xz / horizontalNormalLength : float2(0.0, 0.0);
                float2 rimPointXZ = IN.positionWS.xz - rimOutwardDirectionXZ * rimOutwardOffsetMetres;
                float rimFillMask = SAMPLE_TEXTURE2D(_MarginClusterTex, sampler_trilinear_repeat, rimPointXZ / 12.0).r;
                float rimFillPresence = smoothstep(PAINTED_MARGIN_RIM_FILL_THRESHOLD - 0.04, PAINTED_MARGIN_RIM_FILL_THRESHOLD + 0.04, rimFillMask);
                float rimFillClumpValue = saturate((rimFillMask - PAINTED_MARGIN_RIM_FILL_THRESHOLD) / 0.3);
                float rimTransitionDepthSpan = max(min(lerp(0.15, 0.6, rimFillClumpValue), wallHeight * RIM_CAP_MAX_DEPTH_FRACTION), 0.01);
                float rimTransitionFilletLead = 0.08;
                float rimTransitionDepthFraction = (rimPaintDepth + rimTransitionFilletLead) / (rimTransitionDepthSpan + rimTransitionFilletLead);
                float rimTransitionU = IN.uv.x / max(_RimTransition.w, 0.01);
                float rimTransitionV = 1.0 - saturate(rimTransitionDepthFraction);
                float4 rimTransitionStrip = SAMPLE_TEXTURE2D_GRAD(_RimTransitionTex, sampler_trilinear_repeat_aniso8, float2(rimTransitionU, rimTransitionV),
                                                                  float2(ddx(rimTransitionU), ddx(rimTransitionV)),
                                                                  float2(ddy(rimTransitionU), ddy(rimTransitionV)));
                float rimTransitionClampFade = 1.0 - smoothstep(0.85, 1.0, rimTransitionDepthFraction);
                float rimTransitionLowerHalfFade = 1.0;
                float3 faceAlbedoUnderRimCaps = albedo;
                // Round 12A (D-21): the strip G face ramp no longer lightens the face; the face has no lightening term.

                if (!isPaintedStep && dot(_CliffSnowCover, 1.0) > 0.0)
                {
                    float rimCoverage = _CliffSnowCover.x;
                    float rimDepth = max(_CliffSnowCover.y, 0.001);
                    float footClimb = 0.0; // foot is now the authored fringe block below, not snow dabs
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

                // Foot fringe: broken tufts of the lower ground's colour from the strip's B channel (v = 0 is the foot line).
                float wallFootClimbMetres = _CliffSnowCover.w;
                float footFringeSpan = clamp(0.3 * wallHeight, 0.35, 1.25);
                float footFringeU = IN.uv.x / max(_RimTransition.w, 0.01);
                float footFringeV = saturate(heightAboveFoot / footFringeSpan);
                float footFringeStripB = SAMPLE_TEXTURE2D_GRAD(_RimTransitionTex, sampler_trilinear_repeat_aniso8, float2(footFringeU, footFringeV),
                                                               float2(ddx(footFringeU), ddx(footFringeV)),
                                                               float2(ddy(footFringeU), ddy(footFringeV))).b;
                float footFringeGate = (!isPaintedStep && wallFootClimbMetres > 0.0001) ? 1.0 : 0.0;
                float footFringeMask = smoothstep(0.35, 0.65, footFringeStripB) * (1.0 - smoothstep(0.88, 0.98, footFringeV)) * saturate(wallFootClimbMetres * 4.0) * footFringeGate;
                // Round 12A: the fringe is the lower ground's own fill (rgb) and is OFF when the scene sets no colour (a = 0): never white.
                albedo = lerp(albedo, _CliffFootFringeColour.rgb, footFringeMask * saturate(_CliffFootFringeColour.a));
                // Round 21: the rock flares into the ground and the ground's colour climbs it, driven by the flare's own turn (N.y) so an irregular toe has no line;
                // only the lower part of the wall counts (N.y is also high on the shoulder).
                float footZone = 1.0 - smoothstep(0.1 * wallHeight, 0.25 * wallHeight + 0.2, heightAboveFoot);
                float footFlareBlend = smoothstep(0.1, 0.85, normalWS.y) * footZone * footFringeGate * saturate(_CliffFootFringeColour.a) * 0.75;
                albedo = lerp(albedo, _CliffFootFringeColour.rgb, footFlareBlend);
                // Cubic falloff: strength at the foot, zero value and zero slope at the top edge (no knee).
                float footContactFalloff = 1.0 - saturate(heightAboveFoot / max(_CliffFootContactShadow.y, 0.01));
                albedo *= 1.0 - saturate(_CliffFootContactShadow.x) * footContactFalloff * footContactFalloff * footContactFalloff;

                // Round 17A (D-36): at the rim a hanging clump IS the top's fill, not a tinted copy of it. Colour: the cap colour at full strength (the ground's fill
                // is its layer texture, whose average is that colour); lighting: the ground's own (up normal, no face shade) instead of the wall's face shade,
                // so the clump has the value of the fill beside it. Both fade toward the face only over the clump's lower third. The strip's first rows can
                // be a gap (its R is the scalloped LOWER edge), so the top ~0.2 m is solid wherever fill reached the rim: no sliver of face between top fill and clump.
                float rimClumpWeight = 0.0;
                float3 rimClumpGroundLighting = float3(1.0, 1.0, 1.0);
                if (!isPaintedStep && _RimTransition.x > 0.0001)
                {
                    float rimTransitionStripEdge = smoothstep(0.35, 0.65, rimTransitionStrip.r);
                    float rimTransitionSolidTop = 1.0 - smoothstep(0.5 * rimTransitionDepthSpan * 0.5, max(rimTransitionDepthSpan * 0.5, 0.05), rimPaintDepth);
                    float rimTransitionDabMask = max(rimTransitionStripEdge, rimTransitionSolidTop) * rimFillPresence * _RimTransition.x * rimTransitionLowerHalfFade * rimTransitionClampFade * saturate(_CliffSnowCover.x * 4.0);
                    float rimClumpLowerThirdFade = 1.0 - smoothstep(0.66, 1.0, rimTransitionDepthFraction);
                    float3 rimTransitionFillColour = lerp(faceAlbedoUnderRimCaps, _CliffSnowColour.rgb, rimClumpLowerThirdFade);
                    albedo = lerp(albedo, rimTransitionFillColour, saturate(rimTransitionDabMask));
                    rimClumpWeight = saturate(rimTransitionDabMask) * rimClumpLowerThirdFade;
                }

                float3 lighting;
                // Round 10: the wall never samples the main light's shadow map (its own terminator striped the face); one uniform face shade instead. Ungraded worlds: 1.
                float wallFaceShade = _CliffGradeColoursEnabled > 0.5 ? saturate(_CliffFaceShade) : 1.0;
                // Per-pixel form shade: face value x column swell x crevice, graded to 1.0 (the top's unshadowed value) by the roll toward up (shoulder and foot flare).
                // Shared edge: N.y ~ 1 on both sides gives wallRollTowardUp = 1, shade = 1.0 on the wall; the top surface uses its own shade 1.0 (up normal): same value.
                float wallFormShade = lerp(wallFaceShade * wallColumnTone * wallCreviceTone, 1.0, wallRollTowardUp);
                PaintedLightingUnshadowedFace_float(IN.positionWS, lightingNormalWS, GetNormalizedScreenSpaceUV(IN.positionCS), _AmbientTint.rgb,
                                                    _NdotLInfluence, _PointLightBoost, wallFormShade, lighting);
                // Round 18B (D-39): the clump is lit exactly as the top fill it continues: same up normal, shadow map and cloud dapple, sampled at the rim height above this pixel.
                float3 rimClumpLiftedPositionWS = IN.positionWS + float3(0.0, heightBelowTop, 0.0);
                PaintedLighting_float(rimClumpLiftedPositionWS, float3(0.0, 1.0, 0.0), GetNormalizedScreenSpaceUV(IN.positionCS), _AmbientTint.rgb,
                                      _ShadowStrength, _NdotLInfluence, _PointLightBoost, rimClumpGroundLighting);
                lighting = lerp(lighting, rimClumpGroundLighting, rimClumpWeight);

                float3 col = MixFog(albedo * lighting, IN.fogFactor);
                // Debug views, only here at the end: 0 = off.
                if (_CliffDebugView > 0.5)
                {
                    float debugGrey = 0.0;
                    float3 debugColour = float3(0.0, 0.0, 0.0);
                    if (_CliffDebugView < 1.5)       debugColour = float3(debugUnpackedMapNormal.xy * 0.5 + 0.5, 0.5);
                    else if (_CliffDebugView < 2.5)  debugColour = reliefNormalWS * 0.5 + 0.5;
                    else if (_CliffDebugView < 3.5)  debugColour = normalize(normalWS) * 0.5 + 0.5;
                    else if (_CliffDebugView < 4.5)  debugColour = reliefCavity.xxx;
                    else if (_CliffDebugView < 5.5)  debugColour = wallFormShade.xxx;
                    else if (_CliffDebugView < 6.5)  debugColour = float3(frac(debugReliefUv.x), debugReliefUv.y, 0.0);
                    else                             debugColour = (wallColumnTone * 0.5).xxx; // wallColumnTone already contains wallFlankTone
                    col = debugColour;
                }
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
                // Round 13A (D-26): walls cast nothing into the main shadow map; the wall field's soft cast term draws the foot shadow.
                positionCS = float4(0.0, 0.0, -2.0, 1.0);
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
                float3 positionWS : TEXCOORD3;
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

            float WallInkMask(float alongMetres, float heightAboveFoot, float wallHeight, float reliefCavity)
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
                    const float bodyFineCutThreshold = 0.32;
                    // Round 14: each crack (one lattice cell of the crack phase) gets its own sideways jogs and its own gaps, so it is a few
                    // short broken segments, not one ruler-straight full-height line. Lattice points are where the bands peak, hence the +0.5.
                    float crackPhase = heightAboveFoot / 1.6 + alongMetres * 3.17 + 41.0;
                    float crackHash = InkNoiseHash(floor(crackPhase + 0.5));
                    float crackSideJog = (InkValueNoise(heightAboveFoot / 0.8 + crackHash * 37.0) - 0.5) * 0.7;
                    float crackSegmentKeep = smoothstep(0.52, 0.60, InkValueNoise(heightAboveFoot / 0.9 + crackHash * 53.0 + 3.0));
                    float bodyKeep = smoothstep(bodySegmentKeepLow, bodySegmentKeepHigh, InkValueNoise(crackPhase + crackSideJog)) * crackSegmentKeep;
                    float bodyFineCut = step(bodyFineCutThreshold,
                        InkValueNoise(heightAboveFoot / 0.45 + alongMetres * 1.93 + 7.7));
                    // Fade in over 0.3..0.5 m: the hard start at 0.3 m drew a thin dark line across the top of every wall.
                    rimInk = bodyKeep * bodyFineCut * smoothstep(0.3, 0.5, heightBelowTop);
                    if (_RockReliefEnabled > 0.5)
                    {
                        // Ink follows the relief: a thin dark line where the cavity is lowest (crevice bottoms), plus a few hairline cracks from the old lattice.
                        float creviceBottomInk = 1.0 - smoothstep(0.06, 0.28, reliefCavity);
                        rimInk = max(creviceBottomInk, 0.4 * rimInk) * smoothstep(0.3, 0.5, heightBelowTop);
                    }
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
                OUT.positionWS = TransformObjectToWorld(IN.positionOS.xyz);
                return OUT;
            }

            half4 frag(Varyings IN, bool isFrontFace : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                float3 outlineNormalWS = normalize(IN.normalWS) * (isFrontFace ? 1.0 : -1.0);
                float outlineCrevice = WallCreviceAmount(outlineNormalWS, IN.positionWS, IN.uv);
                float3 outlineReliefNormalWS;
                float outlineReliefCavity;
                float3 outlineReliefReferenceNormalWS;
                float3 outlineDebugUnpackedMapNormal;
                float2 outlineDebugReliefUv;
                float outlineTopWrap;
                RockReliefSurface(outlineNormalWS, IN.positionWS, IN.uv, max(IN.wallHeight, 0.01), outlineReliefNormalWS, outlineReliefCavity, outlineReliefReferenceNormalWS, outlineDebugUnpackedMapNormal, outlineDebugReliefUv, outlineTopWrap);
                // Softened: 60 % back to the smooth normal, so the edge detect inks the crevices between pillars but not every small facet.
                outlineNormalWS = normalize(lerp(outlineReliefNormalWS, outlineNormalWS, 0.6));
                // Drawn formation: the atlas carries the ink, so the edge detect sees only the smooth mesh normal.
                if (_DrawnFormation > 0.5)
                    outlineNormalWS = normalize(IN.normalWS) * (isFrontFace ? 1.0 : -1.0);
                float outlineHeightBelowTop = IN.wallHeight - IN.uv.y;
                // The rim wanders and the roll starts at different heights, so the flatten follows how far the surface has turned (N.y); the height term is only a halved fallback.
                float outlineRimFlattenSpanMetres = max(min(1.2, 0.6 * IN.wallHeight), 0.05);
                float outlineRollByNormal = smoothstep(0.1, 0.7, outlineNormalWS.y);
                float outlineRollByHeight = 0.5 * (1.0 - smoothstep(0.0, outlineRimFlattenSpanMetres, outlineHeightBelowTop));
                float outlineRimFlatten = saturate(_CliffRimInkFlatten) * max(outlineRollByNormal, outlineRollByHeight);
                outlineNormalWS = normalize(lerp(outlineNormalWS, float3(0.0, 1.0, 0.0), outlineRimFlatten));
                float3 normalVS = TransformWorldToViewNormal(outlineNormalWS);
                // Cracks sit in the crevices between rock columns: 25 % of the mask survives on swells.
                float legacyCreviceInkWeight = lerp(0.25, 1.0, outlineCrevice);
                float inkMask = WallInkMask(IN.uv.x, IN.uv.y, IN.wallHeight, outlineReliefCavity) * (_RockReliefEnabled > 0.5 ? 1.0 : legacyCreviceInkWeight);
                if (_DrawnFormation > 0.5)
                    inkMask = 0.0;
                return half4((half3)(normalVS * 0.5 + 0.5), (half)inkMask);
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
