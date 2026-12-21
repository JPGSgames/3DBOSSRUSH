using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 저격총 스킬의 연출 (docs/intent/sniper-skill.md). Q 무작위 스킬의 결과로 나옵니다(RandomSkill, 비중은 임시 값).
///  1. 변신: 리볼버에서 총열이 두 번 뻗고 조준경이 서고 카드 다섯 장이 부채처럼 펼쳐져 개머리가 됨 (0.6초).
///     모양과 움직임은 블렌더에서 만든 Resources/Weapons/SniperParts.fbx (Tools/Blender/build_sniper.py, 시안 B 카드)의 클립을 그대로 재생함.
///     부품은 리볼버의 COG 뼈에 붙어서 손 · 팔의 움직임을 그대로 따라감.
///  2. 우클릭: 저격총을 눈으로 가져간 뒤 조준경. 화면은 둥근 렌즈 안만 보이고 바깥은 검게, 시간은 아주 느려짐(0.1배).
///     마우스는 원래 빠르기로 움직임. 조준선이 흔들리다 멈추면 가운데 점이 반짝이며 격발 준비. 5초 안에 안 쏘면 조준경이 풀림.
///  3. 좌클릭: 조준경이 준비됐을 때만 한 발 (조준경 없이 · 준비 전의 좌클릭은 무시). 조준경 가운데로 나가 일반 탄의 5배 피해. 큰 총구 섬광 · 소염기 연기 ·
///     총알이 지난 길을 따라 작아지는 소닉붐 링 (SniperShotFx), 묵직한 총소리, 강한 회전 흔들림. 쏘면 바로 3인칭으로 돌아와
///     잠깐 느려진 시간이 원래대로 풀림.
///  4. 쏘고 잠시 뒤 (또는 15초 동안 안 쏘면) 접혀서 리볼버로 돌아감.
/// 저격총을 든 동안은 평소 사격 · 재장전이 막힘 (PlayerGun). 시간 · 배율 · 피해는 모두 임시 값입니다.
/// </summary>
[DefaultExecutionOrder(115)] // 팔 · 의상 · 재장전 자세(~110)가 정해진 뒤 부품을 놓고 카메라(0)를 덮어씀. 가려짐 실루엣(130)보다 앞
public class SniperSkill : MonoBehaviour
{
    public const string ModelPath = "Weapons/SniperParts";

    [Header("변신 (임시 값)")]
    [Tooltip("리볼버 → 저격총 (초). 블렌더 클립을 이 시간에 맞춰 재생")]
    public float unfoldTime = 0.6f;
    [Tooltip("저격총 → 리볼버 (초)")]
    public float foldTime = 0.45f;
    [Tooltip("안 쏘고 이만큼(실제 초) 지나면 저절로 리볼버로 돌아감")]
    public float idleLimit = 15f;

    [Header("조준경 (임시 값)")]
    [Range(0.02f, 1f)] public float scopeTimeScale = 0.1f;
    [Tooltip("조준경의 시야각 (도). 평소 60°에서 17.3°면 약 3.8배")]
    public float scopeFov = 17.3f;
    [Tooltip("우클릭 뒤 저격총을 눈으로 가져가는 시간 (실제 초). 어깨 너머로 다가가며 화면 가장자리가 조여 옴")]
    public float raiseTime = 0.45f;
    [Tooltip("눈을 댄 뒤 렌즈가 열리는 시간 (실제 초)")]
    public float openTime = 0.2f;
    [Tooltip("눈으로 가져가는 동안 카메라가 다가가는 자리: Pivot 기준 오른쪽 · 위 · 앞 (m)")]
    public Vector3 shoulderOffset = new Vector3(1.0f, 0.55f, -1.4f);
    [Tooltip("눈으로 가져가는 끝의 시야각 (도)")]
    public float raiseFov = 40f;
    [Tooltip("렌즈가 다 열린 뒤 격발 준비가 되기까지 (실제 초). 우클릭부터는 raiseTime + openTime + 이 값")]
    public float readyDelay = 0.6f;
    [Tooltip("렌즈가 다 열린 뒤 조준경을 대고 있을 수 있는 시간 (실제 초). 지나면 풀리고 저격총은 그대로")]
    public float scopeLimit = 5f;
    [Tooltip("렌즈가 열린 직후 흔들림 (도). readyDelay 동안 잦아듦")]
    public float swayAngle = 1.1f;
    [Tooltip("조준경 슬로모션 동안 다른 소리의 높이 배율 (Sfx.SlowPitch)")]
    [Range(0.2f, 1f)] public float slowPitch = 0.55f;
    [Tooltip("조준경 눈 위치: 카메라 중심(Pivot)에서 앞으로 (m)")]
    public float eyeForward = 0.35f;

    [Header("격발 (임시 값)")]
    [Tooltip("일반 탄 피해(PlayerGun.damage)의 배수")]
    public float damageScale = 5f;
    public float reach = 200f;
    [Tooltip("쏜 뒤 저격총을 들고 있는 시간 (실제 초), 그다음 접힘")]
    public float holdAfterShot = 0.75f;
    [Tooltip("쏜 순간의 시간 배율. shotRecover(실제 초) 동안 1로 풀림")]
    [Range(0.05f, 1f)] public float shotTimeScale = 0.2f;
    public float shotRecover = 0.55f;
    [Tooltip("쏜 순간 화면이 튀어 오르는 각도 (도)")]
    public float kickPitch = 7f;
    [Tooltip("쏜 순간 화면이 기우는 각도 (도)")]
    public float kickRoll = 3f;

