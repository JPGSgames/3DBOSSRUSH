using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 새 게임 시작 시 Resources/Cutscenes/GunIntro.fbx 애니메이션을 컷신으로 재생합니다.
/// 플레이어 모델 자리에 컷신용 모델을 띄우고 메인 카메라로 연출한 뒤, 끝나면 원래대로 돌려놓고 onFinished를 호출합니다.
/// 게임은 멈춘 상태(timeScale 0)이므로 시간은 모두 unscaledDeltaTime으로 계산합니다.
/// 새 게임에서는 문 컷신(GateEntrance)이 이 모델로 앞 동작을 먼저 보여 주고, 끊지 않고 첫 프레임으로 넘어옵니다(Prepare → Go).
/// </summary>
public class GunIntroCutscene : MonoBehaviour
{
    public const string ResourcePath = "Cutscenes/GunIntro";

    const float FadeInTime = 0.4f;   // 시작 페이드 인
    float PreRoll => _shot ? _shot.preRoll : 0.35f;   // 첫 프레임에서 잠깐 멈춤
    // 마지막 포즈 유지. 클립 끝에 숨 쉬는 유지 구간(LiveHold)이 들어 있어서 그만큼 멈춘 채 기다리는 시간을 줄임
    float HoldTime => Mathf.Max(0f, (_shot ? _shot.hold : 0.9f) - LiveHold);
    const float LiveHold = 22f / 24f; // GunIntro.fbx의 57~78프레임 (Tools/Blender/build_gun_intro.py)
    float Letterbox => _shot ? _shot.letterbox : 0.11f;
    const float FadeOutTime = 0.4f;  // 끝 페이드 아웃
    const float ReturnFadeTime = 0.45f; // 게임 화면으로 돌아온 뒤 페이드 인

    public static bool IsPlaying { get; private set; }

    GameObject _rig;
    GunIntroCameraShot _shot; // 씬에 있으면 그 카메라 연출을 따름
    CCostumeSprings _springs;
    float _breeze;
    AnimationClip _clip;
    Camera _cam;
    Action _onFinished;
    Renderer[] _hiddenRenderers;

    Vector3 _camPos;
    Quaternion _camRot;
    float _camFov;

    Transform _head, _eyeL, _eyeR;
    Renderer _gun;
    GunIntroSpinArc _arc; // 총을 돌리는 가장 빠른 순간의 호 궤적
    GunIntroSmear _smear; // 빨리 도는 동안 총구 쪽이 늦게 끌려오며 휨
    float _height = 1.6f;
    Vector3 _smoothLook;

    // 좌우 반전: 캐릭터가 서 있는 세로 면(캐릭터 오른쪽이 법선)을 거울로 삼아 모델과 카메라를 함께 뒤집음
    bool _mirror;
    Vector3 _mirrorOrigin, _mirrorNormal;
    Quaternion _homeTurn;
    Vector3 _homeScale;

    float _time;
    float _skipAt = -1f;
    bool _done;
    float _returnFade = -1f;
    Texture2D _black;

    bool _waiting;                      // 앞의 컷신이 이 모델과 카메라를 대신 움직이는 중
    Matrix4x4 _moved = Matrix4x4.identity; // 다른 자리에서 할 때: 씬에 놓은 카메라도 모델과 함께 옮기고 줄임
    Quaternion _turned = Quaternion.identity;
    float _flutter;

    bool _fromShot; // 메인메뉴의 발사 연출에 이어서 시작: 검은 화면 없이 바로 보임

    /// <summary>
    /// 컷신을 시작합니다. 에셋이 없으면 false를 돌려주고 아무것도 하지 않습니다.
    /// fromShot이면 앞의 발사 연출이 화면을 덮고 있으므로 페이드 인을 하지 않고, 연출이 끝날 때까지 클릭 건너뛰기를 막습니다.
    /// </summary>
    public static bool Play(Camera cam, Transform player, Action onFinished, bool fromShot = false)
    {
        var cs = Create(cam, player, onFinished);
        if (!cs) return false;
        cs._fromShot = fromShot;
        return true;
    }

    static bool Load(out GameObject prefab, out AnimationClip clip)
    {
        prefab = Resources.Load<GameObject>(ResourcePath);
        clip = null;
        foreach (var c in Resources.LoadAll<AnimationClip>(ResourcePath))
            if (!c.name.StartsWith("__preview__") && (clip == null || c.length > clip.length)) clip = c;
        if (prefab && clip) return true;
        Debug.LogWarning($"[GunIntroCutscene] Resources/{ResourcePath} 에셋을 찾지 못해 컷신을 건너뜁니다.");
        return false;
    }

