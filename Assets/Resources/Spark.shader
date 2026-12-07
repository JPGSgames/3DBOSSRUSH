// 가장자리가 부드러운 가산 합성 빛 (빛 번짐, 스파크용)
Shader "Test/Spark"
{
    Properties
    {
        [HDR][MainColor] _BaseColor ("Color", Color) = (1, 1, 1, 1)
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+10" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Blend SrcAlpha One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.uv = input.uv;
                return o;
            }

            half4 frag(Varyings input) : SV_Target
            {
                // 가운데가 밝고 가장자리로 갈수록 사라지는 원 (늘이면 불꽃 줄기 모양)
                float falloff = saturate(1.0 - length(input.uv - 0.5) * 2.0);
                return half4(_BaseColor.rgb, _BaseColor.a * falloff * falloff);
            }
            ENDHLSL
        }
    }
}
