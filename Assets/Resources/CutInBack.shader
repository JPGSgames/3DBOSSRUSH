// Q 스킬 컷인의 화면 (URP): 맵 대신 깔리는 바탕 또는 화면을 덮는 검은 컷.
// 바탕: 그러데이션 + 망점(하프톤) + 집중선 + 한 점에서 뻗는 들쭉날쭉한 잉크 줄기. _Black을 올리면 검은 바탕.
// 메시(-0.5~0.5 사각형)를 화면 전체에 깔고 깊이는 보지 않습니다. 언제 그려질지는 머티리얼의 renderQueue로 정합니다
// (바탕: 맨 먼저, 검은 컷: 맨 나중). 바탕으로 쓸 때는 카메라가 하늘을 그리지 않게 단색으로 지워야 합니다.
Shader "Stylized/CutInBack"
{
    Properties
    {
        _Inner ("Center Color", Color) = (1, 0.78, 0.93, 1)
        _Outer ("Edge Color", Color) = (0.3, 0.09, 0.46, 1)
        _Center ("Center (viewport)", Vector) = (0.5, 0.5, 0, 0)
        _Black ("Black", Range(0, 1)) = 0

        _DotColor ("Halftone Color", Color) = (0.5, 0.05, 0.25, 0.4)
        _Dots ("Halftone Amount", Range(0, 1)) = 0
        _DotScale ("Halftone Cells (per screen height)", Float) = 70

        _LineColor ("Line Color", Color) = (1, 1, 1, 0.85)
        _LineCount ("Line Count", Float) = 90
        _LineAmount ("Line Amount", Range(0, 1)) = 0
        _LineInner ("Line Inner Radius", Range(0, 1)) = 0.22

        _StreakColor ("Streak Color", Color) = (0.25, 0.1, 0.6, 1)
        _StreakFrom ("Streak Start (viewport)", Vector) = (0.3, 0.3, 0, 0)
        _StreakDir ("Streak Direction (screen, aspect corrected)", Vector) = (0.8, 0.6, 0, 0)
        _StreakLen ("Streak Length", Float) = 1
        _Streak ("Streak Grow", Range(0, 1)) = 0
        _StreakWidth ("Streak Width", Float) = 0.05

        _Seed ("Seed", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Background" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "CutInBack"
            Tags { "LightMode" = "UniversalForward" }
            ZTest Always
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Inner;
                half4 _Outer;
                float4 _Center;
                float _Black;
                half4 _DotColor;
                float _Dots;
                float _DotScale;
                half4 _LineColor;
                float _LineCount;
                float _LineAmount;
                float _LineInner;
                half4 _StreakColor;
                float4 _StreakFrom;
                float4 _StreakDir;
                float _StreakLen;
                float _Streak;
                float _StreakWidth;
                float _Seed;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = float4(v.positionOS.xy * 2.0, UNITY_NEAR_CLIP_VALUE, 1.0);
                return o;
            }

            // 장마다 바뀌는 무작위 (집중선 · 줄기 흔들림)
            float Hash(float x) { return frac(sin(x * 12.9898 + _Seed * 78.233) * 43758.5453); }
            // 늘 같은 무작위 (줄기 갈래의 각도 · 굵기)
            float Fixed(float x) { return frac(sin(x * 91.3458) * 47453.5453); }

            half4 frag(Varyings i) : SV_Target
            {
                float2 uv = GetNormalizedScreenSpaceUV(i.positionCS);
                float aspect = _ScreenParams.x / _ScreenParams.y;
                float2 d = uv - _Center.xy;
                d.x *= aspect;
                float r = length(d);

                // 바탕: 가운데 → 바깥 그러데이션 (두 단계로 끊어 셀 느낌)
                float t = saturate(r / 0.9);
                t = lerp(t, step(0.42, t), 0.35);
                half3 col = lerp(_Inner.rgb, _Outer.rgb, t);
                col = lerp(col, half3(0, 0, 0), _Black);

                // 망점: 바깥으로 갈수록 점이 커짐
                float2 cell = float2(uv.x * aspect, uv.y) * _DotScale;
                float2 f = frac(cell) - 0.5;
                float dotR = _Dots * (0.12 + 0.38 * saturate(r / 0.8));
                col = lerp(col, _DotColor.rgb, step(length(f), dotR) * _DotColor.a);

                // 집중선: 칸마다 굵기 · 시작 거리가 다르고, 바깥으로 갈수록 굵어짐
                float around = atan2(d.y, d.x) * 0.15915494 + 0.5;
                float slot = floor(around * _LineCount);
                float inSlot = frac(around * _LineCount);
                float pick = step(1.0 - _LineAmount, Hash(slot));
                float start = _LineInner * lerp(0.8, 1.9, Hash(slot + 17.0));
                float width = lerp(0.12, 0.5, Hash(slot + 31.0)) * saturate((r - start) / 0.35);
                float streak = pick * step(abs(inSlot - 0.5), width * 0.5) * step(start, r);
                col = lerp(col, _LineColor.rgb, streak * _LineColor.a);

                // 잉크 줄기: 한 점에서 여러 갈래로 뻗고, 갈래마다 구불구불 흔들리며 끝으로 갈수록 가늘어짐
                if (_Streak > 0.001)
                {
                    float2 sd = uv - _StreakFrom.xy;
                    sd.x *= aspect;
                    float2 dir = normalize(_StreakDir.xy);
                    float2 nrm = float2(-dir.y, dir.x);
                    float s = dot(sd, dir);
                    float n = dot(sd, nrm);
                    float len = max(1e-3, _StreakLen * _Streak);
                    float ink = 0;
                    [unroll] for (int k = 0; k < 6; k++)
                    {
                        float ang = (Fixed(k + 3.0) - 0.5) * 0.55;
                        float ca = cos(ang), sa = sin(ang);
                        float s2 = s * ca + n * sa;
                        float n2 = -s * sa + n * ca;
                        float reach = len * lerp(0.55, 1.0, Fixed(k + 5.0));
                        float wob = 0.022 * sin(s2 * 31.0 + Fixed(k + 7.0) * 6.28 + _Seed * 2.1)
                                  + 0.010 * sin(s2 * 87.0 + _Seed * 3.7 + k);
                        float w = _StreakWidth * lerp(0.3, 1.0, Fixed(k + 11.0)) * (0.35 + s2 * 1.1) * saturate(1.0 - s2 / reach);
                        ink = max(ink, step(abs(n2 - wob), w) * step(0.0, s2));
                    }
                    col = lerp(col, _StreakColor.rgb, ink * _StreakColor.a);
                }
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
}
