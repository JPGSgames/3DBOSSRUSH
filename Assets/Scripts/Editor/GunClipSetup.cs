using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// 격발 클립(FireOne · FireTwo)을 게임에 연결하는 설정 도구 (한 번 실행하면 됨, 다시 실행해도 같은 결과).
/// - C.fbx의 클립 목록에 FireOne · FireTwo 구간을 넣고
/// - 허리 위(spine.001 아래 전부)만 움직이는 Avatar Mask를 만들고
/// - C.controller에 격발 레이어(FireBody)를 붙임. 서 있을 때만 쓰며, 걷거나 달릴 때는 GunFirePose의 코드 자세가 팔을 듦
/// - 우클릭 조준(양손) 클립 AimIn · AimHold · AimWalkF/B/L/R은 기본 레이어의 상태로, AimFire(반동)는 더하기(Additive) 레이어로 붙임.
///   클립은 c-unity의 build_aim2.py가 만듦
/// 메뉴: Tools ▸ Gun ▸ Set Up Fire Clips. 명령줄: -executeMethod GunClipSetup.Run
/// </summary>
public static class GunClipSetup
{
    const string FbxPath = "Assets/Characters/C/C.fbx";
    const string ControllerPath = "Assets/Characters/C/C.controller";
    const string BodyMaskPath = "Assets/Characters/C/FireBodyMask.mask";

    public const string BodyLayer = "FireBody";
    public const string EmptyState = "Empty";
    public const string AimLayer = "AimFire";
    public const string AimPhase = "AimPhase";   // 조준 걸음 클립의 재생 위치 (0~1, 이동한 거리로 정함)

    // 클립 이름, 프레임 수 (60fps), 반복 여부. build_gunfire.py의 ONE_N, TWO_N, build_aim2.py의 IN_N, HOLD_N, FIRE_N, N과 같음
    static readonly (string name, int frames, bool loop)[] Clips =
    {
        ("FireOne", 24, false), ("FireTwo", 40, false),
        ("AimIn", 12, false), ("AimHold", 96, true), ("AimFire", 24, false),
        ("AimWalkF", 40, true), ("AimWalkB", 40, true), ("AimWalkL", 40, true), ("AimWalkR", 40, true),
    };
    static readonly string[] BodyClips = { "FireOne", "FireTwo" };
    static readonly string[] AimStates = { "AimIn", "AimHold", "AimWalkF", "AimWalkB", "AimWalkL", "AimWalkR" };

    [MenuItem("Tools/Gun/Set Up Fire Clips")]
    public static void Run()
    {
        AddClips();
        var root = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
        if (root == null) { Debug.LogError("GunClipSetup: " + FbxPath + "를 읽지 못했습니다."); return; }
        var upperBody = BuildMask(root.transform, BodyMaskPath, "spine.001");
        SetUpController(upperBody);
        SetUpAim(upperBody);
        AssetDatabase.SaveAssets();
        Debug.Log("GunClipSetup: 완료");
    }

    static void AddClips()
    {
        var importer = (ModelImporter)AssetImporter.GetAtPath(FbxPath);
        var clips = importer.clipAnimations.ToList();
        if (clips.Count == 0) clips = importer.defaultClipAnimations.ToList();
        bool changed = false;
        foreach (var (name, frames, loop) in Clips)
        {
            var c = clips.FirstOrDefault(x => x.name == name);
            if (c == null)
            {
                c = new ModelImporterClipAnimation { name = name, takeName = name };
                clips.Add(c);
            }
            bool additive = name == AimLayer;   // 반동은 조준 자세(0프레임)와의 차이만 더함
            if (c.firstFrame != 0f || c.lastFrame != frames || c.loopTime != loop || c.hasAdditiveReferencePose != additive)
            {
                c.firstFrame = 0f;
                c.lastFrame = frames;
                c.loopTime = loop;
                c.loopPose = false;
                c.keepOriginalPositionY = true;
                c.hasAdditiveReferencePose = additive;
                c.additiveReferencePoseFrame = 0f;
                changed = true;
            }
        }
        if (!changed && importer.clipAnimations.Length == clips.Count) return;
        importer.clipAnimations = clips.ToArray();
        importer.SaveAndReimport();
    }

    // root 아래에서 only 뼈와 그 자식만 켜진 마스크
    static AvatarMask BuildMask(Transform root, string path, string only)
    {
        var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(path);
        if (mask == null)
        {
            mask = new AvatarMask();
            AssetDatabase.CreateAsset(mask, path);
        }
        mask.transformCount = 0;
        mask.AddTransformPath(root, true);
        var keep = new HashSet<string>();
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
            if (t.name == only && t.GetComponent<Renderer>() == null)
                foreach (var c in t.GetComponentsInChildren<Transform>(true)) keep.Add(PathOf(root, c));
        for (int i = 0; i < mask.transformCount; i++)
            mask.SetTransformActive(i, keep.Contains(mask.GetTransformPath(i)));
        EditorUtility.SetDirty(mask);
        return mask;
    }

