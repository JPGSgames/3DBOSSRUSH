// 보스를 처치한 순간의 실루엣 화면: 배경은 하양, C · 보스 · 공격 이펙트는 검정. KillSilhouetteScreen(화면 패스)이 차례로 부릅니다.
// 0) 보스 모양을 R에, 1) C 모양을 G에 표시하고, 3) 보스의 앞뒤 거리를 따로 적은 뒤, 2) 이것들과 따로 그려 둔 이펙트로 화면을 다시 칠합니다.
// 검은 것끼리 겹치는 곳(보스의 가시 · 마디 · 이펙트 · C)은 가는 흰 선으로 나눕니다.
Shader "Hidden/C/KillSilhouette"
{
    Properties
    {
        _MainTex ("Alpha Texture", 2D) = "white" {}
        _Cutoff ("Cutoff (<0: 안 자름)", Float) = -1
        _BossCull ("Boss Cull", Float) = 0
    }

    HLSLINCLUDE
    #pragma target 3.5
    #pragma editor_sync_compilation
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

    TEXTURE2D(_MainTex);
    SAMPLER(sampler_MainTex);
    float4x4 _KillVP;
    float4 _KillClip;   // x: 바닥 높이 (이 아래의 보스 몸은 땅속), y: 카메라에서 이 거리 안의 보스 몸은 안 그림 (m)
    float3 _KillEye;

    CBUFFER_START(UnityPerMaterial)
        float4 _MainTex_ST;
        float _Cutoff, _BossCull;
    CBUFFER_END

    struct ShapeIn { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
    struct Shape { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 positionWS : TEXCOORD1; };

    Shape ShapeVert(ShapeIn v)
    {
        Shape o;
        o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
        o.positionCS = mul(_KillVP, float4(o.positionWS, 1));
        o.uv = v.uv * _MainTex_ST.xy + _MainTex_ST.zw;
        return o;
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        ZTest Always ZWrite Off

        Pass
        {
            Name "Boss Shape"
            Cull [_BossCull]
            ColorMask R

            HLSLPROGRAM
            #pragma vertex ShapeVert
            #pragma fragment frag
            half4 frag(Shape i) : SV_Target
            {
                clip(min(i.positionWS.y - _KillClip.x, distance(i.positionWS, _KillEye) - _KillClip.y));
                return 1;
            }
            ENDHLSL
        }

        Pass
        {
            Name "C Shape"
            Cull Off
            ColorMask G

            HLSLPROGRAM
            #pragma vertex ShapeVert
            #pragma fragment frag
            half4 frag(Shape i) : SV_Target
            {
                if (_Cutoff >= 0.0) clip(SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).a - _Cutoff);
                return 1;
            }
            ENDHLSL
        }

        Pass
        {
            Name "Compose"
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            TEXTURE2D_X(_KillShapes);
            TEXTURE2D_X(_KillEffects);
            TEXTURE2D_X(_KillRelief);
            TEXTURE2D_X(_KillSniper);
            float4 _KillLook;   // x: 실루엣이 덮은 정도 (1 = 다 덮음), y: C 둘레 흰 틈의 폭 (화면 높이 = 1), z: 화면 가로세로비, w: 보스 윤곽선의 폭

            float Hash(float2 p)
            {
                float3 q = frac(p.xyx * float3(0.1031, 0.1030, 0.0973));
                q += dot(q, q.yzx + 33.33);
                return frac((q.x + q.y) * q.z);
            }

            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + 1), f.x), f.y);
            }

            // 신전 벽과 같은 비스듬한 마른 붓자국 (SniperPaint의 Brush와 같은 결)
            float Brush(float2 p)
            {
                float2 q = float2(p.x * 0.927 + p.y * 0.375, -p.x * 0.375 + p.y * 0.927);
                return Noise(q * float2(2.6, 5.2)) * 0.5 + Noise(q * float2(5.4, 45) + 31) * 0.3 + Noise(q * float2(10, 108) + 77) * 0.2;
            }

            float Relief(float2 uv) { return SAMPLE_TEXTURE2D_X_LOD(_KillRelief, sampler_LinearClamp, uv, 0).r; }

            // 보스 윤곽: 바로 옆이 훨씬 앞에 있는 곳 (몸 바깥, 가시와 마디의 뒤쪽). 거리의 역수는 평평한 면에서 고르게 변해 비스듬한 살에는 선이 생기지 않음
            float Contour(float2 uv, float width)
            {
                float2 reach = float2(width / _KillLook.z, width);
                float here = Relief(uv), edge = 0;
                [unroll] for (int i = 0; i < 8; i++)
                {
                    float s, c;
                    sincos(i * 0.39269908, s, c);
                    float a = Relief(uv + float2(c, s) * reach), b = Relief(uv - float2(c, s) * reach);
                    edge = max(edge, (a + b - 2 * here) / max(max(a, b), 1e-4));
                }
                return edge;
            }

            // 공격 이펙트가 먹으로 덮은 정도. 가장자리는 붓자국으로 끊김
            float Effects(float2 uv, float brush)
            {
                half4 fx = SAMPLE_TEXTURE2D_X_LOD(_KillEffects, sampler_LinearClamp, uv, 0);
                float ink = smoothstep(0.34, 0.52, max(fx.a, max(fx.r, max(fx.g, fx.b))) + (brush - 0.5) * 0.35);
                return max(ink, SAMPLE_TEXTURE2D_X_LOD(_KillSniper, sampler_LinearClamp, uv, 0).r);
            }

            half2 Shapes(float2 uv) { return SAMPLE_TEXTURE2D_X_LOD(_KillShapes, sampler_LinearClamp, uv, 0).rg; }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                half2 shape = Shapes(uv);

                // C가 보스 · 이펙트와 겹치면 한 덩어리로 보이므로, C 둘레를 가늘게 비움
                half gap = 0;
                [branch] if (shape.g < 1)
                {
                    float2 reach = float2(_KillLook.y / _KillLook.z, _KillLook.y);
                    for (int i = 0; i < 16; i++)
                    {
                        float s, c;
                        sincos(i * 0.39269908, s, c);
                        gap = max(gap, max(Shapes(uv + float2(c, s) * reach).g, Shapes(uv + float2(c, s) * reach * 0.5).g));
                    }
                }
                float brush = Brush(uv * float2(_KillLook.z, 1));
                // 많이 떨어진 곳(머리와 몸통, 몸과 이펙트)은 굵게, 얕은 곳(이빨 · 가시)은 가늘게. 살의 잔주름에는 긋지 않음
                float lines = max(smoothstep(0.05, 0.09, Contour(uv, _KillLook.w)), smoothstep(0.13, 0.19, Contour(uv, _KillLook.w * 1.6)));
                // 이펙트는 보스 뒤에 둠: 앞에 두면 같은 검정이라 보스 모양이 묻힘
                float black = max(shape.r, Effects(uv, brush)) * (1 - lines);
                half3 ink = 1 - max(black * (1 - gap), shape.g);

                // 사라질 때: 흰 바탕과 검은 모양이 붓자국으로 벗겨지며 원래 화면이 드러남
                float cover = smoothstep(0, 0.16, _KillLook.x * 1.02 + brush * 0.86 - 0.86);
                half3 scene = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv, 0).rgb;
                return half4(lerp(scene, ink, cover), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Boss Relief"
            Cull [_BossCull]
            ZTest LEqual ZWrite On

            HLSLPROGRAM
            #pragma vertex ShapeVert
            #pragma fragment frag
            float4 frag(Shape i) : SV_Target
            {
                clip(min(i.positionWS.y - _KillClip.x, distance(i.positionWS, _KillEye) - _KillClip.y));
                return 1 / max(i.positionCS.w, 0.01);   // 앞에 있을수록 큼, 0 = 보스 없음
            }
            ENDHLSL
        }
    }
}
