// 보스를 맞혀 마나를 얻을 때의 보라 붓자국 (시안 B "떠도는 불티"). 붓 불꽃(BrushHit)과 같은 마른 붓질입니다.
// ManaGainFx가 메시와 값을 넣습니다. 재질 두 벌이 이 셰이더를 씁니다: 월드의 불티(깊이를 봄)와 화면의 카드 · 막대 둘레(_Screen = 1, 화면에 바로 그려 카메라가 흔들려도 HUD에 붙어 있음).
// 크기 · 색은 모두 눈으로 맞춘 임시 값입니다.
Shader "Hidden/C/ManaPaint"
{
    Properties
    {
        _ZTest ("ZTest", Float) = 4
        _Screen ("Screen", Float) = 0
        // 어두운 끝 → 본색 → 밝은 색 → 가운데 (sRGB). 기본은 마나 막대의 보라, 하트 카드(HealPickup)는 분홍을 넣음
        _Ramp0 ("Ramp 0", Vector) = (.17, .09, .33, 1)
        _Ramp1 ("Ramp 1", Vector) = (.45, .27, .82, 1)
        _Ramp2 ("Ramp 2", Vector) = (.74, .56, 1, 1)
        _Ramp3 ("Ramp 3", Vector) = (.97, .93, 1, 1)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" }
        Pass
        {
            Name "ManaPaint"
            Blend One OneMinusSrcAlpha
            Cull Off ZWrite Off ZTest [_ZTest]

            HLSLPROGRAM
            #pragma target 3.5
            #pragma editor_sync_compilation
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            float _ZTest, _Screen;
            float4 _Ramp0, _Ramp1, _Ramp2, _Ramp3;

            // a = 폭(-1~1) · 길이(0 꼬리 ~ 1 머리) · 씨앗 · 길이/폭
            // c = 밝기 · 마른 정도 · 모양(1 = 불티, 0 = 붓줄) · 진하기
            struct In { float4 p : POSITION; float4 c : COLOR; float4 a : TEXCOORD0; };
            struct V { float4 p : SV_POSITION; float4 c : COLOR; float4 a : TEXCOORD0; };
            V vert(In i)
            {
                V o;
                o.p = TransformObjectToHClip(i.p.xyz);
                // 화면용은 정점이 이미 화면 가운데에서 잰 -1~1 자리
                if (_Screen > 0.5) o.p = float4(i.p.x, UNITY_MATRIX_P._m11 < 0 ? -i.p.y : i.p.y, 0.5, 1);
                o.c = i.c; o.a = i.a;
                return o;
            }

            float Hash(float3 p) { p = frac(p * float3(.1031, .1030, .0973)); p += dot(p, p.yxz + 33.33); return frac((p.x + p.y) * p.z); }
            float Noise(float3 p)
            {
                float3 i = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(lerp(Hash(i), Hash(i + float3(1, 0, 0)), f.x), lerp(Hash(i + float3(0, 1, 0)), Hash(i + float3(1, 1, 0)), f.x), f.y),
                            lerp(lerp(Hash(i + float3(0, 0, 1)), Hash(i + float3(1, 0, 1)), f.x), lerp(Hash(i + float3(0, 1, 1)), Hash(i + 1), f.x), f.y), f.z);
            }
            float3 Linear(float3 c) { return c * (c * (c * 0.305306011 + 0.682171111) + 0.012522878); }
            // 어두운 끝 → 본색 → 밝은 색 → 거의 흰색
            float3 Ramp(float v)
            {
                float3 a = Linear(_Ramp0.rgb), b = Linear(_Ramp1.rgb), c = Linear(_Ramp2.rgb), d = Linear(_Ramp3.rgb);
                return v < 0.34 ? lerp(a, b, v / 0.34) : v < 0.7 ? lerp(b, c, (v - 0.34) / 0.36) : lerp(c, d, (v - 0.7) / 0.3);
            }

            float4 frag(V i) : SV_Target
            {
                float x = i.a.x, y = saturate(i.a.y), seed = i.a.z, dry = i.c.g;
                bool fleck = i.c.b > 0.5;
                // 털은 길이를 따라 길게 이어지고 폭으로는 촘촘함
                float along = y * i.a.w;
                float hair = Noise(float3(x * 4.5 + seed, along * 0.10, seed)) * 0.50
                           + Noise(float3(x * 11 + seed, along * 0.22, seed + 7)) * 0.32
                           + Noise(float3(x * 2, along * 0.5, seed + 3)) * 0.18;
                float body = fleck ? sin(3.1416 * pow(y, 1.5)) : smoothstep(0, 0.45, y) * sqrt(saturate((1 - y) * 4.5));
                float v = (body * 0.98 - abs(x)) * 1.15 + (hair - 0.5) * (1.1 + dry * 1.2) - (fleck ? 0.06 : (1 - y) * 0.28) - dry * 0.5;
                float a = smoothstep(0, 0.22, v) * i.c.a;
                float heat = y * 0.62 + i.c.r * 0.45 - abs(x) * 0.34 + (hair - 0.5) * 0.75;
                float4 c = float4(Ramp(saturate(heat)) * a, a * 0.9);
                // 몸이나 바닥에 걸리는 곳이 칼로 자른 듯 끊기지 않게
                if (_Screen < 0.5) c *= saturate((LinearEyeDepth(SampleSceneDepth(i.p.xy / _ScaledScreenParams.xy), _ZBufferParams) - i.p.w) * 5);
                return c;
            }
            ENDHLSL
        }
    }
}
