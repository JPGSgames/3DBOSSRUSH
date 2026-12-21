using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// 재장전 클립(C_reload.fbx)을 게임에 연결하는 설정 도구 (한 번 실행하면 됨, 다시 실행해도 같은 결과).
/// - 클립은 C.fbx와 뼈대가 같은 별도 파일 C_reload.fbx에 있음 (C.fbx가 GitHub 파일 한도 100 MB에 가까워서 나눔).
///   c-unity의 build_reload.py가 reload=&lt;경로&gt;로 만듦
/// - C.controller에 허리 위(FireBodyMask)만 덮는 Reload 레이어를 붙임. 재생 위치는 ReloadTime 값이고 ReloadAnim이 정함
/// - 권총(Revolver.fbx)을 뼈가 메시를 움직이도록 임포트함. Rig가 None이면 실린더 뼈(CLYINDER)를 돌려도 화면의 실린더는 그대로임
/// 메뉴: Tools ▸ Gun ▸ Set Up Reload Clips. 명령줄: -executeMethod ReloadClipSetup.Run
/// </summary>
public static class ReloadClipSetup
{
    const string FbxPath = "Assets/Characters/C/C_reload.fbx";
    const string ModelPath = "Assets/Characters/C/C.fbx";
    const string ControllerPath = "Assets/Characters/C/C.controller";
    const string BodyMaskPath = "Assets/Characters/C/FireBodyMask.mask"; // 허리 위 (GunClipSetup이 만듦)
    const string RevolverPath = "Assets/Weapons/Revolver/Revolver.fbx";

    // 클립 이름, 프레임 수 (60fps). build_reload.py의 표 길이와 같음
    static readonly (string name, int frames)[] Clips = { ("ReloadOpen", 30), ("ReloadLoad", 32), ("ReloadClose", 72) };

    [MenuItem("Tools/Gun/Set Up Reload Clips")]
    public static void Run()
    {
        SkinRevolver();
        MakePropMaterial();
        Import();
        var motions = AssetDatabase.LoadAllAssetsAtPath(FbxPath).OfType<AnimationClip>()
            .Where(c => !c.name.StartsWith("__preview__")).ToDictionary(c => c.name, c => c, System.StringComparer.Ordinal);
        if (!CheckPaths(motions)) return;

        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(BodyMaskPath);
        if (controller == null || mask == null) { Debug.LogError("ReloadClipSetup: 컨트롤러나 마스크가 없습니다."); return; }
        if (controller.parameters.All(p => p.name != ReloadAnim.TimeParameter))
            controller.AddParameter(ReloadAnim.TimeParameter, AnimatorControllerParameterType.Float);

        if (controller.layers.All(l => l.name != ReloadAnim.LayerName))
        {
            var machine = new AnimatorStateMachine { name = ReloadAnim.LayerName, hideFlags = HideFlags.HideInHierarchy };
            AssetDatabase.AddObjectToAsset(machine, controller);
            machine.defaultState = machine.AddState("Empty", new Vector3(200, 0, 0));
            int row = 1;
            foreach (var (name, _) in Clips) machine.AddState(name, new Vector3(200, 65 * row++, 0));
            controller.AddLayer(new AnimatorControllerLayer
            {
                name = ReloadAnim.LayerName,
                stateMachine = machine,
                avatarMask = mask,
                blendingMode = AnimatorLayerBlendingMode.Override,
                defaultWeight = 0f,
            });
            // 작은 공격의 움찔(더하기)이 재장전 중에도 보이게, Flinch 레이어보다 앞에 둠
            var layers = controller.layers.ToList();
            int flinch = layers.FindIndex(l => l.name == KnockdownClipSetup.FlinchLayer);
            if (flinch >= 0)
            {
                var mine = layers[layers.Count - 1];
                layers.RemoveAt(layers.Count - 1);
                layers.Insert(flinch, mine);
                controller.layers = layers.ToArray();
            }
        }
        var states = controller.layers.First(l => l.name == ReloadAnim.LayerName).stateMachine.states;
        foreach (var (name, _) in Clips)
        {
            var state = states.Select(s => s.state).First(s => s.name == name);
            state.motion = motions[name];
            state.timeParameterActive = true;
            state.timeParameter = ReloadAnim.TimeParameter;
            EditorUtility.SetDirty(state);
        }
        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();
        Debug.Log("ReloadClipSetup: 완료 (레이어 " + string.Join(", ", controller.layers.Select(l => l.name)) + ")");
    }

    // 탄 · 탄피를 그릴 머티리얼. Resources에 두어야 셰이더가 빌드에 들어감
    static void MakePropMaterial()
    {
        string path = "Assets/Resources/" + ReloadAnim.PropMaterial + ".mat";
        if (AssetDatabase.LoadAssetAtPath<Material>(path) != null) return;
        AssetDatabase.CreateAsset(new Material(Shader.Find("Universal Render Pipeline/Unlit")), path);
    }

    static void SkinRevolver()
    {
        var importer = (ModelImporter)AssetImporter.GetAtPath(RevolverPath);
        if (importer.animationType == ModelImporterAnimationType.Generic) return;
        importer.animationType = ModelImporterAnimationType.Generic;
        importer.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
        importer.SaveAndReimport();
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
        importer.clipAnimations = Clips.Select(c => new ModelImporterClipAnimation
        {
            name = c.name,
            takeName = importer.importedTakeInfos.Select(t => t.name)
                .FirstOrDefault(n => n == c.name || n.EndsWith("|" + c.name)) ?? c.name,
            firstFrame = 0f,
            lastFrame = c.frames,
            loopTime = false,
            keepOriginalPositionY = true,
        }).ToArray();
        importer.SaveAndReimport();
    }

    // 클립이 움직이는 뼈 경로가 C.fbx에 모두 있는지 (어긋나면 게임에서 그 뼈가 조용히 안 움직임)
    static bool CheckPaths(Dictionary<string, AnimationClip> motions)
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath).transform;
        foreach (var (name, _) in Clips)
        {
            if (!motions.TryGetValue(name, out var clip)) { Debug.LogError("ReloadClipSetup: 클립이 없습니다: " + name); return false; }
            var paths = AnimationUtility.GetCurveBindings(clip).Where(b => b.type == typeof(Transform)).Select(b => b.path).Distinct().ToArray();
            var missing = paths.Where(p => model.Find(p) == null).ToArray();
            Debug.Log($"ReloadClipSetup: {clip.name} {clip.length:0.###}초, 뼈 {paths.Length}개, 못 찾은 경로 {missing.Length}개");
            if (paths.Length == 0 || missing.Length > 0)
            {
                Debug.LogError("ReloadClipSetup: " + name + "의 경로가 C.fbx와 어긋납니다: " + string.Join(", ", missing.Take(5)));
                return false;
            }
        }
        return true;
    }
}