    /// <summary>총이 도는 궤적은 클립을 수백 번 재생해 봐야 구해져서, 새 게임을 누를 때 멈칫하지 않게 미리 구해 둠 (로딩 화면)</summary>
    public static void Warm()
    {
        if (!Load(out var prefab, out var clip)) return;
        var rig = Instantiate(prefab);
        try
        {
            // 빌드에서는 Animator가 있어야 SampleAnimation이 됨
            if (!rig.TryGetComponent<Animator>(out var animator)) animator = rig.AddComponent<Animator>();
            animator.enabled = false;
            GunIntroSpinArc.Warm(rig, clip);
            GunIntroSmear.Warm(rig, clip);
        }
        finally
        {
            rig.SetActive(false); // 이번 프레임에 그려지지 않게
            Destroy(rig);
        }
    }

    static GunIntroCutscene Create(Camera cam, Transform player, Action onFinished)
    {
        if (cam == null || player == null || !Load(out var prefab, out var clip)) return null;

        var go = new GameObject("GunIntroCutscene");
        var cs = go.AddComponent<GunIntroCutscene>();
        cs.Begin(prefab, clip, cam, player, onFinished);
        return cs;
    }

    // ───────────── 앞에 붙는 컷신(GateEntrance)이 씀 ─────────────

    /// <summary>모델만 만들어 두고 기다림. Go를 부를 때까지 자세 · 바람 · 카메라는 부른 쪽이 움직임</summary>
    public static GunIntroCutscene Prepare(Camera cam, Transform player, Action onFinished)
    {
        var cs = Create(cam, player, onFinished);
        if (cs) cs._waiting = true;
        return cs;
    }

    public GameObject Rig => _rig;

    /// <summary>모델을 다른 자리로 옮기고 size배로 바꿈. 씬에 놓은 카메라도 같은 비율로 따라가 화면 속 모습은 그대로임</summary>
    public void Place(Vector3 position, Quaternion rotation, float size)
    {
        var t = _rig.transform;
        Vector3 scale = _homeScale * size;
        _moved = Matrix4x4.TRS(position, rotation, Vector3.one * size) * Matrix4x4.TRS(_mirrorOrigin, _homeTurn, Vector3.one).inverse;
        _turned = rotation * Quaternion.Inverse(_homeTurn);
        t.SetPositionAndRotation(position, rotation);
        t.localScale = scale;
    }

    /// <summary>k: 이 컷신의 바람과 망토 펄럭임을 받는 정도 (0~1). 나머지는 other 바람</summary>
    public void Wind(float k, Vector3 other)
    {
        if (!_springs) return;
        _springs.flutterBoost = _flutter * k;
        _springs.breeze = Vector3.Lerp(other, -Forward() * _breeze, k);
    }

    /// <summary>첫 프레임에서 fromFirst초 지난 때(앞이면 음수)의 카메라. 씬에 놓은 카메라가 없으면 false</summary>
    public bool ShotAt(float fromFirst, out Vector3 position, out Quaternion rotation, out float fov)
    {
        position = default;
        rotation = Quaternion.identity;
        fov = 40f;
        if (!_shot) return false;
        SceneShot(Mathf.Max(0f, FadeInTime + PreRoll + fromFirst), out position, out rotation, out fov);
        return true;
    }

    /// <summary>기다림을 끝내고 시작. joined면 페이드 인과 멈춤 없이 첫 프레임부터</summary>
    public void Go(bool joined)
    {
        _waiting = false;
        _time = joined ? FadeInTime + PreRoll : 0f;
        Wind(1f, Vector3.zero);
        _clip.SampleAnimation(_rig, 0f);
        _smoothLook = LookTarget();
    }

