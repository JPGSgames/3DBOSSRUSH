// 애니메이션 배경 같은 하늘 (스카이박스). 지평선은 옅은 살구 · 라벤더, 위로 갈수록 맑은 파랑.
// 구름은 잡음으로 만든 뭉게구름을 2단으로 칠해 경계가 또렷하고, 해 쪽은 따뜻하게 밝습니다. 수치는 임시 값입니다.
Shader "Stylized/AnimeSky"
{
    Properties
    {
        _Zenith ("Top", Color) = (0.27, 0.5, 0.92, 1)
        _Middle ("Middle", Color) = (0.55, 0.74, 0.98, 1)
        _Horizon ("Horizon", Color) = (0.98, 0.86, 0.84, 1)
        _Ground ("Below horizon", Color) = (0.62, 0.6, 0.72, 1)
        _CloudColor ("Cloud", Color) = (1, 0.99, 0.97, 1)
        _CloudShade ("Cloud shade", Color) = (0.72, 0.74, 0.9, 1)
        _CloudAmount ("Cloud amount", Range(0, 1)) = 0.48
        _CloudSpeed ("Cloud speed", Float) = 0.006
        _SunGlow ("Sun glow", Range(0, 1)) = 0.35
    }
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Zenith, _Middle, _Horizon, _Ground, _CloudColor, _CloudShade;
                float _CloudAmount, _CloudSpeed, _SunGlow;
            CBUFFER_END
            struct A { float4 pos : POSITION; };
            struct V { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; };
            V vert(A i) { V o; o.pos = TransformObjectToHClip(i.pos.xyz); o.dir = i.pos.xyz; return o; }

            float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + 1), f.x), f.y);
            }
            float Fbm(float2 p)
            {
                float v = 0, a = 0.5;
                for (int k = 0; k < 5; k++) { v += a * Noise(p); p = p * 2.03 + 17.1; a *= 0.5; }
                return v;
            }

            half4 frag(V i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float y = d.y;
                half3 sky = y > 0
                    ? lerp(lerp(_Horizon.rgb, _Middle.rgb, smoothstep(0, 0.25, y)), _Zenith.rgb, smoothstep(0.2, 0.85, y))
                    : lerp(_Horizon.rgb, _Ground.rgb, smoothstep(0, 0.15, -y));

                Light sun = GetMainLight();
                float toSun = saturate(dot(d, sun.direction));
                sky += half3(1, 0.85, 0.65) * pow(toSun, 8) * _SunGlow;

                if (y > 0.01)
                {
                    // 하늘을 평면에 펼쳐 구름을 그림 (지평선 쪽은 멀어서 납작하게)
                    float2 p = d.xz / (y + 0.12) * 1.6 + _Time.y * _CloudSpeed * float2(1, 0.4) * 60;
                    float n = Fbm(p);
                    float edge = 1 - _CloudAmount;
                    float cloud = smoothstep(edge, edge + 0.03, n);
                    // 구름 아래쪽(잡음이 옅은 쪽)은 그늘색: 2단 명암
                    float lit = smoothstep(edge + 0.07, edge + 0.1, Fbm(p + float2(0.12, 0.25)));
                    half3 c = lerp(_CloudShade.rgb, _CloudColor.rgb, lit);
                    c += half3(1, 0.9, 0.75) * pow(toSun, 4) * 0.25;
                    sky = lerp(sky, c, cloud * smoothstep(0.01, 0.12, y));
                }
                return half4(sky, 1);
            }
            ENDHLSL
        }
    }
}
