using UnityEditor;
using UnityEngine;

/// <summary>
/// 크레파스 룩 (docs/intent/crayon-look.md) 설정 도구.
/// - Tools > 3D Boss Rush > Crayon Look > Setup: 결 텍스처(Tools/crayon_textures/make.py가 그림)의 임포트 설정을 맞추고 맵 머티리얼에 연결
/// - 같은 메뉴의 안 A / B / C / Off: SceneryLook 에셋 값을 안 하나로 채움 (에셋이 바뀌므로 마음에 안 들면 Off 또는 되돌리기)
/// 수치는 모두 눈으로 맞춘 임시 값입니다.
/// </summary>
public static class CrayonLookSetup
{
    const string Folder = "Assets/Resources/Crayon/";
    const string LookPath = "Assets/Resources/Scenery/SceneryLook.asset";
    static readonly string[] Materials = { "FloorTile", "WallStone", "Pillar", "Trim", "Ceiling" };

    [MenuItem("Tools/3D Boss Rush/Crayon Look/Setup textures and materials")]
    public static void Setup()
    {
        foreach (var name in new[] { "Crayon", "Paper" })
        {
            var path = Folder + name + ".png";
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (!importer) { Debug.LogWarning("Crayon Look: 텍스처가 없습니다: " + path + " (python Tools/crayon_textures/make.py)"); continue; }
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = false;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = false;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.filterMode = FilterMode.Trilinear;
            importer.mipmapEnabled = true;
            importer.anisoLevel = name == "Crayon" ? 8 : 1;
            importer.maxTextureSize = 1024;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
        }
        var crayon = AssetDatabase.LoadAssetAtPath<Texture2D>(Folder + "Crayon.png");
        // 획 한 장의 크기 (m): 멀리 보이는 벽일수록 크게 해야 한 획이 화면에서 몇 픽셀은 됨
        var tiles = new[] { 5f, 14f, 4.5f, 8f, 12f };
        for (int i = 0; i < Materials.Length; i++)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>($"Assets/Arena/{Materials[i]}.mat");
            if (!m) continue;
            m.SetTexture("_CrayonTex", crayon);
            m.SetFloat("_CrayonTile", tiles[i]);
            EditorUtility.SetDirty(m);
        }
        AssetDatabase.SaveAssets();
        Debug.Log("Crayon Look: 텍스처 임포트와 머티리얼 연결을 맞췄습니다.");
    }

    [MenuItem("Tools/3D Boss Rush/Crayon Look/Preset Off (PR 43 look)")] static void Off() => Preset("Off");
    [MenuItem("Tools/3D Boss Rush/Crayon Look/Preset A thin grain, colour wobble")] static void A() => Preset("A");
    [MenuItem("Tools/3D Boss Rush/Crayon Look/Preset B layered wax strokes")] static void B() => Preset("B");
    [MenuItem("Tools/3D Boss Rush/Crayon Look/Preset C sunset warm apocalypse")] static void C() => Preset("C");
    [MenuItem("Tools/3D Boss Rush/Crayon Look/Preset D B strokes + weak C grade")] static void D() => Preset("D");

    /// <summary>배치 모드용: 설정 에셋을 확정안 D로 채워 저장 (-executeMethod CrayonLookSetup.ApplyDefault)</summary>
    public static void ApplyDefault() => Preset("D");

    static void Preset(string name)
    {
        var look = AssetDatabase.LoadAssetAtPath<SceneryLook>(LookPath);
        if (!look) { Debug.LogWarning("Crayon Look: SceneryLook 에셋이 없습니다."); return; }
        look.ApplyPreset(name);
        EditorUtility.SetDirty(look);
        AssetDatabase.SaveAssets();
        Debug.Log("Crayon Look: 안 " + name + " 적용");
    }
}