    [Header("몸으로 받는 반동 · 주변 반응 (임시 값)")]
    [Tooltip("쏜 순간 C가 쏜 반대쪽으로 밀리는 거리 (m). 반 걸음쯤")]
    public float recoilPush = 0.35f;
    [Tooltip("밀리는 데 걸리는 시간 (실제 초). 처음에 확 밀리고 끝에서 멈춤")]
    public float recoilPushTime = 0.2f;
    [Tooltip("섬광이 신전을 밝히는 세기 (바탕색에 이만큼 더함, 0이면 끔)")]
    public float templeFlash = 1.6f;
    [Tooltip("섬광이 닿는 거리 (m). 멀수록 약해짐")]
    public float templeFlashReach = 90f;
    [Tooltip("섬광이 사라지는 시간 (실제 초)")]
    public float templeFlashTime = 0.25f;

    [Header("한 방 시안 (게임 중 F6 · F8로 켜고 끔, 임시 값)")]
    [Tooltip("시안 1: 쏘는 순간 화면과 소리를 완전히 멈추고, 첫 몇 프레임은 색을 뒤집음(임팩트 프레임). 총소리는 멈춤이 풀릴 때 남")]
    public bool draftFreeze = true;
    [Tooltip("시안 1: 멈춰 있는 시간 (실제 초). 총소리 · 반동 · 흔들림 · 느려짐은 멈춤이 풀린 뒤 시작")]
    public float freezeTime = 0.09f;
    [Tooltip("시안 1: 색이 뒤집혀 있는 시간 (실제 초, freezeTime 안)")]
    public float impactFrameTime = 0.045f;
    [Tooltip("시안 3: 조준하는 동안 다른 소리를 줄이고 먹먹하게, 쏘면 신전에 울리는 메아리")]
    public bool draftAudio = true;
    [Tooltip("시안 3: 조준 중 다른 소리 크기 (1 = 그대로)")]
    [Range(0f, 1f)] public float scopeDuck = 0.2f;
    [Tooltip("시안 3: 조준 중 먹먹함 (0 = 그대로, 1 = 아주 먹먹함)")]
    [Range(0f, 1f)] public float scopeMuffle = 0.55f;
    [Tooltip("시안 3: 쏜 뒤 다른 소리가 돌아오는 시간 (실제 초)")]
    public float duckRecover = 0.9f;
    public Key draftFreezeKey = Key.F6, draftAudioKey = Key.F8;

    enum State { Idle, Unfold, Ready, Fired, Fold }

    public static SniperSkill Current { get; private set; }
    /// <summary>저격총이 나와 있는 동안 (변신 · 들고 있음 · 쏜 뒤 · 접힘). 평소 사격 · 재장전 · Q가 막힘</summary>
    public static bool Holding => Current != null && Current._state != State.Idle;
    public static bool Busy => Holding;
    /// <summary>조준경 화면 중 (평소 조준점은 숨김)</summary>
    public static bool Scoped => Current != null && Current._scoped;
    /// <summary>쏘려고 팔을 들어야 함 (PlayerGun이 우클릭 조준처럼 팔을 듦)</summary>
    public static bool RaiseArm => Current != null && Current._raise;

    State _state;
    float _stateTime;       // 지금 상태에서 지난 실제 시간
    bool _scoped, _scopeLatch, _ready, _raise;
    float _scopeTime, _readyAt = -10f, _shotAt = -10f;
    float _releaseAt = -10f;    // 멈춤(시안 1)이 풀리는 때. 멈춤이 없으면 _shotAt과 같음
    float _duck = 1f;           // 지금 다른 소리 크기 (시안 3)
    bool _muffled;
    ListenerMuffle _ear;
    string _toast;
    float _toastAt = -10f;
    Material _invert;
    float Released => Time.unscaledTime - _releaseAt;   // 멈춤이 풀린 뒤 지난 실제 시간 (멈춰 있는 동안은 음수)
    bool _eyeOn;            // 눈을 댐 (C를 숨기고 조준경 화면). 그 전은 눈으로 가져가는 중
    Vector3 _lastPos;       // 마지막으로 놓은 카메라 (눈을 대기 전에 우클릭을 떼면 여기서 3인칭으로 되돌아감)
    Quaternion _lastRot;
    float _lastFov, _unwindAt = -10f;
    const float UnwindTime = 0.18f;

    float OpenAt => raiseTime + openTime;   // 렌즈가 다 열리는 때 (_scopeTime 기준)
    float Raise01 => Mathf.Clamp01(_scopeTime / Mathf.Max(0.01f, raiseTime));
    float Open01 => Mathf.Clamp01((_scopeTime - raiseTime) / Mathf.Max(0.01f, openTime));
    float Sighted => _scopeTime - OpenAt;   // 렌즈가 다 열린 뒤 지난 시간
    float _kickSide = 1f;
    Vector2 _swaySeed;

    SimplePlayerMover _mover;
    PlayerGun _gun;
    PlayerOrbitCamera _orbit;
    Camera _camera;
    GameObject _rig;
    AnimationClip _clip;
    Transform _sniperMuzzle;
    Vector3 _pushDir;
    float _pushDone = 1f;           // 반동으로 밀린 비율 (1이면 다 밀림)
    float _flashAt = -10f;          // 섬광이 시작된 때 (실제 시간)
    static readonly int SceneFlashId = Shader.PropertyToID("_SceneFlash");
    static readonly int SceneFlashPosId = Shader.PropertyToID("_SceneFlashPos");
    Vector3 _rigPos, _rigScale;
    Quaternion _rigRot;
    bool _loadFailed;

