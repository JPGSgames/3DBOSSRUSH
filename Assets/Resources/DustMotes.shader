// 떠다니는 먼지(와 아치 입구의 부드러운 빛 번짐). 둥근 점을 더해지는 빛으로 그립니다.
// 먼지는 카메라 앞의 상자 안에서 되풀이되며, 카메라와 캐릭터 사이(가까운 곳)에는 보이지 않습니다. 수치는 임시 값입니다.
// 정점: position = 상자 안 위치(0~1) 또는 고정 위치, uv = 모서리(-1~1), uv2 = (크기 m, 위상)
Shader "Stylized/DustMotes"
{
    Properties
    {
        [HDR] _Color ("Color", Color) = (1, 0.86, 0.62, 1)
        _Intensity ("Intensity", Range(0, 4)) = 0.8
        _Box ("Box size (m)", Vector) = (40, 9, 40, 0)
        _Floor ("Lowest height (m)", Float) = 0.2
        _Drift ("Drift (m/s)", Vector) = (0.12, 0.05, 0.08, 0)
        [Toggle] _Fixed ("Fixed position (glow)", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-19" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Blend One One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "GateDark.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Intensity, _Floor, _Fixed;
                float4 _Box, _Drift;
            CBUFFER_END

            struct Attributes { float4 pos : POSITION; float2 uv : TEXCOORD0; float2 shape : TEXCOORD1; };
            struct Varyings { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float2 extra : TEXCOORD1; }; // fade, eye depth

            Varyings vert(Attributes i)
            {
                Varyings o;
                float size = i.shape.x, phase = i.shape.y, fade = 1;
                float3 p;
                if (_Fixed > 0.5)
                {
                    p = TransformObjectToWorld(i.pos.xyz);
                }
                else
                {
                    float3 forward = -UNITY_MATRIX_V[2].xyz;
                    forward.y = 0;
                    float3 center = GetCameraPositionWS() + normalize(forward + float3(0, 0, 1e-4)) * _Box.x * 0.35;
                    float t = _Time.y;
                    float3 q = i.pos.xyz * _Box.xyz + _Drift.xyz * t * (0.5 + phase)
                               + 0.35 * float3(sin(t * 0.6 + phase * 40), sin(t * 0.45 + phase * 70), cos(t * 0.5 + phase * 55));
                    float3 origin = float3(center.x, _Floor + _Box.y * 0.5, center.z) - _Box.xyz * 0.5;
                    float3 local = q - origin;
                    local -= floor(local / _Box.xyz) * _Box.xyz;
                    p = origin + local;
                    // 상자 가장자리에서 갑자기 나타나지 않게
                    float3 edge = min(local, _Box.xyz - local) / 2.0;
                    fade = saturate(min(edge.x, min(edge.y, edge.z)));
                    float dist = distance(p, GetCameraPositionWS());
                    fade *= smoothstep(5, 9, dist);
                    fade *= 0.6 + 0.4 * sin(t * 1.3 + phase * 90); // 반짝임
                    fade *= GateLight(p.x); // 창살 문 뒤의 어둠 속에는 먼지도 없음
                }
                float3 right = UNITY_MATRIX_V[0].xyz, up = UNITY_MATRIX_V[1].xyz;
                p += (right * i.uv.x + up * i.uv.y) * size * 0.5;
                o.pos = TransformWorldToHClip(p);
                o.uv = i.uv;
                o.extra = float2(fade, -TransformWorldToView(p).z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float d = saturate(1 - dot(i.uv, i.uv));
                float a = d * d * i.extra.x * _Intensity;
                if (_Fixed > 0.5)
                {
                    // 빛 번짐: 벽에 잘려 딱 떨어지지 않게 부드럽게
                    float2 screen = i.pos.xy / _ScaledScreenParams.xy;
                    float scene = LinearEyeDepth(SampleSceneDepth(screen), _ZBufferParams);
                    a *= saturate((scene - i.extra.y + 3) / 3);
                }
                return half4(_Color.rgb * a, 1);
            }
            ENDHLSL
        }
    }
}
