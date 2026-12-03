Shader "Hidden/StitchPunk/StitchTrampleStamp"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Cull Off ZWrite Off ZTest Always

        HLSLINCLUDE
        #pragma target 4.5

        StructuredBuffer<float4> _StitchTrampleStamps;
        float4 _StitchTrampleStampWindow;

        struct Varyings
        {
            float4 positionCs : SV_POSITION;
            float2 corner : TEXCOORD0;
            float2 direction : TEXCOORD1;
        };

        Varyings Vert(uint vertexId : SV_VertexID, uint instanceId : SV_InstanceID)
        {
            static const float2 cornerOffsets[6] =
            {
                float2(-1.0, -1.0), float2(1.0, -1.0), float2(-1.0, 1.0),
                float2(-1.0, 1.0), float2(1.0, -1.0), float2(1.0, 1.0)
            };

            float4 stampPositionDirection = _StitchTrampleStamps[2 * instanceId];
            float4 stampExtra = _StitchTrampleStamps[2 * instanceId + 1];
            float2 corner = cornerOffsets[vertexId];

            float2 world = stampPositionDirection.xy + corner * stampExtra.x;
            float2 uv = (world - _StitchTrampleStampWindow.xy) / _StitchTrampleStampWindow.z;
            float2 clip = uv * 2.0 - 1.0;
        #if defined(UNITY_UV_STARTS_AT_TOP) || defined(SHADER_API_D3D11) || defined(SHADER_API_D3D12) || defined(SHADER_API_METAL) || defined(SHADER_API_VULKAN)
            clip.y = -clip.y;
        #endif

            Varyings output;
            output.positionCs = float4(clip, 0.0, 1.0);
            output.corner = corner;
            output.direction = stampPositionDirection.zw;
            return output;
        }

        float ComputePress(float2 corner)
        {
            float falloffRadial = saturate(1.0 - length(corner));
            return saturate(falloffRadial / 0.4);
        }
        ENDHLSL

        Pass
        {
            Name "Direction"
            ColorMask RG
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            float4 Frag(Varyings input) : SV_Target
            {
                float press = ComputePress(input.corner);
                if (press <= 0.0)
                    discard;

                float directionLength = length(input.direction);
                float2 normalizedDirection = directionLength > 1e-4 ? input.direction / directionLength : float2(0.0, 0.0);
                float directionWeight = directionLength > 1e-4 ? press : 0.0;
                return float4(normalizedDirection, 0.0, directionWeight);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Press"
            ColorMask BA
            BlendOp Max
            Blend One One

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            float4 Frag(Varyings input) : SV_Target
            {
                float press = ComputePress(input.corner);
                if (press <= 0.0)
                    discard;

                return float4(0.0, 0.0, press, press);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
