using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 메뉴: Tools > 3D Boss Rush > Build Gimmick Test Map
/// 플랫포머 기믹을 만들며 시험하는 임시 맵을 새 씬 Assets/Scenes/GimmickTest.unity에 만듭니다.
/// SampleScene을 복사한 것이라 플레이어 · 카메라 · UI는 그대로이고, SampleScene은 건드리지 않습니다.
/// 신전에서 멀리 떨어진 곳(x = -400)에 하늘이 트인 발판들을 놓고, 지렁이는 꺼 둡니다.
/// 이미 GimmickTest 씬이 있으면 물어본 뒤 지우고 다시 만듭니다. 크기는 모두 임시 값입니다.
///
///   앞(+Z): 점프 간격 2 · 3 · 4 · 5 m   오른쪽(+X): 턱 높이 0.3 · 1 · 1.5 · 2 m
///   왼쪽(−X): 그래플링훅              뒤(−Z): 기믹을 놓아 보는 빈 공터 40 × 40 m
///   공터 너머: 표적 스위치로 여는 문, 밧줄을 쏴서 떨어뜨리는 다리
///   그 밖: 움직이는 발판(+X 끝), 시간제 버튼 문(오른쪽 앞), 점프 패드(왼쪽 앞), 색 순서 맞추기(오른쪽 뒤)
/// </summary>
public static class GimmickTestMapBuilder
{
    const string SourceScene = "Assets/Scenes/SampleScene.unity";
    const string ScenePath = "Assets/Scenes/GimmickTest.unity";
    static readonly Vector3 Origin = new Vector3(-400f, 0f, 0f); // 가운데 발판의 윗면 가운데

    static Transform _root;
    static Material _floor, _block, _trim, _target, _white;

