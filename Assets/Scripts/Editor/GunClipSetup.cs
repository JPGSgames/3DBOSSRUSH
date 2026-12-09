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
/// 메뉴: Tools ▸ Gun ▸ Set Up Fire Clips. 명령줄: -executeMethod GunClipSetup.Run
/// </summary>
public static class GunClipSetup
{
    const string FbxPath = "Assets/Characters/C/C.fbx";
    const string ControllerPath = "Assets/Characters/C/C.controller";
    const string BodyMaskPath = "Assets/Characters/C/FireBodyMask.mask";

    public const string BodyLayer = "FireBody";
    public const string EmptyState = "Empty";

    // 클립 이름, 프레임 수 (60fps). build_gunfire.py의 ONE_N, TWO_N과 같음
    static readonly (string name, int frames)[] Clips = { ("FireOne", 24), ("FireTwo", 40) };

    [MenuItem("Tools/Gun/Set Up Fire Clips")]
    public static void Run()
    {
        AddClips();
        var root = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
        if (root == null) { Debug.LogError("GunClipSetup: " + FbxPath + "를 읽지 못했습니다."); return; }
        SetUpController(BuildMask(root.transform, BodyMaskPath, "spine.001"));
        AssetDatabase.SaveAssets();
        Debug.Log("GunClipSetup: 완료");
    }

    static void AddClips()
    {
        var importer = (ModelImporter)AssetImporter.GetAtPath(FbxPath);
        var clips = importer.clipAnimations.ToList();
        if (clips.Count == 0) clips = importer.defaultClipAnimations.ToList();
        bool changed = false;
        foreach (var (name, frames) in Clips)
        {
            var c = clips.FirstOrDefault(x => x.name == name);
            if (c == null)
            {
                c = new ModelImporterClipAnimation { name = name, takeName = name };
                clips.Add(c);
            }
            if (c.firstFrame != 0f || c.lastFrame != frames || c.loopTime)
            {
                c.firstFrame = 0f;
                c.lastFrame = frames;
                c.loopTime = false;
                c.loopPose = false;
                c.keepOriginalPositionY = true;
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

    static void AddLayer(AnimatorController controller, string name, AvatarMask mask, Dictionary<string, AnimationClip> motions)
    {
        var machine = new AnimatorStateMachine { name = name, hideFlags = HideFlags.HideInHierarchy };
        AssetDatabase.AddObjectToAsset(machine, controller);
        var empty = machine.AddState(EmptyState, new Vector3(200, 0, 0));
        machine.defaultState = empty;
        int row = 1;
        foreach (var (clip, _) in Clips)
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
