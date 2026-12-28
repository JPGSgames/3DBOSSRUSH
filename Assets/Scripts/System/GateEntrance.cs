using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 새 게임의 첫 컷신. 열린 문의 어둠 속에서 C가 걸어 나오고, 뒤에서 창살 문이 내리꽂혀 갇힙니다.
/// 닫힌 문을 어깨 너머로 한 번 돌아본 뒤, 앞을 보며 총을 드는 동작과 카메라가 끊기지 않고 총 컷신(GunIntroCutscene)으로 넘어갑니다.
/// C의 동작은 Tools/Blender/build_gate_walk.py로 만든 클립 두 개입니다.
///   GateWalk      걸어 나와 멈출 때까지. 플레이어 모델의 복사본이 재생
///   GunIntroLead  돌아보고 총을 들 때까지. 총 컷신의 모델이 재생하고, 끝 자세가 총 컷신의 첫 자세와 같음
/// 문 · 먼지 · 화면 흔들림 · 카메라는 여기서 움직입니다. 먼지가 움직여야 하므로 게임 시간은 흐르지만,
/// GameMenu가 컷신 화면이라 조작은 막혀 있습니다. 수치는 모두 임시 값입니다.
/// </summary>
[DefaultExecutionOrder(60)] // 의상 흔들림(CCostumeSprings, 100)보다 먼저 자세를 잡음
public class GateEntrance : MonoBehaviour
{
    public const string WalkPath = "Cutscenes/GateWalk", LeadPath = "Cutscenes/GunIntroLead";

    // ───────────── 시간 (초). 클립을 만든 표(Tools/Blender/gate_takes.py)와 같아야 함 ─────────────
    const float Slam = 3.00f;                 // 창살이 꽂히는 때
    const float GateCut = 2.30f;              // 꽂히는 창살을 보는 화면으로 바뀌는 때
    const float LookCut = 3.72f;              // 돌아보는 화면으로 바뀌는 때. 여기부터 총 컷신의 모델
    const float Warm = 0.70f;                 // 그 모델을 이만큼 먼저 움직여 둠 (화면이 바뀔 때 옷이 이미 흔들리고 있게)
    const float Join = 6.10f;                 // 총 컷신의 첫 프레임이 되는 때
    const float SwingFrom = 4.85f;            // 카메라가 총 컷신의 첫 구도로 돌아 들어가기 시작하는 때
    static readonly float[] Blinks = { 4.04f, 4.95f };
    static readonly float[] Steps = { 0.30f, 0.85f, 1.40f, 1.95f, 2.50f, 3.08f, 3.66f, 5.44f };   // 발이 닿는 때

    // ───────────── 창살 문 ─────────────
    const string GateName = "Cube.011";       // 신전 모델의 창살 문
    const float GateX = -62.78f;              // 문이 내려오는 자리 (월드 x). C는 여기서 +X로 걸어 나옴
    const float Raised = 6.5f;                // 처음에 들려 있는 높이 (m)
    const float FallAccel = 17.2f;            // 떨어지는 가속 (m/s²): 사슬이 풀려 무게로 떨어짐
    const float SlamAhead = 2.15f;            // 꽂히는 순간 C가 문에서 떨어진 거리 (m)

    const float FadeIn = 0.35f, SkipFade = 0.3f, Letterbox = 0.11f;

    const float StepVolume = 2.7f;            // 싸울 때는 작게 줄여 두는 발소리를 조용한 이 장면에서는 들리게
    const float WindVolume = 0.14f;           // 복도의 옅은 바람. 총 컷신으로 넘어가며 스러짐

    public static bool IsPlaying { get; private set; }

    Camera _cam;
    Action _onFinished;
    GunIntroCutscene _gun;                    // 뒤에 이어질 총 컷신. 모델은 미리 만들어 둠
    AnimationClip _walk, _lead;
    GameObject _model;                        // 걸어 나오는 C (플레이어 모델의 복사본)
    CCostumeSprings _springs, _gunSprings;
    Transform _hips, _gunHips, _gate;
    SkinnedMeshRenderer _gunFace;
    int _gunBlink;
    Vector3 _start, _hipsHome, _gateRest;
    Quaternion _gateTurn;
    Renderer[] _hidden, _gunRenderers;
    Vector3 _camPos;
    Quaternion _camRot;
    float _camFov, _camNear;
    float _time, _skipAt = -1f, _floor, _lastHips;
    int _step;
    bool _fromShot, _falling, _slammed, _warmed, _lookShot, _handed;
    readonly System.Random _random = new System.Random(11);
    float Rand(float a, float b) => a + (float)_random.NextDouble() * (b - a);

