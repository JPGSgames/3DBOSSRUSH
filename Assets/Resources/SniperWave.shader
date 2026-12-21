// 저격총 소닉붐 고리를 따라 공기가 일렁이는 굴절 (SniperShotFx, URP).
// 고리 메시(uv.y 안쪽 0 → 바깥 1)의 띠 위에서, 불투명 물체가 그려진 화면(_CameraOpaqueTexture)을 고리 바깥쪽으로 밀었다 당겨 비틀어 그림.
// 가까운 고리일수록 크게 비틀고, 둘레를 따라 결이 끊겨 일렁여 보이게 함. _Color.a가 세기(사라질 때 0).
// 화면 텍스처가 꺼진 렌더 설정에서는 SniperShotFx가 이 효과를 쓰지 않음.
Shader "C/SniperWave"
{
    Properties
    {
        _Color ("Strength (a)", Color) = (1, 1, 1, 1)
        _Strength ("Bend (화면 비율)", Float) = 0.035
        _Seed ("Seed", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+10" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "SniperWave"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Strength;
                float _Seed;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 radial : TEXCOORD1;   // 고리 바깥쪽 방향 (화면)
                float depth : TEXCOORD2;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 ws = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(ws);
                float2 r = v.positionOS.xy;
                r = dot(r, r) > 1e-6 ? normalize(r) : float2(1, 0);
                float3 rv = TransformWorldToViewDir(TransformObjectToWorldDir(float3(r, 0)));
                o.radial = rv.xy;
                o.depth = -TransformWorldToView(ws).z;
                o.uv = v.uv;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 uv = GetNormalizedScreenSpaceUV(i.positionCS);
                float band = sin(PI * saturate(i.uv.y));                       // 띠 가운데가 가장 셈
                float grain = 0.65 + 0.35 * sin(i.uv.x * 6.2831853 * 9.0 + _Seed * 7.0 + i.uv.y * 5.0);
                float push = sin(i.uv.y * 6.2831853) * band * grain;          // 안쪽은 밀고 바깥은 당김 → 렌즈처럼 일렁임
                float2 dir = i.radial;
                float len = length(dir);
                dir = len > 1e-4 ? dir / len : float2(0, 0);
                dir.x *= _ScreenParams.y / _ScreenParams.x;                     // 화면 비율 맞춤
                float near = saturate(4.0 / max(i.depth, 1.0));
                float2 offset = dir * push * _Strength * near * _Color.a;
                half3 scene = SampleSceneColor(saturate(uv + offset));
                scene *= 1.0 + 0.12 * band * _Color.a;                         // 압축된 공기가 살짝 밝게
                return half4(scene, saturate(band * 1.6) * saturate(_Color.a * 3.0));
            }
            ENDHLSL
        }
    }
}
