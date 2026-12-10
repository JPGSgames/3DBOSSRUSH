// 임팩트 프레임에서 캐릭터를 한 가지 색 실루엣으로 그림 (URP). 화면을 덮는 임팩트 프레임(Transparent+5)보다 늦게, 빔(Transparent+10)보다 먼저 그려짐.
// 머리카락처럼 알파로 잘라 내는 부분은 원래 텍스처의 알파를 그대로 씀 (_Cutoff < 0 이면 자르지 않음)
Shader "C/FlatSilhouette"
{
    Properties
    {
        _Color ("Color", Color) = (0, 0, 0, 1)
        _MainTex ("Alpha Texture", 2D) = "white" {}
        _Cutoff ("Cutoff (<0: 안 자름)", Float) = -1
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+8" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "Silhouette"
            Tags { "LightMode" = "UniversalForward" }
            ZTest Always
            ZWrite Off
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float4 _MainTex_ST;
                float _Cutoff;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv * _MainTex_ST.xy + _MainTex_ST.zw;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                if (_Cutoff >= 0.0) clip(SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).a - _Cutoff);
                return half4(_Color.rgb, _Color.a); // 알파: 잔상으로 사라질 때
            }
            ENDHLSL
        }
    }
}
