using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 메뉴: Tools > 3D Boss Rush > Apply Anime Style
/// 맵(Arena 머티리얼)과 지렁이 보스를 캐릭터 C와 같은 그림체(Stylized/AnimeSurface)로 바꾸고,
/// 해 방향 · 색, 안개, 화면 효과를 그 그림체에 맞춥니다. 몇 번을 다시 실행해도 같은 결과입니다.
/// 수치는 모두 눈으로 맞춘 임시 값입니다.
/// </summary>
public static class AnimeStyleSetup
{
    const string ShaderName = "Stylized/AnimeSurface";

    // 캐릭터 C(Test/Toon)의 그림자색과 같은 계열
    static readonly Color Shade = new(0.6f, 0.56f, 0.74f);
    // 맵 전용 그림자색: 따뜻한 맵에서 남색 기운을 줄인 보라 (보스는 위의 Shade 계열 그대로)
    static readonly Color MapShade = new(0.58f, 0.52f, 0.74f);

    [MenuItem("Tools/3D Boss Rush/Apply Anime Style")]
    public static void Apply() => Apply(true);

    /// <summary>씬은 건드리지 않고 머티리얼 · 렌더러만 (배치 모드용)</summary>
    public static void ApplyAssets() => Apply(false);

    static void Apply(bool scene)
    {
        var shader = Shader.Find(ShaderName);
        if (!shader)
        {
            Debug.LogError($"{ShaderName} 셰이더를 찾지 못했습니다.");
            return;
        }
        Map(shader);
        Worm(shader);
        Renderer();
        SceneryLookSetup.Apply(); // 맵에 손그림 돌 텍스처, PC의 SSAO
        var sky = Sky();
        AssetDatabase.SaveAssets();
        if (scene) Scene(sky);
        Debug.Log("Anime Style: 맵 · 보스 머티리얼, 조명, 화면 효과를 바꿨습니다.");
    }

    // ---------------- 맵 ----------------

    static void Map(Shader shader)
    {
        // 바닥: 금빛이 도는 살구색 돌판 (흰 망토가 묻히지 않게). 줄눈은 보랏빛 선
        Style("Assets/Arena/FloorTile.mat", shader, m =>
        {
            m.SetColor("_BaseColor", new Color(0.67f, 0.575f, 0.525f));
            m.SetColor("_ShadeColor", MapShade);
            m.SetFloat("_TexBlur", 4f);
            m.SetFloat("_ToneVar", 0.35f);
            m.SetFloat("_LineRatio", 0.8f);
            m.SetColor("_LineColor", new Color(0.52f, 0.44f, 0.56f));
            m.SetFloat("_ShadeThreshold", 0.42f);
        });
        // 벽: 금빛 상아색 돌. 아래는 밝고 위로 갈수록 보랏빛 그늘
        Style("Assets/Arena/WallStone.mat", shader, m =>
        {
            m.SetColor("_BaseColor", new Color(0.81f, 0.71f, 0.61f));
            m.SetColor("_ShadeColor", MapShade);
            m.SetFloat("_ToneVar", 0.4f);
            m.SetFloat("_LineRatio", 0.82f);
            m.SetColor("_LineColor", new Color(0.57f, 0.48f, 0.6f));
            Gradient(m, new Color(1.02f, 0.98f, 0.92f), new Color(0.58f, 0.53f, 0.76f));
        });
        // 기둥: 짙은 자주빛 돌 (벽과 구분되게)
        Style("Assets/Arena/Pillar.mat", shader, m =>
        {
            m.SetColor("_BaseColor", new Color(0.5f, 0.42f, 0.52f));
            m.SetColor("_ShadeColor", MapShade);
            Gradient(m, new Color(1.08f, 1.04f, 1f), new Color(0.64f, 0.58f, 0.79f));
        });
        // 테두리 · 바닥 장식: 더 짙은 자주빛
        Style("Assets/Arena/Trim.mat", shader, m =>
        {
            m.SetColor("_BaseColor", new Color(0.36f, 0.31f, 0.41f));
            m.SetColor("_ShadeColor", MapShade);
        });
        // 천장: 위쪽이라 어두운 보라
        Style("Assets/Arena/Ceiling.mat", shader, m =>
        {
            m.SetColor("_BaseColor", new Color(0.5f, 0.42f, 0.52f));
            m.SetColor("_ShadeColor", MapShade);
        });
    }