    static readonly int Reveal = Shader.PropertyToID("_GateReveal"), RevealFloor = Shader.PropertyToID("_GateRevealB");

    /// <summary>
    /// 컷신을 시작합니다. 총 컷신까지 다 끝나면 onFinished를 부릅니다. 에셋이나 문이 없으면 false를 돌려주고 아무것도 하지 않습니다.
    /// fromShot이면 앞의 발사 연출이 화면을 덮고 있으므로 페이드 인을 하지 않고, 연출이 끝날 때까지 클릭 건너뛰기를 막습니다.
    /// </summary>
    public static bool Play(Camera cam, Transform player, Action onFinished, bool fromShot = false)
    {
        if (!cam || !player) return false;
        var walk = LoadClip(WalkPath);
        var lead = LoadClip(LeadPath);
        var gate = GameObject.Find(GateName);
        var source = player.GetComponentInChildren<CCostumeSprings>(true);
        if (!walk || !lead || !gate || !source)
        {
            Debug.LogWarning($"[GateEntrance] 클립({walk}, {lead}), 문({gate}), 모델({source}) 가운데 없는 것이 있어 건너뜁니다.");
            return false;
        }
        var go = new GameObject("GateEntrance");
        var scene = go.AddComponent<GateEntrance>();
        scene._fromShot = fromShot;
        if (scene.Begin(cam, player, source, walk, lead, gate.transform, onFinished)) return true;
        Destroy(go);
        return false;
    }

    static AnimationClip LoadClip(string path)
    {
        AnimationClip clip = null;
        foreach (var c in Resources.LoadAll<AnimationClip>(path))
            if (!c.name.StartsWith("__preview__") && (clip == null || c.length > clip.length)) clip = c;
        return clip;
    }

    bool Begin(Camera cam, Transform player, CCostumeSprings source, AnimationClip walk, AnimationClip lead, Transform gate, Action onFinished)
    {
        _cam = cam;
        _camPos = cam.transform.position;
        _camRot = cam.transform.rotation;
        _camFov = cam.fieldOfView;
        _camNear = cam.nearClipPlane;
        var renderers = Array.FindAll(player.GetComponentsInChildren<Renderer>(), r => r.enabled);

        _gun = GunIntroCutscene.Prepare(cam, player, End);
        if (!_gun) return false;
        IsPlaying = true;
        _hidden = renderers;                  // 총 컷신이 이미 숨겨 둠. 되돌리는 것도 총 컷신이 하지만, 중간에 없어질 때를 대비해 들고 있음
        _walk = walk;
        _lead = lead;
        _onFinished = onFinished;
        _gate = gate;
        _gateRest = gate.position;
        _gateTurn = gate.rotation;
        _floor = ShockwaveFx.FloorAt(new Vector3(GateX + 3f, 0f, 0f), 0.7f);
        cam.nearClipPlane = 0.05f;

        MakeModel(source);
        PlaceModels();

        ShockwaveFx.KeepVisible = _model.transform;
        MoveGate();
        PoseWalk();
        UpdateCamera();
        return true;
    }

    /// <summary>플레이어 모델의 복사본: 재질 · 총 · 의상 설정이 그대로이고, 게임 조작 스크립트만 뗌</summary>
    void MakeModel(CCostumeSprings source)
    {
        var holder = new GameObject("Holder");
        holder.SetActive(false); // 떼어 낼 스크립트의 Awake가 돌지 않게
        foreach (var r in _hidden) r.enabled = true;  // 복사본은 보이게
        _model = Instantiate(source.gameObject, holder.transform);
        foreach (var r in _hidden) r.enabled = false;
        _model.name = "GateEntrance_C";
        for (int pass = 0; pass < 4; pass++) // 서로 필요로 하는 스크립트는 한 번에 떨어지지 않음
            foreach (var script in _model.GetComponentsInChildren<MonoBehaviour>(true))
                if (script && !(script is CCostumeSprings)) DestroyImmediate(script);
        foreach (var c in _model.GetComponentsInChildren<Collider>(true)) DestroyImmediate(c);
        // 빌드에서는 Animator가 있어야 SampleAnimation이 됨 (총 컷신과 같음). 꺼 두고 직접 샘플링함
        if (!_model.TryGetComponent<Animator>(out _)) _model.AddComponent<Animator>();
        foreach (var a in _model.GetComponentsInChildren<Animator>(true)) a.enabled = false;
        foreach (var r in _model.GetComponentsInChildren<SkinnedMeshRenderer>(true)) r.updateWhenOffscreen = true;
        _model.transform.localScale = source.transform.lossyScale;
        _springs = _model.GetComponent<CCostumeSprings>();
        _springs.simulate = true;
        _hips = Find(_model.transform, "hips");

        _model.transform.SetPositionAndRotation(Vector3.zero, Facing);
        _walk.SampleAnimation(_model, 0f);
        _hipsHome = _hips.localPosition;
        _walk.SampleAnimation(_model, Slam);
        // 꽂히는 순간 문에서 SlamAhead만큼 떨어지도록 출발 자리를 거꾸로 셈. 부츠 바닥은 모델의 원점보다 0.019 낮음
        _start = new Vector3(GateX + SlamAhead - _hips.position.x, _floor + 0.019f * _model.transform.localScale.y, 0f);
        _model.transform.position = _start;
        _model.transform.SetParent(null, true);
        Destroy(holder);
    }

