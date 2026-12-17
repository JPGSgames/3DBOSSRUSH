using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 메뉴: Tools > 3D Boss Rush > Apply Scenery Look
/// 신전 맵 머티리얼에 손그림 돌 텍스처(Assets/Arena/Scenery, Tools/scenery_textures/export.py가 만듦)를 연결하고,
/// SSAO를 켜고, 설정 에셋(Resources/Scenery/SceneryLook.asset)이 없으면 만듭니다. 보스 머티리얼은 건드리지 않습니다.
/// 몇 번을 다시 실행해도 같은 결과입니다. 수치는 모두 눈으로 맞춘 임시 값입니다.
/// </summary>
public static class SceneryLookSetup
{
    const string Textures = "Assets/Arena/Scenery/";
    const string LookFolder = "Assets/Resources/Scenery";
    const string LookPath = LookFolder + "/SceneryLook.asset";

    [MenuItem("Tools/3D Boss Rush/Apply Scenery Look")]
    public static void Apply()
    {
        Import();
        //          머티리얼     투영  텍스처    타일(m)
        var floor = Material("FloorTile", 0, "Floor", 11f);
        if (floor) floor.SetFloat("_SceneryContrast", 0.85f);
        var wall = Material("WallStone", 1, "Wall", 17f);
        if (wall)
        {
            wall.SetFloat("_SceneryContrast", 0.75f);
            // 조각 띠: 벽 한 바퀴, 바닥에서 8 m 높이
            wall.SetTexture("_BandTex", Load("Trim"));
            wall.SetTexture("_BandNormal", Load("Trim_Normal"));
            wall.SetFloat("_SceneryBandY", 8f);
            wall.SetFloat("_SceneryBandHeight", 3.6f);
        }
        Material("Pillar", 2, "Pillar", 7.5f);
        // Trim은 깃발과 가운데 기둥, Ceiling은 천장: 돌 무늬 없이 붓 자국 · 선만
        Material("Trim", 3, null, 8f);
        Material("Ceiling", 3, null, 8f);
        Look(AmbientOcclusion());
        AssetDatabase.SaveAssets();
        Debug.Log("Scenery Look: 맵 머티리얼 · SSAO · 설정 에셋을 맞췄습니다.");
    }

    static Texture2D Load(string name) => AssetDatabase.LoadAssetAtPath<Texture2D>(Textures + name + ".png");

    static Material Material(string name, int kind, string texture, float tile)
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>($"Assets/Arena/{name}.mat");
        if (!m)
        {
            Debug.LogWarning("Scenery Look: 머티리얼이 없습니다: " + name);
            return null;
        }
        m.SetFloat("_Scenery", 1f);
        m.EnableKeyword("_SCENERY");
        m.SetFloat("_SceneryKind", kind);
        m.SetTexture("_SceneryTex", texture == null ? null : Load(texture));
        m.SetTexture("_SceneryNormal", texture == null ? null : Load(texture + "_Normal"));
        m.SetTexture("_BrushTex", Load("Brush"));
        m.SetFloat("_SceneryTile", tile);
        m.SetFloat("_SceneryContrast", 1f);
        m.SetFloat("_SceneryRelief", 0.6f);
        m.SetFloat("_SceneryBrush", 1f);
        m.SetFloat("_SceneryBandHeight", 0f);
        EditorUtility.SetDirty(m);
        return m;
    }

    static void Import()
    {
        foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { Textures.TrimEnd('/') }))
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            bool normal = path.EndsWith("_Normal.png"), mask = path.EndsWith("Brush.png");
            importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = !normal && !mask;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.filterMode = FilterMode.Trilinear;
            importer.anisoLevel = 8;
            importer.maxTextureSize = 1024;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
        }
    }

    // PC 렌더러의 SSAO: 넓고 부드럽게. 풍경 셰이더만 읽어 쓰므로 캐릭터에는 얼룩이 생기지 않음
    static ScriptableRendererFeature AmbientOcclusion()
    {
        var data = AssetDatabase.LoadAssetAtPath<ScriptableRendererData>("Assets/Settings/PC_Renderer.asset");
        if (!data) return null;
        foreach (var feature in data.rendererFeatures)
        {
            if (!feature || !feature.GetType().Name.Contains("AmbientOcclusion")) continue;
            var so = new SerializedObject(feature);
            void Set(string name, float value)
            {
                var p = so.FindProperty("m_Settings." + name);
                if (p == null) return;
                if (p.propertyType == SerializedPropertyType.Float) p.floatValue = value;
                else if (p.propertyType == SerializedPropertyType.Boolean) p.boolValue = value > 0;
                else p.intValue = (int)value;
            }
            Set("AOMethod", 1); // 고른 무늬의 잡음 (블루 노이즈는 얼룩져 보임)
            Set("Intensity", 1.3f);
            Set("Radius", 0.9f);
            Set("Downsample", 1);
            Set("AfterOpaque", 0);
            Set("Source", 1);
            Set("Samples", 0); // High
            Set("BlurQuality", 0);
            Set("Falloff", 160f);
            so.ApplyModifiedPropertiesWithoutUndo();
            feature.SetActive(true);
            EditorUtility.SetDirty(feature);
            EditorUtility.SetDirty(data);
            return feature;
        }
        Debug.LogWarning("Scenery Look: PC_Renderer에 SSAO가 없습니다.");
        return null;
    }

    static void Look(ScriptableRendererFeature ambientOcclusion)
    {
        var look = AssetDatabase.LoadAssetAtPath<SceneryLook>(LookPath);
        if (!look)
        {
            if (!AssetDatabase.IsValidFolder(LookFolder)) AssetDatabase.CreateFolder("Assets/Resources", "Scenery");
            look = ScriptableObject.CreateInstance<SceneryLook>();
            // 아치 입구: 방 벽의 -X 쪽 (x = -61.8)
            look.archPosition = new Vector3(-61.8f, 7.5f, 0f);
            look.shaftDirection = new Vector3(1f, -0.34f, 0f);
            look.shaftLength = 38f;
            look.archWidth = 13f;
            AssetDatabase.CreateAsset(look, LookPath);
        }
        look.ambientOcclusion = ambientOcclusion;
        EditorUtility.SetDirty(look);
    }
}
