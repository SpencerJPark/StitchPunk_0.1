// SPIKE (2026-12-05): compares a packed mask array against its per-channel SDF bake.
// Not used by the game. _Sdf = 1 sharpens every channel around 0.5 by its screen-space
// derivative, then both paths run the same composite as PackedChannelRecolor.
Shader "StitchPunk/Spikes/SdfPackedSpike"
{
    Properties
    {
        _MainTex ("Packed Array", 2DArray) = "" {}
        _Slice ("Slice", Float) = 0
        _Sdf ("Treat Channels As SDF", Float) = 0
        _EdgeShift ("Edge Shift (texels, + grows the outline)", Float) = 0
        _SpreadTexels ("Baked Spread (texels)", Float) = 4
        _BaseColor ("Base Color (R)", Color) = (0.93, 0.72, 0.58, 1)
        _SecondColor ("Second Color (G)", Color) = (0.80, 0.55, 0.45, 1)
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        ZTest Always
        Cull Off

        Pass
        {
            CGPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma require 2darray
            #include "UnityCG.cginc"

            UNITY_DECLARE_TEX2DARRAY(_MainTex);
            float _Slice;
            float _Sdf;
            float _EdgeShift;
            float _SpreadTexels;
            float4 _BaseColor;
            float4 _SecondColor;

            struct Varyings
            {
                float4 positionClip : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(float4 positionObject : POSITION, float2 uv : TEXCOORD0)
            {
                Varyings output;
                output.positionClip = UnityObjectToClipPos(positionObject);
                output.uv = uv;
                return output;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float4 packed = UNITY_SAMPLE_TEX2DARRAY(_MainTex, float3(input.uv, _Slice));
                if (_Sdf > 0.5)
                {
                    float4 changePerPixel = max(fwidth(packed), 0.0001);
                    // Shrinking the zone channels while growing alpha thickens the black band between them.
                    float shift = _EdgeShift / (2.0 * _SpreadTexels);
                    float4 threshold = float4(0.5 + shift, 0.5 + shift, 0.5 + shift, 0.5 - shift);
                    packed = saturate((packed - threshold) / changePerPixel + 0.5);
                }
                float3 composite = _BaseColor.rgb * packed.r;
                composite = lerp(composite, _SecondColor.rgb, packed.g * _SecondColor.a);
                return float4(composite, packed.a);
            }
            ENDCG
        }
    }
}