    static void Gradient(Material m, Color low, Color high)
    {
        m.SetFloat("_GradBottom", 0f);
        m.SetFloat("_GradTop", 11f);
        m.SetColor("_GradLow", low);
        m.SetColor("_GradHigh", high);
    }

    // ---------------- 보스 ----------------

    static void Worm(Shader shader)
    {
        const string Folder = "Assets/Characters/WormBoss/";
        var outline = new Color(0.16f, 0.05f, 0.1f);
        // 살: 장밋빛. 그림자는 붉은 보라(살 아래로 피가 비치는 느낌), 테두리 빛과 젖은 하이라이트
        void Flesh(Material m, Color color)
        {
            m.SetColor("_BaseColor", color);
            m.SetColor("_ShadeColor", new Color(0.62f, 0.42f, 0.62f));
            m.SetFloat("_ShadeThreshold", 0.55f);
            m.SetFloat("_ShadeSoftness", 0.05f);
            m.SetColor("_RimColor", new Color(0.42f, 0.2f, 0.34f));
            m.SetFloat("_RimPower", 0.28f);
            m.SetColor("_SpecColor", new Color(0.4f, 0.32f, 0.38f));
            m.SetFloat("_SpecSize", 0.18f);
            m.SetFloat("_OutlineWidth", 0.03f);
            m.SetColor("_OutlineColor", outline);
        }
        Style(Folder + "Worm_Flesh.mat", shader, m => Flesh(m, new Color(0.7f, 0.34f, 0.42f)));
        Style(Folder + "Worm_Head.mat", shader, m => Flesh(m, new Color(0.52f, 0.22f, 0.32f)));
        Style(Folder + "Worm_Tail.mat", shader, m => Flesh(m, new Color(0.52f, 0.22f, 0.32f)));
        // 가시 · 이빨: 상아색, 테두리 빛만 살짝
        Style(Folder + "Worm_Spike.mat", shader, m =>
        {
            m.SetColor("_BaseColor", new Color(0.96f, 0.9f, 0.8f));
            m.SetFloat("_ShadeThreshold", 0.55f);
            m.SetColor("_RimColor", new Color(0.18f, 0.14f, 0.12f));
            m.SetFloat("_OutlineWidth", 0.025f);
            m.SetColor("_OutlineColor", outline);
        });
        // 눈: 빛나는 호박색 + 카메라 쪽 하이라이트(애니메이션 눈의 반짝임). 눈동자도 같은 하이라이트를 받아 이어짐
        void Eye(Material m, Color color, Color glow)
        {
            m.SetColor("_BaseColor", color);
            m.SetColor("_ShadeColor", new Color(0.8f, 0.68f, 0.78f));
            m.SetFloat("_ShadeThreshold", 0.4f);
            m.SetFloat("_ShadeSoftness", 0.2f);
            m.SetColor("_EmissionColor", glow);
            m.SetColor("_SpecColor", Color.white);
            m.SetFloat("_SpecSize", 0.14f);
            m.SetFloat("_SpecFromView", 1f);
            m.SetFloat("_OutlineWidth", 0.02f);
            m.SetColor("_OutlineColor", outline);
        }
        Style(Folder + "Worm_Eye.mat", shader, m =>
        {
            Eye(m, new Color(1f, 0.78f, 0.28f), new Color(0.45f, 0.22f, 0.02f));
            m.SetColor("_RimColor", new Color(0.5f, 0.15f, 0.02f));
            m.SetFloat("_RimPower", 0.35f);
        });
        Style(Folder + "Worm_Pupil.mat", shader, m => Eye(m, new Color(0.05f, 0.01f, 0.03f), Color.black));
    }

