// 파란 홀로그램 (URP): 가장자리가 밝게 빛나고, 가로 줄무늬가 위로 흐르며, 가끔 깜빡임. 환영 분신(PhantomDecoy)에 씀
Shader "Test/HologramDecoy"
{
    Properties
    {
        [MainTexture] _BaseMap ("Texture", 2D) = "white" {}
        [HDR] _Color ("Hologram Color", Color) = (0.25, 0.8, 2.2, 1)
        [HDR] _RimColor ("Rim Color", Color) = (0.7, 1.6, 3.0, 1)
        _RimPower ("Rim Power", Range(0.5, 8)) = 2.2
        _Alpha ("Alpha", Range(0, 1)) = 0.7
        _ScanDensity ("Scanline Density (per m)", Float) = 38
        _ScanSpeed ("Scanline Speed", Float) = 1.6
        _ScanStrength ("Scanline Strength", Range(0, 1)) = 0.45
        _Flicker ("Flicker", Range(0, 1)) = 0.12
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "Hologram"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha One   // 더하기: 뒤가 비쳐 보이고 빛나 보임
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _Color;
                half4 _RimColor;
                half _RimPower;
                half _Alpha;
                half _ScanDensity;
                half _ScanSpeed;
                half _ScanStrength;
                half _Flicker;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 positionWS : TEXCOORD2;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float3 viewDir = normalize(GetWorldSpaceViewDir(input.positionWS));
                float rim = pow(1.0 - saturate(dot(normalize(input.normalWS), viewDir)), _RimPower);

                // 원래 무늬의 밝고 어두움만 남겨서 모습은 알아볼 수 있게 함
                half3 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb;
                half luma = dot(tex, half3(0.3, 0.59, 0.11));

                // 가로 줄무늬가 위로 흘러감
                float scan = 0.5 + 0.5 * sin(input.positionWS.y * _ScanDensity - _Time.y * _ScanSpeed * 6.2831);
                scan = lerp(1.0, scan, _ScanStrength);

                // 가끔 깜빡임
                float flick = 1.0 - _Flicker * step(0.93, frac(sin(floor(_Time.y * 18.0) * 12.9898) * 43758.5453));

                half3 color = _Color.rgb * (0.45 + 0.55 * luma) + _RimColor.rgb * rim;
                color *= scan * flick;
                half alpha = saturate(0.35 + rim * 0.9) * _Alpha;
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
}
