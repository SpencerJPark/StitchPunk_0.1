// Painted/CliffTransitionStrip  -  the drawn strips that carry a cliff wall's rock onto the ground at its foot and onto the plateau top at its rim.
// Mesh: TerrainCliffTransitionStripBuilder. uv0 = (metres along the wall, 0 at the wall to 1 at the drawn edge), uv1 = (0 foot skirt / 1 rim lip, wall height).
// Atlas (Tools/terrain_edge_mock/cliff_transition_strip.py): top half = foot skirt, bottom half = rim lip; R tone (0.5 = base colour), G ink, A cutout.
// Colours are the wall's own grade globals: the lip is the wall's FACE rock carried over the top (owner 2026-11-29: one rock from foot to top,
// differences come from lighting only), the skirt is the wall's foot colour.

Shader "Painted/CliffTransitionStrip"
{
    Properties
    {
        [MainTexture][NoScaleOffset] _StripAtlas ("Strip atlas (top half foot, bottom half lip)", 2D) = "black" {}
        _Cutoff ("Alpha cutoff", Range(0, 1)) = 0.5
        _MetresAlongPerRepeat ("Metres along per atlas repeat", Float) = 8
        _FootColour ("Foot colour (ungraded worlds)", Color) = (0.30, 0.26, 0.23, 1)
        _LipColour ("Lip rock colour (ungraded worlds; graded worlds use the wall face colour)", Color) = (0.33, 0.295, 0.26, 1)
        _InkColour ("Ink colour (a = strength)", Color) = (0.07, 0.06, 0.06, 0.9)
        _FormShade ("Mound form shade (0 = lit as flat ground)", Range(0, 1)) = 0.3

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
            // Past the depth copy, like the tuft cards: the ink pass must not outline the strip, and the strip must draw over the ink at the wall-ground crease it hides.
            "Queue" = "AlphaTest+50"
            "RenderPipeline" = "UniversalPipeline"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite On
            // The outer rows lie 3.5 cm above the ground; the bias keeps them from z-fighting it at grazing angles.
            Offset -1, -1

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

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _FootColour;
                float4 _LipColour;
                float4 _InkColour;
                float4 _AmbientTint;
                half   _Cutoff;
                float  _MetresAlongPerRepeat;
                half   _FormShade;
                half   _ShadowStrength;
                half   _NdotLInfluence;
                half   _PointLightBoost;
            CBUFFER_END

            // Globals from TerrainGradeApplier, the same ones the wall reads.
            float4 _CliffFaceColour;
            float4 _CliffFootColour;
            float  _CliffGradeColoursEnabled;

            TEXTURE2D(_StripAtlas); SAMPLER(sampler_StripAtlas);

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
                float2 uv         : TEXCOORD2;
                float  kind       : TEXCOORD3;
                half   fogFactor  : TEXCOORD4;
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
                OUT.kind       = IN.uv1.x;
                OUT.fogFactor  = ComputeFogFactor(OUT.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                bool isLip = IN.kind > 0.5;
                float across = clamp(IN.uv.y, 0.004, 0.996);
                float alongU = IN.uv.x / max(_MetresAlongPerRepeat, 0.01);
                // Image top half = foot skirt with the wall side at the image top; bottom half = lip with the rim at the image middle.
                float2 atlasUv = float2(alongU, isLip ? 0.5 - 0.5 * across : 1.0 - 0.5 * across);
                // Gradients from the unwrapped coordinates, so the half-atlas jump between the two kinds never picks a low mip.
                float2 gradientX = float2(ddx(alongU), -0.5 * ddx(IN.uv.y));
                float2 gradientY = float2(ddy(alongU), -0.5 * ddy(IN.uv.y));
                half4 texel = SAMPLE_TEXTURE2D_GRAD(_StripAtlas, sampler_StripAtlas, atlasUv, gradientX, gradientY);
                clip(texel.a - _Cutoff);

                bool useGradeColours = _CliffGradeColoursEnabled > 0.5;
                float3 footColour = useGradeColours ? _CliffFootColour.rgb : _FootColour.rgb;
                float3 lipColour = useGradeColours ? _CliffFaceColour.rgb : _LipColour.rgb;
                float3 albedo = (isLip ? lipColour : footColour) * (texel.r * 2.0);
                albedo = lerp(albedo, _InkColour.rgb, texel.g * _InkColour.a);

                // Lit as the ground it lies on, so its drawn edge is a colour change only; the mound keeps a little of its own form.
                float3 lightingNormalWS = normalize(lerp(float3(0, 1, 0), normalize(IN.normalWS), isLip ? 0.0 : _FormShade));
                float3 lighting;
                // The lip lies on the rim, where the wall's own top rows scallop the shadow map; sampling a little above the surface clears them.
                float3 lightingPositionWS = IN.positionWS + float3(0.0, isLip ? 0.3 : 0.0, 0.0);
                PaintedLighting_float(lightingPositionWS, lightingNormalWS, GetNormalizedScreenSpaceUV(IN.positionCS), _AmbientTint.rgb,
                                      _ShadowStrength, _NdotLInfluence, _PointLightBoost, lighting);

                return half4((half3)MixFog(albedo * lighting, IN.fogFactor), 1);
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
