using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// 새 달리기 클립(C_run.fbx)을 게임에 연결하는 설정 도구 (한 번 실행하면 됨, 다시 실행해도 같은 결과).
/// - 클립 GunRunLean은 C.fbx와 뼈대가 같은 별도 파일 C_run.fbx에 있음 (C.fbx가 GitHub 파일 한도 100 MB에 가깝고,
///   다른 PR이 같이 고치는 이진 파일이라 나눔). c-unity의 build_gunrun.py가
///   runonly runname=GunRunLean runcycle=30 runspeed=7 runform=lean fbx=&lt;경로&gt;로 만듦
/// - C.controller의 Run 상태가 C.fbx의 GunRun 대신 이 클립을 쓰게 함. 출발 · 정지 · 급반전 · 착지 클립은 C.fbx의 것을 그대로 씀
/// - 클립 길이(30프레임)와 만든 속도(7 m/s)는 CCharacterAnim의 RunLength · runClipSpeed와 같아야 함 (모자라면 이 도구가 알려 줌)
/// 메뉴: Tools ▸ Player ▸ Set Up Run Clip. 명령줄: -executeMethod RunClipSetup.Run
/// </summary>
public static class RunClipSetup
{
    const string FbxPath = "Assets/Characters/C/C_run.fbx";
    const string ModelPath = "Assets/Characters/C/C.fbx";
    const string ControllerPath = "Assets/Characters/C/C.controller";
    const string RunState = "Run";

    // 클립 이름, 프레임 수 (60fps). build_gunrun.py의 runcycle과 CCharacterAnim.RunLength(프레임 / 60)와 같음
    public const string ClipName = "GunRunLean";
    const int Frames = 30;

    [MenuItem("Tools/Player/Set Up Run Clip")]
    public static void Run()
    {
        Import();
        var clip = AssetDatabase.LoadAllAssetsAtPath(FbxPath).OfType<AnimationClip>()
            .FirstOrDefault(c => c.name == ClipName);
        if (clip == null) { Debug.LogError("RunClipSetup: 클립이 없습니다: " + ClipName); return; }
        if (!Check(clip)) return;

        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        if (controller == null) { Debug.LogError("RunClipSetup: 컨트롤러가 없습니다."); return; }
        var state = controller.layers[0].stateMachine.states.Select(s => s.state).FirstOrDefault(s => s.name == RunState);
        if (state == null) { Debug.LogError("RunClipSetup: 기본 레이어에 " + RunState + " 상태가 없습니다."); return; }
        state.motion = clip;
        EditorUtility.SetDirty(state);
        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();
        Debug.Log("RunClipSetup: 완료 (" + RunState + " 상태 → " + clip.name + ", " + clip.length.ToString("0.###") + "초)");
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
        // GunRun(C.fbx)과 같은 설정: 반복하고, 높이는 원래대로
        importer.clipAnimations = new[]
        {
            new ModelImporterClipAnimation
            {
                name = ClipName,
                takeName = importer.importedTakeInfos.Select(t => t.name)
                    .FirstOrDefault(n => n == ClipName || n.EndsWith("|" + ClipName)) ?? ClipName,
                firstFrame = 0f,
                lastFrame = Frames,
                loopTime = true,
                keepOriginalPositionY = true,
            },
        };
        importer.SaveAndReimport();
    }

    // 길이가 CCharacterAnim.RunLength와 같은지, 클립이 움직이는 뼈 경로가 C.fbx에 모두 있는지
    // (어긋나면 게임에서 달리기가 어긋나거나 그 뼈가 조용히 안 움직임)
    static bool Check(AnimationClip clip)
    {
        float seconds = Frames / 60f;
        if (Mathf.Abs(clip.length - seconds) > 0.005f)
        {
            Debug.LogError("RunClipSetup: " + clip.name + "의 길이가 " + clip.length.ToString("0.####") + "초입니다. "
                + seconds.ToString("0.####") + "초(" + Frames + "프레임)여야 CCharacterAnim.RunLength와 맞습니다.");
            return false;
        }
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath).transform;
        var paths = AnimationUtility.GetCurveBindings(clip).Where(b => b.type == typeof(Transform)).Select(b => b.path).Distinct().ToArray();
        var missing = paths.Where(p => model.Find(p) == null).ToArray();
        Debug.Log("RunClipSetup: " + clip.name + " " + clip.length.ToString("0.###") + "초, 뼈 " + paths.Length + "개, 못 찾은 경로 " + missing.Length + "개");
        if (paths.Length == 0 || missing.Length > 0)
        {
            Debug.LogError("RunClipSetup: 경로가 C.fbx와 어긋납니다: " + string.Join(", ", missing.Take(5)));
            return false;
        }
        return true;
    }
}
