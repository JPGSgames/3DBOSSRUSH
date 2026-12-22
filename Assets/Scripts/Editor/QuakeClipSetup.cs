using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// 흔들리는 땅에 떠밀려 비틀거리는 클립(C_quake.fbx)을 게임에 연결하는 설정 도구 (한 번 실행하면 됨, 다시 실행해도 같은 결과).
/// - C_quake.fbx는 뼈대만 든 별도 파일 (Tools/Blender/build_quake.py). 보스 등장 연출의 0초에서 시작
/// - C.controller에 상태 Quake를 둠. 재생 위치는 CCharacterAnim이 DownTime으로 정함
/// 메뉴: Tools ▸ Player ▸ Set Up Quake Clip. 명령줄: -executeMethod QuakeClipSetup.Run
/// </summary>
public static class QuakeClipSetup
{
    const string FbxPath = "Assets/Characters/C/C_quake.fbx";
    const string ModelPath = "Assets/Characters/C/C.fbx";
    const string ControllerPath = "Assets/Characters/C/C.controller";
    const string Clip = "Quake";
    const int Frames = 282;   // 60fps, CCharacterAnim.QuakeLength와 같은 길이

    [MenuItem("Tools/Player/Set Up Quake Clip")]
    public static void Run()
    {
        Import();
        var clip = AssetDatabase.LoadAllAssetsAtPath(FbxPath).OfType<AnimationClip>().FirstOrDefault(c => c.name == Clip);
        if (clip == null) { Debug.LogError("QuakeClipSetup: 클립이 없습니다: " + Clip); return; }
        if (Mathf.Abs(clip.length - CCharacterAnim.QuakeLength) > 0.005f)
        {
            Debug.LogError("QuakeClipSetup: 길이가 " + clip.length.ToString("0.####") + "초입니다. " + CCharacterAnim.QuakeLength + "초여야 합니다.");
            return;
        }
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath).transform;
        var paths = AnimationUtility.GetCurveBindings(clip).Where(b => b.type == typeof(Transform)).Select(b => b.path).Distinct().ToArray();
        var missing = paths.Where(p => model.Find(p) == null).ToArray();
        if (paths.Length == 0 || missing.Length > 0)
        {
            Debug.LogError("QuakeClipSetup: 뼈 경로가 C.fbx와 어긋납니다: " + string.Join(", ", missing.Take(5)));
            return;
        }

        var machine = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath).layers[0].stateMachine;
        var state = machine.states.Select(s => s.state).FirstOrDefault(s => s.name == Clip);
        if (state == null) state = machine.AddState(Clip);
        state.motion = clip;
        state.timeParameterActive = true;
        state.timeParameter = "DownTime";
        EditorUtility.SetDirty(state);
        AssetDatabase.SaveAssets();
        Debug.Log("QuakeClipSetup: 완료 (뼈 " + paths.Length + "개)");
    }

    static void Import()
    {
        AssetDatabase.ImportAsset(FbxPath);
        var importer = (ModelImporter)AssetImporter.GetAtPath(FbxPath);
        importer.animationType = ModelImporterAnimationType.Generic;
        importer.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
        importer.materialImportMode = ModelImporterMaterialImportMode.None;
        importer.importBlendShapes = false;
        importer.importCameras = importer.importLights = importer.importVisibility = false;
        // 뼈대만 든 파일이라, 켜지 않으면 맨 위 Armature가 사라져 C.fbx의 뼈 경로와 어긋남
        importer.preserveHierarchy = true;
        importer.bakeAxisConversion = true;
        importer.animationCompression = ModelImporterAnimationCompression.Off;
        string take = importer.importedTakeInfos.Select(t => t.name).FirstOrDefault();
        importer.clipAnimations = new[]
        {
            new ModelImporterClipAnimation { name = Clip, takeName = take, firstFrame = 0, lastFrame = Frames, loopTime = false, keepOriginalPositionY = true },
        };
        importer.SaveAndReimport();
    }
}
