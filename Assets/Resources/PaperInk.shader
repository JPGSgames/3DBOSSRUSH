// 종이를 오려 붙인 듯한 단색 도형 UI (PaperCanvas가 씀).
// 색은 sRGB 값 그대로 다루고, 그림은 알파를 미리 곱한(premultiplied) 투명한 판에 쌓음.
Shader "Hidden/PaperInk"
{
    Properties { _MainTex ("Texture", 2D) = "white" {} }

    CGINCLUDE
    #include "UnityCG.cginc"
    sampler2D _MainTex;

    struct v2f
    {
        float4 pos : SV_POSITION;
        float4 color : COLOR;
        float2 uv : TEXCOORD0;
    };

    v2f vert(appdata_full v)
    {
        v2f o;
        o.pos = UnityObjectToClipPos(v.vertex);
        o.color = v.color;
        o.uv = v.texcoord.xy;
        return o;
    }
    ENDCG

    SubShader
    {
        Tags { "Queue" = "Overlay" "RenderType" = "Transparent" }
        Cull Off
        ZWrite Off
        ZTest Always

        // 0: 단색 도형
        Pass
        {
            Blend One OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 frag(v2f i) : SV_Target { return float4(i.color.rgb * i.color.a, i.color.a); }
            ENDCG
        }

        // 1: 구멍 뚫기 (뒤의 게임 화면이 보임)
        Pass
        {
            Blend Zero OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 frag(v2f i) : SV_Target { return float4(0, 0, 0, i.color.a); }
            ENDCG
        }

        // 2: 글자 (글꼴 텍스처의 알파만 씀)
        Pass
        {
            Blend One OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 frag(v2f i) : SV_Target
            {
                float a = i.color.a * tex2D(_MainTex, i.uv).a;
                return float4(i.color.rgb * a, a);
            }
            ENDCG
        }

        // 3: 완성된 판을 화면에 얹기
        Pass
        {
            Blend One OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 frag(v2f i) : SV_Target { return tex2D(_MainTex, i.uv); }
            ENDCG
        }

        // 4: 그림 (리볼버 그림 · 찍어 둔 게임 화면). 흑백으로 바래기 · 대비 · 알파 무시를 고를 수 있음
        Pass
        {
            Blend One OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float _Gray, _Contrast, _Opaque;
            float4 frag(v2f i) : SV_Target
            {
                float4 c = tex2D(_MainTex, i.uv);
                float l = dot(c.rgb, float3(0.299, 0.587, 0.114));
                c.rgb = lerp(c.rgb, l.xxx, _Gray);
                c.rgb = saturate((c.rgb - 0.5) * _Contrast + 0.5) * i.color.rgb;
                float a = lerp(c.a, 1.0, _Opaque) * i.color.a;
                return float4(c.rgb * a, a);
            }
            ENDCG
        }
    }
}
