using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 메뉴: Tools > 3D Boss Rush > Setup Camera Preview
/// 현재 씬에 바닥, 플레이어, 오빗 카메라를 한 번에 구성합니다.
/// </summary>
public static class CameraPreviewSetup
{
    [MenuItem("Tools/3D Boss Rush/Setup Camera Preview")]
    public static void Setup()
    {
        // 바닥
        if (GameObject.Find("Ground") == null)
        {
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.localScale = new Vector3(5f, 1f, 5f);
            Undo.RegisterCreatedObjectUndo(ground, "Create Ground");
        }

        // 플레이어
        var player = GameObject.Find("Player");
        if (player == null)
        {
            player = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            player.name = "Player";
            player.tag = "Player";
            player.transform.position = new Vector3(0f, 1f, 0f);
            Object.DestroyImmediate(player.GetComponent<CapsuleCollider>());
            var cc = player.AddComponent<CharacterController>();
            cc.center = Vector3.zero;
            cc.height = 2f;
            cc.radius = 0.5f;

            // 앞 방향 표시용 "코"
            var nose = GameObject.CreatePrimitive(PrimitiveType.Cube);
            nose.name = "Facing";
            Object.DestroyImmediate(nose.GetComponent<BoxCollider>());
            nose.transform.SetParent(player.transform, false);
            nose.transform.localPosition = new Vector3(0f, 0.5f, 0.5f);
            nose.transform.localScale = new Vector3(0.3f, 0.2f, 0.3f);
            Undo.RegisterCreatedObjectUndo(player, "Create Player");
        }
        if (!player.TryGetComponent(out SimplePlayerMover mover))
            mover = Undo.AddComponent<SimplePlayerMover>(player);

        // 카메라
        var cam = Camera.main;
        if (cam == null)
        {
            var camGo = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
            camGo.tag = "MainCamera";
            cam = camGo.GetComponent<Camera>();
            Undo.RegisterCreatedObjectUndo(camGo, "Create Camera");
        }
        if (!cam.TryGetComponent(out PlayerOrbitCamera orbit))
            orbit = Undo.AddComponent<PlayerOrbitCamera>(cam.gameObject);
        Undo.RecordObject(orbit, "Setup Orbit Camera");
        Undo.RecordObject(mover, "Setup Player Mover");
        orbit.target = player.transform;
        orbit.requireRightMouse = false;
        orbit.obstacleMask = ~LayerMask.GetMask("Ignore Raycast");
        orbit.SnapToTarget();
        mover.orbitCamera = orbit;

        CreateBosses(player.transform);

        Selection.activeGameObject = cam.gameObject;
        EditorSceneManager.MarkSceneDirty(player.scene);
        Debug.Log("카메라 프리뷰 구성 완료: Main Camera의 PlayerOrbitCamera에서 Yaw/Pitch/Distance를 조절해 보세요.");
    }

    struct BossSpec
    {
        public string name; public Vector3 pos; public float scale; public Color color;
        public BossSpec(string n, Vector3 p, float s, Color c) { name = n; pos = p; scale = s; color = c; }
    }

    static readonly BossSpec[] Bosses =
    {
        new BossSpec("Boss_Golem",  new Vector3(-8f, 0f, 12f), 2.0f, new Color(0.85f, 0.25f, 0.2f)),
        new BossSpec("Boss_Wraith", new Vector3( 0f, 0f, 16f), 1.6f, new Color(0.55f, 0.3f, 0.85f)),
        new BossSpec("Boss_Beast",  new Vector3( 9f, 0f, 10f), 2.4f, new Color(0.95f, 0.6f, 0.15f)),
    };

    [MenuItem("Tools/3D Boss Rush/Create Bosses")]
    public static void CreateBossesMenu()
    {
        var player = GameObject.Find("Player");
        CreateBosses(player ? player.transform : null);
    }

    static void CreateBosses(Transform player)
    {
        foreach (var spec in Bosses)
        {
            if (GameObject.Find(spec.name) != null) continue;

            // 플레이어와 같은 구조: 캡슐 몸통 + 앞방향 표시, 크기만 키움
            var boss = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            boss.name = spec.name;
            boss.transform.localScale = Vector3.one * spec.scale;
            boss.transform.position = spec.pos + Vector3.up * spec.scale; // 캡슐 높이 2 * scale → 바닥에 붙도록
            if (player != null)
            {
                Vector3 look = player.position - boss.transform.position;
                look.y = 0f;
                if (look.sqrMagnitude > 0.01f) boss.transform.rotation = Quaternion.LookRotation(look);
            }

            var mat = GetOrCreateMaterial(spec.name, spec.color);
            boss.GetComponent<MeshRenderer>().sharedMaterial = mat;

            var nose = GameObject.CreatePrimitive(PrimitiveType.Cube);
            nose.name = "Facing";
            Object.DestroyImmediate(nose.GetComponent<BoxCollider>());
            nose.transform.SetParent(boss.transform, false);
            nose.transform.localPosition = new Vector3(0f, 0.5f, 0.5f);
            nose.transform.localScale = new Vector3(0.3f, 0.2f, 0.3f);

            var bt = boss.AddComponent<BossTarget>();
            bt.bossName = spec.name.Replace("Boss_", "");
            bt.lockOffset = new Vector3(0f, 0.5f * spec.scale, 0f); // 몸통 위쪽(가슴) 높이

            Undo.RegisterCreatedObjectUndo(boss, "Create Boss");
        }
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
    }

    static Material GetOrCreateMaterial(string name, Color color)
    {
        const string folder = "Assets/Materials";
        if (!AssetDatabase.IsValidFolder(folder))
            AssetDatabase.CreateFolder("Assets", "Materials");

        string path = $"{folder}/{name}.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat != null) return mat;

        var shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        mat = new Material(shader);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }
}