    [MenuItem("Tools/3D Boss Rush/Build Gimmick Test Map")]
    public static void Build()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning("Play를 끈 상태에서 실행해 주세요.");
            return;
        }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        if (File.Exists(ScenePath) && !EditorUtility.DisplayDialog("테스트 맵 다시 만들기",
                "이미 있는 GimmickTest 씬을 지우고 다시 만듭니다. 그 씬에서 따로 놓은 것은 사라집니다. 계속할까요?", "다시 만들기", "취소"))
            return;

        AssetDatabase.DeleteAsset(ScenePath);
        if (!AssetDatabase.CopyAsset(SourceScene, ScenePath))
        {
            Debug.LogError("SampleScene을 복사하지 못했습니다: " + SourceScene);
            return;
        }
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        _floor = Mat(new Color(0.55f, 0.57f, 0.62f));
        _block = Mat(new Color(0.85f, 0.55f, 0.25f));
        _trim = Mat(new Color(0.25f, 0.75f, 0.8f));
        _target = Mat(new Color(0.9f, 0.2f, 0.2f));
        _white = Mat(new Color(0.95f, 0.95f, 0.92f));
        _root = new GameObject("GimmickTestMap").transform;

        BuildMap();

        var boss = Object.FindFirstObjectByType<WormBoss>(FindObjectsInactive.Include);
        if (boss != null)
        {
            var bossRoot = PrefabUtility.GetOutermostPrefabInstanceRoot(boss.gameObject) ?? boss.gameObject;
            bossRoot.SetActive(false);
        }

        PlacePlayer();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log($"기믹 테스트 맵 생성 완료 ({ScenePath}). 재생해서 확인해 주세요.");
    }

    static void BuildMap()
    {
        // 가운데 발판 (x -15 ~ 15, z -15 ~ 15)
        Floor("Hub", -15, 15, -15, 15, 0);

        // 뒤: 빈 공터
        Floor("Sandbox", -20, 20, -55, -15, 0);
        Label("SANDBOX", 0, 3, -16, 180);

        BuildSwitchLane();
        BuildRopeLane();
        BuildMovingLane();
        BuildTimedRoom();
        BuildJumpPadArea();
        BuildSequenceRoom();

        // 앞: 점프 간격
        float z = 15f;
        foreach (float gap in new[] { 2f, 3f, 4f, 5f })
        {
            z += gap;
            Floor($"Jump_{gap}m", -4, 4, z, z + 6, 0);
            Label($"{gap} m", 0, 2.5f, z + 3, 0);
            z += 6f;
        }
        Label("JUMP", 0, 3, 14, 0);

        // 오른쪽: 턱 높이
        Floor("StepArea", 15, 39, -15, 15, 0);
        float[] heights = { 0.3f, 1f, 1.5f, 2f };
        for (int i = 0; i < heights.Length; i++)
        {
            float cz = -9f + i * 6f;
            Box($"Step_{heights[i]}m", 26, 34, 0, heights[i], cz - 2f, cz + 2f, _block);
            Label($"{heights[i]} m", 25, heights[i] + 1.2f, cz, 90);
        }
        Label("STEPS", 16, 3, 0, 90);

        // 왼쪽: 그래플링훅 (16 m 떨어진 6 m 높이 발판)
        Floor("GrappleIsland", -43, -31, -8, 8, 6);
        Box("GrapplePost", -32.3f, -31.7f, 6, 10, -0.3f, 0.3f, _trim);
        var point = new GameObject("GrapplePoint");
        point.transform.SetParent(_root, false);
        point.transform.position = Origin + new Vector3(-31f, 10.3f, 0f);
        var ring = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        ring.name = "Ring";
        Object.DestroyImmediate(ring.GetComponent<Collider>());
        ring.transform.SetParent(point.transform, false);
        ring.transform.localScale = Vector3.one * 0.8f;
        ring.GetComponent<Renderer>().sharedMaterial = _trim;
        var landing = new GameObject("Landing").transform;
        landing.SetParent(point.transform, false);
        landing.position = Origin + new Vector3(-36f, 6f, 0f);
        point.AddComponent<GrapplePoint>().landing = landing;
        Label("GRAPPLE (G)", -14, 3, 0, -90);

        // 떨어지면 가운데로
        var spawn = new GameObject("PlayerStart").transform;
        spawn.SetParent(_root, false);
        spawn.position = Origin;
        _root.gameObject.AddComponent<FallRespawn>().spawn = spawn;
    }

    /// <summary>공터 뒤 왼쪽: 문 옆의 표적을 쏘면 문이 올라가 열림</summary>
    static void BuildSwitchLane()
    {
        Floor("SwitchLane", -14, -6, -75, -55, 0);
        Box("SwitchLane_WallL", -15, -14, 0, 4, -75, -55, _floor);
        Box("SwitchLane_WallR", -6, -5, 0, 4, -75, -55, _floor);
        var door = Box("SwitchDoor", -14, -6, 0, 4, -58, -57, _block).AddComponent<GimmickDoor>();

        Box("TargetPost", -3.2f, -2.8f, 0, 3, -55, -54.6f, _floor);
        var target = Bullseye("SwitchTarget", new Vector3(-3f, 3.6f, -54.8f), 0f, _target);
        target.receivers = new GimmickReceiver[] { door };
        Label("SHOOT TARGET", -10, 5, -54, 180);
    }

    /// <summary>공터 뒤 오른쪽: 10 m 틈 위에 매달린 발판. 밧줄을 쏘면 떨어져 다리가 됨</summary>
    static void BuildRopeLane()
    {
        const float hang = 6f; // 매달린 높이
        Floor("RopeLane_Far", 6, 14, -75, -65, 0);
        var bridge = Box("DropBridge", 6, 14, hang - 1f, hang, -65, -55, _block).AddComponent<DropPlatform>();
        bridge.dropHeight = hang;

        Box("RopePost_L", 4.8f, 5.4f, -1, 12, -60.3f, -59.7f, _floor);
        Box("RopePost_R", 14.6f, 15.2f, -1, 12, -60.3f, -59.7f, _floor);
        Box("RopeBeam", 4.8f, 15.2f, 12, 12.6f, -60.3f, -59.7f, _floor);

        // 밧줄: 가늘게 보이지만 맞히기 쉽게 충돌체는 더 굵게
        var rope = Box("Rope", 9.9f, 10.1f, hang, 12, -60.1f, -59.9f, _target);
        var box = rope.GetComponent<BoxCollider>();
        box.size = new Vector3(3f, 1f, 3f);
        var target = rope.AddComponent<ShootTarget>();
        target.receivers = new GimmickReceiver[] { bridge };
        target.vanishOnShot = true;
        Label("SHOOT ROPE", 10, 3, -54, 180);
    }

    /// <summary>턱 높이 구역 너머(+X): 표적으로 켜고 끄는 움직이는 발판을 타고 섬으로 감</summary>
    static void BuildMovingLane()
    {
        Floor("MovingIsland", 57, 65, -4, 4, 0);
        var platform = Box("MovingPlatform", 39, 45, -0.5f, 0, -3, 3, _trim).AddComponent<MovingPlatform>();
        platform.travel = new Vector3(12f, 0f, 0f);

        Box("MovingPost", 37.8f, 38.2f, 0, 2, 5, 5.4f, _floor);
        var target = Bullseye("MovingTarget", new Vector3(38f, 2.6f, 5.2f), 90f, _target);
        target.receivers = new GimmickReceiver[] { platform };
        Label("MOVING", 38, 4.2f, 5, 90);
    }

    /// <summary>오른쪽 앞: 시간제 버튼. 벽 뒤에서는 표적이 안 보여, 쏘고 나서 4.5초 안에 문까지 달려야 함</summary>
    static void BuildTimedRoom()
    {
        Floor("TimedArea", 12, 35, 15, 45, 0);
        Box("Timed_WallL", 19, 20, 0, 4, 19, 45, _floor);
        Box("Timed_WallR", 28, 29, 0, 4, 19, 45, _floor);
        var door = Box("TimedDoor", 20, 28, 0, 4, 40, 41, _block).AddComponent<GimmickDoor>();

        Box("TimedPost", 13.8f, 14.2f, 0, 2, 18, 18.4f, _floor);
        var target = Bullseye("TimedTarget", new Vector3(14f, 2.6f, 18.2f), 90f, _target);
        target.receivers = new GimmickReceiver[] { door };
        target.duration = 4.5f;
        Label("TIMED", 14, 4.2f, 18, 0);
    }

    /// <summary>왼쪽 앞: 점프 패드를 밟고 5 m 높이 발판에 오름</summary>
    static void BuildJumpPadArea()
    {
        Floor("JumpPadArea", -39, -12, 15, 39, 0);
        Floor("HighLedge", -39, -29, 27, 39, 5);
        Box("JumpPad", -26, -23, 0, 0.15f, 31.5f, 34.5f, _trim).AddComponent<JumpPad>();
        Label("JUMP PAD", -20, 3, 33, -90);
    }

    /// <summary>오른쪽 뒤: 책의 글을 보고 색 표적 셋(초록 → 빨강 → 파랑)을 순서대로 쏘면 문이 열림</summary>
    static void BuildSequenceRoom()
    {
        Floor("SequenceRoom", 20, 44, -45, -15, 0);
        Floor("SequenceGoal", 28, 36, -65, -45, 0);
        Box("Seq_WallL", 27, 28, 0, 4, -65, -45, _floor);
        Box("Seq_WallR", 36, 37, 0, 4, -65, -45, _floor);
        var door = Box("SequenceDoor", 28, 36, 0, 4, -49, -48, _block).AddComponent<GimmickDoor>();

        Box("BookStand", 23.6f, 24.4f, 0, 1, -20.4f, -19.6f, _floor);
        var book = Box("Book", 23.6f, 24.4f, 1, 1.15f, -20.3f, -19.7f, _block).AddComponent<ReadableNote>();
        book.body = "첫 번째 날, 오늘은 일찍 일어나서 밥을 먹고 학교에 갔는데 신호등이 초록불이라 바로 건너서 좋았다. 학교 가기 싫다.\n\n"
                    + "두 번째 날, 오늘은 늦게 일어나서 밥을 안 먹고 학교에 뛰어 갔는데 신호등이 빨간불이라 너무 화가 났다. 학교를 제 시간에 들어가지 못해서 혼이 났다.\n\n"
                    + "세 번째 날, 오늘은 일찍 일어나서 밥을 먹고 학교에 갔는데 신호등이 파란불이라 바로 건넜다. 학교 가기 싫다.";
        Label("BOOK (E)", 24, 2.3f, -20, 180);

        // 자리 순서는 정답 순서와 다르게 둠
        var red = ColorTarget("빨강", -22, new Color(0.9f, 0.12f, 0.1f));
        var blue = ColorTarget("파랑", -30, new Color(0.1f, 0.35f, 0.95f));
        var green = ColorTarget("초록", -38, new Color(0.1f, 0.75f, 0.2f));
        var puzzle = new GameObject("SequencePuzzle").AddComponent<SequencePuzzle>();
        puzzle.transform.SetParent(_root, false);
        puzzle.order = new[] { green, red, blue };
        puzzle.receivers = new GimmickReceiver[] { door };
    }

    static ShootTarget ColorTarget(string name, float z, Color color)
    {
        Box("ColorPost_" + name, 41.8f, 42.2f, 0, 2, z - 0.2f, z + 0.2f, _floor);
        // 맞혀도 색이 안 바뀌고, 순서를 다 맞히면 퍼즐이 전체를 연두색으로 칠함
        var target = Bullseye("Color_" + name, new Vector3(42f, 2.6f, z), 90f, Mat(color));
        target.puzzleOnly = true;
        Label(name, 42, 4f, z, 90);
        return target;
    }

    /// <summary>
    /// 둥근 과녁(지름 1.2 m): 색 고리와 흰 고리를 번갈아 겹친 원판. yaw 0이면 ±Z, 90이면 ±X 쪽에서 보이며 앞뒤 모양이 같음.
    /// 총알은 바깥의 네모 충돌체 하나로 받음. 켜지면 색 고리의 색이 바뀜
    /// </summary>
    static ShootTarget Bullseye(string name, Vector3 at, float yaw, Material color)
    {
        var go = new GameObject(name);
        go.transform.SetParent(_root, false);
        go.transform.SetPositionAndRotation(Origin + at, Quaternion.Euler(0f, yaw, 0f));
        go.AddComponent<BoxCollider>().size = new Vector3(1.2f, 1.2f, 0.3f);

        var tinted = new System.Collections.Generic.List<Renderer>();
        float[] diameters = { 1.2f, 0.96f, 0.72f, 0.48f, 0.24f };
        for (int i = 0; i < diameters.Length; i++)
        {
            bool white = i % 2 == 1;
            var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            disc.name = "Ring" + i;
            Object.DestroyImmediate(disc.GetComponent<Collider>());
            disc.transform.SetParent(go.transform, false);
            disc.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            // 안쪽 원판일수록 조금 더 두꺼워 앞뒤로 튀어나와 겹치지 않음 (원기둥 높이는 2라 반으로 줌)
            disc.transform.localScale = new Vector3(diameters[i], (0.1f + 0.02f * i) / 2f, diameters[i]);
            var renderer = disc.GetComponent<Renderer>();
            renderer.sharedMaterial = white ? _white : color;
            if (!white) tinted.Add(renderer);
        }

        var target = go.AddComponent<ShootTarget>();
        target.tinted = tinted.ToArray();
        return target;
    }

    /// <summary>윗면 높이가 top인 두께 1 m 발판</summary>
    static void Floor(string name, float x0, float x1, float z0, float z1, float top)
        => Box(name, x0, x1, top - 1f, top, z0, z1, _floor);

    static GameObject Box(string name, float x0, float x1, float y0, float y1, float z0, float z1, Material material)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(_root, false);
        go.transform.position = Origin + new Vector3((x0 + x1) / 2f, (y0 + y1) / 2f, (z0 + z1) / 2f);
        go.transform.localScale = new Vector3(x1 - x0, y1 - y0, z1 - z0);
        go.GetComponent<Renderer>().sharedMaterial = material;
        return go;
    }

    static void Label(string text, float x, float y, float z, float yaw)
    {
        var go = new GameObject("Label_" + text);
        go.transform.SetParent(_root, false);
        go.transform.SetPositionAndRotation(Origin + new Vector3(x, y, z), Quaternion.Euler(0f, yaw, 0f));
        var mesh = go.AddComponent<TextMesh>();
        mesh.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        mesh.text = text;
        mesh.anchor = TextAnchor.MiddleCenter;
        mesh.fontSize = 64;
        mesh.characterSize = 0.12f;
        mesh.color = Color.white;
        go.GetComponent<MeshRenderer>().sharedMaterial = mesh.font.material;
    }

    static Material Mat(Color color)
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Smoothness", 0.1f);
        return m;
    }

    static void PlacePlayer()
    {
        var mover = Object.FindFirstObjectByType<SimplePlayerMover>();
        if (mover == null)
        {
            Debug.LogWarning("플레이어(SimplePlayerMover)를 찾지 못해 시작 위치를 옮기지 못했습니다.");
            return;
        }
        mover.transform.SetPositionAndRotation(Origin + Vector3.up * 1.1f, Quaternion.identity);
        var orbit = Object.FindFirstObjectByType<PlayerOrbitCamera>();
        if (orbit != null)
        {
            orbit.yaw = 0f;
            EditorUtility.SetDirty(orbit);
        }
        EditorUtility.SetDirty(mover);
    }
}
