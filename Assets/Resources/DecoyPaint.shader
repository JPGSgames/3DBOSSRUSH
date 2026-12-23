// 환영 분신의 몸 (PhantomDecoy): C의 그림을 세로로 쓸어 올린 마른 붓의 잔상. 발치에서부터 칠해지며 나타남. 붓결은 몸이 아니라 화면에서 본 자리에 붙어 있음
Shader "Hidden/C/DecoyPaint"
{
    Properties
    {
        [MainTexture] _BaseMap ("Texture", 2D) = "white" {}
        [HideInInspector] _Noise ("Noise", 2D) = "gray" {}
        _Foot ("발이 닿은 자리", Vector) = (0, 0, 0, 0)
        _Show ("칠해진 정도", Float) = -0.3
        _Age ("나이 (초)", Float) = 0
        _Alpha ("짙기", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" }
        HLSLINCLUDE
        #pragma target 3.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        Texture2D<float> _Noise;
        SamplerState sampler_linear_repeat;
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST, _Foot;
            float _Show, _Age, _Alpha;
        CBUFFER_END

        struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
        struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 normalWS : TEXCOORD1; float3 positionWS : TEXCOORD2; };

        Varyings vert(Attributes i)
        {
            Varyings o;
            o.positionWS = TransformObjectToWorld(i.positionOS.xyz);
            o.normalWS = TransformObjectToWorldNormal(i.normalOS);
            o.positionCS = TransformWorldToHClip(o.positionWS);
            o.uv = TRANSFORM_TEX(i.uv, _BaseMap);
            return o;
        }

        float Noise(float2 p)
        {
            float2 i = floor(p), f = p - i;
            f = f * f * (3 - 2 * f);
            return _Noise.SampleLevel(sampler_linear_repeat, (i + f + 0.5) / 256, 0);
        }
        float3 Ramp(float v)
        {
            float3 a = float3(0.011, 0.010, 0.036), b = float3(0.070, 0.090, 0.260), c = float3(0.330, 0.410, 0.660), d = float3(0.830, 0.850, 0.910);
            v = saturate(v);
            return v < 0.34 ? lerp(a, b, v / 0.34) : v < 0.68 ? lerp(b, c, (v - 0.34) / 0.34) : lerp(c, d, (v - 0.68) / 0.32);
        }

        float4 Body(Varyings i)
        {
            float3 from = i.positionWS - _Foot.xyz;
            float2 flat = float2(dot(from, UNITY_MATRIX_V[0].xyz), from.y);   // 카메라에서 본 옆자리, 발에서 잰 높이
            float3 view = normalize(GetWorldSpaceViewDir(i.positionWS)), normal = normalize(i.normalWS);
            float rim = 1 - saturate(dot(normal, view)), luma = pow(dot(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb, float3(0.3, 0.59, 0.11)), 0.45);
            float light = dot(normal, normalize(float3(0.4, 0.8, -0.3))) * 0.5 + 0.5;

            float2 s = float2(flat.x + flat.y * 0.18, flat.y * 0.22 - _Age * 0.10);
            float hair = Noise(float2(s.x * 34, s.y * 5)) * 0.34 + Noise(float2(s.x * 80, s.y * 9 + 5)) * 0.28 + Noise(float2(s.x * 150, s.y * 14 + 2)) * 0.16 + Noise(float2(s.x * 8, s.y * 4 + 9)) * 0.22;
            float shown = _Show * 2.3 - flat.y + (hair - 0.5) * 0.7 + (Noise(flat * 3.1) - 0.5) * 0.5;   // 0보다 작으면 아직 칠해지지 않은 곳
            float fresh = smoothstep(0.35, 0, shown);
            float paint = smoothstep(0.16, 0.48, hair + 0.20 - rim * 0.20 + 0.10 * light - fresh * 0.35);
            float v = 0.09 + luma * 0.36 + light * 0.28 + (hair - 0.5) * 0.70 + pow(rim, 2.2) * 0.38 + fresh * 0.4;
            return float4(Ramp(v), paint * smoothstep(0, 0.12, shown) * 0.94);
        }
        ENDHLSL

        Pass // 몸의 앞면만 남게 깊이부터
        {
            Name "Depth"
            Tags { "LightMode"="SRPDefaultUnlit" }
            ColorMask 0 ZWrite On Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 frag(Varyings i) : SV_Target { clip(Body(i).a * _Alpha - 0.15); return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "Body"
            Tags { "LightMode"="UniversalForward" }
            Blend One OneMinusSrcAlpha ZWrite Off ZTest LEqual Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 frag(Varyings i) : SV_Target { float4 c = Body(i); c.a *= _Alpha; return float4(c.rgb * c.a, c.a); }
            ENDHLSL
        }
    }
}
