// 흩날리는 먼지 파티클 (URP, 알파 합성). 가장자리가 부드럽고 노이즈로 울퉁불퉁한 뭉게 모양을 그림. 색 · 알파는 파티클 색(정점 색)
Shader "C/SoftDust"
{
    Properties
    {
        _Softness ("Edge Softness", Range(0.05, 1)) = 0.6
        _NoiseScale ("Noise Scale", Float) = 3.5
        _NoiseAmount ("Noise Amount", Range(0, 1)) = 0.6
        _Opacity ("Opacity", Range(0, 1)) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "SoftDust"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Softness;
                float _NoiseScale;
                float _NoiseAmount;
                float _Opacity;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; float3 positionWS : TEXCOORD1; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.color = v.color;
                o.uv = v.uv;
                return o;
            }

            float Hash(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float Noise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), f.x), f.y);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 c = i.uv * 2.0 - 1.0;
                float d = length(c);
                // 파티클마다 다른 모양이 되게 세계 위치로 노이즈를 밀어 줌
                float2 shift = i.positionWS.xz * 0.37 + i.positionWS.y * 0.21;
                float n = Noise(i.uv * _NoiseScale + shift) * 0.6 + Noise(i.uv * _NoiseScale * 2.1 + shift * 1.7 + 5.3) * 0.4;
                float edge = 1.0 - smoothstep(1.0 - _Softness, 1.0, d + (n - 0.5) * _NoiseAmount);
                float a = edge * lerp(1.0, n * 1.4, _NoiseAmount * 0.6);
                return half4(i.color.rgb, saturate(a) * i.color.a * _Opacity);
            }
            ENDHLSL
        }
    }
}
