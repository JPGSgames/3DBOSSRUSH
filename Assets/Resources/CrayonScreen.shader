// 화면 전체에 얇게 덮는 종이 · 크레파스 결과 색 보정 (URP 풀스크린 패스, SceneryDriver가 켜고 끔).
// C · 보스의 셰이더는 건드리지 않고, 한 그림 안에 묶는 용도라 결은 아주 약하게 둡니다. 체력바 같은 UI(OnGUI)는 이 패스 뒤에 그려져 영향이 없습니다.
// 수치는 모두 눈으로 맞춘 임시 값입니다.
Shader "Hidden/Stylized/CrayonScreen"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "CrayonScreen"
            ZTest Always ZWrite Off Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "GateDark.hlsl"

            TEXTURE2D(_PaperTex);
            SAMPLER(sampler_PaperTex);

            // x: 종이 결 세기, y: 종이 결 크기 (텍스처 한 칸이 화면 몇 px, 1080p 기준)
            float4 _PaperParams;
            // x: 색 보정 세기, y: 따뜻한 톤 나누기, z: 채도 변화, w: 바랜 검정(먼지 낀 느낌)
            float4 _GradeA;
            // x: 따뜻한 테두리 어두움, y: 노을빛 번짐, z: 대비 변화
            float4 _GradeB;

            // 신전 밖의 하늘을 검게 칠하는 중 (SeeThroughView)
            float _DarkSky;

            half Luma(half3 c) { return dot(c, half3(0.299, 0.587, 0.114)); }

            // 창살 문 뒤의 어둠에는 아래의 바랜 검정 · 노을빛을 더하지 않음 (더하면 검정이 누렇게 뜸)
            half Lift(float2 uv)
            {
                float depth = SampleSceneDepth(uv);
                if (_DarkSky > 0 && depth == UNITY_RAW_FAR_CLIP_VALUE) return 0;
                if (_GateDark.z <= 0) return 1;
                float3 at = ComputeWorldSpacePosition(uv, depth, UNITY_MATRIX_I_VP);
                half lift = GateLight(at.x);
                // 문으로 들어오는 컷신: 문을 나왔어도 아직 어둠 속인 C에는 더하지 않음 (Toon.shader의 GateReveal과 같은 경계)
                if (_GateReveal.w > 0 && abs(at.z) < 1.4 && at.y - _GateRevealB.x < 2.3) lift *= smoothstep(-0.3, 0.5, GateOut(at));
                return lift;
            }

            half3 Grade(half3 c, float2 uv)
            {
                half lift = Lift(uv);
                half luma = Luma(c);
                half sat = 1 + _GradeA.z * (1 - abs(luma * 2 - 1) * 0.5);
                c = lerp(luma.xxx, c, sat);
                c = (c - 0.45) * (1 + _GradeB.z) + 0.45;
                // 깊은 그림자는 보랏빛 갈색, 중간 이상은 호박빛 (원래 보라색 벽이 장밋빛으로 뜨지 않게 따뜻한 쪽을 넓게)
                half l = saturate(Luma(c));
                half deep = 1 - smoothstep(0.0, 0.32, l);
                half warm = smoothstep(0.12, 0.62, l);
                c *= lerp(half3(1, 1, 1), half3(0.90, 0.84, 1.02), deep * _GradeA.y);
                c *= lerp(half3(1, 1, 1), half3(1.13, 0.96, 0.70), warm * _GradeA.y);
                // 바랜 검정: 먼지가 앉은 따뜻한 갈색으로 떠오름
                c = c * (1 - _GradeA.w) + half3(0.30, 0.19, 0.16) * _GradeA.w * lift;
                // 노을빛: 위쪽에서 번지는 따뜻한 빛 (어두운 곳에 더)
                half g = smoothstep(0.30, 1.0, uv.y);
                c += half3(1.0, 0.50, 0.20) * g * _GradeB.y * (0.25 + 0.75 * (1 - l)) * 0.20 * lift;
                // 테두리는 따뜻한 갈색으로 어두워짐
                float2 q = (uv - 0.5) * float2(1.15, 1.0);
                half v = smoothstep(0.38, 0.92, length(q));
                c *= lerp(half3(1, 1, 1), half3(0.72, 0.58, 0.52), v * v * _GradeB.x);
                return c;
            }

            // 종이 결: 밝기에 아주 옅은 요철만. 아주 어두운 선(외곽선 · 검은 옷)은 그대로 둬 읽기 쉽게
            half3 Paper(half3 c, float2 uv)
            {
                float strength = _PaperParams.x;
                float2 px = uv * _ScreenParams.xy * (1080.0 / _ScreenParams.y);
                half3 p = SAMPLE_TEXTURE2D(_PaperTex, sampler_PaperTex, px / (1024.0 * _PaperParams.y)).rgb;
                half luma = Luma(c);
                half guard = smoothstep(0.07, 0.28, luma);          // 검정에 가까울수록 결을 빼고
                half dark = guard * (1 - smoothstep(0.35, 0.75, luma)); // 어두운 중간 톤에서 가장 뚜렷
                c *= 1 + ((p.r - 0.5) * 0.05 + (p.g - 0.5) * 0.07) * strength * guard;
                // 칠이 빈 점: 어두운 중간 톤에 종이색이 비침
                half speck = 1 - smoothstep(0.05, 0.16, p.r);
                c = lerp(c, half3(1.0, 0.90, 0.74) * 0.8, speck * dark * strength * 0.10);
                // 아주 넓은 얼룩
                c *= 1 + (p.b - 0.5) * 0.05 * strength;
                return c;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 uv = i.texcoord;
                half3 src = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv).rgb;
                half3 c = src;
                if (_GradeA.x > 0) c = lerp(c, Grade(c, uv), _GradeA.x);
                if (_PaperParams.x > 0) c = Paper(c, uv);
                return half4(max(c, 0), 1);
            }
            ENDHLSL
        }
    }
}
