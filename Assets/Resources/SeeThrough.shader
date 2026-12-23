// 벽 · 기둥 · 보스에 가려진 캐릭터 · 보스 · 공격 범위를 원래 모습으로 보이게 하는 준비. SeeThroughScreen(화면 패스)이 차례로 부릅니다.
// 색은 칠하지 않고, 어느 픽셀이 가려졌는지 스텐실에 표시한 뒤 그 자리의 깊이만 비웁니다. 그 위에 원래 재질로 다시 그리는 것은 SeeThroughScreen이 함.
// 스텐실: 8 = 가려진 캐릭터, 32 = 가리는 벽 · 보스가 보이는 자리, 64 = 벽에 가려진 보스 (16은 HoleMask)
Shader "Hidden/C/SeeThrough"
{
    HLSLINCLUDE
    #pragma target 3.5
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

    float4 _SeeThrough;   // x: 나타난 정도 (0~1), y: 이보다 얕게 가린 것은 무시 (m), z: 이 높이 아래는 땅속이라 뺌
    #include "SeeThroughCut.hlsl"
    #include "BossCut.hlsl"
    float _SeeThroughKind;    // 표시하는 벽의 종류 (_SceneryKind)

    struct Attributes { float4 positionOS : POSITION; };
    struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; };

    Varyings Plain(Attributes v)
    {
        Varyings o;
        o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
        o.positionCS = TransformWorldToHClip(o.positionWS);
        return o;
    }

    // 깊이만 카메라 쪽으로 당김: 발이 바닥에 살짝 묻힌 정도는 가린 것으로 치지 않음
    Varyings Pulled(Attributes v)
    {
        Varyings o = Plain(v);
        float3 toEye = GetCameraPositionWS() - o.positionWS;
        float far = max(length(toEye), 0.001);
        float4 near = TransformWorldToHClip(o.positionWS + toEye / far * min(_SeeThrough.y, far * 0.5));
        o.positionCS.z = near.z / max(near.w, 0.0001) * o.positionCS.w;
        return o;
    }

    // 서서히 나타나고 사라지게: 촘촘한 점무늬로 조금씩 채움
    void Dither(float2 pixel)
    {
        clip(_SeeThrough.x - frac(52.9829189 * frac(dot(floor(pixel), float2(0.06711056, 0.00583715)))) - 0.001);
    }

    // 잘라 내서 안 보이는 보스 몸은 뺌
    half4 Body(Varyings i) : SV_Target
    {
        BossCut(i.positionWS, i.positionCS.xy, -1);
        return 0;
    }

    // 비워서 안 보이는 자리는 뺌
    half4 Wall(Varyings i) : SV_Target
    {
        SeeThroughCut(i.positionWS, i.positionCS.xy, _SeeThroughKind);
        return 0;
    }

    half4 Hidden(Varyings i) : SV_Target
    {
        clip(i.positionWS.y - _SeeThrough.z);
        Dither(i.positionCS.xy);
        return 0;
    }

    half4 HiddenBody(Varyings i) : SV_Target
    {
        BossCut(i.positionWS, i.positionCS.xy, -1);
        return Hidden(i);
    }

    // 화면 전체를 덮는 가장 먼 삼각형
    float4 Far(uint id : SV_VertexID) : SV_POSITION
    {
        return float4(id == 1 ? 3 : -1, id == 2 ? 3 : -1, UNITY_RAW_FAR_CLIP_VALUE, 1);
    }

    half4 Nothing() : SV_Target { return 0; }
    ENDHLSL

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        ColorMask 0
        ZWrite Off
        Cull Off

        Pass // 0) 가리는 보스가 보이는 자리
        {
            Name "Occluder"
            ZTest LEqual
            Offset -1, -1
            Stencil { Ref 32 WriteMask 32 Comp Always Pass Replace }
            HLSLPROGRAM
            #pragma vertex Plain
            #pragma fragment Body
            ENDHLSL
        }

        Pass // 1) 그 벽 뒤에 있는 보스
        {
            Name "Hidden Boss"
            ZTest Greater
            Stencil { Ref 96 ReadMask 32 WriteMask 64 Comp Equal Pass Replace }
            HLSLPROGRAM
            #pragma vertex Pulled
            #pragma fragment HiddenBody
            ENDHLSL
        }

        Pass // 2) 무엇이든 그 뒤에 있는 캐릭터
        {
            Name "Hidden Character"
            ZTest Greater
            Stencil { Ref 8 WriteMask 8 Comp Always Pass Replace }
            HLSLPROGRAM
            #pragma vertex Pulled
            #pragma fragment Hidden
            ENDHLSL
        }

        Pass // 3) 보스 자리의 깊이를 비움
        {
            Name "Open Boss"
            ZTest Always
            ZWrite On
            Stencil { Ref 64 ReadMask 64 Comp Equal }
            HLSLPROGRAM
            #pragma vertex Far
            #pragma fragment Nothing
            ENDHLSL
        }

        Pass // 4) 캐릭터 자리의 깊이를 비움
        {
            Name "Open Character"
            ZTest Always
            ZWrite On
            Stencil { Ref 8 ReadMask 8 Comp Equal }
            HLSLPROGRAM
            #pragma vertex Far
            #pragma fragment Nothing
            ENDHLSL
        }

        Pass // 5) 비우고도 남은 벽 · 기둥이 보이는 자리
        {
            Name "Wall"
            ZTest LEqual
            Cull Back
            Offset -1, -1
            Stencil { Ref 32 WriteMask 32 Comp Always Pass Replace }
            HLSLPROGRAM
            #pragma vertex Plain
            #pragma fragment Wall
            ENDHLSL
        }

        Pass // 6) 신전 밖의 하늘: 아무것도 그려지지 않은 자리만 검게
        {
            Name "Sky"
            ZTest LEqual
            ColorMask RGB
            HLSLPROGRAM
            #pragma vertex Far
            #pragma fragment Nothing
            ENDHLSL
        }
    }
}
