// Painted/Ground  -  hand-painted, non-repeating terrain for URP (Unity 6.1+, written against 6.3-6.5 docs)
// Entities Graphics compatible (DOTS_INSTANCING_ON variant, SRP Batcher layout).
//
// What it does
//   1. World-space UVs      : textures are projected top-down from world XZ, so they flow across
//                             every terrain chunk with no seams and no per-mesh UV work.
//   2. Second sample        : each layer is sampled again, rotated + rescaled, and swapped in by a
//                             patchy noise mask. Breaks the tile grid without washing out contrast.
//   3. Macro variation      : a very large, soft noise tints value/hue across tens of metres.
//   4. Painted edge fringes : each turf border is drawn from a hand-paintable strip texture
//                             sampled across and along the edge, so grass borders are made of
//                             blades, forest borders of leafy scallops, stone borders of chips,
//                             each with its own highlight rim and ink line. This is what makes
//                             the "grass" in the reference: it is the edge, not an object.
//   5. Cliffs               : steep faces get a side-projected texture (vertical streaks).
//   6. Near-unlit lighting  : flat ambient + main light shadows + point lights with no N.L,
//                             so a campfire makes a soft pool of light on painted ground.
//
// Setup
//   - Splat weights come from vertex colour RGB (Base shows where RGB = 0), or switch
//     "Splat source" to World Texture and paint one PNG for the whole map.
//   - Assign PaintedGround_Macro.png, PaintedGround_Brush.png and T_EdgeFringe.png (sRGB OFF,
//     Wrap = Repeat, no compression or high quality).
//   - Layer textures: Wrap = Repeat, Aniso 4-8 on the Base texture (its sampler is shared).
//   - Unity 6.0 only: rename _CLUSTER_LIGHT_LOOP -> _FORWARD_PLUS and
//     USE_CLUSTER_LIGHT_LOOP -> USE_FORWARD_PLUS.

