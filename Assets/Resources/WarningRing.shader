// 지렁이가 튀어나올 자리의 바닥 경고 원 (WormBurrow). 테두리 원 + 가운데서 바깥으로 차오르는 면 + 깜빡임.
// _Fill이 1에 가까울수록 빨리 깜빡입니다. 수치는 임시 값입니다.
Shader "Stylized/WarningRing"
{
    Properties
    {
        _Color ("Color", Color) = (1, 0.25, 0.3, 0.85)
        _Fill ("Fill (0~1)", Range(0, 1)) = 0
        _Alpha ("Alpha", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-10" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            Offset -1, -1
            Stencil { Ref 16 ReadMask 16 Comp NotEqual } // 뚫린 구멍(HoleMask) 위에는 그리지 않음
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Fill, _Alpha;
            CBUFFER_END
            struct A { float4 pos : POSITION; float2 uv : TEXCOORD0; };
            struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            V vert(A i) { V o; o.pos = TransformObjectToHClip(i.pos.xyz); o.uv = i.uv * 2 - 1; return o; }
            half4 frag(V i) : SV_Target
            {
                float r = length(i.uv);
                float w = fwidth(r) * 1.5;
                float rim = smoothstep(0.86 - w, 0.86, r) * (1 - smoothstep(0.98 - w, 0.98, r));
                float inner = 1 - smoothstep(_Fill * 0.86 - w, _Fill * 0.86, r);
                // 차오르는 면의 가장자리는 진하게, 안쪽은 옅게
                float front = smoothstep(_Fill * 0.86 - 0.08, _Fill * 0.86, r) * inner;
                float blink = lerp(0.75, 1, 0.5 + 0.5 * sin(_Time.y * lerp(8, 30, _Fill)));
                float a = max(rim, inner * 0.28 + front * 0.5) * blink;
                // 바깥쪽에 은은한 빛
                a = max(a, (1 - smoothstep(0.98, 1, r)) * smoothstep(0.7, 0.98, r) * 0.25);
                return half4(lerp(_Color.rgb, 1, rim * 0.25), a * _Color.a * _Alpha);
            }
            ENDHLSL
        }
    }
}
