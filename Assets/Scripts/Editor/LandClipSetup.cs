using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// 제자리 착지 클립(C_land.fbx)을 게임에 연결하는 설정 도구 (한 번 실행하면 됨, 다시 실행해도 같은 결과).
/// - C_land.fbx는 뼈대만 든 별도 파일이고, 네 클립이 한 타임라인에 이어 붙어 있음 (Tools/Blender/build_land.py의 PARTS와 같은 프레임)
/// - C.controller에서 JumpAir → JumpAirStep (내려올 때 다리를 앞뒤로 나눠 디딜 준비), Land · LandMid · LandDeep → LandStep · LandStepMid · LandStepDeep
/// - 달리는 점프(JumpAirL/R)와 달리며 착지(LandRun*)는 C.fbx의 것을 그대로 씀
/// 메뉴: Tools ▸ Player ▸ Set Up Land Clip. 명령줄: -executeMethod LandClipSetup.Run
/// </summary>
public static class LandClipSetup
{
    const string FbxPath = "Assets/Characters/C/C_land.fbx";
    const string ModelPath = "Assets/Characters/C/C.fbx";
    const string ControllerPath = "Assets/Characters/C/C.controller";

    // 새 클립, 대신하는 C.fbx의 클립, 시작 프레임, 길이(프레임, 60fps)
    static readonly (string name, string old, int start, int frames)[] Clips =
    {
        ("JumpAirStep", "JumpAir", 0, 72),
        ("LandStep", "Land", 80, 36),
        ("LandStepMid", "LandMid", 120, 36),
        ("LandStepDeep", "LandDeep", 160, 36),
    };

    [MenuItem("Tools/Player/Set Up Land Clip")]
    public static void Run()
    {
        Import();
        var clips = AssetDatabase.LoadAllAssetsAtPath(FbxPath).OfType<AnimationClip>().ToArray();
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        foreach (var part in Clips)
        {
            var clip = clips.FirstOrDefault(c => c.name == part.name);
            if (clip == null) { Debug.LogError("LandClipSetup: 클립이 없습니다: " + part.name); return; }
            if (Mathf.Abs(clip.length - part.frames / 60f) > 0.005f)
            {
                Debug.LogError("LandClipSetup: " + part.name + "의 길이가 " + clip.length.ToString("0.####") + "초입니다. " + part.frames + "프레임이어야 합니다.");
                return;
            }
            var paths = AnimationUtility.GetCurveBindings(clip).Where(b => b.type == typeof(Transform)).Select(b => b.path).Distinct().ToArray();
            var missing = paths.Where(p => model.transform.Find(p) == null).ToArray();
            if (paths.Length == 0 || missing.Length > 0)
            {
                Debug.LogError("LandClipSetup: " + part.name + "의 뼈 경로가 C.fbx와 어긋납니다: " + string.Join(", ", missing.Take(5)));
                return;
            }
        }

        var trees = AssetDatabase.LoadAllAssetsAtPath(ControllerPath).OfType<BlendTree>().ToArray();
        int changed = 0;
        foreach (var tree in trees)
        {
            var children = tree.children;
            bool edited = false;
            for (int i = 0; i < children.Length; i++)
            {
                if (children[i].motion is not AnimationClip now || AssetDatabase.GetAssetPath(now) != ModelPath) continue;
                var part = Clips.FirstOrDefault(c => c.old == now.name);
                if (part.name == null) continue;
                children[i].motion = clips.First(c => c.name == part.name);
                edited = true;
                changed++;
            }
            if (!edited) continue;
            tree.children = children;
            EditorUtility.SetDirty(tree);
        }
        AssetDatabase.SaveAssets();
        Debug.Log("LandClipSetup: 완료 (바꾼 자리 " + changed + "곳)");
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
        importer.clipAnimations = Clips.Select(c => new ModelImporterClipAnimation
        {
            name = c.name,
            takeName = take,
            firstFrame = c.start,
            lastFrame = c.start + c.frames,
            loopTime = false,
            keepOriginalPositionY = true,
        }).ToArray();
        importer.SaveAndReimport();
    }
}
