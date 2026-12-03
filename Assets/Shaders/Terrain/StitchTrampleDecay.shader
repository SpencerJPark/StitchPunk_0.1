Shader "Hidden/StitchPunk/StitchTrampleDecay"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Cull Off ZWrite Off ZTest Always

        Pass
        {
            Name "Decay"

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag

            Texture2D _StitchTrampleSource;
            SamplerState sampler_point_clamp;
            float2 _StitchTrampleScrollUv;
            float2 _StitchTrampleDecayPerStep;

            struct Varyings
            {
                float4 positionCs : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(uint vertexId : SV_VertexID)
            {
                Varyings output;
                float2 uv = float2((vertexId << 1) & 2, vertexId & 2);
                float2 clip = uv * 2.0 - 1.0;
            #if defined(UNITY_UV_STARTS_AT_TOP) || defined(SHADER_API_D3D11) || defined(SHADER_API_D3D12) || defined(SHADER_API_METAL) || defined(SHADER_API_VULKAN)
                clip.y = -clip.y;
            #endif
                output.positionCs = float4(clip, 0.0, 1.0);
                output.uv = uv;
                return output;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float2 sourceUv = input.uv + _StitchTrampleScrollUv;
                if (sourceUv.x < 0.0 || sourceUv.x > 1.0 || sourceUv.y < 0.0 || sourceUv.y > 1.0)
                    return float4(0.0, 0.0, 0.0, 0.0);

                float4 field = _StitchTrampleSource.SampleLevel(sampler_point_clamp, sourceUv, 0);
                field.b = max(0.0, field.b - _StitchTrampleDecayPerStep.x);
                field.a = max(0.0, field.a - _StitchTrampleDecayPerStep.y);
                return field;
            }
            ENDHLSL
        }
    }
    Fallback Off
}