    void Begin(GameObject prefab, AnimationClip clip, Camera cam, Transform player, Action onFinished)
    {
        IsPlaying = true;
        _shot = GunIntroCameraShot.Find();
        if (_shot && !_shot.startView) _shot = null;
        _clip = clip;
        _cam = cam;
        _onFinished = onFinished;

        // 플레이어 모델과 같은 자리·방향·크기로 컷신 모델 배치
        var playerModel = FindModelRoot(player);
        _rig = Instantiate(prefab, playerModel.parent);
        _rig.name = "GunIntro_Rig";
        // 빌드에서는 Animator가 있어야 SampleAnimation이 됨 (에디터는 없어도 됨). 아래에서 꺼 두고 직접 샘플링함
        if (!_rig.TryGetComponent<Animator>(out _)) _rig.AddComponent<Animator>();
        _rig.transform.SetLocalPositionAndRotation(playerModel.localPosition, playerModel.localRotation);
        _rig.transform.localScale = playerModel.localScale;
        _rig.transform.SetParent(null, true); // 플레이어가 움직여도 영향 없도록 분리

        // 좌우 반전: 모델의 좌우 축을 뒤집음 (왼손 동작이 오른손 동작이 됨)
        var mirrorShot = GunIntroCameraShot.Find();
        _mirror = !mirrorShot || mirrorShot.mirror;
        _mirrorOrigin = _rig.transform.position;
        _mirrorNormal = _rig.transform.right;
        _homeTurn = _rig.transform.rotation;
        if (_mirror)
        {
            var scale = _rig.transform.localScale;
            scale.x = -scale.x;
            _rig.transform.localScale = scale;
        }
        _homeScale = _rig.transform.localScale;

        // 옷 · 망토 · 치마 · 머리카락 흔들림: 플레이어와 같은 설정으로, 멈춘 게임 시간이 아닌 실제 시간으로 계산
        var playerSprings = player.GetComponentInChildren<CCostumeSprings>(true);
        _rig.SetActive(false); // 설정을 복사한 뒤에 Awake가 돌도록
        var springs = _rig.AddComponent<CCostumeSprings>();
        if (playerSprings) JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(playerSprings), springs);
        springs.simulate = true;
        springs.useUnscaledTime = true;
        // 컷신 캐릭터는 제자리에 서 있어서 바람을 받지 않음: 몸을 덜 따라가게 해 동작에 맞춰 출렁이도록
        var shot = GunIntroCameraShot.Find();
        float sway = shot ? shot.clothSway : 0.4f;
        foreach (var style in new[] { springs.hatTip, springs.diamond, springs.cloak, springs.skirt,
                                      springs.hairFront, springs.hairSide, springs.hairBack })
            if (style != null) style.follow *= 1f - sway;

        // 망토 펄럭임: 달릴 때의 물결을 제자리에서도 켜고, 세기와 움직일 수 있는 속도를 키움
        float flutter = shot ? shot.cloakFlutter : 0.7f;
        springs.flutterBoost = _flutter = flutter;
        if (springs.cloak != null)
        {
            springs.cloak.flutter *= Mathf.Lerp(1f, 10f, flutter);
            springs.cloak.maxSpeed *= 1f + 1.5f * flutter;
        }
        _springs = springs;
        _breeze = shot ? shot.breeze : 2.5f;

        // 모자 다이아가 모자 둘레를 떠다님
        if (!shot || shot.gemsFloat)
        {
            var gems = _rig.AddComponent<GunIntroHatGems>();
            if (shot)
            {
                gems.orbitSpeed = shot.gemOrbitSpeed;
                gems.radiusScale = shot.gemRadius;
                gems.bobHeight = shot.gemBob;
                gems.bobSpeed = shot.gemBobSpeed;
            }
        }
        _rig.SetActive(true);

        // 컷신 모델에 붙은 Animator는 끄고 직접 샘플링
        foreach (var a in _rig.GetComponentsInChildren<Animator>()) a.enabled = false;
        foreach (var r in _rig.GetComponentsInChildren<SkinnedMeshRenderer>()) r.updateWhenOffscreen = true;

        // 원래 플레이어 모델 숨기기
        var renderers = player.GetComponentsInChildren<Renderer>();
        _hiddenRenderers = Array.FindAll(renderers, r => r.enabled);
        foreach (var r in _hiddenRenderers) r.enabled = false;
        CopyLook(renderers);

        // 카메라 상태 저장
        _camPos = cam.transform.position;
        _camRot = cam.transform.rotation;
        _camFov = cam.fieldOfView;

        _head = FindDeep(_rig.transform, "head");
        _eyeL = FindDeep(_rig.transform, "eye.L");
        _eyeR = FindDeep(_rig.transform, "eye.R");
        var revolver = FindDeep(_rig.transform, "revolver");
        if (revolver) _gun = revolver.GetComponent<Renderer>();

        _arc = GunIntroSpinArc.Create(_rig, _clip);
        _smear = GunIntroSmear.Create(_rig, _clip);

        _clip.SampleAnimation(_rig, 0f);
        var body = FindDeep(_rig.transform, "body");
        if (body && body.TryGetComponent(out Renderer bodyRenderer)) _height = Mathf.Max(0.5f, bodyRenderer.bounds.size.y);

        _black = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
        _black.SetPixel(0, 0, Color.black);
        _black.Apply();

