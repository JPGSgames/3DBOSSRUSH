using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 메뉴: Tools > 3D Boss Rush > 컷신 카메라 만들기
/// Player 아래에 컷신용 시작/끝 카메라(GunIntroCamera)를 지금의 기본 연출 위치로 만들어 줍니다.
/// 만든 뒤에는 Start / End 카메라를 씬 뷰에서 옮겨 화면을 조정하세요.
/// </summary>
public static class GunIntroCameraSetup
{
    [MenuItem("Tools/3D Boss Rush/컷신 카메라 만들기")]
    public static void Create()
    {
        var existing = Object.FindFirstObjectByType<GunIntroCameraShot>();
        if (existing && !existing.faceView)
        {
            // 예전에 만든 카메라에는 얼굴 컷 카메라만 추가 (Start / End 설정은 그대로)
            var owner = Object.FindFirstObjectByType<SimplePlayerMover>();
            Undo.RecordObject(existing, "Add Face Camera");
            FaceShot(owner ? owner.transform : existing.transform.parent, out var fp, out var fr);
            existing.faceView = MakeView(existing.transform, "Face", fp, fr);
            Undo.RegisterCreatedObjectUndo(existing.faceView.gameObject, "Add Face Camera");
            Selection.activeGameObject = existing.faceView.gameObject;
            EditorSceneManager.MarkSceneDirty(existing.gameObject.scene);
            Debug.Log("얼굴 컷 카메라(Face)를 추가했습니다. 총 회전이 끝나는 프레임(Cut Frame)에 이 화면으로 전환됩니다.");
            return;
        }
        if (existing)
        {
            Selection.activeGameObject = existing.startView ? existing.startView.gameObject : existing.gameObject;
            EditorGUIUtility.PingObject(existing);
            Debug.Log("컷신 카메라가 이미 있습니다. Start / End 카메라를 옮겨서 조정하세요.");
            return;
        }

        var mover = Object.FindFirstObjectByType<SimplePlayerMover>();
        if (!mover)
        {
            EditorUtility.DisplayDialog("컷신 카메라", "씬에서 플레이어(SimplePlayerMover)를 찾지 못했습니다.", "확인");
            return;
        }
        var player = mover.transform;

        var root = new GameObject("GunIntroCamera");
        Undo.RegisterCreatedObjectUndo(root, "Create Gun Intro Camera");
        root.transform.SetParent(player, false);
        var shot = root.AddComponent<GunIntroCameraShot>();

        DefaultShot(player, 0f, out var p0, out var r0);
        DefaultShot(player, 1f, out var p1, out var r1);
        shot.startView = MakeView(root.transform, "Start", p0, r0);
        shot.endView = MakeView(root.transform, "End", p1, r1);
        FaceShot(player, out var pf, out var rf);
        shot.faceView = MakeView(root.transform, "Face", pf, rf);

        Selection.activeGameObject = shot.startView.gameObject;
        EditorSceneManager.MarkSceneDirty(player.gameObject.scene);
        Debug.Log("컷신 카메라를 만들었습니다. Player > GunIntroCamera > Start / End 를 옮겨 화면을 조정하고 씬을 저장하세요.");
    }

    static Camera MakeView(Transform parent, string name, Vector3 pos, Quaternion rot)
    {
        var go = new GameObject(name, typeof(Camera));
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(pos, rot);
        var cam = go.GetComponent<Camera>();
        cam.fieldOfView = 40f;
        cam.nearClipPlane = 0.05f;
        cam.depth = -100; // 에디터에서 메인 카메라 화면을 가리지 않도록
        return cam;
    }

    /// <summary>GunIntroCutscene의 자동 연출과 같은 계산으로 기본 위치를 구함</summary>
    static void DefaultShot(Transform player, float ease, out Vector3 pos, out Quaternion rot)
    {
        var head = FindDeep(player, "head");
        var eyeL = FindDeep(player, "eye.L");
        var eyeR = FindDeep(player, "eye.R");

        float height = 1.6f;
        var body = FindDeep(player, "body");
        if (body && body.TryGetComponent(out Renderer br)) height = Mathf.Max(0.5f, br.bounds.size.y);

        Vector3 headPos = head ? head.position : player.position + Vector3.up * height * 0.6f;
        Vector3 fwd = player.forward;
        if (head && eyeL && eyeR)
        {
            var f = Vector3.ProjectOnPlane((eyeL.position + eyeR.position) * 0.5f - head.position, Vector3.up);
            if (f.sqrMagnitude > 1e-6f) fwd = f.normalized;
        }
        fwd = Vector3.ProjectOnPlane(fwd, Vector3.up).normalized;
        Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;

        Vector3 look = headPos;
        foreach (var r in player.GetComponentsInChildren<Renderer>())
            if (r.name.ToLowerInvariant().Contains("revolver")) { look = Vector3.Lerp(headPos, r.bounds.center, 0.4f); break; }

        float dist = Mathf.Lerp(1.35f, 0.95f, ease) * height;
        float side = Mathf.Lerp(-0.35f, -0.2f, ease) * height;
        float lift = Mathf.Lerp(-0.08f, 0.02f, ease) * height;
        pos = headPos + fwd * dist + right * side + Vector3.up * lift;
        rot = Quaternion.LookRotation(look - pos, Vector3.up);
    }

    /// <summary>얼굴 클로즈업: 화면 왼쪽 위에서 얼굴을 내려다보는 기본 위치</summary>
    static void FaceShot(Transform player, out Vector3 pos, out Quaternion rot)
    {
        var head = FindDeep(player, "head");
        var eyeL = FindDeep(player, "eye.L");
        var eyeR = FindDeep(player, "eye.R");

        // 캐릭터 전체 높이 (스킨 메시들의 범위)
        Bounds b = new Bounds(player.position, Vector3.zero);
        bool any = false;
        foreach (var r in player.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            if (!any) { b = r.bounds; any = true; }
            else b.Encapsulate(r.bounds);
        }
        float height = any ? Mathf.Max(0.5f, b.size.y) : 1.6f;

        Vector3 face = eyeL && eyeR ? (eyeL.position + eyeR.position) * 0.5f
            : head ? head.position + Vector3.up * height * 0.05f
            : player.position + Vector3.up * height * 0.4f;

        Vector3 fwd = player.forward;
        if (head && eyeL && eyeR)
        {
            var f = Vector3.ProjectOnPlane((eyeL.position + eyeR.position) * 0.5f - head.position, Vector3.up);
            if (f.sqrMagnitude > 1e-6f) fwd = f.normalized;
        }
        fwd = Vector3.ProjectOnPlane(fwd, Vector3.up).normalized;
        Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized; // 캐릭터의 오른쪽 = 정면에서 볼 때 화면 왼쪽

        float d = 0.3f * height;
        pos = face + fwd * d + right * d * 0.45f + Vector3.up * d * 0.45f;
        rot = Quaternion.LookRotation(face - pos, Vector3.up);
    }

    static Transform FindDeep(Transform root, string name)
    {
        if (root.name == name) return root;
        foreach (Transform child in root)
        {
            var found = FindDeep(child, name);
            if (found) return found;
        }
        return null;
    }
}
