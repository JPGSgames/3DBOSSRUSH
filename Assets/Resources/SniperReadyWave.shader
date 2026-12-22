// 저격 준비 완료: 조준경 테두리에서 바깥으로 퍼져 나가는 하얀 음파 고리 (SniperSkill.OnGUI가 렌즈 바깥 검은 판 위에 그림)
// Resources에 두어 빌드에도 들어가게 함. 수치는 모두 임시 값
Shader "Hidden/C/SniperReadyWave"
{
    Properties { _MainTex ("Texture", 2D) = "white" {} }
    SubShader
    {
        Tags { "Queue" = "Overlay" "IgnoreProjector" = "True" "RenderType" = "Overlay" }
        Pass
        {
            ZTest Always ZWrite Off Cull Off
            Blend SrcAlpha OneMinusSrcAlpha

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma editor_sync_compilation
            #include "UnityCG.cginc"

            float4 _Wave;   // x: 준비된 뒤 지난 시간(초), y: 렌즈 반지름(화면 높이 비율), z: 화면 비율

            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            v2f vert(appdata_img v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.texcoord; return o; }

            float Hash(float3 p) { p = frac(p * float3(.1031, .1030, .0973)); p += dot(p, p.yxz + 33.33); return frac((p.x + p.y) * p.z); }
            float Noise(float3 p)
            {
                float3 i = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(lerp(Hash(i), Hash(i + float3(1, 0, 0)), f.x), lerp(Hash(i + float3(0, 1, 0)), Hash(i + float3(1, 1, 0)), f.x), f.y),
                            lerp(lerp(Hash(i + float3(0, 0, 1)), Hash(i + float3(1, 0, 1)), f.x), lerp(Hash(i + float3(0, 1, 1)), Hash(i + 1), f.x), f.y), f.z);
            }

            // 고리 하나. 앞날은 또렷하고 뒤로는 고리를 따라 길게 끌린 마른 붓결이 흐려짐
            float Ring(float r, float2 u, float delay, float width, float strength, float seed)
            {
                float a = (_Wave.x - delay) / 0.62;
                if (a <= 0 || a >= 1) return 0;
                float e = 1 - pow(1 - a, 2.1), w = width * lerp(0.6, 2.2, e);
                float front = lerp(_Wave.y, 1.16, e) + (Noise(float3(u * 5, seed)) - 0.5) * 0.012 * e;   // 손으로 그은 듯 살짝 일그러짐
                float back = (front - r) / w;   // 0: 앞날, 1: 꼬리 끝
                if (back < -0.2 || back > 1) return 0;
                float dry = Noise(float3(u * 6, r * 150 + seed)) * 0.55 + Noise(float3(u * 14, r * 330 + seed)) * 0.25 + Noise(float3(u * 2.2, seed + 5)) * 0.20;
                float edge = smoothstep(-0.10, 0.03, back);
                float line0 = edge * smoothstep(0.30, 0.12, back) * smoothstep(0.22, 0.42, dry + 0.28 * (1 - e));   // 앞날
                float tail = edge * (1 - back) * smoothstep(0.42, 0.60, dry + 0.22 * (1 - back)) * 0.62;               // 끌린 붓결
                return max(line0, tail) * strength * pow(1 - a, 1.1);
            }

            float4 frag(v2f i) : SV_Target
            {
                float2 p = float2((i.uv.x - 0.5) * _Wave.z, i.uv.y - 0.5);
                float r = length(p);
                float2 u = p / max(r, 1e-4);
                float v = Ring(r, u, 0, 0.055, 1.0, 3);
                v = max(v, Ring(r, u, 0.075, 0.026, 0.80, 11));   // 큰 고리 바로 뒤의 작은 고리
                v = max(v, Ring(r, u, 0.200, 0.030, 0.55, 23));   // 늦게 따라오는 여린 고리
                return float4(1.0, 0.965, 0.93, v * smoothstep(_Wave.y * 0.995, _Wave.y * 1.012, r));
            }
            ENDCG
        }
    }
}