        _smoothLook = LookTarget();
        UpdateCamera(true);
    }

    /// <summary>플레이어 모델이 실제로 쓰는 머티리얼(카툰 셰이더·외곽선 포함)을 같은 이름의 컷신 메시에 그대로 입힘</summary>
    void CopyLook(Renderer[] playerRenderers)
    {
        static string BaseName(Material m) => m ? m.name.Replace(" (Instance)", "").Trim() : "";

        foreach (var r in _rig.GetComponentsInChildren<Renderer>())
        {
            // 같은 이름의 메시를 우선 (눈·치아는 외곽선 두께가 다름), 없으면 아무 메시에서나 같은 머티리얼을 찾음
            var same = Array.Find(playerRenderers, p => string.Equals(p.name, r.name, StringComparison.OrdinalIgnoreCase));
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                string want = BaseName(mats[i]);
                Material found = null;
                if (same) found = Array.Find(same.sharedMaterials, m => BaseName(m) == want);
                if (!found)
                    foreach (var p in playerRenderers)
                        if ((found = Array.Find(p.sharedMaterials, m => BaseName(m) == want))) break;
                if (found) mats[i] = found;
            }
            r.sharedMaterials = mats;
        }
    }

    static Transform FindModelRoot(Transform player)
    {
        // 플레이어 아래 실제 캐릭터 모델(SkinnedMeshRenderer를 가진 최상위 자식)을 찾음
        var smr = player.GetComponentInChildren<SkinnedMeshRenderer>(true);
        if (smr == null) return player;
        var t = smr.transform;
        while (t.parent != null && t.parent != player && t.parent.parent != player) t = t.parent;
        return t; // 보통 C_Visual 아래의 모델 루트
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

    float TotalLength => FadeInTime + PreRoll + _clip.length + HoldTime;

    void Update()
    {
        if (_returnFade >= 0f)
        {
            _returnFade += Time.unscaledDeltaTime;
            if (_returnFade >= ReturnFadeTime) Destroy(gameObject);
            return;
        }
        if (_done || _waiting) return;

        _time += Time.unscaledDeltaTime;

        if (_skipAt < 0f && WantsSkip()) _skipAt = _time;

        float animTime = Mathf.Clamp(_time - FadeInTime - PreRoll, 0f, _clip.length);
        _clip.SampleAnimation(_rig, animTime);
        if (_smear) _smear.Show(animTime);
        if (_arc) _arc.Show(_smear ? _smear.TipTime(animTime) : animTime); // 호 끝을 휜 총구에 붙임
        if (_springs) _springs.breeze = -Forward() * _breeze; // 앞에서 뒤로 부는 바람

        float endStart = _skipAt >= 0f ? _skipAt : TotalLength;
        if (_time >= endStart + FadeOutTime) Finish();
    }

    void LateUpdate()
    {
        if (!_done && !_waiting && _rig) UpdateCamera(false);
    }

    bool WantsSkip()
    {
        var kb = Keyboard.current;
        if (kb != null && (kb.escapeKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame))
            return true;
        var mouse = Mouse.current;
        return mouse != null && mouse.leftButton.wasPressedThisFrame && _time > (_fromShot ? 0.9f : 0.3f);
    }

    Vector3 LookTarget()
    {
        Vector3 head = _head ? _head.position : _rig.transform.position + Vector3.up * _height * 0.85f;
        if (_gun == null) return head;
        // 얼굴과 총 사이를 바라봄
        return Vector3.Lerp(head, _gun.bounds.center, 0.4f);
    }

    Vector3 Forward()
    {
        if (_head && _eyeL && _eyeR)
        {
            var f = Vector3.ProjectOnPlane((_eyeL.position + _eyeR.position) * 0.5f - _head.position, Vector3.up);
            if (f.sqrMagnitude > 1e-6f) return f.normalized;
        }
        return Vector3.ProjectOnPlane(_rig.transform.forward, Vector3.up).normalized;
    }

    void UpdateCamera(bool snap)
    {
        float t = Mathf.Clamp01(_time / TotalLength);
        float ease = t * t * (3f - 2f * t);

        Vector3 look = LookTarget();
        _smoothLook = snap ? look : Vector3.Lerp(_smoothLook, look, 1f - Mathf.Exp(-6f * Time.unscaledDeltaTime));

        // 씬에 배치한 컷신 카메라(GunIntroCameraShot)가 있으면 그대로 사용
        if (_shot)
        {
            bool face = SceneShot(_time, out var pos, out var rot, out var fov);
            if (!face && _shot.followGun > 0f && (_smoothLook - pos).sqrMagnitude > 1e-6f)
                rot = Quaternion.Slerp(rot, Quaternion.LookRotation(_smoothLook - pos, Vector3.up), _shot.followGun);
            _cam.transform.SetPositionAndRotation(pos, rot);
            _cam.fieldOfView = fov;
            return;
        }

        Vector3 fwd = Forward();
        Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;

        // 정면에서 살짝 비스듬히, 천천히 다가가는 샷
        float dist = Mathf.Lerp(1.35f, 0.95f, ease) * _height;
        float side = Mathf.Lerp(-0.35f, -0.2f, ease) * _height;
        if (_mirror) side = -side;
        float lift = Mathf.Lerp(-0.08f, 0.02f, ease) * _height;
        Vector3 basePos = _head ? _head.position : _smoothLook;
        _cam.transform.position = basePos + fwd * dist + right * side + Vector3.up * lift;
        _cam.transform.rotation = Quaternion.LookRotation(_smoothLook - _cam.transform.position, Vector3.up);
        _cam.fieldOfView = 40f;
    }

    /// <summary>씬에 놓은 카메라. 얼굴 컷이면 true</summary>
    bool SceneShot(float time, out Vector3 pos, out Quaternion rot, out float fov)
    {
        float cutAt = FadeInTime + PreRoll
            + Mathf.Clamp((_shot.cutFrame - GunIntroCameraShot.FirstFrame) / _clip.frameRate, 0f, _clip.length);
        bool face = _shot.Evaluate(time, cutAt, TotalLength, out pos, out rot, out fov);
        pos = _moved.MultiplyPoint3x4(MirrorPoint(pos)); // 씬에 놓은 카메라도 캐릭터와 같은 거울로 뒤집음
        rot = _turned * MirrorRotation(rot);
        return face;
    }

    Vector3 MirrorPoint(Vector3 p)
    {
        if (!_mirror) return p;
        return p - 2f * Vector3.Dot(p - _mirrorOrigin, _mirrorNormal) * _mirrorNormal;
    }

    /// <summary>거울에 비친 카메라 방향: 앞 · 위 방향을 각각 뒤집어 다시 맞춤 (화면이 좌우로 뒤집힌 것과 같은 구도)</summary>
    Quaternion MirrorRotation(Quaternion q)
    {
        if (!_mirror) return q;
        return Quaternion.LookRotation(Vector3.Reflect(q * Vector3.forward, _mirrorNormal), Vector3.Reflect(q * Vector3.up, _mirrorNormal));
    }

    void Finish()
    {
        _done = true;
        if (_rig) Destroy(_rig);
        if (_arc) Destroy(_arc.gameObject);
        foreach (var r in _hiddenRenderers) if (r) r.enabled = true;

        _cam.transform.SetPositionAndRotation(_camPos, _camRot);
        _cam.fieldOfView = _camFov;

        IsPlaying = false;
        _returnFade = 0f;
        var cb = _onFinished;
        _onFinished = null;
        cb?.Invoke();
    }

    void OnDestroy()
    {
        IsPlaying = false;
        if (_rig) Destroy(_rig);
        if (_arc) Destroy(_arc.gameObject);
        if (_black) Destroy(_black);
    }

    void OnGUI()
    {
        if (_waiting) return;
        GUI.depth = -50;
        float w = Screen.width, h = Screen.height;

        if (_returnFade >= 0f)
        {
            DrawBlack(new Rect(0, 0, w, h), 1f - Mathf.Clamp01(_returnFade / ReturnFadeTime));
            return;
        }

        // 시네마 레터박스
        float bar = h * Letterbox * Mathf.Clamp01(_time / 0.5f);
        DrawBlack(new Rect(0, 0, w, bar), 1f);
        DrawBlack(new Rect(0, h - bar, w, bar), 1f);

        // 페이드
        float fade = _fromShot ? 0f : 1f - Mathf.Clamp01(_time / FadeInTime);
        float endStart = _skipAt >= 0f ? _skipAt : TotalLength;
        if (_time > endStart) fade = Mathf.Max(fade, Mathf.Clamp01((_time - endStart) / FadeOutTime));
        DrawBlack(new Rect(0, 0, w, h), fade);

        if (_skipAt < 0f)
        {
            float labelH = Mathf.Max(bar, h * 0.07f);
            if (!_fromShot || _time > 0.9f) UiTheme.SkipHint(new Rect(0, h - labelH, w - h * 0.04f, labelH), h / 720f);
        }
    }

    void DrawBlack(Rect rect, float alpha)
    {
        if (alpha <= 0f) return;
        var old = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, alpha);
        GUI.DrawTexture(rect, _black);
        GUI.color = old;
    }
}
