// 애니메이션풍 빔 (URP, 더하기 합성): 가운데 흰색 → 중간색 → 바깥색 3단으로 딱 끊기는 색,
// 빔을 따라 흘러가는 노이즈 줄무늬, 빔이 뻗어 나가는 정도(_Reveal). effect.blend의 구름 노이즈 · 꼬임을 셰이더로 흉내 냄
Shader "C/AnimeBeam"
{
    Properties
    {
        [HDR] _Color ("Outer Color", Color) = (2, 0.36, 0.9, 1)
        [HDR] _MidColor ("Mid Color", Color) = (2, 1.1, 1.6, 1)
        [HDR] _CoreColor ("Core Color", Color) = (2.5, 2.4, 2.45, 1)
        _Intensity ("Intensity", Float) = 1
        _Fade ("Fade", Range(0, 1)) = 1
        _MidEdge ("Mid Edge (정면일수록 1)", Range(0, 1)) = 0.45
        _CoreEdge ("Core Edge", Range(0, 1)) = 0.8
        _Wobble ("Band Wobble", Range(0, 1)) = 0.35
        _NoiseScale ("Noise Scale (around, along)", Vector) = (6, 3, 0, 0)
        _ScrollSpeed ("Scroll Speed", Float) = 2.5
        _StreakCut ("Streak Cut", Range(0, 1)) = 0.45
        _StreakAmount ("Streak Amount", Range(0, 1)) = 0.6
        _EndSoft ("End Softness", Range(0, 0.5)) = 0.08
        _Axis ("Axis (object space)", Vector) = (0, 0, 1, 0)
        _AxisLength ("Axis Length (object space)", Float) = 1
        _Reveal ("Reveal (0~1 along axis)", Float) = 10
        _BeamLength ("Beam Length (m, 스크립트가 넣음)", Float) = 0
        _Widen ("Widen per meter", Float) = 0
        _WidenMax ("Widen Max", Float) = 1
        _Silhouette ("Silhouette (임팩트 프레임: 한 색으로)", Float) = 0
        _SilColor ("Silhouette Color", Color) = (0, 0, 0, 1)
        [HideInInspector] _SrcBlend ("Src Blend", Float) = 1
        [HideInInspector] _DstBlend ("Dst Blend", Float) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+10" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "AnimeBeam"
            Tags { "LightMode" = "UniversalForward" }
            Blend [_SrcBlend] [_DstBlend]
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _MidColor;
                half4 _CoreColor;
                float _Intensity;
                float _Fade;
                float _MidEdge;
                float _CoreEdge;
                float _Wobble;
                float4 _NoiseScale;
                float _ScrollSpeed;
                float _StreakCut;
                float _StreakAmount;
                float _EndSoft;
                float4 _Axis;
                float _AxisLength;
                float _Reveal;
                float _BeamLength;
                float _Widen;
                float _WidenMax;
                float _Silhouette;
                half4 _SilColor;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionOS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 viewWS : TEXCOORD2;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                // 총구에서 멀어질수록 굵어짐: 축에서 떨어진 만큼(반지름)을 거리(m)에 따라 키움
                float3 axis = normalize(_Axis.xyz);
                float along = dot(v.positionOS.xyz, axis);
                float meters = saturate(along / max(1e-4, _AxisLength)) * _BeamLength;
                float widen = min(1.0 + _Widen * meters, max(1.0, _WidenMax));
                float3 positionOS = axis * along + (v.positionOS.xyz - axis * along) * widen;
                float3 positionWS = TransformObjectToWorld(positionOS);
                o.positionCS = TransformWorldToHClip(positionWS);
                o.positionOS = v.positionOS.xyz; // 줄무늬는 넓히기 전 자리 기준 (넓어져도 무늬가 같이 늘어남)
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.viewWS = GetWorldSpaceViewDir(positionWS);
                return o;
            }

            float Hash(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            // 둘레 방향(x)은 period마다 되풀이되어 이음매가 없음
            float ValueNoise(float2 p, float period)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float x0 = i.x - period * floor(i.x / period);
                float x1 = (i.x + 1.0) - period * floor((i.x + 1.0) / period);
                float a = Hash(float2(x0, i.y));
                float b = Hash(float2(x1, i.y));
                float c = Hash(float2(x0, i.y + 1.0));
                float d = Hash(float2(x1, i.y + 1.0));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 axis = normalize(_Axis.xyz);
                float t = dot(i.positionOS, axis) / max(1e-4, _AxisLength);
                clip(_Reveal - t);
                half endFade = _EndSoft > 0.0 ? 1.0 - smoothstep(1.0 - _EndSoft, 1.0, t) : 1.0;

                // 임팩트 프레임: 줄무늬 없이 모양 그대로 한 색 (스크립트가 덮어쓰기 합성으로 바꿈)
                if (_Silhouette > 0.5)
                {
                    clip(endFade * _Fade - 0.3);
                    return half4(_SilColor.rgb, 1.0);
                }

                // 축을 도는 각도 (0~1)
                float3 u = normalize(cross(axis, abs(axis.y) < 0.9 ? float3(0, 1, 0) : float3(1, 0, 0)));
                float3 w = cross(axis, u);
                float around = atan2(dot(i.positionOS, w), dot(i.positionOS, u)) * 0.15915494 + 0.5;

                float period = max(1.0, round(_NoiseScale.x));
                float2 p = float2(around * period, t * _NoiseScale.y - _Time.y * _ScrollSpeed);
                float n = ValueNoise(p, period) * 0.65 + ValueNoise(p * 2.0 + 17.0, period * 2.0) * 0.35;

                // 정면에 가까울수록(빔 가운데) 밝은 색: 3단으로 딱 끊음 (애니메이션 느낌)
                float facing = abs(dot(normalize(i.normalWS), normalize(i.viewWS)));
                float shade = facing + (n - 0.5) * _Wobble;
                half3 col = _Color.rgb;
                col = lerp(col, _MidColor.rgb, step(_MidEdge, shade));
                col = lerp(col, _CoreColor.rgb, step(_CoreEdge, shade));

                half streak = lerp(1.0, step(_StreakCut, n), _StreakAmount);
                half alpha = streak * endFade * _Fade;
                return half4(col * (_Intensity * alpha), 0);
            }
            ENDHLSL
        }
    }
}
