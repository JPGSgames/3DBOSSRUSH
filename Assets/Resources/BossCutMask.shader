// 카메라가 보스 몸에 붙었을 때, 시선마다 그 몸을 다 빠져나오는 거리를 작은 그림으로 그림 (BossCut.cs). 읽는 쪽은 BossCut.hlsl
Shader "Hidden/C/BossCutMask"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "BossCutMask"
            ZTest Always ZWrite Off Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float4 _BodyA[40], _BodyB[40];   // 보스 몸 마디: a.xyz ~ b.xyz, a.w 반지름, b.w 카메라에 붙은 마디면 1
            float4x4 _InvVP;
            float4 _Eye;                     // xyz: 카메라, w: 마디 수
            float4 _Skin;                    // x: 카메라가 겉면에 이만큼 붙으면 속으로 침 (m), y: 빠져나온 뒤에도 가시까지 이만큼 더 비움 (m)

            struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };

            V vert(float4 p : POSITION, float2 uv : TEXCOORD0)
            {
                V o;
                o.pos = float4(uv * 2 - 1, 0.5, 1);
            #if UNITY_UV_STARTS_AT_TOP
                o.pos.y = -o.pos.y;   // 늘 텍스처에 그리므로 뒤집어 둠
            #endif
                o.uv = uv;
                return o;
            }

            // 시선이 공을 지나는 구간 (못 만나면 x > y)
            float2 Sphere(float3 w, float3 dir, float r)
            {
                float b = dot(w, dir), h = b * b - dot(w, w) + r * r;
                if (h < 0) return float2(1, -1);
                h = sqrt(h);
                return float2(-b - h, -b + h);
            }

            // 시선이 캡슐을 지나는 구간: 두 끝의 공과 가운데 원기둥을 합친 것
            float2 Through(float3 eye, float3 dir, float3 a, float3 b, float r)
            {
                float2 s = Sphere(eye - a, dir, r), e = Sphere(eye - b, dir, r);
                float2 span = s.x > s.y ? e : e.x > e.y ? s : float2(min(s.x, e.x), max(s.y, e.y));
                float3 ab = b - a, w = eye - a;
                float len = length(ab);
                if (len < 1e-3) return span;
                ab /= len;
                float dz = dot(dir, ab), wz = dot(w, ab);
                float3 df = dir - ab * dz, wf = w - ab * wz;
                float A = dot(df, df), B = dot(df, wf), h = B * B - A * (dot(wf, wf) - r * r);
                if (h < 0 || A < 1e-6) return span;
                h = sqrt(h);
                float2 c = float2(-B - h, -B + h) / A;
                float2 cap = float2(-wz, len - wz) / (abs(dz) < 1e-5 ? 1e-5 : dz);
                c = float2(max(c.x, min(cap.x, cap.y)), min(c.y, max(cap.x, cap.y)));
                if (c.x > c.y) return span;
                return span.x > span.y ? c : float2(min(span.x, c.x), max(span.y, c.y));
            }

            float4 frag(V i) : SV_Target
            {
                float3 eye = _Eye.xyz;
                float4 p = mul(_InvVP, float4(i.uv * 2 - 1, 1, 1));
                float3 dir = normalize(p.xyz / p.w - eye);
                // 붙은 마디에서 시작해 몸속에서 곧장 이어지는 마디를 따라감. 밖으로 나왔다가 다시 만나는 몸은 남김.
                // 머리 쪽으로도 꼬리 쪽으로도 이어지게 앞에서 · 뒤에서 · 앞에서 세 번 훑음
                float leave = 0, cut = 0;
                int count = (int)_Eye.w;
                for (int again = 0; again < 3; again++)
                    for (int n = 0; n < count; n++)
                    {
                        int k = again == 1 ? count - 1 - n : n;
                        float3 a = _BodyA[k].xyz, b = _BodyB[k].xyz;
                        float2 skin = Through(eye, dir, a, b, _BodyA[k].w + _BodyB[k].w * _Skin.x);
                        if (skin.x > skin.y || skin.y <= 0 || skin.x > leave) continue;
                        leave = max(leave, skin.y);
                        cut = max(cut, Through(eye, dir, a, b, _BodyA[k].w + _Skin.y).y);
                    }
                return cut;
            }
            ENDHLSL
        }
    }
}
