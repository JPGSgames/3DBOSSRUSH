// 아치 입구의 빛줄기: 축을 따라 늘어난 띠가 카메라 쪽을 보고, 더해지는 빛(additive)으로 그립니다.
// 벽 · 바닥에 닿는 곳, 카메라 가까이, 축 방향으로 들여다볼 때는 옅어집니다. 수치는 임시 값입니다.
// 정점: position = 축 위의 점, normal = 축 방향, uv = (가로 -1~1, 축 따라 0~1), uv2 = (폭, 무늬 위치)
Shader "Stylized/LightShaft"
{
    Properties
    {
        [HDR] _Color ("Color", Color) = (1, 0.82, 0.58, 1)
        _Intensity ("Intensity", Range(0, 3)) = 0.35
    }
    SubShader
    {
        // 보스 예고 원(Transparent-10)보다 먼저 그려 예고가 위에 남게 합니다
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-20" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Blend One One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Intensity;
            CBUFFER_END

            struct Attributes { float4 pos : POSITION; float3 axis : NORMAL; float2 uv : TEXCOORD0; float2 shape : TEXCOORD1; };
            struct Varyings
            {
                float4 pos : SV_POSITION;
                float3 ws : TEXCOORD0;
                float3 axis : TEXCOORD1;
                float2 uv : TEXCOORD2;
                float2 extra : TEXCOORD3; // phase, fog
            };

            Varyings vert(Attributes i)
            {
                Varyings o;
                float3 p = TransformObjectToWorld(i.pos.xyz);
                float3 axis = normalize(TransformObjectToWorldDir(i.axis));
                float3 side = normalize(cross(axis, GetCameraPositionWS() - p));
                // 아래로 갈수록 퍼짐
                p += side * i.uv.x * i.shape.x * 0.5 * lerp(0.55, 1.25, i.uv.y);
                o.ws = p;
                o.axis = axis;
                o.pos = TransformWorldToHClip(p);
                o.uv = i.uv;
                o.extra = float2(i.shape.y, ComputeFogFactor(o.pos.z));
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float x = i.uv.x, y = i.uv.y, t = _Time.y, ph = i.extra.x;
                float body = saturate(1 - x * x);
                body *= body;
                float ends = smoothstep(0.0, 0.18, y) * (1 - smoothstep(0.68, 1.0, y));
                // 천천히 일렁이는 가느다란 결
                float streak = 0.72 + 0.18 * sin(x * 9 + ph * 7 + t * 0.23) + 0.10 * sin(x * 23 - ph * 3 - t * 0.37);
                float3 view = GetCameraPositionWS() - i.ws;
                float dist = length(view);
                float along = 1 - 0.75 * smoothstep(0.9, 1.0, abs(dot(view / dist, i.axis)));
                float near = smoothstep(3, 12, dist);
                float2 screen = i.pos.xy / _ScaledScreenParams.xy;
                float scene = LinearEyeDepth(SampleSceneDepth(screen), _ZBufferParams);
                float soft = saturate((scene - -TransformWorldToView(i.ws).z) / 2.5);
                float a = body * ends * streak * along * near * soft * _Intensity;
                // 먼 안개 속에서는 빛도 옅어짐
                a *= lerp(0.5, 1, ComputeFogIntensity(i.extra.y));
                return half4(_Color.rgb * a, 1);
            }
            ENDHLSL
        }
    }
}