    static readonly Quaternion Facing = Quaternion.LookRotation(Vector3.left); // 이 모델들의 앞은 -Z라서 +X를 봄

    /// <summary>총 컷신의 모델을 걸어 나온 C와 같은 크기로, 같은 자리에 겹쳐 놓음 (그 모델은 C보다 크게 만들어져 있음)</summary>
    void PlaceModels()
    {
        const float at = LookCut - 0.2f;
        Transform rig = _gun.Rig.transform;
        _gunHips = Find(rig, "hips");
        _gunFace = FindFace(_gun.Rig, out _gunBlink);
        _gunSprings = _gun.Rig.GetComponent<CCostumeSprings>();
        Transform head = Find(_model.transform, "head"), gunHead = Find(rig, "head");

        _walk.SampleAnimation(_model, at);
        _gun.Place(Vector3.zero, Facing, 1f);
        _lead.SampleAnimation(_gun.Rig, at - (LookCut - Warm));
        float size = Vector3.Distance(_hips.position, head.position) / Vector3.Distance(_gunHips.position, gunHead.position);
        _gun.Place(Vector3.zero, Facing, size);
        _gun.Place(_hips.position - _gunHips.position, Facing, size);

        _gunRenderers = _gun.Rig.GetComponentsInChildren<Renderer>();
        _gun.Rig.SetActive(false);
    }

    static Transform Find(Transform root, string name)
    {
        foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
        return null;
    }