    float _savedRotateSpeed;
    bool _savedAutoFollow;
    readonly List<Renderer> _hidden = new List<Renderer>();
    Texture2D _lens, _dot;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        Current = null;
        Sfx.SlowPitch = 1f;
        Sfx.Duck = 1f;
        Sfx.Frozen = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        foreach (var mover in FindObjectsByType<SimplePlayerMover>(FindObjectsSortMode.None))
            Of(mover.gameObject);
    }

    public static SniperSkill Of(GameObject player) =>
        player.TryGetComponent(out SniperSkill s) ? s : player.AddComponent<SniperSkill>();

    void Awake() => Current = this;

    // 꺼지거나 지워질 때: 시간 · 소리 · 카메라 · 숨긴 캐릭터만 되돌림 (지워지는 중에는 부품을 끄지 않음)
    void OnDisable()
    {
        StopAllCoroutines();
        ExitScope();
        _raise = false;
        SetTime(1f);
        Sfx.Duck = 1f;
        Sfx.Frozen = false;
        EndFlash();
        _pushDone = 1f;
        if (_muffled && _ear) _ear.Clear();
        _muffled = false;
    }

    void OnDestroy()
    {
        if (Current == this) Current = null;
        if (_rig) Destroy(_rig);
        if (_lens) Destroy(_lens);
        if (_dot) Destroy(_dot);
        if (_invert) Destroy(_invert);
    }

    // ───────────────────────── 시작 · 끝 ─────────────────────────

    /// <summary>리볼버를 저격총으로 바꾸기 시작. 이미 나와 있거나 모델을 못 찾으면 false</summary>
    public bool Begin()
    {
        if (_state != State.Idle || !Prepare()) return false;
        _rig.SetActive(true);
        Sample(0f);
        _scopeLatch = _ready = false;
        SetState(State.Unfold);
        Sfx.Play("Sniper_Unfold");
        return true;
    }

    /// <summary>새 게임 · 불러오기 · 다시 도전 (RandomSkill.ResetState에서 부름): 소리 없이 바로 리볼버로</summary>
    public void ResetState()
    {
        StopAllCoroutines();
        ExitScope();
        _raise = false;
        _shotAt = _releaseAt = -10f;
        Sfx.Frozen = false;
        EndFlash();
        _pushDone = 1f;
        SetTime(1f);
        if (_rig)
        {
            Sample(0f);
            _rig.SetActive(false);
        }
        _state = State.Idle;
    }

    void SetState(State state)
    {
        _state = state;
        _stateTime = 0f;
    }

    void BeginFold()
    {
        ExitScope();
        _raise = false;
        SetState(State.Fold);
        Sfx.Play("Sniper_Fold");
    }

    // ───────────────────────── 모델 ─────────────────────────

    bool Prepare()
    {
        if (_rig) return true;
        if (_loadFailed) return false;
        _mover = GetComponent<SimplePlayerMover>();
        _gun = GetComponent<PlayerGun>();
        Transform cylinder = FindDeep(transform, "CLYINDER");
        var prefab = Resources.Load<GameObject>(ModelPath);
        foreach (var c in Resources.LoadAll<AnimationClip>(ModelPath))
            if (!c.name.StartsWith("__preview__") && (_clip == null || c.length > _clip.length)) _clip = c;
        if (cylinder == null || cylinder.parent == null || prefab == null || _clip == null || _gun == null)
        {
            Debug.LogWarning($"[SniperSkill] 리볼버 뼈(CLYINDER) 또는 Resources/{ModelPath} 모델 · 클립을 찾지 못해 저격총을 쓸 수 없습니다.", this);
            _loadFailed = true;
            return false;
        }

        // 저격총 부품의 COG가 리볼버의 COG와 겹치게 붙임 (둘 다 같은 블렌더 장면에서 같은 축 설정으로 내보냄)
        Transform cog = cylinder.parent;
        _rig = Instantiate(prefab);
        _rig.name = "SniperParts";
        Transform rigCog = FindDeep(_rig.transform, "COG");
        if (rigCog == null)
        {
            Debug.LogWarning("[SniperSkill] SniperParts에 COG 뼈가 없습니다.", this);
            Destroy(_rig);
            _loadFailed = true;
            return false;
        }
        _clip.SampleAnimation(_rig, 0f);
        Matrix4x4 rootToCog = _rig.transform.worldToLocalMatrix * rigCog.localToWorldMatrix;
        Matrix4x4 local = rootToCog.inverse;
        _rig.transform.SetParent(cog, false);
        _rigPos = local.GetColumn(3);
        _rigRot = local.rotation;
        _rigScale = local.lossyScale;
        PlaceRig();

        // 리볼버와 같은 재질 · 레이어 · 그림자
        Renderer revolver = null;
        foreach (var smr in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            if (System.Array.IndexOf(smr.bones, cylinder) >= 0) { revolver = smr; break; }
        foreach (var r in _rig.GetComponentsInChildren<Renderer>(true))
        {
            if (revolver == null) break;
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++) mats[i] = revolver.sharedMaterial;
            r.sharedMaterials = mats;
            r.shadowCastingMode = revolver.shadowCastingMode;
            r.gameObject.layer = revolver.gameObject.layer;
        }
        _sniperMuzzle = FindDeep(_rig.transform, "SniperMuzzle");
        if (_sniperMuzzle == null) _sniperMuzzle = _gun.Muzzle;
        _rig.SetActive(false);
        return true;
    }

    void Sample(float amount)
    {
        if (!_rig || !_clip) return;
        _clip.SampleAnimation(_rig, Mathf.Clamp01(amount) * _clip.length);
        PlaceRig();   // 클립이 뿌리를 건드려도 COG 맞춤은 그대로
    }

    void PlaceRig()
    {
        _rig.transform.localPosition = _rigPos;
        _rig.transform.localRotation = _rigRot;
        _rig.transform.localScale = _rigScale;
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

    // ───────────────────────── 매 프레임 ─────────────────────────

    void Update()
    {
        DraftKeys();
        UpdateAudio();
        UpdatePush();
        UpdateFlash();
        if (_state == State.Idle || GameMenu.IsOpen) return;
        if (!_camera) FindCamera();
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
        _stateTime += dt;
        bool dead = _mover && _mover.Dead;
        bool down = _mover && _mover.Down;

        switch (_state)
        {
            case State.Unfold:
                if (dead) { BeginFold(); break; }
                if (_stateTime >= unfoldTime) SetState(State.Ready);
                break;

            case State.Ready:
                if (dead || _stateTime >= idleLimit) { BeginFold(); break; }
                UpdateReady(dt, down);
                break;

            case State.Fired:
                _raise = _stateTime < holdAfterShot;
                if (_stateTime >= holdAfterShot) BeginFold();
                break;

            case State.Fold:
                if (_stateTime >= foldTime)
                {
                    Sample(0f);
                    _rig.SetActive(false);
                    _state = State.Idle;
                }
                break;
        }
        UpdateTime();
    }

    void UpdateReady(float dt, bool down)
    {
        var mouse = Mouse.current;
        bool locked = Cursor.lockState == CursorLockMode.Locked;
        bool aim = mouse != null && mouse.rightButton.isPressed && locked && !down;
        if (!aim) _scopeLatch = false;

        if (!_scoped && aim && !_scopeLatch) EnterScope();
        else if (_scoped && !aim) ExitScope();

        if (_scoped)
        {
            _scopeTime += dt;
            if (!_eyeOn && _scopeTime >= raiseTime) EyeOn();
            if (!_ready && Sighted >= readyDelay)
            {
                _ready = true;
                _readyAt = Time.unscaledTime;
                Sfx.Play("Sniper_Ready");
            }
            if (Sighted >= scopeLimit)
            {
                ExitScope();
                _scopeLatch = true;   // 우클릭을 뗐다가 다시 눌러야 다시 조준
            }
        }

        // 조준경이 준비됐을 때만 쏨. 조준경 없이 · 준비 전의 좌클릭은 무시
        bool click = mouse != null && mouse.leftButton.wasPressedThisFrame && locked && !down;
        if (click && _scoped && _ready) { Fire(_gun.CenterPoint(_camera, reach)); return; }
        _raise = _scoped;
    }

    // 조준경 동안 아주 느리게, 쏜 순간 느려졌다가 풀림. 겹치는 다른 슬로모션(맞은 순간 멈칫 · 처치)은 CameraEffects가 더 느린 쪽을 씀
    void UpdateTime()
    {
        float scale = 1f;
        if (_state == State.Fired && Released < 0f) scale = 0f;   // 시안 1: 쏜 순간 완전히 멈춤 (CameraEffects가 0.01까지만 내림)
        else if (_state == State.Fired || (_state == State.Fold && Released < shotRecover))
            scale = Mathf.Lerp(shotTimeScale, 1f, Mathf.SmoothStep(0f, 1f, Released / Mathf.Max(0.01f, shotRecover)));
        else if (_scoped) scale = Mathf.Lerp(1f, scopeTimeScale, Mathf.SmoothStep(0f, 1f, _scopeTime / Mathf.Max(0.01f, OpenAt)));
        SetTime(scale);
    }

    void SetTime(float scale)
    {
        var fx = _orbit ? _orbit.effects : CameraEffects.Current;
        if (fx != null) fx.skillTimeScale = scale;
        float slow = Mathf.InverseLerp(1f, Mathf.Min(scopeTimeScale, 0.99f), scale);
        Sfx.SlowPitch = Mathf.Lerp(1f, slowPitch, slow);
    }

    void FindCamera()
    {
        _camera = Camera.main;
        _orbit = _camera ? _camera.GetComponent<PlayerOrbitCamera>() : null;
        if (_orbit == null)
        {
            _orbit = FindFirstObjectByType<PlayerOrbitCamera>();
            if (_orbit) _camera = _orbit.GetComponent<Camera>();
        }
    }

    // ───────────────────────── 조준경 ─────────────────────────

    void EnterScope()
    {
        if (!_camera) return;
        _scoped = true;
        _ready = false;
        _scopeTime = 0f;
        _eyeOn = false;
        _unwindAt = -10f;
        _lastPos = _camera.transform.position;
        _lastRot = _camera.transform.rotation;
        _lastFov = _camera.fieldOfView;
        _swaySeed = new Vector2(Random.Range(0f, 100f), Random.Range(0f, 100f));
        if (_orbit)
        {
            // 락온 중이면 지금 보던 쪽을 그대로 자유 조준으로 넘김 (락온 중에는 마우스로 못 돌림)
            if (_orbit.LockTarget != null)
            {
                Vector3 f = _camera.transform.forward;
                _orbit.yaw = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
                _orbit.pitch = -Mathf.Asin(Mathf.Clamp(f.y, -1f, 1f)) * Mathf.Rad2Deg;
                _orbit.Unlock();
            }
            // 마우스 빠르기는 LateUpdate에서 확대한 만큼 느리게 맞춤
            _savedRotateSpeed = _orbit.rotateSpeed;
            _savedAutoFollow = _orbit.autoFollow;
            _orbit.autoFollow = false;
        }
    }

    // 눈을 댐: 렌즈 안에 캐릭터 · 총이 보이지 않게 하고 렌즈를 엶
    void EyeOn()
    {
        _eyeOn = true;
        foreach (var r in GetComponentsInChildren<Renderer>())
            if (r.enabled && !r.forceRenderingOff)
            {
                r.forceRenderingOff = true;
                _hidden.Add(r);
            }
        Sfx.Play("Sniper_ScopeIn");
    }

    void ExitScope()
    {
        if (!_scoped) return;
        _scoped = false;
        _ready = false;
        // 눈을 대기 전에 그만두면 다가가던 카메라가 3인칭으로 부드럽게 되돌아감 (눈을 댄 뒤에는 바로 3인칭)
        if (!_eyeOn) _unwindAt = Time.unscaledTime;
        _eyeOn = false;
        if (_orbit)
        {
            _orbit.rotateSpeed = _savedRotateSpeed;
            _orbit.autoFollow = _savedAutoFollow;
        }
        foreach (var r in _hidden)
            if (r) r.forceRenderingOff = false;
        _hidden.Clear();
    }

    void LateUpdate()
    {
        if (_state == State.Idle || GameMenu.IsOpen) return;
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);

        // 변신 · 접힘은 블렌더 클립을 그대로
        if (_state == State.Unfold) Sample(_stateTime / Mathf.Max(0.01f, unfoldTime));
        else if (_state == State.Fold) Sample(1f - _stateTime / Mathf.Max(0.01f, foldTime));
        else Sample(1f);

        if (!_camera) return;
        if (_scoped)
        {
            Quaternion aim = _orbit ? Quaternion.Euler(_orbit.pitch, _orbit.yaw, 0f) : _camera.transform.rotation;
            Vector3 pivot = _orbit ? _orbit.Pivot : transform.position + Vector3.up * 2.2f;
            var cam = _camera.transform;
            float baseFov = _camera.fieldOfView;   // PlayerOrbitCamera가 이번 프레임에 놓은 값
            Vector3 pos;
            Quaternion rot;
            float fov;
            if (!_eyeOn)
            {
                // 1) 눈으로 가져감: 3인칭에서 오른쪽 어깨 너머로 다가가며 시야가 좁아짐 (C가 두 손으로 총을 듦)
                float e = Mathf.SmoothStep(0f, 1f, Raise01);
                pos = Vector3.Lerp(cam.position, pivot + aim * shoulderOffset, e);
                rot = Quaternion.Slerp(cam.rotation, aim, e);
                fov = Mathf.Lerp(baseFov, raiseFov, e);
            }
            else
            {
                // 2) 눈을 댐: 3인칭 화면 가운데 줄 위(Pivot에서 앞)에 눈을 두므로 겨누던 곳이 그대로 가운데에 옴.
                //    렌즈가 열리며 조금 더 당겨지고, 흔들림이 readyDelay 동안 잦아들면 준비
                float o = 1f - Mathf.Pow(1f - Open01, 3f);
                float settle = Mathf.Clamp01(1f - Mathf.Max(0f, Sighted) / Mathf.Max(0.01f, readyDelay));
                float sway = swayAngle * settle * settle;
                float t = Time.unscaledTime * 2.4f;
                var sw = new Vector2(Mathf.PerlinNoise(_swaySeed.x, t) - 0.5f, Mathf.PerlinNoise(_swaySeed.y, t) - 0.5f) * (2f * sway);
                rot = aim * Quaternion.Euler(sw.y, sw.x, 0f);
                pos = pivot + aim * Vector3.forward * eyeForward;
                fov = Mathf.Lerp(scopeFov * 1.35f, scopeFov, o);
            }
            cam.SetPositionAndRotation(pos, rot);
            _camera.fieldOfView = fov;
            // 확대한 만큼 마우스를 느리게 (화면 위에서는 같은 빠르기로 느껴짐). 슬로모션과는 상관없이 실제 빠르기
            if (_orbit) _orbit.rotateSpeed = _savedRotateSpeed * fov / Mathf.Max(1f, baseFov);
            _lastPos = pos;
            _lastRot = rot;
            _lastFov = fov;
        }
        else if (Time.unscaledTime - _unwindAt < UnwindTime)
        {
            var cam = _camera.transform;
            float e = Mathf.SmoothStep(0f, 1f, (Time.unscaledTime - _unwindAt) / UnwindTime);
            cam.SetPositionAndRotation(Vector3.Lerp(_lastPos, cam.position, e), Quaternion.Slerp(_lastRot, cam.rotation, e));
            _camera.fieldOfView = Mathf.Lerp(_lastFov, _camera.fieldOfView, e);
        }

        // 쏜 순간: 화면이 확 튀어 오르고 한쪽으로 기울었다가 출렁이며 돌아옴 (CameraEffects의 반동 · 충격 위에 더함)
        float since = Released;
        if (since >= 0f && since < 0.9f)
        {
            float a = Mathf.Exp(-7f * since);
            _camera.transform.rotation *= Quaternion.Euler(-kickPitch * a * Mathf.Cos(11f * since), 0f,
                kickRoll * _kickSide * a * Mathf.Sin(17f * since));
        }
    }

    // ───────────────────────── 격발 ─────────────────────────

    void Fire(Vector3 aimPoint)
    {
        Vector3 origin = _sniperMuzzle ? _sniperMuzzle.position : _gun.Muzzle.position;
        bool hit = _gun.FireSniper(origin, aimPoint, damageScale, reach, out RaycastHit info, out _);
        Vector3 dir = (aimPoint - origin).sqrMagnitude > 1e-6f ? (aimPoint - origin).normalized : transform.forward;
        Vector3 end = hit ? info.point : origin + dir * reach;
        _shotAt = Time.unscaledTime;
        _releaseAt = _shotAt + (draftFreeze ? Mathf.Max(0f, freezeTime) : 0f);
        ExitScope();
        if (_releaseAt > _shotAt) Sfx.Frozen = true;   // 시안 1: 멈춘 동안 소리도 멈춤

        // 다이아 소염기의 연기는 총열 옆으로
        Vector3 barrel = _gun.Muzzle ? origin - _gun.Muzzle.position : dir;
        Vector3 side = Vector3.Cross(Vector3.up, barrel.sqrMagnitude > 1e-6f ? barrel : dir);
        SniperShotFx.Spawn(origin, end, side, hit, hit ? info.normal : Vector3.zero);

        _pushDir = Vector3.ProjectOnPlane(-dir, Vector3.up).normalized;
        _pushDone = 0f;
        StartCoroutine(Kick(hit ? Vector3.Distance(origin, end) : -1f, dir));
        _kickSide = Random.value < 0.5f ? -1f : 1f;
        _raise = true;
        SetState(State.Fired);
    }

    // 총소리 · 반동 · 화면 충격은 멈춤(시안 1)이 풀릴 때. hitDistance < 0이면 아무것도 안 맞음
    // 반동 밀림 · 섬광도 이때 시작 (Released가 0이 되는 때)
    IEnumerator Kick(float hitDistance, Vector3 dir)
    {
        if (_releaseAt > Time.unscaledTime) yield return new WaitForSecondsRealtime(_releaseAt - Time.unscaledTime);
        Sfx.Frozen = false;
        Sfx.Play("Sniper_Shot");
        if (draftAudio) Sfx.Play("Sniper_Tail");
        if (hitDistance >= 0f) StartCoroutine(Impact(hitDistance));
        BeginFlash(_sniperMuzzle ? _sniperMuzzle.position : transform.position + Vector3.up * 1.4f);
        var fx = _orbit ? _orbit.effects : CameraEffects.Current;
        if (fx != null)
        {
            fx.Recoil();
            fx.Slam(0.85f);
        }
        // 탄피: 총 몸통 오른쪽에서 위로 튀어 돌며 날아감 (게임 시간이라 슬로모션 동안 천천히)
        yield return new WaitForSecondsRealtime(0.04f);
        Vector3 muzzle = _sniperMuzzle ? _sniperMuzzle.position : _gun.Muzzle.position;
        Vector3 right = Vector3.Cross(Vector3.up, dir);
        right = right.sqrMagnitude > 1e-4f ? right.normalized : transform.right;
        Vector3 port = muzzle - dir * 0.55f + right * 0.06f + Vector3.up * 0.04f;
        Vector3 v = right * Random.Range(1.8f, 2.4f) + Vector3.up * Random.Range(2.2f, 2.8f) - dir * Random.Range(0.3f, 0.8f);
        SniperCasing.Eject(port, v, transform);
    }

    // 반동: 쏜 반대쪽으로 반 걸음. 처음에 확 밀리고 끝에서 멈춤 (실제 시간, 벽에 막히면 거기까지)
    void UpdatePush()
    {
        if (_pushDone >= 1f || !_mover) return;
        float t = Released;
        if (t < 0f) return;
        float k = Mathf.Clamp01(t / Mathf.Max(0.01f, recoilPushTime));
        float f = 1f - (1f - k) * (1f - k) * (1f - k);
        if (f > _pushDone) _mover.Shove(_pushDir * recoilPush * (f - _pushDone));
        _pushDone = f;
    }

    // 섬광: 총구에서 번쩍한 빛이 신전 전체를 잠깐 비춤. 풍경 셰이더(Stylized/AnimeSurface)가 전역 값 _SceneFlash를 읽음
    // (풍경은 점 조명을 받지 않고 해의 색도 1.1에서 자르므로 조명 대신 이렇게 더함)
    void BeginFlash(Vector3 muzzle)
    {
        if (templeFlash <= 0f) return;
        Shader.SetGlobalVector(SceneFlashPosId, new Vector4(muzzle.x, muzzle.y, muzzle.z, Mathf.Max(1f, templeFlashReach)));
        _flashAt = Time.unscaledTime;
        UpdateFlash();
    }

    void UpdateFlash()
    {
        if (_flashAt < 0f) return;
        float t = (Time.unscaledTime - _flashAt) / Mathf.Max(0.01f, templeFlashTime);
        if (t >= 1f) { EndFlash(); return; }
        float a = (1f - t) * (1f - t);   // 확 밝았다가 빠르게 꺼짐
        Shader.SetGlobalVector(SceneFlashId, (Vector4)(new Color(1f, 0.9f, 0.92f) * (templeFlash * a)));
    }

    void EndFlash()
    {
        Shader.SetGlobalVector(SceneFlashId, Vector4.zero);
        _flashAt = -10f;
    }

    // 총알이 날아간 만큼 늦게, 멀수록 조금 작게
    IEnumerator Impact(float distance)
    {
        yield return new WaitForSecondsRealtime(Mathf.Min(0.25f, distance / 900f));
        Sfx.Play("Sniper_Impact", Mathf.Lerp(1f, 0.55f, distance / 120f));
    }

    // ───────────────────────── 화면 ─────────────────────────

    void OnGUI()
    {
        if (Event.current.type != EventType.Repaint || GameMenu.IsOpen) return;
        GUI.depth = -30;
        DrawToast();
        if (_state == State.Idle) return;
        if (_scoped) DrawScope();
        var screen = new Rect(0f, 0f, Screen.width, Screen.height);
        // 시안 1: 임팩트 프레임 (멈춘 첫 순간 화면의 색을 뒤집음)
        float frame = Time.unscaledTime - _shotAt;
        if (draftFreeze && frame >= 0f && frame < Mathf.Min(impactFrameTime, freezeTime) && Invert())
            Graphics.DrawTexture(screen, Texture2D.whiteTexture, _invert);
        // 하얀 번쩍임은 뒤집힘이 끝난 뒤
        float flash = frame - (draftFreeze ? Mathf.Min(impactFrameTime, freezeTime) : 0f);
        if (frame >= 0f && flash >= 0f && flash < 0.14f)
        {
            GUI.color = new Color(1f, 1f, 1f, 0.5f * (1f - flash / 0.14f));
            GUI.DrawTexture(screen, Texture2D.whiteTexture);
        }
        GUI.color = Color.white;
    }

    bool Invert()
    {
        if (_invert) return true;
        var shader = Shader.Find("Hidden/C/SniperImpactFrame");
        if (!shader) return false;
        _invert = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        return true;
    }

    // ───────────────────────── 시안 켜고 끄기 · 소리 ─────────────────────────

    void DraftKeys()
    {
        var kb = Keyboard.current;
        if (kb == null || GameMenu.IsOpen) return;
        if (kb[draftFreezeKey].wasPressedThisFrame) Toast("시안 1 멈춤 · 임팩트 프레임", draftFreeze = !draftFreeze);
        if (kb[draftAudioKey].wasPressedThisFrame) Toast("시안 3 조준 중 소리 줄임 · 메아리", draftAudio = !draftAudio);
    }

    void Toast(string what, bool on)
    {
        _toast = what + (on ? ": 켬" : ": 끔");
        _toastAt = Time.unscaledTime;
    }

    void DrawToast()
    {
        float age = Time.unscaledTime - _toastAt;
        if (_toast == null || age > 1.6f) return;
        float scale = Screen.height / 720f;
        var style = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(20f * scale), alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
        float a = Mathf.Clamp01((1.6f - age) / 0.3f);
        var rect = new Rect(0f, Screen.height * 0.18f, Screen.width, 40f * scale);
        style.normal.textColor = new Color(0f, 0f, 0f, 0.7f * a);
        GUI.Label(new Rect(rect.x + 2f, rect.y + 2f, rect.width, rect.height), _toast, style);
        style.normal.textColor = new Color(1f, 1f, 1f, a);
        GUI.Label(rect, _toast, style);
    }

    // 시안 3: 조준경을 눈으로 가져가는 만큼 다른 소리를 줄이고 먹먹하게. 쏘면 저격 소리만 홀로 터지고 다른 소리는 천천히 돌아옴
    void UpdateAudio()
    {
        float duck = 1f, muffle = 0f;
        if (draftAudio && _state != State.Idle)
        {
            if (_state == State.Fired || _state == State.Fold)
            {
                float back = Mathf.SmoothStep(0f, 1f, (Released - 0.12f) / Mathf.Max(0.01f, duckRecover));
                if (_shotAt > 0f && Released < 0.12f + duckRecover) { duck = Mathf.Lerp(0.05f, 1f, back); muffle = Mathf.Lerp(scopeMuffle, 0f, back); }
            }
            else if (_scoped)
            {
                float k = Mathf.SmoothStep(0f, 1f, _scopeTime / Mathf.Max(0.01f, OpenAt));
                duck = Mathf.Lerp(1f, scopeDuck, k);
                muffle = scopeMuffle * k;
            }
        }
        _duck = duck;
        Sfx.Duck = duck;
        bool on = muffle > 0.001f;
        if (on || _muffled)
        {
            if (!_ear) _ear = ListenerMuffle.Find();
            if (_ear) { if (on) _ear.Set(muffle, 1f); else _ear.Clear(); }
            _muffled = on;
        }
    }

    static void Fill(Rect r)
    {
        if (r.width > 0f && r.height > 0f) GUI.DrawTexture(r, Texture2D.whiteTexture);
    }

    void DrawScope()
    {
        if (!_lens) MakeTextures();
        float w = Screen.width, h = Screen.height, scale = h / 720f;
        // 눈으로 가져가는 동안: 화면 가장자리부터 조준경 둘레가 조여 오고, 끝에서 잠깐 어두워짐(눈을 대는 순간).
        // 눈을 대면: 작은 구멍에서 렌즈가 열리고 조준선이 나타남
        float fullR = h * 0.47f, tunnelR = h * 0.2f;
        float radius, outside, shade, k;
        if (!_eyeOn)
        {
            float e = Raise01;
            float far = Mathf.Sqrt(w * w + h * h) * 0.62f;
            radius = Mathf.Lerp(far, tunnelR, Mathf.SmoothStep(0f, 1f, e));
            outside = Mathf.Clamp01(e * 1.6f);
            shade = Mathf.SmoothStep(0f, 1f, (e - 0.7f) / 0.3f);
            k = 0f;
        }
        else
        {
            float o = 1f - Mathf.Pow(1f - Open01, 3f);
            radius = Mathf.Lerp(tunnelR, fullR, o);
            outside = 1f;
            shade = 1f - Mathf.SmoothStep(0f, 1f, Open01 / 0.45f);
            k = o;
        }
        var c = new Vector2(w * 0.5f, h * 0.5f);
        // 픽셀에 맞춰 렌즈와 바깥 판이 겹치지도 벌어지지도 않게 함 (반투명일 때 겹치면 줄이 보임)
        float x0 = Mathf.Round(c.x - radius), y0 = Mathf.Round(c.y - radius);
        float x1 = Mathf.Round(c.x + radius), y1 = Mathf.Round(c.y + radius);
        var lens = Rect.MinMaxRect(x0, y0, x1, y1);

        // 렌즈 (가장자리로 어두워짐) 와 바깥의 검은 판
        GUI.color = new Color(1f, 1f, 1f, outside);
        GUI.DrawTexture(lens, _lens);
        GUI.color = new Color(0f, 0f, 0f, outside);
        var white = Texture2D.whiteTexture;
        Fill(Rect.MinMaxRect(0f, 0f, x0, h));
        Fill(Rect.MinMaxRect(x1, 0f, w, h));
        Fill(Rect.MinMaxRect(Mathf.Max(0f, x0), 0f, Mathf.Min(w, x1), y0));
        Fill(Rect.MinMaxRect(Mathf.Max(0f, x0), y1, Mathf.Min(w, x1), h));
        if (shade > 0.001f)
            GUI.DrawTexture(lens, white, ScaleMode.StretchToFill, true, 0f, new Color(0f, 0f, 0f, shade), 0f, radius);
        if (k <= 0f) { GUI.color = Color.white; return; }

        // 조준선: 가장자리의 굵은 기둥(좌 · 우 · 아래) + 가운데의 가는 선과 눈금. 준비되면 더 진해짐
        float ready = _ready ? 1f : 0f;
        GUI.color = new Color(0.03f, 0.02f, 0.03f, k * Mathf.Lerp(0.6f, 0.95f, ready));
        float thin = Mathf.Max(1f, 1.3f * scale), thick = 5f * scale;
        float inner = radius * 0.42f, gap = 7f * scale;
        GUI.DrawTexture(new Rect(c.x - radius, c.y - thick * 0.5f, radius - inner, thick), white);
        GUI.DrawTexture(new Rect(c.x + inner, c.y - thick * 0.5f, radius - inner, thick), white);
        GUI.DrawTexture(new Rect(c.x - thick * 0.5f, c.y + inner, thick, radius - inner), white);
        GUI.DrawTexture(new Rect(c.x - inner, c.y - thin * 0.5f, inner - gap, thin), white);
        GUI.DrawTexture(new Rect(c.x + gap, c.y - thin * 0.5f, inner - gap, thin), white);
        GUI.DrawTexture(new Rect(c.x - thin * 0.5f, c.y - radius, thin, radius - gap), white);
        GUI.DrawTexture(new Rect(c.x - thin * 0.5f, c.y + gap, thin, inner - gap), white);
        float step = radius * 0.085f;
        for (int i = 1; i * step < inner - step * 0.3f; i++)
        {
            float tick = (i % 2 == 0 ? 7f : 4f) * scale;
            float d = i * step;
            GUI.DrawTexture(new Rect(c.x - d - thin * 0.5f, c.y - tick * 0.5f, thin, tick), white);
            GUI.DrawTexture(new Rect(c.x + d - thin * 0.5f, c.y - tick * 0.5f, thin, tick), white);
            GUI.DrawTexture(new Rect(c.x - tick * 0.5f, c.y + d - thin * 0.5f, tick, thin), white);
            GUI.DrawTexture(new Rect(c.x - tick * 0.5f, c.y - d - thin * 0.5f, tick, thin), white);
        }

        // 가운데 점: 준비 전에는 흐린 회분홍, 준비되는 순간 하얗게 번쩍이며 커졌다가 진홍으로
        float since = Time.unscaledTime - _readyAt;
        float pop = _ready ? Mathf.Exp(-since * 9f) : 0f;
        Color dot = _ready ? Color.Lerp(UiTheme.Hot, Color.white, pop) : new Color(0.75f, 0.6f, 0.66f, 0.7f);
        float size = (_ready ? 7f + 9f * pop : 5f) * scale;
        GUI.color = new Color(dot.r, dot.g, dot.b, dot.a * k);
        GUI.DrawTexture(new Rect(c.x - size * 0.5f, c.y - size * 0.5f, size, size), _dot);
        if (_ready && pop > 0.02f)
        {
            float ring = (14f + 40f * (1f - pop)) * scale;
            GUI.color = new Color(1f, 1f, 1f, pop * 0.8f * k);
            GUI.DrawTexture(new Rect(c.x - ring * 0.5f, c.y - ring * 0.5f, ring, ring), white, ScaleMode.StretchToFill, true, 0f,
                GUI.color, 2f * scale, ring * 0.5f);
        }

        // 남은 조준 시간: 렌즈 아래쪽의 가는 줄
        float left = Mathf.Clamp01(1f - Mathf.Max(0f, Sighted) / Mathf.Max(0.01f, scopeLimit));
        float bar = radius * 0.5f * left;
        GUI.color = new Color(UiTheme.Hot.r, UiTheme.Hot.g, UiTheme.Hot.b, 0.85f * k);
        GUI.DrawTexture(new Rect(c.x - bar, c.y + radius * 0.8f, bar * 2f, Mathf.Max(1f, 2f * scale)), white);
    }

    void MakeTextures()
    {
        // 렌즈: 가운데는 투명, 바깥으로 갈수록 검게, 가장자리 안쪽에 가는 진홍 테, 원 밖은 완전히 검게
        const int N = 512;
        _lens = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
        var px = new Color32[N * N];
        var rim = new Color(0.42f, 0.05f, 0.16f);
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float dx = (x + 0.5f) / N * 2f - 1f, dy = (y + 0.5f) / N * 2f - 1f;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float vig = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.62f, 1f, d)) * 0.92f;
                float ring = Mathf.Exp(-Mathf.Pow((d - 0.955f) / 0.012f, 2f));
                float outside = Mathf.Clamp01((d - 0.992f) / 0.008f);
                float a = Mathf.Max(Mathf.Max(vig, ring * 0.5f), outside);
                Color col = Color.Lerp(Color.black, rim, ring * (1f - outside));
                px[y * N + x] = new Color(col.r, col.g, col.b, a);
            }
        _lens.SetPixels32(px);
        _lens.Apply(false, true);

        const int D = 64;
        _dot = new Texture2D(D, D, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
        var dp = new Color32[D * D];
        for (int y = 0; y < D; y++)
            for (int x = 0; x < D; x++)
            {
                float dx = (x + 0.5f) / D * 2f - 1f, dy = (y + 0.5f) / D * 2f - 1f;
                float a = Mathf.Clamp01((1f - Mathf.Sqrt(dx * dx + dy * dy)) * D * 0.5f);
                dp[y * D + x] = new Color(1f, 1f, 1f, a);
            }
        _dot.SetPixels32(dp);
        _dot.Apply(false, true);
    }
}