    // 모든 값을 기본으로 되돌린 뒤 바꿀 것만 바꿈 (URP Lit에서 넘어온 _SpecColor 같은 값이 남지 않게)
    static void Style(string path, Shader shader, Action<Material> set)
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m)
        {
            Debug.LogWarning("Anime Style: 머티리얼이 없습니다: " + path);
            return;
        }
        Undo.RecordObject(m, "Apply Anime Style");
        var texture = m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : null;
        var scale = m.HasProperty("_BaseMap") ? m.GetTextureScale("_BaseMap") : Vector2.one;
        m.shader = shader;
        m.shaderKeywords = Array.Empty<string>();
        m.SetTexture("_BaseMap", texture);
        m.SetTextureScale("_BaseMap", scale);
        m.SetColor("_BaseColor", Color.white);
        m.SetFloat("_TexBlur", 3f);
        m.SetFloat("_ToneVar", 0.6f);
        m.SetFloat("_LineRatio", 0f);
        m.SetColor("_LineColor", new Color(0.45f, 0.42f, 0.5f));
        m.SetColor("_ShadeColor", Shade);
        m.SetFloat("_ShadeThreshold", 0.5f);
        m.SetFloat("_ShadeSoftness", 0.04f);
        m.SetFloat("_Ambient", 0.15f);
        m.SetFloat("_GradBottom", 0f);
        m.SetFloat("_GradTop", 10f);
        m.SetColor("_GradLow", Color.white);
        m.SetColor("_GradHigh", Color.white);
        m.SetColor("_RimColor", Color.black);
        m.SetFloat("_RimPower", 0.3f);
        m.SetColor("_SpecColor", Color.black);
        m.SetFloat("_SpecSize", 0.1f);
        m.SetFloat("_SpecFromView", 0f);
        m.SetColor("_EmissionColor", Color.black);
        m.SetColor("_OutlineColor", new Color(0.08f, 0.06f, 0.1f));
        m.SetFloat("_OutlineWidth", 0f);
        set(m);
        EditorUtility.SetDirty(m);
    }

    // ---------------- 화면 효과 ----------------

    // 화면 공간 앰비언트 오클루전은 모서리를 지저분하게 어둡게 해 실사처럼 보이게 함: 끔
    // (PC는 SceneryLookSetup이 풍경 셰이더만 읽는 용도로 다시 켜고 맞춤)
    static void Renderer()
    {
        foreach (var path in new[] { "Assets/Settings/Mobile_Renderer.asset" })
        {
            var data = AssetDatabase.LoadAssetAtPath<ScriptableRendererData>(path);
            if (!data) continue;
            foreach (var feature in data.rendererFeatures)
                if (feature && feature.GetType().Name.Contains("AmbientOcclusion") && feature.isActive)
                {
                    feature.SetActive(false);
                    EditorUtility.SetDirty(feature);
                    EditorUtility.SetDirty(data);
                }
        }
    }

    // ---------------- 하늘 ----------------

    const string SkyPath = "Assets/Arena/AnimeSky.mat";

    static Material Sky()
    {
        var shader = Shader.Find("Stylized/AnimeSky");
        if (!shader) return null;
        var sky = AssetDatabase.LoadAssetAtPath<Material>(SkyPath);
        if (!sky)
        {
            sky = new Material(shader) { name = "AnimeSky" };
            AssetDatabase.CreateAsset(sky, SkyPath);
        }
        sky.shader = shader;
        EditorUtility.SetDirty(sky);
        return sky;
    }

    // ---------------- 씬: 해 · 하늘 · 안개 ----------------

    static void Scene(Material sky)
    {
        const string ScenePath = "Assets/Scenes/SampleScene.unity";
        var scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            scene = EditorSceneManager.OpenScene(ScenePath);
        }
        foreach (var light in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
        {
            if (light.type != LightType.Directional) continue;
            Undo.RecordObject(light, "Apply Anime Style");
            // 따뜻한 햇빛 (방향은 그대로)
            light.color = new Color(1f, 0.95f, 0.88f);
        }
        // 아치 문 밖으로 보이는 하늘: 기본 하늘 대신 애니메이션 배경 같은 하늘
        if (sky) RenderSettings.skybox = sky;
        // 멀리 있는 벽이 따뜻한 보랏빛으로 옅어지는 공기 원근
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = new Color(0.68f, 0.6f, 0.68f);
        RenderSettings.fogStartDistance = 40f;
        RenderSettings.fogEndDistance = 260f;
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }
}