Shader "Painted/Ground"
{
    Properties
    {
        [Header(Layers)]
        // One array per palette (slice 0 dirt, 1 grass, 2 forest, 3 stone, 4 special 1), baked by TerrainPaletteGroundArray.
        [NoScaleOffset] _GroundLayers ("Ground layers (dirt, grass, forest, stone, special 1)", 2DArray) = "" {}
        _LayerTint0 ("Dirt tint (linear)", Vector) = (1, 1, 1, 1)
        _LayerTint1 ("Grass tint (linear)", Vector) = (1, 1, 1, 1)
        _LayerTint2 ("Forest tint (linear)", Vector) = (1, 1, 1, 1)
        _LayerTint3 ("Stone tint (linear)", Vector) = (1, 1, 1, 1)
        _LayerTint4 ("Special 1 tint (linear)", Vector) = (1, 1, 1, 1)
        _GroundLayerPlantIds ("Plant id per layer (dirt, grass, forest, stone; -1 = none)", Vector) = (-1, -1, -1, -1)
        _GroundLayerPlantIdSpecial ("Plant id of special 1 (x; -1 = none)", Vector) = (-1, 0, 0, 0)
        _OtherGroundLayerPlantIds ("Plant id per layer of the first other biome", Vector) = (-1, -1, -1, -1)
        _OtherGroundLayerPlantIdSpecial ("Plant id of special 1 of the first other biome (x)", Vector) = (-1, 0, 0, 0)
        _OtherSecondGroundLayerPlantIds ("Plant id per layer of the second other biome", Vector) = (-1, -1, -1, -1)
        _OtherSecondGroundLayerPlantIdSpecial ("Plant id of special 1 of the second other biome (x)", Vector) = (-1, 0, 0, 0)
        // Retired, no longer sampled: kept one release so old materials keep their serialized data.
        [HideInInspector][NoScaleOffset] _BaseTex   ("Base layer (dirt)",   2D) = "gray" {}
        [HideInInspector][NoScaleOffset] _LayerRTex ("R layer (grass)",     2D) = "gray" {}
        [HideInInspector][NoScaleOffset] _LayerGTex ("G layer (forest)",    2D) = "gray" {}
        [HideInInspector][NoScaleOffset] _LayerBTex ("B layer (stone)",     2D) = "gray" {}
        _TileSizes ("Tile size in metres (Base, R, G, B)", Vector) = (12, 10, 14, 12)
        // A biome's spare slot (wheat, sand). Painted white in the mask; the distance texture holds it in alpha, inverted. Compiled out unless the palette has art in it.
        [Toggle(_GROUND_SPECIAL1)] _GroundSpecial1 ("Special 1 layer in use", Float) = 0
        [HideInInspector][NoScaleOffset] _LayerATex ("Special 1 layer (splat alpha, inverted)", 2D) = "gray" {}
        _LayerATileMetres ("Special 1 tile size in metres", Float) = 10
        // A tile a biome border runs through: the mask says where the second biome is, the tints turn each slot's colour into that biome's. Baked by TerrainBiomeBorderBaker.
        [Toggle(_GROUND_BIOME_BORDER)] _GroundBiomeBorder ("Biome border inside this tile", Float) = 0
        [NoScaleOffset] _BiomeMask ("Second biome mask (R, 0.5 = border)", 2D) = "black" {}
        [NoScaleOffset] _GroundLayersOther ("Other biome ground layers (same slice order)", 2DArray) = "" {}
        _OtherLayerTint0 ("Other biome dirt tint (linear)", Vector) = (1, 1, 1, 1)
        _OtherLayerTint1 ("Other biome grass tint (linear)", Vector) = (1, 1, 1, 1)
        _OtherLayerTint2 ("Other biome forest tint (linear)", Vector) = (1, 1, 1, 1)
        _OtherLayerTint3 ("Other biome stone tint (linear)", Vector) = (1, 1, 1, 1)
        _OtherLayerTint4 ("Other biome special 1 tint (linear)", Vector) = (1, 1, 1, 1)
        _OtherTileSizes ("Other biome tile size in metres (Base, R, G, B)", Vector) = (12, 10, 14, 12)
        _OtherLayerATileMetres ("Other biome special 1 tile size in metres", Float) = 10
        [NoScaleOffset] _GroundLayersOtherSecond ("Third biome ground layers", 2DArray) = "" {}
        _OtherSecondLayerTint0 ("Third biome dirt tint (linear)", Vector) = (1, 1, 1, 1)
        _OtherSecondLayerTint1 ("Third biome grass tint (linear)", Vector) = (1, 1, 1, 1)
        _OtherSecondLayerTint2 ("Third biome forest tint (linear)", Vector) = (1, 1, 1, 1)
        _OtherSecondLayerTint3 ("Third biome stone tint (linear)", Vector) = (1, 1, 1, 1)
        _OtherSecondLayerTint4 ("Third biome special 1 tint (linear)", Vector) = (1, 1, 1, 1)
        _OtherSecondTileSizes ("Third biome tile size in metres (Base, R, G, B)", Vector) = (12, 10, 14, 12)
        _OtherSecondLayerATileMetres ("Third biome special 1 tile size in metres", Float) = 10
        _BiomeSecondOtherPresent ("Second biome mask has a third biome in green", Float) = 0

        [Header(Splat source)]
        [KeywordEnum(VertexColor, WorldTexture)] _Splat ("Splat source", Float) = 0
        [NoScaleOffset] _SplatMap ("World splat map (RGB)", 2D) = "black" {}
        [NoScaleOffset] _RoadSdfMap ("Road signed distance", 2D) = "black" {}
        _SplatBounds ("World rect: minX, minZ, sizeX, sizeZ", Vector) = (-128, -128, 256, 256)
        _SplatGradStep ("Edge direction sample step (m)", Range(0.05, 2)) = 0.35
        [NoScaleOffset] _TerraceCornerLevels ("Terrace corner levels (R8, level+3)", 2D) = "black" {}
        _TerraceCornerOrigin ("Terrace corner origin xz, cell metres, corners per side", Vector) = (0,0,2,0)

        [Header(Anti tiling)]
        [Toggle(_SECOND_SAMPLE)] _UseSecond ("Second rotated sample", Float) = 1
        _SecondScale ("Second sample scale", Range(0.2, 1.5)) = 0.61
        _SecondBlend ("Second sample amount", Range(0, 1)) = 1
        _PatchSize   ("Patch size (m)", Float) = 35

        [Header(Macro variation)]
        [NoScaleOffset] _MacroTex ("Macro noise (tileable)", 2D) = "gray" {}
        _MacroSize     ("Macro size (m)", Float) = 140
        _MacroStrength ("Macro strength", Range(0, 1)) = 0.6
        _MacroDark  ("Macro dark tint (0.5 = neutral)",  Color) = (0.36, 0.39, 0.45, 1)
        _MacroLight ("Macro light tint (0.5 = neutral)", Color) = (0.58, 0.55, 0.48, 1)

        [Header(Painted edges)]
        // The fringe strip is the painted border of each turf: R = coverage silhouette
        // (blades, scallops, chips), G = highlight rim, B = ink line. One row per layer,
        // top row = R layer, then G, B, cliff. Along the strip = along the border.
        [NoScaleOffset] _FringeTex ("Edge fringe strip (4 rows)", 2D) = "white" {}
        // Scales the strip like a tiling texture: one repeat of the strip along the border is
        // _FringeSize metres, and it reaches _FringeSize / 4 metres across (the rows are 4:1),
        // so the painted proportions are kept. Stretch changes only the across reach.
        _FringeSize    ("Fringe size (m along the edge)", Range(0.5, 14)) = 3.0
        _FringeStretch ("Fringe stretch (across)", Range(0.5, 2)) = 1.0
        [NoScaleOffset] _BlendNoiseTex ("Brush noise (tileable)", 2D) = "gray" {}
        _BlendNoiseSize   ("Brush noise size (m)", Float) = 7
        _BlendNoiseAmount ("Edge wobble", Range(0, 1)) = 0.25
        _ContactShadowStrength ("Contact Shadow", Range(0, 1)) = 0.6
        _RimDarken ("Rim darken per layer (Dirt, Grass, Forest, Stone)", Vector) = (0, 0, 0, 0)
        _RimDarkenWidth ("Rim darken width (m)", Float) = 0.8
        _RimDarkenColor ("Rim darken multiplier", Color) = (0.55, 0.58, 0.62, 1)
        _FootHatch ("Foot hatch per layer (Dirt, Grass, Forest, Stone)", Vector) = (0, 0, 0, 0)
        _FootHatchWidth ("Foot hatch width (m)", Float) = 0.8
        _FootHatchColor ("Foot hatch ink", Color) = (0.16, 0.15, 0.12, 1)
        _FootHatchStripDarken ("Foot strip darken", Range(0, 1)) = 0.35
        _FootHatchSpacing ("Foot hatch spacing (m)", Float) = 0.12
        _FootHatchStripColor ("Foot strip warm tint", Color) = (0.42, 0.33, 0.24, 1)
        _FootDrift ("Foot drift per lower layer (Dirt, Grass, Forest, Stone)", Vector) = (0, 0, 0, 0)
        _FootDriftWidth ("Foot drift width (m)", Float) = 1.2
        _WallFootShadow ("Wall foot shadow (x contact strength, y contact width m, z cast strength, w unused since round 13A: cast length = wall height x cot(sun elevation), clamped 2.9 m)", Vector) = (0, 0.4, 0, 0.6)
        _FootDriftSourceLayer ("Foot drift source layer 0-3 (Dirt, Grass, Forest, Stone)", Float) = 3
        _RimWetDapple ("Rim wet dapple per layer (Dirt, Grass, Forest, Stone)", Vector) = (0, 0, 0, 0)
        _RimWetDappleReach ("Rim wet dapple reach (m)", Float) = 2.6
        _RimDarkenRaggedness ("Rim darken raggedness", Range(0, 1)) = 0
        _RimWetMargin ("Rim wet margin per layer (Dirt, Grass, Forest, Stone)", Vector) = (0, 0, 0, 0)
        _RimWetMarginWidth ("Rim wet margin mean width (m)", Float) = 1.2
        _RimWetMarginColor ("Rim wet margin multiplier", Color) = (0.55, 0.58, 0.62, 1)
        _EdgeBandSlabTex ("Edge band top slab texture (greyscale, mean 0.5)", 2D) = "white" {}
        _EdgeBandTalusTex ("Edge band foot talus texture (greyscale, mean 0.5)", 2D) = "white" {}
        _EdgeBandTileMetres ("Edge band texture tile size (m)", Float) = 3
        _EdgeBandTop ("Edge band top weight per layer (Dirt, Grass, Forest, Stone)", Vector) = (0, 0, 0, 0)
        _EdgeBandFoot ("Edge band foot weight per lower layer (Dirt, Grass, Forest, Stone)", Vector) = (0, 0, 0, 0)
        _EdgeBandWidthPerWallMetre ("Edge band width per metre of wall height (x top, y foot)", Vector) = (0.16, 0.14, 0, 0)
        _EdgeBandWidthClamp ("Edge band width clamp (x min m, y max m)", Vector) = (0.12, 2.2, 0, 0)
        _EdgeBandTopColour ("Edge band top tint", Color) = (1, 1, 1, 1)
        _EdgeBandFootColour ("Edge band foot tint", Color) = (1, 1, 1, 1)
        _EdgeBandInk ("Edge band ink (x width px, y strength, z keep top dabs, w break fraction)", Vector) = (1.5, 0.8, 0.8, 0.3)
        _EdgeBandWidthShape ("Edge band width shape (x noise wavelength m, 0 = off; y min fraction, z max fraction, w inner raggedness m)", Vector) = (0, 0, 0, 0)
        _EdgeBandDabCoreRatio ("Edge band top: ground this many times brighter than the band keeps its dabs", Float) = 2.4
        _EdgeBandFootKeepDrift ("Edge band foot: keep foot drift snow dabs 0-1", Float) = 0
        _EdgeBandTopRamp ("Edge band top ramp (x width m, y darken 0-1, z texture pattern strength 0-1, w unused)", Vector) = (0, 0, 1, 0)
        _RockMargin ("Rock margin on the top surface (x strength 0 = off, y width scale, z lift toward fill 0-1, w fill-wins strength 0-1)", Vector) = (0, 1, 0.35, 1)
        _RockMarginTopLightGain ("Rock margin lit-top lighting gain (1 = lit like the ground)", Range(0.5, 3)) = 1
        [NoScaleOffset] _MarginClusterTex ("Rock margin fill-priority mask (R, 12 m tile, repeat)", 2D) = "white" {}
        [NoScaleOffset] _WallFieldTex ("Wall field (R foot dist, G rim dist, B foot wall height, A rim wall height)", 2D) = "white" {}
        _WallFieldBounds ("Wall field bounds (minX, minZ, sizeX, sizeZ; z 0 = off)", Vector) = (0, 0, 0, 0)
        _RimColor ("Highlight rim (A = strength)", Color) = (0.95, 0.92, 0.80, 0.55)
        _InkColor ("Ink line (A = strength)", Color) = (0.12, 0.10, 0.12, 0.75)

        [Header(Cliffs)]
        [Toggle(_CLIFFS)] _UseCliffs ("Cliff texture on steep faces", Float) = 1
        [NoScaleOffset] _CliffTex ("Cliff texture", 2D) = "gray" {}
        _CliffTileSize ("Cliff tile size (m)", Float) = 6
        _CliffStart ("Cliff fully on below normal.y", Range(0, 1)) = 0.45
        _CliffEnd   ("Cliff fully off above normal.y", Range(0, 1)) = 0.70

        [Header(Far view)]
        // 1 on the coarse mesh that stands in for unloaded tiles when zoomed out: same material, so it looks exactly like the real ground.
        [Toggle] _StrategicProxy ("Far-view stand-in for the real tiles", Float) = 0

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

        // Global, set by StrategicRigDriver; deliberately outside the material CBUFFER.
        float _StrategicLayerFade;

        // One CBUFFER shared by every pass keeps the shader SRP Batcher compatible.
        CBUFFER_START(UnityPerMaterial)
            float4 _TileSizes;
            float  _LayerATileMetres;
            float4 _LayerTint0;
            float4 _LayerTint1;
            float4 _LayerTint2;
            float4 _LayerTint3;
            float4 _LayerTint4;
            float4 _GroundLayerPlantIds;
            float4 _GroundLayerPlantIdSpecial;
            float4 _OtherGroundLayerPlantIds;
            float4 _OtherGroundLayerPlantIdSpecial;
            float4 _OtherSecondGroundLayerPlantIds;
            float4 _OtherSecondGroundLayerPlantIdSpecial;
            float  _GroundSpecial1;
            float  _GroundBiomeBorder;
            float4 _OtherLayerTint0;
            float4 _OtherLayerTint1;
            float4 _OtherLayerTint2;
            float4 _OtherLayerTint3;
            float4 _OtherLayerTint4;
            float4 _OtherTileSizes;
            float  _OtherLayerATileMetres;
            float4 _OtherSecondLayerTint0;
            float4 _OtherSecondLayerTint1;
            float4 _OtherSecondLayerTint2;
            float4 _OtherSecondLayerTint3;
            float4 _OtherSecondLayerTint4;
            float4 _OtherSecondTileSizes;
            float  _OtherSecondLayerATileMetres;
            float  _BiomeSecondOtherPresent;
            float4 _SplatBounds;
            float4 _TerraceCornerOrigin;
            half4  _MacroDark;
            half4  _MacroLight;
            half4  _InkColor;
            half4  _RimColor;
            float4 _AmbientTint;
            float4 _RimDarken;
            half4  _RimDarkenColor;
            float  _RimDarkenWidth;
            float4 _FootHatch;
            half4  _FootHatchColor;
            float  _FootHatchWidth;
            float  _FootHatchSpacing;
            half   _FootHatchStripDarken;
            half4  _FootHatchStripColor;
            float4 _FootDrift;
            float  _FootDriftWidth;
            float4 _WallFootShadow;
            float  _FootDriftSourceLayer;
            float4 _RimWetDapple;
            float  _RimWetDappleReach;
            half   _RimDarkenRaggedness;
            float4 _RimWetMargin;
            float  _RimWetMarginWidth;
            half4  _RimWetMarginColor;
            float  _EdgeBandTileMetres;
            float4 _EdgeBandTop;
            float4 _EdgeBandFoot;
            float4 _EdgeBandWidthPerWallMetre;
            float4 _EdgeBandWidthClamp;
            half4  _EdgeBandTopColour;
            half4  _EdgeBandFootColour;
            float4 _EdgeBandInk;
            float4 _EdgeBandWidthShape;
            float  _EdgeBandDabCoreRatio;
            float  _EdgeBandFootKeepDrift;
            float4 _EdgeBandTopRamp;
            float4 _RockMargin;
            float  _RockMarginTopLightGain;
            float4 _WallFieldBounds;
            float  _FringeSize;
            float  _FringeStretch;
            float  _SplatGradStep;
            float  _SecondScale;
            float  _PatchSize;
            float  _MacroSize;
            float  _BlendNoiseSize;
            float  _CliffTileSize;
            half   _SecondBlend;
            half   _MacroStrength;
            half   _BlendNoiseAmount;
            half   _ContactShadowStrength;
            half   _CliffStart;
            half   _CliffEnd;
            half   _ShadowStrength;
            half   _NdotLInfluence;
            half   _PointLightBoost;
            float  _StrategicProxy;
        CBUFFER_END

        // Zoomed out, the far-view stand-in (same material on a coarse mesh) replaces the real tiles completely, so streaming never swaps the look.
        // Same noise on both, so the stand-in keeps exactly the pixels the real ground discards.
        static const float StrategicHandoverSpeed = 1.6;
        static const float StrategicProxyDepthPushFraction = 0.0025;

        // Globals, set by TerrainTileResidencyShaderSystem: one texel per tile, 1 = the real tile is drawn; grid zw = 0 means nothing published.
        TEXTURE2D(_TerrainTileResidency);
        float4 _TerrainTileResidencyGrid;
        static const float TerrainTileSizeMetres = 100.0;

        // A tile that is still loading, or outside the load radius, has no real ground: the stand-in fills it at any zoom instead of a hole.
        float StrategicStandInFillsTile(float2 positionXZ)
        {
            if (_TerrainTileResidencyGrid.z < 0.5)
                return 0.0;
            int2 localTile = (int2)floor(positionXZ / TerrainTileSizeMetres + 0.5) - (int2)_TerrainTileResidencyGrid.xy;
            if (any(localTile < 0) || any(localTile >= (int2)_TerrainTileResidencyGrid.zw))
                return 0.0;
            return 1.0 - LOAD_TEXTURE2D(_TerrainTileResidency, localTile).r;
        }

        void StrategicHandoverClip(float4 positionCS, float2 positionXZ)
        {
            float2 pixel = floor(positionCS.xy);
            float noise = frac(52.9829189 * frac(dot(pixel, float2(0.06711056, 0.00583715))));
            float standInVisibility = saturate(_StrategicLayerFade * StrategicHandoverSpeed);
            if (_StrategicProxy > 0.5)
                standInVisibility = max(standInVisibility, StrategicStandInFillsTile(positionXZ));
            clip(_StrategicProxy > 0.5 ? standInVisibility - noise - 0.0001 : noise - standInVisibility + 0.0001);
        }

        // The coarse stand-in pokes through the 1 m real ground on bumps; sliding each vertex away from the camera along its view ray keeps
        // it where it is on screen but puts it behind the real ground.
        float3 StrategicProxyPushAway(float3 positionWS)
        {
            return _StrategicProxy > 0.5 ? positionWS + (positionWS - _WorldSpaceCameraPos) * StrategicProxyDepthPushFraction : positionWS;
        }

        // The 4 m stand-in mesh sags below the 1 m real ground on bumps and would read the real ground's own shadow. The lookup is
        // lifted toward the sun: along the light ray it lands on the same shadow-map texel, so shadow edges stay exactly where the real
        // ground has them (a lift along the normal slid them metres sideways under a low sun and left dither grain on every edge).
        static const float StrategicProxyShadowLiftMetres = 0.5;

        float3 StrategicProxyShadingPosition(float3 positionWS)
        {
            return _StrategicProxy > 0.5 ? positionWS + _MainLightPosition.xyz * StrategicProxyShadowLiftMetres : positionWS;
        }

        // Entities Graphics / BatchRendererGroup: the shader must declare at least one DOTS
        // instanced property. The ground has no per-instance overrides, so this just
        // mirrors one material value and keeps the DOTS_INSTANCING_ON variant valid.
        #ifdef UNITY_DOTS_INSTANCING_ENABLED
        UNITY_DOTS_INSTANCING_START(MaterialPropertyMetadata)
            UNITY_DOTS_INSTANCED_PROP(float4, _AmbientTint)
        UNITY_DOTS_INSTANCING_END(MaterialPropertyMetadata)
        #define _AmbientTint UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _AmbientTint)
        #endif
        ENDHLSL

        // ------------------------------------------------------------------------------------
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag

            #pragma shader_feature_local _SPLAT_VERTEXCOLOR _SPLAT_WORLDTEXTURE
            #pragma shader_feature_local_fragment _SECOND_SAMPLE
            #pragma shader_feature_local_fragment _CLIFFS
            #pragma shader_feature_local_fragment _GROUND_SPECIAL1
            #pragma shader_feature_local_fragment _GROUND_BIOME_BORDER
            // Global, set by TerrainLightingBridge: ink detail and Don't Starve tile edges on every ground material at once.
            #pragma multi_compile_fragment _ STITCH_INK_LOOK
            // Global, enabled by a C# bridge with Shader.EnableKeyword: 16-case edge tiles on the normal ground look.
            #pragma multi_compile_fragment _ _GROUND_EDGE_TILES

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
            #include "Include/StitchGrassTones.hlsl"
            #include "Include/StitchWetness.hlsl"

            // The array's own import settings (trilinear, repeat, aniso 4) are the one sampler for every ground, ink-detail, fringe and cliff tap.
            TEXTURE2D_ARRAY(_GroundLayers); SAMPLER(sampler_GroundLayers);
            TEXTURE2D(_BiomeMask);
            // Other biomes' real ground: sampled with sampler_GroundLayers, so no new sampler state.
            TEXTURE2D_ARRAY(_GroundLayersOther);
            TEXTURE2D_ARRAY(_GroundLayersOtherSecond);
            TEXTURE2D(_CliffTex);
            TEXTURE2D(_WallFieldTex);
            TEXTURE2D(_EdgeBandSlabTex);
            TEXTURE2D(_MarginClusterTex);
            TEXTURE2D(_EdgeBandTalusTex);
            TEXTURE2D(_MacroTex);
            TEXTURE2D(_BlendNoiseTex);
            TEXTURE2D(_FringeTex);
            // Global set by TerrainGradeApplier (same as PaintedCliffFace); outside the CBUFFER. Used to match the rock margin to the wall shoulder.
            float4 _CliffFaceColour;
            float _CliffGradeColoursEnabled;
            // Wall atlas globals (TerrainGradeApplier) for the rock margin; _CliffFaceAtlasForMargin* are director-bound for scenes without a grade atlas.
            TEXTURE2D(_CliffGradeFaceAtlas);
            float _CliffGradeFaceAtlasEnabled;
            float _CliffGradeFaceAtlasMetres;
            float4 _CliffWarmPlaneTint;
            TEXTURE2D(_CliffFaceAtlasForMargin);
            float _CliffFaceAtlasForMarginEnabled;
            float _CliffFaceAtlasForMarginBodyTileMetres;
            TEXTURE2D(_SplatMap);
            TEXTURE2D(_RoadSdfMap);
            TEXTURE2D(_TerraceCornerLevels);
            // Ink look globals (TerrainLightingBridge), deliberately outside the material CBUFFER.
            TEXTURE2D(_StitchInkDetailBaseTex);
            TEXTURE2D(_StitchInkDetailRTex);
            TEXTURE2D(_StitchInkDetailGTex);
            TEXTURE2D(_StitchInkDetailBTex);
            TEXTURE2D(_StitchTransitionAtlas);
            // Globals outside the material CBUFFER; R = grass over dirt, G = forest, B = stone; set by TerrainLightingBridge.
            TEXTURE2D(_GroundEdgeTileAtlasR);
            TEXTURE2D(_GroundEdgeTileAtlasG);
            TEXTURE2D(_GroundEdgeTileAtlasB);
            float  _GroundEdgeTileCellMetres;
            // Global, like the cell size beside it (a material property here breaks Entities Graphics batching: the tile draws pink). Unset = the defaults below.
            float4 _GroundEdgeWarp;
            // Pair overrides: spec x = upper layer, y = lower layer (0 dirt, 1 grass, 2 forest, 3 stone), z = 1 when active; set by TerrainLightingBridge.
            TEXTURE2D(_GroundEdgePairAtlas0);
            TEXTURE2D(_GroundEdgePairAtlas1);
            TEXTURE2D(_GroundEdgePairAtlas2);
            float4 _GroundEdgePairSpec0;
            float4 _GroundEdgePairSpec1;
            float4 _GroundEdgePairSpec2;

            // Dominant layer under upperLayer in this cell; layerMeans = (dirt, grass, forest, stone) averaged over the four corners.
            int GroundEdgeLowerLayer(float4 layerMeans, int upperLayer)
            {
                int lowerLayer = 0;
                float lowerMean = layerMeans.x;
                if (upperLayer > 1 && layerMeans.y > lowerMean) { lowerLayer = 1; lowerMean = layerMeans.y; }
                if (upperLayer > 2 && layerMeans.z > lowerMean) { lowerLayer = 2; }
                return lowerLayer;
            }

            // The atlas is picked by branching on cell-uniform values; the coverage helper samples with explicit gradients, so this is safe.
            #define GROUND_EDGE_PAIR_MATCH(pairSpec, upperLayer, lowerLayer) \
                (pairSpec.z > 0.5 && (int)(pairSpec.x + 0.5) == upperLayer && (int)(pairSpec.y + 0.5) == lowerLayer)
            #define GROUND_EDGE_COVERAGE(upperLayer, lowerLayer, defaultAtlas, corners, seed, layerColour) \
                if (GROUND_EDGE_PAIR_MATCH(_GroundEdgePairSpec0, upperLayer, lowerLayer)) \
                    PaintedTransitionTileCoverage_float(_GroundEdgePairAtlas0, sampler_linear_clamp, corners, edgeCellCoordinate, seed, layerColour, col, ink, rim, col, ink, rim, layerCoverage); \
                else if (GROUND_EDGE_PAIR_MATCH(_GroundEdgePairSpec1, upperLayer, lowerLayer)) \
                    PaintedTransitionTileCoverage_float(_GroundEdgePairAtlas1, sampler_linear_clamp, corners, edgeCellCoordinate, seed, layerColour, col, ink, rim, col, ink, rim, layerCoverage); \
                else if (GROUND_EDGE_PAIR_MATCH(_GroundEdgePairSpec2, upperLayer, lowerLayer)) \
                    PaintedTransitionTileCoverage_float(_GroundEdgePairAtlas2, sampler_linear_clamp, corners, edgeCellCoordinate, seed, layerColour, col, ink, rim, col, ink, rim, layerCoverage); \
                else \
                    PaintedTransitionTileCoverage_float(defaultAtlas, sampler_linear_clamp, corners, edgeCellCoordinate, seed, layerColour, col, ink, rim, col, ink, rim, layerCoverage);
            // 0 = off. 1 = flat debug tint: green = edge-tile transition that survives, red = wall hard cut, blue = edge band (round 17 phase 0).
            float  _GroundEdgeDebugView;
            // Terrace cliff rim/foot sets (slices 0-3 rim Dirt/Grass/Forest/Stone, 4-7 foot); globals outside the CBUFFER, set by the terrace bridge.
            float4 _TerraceRimRock;
            float4 _TerraceFootRock;
            float4 _StitchInkDetailTileMetres;   // world metres per detail tile: Base, R, G, B
            float4 _StitchInkDetailParams;       // x = line, y = tone, z = scratch strength, w = flatten painted texture
            float  _StitchTransitionCellMetres;
            SAMPLER(sampler_trilinear_repeat);   // trilinear: bilinear mips switch in hard lines that slide down the screen while zooming
            SAMPLER(sampler_linear_clamp);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                half4  color      : COLOR;
                float4 uv0        : TEXCOORD0;   // z = terrace level of this vertex
                float2 uv2        : TEXCOORD2;   // x = metres to the nearest wall foot on the low side, 3.0 = none; y = metres to the nearest cliff rim on the high side, 3.0 = none
                float2 uv3        : TEXCOORD3;   // x = height (m) of the nearest wall on the low side, y = on the high side; 0 = unknown
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3  normalWS   : TEXCOORD1;
                half4  color      : TEXCOORD2;
                half   fogFactor  : TEXCOORD3;
                float  terraceLevel : TEXCOORD4;
                float  distanceToWallFoot : TEXCOORD5;
                float  distanceToWallRim : TEXCOORD6;
                float2 adjacentWallHeights : TEXCOORD7;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.distanceToWallFoot = IN.uv2.x;
                OUT.distanceToWallRim = IN.uv2.y;
                OUT.adjacentWallHeights = IN.uv3;

                // Only the depth is pushed: texturing and lighting at the pushed spot shifted the paint and put the stand-in under the
                // real ground's shadow, so mid-zoom the two layers did not match.
                OUT.positionWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionCS = TransformWorldToHClip(StrategicProxyPushAway(OUT.positionWS));
                OUT.normalWS   = TransformObjectToWorldNormal(IN.normalOS);
                OUT.color      = IN.color;
                OUT.terraceLevel = IN.uv0.z;
                OUT.fogFactor  = ComputeFogFactor(OUT.positionCS.z);
                return OUT;
            }

            float PaintedRaggedHash(float2 latticePoint)
            {
                return frac(sin(dot(latticePoint, float2(127.1, 311.7))) * 43758.5453);
            }

            float PaintedRaggedValueNoise(float2 position)
            {
                float2 cell = floor(position);
                float2 local = frac(position);
                float2 smoothLocal = local * local * (3.0 - 2.0 * local);
                float lowerRow = lerp(PaintedRaggedHash(cell), PaintedRaggedHash(cell + float2(1.0, 0.0)), smoothLocal.x);
                float upperRow = lerp(PaintedRaggedHash(cell + float2(0.0, 1.0)), PaintedRaggedHash(cell + float2(1.0, 1.0)), smoothLocal.x);
                return lerp(lowerRow, upperRow, smoothLocal.y);
            }

            // Three octaves at about 2 m, 0.6 m and 0.2 m, weighted 0.5 / 0.3 / 0.2.
            float PaintedRaggedEdgeNoise(float2 worldXZ)
            {
                return PaintedRaggedValueNoise(worldXZ / 2.0) * 0.5
                     + PaintedRaggedValueNoise(worldXZ / 0.6 + 17.3) * 0.3
                     + PaintedRaggedValueNoise(worldXZ / 0.2 + 41.9) * 0.2;
            }

            // Band width at a world position without the sub-metre bites: the tile art supplies the raggedness.
            float EdgeBandTileWidthAt(float2 position, float wallHeight, float widthPerWallMetre, float noiseOffset)
            {
                float baseWidth = clamp(wallHeight * widthPerWallMetre, _EdgeBandWidthClamp.x, _EdgeBandWidthClamp.y);
                float shapedWidth = baseWidth * lerp(0.45, 1.4, PaintedRaggedValueNoise(position / 3.5 + noiseOffset));
                if (_EdgeBandWidthShape.x > 0.0)
                {
                    float widthNoise = 0.7 * PaintedRaggedValueNoise(position / _EdgeBandWidthShape.x + noiseOffset * 19.0)
                        + 0.3 * PaintedRaggedValueNoise(position / (_EdgeBandWidthShape.x * 0.37) + noiseOffset * 13.0);
                    shapedWidth = baseWidth * lerp(_EdgeBandWidthShape.y, _EdgeBandWidthShape.z, smoothstep(0.3, 0.7, widthNoise));
                }
                // The splat SDF saturates at 4 m.
                return min(shapedWidth, 3.5);
            }

            // Baked per-tile wall distances; 3.0 is the "no wall" sentinel the vertex streams also use.
            // The field holds unsigned distances to the nearest foot and rim lines; the pixel's own height says which side of the wall it is on.
            void SampleWallField(float2 worldXZ, float pixelWorldHeight, float vertexFootDistance, float vertexRimDistance, float2 vertexWallHeights,
                                 out float footDistance, out float rimDistance, out float2 wallHeights)
            {
                footDistance = vertexFootDistance;
                rimDistance = vertexRimDistance;
                wallHeights = vertexWallHeights;
                if (_WallFieldBounds.z > 0.0001)
                {
                    float2 wallFieldUv = (worldXZ - _WallFieldBounds.xy) / max(_WallFieldBounds.zw, 0.0001);
                    float4 wallFieldSample = SAMPLE_TEXTURE2D_LOD(_WallFieldTex, sampler_linear_clamp, wallFieldUv, 0);
                    float wallHeightMetres = max(wallFieldSample.a - wallFieldSample.b, 0.0);
                    float pixelIsOnLowSide = step(pixelWorldHeight, (wallFieldSample.a + wallFieldSample.b) * 0.5);
                    footDistance = lerp(3.0, min(wallFieldSample.r, 3.0), pixelIsOnLowSide);
                    rimDistance = lerp(min(wallFieldSample.g, 3.0), 3.0, pixelIsOnLowSide);
                    wallHeights = float2(wallHeightMetres * pixelIsOnLowSide, wallHeightMetres * (1.0 - pixelIsOnLowSide));
                }
            }

            // 1 when the nearest wall record is an exposed edge of the surface this pixel is on. 0 when the record is a lower plateau's outline passing
            // under this pixel (pixel more than 0.15 m above the record's rim height), or a wall under 0.3 m. One-sided on purpose: a rounded shoulder dips below the rim.
            float WallFieldRimIsExposedEdgeOfThisSurface(float2 worldXZ, float pixelWorldHeight)
            {
                if (_WallFieldBounds.z <= 0.0001) return 1.0;
                float2 wallFieldUv = (worldXZ - _WallFieldBounds.xy) / max(_WallFieldBounds.zw, 0.0001);
                float4 wallFieldSample = SAMPLE_TEXTURE2D_LOD(_WallFieldTex, sampler_linear_clamp, wallFieldUv, 0);
                float wallHeightMetres = wallFieldSample.a - wallFieldSample.b;
                float pixelAboveRimMetres = pixelWorldHeight - wallFieldSample.a;
                return step(0.3, wallHeightMetres) * (1.0 - step(0.15, pixelAboveRimMetres));
            }

            // Same width, wander and cluster-threshold terms as the rock margin block in the fragment, evaluated at one dual-grid corner:
            // 1 = bare rock, 0 = fill (or outside the margin). The cluster mask still decides where the edge runs; the drawn edge-tile atlas draws its shape.
            float RockMarginCornerIsBareRock(float2 position, float rimDistance, float wallHeight, float pixelWorldHeight)
            {
                float wanderNoise = 0.65 * PaintedRaggedValueNoise(position / 5.0 + 211.3) + 0.35 * PaintedRaggedValueNoise(position / 8.0 + 147.1);
                float wallHeightScale = saturate(wallHeight / 1.5);
                float marginWidth = min(lerp(0.78, 2.65, smoothstep(0.26, 0.78, wanderNoise)) * _RockMargin.y * wallHeightScale, 2.9);
                float clusterPriority = SAMPLE_TEXTURE2D_LOD(_MarginClusterTex, sampler_trilinear_repeat, position / 12.0, 0).r;
                float widthFraction = saturate(rimDistance / max(marginWidth, 0.0001));
                float fillThreshold = widthFraction < 0.5 ? lerp(0.635, 0.627, widthFraction / 0.5)
                    : widthFraction < 0.75 ? lerp(0.627, 0.41, (widthFraction - 0.5) / 0.25)
                    : lerp(0.41, -0.05, (widthFraction - 0.75) / 0.25);
                float cornerIsFill = step(fillThreshold, clusterPriority) * step(0.5, _RockMargin.w);
                float cornerInsideMargin = step(rimDistance, marginWidth) * step(0.0001, marginWidth);
                return cornerInsideMargin * (1.0 - cornerIsFill) * WallFieldRimIsExposedEdgeOfThisSurface(position, pixelWorldHeight);
            }

            float TerraceCornerLevel(int2 cornerIndex)
            {
                int cornersPerSide = (int)(_TerraceCornerOrigin.w + 0.5);
                int2 clamped = clamp(cornerIndex, int2(0, 0), int2(cornersPerSide - 1, cornersPerSide - 1));
                return round(_TerraceCornerLevels.Load(int3(clamped, 0)).r * 255.0) - 3.0;
            }

            // Ink only, from the same atlas, case bits and integer variant hash as the biome tiles (cell index is global: origin is a multiple of the cell size).
            float TerraceEdgeTileInk(float2 wxz, float levelThreshold, float3 colourPlaceholder)
            {
                float  cellMetres = _TerraceCornerOrigin.z;
                int2   cellIndex = (int2)floor((wxz - _TerraceCornerOrigin.xy) / cellMetres);
                float4 cornerInside = float4(
                    TerraceCornerLevel(cellIndex + int2(0, 1)) >= levelThreshold ? 1.0 : 0.0,
                    TerraceCornerLevel(cellIndex + int2(1, 1)) >= levelThreshold ? 1.0 : 0.0,
                    TerraceCornerLevel(cellIndex + int2(1, 0)) >= levelThreshold ? 1.0 : 0.0,
                    TerraceCornerLevel(cellIndex)              >= levelThreshold ? 1.0 : 0.0);
                float2 globalCellCoordinate = wxz / cellMetres;
                float3 discardedColour; float inkOut; float discardedRim;
                PaintedTransitionTile_float(_GroundEdgeTileAtlasR, sampler_linear_clamp, cornerInside, globalCellCoordinate, 47.0,
                                            colourPlaceholder, colourPlaceholder, 0.0, 0.0, discardedColour, inkOut, discardedRim);
                return inkOut;
            }

            #define FRINGE_ROWS 4.0
            #define FRINGE_ASPECT 4.0      // strip width / row height (1024 / 256)

            half3 Layer(TEXTURE2D_PARAM(tex, samp), float2 wxz, float tileSize, half patchMask)
            {
                float3 c;
            #if defined(_SECOND_SAMPLE)
                PaintedLayer_float(tex, samp, wxz, tileSize, _SecondScale, patchMask, c);
            #else
                c = SAMPLE_TEXTURE2D(tex, samp, wxz / tileSize).rgb;
            #endif
                return (half3)c;
            }

            // Lines are inked into the layer colour rather than the shared ink channel, so they are covered exactly as far as
            // the layer is (fringe or tile coverage), and drawn with the same pen as the edges.
            // Same anti-tiling as PaintedLayer_float, on one slice of the ground array.
            half3 GroundLayerSample(int slice, float2 wxz, float tileSize, half patchMask)
            {
                float3 c;
            #if defined(_SECOND_SAMPLE)
                const float2x2 rotation = float2x2(0.7986, -0.6018, 0.6018, 0.7986);
                float2 uv = wxz / max(tileSize, 0.01);
                float3 first = SAMPLE_TEXTURE2D_ARRAY(_GroundLayers, sampler_GroundLayers, uv, slice).rgb;
                float2 uvSecond = mul(rotation, uv) * _SecondScale + float2(0.37, 0.71);
                float3 second = SAMPLE_TEXTURE2D_ARRAY(_GroundLayers, sampler_GroundLayers, uvSecond, slice).rgb;
                c = lerp(first, second, patchMask);
            #else
                c = SAMPLE_TEXTURE2D_ARRAY(_GroundLayers, sampler_GroundLayers, wxz / tileSize, slice).rgb;
            #endif
                return (half3)c;
            }

            float3 GroundLayerAverageColour(int slice)
            {
                return SAMPLE_TEXTURE2D_ARRAY_LOD(_GroundLayers, sampler_GroundLayers, float2(0.5, 0.5), slice, 14).rgb;
            }

            half3 InkedLayer(int slice, float4 layerTint, TEXTURE2D_PARAM(detailTex, detailSamp), float2 wxz, float tileSize,
                             float detailTileMetres, half patchMask)
            {
                half3 layerColour = GroundLayerSample(slice, wxz, tileSize, patchMask);
            #if defined(STITCH_INK_LOOK)
                // Flatten: the reference is one flat local colour per surface with all detail in ink. The smallest mip is the
                // painted texture's own average, so the palette is kept without picking colours by hand.
                half3 flatLocalColour = (half3)GroundLayerAverageColour(slice);
                layerColour = lerp(layerColour, flatLocalColour, (half)_StitchInkDetailParams.w);
                half3 detail = Layer(TEXTURE2D_ARGS(detailTex, detailSamp), wxz, detailTileMetres, patchMask);
                layerColour *= lerp(1.0h, detail.g * 2.0h, (half)_StitchInkDetailParams.y);
                layerColour *= 1.0h - detail.b * (half)_StitchInkDetailParams.z * 0.25h;
                layerColour = lerp(layerColour, layerColour * (half3)_StitchInkColor.rgb, saturate(detail.r * (half)_StitchInkDetailParams.x));
            #endif
                return layerColour * (half3)layerTint.rgb;
            }

            #if defined(_GROUND_BIOME_BORDER)
            // Same anti-tiling and ink flattening as InkedLayer, on another biome's ground array with its own tile size and tint.
            half3 OtherBiomeInkedLayer(TEXTURE2D_ARRAY_PARAM(otherArray, otherSampler), int slice, float4 layerTint,
                                       TEXTURE2D_PARAM(detailTex, detailSamp), float2 wxz, float tileSize, float detailTileMetres, half patchMask)
            {
                float3 c;
            #if defined(_SECOND_SAMPLE)
                const float2x2 rotation = float2x2(0.7986, -0.6018, 0.6018, 0.7986);
                float2 uv = wxz / max(tileSize, 0.01);
                float3 first = SAMPLE_TEXTURE2D_ARRAY(otherArray, otherSampler, uv, slice).rgb;
                float2 uvSecond = mul(rotation, uv) * _SecondScale + float2(0.37, 0.71);
                float3 second = SAMPLE_TEXTURE2D_ARRAY(otherArray, otherSampler, uvSecond, slice).rgb;
                c = lerp(first, second, patchMask);
            #else
                c = SAMPLE_TEXTURE2D_ARRAY(otherArray, otherSampler, wxz / max(tileSize, 0.01), slice).rgb;
            #endif
                half3 layerColour = (half3)c;
            #if defined(STITCH_INK_LOOK)
                half3 flatLocalColour = (half3)SAMPLE_TEXTURE2D_ARRAY_LOD(otherArray, otherSampler, float2(0.5, 0.5), slice, 14).rgb;
                layerColour = lerp(layerColour, flatLocalColour, (half)_StitchInkDetailParams.w);
                half3 detail = Layer(TEXTURE2D_ARGS(detailTex, detailSamp), wxz, detailTileMetres, patchMask);
                layerColour *= lerp(1.0h, detail.g * 2.0h, (half)_StitchInkDetailParams.y);
                layerColour *= 1.0h - detail.b * (half)_StitchInkDetailParams.z * 0.25h;
                layerColour = lerp(layerColour, layerColour * (half3)_StitchInkColor.rgb, saturate(detail.r * (half)_StitchInkDetailParams.x));
            #endif
                return layerColour * (half3)layerTint.rgb;
            }
            #endif

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);
                StrategicHandoverClip(IN.positionCS, IN.positionWS.xz);

                float3 posWS = IN.positionWS;
                float2 wxz   = posWS.xz;
                float  wallFootDistance;
                float  wallRimDistance;
                float2 wallAdjacentHeights;
                SampleWallField(wxz, IN.positionWS.y, IN.distanceToWallFoot, IN.distanceToWallRim, IN.adjacentWallHeights, wallFootDistance, wallRimDistance, wallAdjacentHeights);
                half3  n     = normalize(IN.normalWS);

                // ---- noises -------------------------------------------------------------
                half  macroNoise = SAMPLE_TEXTURE2D(_MacroTex, sampler_trilinear_repeat, wxz / _MacroSize).r;
                half  patchNoise = SAMPLE_TEXTURE2D(_MacroTex, sampler_trilinear_repeat, wxz / _PatchSize + 0.37).g;
                half3 brush = SAMPLE_TEXTURE2D(_BlendNoiseTex, sampler_trilinear_repeat, wxz / _BlendNoiseSize).rgb;
                half  patchMask = smoothstep(0.4h, 0.6h, patchNoise) * _SecondBlend;

                // ---- splat weights and border directions --------------------------------
                float3 w; float2 gR, gG, gB;
            #if defined(_SPLAT_WORLDTEXTURE)
                // smooth: from the baked world splat map (Tools > Painted Ground > Bake Splat Map)
                SplatGradient_float(_SplatMap, sampler_linear_clamp, wxz, _SplatBounds, _SplatGradStep, w, gR, gG, gB);
            #else
                // per-triangle fallback from vertex colours: works, but borders show seams
                // along mesh triangles. Bake a splat map for production.
                w = IN.color.rgb;
                DerivativeGradient_float(w.r, wxz, gR);
                DerivativeGradient_float(w.g, wxz, gG);
                DerivativeGradient_float(w.b, wxz, gB);
            #endif

                // ---- layers, painted back to front with their fringes --------------------
                float fringeLen = _FringeSize;
                float fringeWid = _FringeSize / FRINGE_ASPECT * _FringeStretch;
                float3 col = InkedLayer(0, _LayerTint0, TEXTURE2D_ARGS(_StitchInkDetailBaseTex, sampler_GroundLayers), wxz, _TileSizes.x, _StitchInkDetailTileMetres.x, patchMask);
                float3 dirtLayerColour = col;
                float3 layerRColour = InkedLayer(1, _LayerTint1, TEXTURE2D_ARGS(_StitchInkDetailRTex, sampler_GroundLayers), wxz, _TileSizes.y, _StitchInkDetailTileMetres.y, patchMask);
                float3 layerGColour = InkedLayer(2, _LayerTint2, TEXTURE2D_ARGS(_StitchInkDetailGTex, sampler_GroundLayers), wxz, _TileSizes.z, _StitchInkDetailTileMetres.z, patchMask);
                float3 layerBColour = InkedLayer(3, _LayerTint3, TEXTURE2D_ARGS(_StitchInkDetailBTex, sampler_GroundLayers), wxz, _TileSizes.w, _StitchInkDetailTileMetres.w, patchMask);
            #if defined(_GROUND_SPECIAL1)
                // No ink detail sheet of its own yet: it borrows the grass one.
                float3 layerAColour = InkedLayer(4, _LayerTint4, TEXTURE2D_ARGS(_StitchInkDetailRTex, sampler_GroundLayers), wxz, max(_LayerATileMetres, 0.1), _StitchInkDetailTileMetres.y, patchMask);
            #endif
                float biomeBorderFirstOtherCoverage = 0.0;
                float biomeBorderSecondOtherCoverage = 0.0;
            #if defined(_GROUND_BIOME_BORDER) && defined(_GROUND_EDGE_TILES) && defined(_SPLAT_WORLDTEXTURE)
                // Second biome: its edge is drawn by the same 16-case set on its own 2 m lattice, and it costs four mask taps and one atlas tap.
                // Each slot is then drawn from the other palette's own array (its tile sizes and tints), blended by this coverage.
                float2 biomeBorderCellCoordinate = wxz * 0.5;
                float2 biomeBorderCellOrigin = floor(biomeBorderCellCoordinate) * 2.0;
                float2 biomeBorderMaskScale = 1.0 / max(_SplatBounds.zw, 0.001);
                float2 biomeBorderMaskCornerTopLeft = SAMPLE_TEXTURE2D_LOD(_BiomeMask, sampler_linear_clamp, (biomeBorderCellOrigin + float2(0.0, 2.0) - _SplatBounds.xy) * biomeBorderMaskScale, 0).rg;
                float2 biomeBorderMaskCornerTopRight = SAMPLE_TEXTURE2D_LOD(_BiomeMask, sampler_linear_clamp, (biomeBorderCellOrigin + float2(2.0, 2.0) - _SplatBounds.xy) * biomeBorderMaskScale, 0).rg;
                float2 biomeBorderMaskCornerBottomRight = SAMPLE_TEXTURE2D_LOD(_BiomeMask, sampler_linear_clamp, (biomeBorderCellOrigin + float2(2.0, 0.0) - _SplatBounds.xy) * biomeBorderMaskScale, 0).rg;
                float2 biomeBorderMaskCornerBottomLeft = SAMPLE_TEXTURE2D_LOD(_BiomeMask, sampler_linear_clamp, (biomeBorderCellOrigin - _SplatBounds.xy) * biomeBorderMaskScale, 0).rg;
                float4 biomeBorderCorners = float4(biomeBorderMaskCornerTopLeft.r, biomeBorderMaskCornerTopRight.r, biomeBorderMaskCornerBottomRight.r, biomeBorderMaskCornerBottomLeft.r);
                float4 biomeBorderCornersSecond = float4(biomeBorderMaskCornerTopLeft.g, biomeBorderMaskCornerTopRight.g, biomeBorderMaskCornerBottomRight.g, biomeBorderMaskCornerBottomLeft.g);
                float3 biomeBorderUnusedColour; float biomeBorderUnusedInk; float biomeBorderUnusedRim; float secondBiomeCoverage;
                PaintedTransitionTileCoverage_float(_GroundEdgeTileAtlasR, sampler_linear_clamp, biomeBorderCorners, biomeBorderCellCoordinate, 89.0,
                                                    float3(1, 1, 1), float3(0, 0, 0), 0.0, 0.0,
                                                    biomeBorderUnusedColour, biomeBorderUnusedInk, biomeBorderUnusedRim, secondBiomeCoverage);
                biomeBorderFirstOtherCoverage = secondBiomeCoverage;
                // Where the mask says another biome, each slot is that biome's real ground; the tile's own splat still picks the slot.
                float3 OtherDirt = OtherBiomeInkedLayer(TEXTURE2D_ARRAY_ARGS(_GroundLayersOther, sampler_GroundLayers), 0, _OtherLayerTint0, TEXTURE2D_ARGS(_StitchInkDetailBaseTex, sampler_GroundLayers), wxz, _OtherTileSizes.x, _StitchInkDetailTileMetres.x, patchMask);
                float3 OtherLayerR = OtherBiomeInkedLayer(TEXTURE2D_ARRAY_ARGS(_GroundLayersOther, sampler_GroundLayers), 1, _OtherLayerTint1, TEXTURE2D_ARGS(_StitchInkDetailRTex, sampler_GroundLayers), wxz, _OtherTileSizes.y, _StitchInkDetailTileMetres.y, patchMask);
                float3 OtherLayerG = OtherBiomeInkedLayer(TEXTURE2D_ARRAY_ARGS(_GroundLayersOther, sampler_GroundLayers), 2, _OtherLayerTint2, TEXTURE2D_ARGS(_StitchInkDetailGTex, sampler_GroundLayers), wxz, _OtherTileSizes.z, _StitchInkDetailTileMetres.z, patchMask);
                float3 OtherLayerB = OtherBiomeInkedLayer(TEXTURE2D_ARRAY_ARGS(_GroundLayersOther, sampler_GroundLayers), 3, _OtherLayerTint3, TEXTURE2D_ARGS(_StitchInkDetailBTex, sampler_GroundLayers), wxz, _OtherTileSizes.w, _StitchInkDetailTileMetres.w, patchMask);
                col = lerp(col, OtherDirt, secondBiomeCoverage);
                dirtLayerColour = col;
                layerRColour = lerp(layerRColour, OtherLayerR, secondBiomeCoverage);
                layerGColour = lerp(layerGColour, OtherLayerG, secondBiomeCoverage);
                layerBColour = lerp(layerBColour, OtherLayerB, secondBiomeCoverage);
                #if defined(_GROUND_SPECIAL1)
                float3 OtherLayerA = OtherBiomeInkedLayer(TEXTURE2D_ARRAY_ARGS(_GroundLayersOther, sampler_GroundLayers), 4, _OtherLayerTint4, TEXTURE2D_ARGS(_StitchInkDetailRTex, sampler_GroundLayers), wxz, max(_OtherLayerATileMetres, 0.1), _StitchInkDetailTileMetres.y, patchMask);
                layerAColour = lerp(layerAColour, OtherLayerA, secondBiomeCoverage);
                #endif
                float secondBiomeCoverageGreen = 0.0;
                if (_BiomeSecondOtherPresent > 0.5)
                {
                    float3 biomeSecondUnusedColour; float biomeSecondUnusedInk; float biomeSecondUnusedRim;
                    PaintedTransitionTileCoverage_float(_GroundEdgeTileAtlasR, sampler_linear_clamp, biomeBorderCornersSecond, biomeBorderCellCoordinate, 89.0,
                                                        float3(1, 1, 1), float3(0, 0, 0), 0.0, 0.0,
                                                        biomeSecondUnusedColour, biomeSecondUnusedInk, biomeSecondUnusedRim, secondBiomeCoverageGreen);
                    biomeBorderSecondOtherCoverage = secondBiomeCoverageGreen;
                    float3 OtherSecondDirt = OtherBiomeInkedLayer(TEXTURE2D_ARRAY_ARGS(_GroundLayersOtherSecond, sampler_GroundLayers), 0, _OtherSecondLayerTint0, TEXTURE2D_ARGS(_StitchInkDetailBaseTex, sampler_GroundLayers), wxz, _OtherSecondTileSizes.x, _StitchInkDetailTileMetres.x, patchMask);
                    float3 OtherSecondLayerR = OtherBiomeInkedLayer(TEXTURE2D_ARRAY_ARGS(_GroundLayersOtherSecond, sampler_GroundLayers), 1, _OtherSecondLayerTint1, TEXTURE2D_ARGS(_StitchInkDetailRTex, sampler_GroundLayers), wxz, _OtherSecondTileSizes.y, _StitchInkDetailTileMetres.y, patchMask);
                    float3 OtherSecondLayerG = OtherBiomeInkedLayer(TEXTURE2D_ARRAY_ARGS(_GroundLayersOtherSecond, sampler_GroundLayers), 2, _OtherSecondLayerTint2, TEXTURE2D_ARGS(_StitchInkDetailGTex, sampler_GroundLayers), wxz, _OtherSecondTileSizes.z, _StitchInkDetailTileMetres.z, patchMask);
                    float3 OtherSecondLayerB = OtherBiomeInkedLayer(TEXTURE2D_ARRAY_ARGS(_GroundLayersOtherSecond, sampler_GroundLayers), 3, _OtherSecondLayerTint3, TEXTURE2D_ARGS(_StitchInkDetailBTex, sampler_GroundLayers), wxz, _OtherSecondTileSizes.w, _StitchInkDetailTileMetres.w, patchMask);
                    col = lerp(col, OtherSecondDirt, secondBiomeCoverageGreen);
                    dirtLayerColour = col;
                    layerRColour = lerp(layerRColour, OtherSecondLayerR, secondBiomeCoverageGreen);
                    layerGColour = lerp(layerGColour, OtherSecondLayerG, secondBiomeCoverageGreen);
                    layerBColour = lerp(layerBColour, OtherSecondLayerB, secondBiomeCoverageGreen);
                    #if defined(_GROUND_SPECIAL1)
                    float3 OtherSecondLayerA = OtherBiomeInkedLayer(TEXTURE2D_ARRAY_ARGS(_GroundLayersOtherSecond, sampler_GroundLayers), 4, _OtherSecondLayerTint4, TEXTURE2D_ARGS(_StitchInkDetailRTex, sampler_GroundLayers), wxz, max(_OtherSecondLayerATileMetres, 0.1), _StitchInkDetailTileMetres.y, patchMask);
                    layerAColour = lerp(layerAColour, OtherSecondLayerA, secondBiomeCoverageGreen);
                    #endif
                }
            #endif
                float  ink = 0, rim = 0;
                // Final paint weight of Dirt, Grass, Forest, Stone. Sums to 1, except under Special 1, which takes its share from all four
                // (so the per-layer rim, hatch and drift settings read 0 there).
                float4 layerWeights = float4(1, 0, 0, 0);
                float  layerCoverage = 0;
                float  groundSpecial1Weight = 0;
                float  edgeDebugTileTransition = 0.0;
                float  edgeDebugWallCut = 0.0;
                float  edgeDebugBandMask = 0.0;
                float  edgeDebugMarginMask = 0.0;
                float  edgeTileBandTopCoverage = 0.0;
                float  edgeTileBandTopInk = 0.0;
                float  edgeTileBandFootCoverage = 0.0;
                float  edgeTileBandFootInk = 0.0;
                float  edgeTileMarginBareCoverage = 0.0;
                float  edgeTileMarginBareInk = 0.0;
                float  edgeTileMarginFromTiles = 0.0;
                float  edgeTileBandFromTiles = 0.0;
                float  edgeTileBandTopRampAmount = 0.0;
                // Zero outside the edge-tile path; the foot fringe then falls back to a fixed along-axis.
                float2 awayFromWallGradient = float2(0.0, 0.0);
                // Roads are only drawn on the edge-tile path; elsewhere the ground takes the plain wet darkening.
                float  wetRoadAmount = 0.0;
            #if defined(_GROUND_EDGE_TILES) && defined(_SPLAT_WORLDTEXTURE)
                // Same corner-tap scheme as the ink look below, on the edge-tile atlas; ink goes through PaintedFinish with the material's _InkColor.
                float  edgeTileCellMetres = max(_GroundEdgeTileCellMetres, 0.1);
                // The lattice is bent by slow world noise: a ruler-straight paint boundary wanders, and the cells stop reading as a row of equal teeth.
                // Faded out near a wall, where paint and geometry must keep agreeing.
                float  edgeWarpWallReach = min(wallFootDistance > 0.0001 ? wallFootDistance : 3.0, wallRimDistance > 0.0001 ? wallRimDistance : 3.0);
                // x amplitude m, y wavelength m; a zero wavelength means nobody set the global.
                float2 edgeWarpSettings = _GroundEdgeWarp.y > 0.0 ? _GroundEdgeWarp.xy : float2(1.2, 9.0);
                float  edgeWarpAmplitude = edgeWarpSettings.x * smoothstep(1.4, 2.9, edgeWarpWallReach);
                float2 edgeWarpPosition = wxz / max(edgeWarpSettings.y, 0.5);
                float2 edgeWarpedWxz = wxz
                    + edgeWarpAmplitude * (float2(GroundEdgeWarpNoise(edgeWarpPosition), GroundEdgeWarpNoise(edgeWarpPosition + 37.3)) * 2.0 - 1.0)
                    + 0.35 * edgeWarpAmplitude * (float2(GroundEdgeWarpNoise(edgeWarpPosition * 2.7 + 11.1), GroundEdgeWarpNoise(edgeWarpPosition * 2.7 + 71.9)) * 2.0 - 1.0);
                float2 edgeCellCoordinate = edgeWarpedWxz / edgeTileCellMetres;
                float2 edgeCellOrigin = floor(edgeCellCoordinate) * edgeTileCellMetres;
                float2 edgeSplatScale = 1.0 / max(_SplatBounds.zw, 0.001);
                float4 edgeCornerTopLeftSample     = SAMPLE_TEXTURE2D_LOD(_SplatMap, sampler_linear_clamp, (edgeCellOrigin + float2(0, edgeTileCellMetres) - _SplatBounds.xy) * edgeSplatScale, 0);
                float4 edgeCornerTopRightSample    = SAMPLE_TEXTURE2D_LOD(_SplatMap, sampler_linear_clamp, (edgeCellOrigin + edgeTileCellMetres - _SplatBounds.xy) * edgeSplatScale, 0);
                float4 edgeCornerBottomRightSample = SAMPLE_TEXTURE2D_LOD(_SplatMap, sampler_linear_clamp, (edgeCellOrigin + float2(edgeTileCellMetres, 0) - _SplatBounds.xy) * edgeSplatScale, 0);
                float4 edgeCornerBottomLeftSample  = SAMPLE_TEXTURE2D_LOD(_SplatMap, sampler_linear_clamp, (edgeCellOrigin - _SplatBounds.xy) * edgeSplatScale, 0);
                float3 edgeCornerTopLeft     = edgeCornerTopLeftSample.rgb;
                float3 edgeCornerTopRight    = edgeCornerTopRightSample.rgb;
                float3 edgeCornerBottomRight = edgeCornerBottomRightSample.rgb;
                float3 edgeCornerBottomLeft  = edgeCornerBottomLeftSample.rgb;
                float3 colourBeforeEdgeTiles = col;
                // Derivatives stay at top level (uniform control flow); used below to find the direction away from a wall.
                float2 worldPositionDerivativeX = ddx(wxz);
                float2 worldPositionDerivativeY = ddy(wxz);
                float2 wallFootScreenDerivative = float2(ddx(wallFootDistance), ddy(wallFootDistance));
                float2 wallRimScreenDerivative = float2(ddx(wallRimDistance), ddy(wallRimDistance));
                float3 edgeCellMeanRgb = 0.25 * (edgeCornerTopLeft + edgeCornerTopRight + edgeCornerBottomRight + edgeCornerBottomLeft);
                float4 edgeCellLayerMeans = float4(1.0 - saturate(edgeCellMeanRgb.r + edgeCellMeanRgb.g + edgeCellMeanRgb.b), edgeCellMeanRgb);
                GROUND_EDGE_COVERAGE(1, GroundEdgeLowerLayer(edgeCellLayerMeans, 1), _GroundEdgeTileAtlasR,
                                     float4(edgeCornerTopLeft.r, edgeCornerTopRight.r, edgeCornerBottomRight.r, edgeCornerBottomLeft.r), 0.0, layerRColour)
                layerWeights *= 1.0 - layerCoverage; layerWeights.y = layerCoverage;
                GROUND_EDGE_COVERAGE(2, GroundEdgeLowerLayer(edgeCellLayerMeans, 2), _GroundEdgeTileAtlasG,
                                     float4(edgeCornerTopLeft.g, edgeCornerTopRight.g, edgeCornerBottomRight.g, edgeCornerBottomLeft.g), 17.0, layerGColour)
                layerWeights *= 1.0 - layerCoverage; layerWeights.z = layerCoverage;
                GROUND_EDGE_COVERAGE(3, GroundEdgeLowerLayer(edgeCellLayerMeans, 3), _GroundEdgeTileAtlasB,
                                     float4(edgeCornerTopLeft.b, edgeCornerTopRight.b, edgeCornerBottomRight.b, edgeCornerBottomLeft.b), 31.0, layerBColour)
                layerWeights *= 1.0 - layerCoverage; layerWeights.w = layerCoverage;
            #if defined(_GROUND_SPECIAL1)
                // Alpha is stored inverted, so a tile baked before the slot existed (alpha 1 everywhere) has none. Its edge is drawn with the grass set until a biome brings its own.
                PaintedTransitionTileCoverage_float(_GroundEdgeTileAtlasR, sampler_linear_clamp,
                                            1.0 - float4(edgeCornerTopLeftSample.a, edgeCornerTopRightSample.a, edgeCornerBottomRightSample.a, edgeCornerBottomLeftSample.a),
                                            edgeCellCoordinate, 43.0, layerAColour, col, ink, rim, col, ink, rim, layerCoverage);
                layerWeights *= 1.0 - layerCoverage;
                groundSpecial1Weight = layerCoverage;
            #endif

                // Dual-grid cells straddling a plateau wall would blend both plateaus; paint and geometry agree, so cut hard at the wall instead.
                bool wallFootValid = wallFootDistance > 0.0001 && wallFootDistance < 1.45;
                bool wallRimValid = wallRimDistance > 0.0001 && wallRimDistance < 1.45;
                float wallReachMetres = 1.5;
                if (wallFootValid) wallReachMetres = min(wallReachMetres, wallFootDistance);
                if (wallRimValid) wallReachMetres = min(wallReachMetres, wallRimDistance);
                float wallCutAmount = 1.0 - smoothstep(1.0, 1.4, wallReachMetres);

                float wallJacobianDeterminant = worldPositionDerivativeX.x * worldPositionDerivativeY.y - worldPositionDerivativeX.y * worldPositionDerivativeY.x;
                float wallInverseDeterminant = abs(wallJacobianDeterminant) > 1e-12 ? 1.0 / wallJacobianDeterminant : 0.0;
                float2 wallFootGradient = float2(
                    wallFootScreenDerivative.x * worldPositionDerivativeY.y - worldPositionDerivativeX.y * wallFootScreenDerivative.y,
                    worldPositionDerivativeX.x * wallFootScreenDerivative.y - wallFootScreenDerivative.x * worldPositionDerivativeY.x) * wallInverseDeterminant;
                float2 wallRimGradient = float2(
                    wallRimScreenDerivative.x * worldPositionDerivativeY.y - worldPositionDerivativeX.y * wallRimScreenDerivative.y,
                    worldPositionDerivativeX.x * wallRimScreenDerivative.y - wallRimScreenDerivative.x * worldPositionDerivativeY.x) * wallInverseDeterminant;
                bool wallOnLowSide = wallFootValid && (!wallRimValid || wallFootDistance <= wallRimDistance);
                awayFromWallGradient = wallOnLowSide ? wallFootGradient : wallRimGradient;
                float awayFromWallLength = length(awayFromWallGradient);
                float2 awayFromWallDirection = awayFromWallLength > 1e-6 ? awayFromWallGradient / awayFromWallLength : float2(0, 0);

                float4 hardSplatSampleWithSpecial = SAMPLE_TEXTURE2D_LOD(_SplatMap, sampler_linear_clamp, (wxz + awayFromWallDirection * 0.3 - _SplatBounds.xy) * edgeSplatScale, 0);
                float3 hardSplatSample = hardSplatSampleWithSpecial.rgb;
                float3 hardCoverage = step(0.5, hardSplatSample);
                float3 hardColour = colourBeforeEdgeTiles;
                hardColour = lerp(hardColour, layerRColour, hardCoverage.r);
                hardColour = lerp(hardColour, layerGColour, hardCoverage.g);
                hardColour = lerp(hardColour, layerBColour, hardCoverage.b);
                float4 hardWeights = float4(1, 0, 0, 0);
                hardWeights *= 1.0 - hardCoverage.r; hardWeights.y = hardCoverage.r;
                hardWeights *= 1.0 - hardCoverage.g; hardWeights.z = hardCoverage.g;
                hardWeights *= 1.0 - hardCoverage.b; hardWeights.w = hardCoverage.b;
            #if defined(_GROUND_SPECIAL1)
                float hardSpecial1Coverage = step(0.5, 1.0 - hardSplatSampleWithSpecial.a);
                hardColour = lerp(hardColour, layerAColour, hardSpecial1Coverage);
                hardWeights *= 1.0 - hardSpecial1Coverage;
            #endif
                col = lerp(col, hardColour, wallCutAmount);
                layerWeights = lerp(layerWeights, hardWeights, wallCutAmount);
            #if defined(_GROUND_SPECIAL1)
                groundSpecial1Weight = lerp(groundSpecial1Weight, hardSpecial1Coverage, wallCutAmount);
            #endif
                ink *= 1.0 - wallCutAmount;
                rim *= 1.0 - wallCutAmount;

                // Road: smooth signed-distance curve (stored 0.5 + metres/8, >0.5 inside); a black texture means no road, so every term below is zero.
                float roadSdfSample = SAMPLE_TEXTURE2D_LOD(_RoadSdfMap, sampler_linear_clamp, (wxz - _SplatBounds.xy) * edgeSplatScale, 0).r;
                float roadDistanceMetres = (roadSdfSample - 0.5) * 8.0;
                // Zoomed out the road is drawn a little wider so it still reads as a line from far; never where there is no road at all.
                roadDistanceMetres += step(0.0001, roadSdfSample) * saturate(_StitchGrassZoomOut.w) * 1.0;
                float roadAntialiasMetres = max(fwidth(roadDistanceMetres) * 0.75, 0.015);
                float roadFill = smoothstep(-roadAntialiasMetres, roadAntialiasMetres, roadDistanceMetres);
                float2 roadScreenDerivative = float2(ddx(roadDistanceMetres), ddy(roadDistanceMetres));
                float2 roadGradient = float2(
                    roadScreenDerivative.x * worldPositionDerivativeY.y - worldPositionDerivativeX.y * roadScreenDerivative.y,
                    worldPositionDerivativeX.x * roadScreenDerivative.y - roadScreenDerivative.x * worldPositionDerivativeY.x) * wallInverseDeterminant;
                float roadGradientLength = length(roadGradient);
                float2 roadBorderTangent = roadGradientLength > 1e-6 ? float2(-roadGradient.y, roadGradient.x) / roadGradientLength : float2(0.0, 0.0);
                float roadBladeCoordinate = dot(wxz, roadBorderTangent) / 0.16;
                float roadBladeTriangleWave = 1.0 - abs(frac(roadBladeCoordinate) * 2.0 - 1.0);
                float roadBladeHeightMetres = (0.10 + 0.14 * PaintedRaggedHash(float2(floor(roadBladeCoordinate), 5.0))) * roadBladeTriangleWave;
                float roadTuftMask = smoothstep(-roadBladeHeightMetres - roadAntialiasMetres, -roadBladeHeightMetres + roadAntialiasMetres, roadDistanceMetres)
                    * (1.0 - smoothstep(0.05 - roadAntialiasMetres, 0.05 + roadAntialiasMetres, roadDistanceMetres))
                    * smoothstep(0.05, 0.15, roadGradientLength)
                    * step(0.0001, roadSdfSample);
                float3 groundColourBesideRoad = col;
                col = lerp(col, colourBeforeEdgeTiles, roadFill);
                layerWeights = lerp(layerWeights, float4(1, 0, 0, 0), roadFill);
            #if defined(_GROUND_SPECIAL1)
                groundSpecial1Weight *= 1.0 - roadFill;
            #endif
                ink *= 1.0 - roadFill;
                rim *= 1.0 - roadFill;
                col = lerp(col, groundColourBesideRoad * 0.7, roadTuftMask);
                wetRoadAmount = roadFill;

                float3 edgeDebugCornersInsideMax = max(max(step(0.5, edgeCornerTopLeft), step(0.5, edgeCornerTopRight)), max(step(0.5, edgeCornerBottomRight), step(0.5, edgeCornerBottomLeft)));
                float3 edgeDebugCornersInsideMin = min(min(step(0.5, edgeCornerTopLeft), step(0.5, edgeCornerTopRight)), min(step(0.5, edgeCornerBottomRight), step(0.5, edgeCornerBottomLeft)));
                float3 edgeDebugMixedPerLayer = edgeDebugCornersInsideMax - edgeDebugCornersInsideMin;
                float  edgeDebugMixedCell = max(edgeDebugMixedPerLayer.r, max(edgeDebugMixedPerLayer.g, edgeDebugMixedPerLayer.b));
                edgeDebugTileTransition = edgeDebugMixedCell * (1.0 - wallCutAmount);
                edgeDebugWallCut = wallCutAmount * max(edgeDebugMixedCell, 0.35);
                // Band edges are drawn by the 16-case atlas on a 1 m dual grid over the band layer's own splat SDF, so every pixel of a cell agrees.
                float3 edgeBandLayerPresent = step(0.0001, _EdgeBandTop.yzw);
                float3 edgeBandLayerMask = edgeBandLayerPresent * step(max(_EdgeBandTop.y, max(_EdgeBandTop.z, _EdgeBandTop.w)) - 0.0001, _EdgeBandTop.yzw);
                float  edgeBandLayerMaskSum = max(dot(edgeBandLayerMask, float3(1, 1, 1)), 1.0);
                float  wallFieldOn = _WallFieldBounds.z > 0.0001 ? 1.0 : 0.0;
                float  edgeBandActive = (dot(edgeBandLayerMask, float3(1, 1, 1)) > 0.5 || any(_EdgeBandTop.yzw > 0.0001) || any(_EdgeBandFoot > 0.0001)) ? 1.0 : 0.0;
                float  edgeBandCellMetres = 1.0;
                float2 edgeBandCellCoordinate = wxz / edgeBandCellMetres;
                float2 edgeBandCellOrigin = floor(edgeBandCellCoordinate) * edgeBandCellMetres;
                float2 edgeBandCornerPositions[4] = { edgeBandCellOrigin + float2(0, edgeBandCellMetres), edgeBandCellOrigin + edgeBandCellMetres,
                                                      edgeBandCellOrigin + float2(edgeBandCellMetres, 0), edgeBandCellOrigin };
                float4 edgeBandTopCornerInside = 0;
                float4 edgeBandFootCornerInside = 0;
                float4 edgeMarginCornerBareRock = 0;
                [unroll] for (int edgeBandCornerIndex = 0; edgeBandCornerIndex < 4; edgeBandCornerIndex++)
                {
                    float2 edgeBandCornerPosition = edgeBandCornerPositions[edgeBandCornerIndex];
                    float3 edgeBandCornerSplat = SAMPLE_TEXTURE2D_LOD(_SplatMap, sampler_linear_clamp, (edgeBandCornerPosition - _SplatBounds.xy) * edgeSplatScale, 0).rgb;
                    float  edgeBandCornerLayerSdf = dot(edgeBandCornerSplat, edgeBandLayerMask) / edgeBandLayerMaskSum;
                    float  edgeBandCornerTopWidth = EdgeBandTileWidthAt(edgeBandCornerPosition, 4.0, _EdgeBandWidthPerWallMetre.x, 11.3);
                    float  edgeBandCornerFootWidth = EdgeBandTileWidthAt(edgeBandCornerPosition, 4.0, _EdgeBandWidthPerWallMetre.y, 53.1);
                    // Top band: inside the layer but within the width of its edge, or across it; foot band: the mirror on the outside.
                    float  edgeBandSdfTopInside = edgeBandCornerLayerSdf < 0.5 + edgeBandCornerTopWidth / 8.0 ? 1.0 : 0.0;
                    float  edgeBandSdfFootInside = edgeBandCornerLayerSdf > 0.5 - edgeBandCornerFootWidth / 8.0 ? 1.0 : 0.0;
                    // With the wall field on, corners come from the real wall foot / rim distances instead of the layer's painted outline.
                    float  edgeBandCornerFootDistance; float edgeBandCornerRimDistance; float2 edgeBandCornerWallHeights;
                    SampleWallField(edgeBandCornerPosition, IN.positionWS.y, 3.0, 3.0, float2(0.0, 0.0), edgeBandCornerFootDistance, edgeBandCornerRimDistance, edgeBandCornerWallHeights);
                    float  edgeBandFieldTopWidth = EdgeBandTileWidthAt(edgeBandCornerPosition, edgeBandCornerWallHeights.y > 0.0001 ? edgeBandCornerWallHeights.y : 4.0, _EdgeBandWidthPerWallMetre.x, 11.3);
                    float  edgeBandFieldFootWidth = EdgeBandTileWidthAt(edgeBandCornerPosition, edgeBandCornerWallHeights.x > 0.0001 ? edgeBandCornerWallHeights.x : 4.0, _EdgeBandWidthPerWallMetre.y, 53.1);
                    float  edgeBandFieldTopInside = edgeBandCornerRimDistance < min(edgeBandFieldTopWidth, 2.9) ? 1.0 : 0.0;
                    float  edgeBandFieldFootInside = edgeBandCornerFootDistance < min(edgeBandFieldFootWidth, 2.9) ? 1.0 : 0.0;
                    edgeBandTopCornerInside[edgeBandCornerIndex] = lerp(edgeBandSdfTopInside, edgeBandFieldTopInside, wallFieldOn);
                    edgeBandFootCornerInside[edgeBandCornerIndex] = lerp(edgeBandSdfFootInside, edgeBandFieldFootInside, wallFieldOn);
                }
                float  rockMarginCellMetres = 0.5;
                float2 rockMarginCellCoordinate = wxz / rockMarginCellMetres;
                float2 rockMarginCellOrigin = floor(rockMarginCellCoordinate) * rockMarginCellMetres;
                float2 rockMarginCornerPositions[4] = { rockMarginCellOrigin + float2(0, rockMarginCellMetres), rockMarginCellOrigin + rockMarginCellMetres,
                                                        rockMarginCellOrigin + float2(rockMarginCellMetres, 0), rockMarginCellOrigin };
                [unroll] for (int rockMarginCornerIndex = 0; rockMarginCornerIndex < 4; rockMarginCornerIndex++)
                {
                    float2 rockMarginCornerPosition = rockMarginCornerPositions[rockMarginCornerIndex];
                    float  rockMarginCornerFootDistance; float rockMarginCornerRimDistance; float2 rockMarginCornerWallHeights;
                    SampleWallField(rockMarginCornerPosition, IN.positionWS.y, 3.0, 3.0, float2(0.0, 0.0), rockMarginCornerFootDistance, rockMarginCornerRimDistance, rockMarginCornerWallHeights);
                    edgeMarginCornerBareRock[rockMarginCornerIndex] = RockMarginCornerIsBareRock(rockMarginCornerPosition, rockMarginCornerRimDistance, rockMarginCornerWallHeights.y, IN.positionWS.y);
                }
                float3 edgeBandPixelSplat = SAMPLE_TEXTURE2D_LOD(_SplatMap, sampler_linear_clamp, (wxz - _SplatBounds.xy) * edgeSplatScale, 0).rgb;
                float  edgeBandPixelInsideLayer = step(0.5, dot(edgeBandPixelSplat, edgeBandLayerMask) / edgeBandLayerMaskSum);
                // Distance into the band layer from its painted edge, and the band width there; the ramp darkens the layer as it nears its band.
                float edgeBandPixelLayerMetres = (dot(edgeBandPixelSplat, edgeBandLayerMask) / edgeBandLayerMaskSum - 0.5) * 8.0;
                float edgeBandPixelTopWidth = EdgeBandTileWidthAt(wxz, 4.0, _EdgeBandWidthPerWallMetre.x, 11.3);
                float edgeBandRampWidth = max(_EdgeBandTopRamp.x, 0.0001);
                float edgeBandTopInside = lerp(edgeBandPixelInsideLayer, step(wallRimDistance, 2.95), wallFieldOn);
                float edgeBandFootInside = lerp(1.0 - edgeBandPixelInsideLayer, step(wallFootDistance, 2.95), wallFieldOn);
                float edgeBandTopRampMetres = lerp(edgeBandPixelLayerMetres, wallRimDistance, wallFieldOn);
                edgeTileBandTopRampAmount = (1.0 - smoothstep(edgeBandPixelTopWidth, edgeBandPixelTopWidth + edgeBandRampWidth, edgeBandTopRampMetres))
                    * edgeBandTopInside * edgeBandActive * step(0.0001, _EdgeBandTopRamp.x);
                float3 edgeBandDiscardedColour; float edgeBandDiscardedRim;
                float  edgeBandTopTileInk; float edgeBandTopTileCoverage;
                float  edgeBandFootTileInk; float edgeBandFootTileCoverage;
                PaintedTransitionTileCoverage_float(_GroundEdgeTileAtlasB, sampler_linear_clamp, edgeBandTopCornerInside, edgeBandCellCoordinate, 53.0,
                                                    float3(1, 1, 1), float3(0, 0, 0), 0.0, 0.0,
                                                    edgeBandDiscardedColour, edgeBandTopTileInk, edgeBandDiscardedRim, edgeBandTopTileCoverage);
                PaintedTransitionTileCoverage_float(_GroundEdgeTileAtlasB, sampler_linear_clamp, edgeBandFootCornerInside, edgeBandCellCoordinate, 59.0,
                                                    float3(1, 1, 1), float3(0, 0, 0), 0.0, 0.0,
                                                    edgeBandDiscardedColour, edgeBandFootTileInk, edgeBandDiscardedRim, edgeBandFootTileCoverage);
                // Rock margin: the fill / bare-rock boundary is drawn by the same 16-case atlas on its own 1 m dual grid (corners from the cluster mask), hash offset 71.
                float  edgeMarginTileInk; float edgeMarginTileCoverage;
                PaintedTransitionTileCoverage_float(_GroundEdgeTileAtlasB, sampler_linear_clamp, edgeMarginCornerBareRock, rockMarginCellCoordinate, 71.0,
                                                    float3(1, 1, 1), float3(0, 0, 0), 0.0, 0.0,
                                                    edgeBandDiscardedColour, edgeMarginTileInk, edgeBandDiscardedRim, edgeMarginTileCoverage);
                edgeTileMarginFromTiles = step(0.0001, _RockMargin.x) * wallFieldOn;
                edgeTileMarginBareCoverage = edgeMarginTileCoverage;
                edgeTileMarginBareInk = edgeMarginTileInk;
                edgeTileBandFromTiles = edgeBandActive;
                edgeTileBandTopCoverage = edgeBandTopTileCoverage * edgeBandTopInside * edgeBandActive;
                edgeTileBandTopInk = edgeBandTopTileInk * edgeBandTopInside * edgeBandActive;
                edgeTileBandFootCoverage = edgeBandFootTileCoverage * edgeBandFootInside * edgeBandActive;
                edgeTileBandFootInk = edgeBandFootTileInk * edgeBandFootInside * edgeBandActive;

                if (_TerraceCornerOrigin.w > 0.5)
                {
                    float terraceMyLevel = round(IN.terraceLevel);
                    // Rim: the top surface of this level; foot: the lower ground, which receives the plateau's outward flicks.
                    ink = max(ink, TerraceEdgeTileInk(wxz, terraceMyLevel, col));
                    ink = max(ink, TerraceEdgeTileInk(wxz, terraceMyLevel + 1.0, col));
                }
            #elif defined(STITCH_INK_LOOK) && defined(_SPLAT_WORLDTEXTURE)
                // Four corner taps shared by all three channels; a corner's world position gives the same value in every cell that owns it.
                float  transitionCellMetres = max(_StitchTransitionCellMetres, 0.1);
                float2 cellCoordinate = wxz / transitionCellMetres;
                float2 cellOrigin = floor(cellCoordinate) * transitionCellMetres;
                float2 splatScale = 1.0 / max(_SplatBounds.zw, 0.001);
                float3 cornerTopLeft     = SAMPLE_TEXTURE2D_LOD(_SplatMap, sampler_linear_clamp, (cellOrigin + float2(0, transitionCellMetres) - _SplatBounds.xy) * splatScale, 0).rgb;
                float3 cornerTopRight    = SAMPLE_TEXTURE2D_LOD(_SplatMap, sampler_linear_clamp, (cellOrigin + transitionCellMetres - _SplatBounds.xy) * splatScale, 0).rgb;
                float3 cornerBottomRight = SAMPLE_TEXTURE2D_LOD(_SplatMap, sampler_linear_clamp, (cellOrigin + float2(transitionCellMetres, 0) - _SplatBounds.xy) * splatScale, 0).rgb;
                float3 cornerBottomLeft  = SAMPLE_TEXTURE2D_LOD(_SplatMap, sampler_linear_clamp, (cellOrigin - _SplatBounds.xy) * splatScale, 0).rgb;
                PaintedTransitionTile_float(_StitchTransitionAtlas, sampler_linear_clamp, float4(cornerTopLeft.r, cornerTopRight.r, cornerBottomRight.r, cornerBottomLeft.r),
                                            cellCoordinate, 0.0, layerRColour, col, ink, rim, col, ink, rim);
                PaintedTransitionTile_float(_StitchTransitionAtlas, sampler_linear_clamp, float4(cornerTopLeft.g, cornerTopRight.g, cornerBottomRight.g, cornerBottomLeft.g),
                                            cellCoordinate, 17.0, layerGColour, col, ink, rim, col, ink, rim);
                PaintedTransitionTile_float(_StitchTransitionAtlas, sampler_linear_clamp, float4(cornerTopLeft.b, cornerTopRight.b, cornerBottomRight.b, cornerBottomLeft.b),
                                            cellCoordinate, 31.0, layerBColour, col, ink, rim, col, ink, rim);
            #else
                PaintedFringe_float(_FringeTex, sampler_GroundLayers, w.r, gR, wxz, 0, FRINGE_ROWS, fringeWid, fringeLen, brush.r, _BlendNoiseAmount,
                                    layerRColour, col, ink, rim, col, ink, rim);
                PaintedFringe_float(_FringeTex, sampler_GroundLayers, w.g, gG, wxz, 1, FRINGE_ROWS, fringeWid, fringeLen, brush.g, _BlendNoiseAmount,
                                    layerGColour, col, ink, rim, col, ink, rim);
                PaintedFringe_float(_FringeTex, sampler_GroundLayers, w.b, gB, wxz, 2, FRINGE_ROWS, fringeWid, fringeLen, brush.b, _BlendNoiseAmount,
                                    layerBColour, col, ink, rim, col, ink, rim);
            #endif

            #if defined(_CLIFFS)
                half2 cw = pow(abs(n.xz), 4.0h);
                cw /= max(cw.x + cw.y, 0.0001h);
                float3 cliffCol =
                    SAMPLE_TEXTURE2D(_CliffTex, sampler_GroundLayers, posWS.zy / _CliffTileSize).rgb * cw.x +
                    SAMPLE_TEXTURE2D(_CliffTex, sampler_GroundLayers, posWS.xy / _CliffTileSize).rgb * cw.y;
                float steep = 1.0 - smoothstep(_CliffStart, _CliffEnd, n.y);
                float2 gC; DerivativeGradient_float(steep, wxz, gC);
                PaintedFringe_float(_FringeTex, sampler_GroundLayers, steep, gC, wxz, 3, FRINGE_ROWS, fringeWid, fringeLen, brush.r, _BlendNoiseAmount,
                                    cliffCol, col, ink, rim, col, ink, rim);
            #endif

                // ---- macro variation, rim, ink --------------------------------------------
                // Ink stays at full strength zoomed out too: fading it made the painted marks vanish when zooming.
            #if defined(STITCH_INK_LOOK)
                // One pen for edges and detail; the macro tint mostly goes, the reference is flat local colour.
                half4 inkColorForView = half4((half3)_StitchInkColor.rgb, 1.0h);
                half  macroStrengthForView = _MacroStrength * (1.0h - 0.75h * (half)_StitchInkDetailParams.w);
            #else
                half4 inkColorForView = _InkColor;
                half  macroStrengthForView = _MacroStrength;
            #endif
                // Rock margin tops: the layer-boundary highlight rim would outline the top; the margin rock is the boundary there.
                rim *= 1.0 - step(0.0001, _RockMargin.x) * step(0.0001, wallRimDistance) * (1.0 - step(2.95, wallRimDistance));
                // Round 14: a pale highlight along a wall foot is never right either; same suppression inside the foot band.
                // Round 15A: no step(0.0001) lower bound: the pixels exactly at distance 0 (the foot line itself) kept the highlight, which was the thin cream stroke.
                rim *= 1.0 - (1.0 - step(2.95, wallFootDistance));
                PaintedFinish_float(col, macroNoise, _MacroDark.rgb, _MacroLight.rgb, macroStrengthForView, rim, _RimColor, ink, inkColorForView, col);

            #if defined(_GROUND_EDGE_TILES) && defined(_SPLAT_WORLDTEXTURE)
                float4 rimDarkenWeights = layerWeights;
            #else
                float4 rimDarkenWeights = float4(1.0 - saturate(w.r + w.g + w.b), w.r, w.g, w.b);
            #endif

                // Foot drift: soft snow-like dabs of a source layer on the low side of a wall, thinning out away from the foot.
                float footDriftStrength = dot(rimDarkenWeights, _FootDrift);
                // Position along the foot line (derivative-free, outside every branch); the integer second noise coordinate makes each lookup 1-D.
                // Round 25: the fringe pattern is sampled in plain world XZ (2-D noise), masked only by distance from the wall field's foot line: no along-wall coordinate, no per-pixel direction,
                // so a jogging toe or a concave corner cannot turn the pattern into pixel noise.
                float footAlongStability = 1.0;
                // Round 26: soft tufts. Smooth bilinear value noise at 0.6 m features, soft thresholds, no step(); strongest at the toe and exactly 0 from 0.8 m out.
                float footFringeTuftNoise = PaintedRaggedValueNoise(wxz / 0.6 + float2(23.3, 13.0));
                float footFringeTuftPattern = smoothstep(0.25, 0.75, footFringeTuftNoise);
                float footFringeToeBase = 0.5 * (1.0 - smoothstep(0.0, 0.3, wallFootDistance));
                float footFringeDistanceFalloff = 1.0 - smoothstep(0.35, 0.8, wallFootDistance);
                float footFringePlainMask = 1.0 - smoothstep(0.35, 0.5, wallFootDistance); // no along-wall coordinate: a plain flat fringe ring
                float footFringeMask = max(footFringeTuftPattern, footFringeToeBase) * footFringeDistanceFalloff;
                float footStoneGroupGate = step(0.72, PaintedRaggedValueNoise(wxz / 2.5 + float2(91.3, 17.0)));
                float footStoneScatter = footStoneGroupGate
                    * smoothstep(0.48, 0.56, PaintedRaggedValueNoise(wxz / 0.3 + float2(3.9, 19.0)))
                    * (1.0 - smoothstep(0.35, 0.5, wallFootDistance))
                    * footAlongStability;
                float footDriftCarriedMask = 0.0;
                float3 footDriftCarriedColour = float3(0.0, 0.0, 0.0);
                if (wallFootDistance > 0.0001 && wallFootDistance < 2.95 && footDriftStrength > 0.0001)
                {
                    int footDriftSourceIndex = (int)round(_FootDriftSourceLayer);
                    float3 footDriftSourceColour = dirtLayerColour;
                    float3 footDriftSourceAverage = GroundLayerAverageColour(0) * _LayerTint0.rgb;
                    if (footDriftSourceIndex == 1)
                    {
                        footDriftSourceColour = layerRColour;
                        footDriftSourceAverage = GroundLayerAverageColour(1) * _LayerTint1.rgb;
                    }
                    else if (footDriftSourceIndex == 2)
                    {
                        footDriftSourceColour = layerGColour;
                        footDriftSourceAverage = GroundLayerAverageColour(2) * _LayerTint2.rgb;
                    }
                    else if (footDriftSourceIndex >= 3)
                    {
                        footDriftSourceColour = layerBColour;
                        footDriftSourceAverage = GroundLayerAverageColour(3) * _LayerTint3.rgb;
                    }
                    float footDriftRelativeBrightness = Luminance(footDriftSourceColour) / max(Luminance(footDriftSourceAverage), 0.02);
                    // Width stays under the 3.0 "no wall" sentinel in uv2.
                    float footDriftLocalWidth = clamp(_FootDriftWidth * (0.45 + 0.9 * (float)brush.g), 0.05, 2.9);
                    float footDriftDistanceFraction = wallFootDistance / footDriftLocalWidth;
                    float footDriftThreshold = lerp(0.8, 1.3, footDriftDistanceFraction);
                    float footDriftDabMask = smoothstep(footDriftThreshold - 0.05, footDriftThreshold + 0.05, footDriftRelativeBrightness)
                        * (1.0 - smoothstep(0.75, 1.0, footDriftDistanceFraction));
                    // Denser core right at the foot: lower threshold so more dabs exist in the first 45 % of the width.
                    float footDriftCoreThreshold = footDriftThreshold - 0.25;
                    footDriftDabMask *= footFringeMask;
                    float footDriftCoreMask = smoothstep(footDriftCoreThreshold - 0.05, footDriftCoreThreshold + 0.05, footDriftRelativeBrightness)
                        * (1.0 - smoothstep(0.3, 0.45, footDriftDistanceFraction)) * footFringeMask;
                    // Only where the foot band keeps drift snow (Edges1); other scenes keep their drift unchanged.
                    // Round 17A (D-35..): the dab brightness gate alone passed ~45 % of the foot line; where the scene keeps foot drift the fringe itself (85 % of
                    // the line, 0.3-1.0 m tufts, already scaled by the wall height) is solid fill, with the dab texture only varying its upper half.
                    float footDriftSolidFringe = footFringeMask * lerp(1.0, 0.7 + 0.3 * smoothstep(0.5, 0.8, footDriftRelativeBrightness), smoothstep(0.35, 0.7, footDriftDistanceFraction));
                    footDriftDabMask = max(footDriftDabMask, max(footDriftCoreMask, footDriftSolidFringe) * step(0.0001, _EdgeBandFootKeepDrift));
                    col = lerp(col, footDriftSourceColour, saturate(footDriftDabMask * footDriftStrength));
                    footDriftCarriedMask = saturate(footDriftDabMask * footDriftStrength)
                        * lerp(0.75, 1.0, PaintedRaggedValueNoise(wxz / 0.6 + 811.3));
                    footDriftCarriedColour = footDriftSourceColour;
                }

                // Rim wet dapple: dark fill blotches stay near the rim and dry out to the fill average further in, so they stop reading as camouflage.
                float rimWetDappleStrength = dot(rimDarkenWeights, _RimWetDapple);
                if (rimWetDappleStrength > 0.0001)
                {
                    float3 rimWetDappleLayerAverage =
                        GroundLayerAverageColour(0) * _LayerTint0.rgb * rimDarkenWeights.x
                        + GroundLayerAverageColour(1) * _LayerTint1.rgb * rimDarkenWeights.y
                        + GroundLayerAverageColour(2) * _LayerTint2.rgb * rimDarkenWeights.z
                        + GroundLayerAverageColour(3) * _LayerTint3.rgb * rimDarkenWeights.w;
                    float rimWetDappleReach = min(_RimWetDappleReach, 2.9) * lerp(0.55, 1.45, PaintedRaggedEdgeNoise(wxz * 0.7));
                    float rimWetDappleDryness = (wallRimDistance <= 0.0001 || wallRimDistance >= 2.95)
                        ? 1.0 : smoothstep(0.25 * rimWetDappleReach, rimWetDappleReach, wallRimDistance);
                    col = lerp(col, max(col, rimWetDappleLayerAverage * 1.03), saturate(rimWetDappleDryness * rimWetDappleStrength));
                    col = lerp(col, col * 0.88, saturate((1.0 - rimWetDappleDryness) * rimWetDappleStrength * 0.5));
                }

                // Darken toward the cliff rim on the high side; a stream of 0 means no rim data.
                float rimDarkenStrength = dot(rimDarkenWeights, _RimDarken);
                float rimDarkenBand = 0.0;
                if (wallRimDistance > 0.0001 && wallRimDistance < 2.95)
                {
                    float rimDarkenBaseWidth = min(_RimDarkenWidth * (0.6 + 0.8 * (float)brush.g), 2.9);
                    float rimRaggedNoise = PaintedRaggedEdgeNoise(wxz);
                    float rimDarkenRaggedWidth = min(rimDarkenBaseWidth * lerp(0.35, 1.6, rimRaggedNoise), 2.9);
                    float rimDarkenWidthBlended = max(lerp(rimDarkenBaseWidth, rimDarkenRaggedWidth, saturate(_RimDarkenRaggedness)), 0.001);
                    float rimDarkenFalloff = 1.0 - smoothstep(0.0, rimDarkenWidthBlended, wallRimDistance);
                    // Ragged mode fades out as a gradient (darkest at the rim); 0 keeps the original smoothstep exactly.
                    float rimDarkenGradient = rimDarkenFalloff * rimDarkenFalloff;
                    rimDarkenBand = lerp(rimDarkenFalloff, rimDarkenGradient, saturate(_RimDarkenRaggedness));
                }
                col = lerp(col, col * (float3)_RimDarkenColor.rgb, saturate(rimDarkenBand * rimDarkenStrength));

                // Ragged wet margin: distance to the clean rim minus three-size noise, cut at zero, gives hard bites and islands instead of an even ring.
                float rimWetMarginStrength = dot(rimDarkenWeights, _RimWetMargin);
                float rimWetMarginRimDistanceDerivative = fwidth(wallRimDistance); // outside the branch: derivatives are undefined inside it
                if (rimWetMarginStrength > 0.0001 && wallRimDistance > 0.0001 && wallRimDistance < 2.95)
                {
                    float rimWetMarginWidth = min(_RimWetMarginWidth, 2.9 / 1.75);
                    float rimWetNoiseLarge = PaintedRaggedValueNoise(wxz / 4.0 + 7.7);
                    float rimWetNoiseMedium = PaintedRaggedValueNoise(wxz / 1.2 + 23.1);
                    float rimWetNoiseSmall = PaintedRaggedValueNoise(wxz / 0.4 + 59.3);
                    float rimWetMarginCut = wallRimDistance - rimWetMarginWidth * (0.25 + 1.5 * rimWetNoiseLarge)
                        // The finer sizes are absolute metres: scaled by a 0.6 m width they only wobbled a smooth arc (round 11).
                        - 0.8 * (rimWetNoiseMedium - 0.5)
                        - 0.4 * (rimWetNoiseSmall - 0.5);
                    float rimWetMarginSoftness = clamp(rimWetMarginRimDistanceDerivative, 0.02, 0.06);
                    float rimWetMarginMask = 1.0 - smoothstep(-rimWetMarginSoftness, rimWetMarginSoftness, rimWetMarginCut);
                    col = lerp(col, col * (float3)_RimWetMarginColor.rgb, saturate(rimWetMarginMask * rimWetMarginStrength));
                }

                // Edge bands: crisp textured rock slab inside the rim (top) and rubble outside the foot (foot); width follows wall height.
                // Derivatives are taken outside the branches (undefined inside non-uniform control flow).
                float edgeBandFootDistanceAA = max(fwidth(wallFootDistance), 1e-4);
                float edgeBandRimDistanceAA = max(fwidth(wallRimDistance), 1e-4);
                float edgeBandInkPixelWidth = _EdgeBandInk.x;
                float edgeBandInkStrength = _EdgeBandInk.y;
                float edgeBandKeepTopDabs = _EdgeBandInk.z;
                float edgeBandInkBreakFraction = _EdgeBandInk.w;
                // Rock margin mode (round 2B): one wall-field mask with a world-XZ wandering width replaces the band/ramp/ink stack on the top.
                float rockMarginOn = step(0.0001, _RockMargin.x);
                float edgeBandTopStrength = max(dot(rimDarkenWeights, _EdgeBandTop), _RockMargin.x);
                float edgeBandFootStrength = dot(rimDarkenWeights, _EdgeBandFoot);
                float edgeBandTileInverse = 1.0 / max(_EdgeBandTileMetres, 0.01);
                float3 edgeBandSlabSample = SAMPLE_TEXTURE2D(_EdgeBandSlabTex, sampler_trilinear_repeat, wxz * edgeBandTileInverse).rgb;
                float3 edgeBandTalusSample = SAMPLE_TEXTURE2D(_EdgeBandTalusTex, sampler_trilinear_repeat, wxz * edgeBandTileInverse).rgb;
                float edgeBandTopWallHeight = wallAdjacentHeights.y > 0.0001 ? wallAdjacentHeights.y : 4.0;
                float edgeBandFootWallHeight = wallAdjacentHeights.x > 0.0001 ? wallAdjacentHeights.x : 4.0;

                if (edgeBandTopStrength > 0.0001 && (rockMarginOn > 0.5
                    ? (wallRimDistance > 0.0001 && wallRimDistance < 2.95)
                    : (edgeTileBandFromTiles > 0.5 || (wallRimDistance > 0.0001 && wallRimDistance < 2.95))))
                {
                    float topBaseWidth = clamp(edgeBandTopWallHeight * _EdgeBandWidthPerWallMetre.x, _EdgeBandWidthClamp.x, _EdgeBandWidthClamp.y);
                    float topLocalWidth = topBaseWidth * lerp(0.45, 1.4, PaintedRaggedValueNoise(wxz / 3.5 + 11.3))
                        + 0.3 * (PaintedRaggedValueNoise(wxz / 0.9 + 37.9) - 0.5)
                        // Small bites so the boundary reads broken rock, not a smooth curve (round 12).
                        + 0.24 * (step(0.62, PaintedRaggedValueNoise(wxz / 0.35 + 5.3)) - 0.3);
                    if (_EdgeBandWidthShape.x > 0.0)
                    {
                        float topWidthNoise = 0.7 * PaintedRaggedValueNoise(wxz / _EdgeBandWidthShape.x + 211.3)
                            + 0.3 * PaintedRaggedValueNoise(wxz / (_EdgeBandWidthShape.x * 0.37) + 147.1);
                        float topShapedWidth = topBaseWidth * lerp(_EdgeBandWidthShape.y, _EdgeBandWidthShape.z, smoothstep(0.3, 0.7, topWidthNoise));
                        // Raggedness fades out where the band is nearly gone so bites cannot create a band from nothing.
                        float topRaggedness = _EdgeBandWidthShape.w * (PaintedRaggedValueNoise(wxz / 0.8 + 301.7) - 0.5) * 2.0
                            + 0.24 * (step(0.62, PaintedRaggedValueNoise(wxz / 0.35 + 5.3)) - 0.3);
                        topLocalWidth = topShapedWidth + topRaggedness * saturate(topShapedWidth / 0.3);
                    }
                    topLocalWidth = min(topLocalWidth, 2.85);
                    float topCut = wallRimDistance - topLocalWidth;
                    float topMask = 1.0 - smoothstep(-edgeBandRimDistanceAA, edgeBandRimDistanceAA, topCut);
                    topMask = edgeTileBandFromTiles > 0.5 ? edgeTileBandTopCoverage : topMask;
                    float3 topBandColour = (float3)_EdgeBandTopColour.rgb * lerp(float3(0.5, 0.5, 0.5), edgeBandSlabSample, _EdgeBandTopRamp.z) * 2.0;
                    // Snow dabs and other bright ground paint stay on top of the rock.
                    // Only dab cores survive (snow between dabs is ~2x the band): at 1.35 every snow pixel hid the band (round 12).
                    float topGroundIsBrighter = step(_EdgeBandDabCoreRatio * Luminance(topBandColour), Luminance(col));
                    topMask *= 1.0 - edgeBandKeepTopDabs * topGroundIsBrighter;
                    // Rock margin (round 6B): an authored fill-priority mask (12 m tile, MarginClusterMask.png) is thresholded against a rim-distance ramp,
                    // so fill is solid far from the rim, then big patches with bare lanes, then a few small patches, then bare rock at the rim.
                    // Round 9B: wander period 5-8 m (was 9-14) and range 0.7-3.0 m (was 1.2-3.0) so the bare band visibly breathes along one rim.
                    float rockMarginWanderNoise = 0.65 * PaintedRaggedValueNoise(wxz / 5.0 + 211.3) + 0.35 * PaintedRaggedValueNoise(wxz / 8.0 + 147.1);
                    // Summed value noises cluster near 0.5, so a tight smoothstep stretches them over the full range.
                    // Round 19A: the margin is as wide as the wall is tall, up to 1.5 m of wall (a 6 cm step has no wet-rock band). Edges1 6.5-9 m and Edges2 4 m: scale 1.
                    float rockMarginWallHeightScale = saturate(edgeBandTopWallHeight / 1.5);
                    float rockMarginWidth = min(lerp(0.78, 2.65, smoothstep(0.26, 0.78, rockMarginWanderNoise)) * _RockMargin.y * rockMarginWallHeightScale, 2.9);
                    float rockMarginClusterPriority = SAMPLE_TEXTURE2D(_MarginClusterTex, sampler_trilinear_repeat, wxz / 12.0).r;
                    // Piecewise threshold fitted to the mask's histogram so fill covers ~10 / 35 / 70 % of the margin at 25 / 50 / 75 % of the width
                    // (the old straight ramp gave 4 / 22 / 41 %). Mask is 0 over ~30 % of the tile, so 0.04 at 75 % keeps 70 % reachable.
                    float rockMarginWidthFraction = saturate(wallRimDistance / rockMarginWidth);
                    // Round 15A (D-29): the fill crosses the rim. 0.628 is the 60th percentile of the round-15 MarginClusterMask.png (40 % of the rim
                    // is fill); PaintedCliffFace.shader PAINTED_MARGIN_RIM_FILL_THRESHOLD must match it. Inner end (0.04 -> -0.05) unchanged.
                    float rockMarginFillThreshold = rockMarginWidthFraction < 0.5 ? lerp(0.635, 0.627, rockMarginWidthFraction / 0.5)
                        : rockMarginWidthFraction < 0.75 ? lerp(0.627, 0.41, (rockMarginWidthFraction - 0.5) / 0.25)
                        : lerp(0.41, -0.05, (rockMarginWidthFraction - 0.75) / 0.25);
                    // Round 17A (D-35): same clumps hold over the outer half (38 / 40 % fill at 0 / 50 % of the width), then close (60 % at 75 %, 100 % at the inner edge).
                    // Thresholds are percentiles of MarginClusterMask.png R (62nd 0.635, 60th 0.627, 40th 0.41); wall shader PAINTED_MARGIN_RIM_FILL_THRESHOLD = 0.635.
                    float rockMarginFillCoverage = smoothstep(rockMarginFillThreshold - 0.04, rockMarginFillThreshold + 0.04, rockMarginClusterPriority);
                    float rockMarginInside = 1.0 - smoothstep(rockMarginWidth - 0.12, rockMarginWidth, wallRimDistance);
                    float rockMarginRimIsExposed = WallFieldRimIsExposedEdgeOfThisSurface(wxz, IN.positionWS.y);
                    float rockMarginMask = rockMarginInside * (1.0 - rockMarginFillCoverage * _RockMargin.w) * rockMarginRimIsExposed;
                    // Drawn edge: the atlas lobes replace the soft cluster threshold; the 0.5 m tail keeps a lobe from reaching past the margin's outer edge.
                    float rockMarginDrawnReach = 1.0 - smoothstep(rockMarginWidth + 0.15, rockMarginWidth + 0.55, wallRimDistance);
                    rockMarginMask = lerp(rockMarginMask, edgeTileMarginBareCoverage * rockMarginRimIsExposed, edgeTileMarginFromTiles);
                    edgeDebugMarginMask = saturate(rockMarginMask * rockMarginOn);
                    topMask = lerp(topMask, rockMarginMask, rockMarginOn);
                    // Boosted slab contrast so cracks read in the margin rock.
                    // Round 7B: the margin is the wall's own rock turning over the rim, so its base is the wall's face colour (PaintedCliffFace
                    // albedo at the rim = faceColour x atlas value) tinted by the slab for plates and cracks; no lift, no pull toward the fill.
                    // Falls back to _EdgeBandTopColour (and the old 0.35 pull toward fill) when the grade colours are off or unset.
                    float marginHasWallColour = step(0.5, _CliffGradeColoursEnabled) * step(0.0001, dot(_CliffFaceColour.rgb, float3(1.0, 1.0, 1.0)));
                    float3 rockMarginBaseColour = lerp((float3)_EdgeBandTopColour.rgb, _CliffFaceColour.rgb, marginHasWallColour);
                    float3 rockMarginSlabColour = rockMarginBaseColour * max(0.5 + (edgeBandSlabSample - 0.5) * 3.5, 0.05) * 2.0;
                    // Round 8 (D-14): with a wall colour the margin is the wall's own albedo, atlas value x face colour (PaintedCliffFace body/lip rows),
                    // projected on world XZ at the wall's texel density (16 m along per repeat, atlas metres or body tile metres across).
                    // The grade whole-face atlas is a global; scenes without one bind _CliffFaceAtlasForMargin (the wall material's _FaceAtlas).
                    // No lighting-tone, lift or darkening terms here: the ground's normal lighting is the only difference from the face.
                    if (marginHasWallColour > 0.5)
                    {
                        float marginAtlasValue = -1.0;
                        float marginAtlasWarmth = 0.0;
                        if (_CliffGradeFaceAtlasEnabled > 0.5 && _CliffGradeFaceAtlasMetres > 0.01)
                        {
                            float4 marginGradeSample = SAMPLE_TEXTURE2D(_CliffGradeFaceAtlas, sampler_trilinear_repeat, float2(wxz.x / 16.0, wxz.y / _CliffGradeFaceAtlasMetres));
                            marginAtlasValue = marginGradeSample.r;
                            marginAtlasWarmth = 1.0 - marginGradeSample.a;
                        }
                        else if (_CliffFaceAtlasForMarginEnabled > 0.5)
                        {
                            float marginBodyTileMetres = max(_CliffFaceAtlasForMarginBodyTileMetres, 0.01);
                            float4 marginBoundSample = SAMPLE_TEXTURE2D(_CliffFaceAtlasForMargin, sampler_trilinear_repeat, float2(wxz.x / 16.0, 0.2 + 0.6 * frac(wxz.y / marginBodyTileMetres)));
                            marginAtlasValue = marginBoundSample.r;
                        }
                        if (marginAtlasValue >= 0.0)
                        {
                            float3 marginWarmTint = dot(_CliffWarmPlaneTint.rgb, float3(1.0, 1.0, 1.0)) > 0.0 ? _CliffWarmPlaneTint.rgb : float3(1.0, 1.0, 1.0);
                            float3 marginWallAlbedo = marginAtlasValue * _CliffFaceColour.rgb;
                            rockMarginSlabColour = lerp(marginWallAlbedo, marginWallAlbedo * marginWarmTint, marginAtlasWarmth);
                        }
                    }
                    // Wall crack language on the margin colour only (wall axes: along = world x, height = world z). The atlas body row has std 0.04 (7 % of its mean 0.59) at 128 px/m, so its low contrast is the art, not mip wash-out.
                    float marginCrackPhase = wxz.x * 3.17 + wxz.y / 1.6 + 41.0;
                    float marginCrackId = floor(marginCrackPhase + 0.5);
                    float marginCrackJog = (PaintedRaggedValueNoise(float2(wxz.y / 0.8 + marginCrackId * 37.0, 5.0)) - 0.5) * 0.7;
                    float marginCrackLine = 1.0 - smoothstep(0.05, 0.14, abs(frac(marginCrackPhase + marginCrackJog + 0.5) - 0.5));
                    float marginCrackSegmentKeep = smoothstep(0.52, 0.60, PaintedRaggedValueNoise(float2(wxz.y / 0.9 + marginCrackId * 53.0 + 3.0, 7.0)));
                    float marginCrackFineCut = step(0.32, PaintedRaggedValueNoise(float2(wxz.y / 0.45 + wxz.x * 1.93 + 7.7, 9.0)));
                    float marginCrack = marginCrackLine * marginCrackSegmentKeep * marginCrackFineCut * marginHasWallColour;
                    rockMarginSlabColour *= 1.0 - 0.55 * marginCrack;
                    topBandColour = lerp(topBandColour, lerp(rockMarginSlabColour, col, _RockMargin.z * (1.0 - marginHasWallColour)), rockMarginOn);
                    // Upper surface darkens toward its band over the ramp width (reference: sand greys over 1-2 m before it tears).
                    col = lerp(col, lerp(col, topBandColour, 0.5), saturate(edgeTileBandTopRampAmount * _EdgeBandTopRamp.y * edgeBandTopStrength * (1.0 - rockMarginOn)));
                    col = lerp(col, topBandColour, saturate(topMask * edgeBandTopStrength));
                    edgeDebugBandMask = max(edgeDebugBandMask, saturate(topMask * edgeBandTopStrength));
                    float topInkMask = (1.0 - smoothstep(0.0, edgeBandInkPixelWidth * edgeBandRimDistanceAA, abs(topCut)))
                        * edgeBandInkStrength * step(edgeBandInkBreakFraction, PaintedRaggedValueNoise(wxz / 1.6 + 71.7));
                    topInkMask = edgeTileBandFromTiles > 0.5 ? edgeTileBandTopInk * edgeBandInkStrength * step(edgeBandInkBreakFraction, PaintedRaggedValueNoise(wxz / 1.6 + 71.7)) : topInkMask;
                    // The scene pen colour is tinted (green on Edges3); a band's ink is its own rock darkened (round 12).
                    col = lerp(col, topBandColour * 0.25, saturate(topInkMask * edgeBandTopStrength * (1.0 - rockMarginOn)));
                    // Drawn ink of the margin's atlas edge, on the fill side of the boundary only (never inked inside the bare rock).
                    float rockMarginDrawnInk = edgeTileMarginBareInk * edgeTileMarginFromTiles * rockMarginOn * (1.0 - edgeTileMarginBareCoverage) * rockMarginRimIsExposed;
                    col = lerp(col, rockMarginSlabColour * 0.35, saturate(rockMarginDrawnInk * edgeBandInkStrength * 0.6));
                }

                if (edgeBandFootStrength > 0.0001 && (edgeTileBandFromTiles > 0.5 || (wallFootDistance > 0.0001 && wallFootDistance < 2.95)))
                {
                    float footBaseWidth = clamp(edgeBandFootWallHeight * _EdgeBandWidthPerWallMetre.y, _EdgeBandWidthClamp.x, _EdgeBandWidthClamp.y);
                    float footLocalWidth = footBaseWidth * lerp(0.45, 1.4, PaintedRaggedValueNoise(wxz / 3.5 + 53.1))
                        + 0.3 * (PaintedRaggedValueNoise(wxz / 0.9 + 91.7) - 0.5)
                        + 0.24 * (step(0.62, PaintedRaggedValueNoise(wxz / 0.35 + 29.1)) - 0.3);
                    if (_EdgeBandWidthShape.x > 0.0)
                    {
                        float footWidthNoise = 0.7 * PaintedRaggedValueNoise(wxz / _EdgeBandWidthShape.x + 419.9)
                            + 0.3 * PaintedRaggedValueNoise(wxz / (_EdgeBandWidthShape.x * 0.37) + 263.3);
                        float footShapedWidth = footBaseWidth * lerp(_EdgeBandWidthShape.y, _EdgeBandWidthShape.z, smoothstep(0.3, 0.7, footWidthNoise));
                        float footRaggedness = _EdgeBandWidthShape.w * (PaintedRaggedValueNoise(wxz / 0.8 + 503.9) - 0.5) * 2.0
                            + 0.24 * (step(0.62, PaintedRaggedValueNoise(wxz / 0.35 + 29.1)) - 0.3);
                        footLocalWidth = footShapedWidth + footRaggedness * saturate(footShapedWidth / 0.3);
                    }
                    footLocalWidth = min(footLocalWidth, 2.85);
                    float footCut = wallFootDistance - footLocalWidth;
                    float footMask = 1.0 - smoothstep(-edgeBandFootDistanceAA, edgeBandFootDistanceAA, footCut);
                    footMask = (edgeTileBandFromTiles > 0.5 ? edgeTileBandFootCoverage : footMask) * footStoneScatter;
                    float3 footBandColour = (float3)_EdgeBandFootColour.rgb * lerp(float3(0.5, 0.5, 0.5), edgeBandTalusSample, _EdgeBandTopRamp.z) * 2.0;
                    col = lerp(col, footBandColour, saturate(footMask * edgeBandFootStrength));
                    edgeDebugBandMask = max(edgeDebugBandMask, saturate(footMask * edgeBandFootStrength));
                    float footInkMask = (1.0 - smoothstep(0.0, edgeBandInkPixelWidth * edgeBandFootDistanceAA, abs(footCut)))
                        * edgeBandInkStrength * step(edgeBandInkBreakFraction, PaintedRaggedValueNoise(wxz / 1.6 + 17.9));
                    footInkMask = edgeTileBandFromTiles > 0.5 ? edgeTileBandFootInk * edgeBandInkStrength * step(edgeBandInkBreakFraction, PaintedRaggedValueNoise(wxz / 1.6 + 17.9)) : footInkMask;
                    footInkMask *= footStoneScatter;
                    col = lerp(col, footBandColour * 0.25, saturate(footInkMask * edgeBandFootStrength));
                    // Soft snow dabs from the foot drift stay on top of the dark rubble.
                    col = lerp(col, footDriftCarriedColour, saturate(footDriftCarriedMask * _EdgeBandFootKeepDrift));
                }

                // Contact shadow at wall feet; a stream of 0 means the mesh carries no plateau data. After the bands so it darkens the foot band too.
                float contactShadow = (wallFootDistance > 0.0001)
                    ? (1.0 - smoothstep(0.0, 1.5, wallFootDistance)) * (float)_ContactShadowStrength : 0.0;
                col *= 1.0 - contactShadow * 0.55;

                // Derivatives taken before any branch: inside a non-uniform branch they are undefined on band-edge pixels.
                float2 worldDerivativeX = ddx(wxz);
                float2 worldDerivativeY = ddy(wxz);
                float2 distanceDerivative = float2(ddx(wallFootDistance), ddy(wallFootDistance));

                // Outward (away from the wall) unit direction in world XZ = gradient of the foot distance; zero when undefined.
                float2 wallFootOutwardXZ = float2(0.0, 0.0);
                float wallFootOutwardDeterminant = worldDerivativeX.x * worldDerivativeY.y - worldDerivativeX.y * worldDerivativeY.x;
                if (abs(wallFootOutwardDeterminant) > 1e-8)
                {
                    float2 wallFootDistanceGradientWorld = float2(
                        (distanceDerivative.x * worldDerivativeY.y - distanceDerivative.y * worldDerivativeX.y),
                        (distanceDerivative.y * worldDerivativeX.x - distanceDerivative.x * worldDerivativeY.x)) / wallFootOutwardDeterminant;
                    float wallFootGradientLength = length(wallFootDistanceGradientWorld);
                    if (wallFootGradientLength > 1e-4)
                        wallFootOutwardXZ = wallFootDistanceGradientWorld / wallFootGradientLength;
                }

                // Wall foot shadow: scalar darkening (hue unchanged) from the wall field only; strengths 0 = off.
                // The cast term falls on the side the sun travels toward: a wall facing the sun casts nothing, one facing away casts fully.
                // Length = wall height x cot(sun elevation), clamped to the 2.9 m the wall field reaches. The shadow map is muted over the
                // same reach so this soft term replaces it instead of stacking on its hard edge.
                float wallFootMainShadowMapMute = 0.0;
                if (wallFootDistance > 0.0001 && wallFootDistance < 2.95)
                {
                    float wallFootShadowWallHeight = wallAdjacentHeights.x > 0.0001 ? wallAdjacentHeights.x : 4.0;
                    float3 wallFootTowardSun = _MainLightPosition.xyz;
                    float wallFootSunHorizontalLength = length(wallFootTowardSun.xz);
                    float2 wallFootShadowTravelXZ = wallFootSunHorizontalLength > 1e-4 ? -wallFootTowardSun.xz / wallFootSunHorizontalLength : float2(0.0, 0.0);
                    float wallFootShadowFacing = saturate(dot(wallFootOutwardXZ, wallFootShadowTravelXZ));
                    float wallFootSunCotangent = wallFootSunHorizontalLength / max(wallFootTowardSun.y, 0.05);
                    // Round 17A: cubic falloff, the same curve the wall uses for its own foot contact shadow, so both sides of the foot line share one gradient.
                    float wallFootContactFraction = 1.0 - saturate(wallFootDistance / max(_WallFootShadow.y, 0.01));
                    float wallFootContactTerm = 1.0 - saturate(_WallFootShadow.x) * wallFootContactFraction * wallFootContactFraction * wallFootContactFraction;
                    float wallFootCastLength = min(wallFootShadowWallHeight * wallFootSunCotangent, 2.9);
                    // Round 17A: (1 - t)^2 reaches zero value and zero slope at the cast length, so the shadow's end is never a visible knee or band.
                    float wallFootCastFraction = saturate(wallFootDistance / max(wallFootCastLength, 0.05));
                    float wallFootCastTerm = 1.0 - saturate(_WallFootShadow.z) * wallFootShadowFacing * (1.0 - wallFootCastFraction) * (1.0 - wallFootCastFraction);
                    col *= wallFootContactTerm * wallFootCastTerm;
                    // Round 17A: the real shadow map crossfades in over the same stretch the field cast fades out (0.5 x cast length to the 2.95 m cap), not a late 1.9-2.95 m step.
                    wallFootMainShadowMapMute = _WallFootShadow.z > 0.0001 ? 1.0 - smoothstep(0.5 * wallFootCastLength, 2.95, wallFootDistance) : 0.0;
                }

                // Low-ledge foot: darker dirt strip plus diagonal ink hatching on the low side beside a wall foot (uv2.x; 0 = no data).
                float footHatchStrength = dot(rimDarkenWeights, _FootHatch);
                if (wallFootDistance > 0.0001 && wallFootDistance < 2.95 && footHatchStrength > 0.0001)
                {
                    // 3.0 in uv2 means "no wall in reach", so the band must never be wide enough to touch it.
                    float footHatchBandWidth = clamp(_FootHatchWidth * (0.7 + 0.6 * (float)brush.b), 0.001, 2.9);
                    float footHatchBand = 1.0 - smoothstep(0.0, footHatchBandWidth, wallFootDistance);
                    float footStripAmount = saturate(footHatchBand * _FootHatchStripDarken * footHatchStrength);
                    col = lerp(col, col * (float3)_FootHatchStripColor.rgb * 2.0, footStripAmount);

                    // Direction across the band = gradient of foot distance in world XZ, from screen derivatives.
                    float worldDeterminant = worldDerivativeX.x * worldDerivativeY.y - worldDerivativeX.y * worldDerivativeY.x;
                    float2 strokeDirection = normalize(float2(0.8, 0.6));
                    if (abs(worldDeterminant) > 1e-8)
                    {
                        float2 distanceGradientWorld = float2(
                            (distanceDerivative.x * worldDerivativeY.y - distanceDerivative.y * worldDerivativeX.y),
                            (distanceDerivative.y * worldDerivativeX.x - distanceDerivative.x * worldDerivativeY.x)) / worldDeterminant;
                        float gradientLength = length(distanceGradientWorld);
                        if (gradientLength > 1e-4)
                            strokeDirection = distanceGradientWorld / gradientLength;
                    }
                    float2 strokeAlongFoot = float2(-strokeDirection.y, strokeDirection.x);

                    float footHatchSpacingSafe = max(_FootHatchSpacing, 0.001);
                    float stripeCoordinate = dot(wxz, strokeAlongFoot) / footHatchSpacingSafe;
                    float stripeIndex = floor(stripeCoordinate);
                    float strokeOnStripe = 1.0 - step(0.22, frac(stripeCoordinate));
                    float strokeLengthRandom = frac(sin(stripeIndex * 12.9898) * 43758.5453);
                    float strokeGapRandom = frac(sin(stripeIndex * 78.233 + 37.719) * 43758.5453);
                    float strokeLength = footHatchBandWidth * lerp(0.4, 1.0, strokeLengthRandom);
                    float strokePresent = step(0.15, strokeGapRandom) * step(wallFootDistance, strokeLength);
                    col = lerp(col, _FootHatchColor.rgb, saturate(strokeOnStripe * strokePresent * footHatchStrength * 0.85));
                }

                // ---- plant tone overlay under the carpet: each layer follows its palette plant id (strength 0 when the globals are unset) ----
                // Splat channels are signed distances (0.5 = border), not coverage; use each layer's final blend weight, the same ground the player sees.
                float plantToneLayerWeights[5];
                plantToneLayerWeights[0] = layerWeights.x;
                plantToneLayerWeights[1] = layerWeights.y;
                plantToneLayerWeights[2] = layerWeights.z;
                plantToneLayerWeights[3] = layerWeights.w;
            #if defined(_GROUND_SPECIAL1)
                plantToneLayerWeights[4] = groundSpecial1Weight;
            #else
                plantToneLayerWeights[4] = 0.0;
            #endif
                float plantToneLayerPlantIds[5];
                float4 plantToneActiveIds = _GroundLayerPlantIds;
                float plantToneActiveSpecialId = _GroundLayerPlantIdSpecial.x;
            #if defined(_GROUND_BIOME_BORDER)
                // The coverage from the 16-case atlas is close to binary, so the biome under the pixel is a hard pick.
                if (biomeBorderSecondOtherCoverage > 0.5)
                {
                    plantToneActiveIds = _OtherSecondGroundLayerPlantIds;
                    plantToneActiveSpecialId = _OtherSecondGroundLayerPlantIdSpecial.x;
                }
                else if (biomeBorderFirstOtherCoverage > 0.5)
                {
                    plantToneActiveIds = _OtherGroundLayerPlantIds;
                    plantToneActiveSpecialId = _OtherGroundLayerPlantIdSpecial.x;
                }
            #endif
                plantToneLayerPlantIds[0] = plantToneActiveIds.x;
                plantToneLayerPlantIds[1] = plantToneActiveIds.y;
                plantToneLayerPlantIds[2] = plantToneActiveIds.z;
                plantToneLayerPlantIds[3] = plantToneActiveIds.w;
                plantToneLayerPlantIds[4] = plantToneActiveSpecialId;
                [unroll]
                for (int plantToneLayerIndex = 0; plantToneLayerIndex < 5; plantToneLayerIndex++)
                {
                    float layerPlantIdValue = plantToneLayerPlantIds[plantToneLayerIndex];
                    if (layerPlantIdValue > -0.5)
                    {
                        int layerPlantId = clamp((int)round(layerPlantIdValue), 0, STITCH_PLANT_CAPACITY - 1);
                        col = lerp(col, StitchPlantGroundToneAt(wxz, layerPlantId),
                                   plantToneLayerWeights[plantToneLayerIndex] * _StitchPlantTonePatch[layerPlantId].w);
                    }
                }

                // ---- wet ground (WeatherShaderBridge pushes _StitchWetness; dry = unchanged) ----
                col = StitchWetAlbedo(col, wetRoadAmount);

                // ---- lighting -------------------------------------------------------------
                float3 lighting;
                PaintedLightingWallFootMuted_float(StrategicProxyShadingPosition(posWS), n, GetNormalizedScreenSpaceUV(IN.positionCS), _AmbientTint.rgb,
                                                   _ShadowStrength, _NdotLInfluence, _PointLightBoost, wallFootMainShadowMapMute, lighting);

                // D-16: the margin is a lit top, the wall face below it a shaded vertical; one uniform gain over the whole margin (no rim-distance term, hue untouched).
                lighting *= lerp(1.0, _RockMarginTopLightGain, edgeDebugMarginMask);
                col *= lighting;
                col = MixFog(col, IN.fogFactor);
                if (_GroundEdgeDebugView > 1.5)
                {
                    float3 marginDebugBase = Luminance(col).xxx * 0.45;
                    col = lerp(marginDebugBase, float3(1.0, 0.0, 0.0), edgeDebugMarginMask);
                }
                else if (_GroundEdgeDebugView > 0.5)
                {
                    float3 edgeDebugBase = Luminance(col).xxx * 0.45;
                    float3 edgeDebugTint = float3(edgeDebugWallCut, edgeDebugTileTransition, edgeDebugBandMask);
                    float  edgeDebugTintAmount = saturate(max(edgeDebugTint.r, max(edgeDebugTint.g, edgeDebugTint.b)));
                    col = lerp(edgeDebugBase, edgeDebugTint, edgeDebugTintAmount * 0.75);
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
                // The stand-in casts the hill shadows only once zooming starts (real tiles cover ground level); collapsed vertices draw nothing.
                if (_StrategicProxy > 0.5 && _StrategicLayerFade <= 0.0001)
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
        // Needed so the ground shows up in the camera depth texture (water shoreline fade, soft particles).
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

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 positionXZ : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                float3 positionWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionCS = TransformWorldToHClip(StrategicProxyPushAway(positionWS));
                OUT.positionXZ = positionWS.xz;
                return OUT;
            }

            half frag(Varyings IN) : SV_Target
            {
                StrategicHandoverClip(IN.positionCS, IN.positionXZ);
                return IN.positionCS.z;
            }
            ENDHLSL
        }
        // ------------------------------------------------------------------------------------
        // Used when SSAO (or anything else) requests the depth-normals prepass.
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On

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
                float2 positionXZ : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                float3 positionWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionCS = TransformWorldToHClip(StrategicProxyPushAway(positionWS));
                OUT.positionXZ = positionWS.xz;
                OUT.normalWS   = TransformObjectToWorldNormal(IN.normalOS);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                StrategicHandoverClip(IN.positionCS, IN.positionXZ);
                return half4(normalize(IN.normalWS), 0);
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