    static SkinnedMeshRenderer FindFace(GameObject model, out int blink)
    {
        foreach (var r in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            if (r.sharedMesh && (blink = r.sharedMesh.GetBlendShapeIndex("blink")) >= 0) return r;
        blink = -1;
        return null;
    }

    void Update()
    {
        if (_handed) return;
        if (_time == 0f) Sfx.Play("Gate_Wind", WindVolume); // Begin 때는 아직 게임이 멈춰 있어 소리가 나지 않음
        _time += Mathf.Min(Time.deltaTime, 1f / 20f); // 순간적으로 끊겨도 장면을 건너뛰지 않게
        if (_skipAt < 0f && _time > (_fromShot ? 0.9f : 0.3f) && WantsSkip()) _skipAt = _time;
        if (_skipAt >= 0f ? _time >= _skipAt + SkipFade : _time >= Join) { HandOver(); return; }

        MoveGate();
        if (_time >= LookCut - Warm) PoseLead();
        if (_time < LookCut) PoseWalk();
        while (_step < Steps.Length && _time >= Steps[_step])
        {
            float inside = Mathf.Clamp01((2f - Steps[_step]) / 1.6f);   // 복도 안에서는 멀고 작게
            Sfx.Play("Step_Walk", StepVolume * Mathf.Lerp(1f, 0.55f, inside), 0.96f);
            _step++;
        }
    }

    void LateUpdate() { if (!_handed) UpdateCamera(); }

    static bool WantsSkip()
    {
        var kb = Keyboard.current;
        if (kb != null && (kb.escapeKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame))
            return true;
        var mouse = Mouse.current;
        return mouse != null && mouse.leftButton.wasPressedThisFrame;
    }

    // ───────────── C ─────────────

    /// <summary>걸어 나와 멈출 때까지</summary>
    void PoseWalk()
    {
        _walk.SampleAnimation(_model, Mathf.Min(_time, _walk.length));
        // 클립의 골반에 든 앞으로 간 거리를 모델 뿌리로 옮김: 의상이 걷는 속도의 바람과 관성을 받게
        Vector3 travel = Vector3.right * _hips.parent.TransformVector(_hips.localPosition - _hipsHome).x;
        _model.transform.position = _start + travel;
        _hips.position -= travel;
        _springs.breeze = Breeze();

        // 어둠에서 걸어 나옴: 햇빛이 위에서 비스듬히 들어와 부츠부터 드러나고 모자가 마지막 (Toon.shader의 GateReveal)
        Shader.SetGlobalVector(Reveal, new Vector4(GateX - 0.15f, 0.80f, 0.16f, 1f));
        Shader.SetGlobalVector(RevealFloor, new Vector4(_floor, 0.085f, 3.4f, 0f));
    }

    /// <summary>닫힌 문을 돌아보고 총을 들 때까지. 화면이 바뀌기 전 Warm초 동안은 보이지 않게 움직여 둠</summary>
    void PoseLead()
    {
        if (!_warmed)
        {
            _warmed = true;
            _gun.Rig.SetActive(true);
            foreach (var r in _gunRenderers) if (r) r.forceRenderingOff = true;
            _lastHips = float.NaN;
        }
        if (!_lookShot && _time >= LookCut) ShowGunModel();

        _lead.SampleAnimation(_gun.Rig, Mathf.Min(_time - (LookCut - Warm), _lead.length));
        float x = _gunHips.position.x, dt = Mathf.Max(Time.deltaTime, 1e-4f), speed = float.IsNaN(_lastHips) ? 0f : (x - _lastHips) / dt;
        _lastHips = x;
        // 뿌리는 제자리라서, 걸으며 받는 바람은 따로 더함. 총을 드는 동안 총 컷신의 바람으로 넘어감
        _gun.Wind(Smooth(5.0f, Join, _time), Breeze() + Vector3.left * Mathf.Clamp(speed, 0f, 3f));
        Blink();
    }

    void ShowGunModel()
    {
        _lookShot = true;
        _warmed = true;
        _gun.Rig.SetActive(true);
        foreach (var r in _gunRenderers) if (r) r.forceRenderingOff = false;
        _model.SetActive(false);
        ShockwaveFx.KeepVisible = _gun.Rig.transform;
        Shader.SetGlobalVector(Reveal, Vector4.zero);
    }

    void Blink()
    {
        if (!_gunFace) return;
        float shut = 0f;
        foreach (float at in Blinks)
        {
            float t = _time - at;
            shut = Mathf.Max(shut, Mathf.SmoothStep(0f, 1f, t / 0.055f) * (1f - Mathf.SmoothStep(0f, 1f, (t - 0.085f) / 0.09f)));
        }
        _gunFace.SetBlendShapeWeight(_gunBlink, shut * 100f);
    }

    /// <summary>문으로 드나드는 약한 바람. 창살이 꽂히면 밀려난 바람이 뒤에서 옷을 앞으로 날림</summary>
    Vector3 Breeze()
    {
        float gust = _time > Slam ? 7f * Mathf.Exp(-(_time - Slam) * 3.6f) * Mathf.Clamp01((_time - Slam) / 0.08f) : 0f;
        float n = _time * 0.9f;
        return new Vector3(gust - 0.9f * Mathf.PerlinNoise(n, 3.1f), 0f, 1.8f * (Mathf.PerlinNoise(n, 8.7f) - 0.5f));
    }

    // ───────────── 창살 문 ─────────────

    void MoveGate()
    {
        float since = _time - Slam, rattle = since > 0f ? Mathf.Exp(-6f * since) * Mathf.Sin(41f * since) : 0f;
        _gate.SetPositionAndRotation(_gateRest + Vector3.up * GateHeight(_time) + Vector3.right * (rattle * 0.03f), Quaternion.Euler(rattle * 0.35f, 0f, 0f) * _gateTurn);
        if (!_falling && _time >= Slam - FallTime) { _falling = true; Sfx.Play("Gate_Fall"); }
        if (!_slammed && _time >= Slam) { _slammed = true; Sfx.Play("Gate_Slam"); Dust(); }
    }

    static readonly float FallTime = Mathf.Sqrt(2f * Raised / FallAccel);

    static float GateHeight(float t)
    {
        float since = t - Slam;
        if (since >= 0f) return -0.20f * Mathf.Exp(-10f * since) * Mathf.Sin(31f * since);   // 바닥에 박혔다가 되밀림
        float fell = since + FallTime;
        return fell <= 0f ? Raised : Mathf.Max(0f, Raised - FallAccel * 0.5f * fell * fell);
    }

    void Dust()
    {
        for (int i = 0; i < 46; i++)
        {
            float z = Rand(-8f, 8f), side = Rand(0f, 1f) < 0.72f ? 1f : -1f;
            ShockwaveFx.Puff(new Vector3(GateX + side * Rand(0f, 0.5f), _floor, z), new Vector3(side * Rand(1.5f, 7.5f), Rand(0.1f, 1.1f), z * 0.12f + Rand(-1f, 1f)), Rand(0.7f, 1.7f), Rand(0.7f, 1.7f));
        }
        for (int i = 0; i < 60; i++)
            ShockwaveFx.Pebble(new Vector3(GateX + Rand(-0.2f, 0.4f), _floor, Rand(-7.6f, 7.6f)), new Vector3(Rand(0.5f, 6f), Rand(1.5f, 6.5f), Rand(-1.5f, 1.5f)), Rand(0.02f, 0.075f));
        for (int i = 0; i < 26; i++)   // 문틀 위에서 떨어지는 부스러기
        {
            float z = Rand(-6f, 6f);
            ShockwaveFx.Pebble(new Vector3(GateX + Rand(0.3f, 1.1f), _floor + Mathf.Lerp(12.6f, 9f, Mathf.Abs(z) / 6f), z), new Vector3(Rand(-0.2f, 0.6f), Rand(-3f, 0.5f), 0f), Rand(0.03f, 0.09f));
        }
    }

    // ───────────── 카메라 ─────────────

    Vector3 At(float ahead, float left, float up) => new Vector3(GateX + ahead, _floor + up, left);     // 문 가운데 바닥에서 앞 · 왼쪽 · 위 (C 기준)
    static float Smooth(float a, float b, float t) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, t));

    void UpdateCamera()
    {
        float t = _time, swing = 0f, roll = 0f;
        Vector3 pos, look;
        float fov;
        if (t < GateCut)          // 큰 문 한가운데서 걸어 나오는 C에게 다가감
        {
            float k = Smooth(-0.8f, 2.8f, t);
            pos = At(Mathf.Lerp(11.2f, 5.9f, k), 0f, Mathf.Lerp(1.15f, 1.25f, k));
            look = At(0f, 0f, Mathf.Lerp(3.5f, 1.75f, k));
            fov = 56f;
        }
        else if (t < LookCut)     // 발 바로 뒤에 꽂히는 창살
        {
            pos = At(Mathf.Lerp(4.25f, 4.15f, Smooth(GateCut, LookCut, t)), 0.62f, 0.30f);
            look = At(0f, -0.12f, 0.47f);
            fov = 33f;
        }
        else                      // 돌아보는 C. 앞으로 고개를 돌리면 카메라도 총 든 쪽으로 돌아 들어가 총 컷신의 첫 구도가 됨
        {
            float k = Smooth(LookCut, 5.9f, t);
            Vector3 body = _gunHips.position;
            pos = new Vector3(body.x + Mathf.Lerp(1.95f, 1.80f, k), _floor + 1.40f, Mathf.Lerp(1.25f, 1.12f, k));
            look = new Vector3(body.x - 0.05f, _floor + 1.36f, 0.02f);
            fov = 33f;
            float s = Mathf.InverseLerp(SwingFrom, Join, t);
            swing = s * s * s * (s * (6f * s - 15f) + 10f);
            if (swing > 0f && _gun.ShotAt(t - Join, out var gunPos, out var gunRot, out var gunFov))
            {
                // 직선으로 가면 C에게 바짝 붙으므로 C를 가운데 두고 돎
                Vector3 a = pos - body, b = gunPos - body, forward = gunRot * Vector3.forward;
                float turn = Mathf.LerpUnclamped(Mathf.Atan2(a.z, a.x), Mathf.Atan2(b.z, b.x), swing);
                float far = Mathf.Lerp(new Vector2(a.x, a.z).magnitude, new Vector2(b.x, b.z).magnitude, swing);
                pos = new Vector3(body.x + Mathf.Cos(turn) * far, Mathf.Lerp(pos.y, gunPos.y, swing), body.z + Mathf.Sin(turn) * far);
                look = Vector3.Lerp(look, gunPos + forward * Vector3.Dot(body - gunPos, forward), swing);
                fov = Mathf.Lerp(fov, gunFov, swing);
                roll = Vector3.SignedAngle(Quaternion.LookRotation(forward) * Vector3.up, gunRot * Vector3.up, forward) * swing;
            }
        }
        // 손에 든 카메라처럼 아주 조금 떠 있음
        float n = t * 0.55f;
        Vector3 shake = GameSettings.ScreenShake * (new Vector3(Mathf.PerlinNoise(n, 1.7f) - 0.5f, Mathf.PerlinNoise(n, 5.3f) - 0.5f, 0f) * 0.5f + Kick(t - Slam)) * (1f - swing);
        _cam.transform.SetPositionAndRotation(pos + Vector3.up * (shake.x * -0.012f), Quaternion.LookRotation(look - pos, Vector3.up) * Quaternion.Euler(shake.x, shake.y, shake.z + roll));
        _cam.fieldOfView = fov;
    }

    /// <summary>땅이 울린 화면: 첫 순간 아래로 홱 꺾였다가, 좌우로 기울며 잦아듦 (도)</summary>
    static Vector3 Kick(float t)
    {
        if (t < 0f || t > 1.4f) return Vector3.zero;
        float fast = Mathf.Exp(-9f * t), slow = Mathf.Exp(-3.6f * t);
        return new Vector3(
            3.0f * fast * Mathf.Cos(52f * t) + 0.8f * slow * Mathf.Sin(31f * t),
            1.0f * slow * Mathf.Sin(37f * t + 0.6f),
            4.6f * slow * Mathf.Sin(27f * t + 0.3f));
    }

    // ───────────── 넘기고 끝내기 ─────────────

    /// <summary>총 컷신으로 넘김. 끝까지 봤으면 끊지 않고 첫 프레임부터, 건너뛰었으면 검은 화면에서 밝아지며 시작</summary>
    void HandOver()
    {
        _handed = true;
        bool skipped = _skipAt >= 0f;
        ShowGunModel();
        _gate.SetPositionAndRotation(_gateRest, _gateTurn);
        if (skipped)
        {
            ShockwaveFx.Clear();
            Sfx.Stop("Gate_Fall");
            Sfx.Stop("Gate_Wind", 0.3f);
            Sfx.Stop("Gate_Slam", 0.3f);
            if (_gunFace) _gunFace.SetBlendShapeWeight(_gunBlink, 0f);
        }
        _gun.Go(!skipped);
    }

    /// <summary>총 컷신까지 다 끝남: 원래대로 돌려놓고 다음으로</summary>
    void End()
    {
        Restore();
        Sfx.Stop("Gate_Wind", 0.4f);
        var next = _onFinished;
        _onFinished = null;
        Destroy(gameObject);
        next?.Invoke();
    }

    void Restore()
    {
        if (!IsPlaying) return;
        IsPlaying = false;
        Shader.SetGlobalVector(Reveal, Vector4.zero);
        if (_gate) _gate.SetPositionAndRotation(_gateRest, _gateTurn);
        if (_model) Destroy(_model);
        foreach (var r in _hidden) if (r) r.enabled = true;
        ShockwaveFx.KeepVisible = null;
        ShockwaveFx.Clear();
        if (!_cam) return;
        _cam.transform.SetPositionAndRotation(_camPos, _camRot);
        _cam.fieldOfView = _camFov;
        _cam.nearClipPlane = _camNear;
    }

    void OnDestroy() => Restore();

    void OnGUI()
    {
        if (_handed) return; // 총 컷신이 이어서 그림
        GUI.depth = -50;
        float w = Screen.width, h = Screen.height, bar = h * Letterbox * Mathf.Clamp01(_time / 0.5f);
        UiTheme.Fill(new Rect(0f, 0f, w, bar), Color.black);
        UiTheme.Fill(new Rect(0f, h - bar, w, bar), Color.black);
        float fade = Mathf.Max(_fromShot ? 0f : 1f - Mathf.Clamp01(_time / FadeIn), _skipAt >= 0f ? Mathf.Clamp01((_time - _skipAt) / SkipFade) : 0f);
        if (fade > 0f) UiTheme.Fill(new Rect(0f, 0f, w, h), new Color(0f, 0f, 0f, fade));
        if (_skipAt >= 0f || _fromShot && _time < 0.9f) return;
        float label = Mathf.Max(bar, h * 0.07f);
        UiTheme.SkipHint(new Rect(0f, h - label, w - h * 0.04f, label), h / 720f);
    }
}