    static string PathOf(Transform root, Transform t)
    {
        var parts = new List<string>();
        for (var x = t; x != null && x != root; x = x.parent) parts.Add(x.name);
        parts.Reverse();
        return string.Join("/", parts);
    }

    static void SetUpController(AvatarMask body)
    {
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        var motions = AssetDatabase.LoadAllAssetsAtPath(FbxPath).OfType<AnimationClip>()
            .Where(c => !c.name.StartsWith("__preview__")).ToDictionary(c => c.name, c => c, System.StringComparer.Ordinal);
        int index = controller.layers.ToList().FindIndex(l => l.name == BodyLayer);
        if (index >= 0)
        {
            Debug.Log("GunClipSetup: " + BodyLayer + " 레이어가 이미 있어 그대로 둡니다.");
            return;
        }
        AddLayer(controller, BodyLayer, body, motions);
        EditorUtility.SetDirty(controller);
    }

    // 조준 클립: 기본 레이어에 상태를 만들고, 반동은 더하기 레이어에. 이미 있으면 동작만 다시 연결
    static void SetUpAim(AvatarMask body)
    {
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        var motions = AssetDatabase.LoadAllAssetsAtPath(FbxPath).OfType<AnimationClip>()
            .Where(c => !c.name.StartsWith("__preview__")).ToDictionary(c => c.name, c => c, System.StringComparer.Ordinal);
        if (controller.parameters.All(p => p.name != AimPhase))
            controller.AddParameter(AimPhase, AnimatorControllerParameterType.Float);

        var machine = controller.layers[0].stateMachine;
        for (int i = 0; i < AimStates.Length; i++)
        {
            string name = AimStates[i];
            var state = machine.states.Select(s => s.state).FirstOrDefault(s => s.name == name)
                        ?? machine.AddState(name, new Vector3(520, 65 * i, 0));
            if (motions.TryGetValue(name, out var m)) state.motion = m;
            else Debug.LogError("GunClipSetup: 클립 " + name + "를 C.fbx에서 찾지 못했습니다.");
            if (name.StartsWith("AimWalk"))
            {
                state.timeParameterActive = true;
                state.timeParameter = AimPhase;
            }
            EditorUtility.SetDirty(state);
        }

        if (controller.layers.All(l => l.name != AimLayer))
        {
            var fire = new AnimatorStateMachine { name = AimLayer, hideFlags = HideFlags.HideInHierarchy };
            AssetDatabase.AddObjectToAsset(fire, controller);
            fire.defaultState = fire.AddState(EmptyState, new Vector3(200, 0, 0));
            var shot = fire.AddState(AimLayer, new Vector3(200, 65, 0));
            if (motions.TryGetValue(AimLayer, out var m)) shot.motion = m;
            else Debug.LogError("GunClipSetup: 클립 " + AimLayer + "를 C.fbx에서 찾지 못했습니다.");
            controller.AddLayer(new AnimatorControllerLayer
            {
                name = AimLayer,
                stateMachine = fire,
                avatarMask = body,
                blendingMode = AnimatorLayerBlendingMode.Additive,
                defaultWeight = 0f,
            });
        }
        EditorUtility.SetDirty(controller);
    }

    static void AddLayer(AnimatorController controller, string name, AvatarMask mask, Dictionary<string, AnimationClip> motions)
    {
        var machine = new AnimatorStateMachine { name = name, hideFlags = HideFlags.HideInHierarchy };
        AssetDatabase.AddObjectToAsset(machine, controller);
        var empty = machine.AddState(EmptyState, new Vector3(200, 0, 0));
        machine.defaultState = empty;
        int row = 1;
        foreach (var clip in BodyClips)
        {
            var state = machine.AddState(clip, new Vector3(200, 65 * row++, 0));
            if (motions.TryGetValue(clip, out var m)) state.motion = m;
            else Debug.LogWarning("GunClipSetup: 클립 " + clip + "를 C.fbx에서 찾지 못했습니다.");
        }
        controller.AddLayer(new AnimatorControllerLayer
        {
            name = name,
            stateMachine = machine,
            avatarMask = mask,
            blendingMode = AnimatorLayerBlendingMode.Override,
            defaultWeight = 0f,
        });
    }
}
