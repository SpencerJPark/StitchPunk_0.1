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

        float  _CliffGradeFaceAtlasEnabled;

        TEXTURE2D(_FaceAtlas);
        TEXTURE2D(_CliffGradeFaceAtlas);
        SAMPLER(sampler_linear_repeat);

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
                float facing = dot(normalPlan / normalPlanLength, sunPlan / sunPlanLength);
                if (facing < -0.33)
                {
                    // Sun behind the cliff: every visible facet is "away", so split by which side of the sun line it leans.
                    float2 sunDirectionPlan = sunPlan / sunPlanLength;
                    float2 normalDirectionPlan = normalPlan / normalPlanLength;
                    float side = normalDirectionPlan.x * sunDirectionPlan.y - normalDirectionPlan.y * sunDirectionPlan.x;
                    float sideMultiplier = side < -0.2 ? _BackLitSideSteps.x : (side < 0.2 ? _BackLitSideSteps.y : _BackLitSideSteps.z);
                    return _FacetToneSteps.x * sideMultiplier;
                }
                return facing < 0.33 ? _FacetToneSteps.y : _FacetToneSteps.z;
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

            half4 frag(Varyings IN, bool isFrontFace : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                float3 normalWS = normalize(IN.normalWS) * (isFrontFace ? 1.0 : -1.0);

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

                float footValue;
                float bodyValue;
                float lipValue;
                if (_CliffGradeFaceAtlasEnabled > 0.5)
                {
                    footValue = SAMPLE_TEXTURE2D_GRAD(_CliffGradeFaceAtlas, sampler_linear_repeat, float2(atlasU, footV), footGradX, footGradY).r;
                    bodyValue = SAMPLE_TEXTURE2D_GRAD(_CliffGradeFaceAtlas, sampler_linear_repeat, float2(atlasU, bodyV), bodyGradX, bodyGradY).r;
                    lipValue  = SAMPLE_TEXTURE2D_GRAD(_CliffGradeFaceAtlas, sampler_linear_repeat, float2(atlasU, lipV), lipGradX, lipGradY).r;
                }
                else
                {
                    footValue = SAMPLE_TEXTURE2D_GRAD(_FaceAtlas, sampler_linear_repeat, float2(atlasU, footV), footGradX, footGradY).r;
                    bodyValue = SAMPLE_TEXTURE2D_GRAD(_FaceAtlas, sampler_linear_repeat, float2(atlasU, bodyV), bodyGradX, bodyGradY).r;
                    lipValue  = SAMPLE_TEXTURE2D_GRAD(_FaceAtlas, sampler_linear_repeat, float2(atlasU, lipV), lipGradX, lipGradY).r;
                }

                // Lip wins over foot wins over body, seams blended over 5 cm.
                float lipWeight = 1.0 - smoothstep(lipBand - seamHalfWidth, lipBand + seamHalfWidth, heightBelowTop);
                float footWeight = (1.0 - smoothstep(footBand - seamHalfWidth, footBand + seamHalfWidth, heightAboveFoot)) * (1.0 - lipWeight);
                float bodyWeight = saturate(1.0 - lipWeight - footWeight);

                bool useGradeColours = _CliffGradeColoursEnabled > 0.5;
                float3 faceColour = useGradeColours ? _CliffFaceColour.rgb : _FaceColour.rgb;
                float3 lipColour = useGradeColours ? _CliffLipColour.rgb : _LipColour.rgb;
                float3 footColour = useGradeColours ? _CliffFootColour.rgb : _FootColour.rgb;

                float3 albedo = lipValue * lipWeight * lipColour
                              + footValue * footWeight * footColour
                              + bodyValue * bodyWeight * faceColour;
                albedo *= FacetToneStep(normalWS);
                albedo *= 1.0 + _FacetValueJitter * FacetValueHash(normalWS);

                float3 lighting;
                PaintedLighting_float(IN.positionWS, normalWS, GetNormalizedScreenSpaceUV(IN.positionCS), _AmbientTint.rgb,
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
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
