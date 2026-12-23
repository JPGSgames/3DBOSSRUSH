// 맵과 보스를 캐릭터 C(Test/Toon)와 같은 그림체로 맞추는 셰이더 (URP).
// - 명암: C와 같은 2단 명암 + 보랏빛 그림자색. 받는 그림자도 검게 죽지 않고 같은 그림자색이 됩니다.
// - 텍스처: 실사 텍스처의 자잘한 얼룩은 지우고(밉맵을 흐리게 읽음) 줄눈 같은 굵은 선만 남겨 그림처럼 보이게 합니다.
// - 높이 그라데이션: 벽 아래는 밝고 위로 갈수록 어두워지는 배경 그림 느낌.
// - 보스용: 테두리 빛(rim), 딱 떨어지는 반사광(spec, 눈의 하이라이트), 발광, 외곽선.
// 수치는 모두 눈으로 맞춘 임시 값입니다.
Shader "Stylized/AnimeSurface"
{
    Properties
    {
        [MainTexture] _BaseMap ("Texture (회색 무늬)", 2D) = "white" {}
        [MainColor] _BaseColor ("Color", Color) = (1, 1, 1, 1)
        _TexBlur ("Texture blur (mip bias)", Range(0, 8)) = 3
        _ToneVar ("Keep tile-to-tile brightness", Range(0, 1)) = 0.6
        _TexHue ("Keep texture color (0 = brightness only)", Range(0, 1)) = 0
        _LineRatio ("Line: darker than this share of the blurred texture", Range(0, 1)) = 0
        _LineColor ("Line color (multiplier)", Color) = (0.45, 0.42, 0.5, 1)

        _ShadeColor ("Shade Color", Color) = (0.55, 0.52, 0.68, 1)
        _ShadeThreshold ("Shade Threshold", Range(0, 1)) = 0.5
        _ShadeSoftness ("Shade Softness", Range(0.001, 0.5)) = 0.04
        _Ambient ("Sky light share", Range(0, 1)) = 0.15

        _GradBottom ("Gradient bottom height (m, world)", Float) = 0
        _GradTop ("Gradient top height (m, world)", Float) = 10
        _GradLow ("Gradient bottom color", Color) = (1, 1, 1, 1)
        _GradHigh ("Gradient top color", Color) = (1, 1, 1, 1)

        _RimColor ("Rim Color", Color) = (0, 0, 0, 1)
        _RimPower ("Rim Width", Range(0.01, 1)) = 0.3
        _SpecColor ("Highlight Color", Color) = (0, 0, 0, 1)
        _SpecSize ("Highlight Size", Range(0, 1)) = 0.1
        _SpecFromView ("Highlight from camera (catchlight)", Range(0, 1)) = 0
        [HDR] _EmissionColor ("Emission", Color) = (0, 0, 0, 1)
        // 빔을 쏘는 동안 BeamSkill이 보스에게만 켬: 카메라에서 이 거리(m) 안은 성기게 비쳐 보임. 0이면 끔
        [HideInInspector] _NearClip ("Near see-through distance", Float) = 0

        _OutlineColor ("Outline Color", Color) = (0.08, 0.06, 0.1, 1)
        _OutlineWidth ("Outline Width (m)", Range(0, 0.2)) = 0
        // 화면에서의 외곽선 두께 범위 (1080p 기준 픽셀, 임시 값). 두께가 0이면 적용하지 않음
        _OutlineMinPx ("Outline Min (px at 1080p)", Range(0, 4)) = 1
        _OutlineMaxPx ("Outline Max (px at 1080p)", Range(0, 12)) = 5
        [Toggle] _OutlineSmooth ("Outline uses smoothed normals", Float) = 1

        // 신전 풍경 전용 (SceneryCommon.hlsl). 꺼진 머티리얼(보스 등)은 위의 모습 그대로
        [Toggle(_SCENERY)] _Scenery ("Painted scenery stone", Float) = 0
        [Enum(Floor,0,Wall,1,Pillar,2,Plain,3)] _SceneryKind ("Scenery mapping", Float) = 3
        [NoScaleOffset] _SceneryTex ("Stone", 2D) = "gray" {}
        [NoScaleOffset][Normal] _SceneryNormal ("Stone normal", 2D) = "bump" {}
        _SceneryTile ("Stone tile (m)", Float) = 10
        _SceneryContrast ("Stone contrast", Range(0, 1.5)) = 1
        _SceneryRelief ("Normal strength", Range(0, 2)) = 0.6
        _SceneryBrush ("Brush marks", Range(0, 1.5)) = 1
        [NoScaleOffset] _BrushTex ("Brush mask", 2D) = "gray" {}
        [NoScaleOffset] _BandTex ("Frieze band", 2D) = "gray" {}
        [NoScaleOffset][Normal] _BandNormal ("Frieze normal", 2D) = "bump" {}
        _SceneryBandY ("Frieze center height (m)", Float) = 0
        _SceneryBandHeight ("Frieze height (m), 0 = none", Float) = 0
        [NoScaleOffset] _CrayonTex ("Crayon grain (R tooth, G/B strokes, A fibres)", 2D) = "gray" {}
        _CrayonTile ("Crayon grain tile (m)", Float) = 3
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            float _TexBlur, _ToneVar, _LineRatio, _TexHue;
            half4 _LineColor;
            half4 _ShadeColor;
            float _ShadeThreshold, _ShadeSoftness, _Ambient;
            float _GradBottom, _GradTop;
            half4 _GradLow, _GradHigh;
            half4 _RimColor;
            float _RimPower;
            half4 _SpecColor;
            float _SpecSize, _SpecFromView;
            half4 _EmissionColor;
            half4 _OutlineColor;
            float _OutlineWidth;
            float _OutlineMinPx, _OutlineMaxPx, _OutlineSmooth;
            float _SceneryKind, _SceneryTile, _SceneryContrast, _SceneryRelief, _SceneryBrush;
            float _SceneryBandY, _SceneryBandHeight;
            float _CrayonTile;
            float _NearClip;
            // URP Lit의 그림자 · 깊이 패스가 읽는 값
            float _Cutoff;
        CBUFFER_END
        // 저격총 섬광(SniperSkill)이 잠깐 비추는 빛. 머티리얼 값이 아닌 전역 값이라 쓰지 않을 때는 0
        float4 _SceneFlash;      // rgb: 세기
        float4 _SceneFlashPos;   // xyz: 총구, w: 닿는 거리 (m)

        // 카메라에 가까운 면은 점무늬로 30%만 남기고(아주 가까우면 모두 지움) 뒤가 보이게 함
        void NearSeeThrough(float3 positionWS, float2 pixel)
        {
            if (_NearClip <= 0) return;
            float d = distance(positionWS, _WorldSpaceCameraPos);
            float keep = lerp(0.3, 1.0, saturate((d - _NearClip) * 0.5)) * saturate((d - 1.0) / 1.5);
            float dither = frac(52.9829189 * frac(dot(floor(pixel), float2(0.06711056, 0.00583715))));
            clip(keep - dither - 0.001);
        }

        #include "SeeThroughCut.hlsl"
        #include "BossCut.hlsl"
        // 풍경은 벽 · 기둥만 (바닥은 비우지 않음), 보스는 카메라에 붙은 몸만
        void ScenerySeeThrough(float3 positionWS, float2 pixel)
        {
        #if defined(_SCENERY)
            SeeThroughCut(positionWS, pixel, _SceneryKind);
        #else
            BossCut(positionWS, pixel, _SceneryKind);
        #endif
        }
        ENDHLSL

        Pass
        {
            Name "AnimeForward"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #pragma shader_feature_local_fragment _SCENERY
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #if defined(_SCENERY)
            #include "SceneryCommon.hlsl"
            #include "GateDark.hlsl"
            #endif

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                float fog : TEXCOORD3;
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half Luma(half3 c) { return dot(c, half3(0.299, 0.587, 0.114)); }

            half4 frag(Varyings input, bool front : SV_IsFrontFace) : SV_Target
            {
                NearSeeThrough(input.positionWS, input.positionCS.xy);
                ScenerySeeThrough(input.positionWS, input.positionCS.xy);
                // 텍스처: 흐리게 읽은 밝기로 판마다의 밝기 차이만 남기고, 원래보다 확 어두운 곳은 줄눈 선으로
                half3 sharp = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb;
                half3 soft = SAMPLE_TEXTURE2D_BIAS(_BaseMap, sampler_BaseMap, input.uv, _TexBlur).rgb;
                // 텍스처 전체의 평균 밝기 (가장 작은 밉맵) 대비 밝기: 회색 텍스처라도 색은 _BaseColor 그대로
                half mean = max(0.01h, Luma(SAMPLE_TEXTURE2D_LOD(_BaseMap, sampler_BaseMap, input.uv, 12).rgb));
                half tone = lerp(1.0h, Luma(soft) / mean, _ToneVar);
                half seam = _LineRatio > 0 ? saturate((Luma(soft) * _LineRatio - Luma(sharp)) / max(0.02h, Luma(soft) * 0.12h)) : 0;
                half3 albedo = _BaseColor.rgb * tone * lerp(half3(1, 1, 1), soft / max(0.01h, Luma(soft)), _TexHue);
                albedo = lerp(albedo, albedo * _LineColor.rgb, seam);

                half brush = 0.5h, brushed = 0;
                float3 bumped = 0;
            #if defined(_SCENERY)
                bool painted = _SceneryMain.x < 0.5;
                Scenery stone = (Scenery)0;
                if (painted)
                {
                    float3 gn = normalize(front ? input.normalWS : -input.normalWS);
                    stone = SampleScenery(input.positionWS, gn);
                    albedo = _BaseColor.rgb * stone.tone;
                    // 크레파스: 색 흔들림 (획 모양으로 덧칠한 따뜻한 · 차가운 색, 바랜 곳)
                    albedo *= stone.tint;
                    albedo = lerp(albedo, lerp(albedo, Luma(albedo).xxx, 0.55) * 1.04, stone.faded * 0.6);
                    brush = stone.brush;
                    brushed = _SceneryBrush;
                    bumped = stone.normal - gn;
                }
            #endif

                float g = saturate((input.positionWS.y - _GradBottom) / max(0.01, _GradTop - _GradBottom));
                albedo *= lerp(_GradLow.rgb, _GradHigh.rgb, g);

                float3 n = normalize(front ? input.normalWS : -input.normalWS);
                float3 v = normalize(GetWorldSpaceViewDir(input.positionWS));
                Light light = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                // 풍경은 붓 자국만큼 명암 경계를 흔들어 손으로 칠한 가장자리처럼
                float stroke = (brush - 0.5) * brushed;
                float ndl = dot(n, light.direction) * 0.5 + 0.5 + stroke * 0.08;
                float lit = smoothstep(_ShadeThreshold - _ShadeSoftness, _ShadeThreshold + _ShadeSoftness, ndl)
                            * smoothstep(0.3, 0.7, light.shadowAttenuation + stroke * 0.6);

                half3 lightColor = min(light.color, half3(1.1, 1.1, 1.1));
                half3 shadeC = _ShadeColor.rgb * (1 + stroke * 0.55);
                half midMask = 0;
            #if defined(_SCENERY)
                // 중간 명암: 그림자 안에 한 단계 밝은 톤이 획 모양(빗금)으로 칠해짐. 명암 경계에 가까울수록 빽빽하고 멀수록 성김
                if (painted && _CrayonMain.y > 0)
                {
                    float w = _CrayonLook.z;
                    float dens = smoothstep(_ShadeThreshold - w * 2.2, _ShadeThreshold + 0.02, ndl);
                    // 날아온 그림자(해를 마주 보는데 가려진 곳)는 경계까지의 거리를 몰라 중간 밀도
                    float cast = saturate(ndl - _ShadeThreshold) * (1 - smoothstep(0.3, 0.7, light.shadowAttenuation));
                    dens = max(dens, cast * 0.25);
                    midMask = smoothstep(0.46, 0.56, stone.hatch + dens * 0.55 - 0.27) * (1 - lit) * _CrayonMain.y * stone.nearS;
                }
            #endif
                half3 midC = lerp(shadeC, half3(1, 1, 1), 0.4);
                half3 tint = lerp(lerp(shadeC, midC, saturate(midMask)), half3(1, 1, 1), lit) * lightColor;
                half3 sky = SampleSH(n);
                half3 color = albedo * lerp(tint, tint + sky, _Ambient);
            #if defined(_SCENERY)
                if (painted) color = CrayonWax(color, lit, stone);
            #endif

                // 테두리 빛: 그림자 쪽에서도 보이도록 조금은 남김
                float rim = smoothstep(1 - _RimPower, 1 - _RimPower + 0.08, 1 - saturate(dot(n, v)));
                color += _RimColor.rgb * rim * lerp(0.45, 1, lit);

                // 딱 떨어지는 하이라이트: 해 방향 또는 카메라 왼쪽 위에서 비추는 눈동자 하이라이트
                float3 catchDir = normalize(mul((float3x3)UNITY_MATRIX_I_V, float3(-0.22, 0.28, 1)));
                float3 specDir = normalize(lerp(light.direction, catchDir, _SpecFromView));
                float3 h = normalize(specDir + v);
                float spec = smoothstep(1 - _SpecSize * 0.2, 1 - _SpecSize * 0.2 + 0.004, dot(n, h));
                color += _SpecColor.rgb * spec * lerp(lit, 1, _SpecFromView);

                color += _EmissionColor.rgb;
            #if defined(_SCENERY)
                // 노말맵: 2단 명암의 경계는 건드리지 않고 홈 · 모서리의 밝기만 조금 (그림자 쪽은 위에서 오는 빛)
                float3 from = normalize(lerp(float3(light.direction.x, 1, light.direction.z), light.direction, lit));
                color *= clamp(1 + dot(bumped, from) * 0.8, 0.7, 1.25);
                color = SceneryCorners(color, input.positionCS, input.positionWS, n, _ShadeColor.rgb);
                color = SceneryEdges(color, input.positionCS, input.positionWS, n);
            #endif
                // 저격총 섬광: 총구 쪽을 향한 면일수록, 가까울수록 밝게 (해의 밝기 제한과 상관없이 더함)
                float3 toFlash = _SceneFlashPos.xyz - input.positionWS;
                float flashDist = length(toFlash);
                float flashReach = saturate(1 - flashDist / max(_SceneFlashPos.w, 0.01));
                float flashFacing = saturate(dot(n, toFlash / max(flashDist, 0.001)) * 0.6 + 0.4);
                color += albedo * _SceneFlash.rgb * (flashFacing * flashReach);
                color = MixFog(color, input.fog);
            #if defined(_SCENERY)
                // 안개 · 섬광까지 더한 뒤에 곱해야 문 뒤가 뿌옇게 뜨지 않고 완전히 검어짐
                color *= GateLight(input.positionWS.x);
            #endif
                return half4(color, 1);
            }
            ENDHLSL
        }

        // 뒤집힌 껍데기 외곽선 (두께 0이면 그리지 않음)
        Pass
        {
            Name "Outline"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Front

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog

            #include "OutlineCommon.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float3 smoothNormalTS : TEXCOORD3;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float fog : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                float3 normalOS = OutlineNormalOS(input.normalOS, input.tangentOS, input.smoothNormalTS, _OutlineSmooth);
                o.positionCS = _OutlineWidth > 0
                    ? OutlinePositionCS(input.positionOS.xyz, normalOS, _OutlineWidth, 1.0, _OutlineMinPx, _OutlineMaxPx)
                    : float4(0, 0, -2, 1);
                o.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings input) : SV_Target
            {
                NearSeeThrough(input.positionWS, input.positionCS.xy);
                BossCut(input.positionWS, input.positionCS.xy, _SceneryKind);
                return half4(MixFog(_OutlineColor.rgb, input.fog), 1);
            }
            ENDHLSL
        }

        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        // 깊이 · 법선: 비운 벽이 모서리 선과 구석 어둠으로 남지 않게 같은 자리를 비움
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex DepthVert
            #pragma fragment frag
            #pragma shader_feature_local_fragment _SCENERY
            #include "AnimeSurfaceDepth.hlsl"

            float frag(DepthVaryings input) : SV_Target
            {
                ScenerySeeThrough(input.positionWS, input.positionCS.xy);
                return input.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On

            HLSLPROGRAM
            #pragma vertex DepthVert
            #pragma fragment frag
            #pragma shader_feature_local_fragment _SCENERY
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #include "AnimeSurfaceDepth.hlsl"

            half4 frag(DepthVaryings input) : SV_Target
            {
                ScenerySeeThrough(input.positionWS, input.positionCS.xy);
                float3 n = normalize(input.normalWS);
            #if defined(_GBUFFER_NORMALS_OCT)
                return half4(PackFloat2To888(saturate(PackNormalOctQuadEncode(n) * 0.5 + 0.5)), 0);
            #else
                return half4(n, 0);
            #endif
            }
            ENDHLSL
        }
    }
}
