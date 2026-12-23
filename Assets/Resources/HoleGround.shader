// 지렁이 구멍 둘레의 바닥 (WormCrater): 바깥으로 뻗는 금과 흩어진 흙. 경고 원보다 먼저 그려 원을 가리지 않습니다.
// 바닥과 같은 해 · 그림자를 받습니다. 수치는 모두 눈으로 맞춘 임시 값입니다.
Shader "Hidden/HoleGround"
{
    Properties
    {
        _Crack ("금이 뻗은 거리 (구멍 반지름의 배수)", Float) = 0
        _Soil ("흙의 진하기", Range(0, 1)) = 0
        _Mouth ("이 안쪽은 뚫려 있어 그리지 않음 (배수)", Float) = 0
        _Fade ("사라진 정도", Range(0, 1)) = 0
        _SoilColor ("흙", Color) = (0.56, 0.46, 0.41, 1)
        _CrackColor ("금", Color) = (0.27, 0.20, 0.21, 1)
        _ShadeColor ("그림자색", Color) = (0.55, 0.52, 0.68, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-60" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Offset -2, -2
            Stencil { Ref 16 ReadMask 16 Comp NotEqual } // 옆 구멍의 뚫린 자리(HoleMask) 위에는 그리지 않음

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Crack, _Soil, _Mouth, _Fade;
                half4 _SoilColor, _CrackColor, _ShadeColor;
            CBUFFER_END

            struct Attributes { float3 at : POSITION; float3 uv : TEXCOORD0; }; // x: 중심에서의 거리(배수), y: 금은 옆자리 -1~1 · 흙은 각도, z: 0 흙 · 1 금
            struct Varyings { float4 positionCS : SV_POSITION; float3 uv : TEXCOORD0; float3 positionWS : TEXCOORD1; float fog : TEXCOORD2; };

            Varyings vert(Attributes i)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(i.at);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.uv = i.uv;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            float Hash(float2 p)
            {
                float3 q = frac(p.xyx * 0.1031);
                q += dot(q, q.yzx + 33.33);
                return frac((q.x + q.y) * q.z);
            }
            float Noise(float2 p)
            {
                float2 i = floor(p), f = p - i;
                f = f * f * (3 - 2 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), f.x), f.y);
            }

            // 흙덩이의 높낮이
            float Lump(float2 p) { return Noise(p * 0.9) * 0.45 + Noise(p * 2.3 + 5) * 0.33 + Noise(p * 6.1 + 11) * 0.22; }

            half4 frag(Varyings i) : SV_Target
            {
                clip(i.uv.x - _Mouth);
                float2 p = i.positionWS.xz;
                float fine = Noise(p * 5.5), alpha;
                half3 color;
                if (i.uv.z > 0.5)
                {
                    // 금: 띠의 가운데 3분의 1만 칠함. 한 픽셀보다 가늘어지면 끊긴 점선 대신 옅어짐
                    float core = 0.33 * (0.75 + 0.5 * fine), pixel = max(fwidth(i.uv.y), 0.04);
                    alpha = saturate((core - abs(i.uv.y)) / pixel + 0.5) * saturate(2 * core / pixel);
                    alpha *= smoothstep(0, 0.12, _Crack - i.uv.x) * 0.85 * (1 - smoothstep(0.4, 1, _Fade));
                    alpha *= lerp(1, smoothstep(1.12, 1.3, i.uv.x), _Soil); // 뚫린 뒤에는 흙이 덮은 안쪽에 금이 없음
                    color = _CrackColor.rgb;
                }
                else
                {
                    // 흙: 구멍 가까이는 덮고, 멀수록 바깥으로 쓸린 붓결과 알갱이로 흩어짐
                    float streak = Noise(float2(i.uv.y * 70, i.uv.x * 2.6)) * 0.6 + Noise(float2(i.uv.y * 190, i.uv.x * 5)) * 0.4;
                    streak = lerp(Noise(p * 3.1 + 17), streak, saturate((i.uv.x - 0.75) / 0.35)); // 메워진 가운데에는 결이 모이지 않게
                    float grain = Noise(p * 1.6) * 0.3 + fine * 0.3 + streak * 0.4;
                    float away = saturate((i.uv.x - 1.12) / 0.55);
                    float cover = (1 - away) * _Soil - _Fade * 1.25; // 사라질 때는 얼룩덜룩하게 걷힘
                    alpha = smoothstep(0.86 - cover, 1.16 - cover, grain) * lerp(0.85, 0.5, away) * (1 - _Fade * _Fade);
                    // 해 쪽으로 높낮이를 견주어 흙덩이가 도드라지게
                    float lump = Lump(p), rise = lump - Lump(p + normalize(_MainLightPosition.xz) * 0.28);
                    color = _SoilColor.rgb * (0.78 + 0.32 * lump + 0.12 * grain) * (1 + clamp(rise * 1.5, -0.3, 0.2));
                }
                clip(alpha - 0.004);
                // 조금 띄워 재야 바닥에 붙은 조각의 그림자가 점무늬로 떨리지 않음
                Light light = GetMainLight(TransformWorldToShadowCoord(i.positionWS + _MainLightPosition.xyz * 0.15));
                half lit = smoothstep(0.3, 0.7, light.shadowAttenuation);
                color *= lerp(_ShadeColor.rgb, half3(1, 1, 1), lit) * min(light.color, half3(1.1, 1.1, 1.1));
                return half4(MixFog(color, i.fog), alpha);
            }
            ENDHLSL
        }
    }
}
