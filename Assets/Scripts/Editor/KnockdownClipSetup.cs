using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// 날아감 · 일어나기 · 사망 · 움찔 클립(C_down.fbx)을 게임에 연결하는 설정 도구 (한 번 실행하면 됨, 다시 실행해도 같은 결과).
/// - 클립은 C.fbx와 뼈대가 같은 별도 파일 C_down.fbx에 있음 (C.fbx가 GitHub 파일 한도 100 MB에 가까워서 나눔).
///   c-unity의 build_death.py가 down=&lt;경로&gt;로 만듦 (Death만 그 파일의 표로, 나머지 넷은 build_knock.py 그대로)
/// - KnockAway · GetUp · Death · DownDie는 기본 레이어의 상태로(재생 위치는 DownTime 값), Flinch는 허리 위 더하기 레이어로 붙임
/// 메뉴: Tools ▸ Player ▸ Set Up Knockdown Clips. 명령줄: -executeMethod KnockdownClipSetup.Run
/// </summary>
public static class KnockdownClipSetup
{
    const string FbxPath = "Assets/Characters/C/C_down.fbx";
    const string ModelPath = "Assets/Characters/C/C.fbx";
    const string ControllerPath = "Assets/Characters/C/C.controller";
    const string BodyMaskPath = "Assets/Characters/C/FireBodyMask.mask"; // 허리 위 (GunClipSetup이 만듦)

    public const string FlinchLayer = "Flinch";
    public const string DownTime = "DownTime"; // 쓰러짐 클립의 재생 위치 (0~1)

    // 클립 이름, 프레임 수 (60fps). build_knock.py · build_death.py의 표 길이와 PlayerVitals의 시간(초 × 60)과 같음
    static readonly (string name, int frames)[] Clips =
    {
        ("KnockAway", 60), ("GetUp", 48), ("Death", 120), ("DownDie", 36), ("Flinch", 24),
    };

    [MenuItem("Tools/Player/Set Up Knockdown Clips")]
    public static void Run()
    {
        Import();
        var motions = AssetDatabase.LoadAllAssetsAtPath(FbxPath).OfType<AnimationClip>()
            .Where(c => !c.name.StartsWith("__preview__")).ToDictionary(c => c.name, c => c, System.StringComparer.Ordinal);
        if (!CheckPaths(motions.Values)) return;

        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(BodyMaskPath);
        if (controller == null || mask == null) { Debug.LogError("KnockdownClipSetup: 컨트롤러나 마스크가 없습니다."); return; }
        if (controller.parameters.All(p => p.name != DownTime))
            controller.AddParameter(DownTime, AnimatorControllerParameterType.Float);

        var machine = controller.layers[0].stateMachine;
        int row = 0;
        foreach (var (name, _) in Clips.Where(c => c.name != FlinchLayer))
        {
            var state = machine.states.Select(s => s.state).FirstOrDefault(s => s.name == name)
                        ?? machine.AddState(name, new Vector3(760, 65 * row, 0));
            row++;
            state.motion = motions[name];
            state.timeParameterActive = true;
            state.timeParameter = DownTime;
            EditorUtility.SetDirty(state);
        }

        if (controller.layers.All(l => l.name != FlinchLayer))
        {
            var flinch = new AnimatorStateMachine { name = FlinchLayer, hideFlags = HideFlags.HideInHierarchy };
            AssetDatabase.AddObjectToAsset(flinch, controller);
            flinch.defaultState = flinch.AddState("Empty", new Vector3(200, 0, 0));
            flinch.AddState(FlinchLayer, new Vector3(200, 65, 0)).motion = motions[FlinchLayer];
            controller.AddLayer(new AnimatorControllerLayer
            {
                name = FlinchLayer,
                stateMachine = flinch,
                avatarMask = mask,
                blendingMode = AnimatorLayerBlendingMode.Additive,
                defaultWeight = 0f,
            });
        }
        else
        {
            var layer = controller.layers.First(l => l.name == FlinchLayer);
            var state = layer.stateMachine.states.Select(s => s.state).First(s => s.name == FlinchLayer);
            state.motion = motions[FlinchLayer];
            EditorUtility.SetDirty(state);
        }
        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();
        Debug.Log("KnockdownClipSetup: 완료");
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
        importer.clipAnimations = Clips.Select(c =>
        {
            bool additive = c.name == FlinchLayer; // 움찔은 첫 프레임(대기 자세)과의 차이만 더함
            return new ModelImporterClipAnimation
            {
                name = c.name,
                takeName = TakeName(importer, c.name),
                firstFrame = 0f,
                lastFrame = c.frames,
                loopTime = false,
                keepOriginalPositionY = true,
                hasAdditiveReferencePose = additive,
                additiveReferencePoseFrame = 0f,
            };
        }).ToArray();
        importer.SaveAndReimport();
    }

    static string TakeName(ModelImporter importer, string clip) =>
        importer.importedTakeInfos.Select(t => t.name).FirstOrDefault(n => n == clip || n.EndsWith("|" + clip)) ?? clip;

    // 클립이 움직이는 뼈 경로가 C.fbx에 모두 있는지 (어긋나면 게임에서 그 뼈가 조용히 안 움직임)
    static bool CheckPaths(IEnumerable<AnimationClip> clips)
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath).transform;
        var names = new HashSet<string>(clips.Select(c => c.name));
        var missingClips = Clips.Select(c => c.name).Where(n => !names.Contains(n)).ToArray();
        if (missingClips.Length > 0) { Debug.LogError("KnockdownClipSetup: 클립이 없습니다: " + string.Join(", ", missingClips)); return false; }
        foreach (var clip in clips)
        {
            var paths = AnimationUtility.GetCurveBindings(clip).Where(b => b.type == typeof(Transform)).Select(b => b.path).Distinct().ToArray();
            var missing = paths.Where(p => model.Find(p) == null).ToArray();
            Debug.Log($"KnockdownClipSetup: {clip.name} {clip.length:0.###}초, 뼈 {paths.Length}개, 못 찾은 경로 {missing.Length}개");
            if (paths.Length == 0 || missing.Length > 0)
            {
                Debug.LogError("KnockdownClipSetup: " + clip.name + "의 경로가 C.fbx와 어긋납니다: " + string.Join(", ", missing.Take(5)));
                return false;
            }
        }
        return true;
    }
}
