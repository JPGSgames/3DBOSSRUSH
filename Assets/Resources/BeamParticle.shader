// 빔 파티클 (URP, 더하기 합성): 텍스처 없이 딱 끊긴 동그란 알맹이 + 은은한 빛 + 네 갈래 반짝임
Shader "C/BeamParticle"
{
    Properties
    {
        _Intensity ("Intensity", Float) = 2
        _Core ("Core Size", Range(0, 1)) = 0.3
        _Glow ("Glow", Range(0, 2)) = 0.6
        _Star ("Star", Range(0, 2)) = 1
        _StarSharp ("Star Sharpness", Float) = 30
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+20" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "BeamParticle"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Intensity;
                float _Core;
                float _Glow;
                float _Star;
                float _StarSharp;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.color = v.color;
                o.uv = v.uv;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 p = i.uv * 2.0 - 1.0;
                float d = length(p);
                float core = 1.0 - smoothstep(_Core - 0.04, _Core, d);
                float glow = pow(saturate(1.0 - d), 3.0) * _Glow;
                float star = saturate(1.0 - abs(p.x * p.y) * _StarSharp) * saturate(1.0 - d) * _Star;
                float a = saturate(core + glow + star);
                return half4(i.color.rgb * (a * i.color.a * _Intensity), 0);
            }
            ENDHLSL
        }
    }
}
