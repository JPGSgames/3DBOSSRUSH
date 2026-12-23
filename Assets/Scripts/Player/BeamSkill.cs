using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Q: 총구에서 애니메이션풍 빔을 쏩니다 (effect.blend의 모양 · 타이밍).
/// 1) 모으기: 총구에 빛 구슬(BeamCharge)이 커지고 주변의 빛 알갱이가 빨려 들어감
/// 2) 뻗기: 가운데 기둥(BeamCore)과 꼬인 바깥 기둥(BeamSwirl)이 0.2초 만에 커지며 뻗어 나감
/// 3) 유지: 겨눈 곳(화면 가운데)을 따라가며, 벽 · 보스에 닿으면 거기서 멈추고 닿은 곳에 빛과 불꽃이 튐
/// 4) 사라지기: 가늘어지며 사라짐
/// 모양은 Resources/Effects/BeamShapes.fbx(effect.blend에서 41프레임 모양을 굳힌 것), 색은 셰이더 C/AnimeBeam(3단 색 + 흐르는 줄무늬).
/// 5) 끝: 빔 끝에서 폭발 + 화면 흔들림. 빔이 뻗는 순간엔 흑백 임팩트 프레임(캐릭터 실루엣). 캐릭터 동작은 아직 없습니다. 플레이가 시작되면 플레이어에 자동으로 붙어 씬은 고치지 않습니다. 수치는 모두 임시 값입니다.
/// </summary>
[DefaultExecutionOrder(120)] // 팔 · 의상이 자리를 잡은 뒤의 총구 위치에서 그림
public class BeamSkill : MonoBehaviour
{
    [Header("키 · 타이밍 (effect.blend 24fps 기준, 임시 값)")]
    public Key key = Key.Q;
    [Tooltip("켜면 이 스크립트가 직접 키를 받음. 랜덤 스킬(RandomSkill)이 붙으면 꺼지고 거기서 시작시킴")]
    public bool useOwnKey = true;
    [Tooltip("빛 구슬을 모으는 시간 (블렌드 1~36프레임)")]
    public float chargeTime = 35f / 24f;
    [Tooltip("컷인(BeamCutscene.play)을 켰을 때 모으는 시간 배율. 1보다 크면 컷인이 그만큼 느려짐 (임시 값)")]
    public float cutInSlow = 1.3f;
    /// <summary>실제로 모으는 시간 (컷인을 켜면 조금 길어짐)</summary>
    public float ChargeDuration => chargeTime * (_cutIn && _cutIn.play ? Mathf.Max(0.1f, cutInSlow) : 1f);
    BeamCutscene _cutIn;
    [Tooltip("빔이 뻗어 나가는 시간 (블렌드 36~41프레임)")]
    public float extendTime = 3f / 24f;
    [Tooltip("빔이 다 뻗은 뒤 유지되는 시간")]
    public float holdTime = 1.5f;
    [Tooltip("가늘어지며 사라지는 시간")]
    public float fadeTime = 0.25f;
    [Tooltip("빔이 끝난 뒤 추가 무적 시간 (초)")]
    public float safeAfterBeam = 2f;
    [Tooltip("끝난 뒤 다시 쓸 수 있을 때까지")]
    public float cooldown = 0.5f;

    // 컷인이 화면을 덮는 동안 보스가 움직여서, 컷인이 끝나자마자 나가는 빔은 맞히기 어려웠음 (플레이 의견)
    [Header("조준 (임시 값)")]
    [Tooltip("다 모은 뒤(컷인이 끝나고 원래 화면으로 돌아온 뒤) 쏘기 전에 조준하는 시간 (초). 0이면 예전처럼 바로 쏨")]
    public float aimTime = 1.2f;
    [Tooltip("조준하는 동안 왼쪽 클릭하면 기다리지 않고 바로 쏨")]
    public bool clickToFire = true;
    [Tooltip("조준하는 동안 총구에서 빔이 닿을 곳까지 점선을 긋고, 닿을 자리에 표시를 둠 (쏠 때가 다가올수록 빨리 깜빡이며 조여듦)")]
    public bool aimGuide = true;
    [ColorUsage(true, true)] public Color aimGuideColor = new Color(1.6f, 0.45f, 1.1f, 0.9f);
    [Tooltip("점선 굵기 (m)")]
    public float aimGuideWidth = 0.09f;
    [Tooltip("빔이 뻗는 순간의 흑백 화면과 잔상이 가리는 동안은 조준할 수 없으므로, 그만큼 빔을 더 오래 유지함. 1초당 피해를 그만큼 낮춰 다 맞혔을 때의 피해 · 경직은 그대로")]
    public bool holdAfterImpact = true;
    /// <summary>빔이 뻗은 뒤 임팩트 프레임(흑백 화면 + 잔상)이 화면을 가리는 시간</summary>
    float BlindTime => impactFrames && _impactFrame
        ? Mathf.Max(0f, impactFrameCount / Mathf.Max(1f, impactFrameRate) + impactAfterimage - extendTime) : 0f;
    /// <summary>실제로 빔을 유지하는 시간 (가려진 시간만큼 늘어남)</summary>
    float HoldDuration => holdTime + (holdAfterImpact ? BlindTime : 0f);

    [Header("피해 (임시 값)")]
    [Tooltip("빔에 닿은 보스가 1초에 받는 피해")]
    public float damagePerSecond = 23f;
    [Tooltip("피해를 주는 간격 (초)")]
    public float damageInterval = 0.15f;

    [Header("연출 카메라 (임시 값)")]
    [Tooltip("스킬을 쓰는 동안 카메라를 고정된 구도로 바꿈 (마우스 · 이동 입력은 멈춤)")]
    public bool cinematicCamera = true;
    [Tooltip("켜면 스킬을 쓰는 동안에도 마우스로 에임을 움직일 수 있음 (연출 카메라를 쓰지 않고 평소 카메라로). 이동은 여전히 멈춤")]
    public bool freeAim = true;
    /// <summary>연출 카메라를 실제로 쓰는지 (freeAim이면 쓰지 않음)</summary>
    bool CinemaOn => cinematicCamera && !freeAim;
    [Tooltip("총구 기준 카메라 자리: 오른쪽, 위, 뒤 (m). 모으는 동안 '가까이' 자리로 천천히 다가감")]
    public Vector3 shotFar = new Vector3(3.2f, 1.6f, 7.5f);
    public Vector3 shotNear = new Vector3(2.6f, 1.2f, 5.5f);
    [Tooltip("카메라가 바라보는 곳: 빔 방향으로 총구에서 이만큼 앞 (m)")]
    public float shotLookAhead = 12f;
    public float shotFov = 62f;
    [Tooltip("연출 카메라로 넘어가는 시간 / 원래 카메라로 돌아오는 시간 (초)")]
    public float shotBlendIn = 0.25f;
    public float shotBlendOut = 0.45f;
    [Tooltip("빔이 뻗는 순간 화면 흔들림 (m)")]
    public float shotShake = 0.18f;

    [Header("임팩트 프레임 (빔이 뻗는 순간, 임시 값)")]
    [Tooltip("빔이 뻗는 순간 화면을 흑백으로 끊고 집중선을 그리는 애니메이션식 연출")]
    public bool impactFrames = true;
    [Tooltip("몇 장 보여 줄지 (한 장마다 흑백이 뒤집힘)")]
    public int impactFrameCount = 4;
    [Tooltip("1초에 몇 장 (애니메이션은 보통 24)")]
    public float impactFrameRate = 24f;
    [Tooltip("마지막 장이 바로 끊기지 않고 잔상으로 서서히 사라지는 시간 (초, 0이면 뚝 끊김)")]
    public float impactAfterimage = 0.35f;
    [Tooltip("캐릭터(와 빔)를 배경과 반대 색의 실루엣으로 남김 (흰 바탕엔 검은 실루엣, 검은 바탕엔 흰 실루엣)")]
    public bool impactSilhouette = true;
    [Tooltip("켜면 배경을 단색 대신 원래 화면의 명암으로 흑백 처리")]
    public bool impactKeepScene = false;
    [Tooltip("impactKeepScene일 때: 이보다 밝은 곳은 흰색, 어두운 곳은 검은색")]
    [Range(0f, 1f)] public float impactThreshold = 0.33f;
    [Tooltip("집중선이 차지하는 정도")]
    [Range(0f, 1f)] public float impactLines = 0.4f;

    [Header("끝 폭발 (빔이 끝나는 순간, 임시 값)")]
    [Tooltip("빔이 끝나는 순간 빔 끝(닿은 곳)에서 폭발")]
    public bool endExplosion = true;
    [Tooltip("폭발 반지름 (m)")]
    public float blastRadius = 7f;
    [Tooltip("폭발이 커졌다 사라지는 시간 (초)")]
    public float blastTime = 0.7f;
    [Tooltip("폭발 순간 화면 흔들림 (m)")]
    public float blastShake = 0.5f;
    [Tooltip("흔들림이 잦아드는 시간 (초)")]
    public float blastShakeTime = 0.8f;
    [Tooltip("폭발 범위 안 보스가 받는 피해 (0이면 없음)")]
    public int blastDamage = 16;

    [Header("크기 (m, 임시 값)")]
    [Tooltip("가운데 기둥의 반지름. 꼬인 바깥 기둥은 블렌드와 같은 비율(약 2.4배)로 커짐")]
    public float coreRadius = 0.7f;
    [Tooltip("다 모았을 때 빛 구슬의 반지름")]
    public float chargeRadius = 1.4f;
    [Tooltip("파티클 크기 배율")]
    public float particleScale = 4f;
    [Tooltip("빔이 닿는 최대 거리")]
    public float maxRange = 40f;
    [Tooltip("총구에서 1 m 멀어질 때마다 빔이 굵어지는 비율 (0이면 끝까지 같은 굵기)")]
    public float widenPerMeter = 0.12f;
    [Tooltip("가장 굵어졌을 때 총구 쪽 굵기의 몇 배까지")]
    public float widenMax = 5f;
    [Tooltip("꼬인 바깥 기둥이 빔 길이에서 차지하는 비율 (블렌드: 0.56)")]
    [Range(0.1f, 1f)] public float swirlLengthShare = 0.56f;
    [Tooltip("꼬인 바깥 기둥이 빔을 축으로 도는 속도 (도/초)")]
    public float swirlSpin = 540f;
    [Tooltip("빔이 겨눈 곳을 따라가는 빠르기 (1/초)")]
    public float aimFollow = 12f;
    [Tooltip("두께가 깜빡이는 정도 (애니메이션처럼 초당 24번 바뀜)")]
    [Range(0f, 0.5f)] public float flicker = 0.15f;

    [Header("발사 연출 (Energy Beam 영상 느낌, 임시 값)")]
    [Tooltip("모으는 동안 손(총구)을 휘감아 도는 에너지 소용돌이 개수")]
    public int chargeWisps = 5;
    [Tooltip("총구에 빔과 수직으로 서는 커다란 빛 고리 (쏘는 동안 일렁임) + 발사 순간 퍼지는 충격파 고리")]
    public bool muzzleRing = true;
    [Tooltip("빔을 따라 앞으로 흘러가는 가는 빛줄기, 발사 순간 앞으로 터져 나가는 바람 줄기")]
    public bool beamStreaks = true;
    [Tooltip("빔이 사라진 자리에 남아 휘날리다 사라지는 먼지")]
    public bool residue = true;
    [Tooltip("먼지 색 (알파: 짙기)")]
    public Color residueColor = new Color(0.78f, 0.72f, 0.82f, 0.5f);
    [Tooltip("먼지가 남아 있는 시간 (초)")]
    public float residueTime = 1.8f;

    [Header("색 (임시 값)")]
    [ColorUsage(false, true)] public Color outerColor = new Color(2.2f, 0.35f, 0.95f);
    [ColorUsage(false, true)] public Color midColor = new Color(2.2f, 1.1f, 1.7f);
    [ColorUsage(false, true)] public Color coreColor = new Color(2.6f, 2.5f, 2.55f);

    enum Phase { Idle, Charge, Aim, Extend, Hold, Fade }

    public bool Active => _phase != Phase.Idle;
    /// <summary>빛 구슬을 모으는 중 (컷신이 읽음)</summary>
    public bool Charging => _phase == Phase.Charge;
    /// <summary>모으기 진행 0~1</summary>
    public float ChargeProgress => _phase == Phase.Charge ? Mathf.Clamp01(_phaseTime / Mathf.Max(0.01f, ChargeDuration)) : 1f;
    public Vector3 MuzzlePosition => Origin();
    public Vector3 BeamDirection => _dir;
    public Transform EffectRoot => _root;
    /// <summary>누군가 빔을 쓰는 중 (총 발사를 막는 데 씀)</summary>
    public static bool AnyActive { get; private set; }

    Phase _phase;
    float _phaseTime, _nextReady, _spin, _flick = 1f, _flickTimer, _length, _sparkleCarry;
    float _damageTimer, _damageCarry, _camWeight, _shake, _charged;
    Vector3 _aimTarget;
    Vector3 _dir, _shotOrigin, _anchorLocal;   // 연출 카메라 기준점: 총구 자리 (몸 기준으로 따라감)
    float _anchorYVelocity;
    bool _hasHit;
    Collider _hitCollider;
    GameObject _impactFrame;
    Material _impactFrameMat;
    float _impactFrameTime = -1f;
    Camera _camera;

    // 끝 폭발
    Transform _blastRoot, _blast, _blastShell;
    Material _blastMat, _blastShellMat;
    Light _blastLight;
    ParticleSystem _blastSparks, _blastFlash;
    float _blastTime = -1f, _blastShakeAmount;

    // 임팩트 프레임 실루엣
    Material _silMat;
    MaterialPropertyBlock _silProps;
    readonly List<Renderer> _silRenderers = new List<Renderer>();
    readonly Dictionary<SkinnedMeshRenderer, Mesh> _baked = new Dictionary<SkinnedMeshRenderer, Mesh>();
    Renderer[] _beamParticleRenderers; // 임팩트 프레임 동안 숨기는 빔 파티클 · 소용돌이 · 고리

    SimplePlayerMover _mover;
    PlayerOrbitCamera _cam;
    PlayerGun _gun;
    Transform _muzzle;

    Transform _root, _charge, _core, _swirl, _impact;
    Material _chargeMat, _coreMat, _swirlMat, _impactMat;
    Light _light;
    ParticleSystem _gather, _sparks, _sparkles, _impactSparks, _flash;
    // 발사 연출: 소용돌이 · 총구 고리 · 충격파 · 빔을 따라 놓인 빛 · 빛줄기 · 남는 먼지
    Transform[] _wisps;
    Material[] _wispMats;
    Quaternion[] _wispBase;
    Vector3[] _wispAxes;
    float[] _wispSpeeds, _wispSizes, _wispAngles;
    Transform _ring, _shockRing;
    Material _ringMat, _shockMat;
    Light[] _beamLights;
    ParticleSystem _streaks, _residue;
    float _streakCarry, _shockTime = -1f;
    readonly List<Renderer> _fxRenderers = new List<Renderer>();
    Material _dotMat, _starMat;
    readonly RaycastHit[] _hits = new RaycastHit[16];

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        foreach (var mover in FindObjectsByType<SimplePlayerMover>(FindObjectsSortMode.None))
            if (!mover.TryGetComponent(out BeamSkill _)) mover.gameObject.AddComponent<BeamSkill>();
    }

    void Awake()
    {
        _mover = GetComponent<SimplePlayerMover>();
        _cam = _mover ? _mover.orbitCamera : null;
        if (_cam == null) _cam = FindFirstObjectByType<PlayerOrbitCamera>();
        _camera = _cam ? _cam.GetComponent<Camera>() : Camera.main;
        foreach (var t in GetComponentsInChildren<Transform>(true))
            if (t.name == "Muzzle") { _muzzle = t; break; }
        if (!Build())
        {
            enabled = false;
            return;
        }
        if (!TryGetComponent(out _cutIn)) _cutIn = gameObject.AddComponent<BeamCutscene>(); // 모으는 동안 컷신
        if (!TryGetComponent(out TempleShotPose _)) gameObject.AddComponent<TempleShotPose>(); // 컷인 동안 총을 관자놀이에
    }

    void OnDisable()
    {
        if (_phase != Phase.Idle)
        {
            Sfx.Stop("Beam_Charge");
            Sfx.Stop("Beam_Fire");
        }
        if (_root) _root.gameObject.SetActive(false);
        _phase = Phase.Idle;
        _camWeight = 0f;
        LockInput(false);
        if (_cutIn) _cutIn.Stop(); // 메뉴가 열려 있으면 컷신이 스스로 끝나지 못하므로 바로 끊음
        EndImpactFrame();
        _blastTime = -1f;
        _blastShakeAmount = 0f;
        if (_blastRoot) _blastRoot.gameObject.SetActive(false);
    }

    readonly List<Material> _seeThrough = new List<Material>();

    // 빔을 쏘는 동안: 카메라와 캐릭터 사이의 보스를 비쳐 보이게 함 (끝나면 0으로 되돌림)
    void UpdateSeeThrough()
    {
        if (!AnyActive || !_camera) return;
        if (_seeThrough.Count == 0)
            foreach (var boss in BossTarget.All)
            {
                if (boss == null) continue;
                foreach (var r in boss.GetComponentsInChildren<Renderer>())
                    foreach (var m in r.materials)
                        if (m.HasProperty("_NearClip")) _seeThrough.Add(m);
            }
        float reach = Vector3.Distance(_camera.transform.position, transform.position) + 1f;
        foreach (var m in _seeThrough)
            if (m) m.SetFloat("_NearClip", reach);
    }

    void EndSeeThrough()
    {
        foreach (var m in _seeThrough)
            if (m) m.SetFloat("_NearClip", 0f);
        _seeThrough.Clear();
    }

    void LockInput(bool locked)
    {
        AnyActive = locked;
        if (_cam) _cam.beamView = locked;
        if (!locked) EndSeeThrough();
        if (_mover) _mover.inputLocked = locked;
        if (_cam) _cam.inputLocked = locked && CinemaOn;
    }

    void OnDestroy()
    {
        if (_root) Destroy(_root.gameObject);
        if (_impactFrame) Destroy(_impactFrame);
        if (_blastRoot) Destroy(_blastRoot.gameObject);
        foreach (var mesh in _baked.Values) if (mesh) Destroy(mesh);
    }

    // ───────────────────────── 입력 · 단계 ─────────────────────────

    /// <summary>지금 빔을 시작할 수 있는지 (쓰는 중 · 식히는 중 · 메뉴 · 쓰러짐이면 안 됨)</summary>
    public bool CanBegin =>
        _phase == Phase.Idle && !GameMenu.IsOpen && Time.timeScale > 0f && Time.time >= _nextReady && !(_mover && _mover.Down);

    /// <summary>다른 스크립트(RandomSkill)가 빔을 시작시킴</summary>
    public void StartBeam()
    {
        if (CanBegin) Begin();
    }

    void Update()
    {
        if (!useOwnKey || !CanBegin) return;
        var kb = Keyboard.current;
        if (kb != null && kb[key].wasPressedThisFrame) Begin();
    }

    void Begin()
    {
        _phase = Phase.Charge;
        _phaseTime = 0f;
        _aimTarget = AimPoint();   // Q를 누른 순간 조준점이 가리키던 곳
        _dir = (_aimTarget - Origin()).normalized;
        if (_dir.sqrMagnitude < 0.5f) _dir = transform.forward;
        _damageTimer = 0f;
        _damageCarry = 0f;
        _charged = 0f;
        _shotOrigin = Origin();
        _anchorLocal = transform.InverseTransformPoint(_shotOrigin);
        _anchorYVelocity = 0f;
        LockInput(true);
        Sfx.Play("Beam_Charge");
        FaceBeam();
        _root.gameObject.SetActive(true);
        _core.gameObject.SetActive(false);
        _swirl.gameObject.SetActive(false);
        _impact.gameObject.SetActive(false);
        _gather.Play();
    }

    void Next(Phase phase)
    {
        _phase = phase;
        _phaseTime = 0f;
        switch (phase)
        {
            case Phase.Extend:
                Sfx.Stop("Beam_Charge", 0.05f);
                Sfx.Play("Beam_Fire");
                _gather.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                _core.gameObject.SetActive(true);
                _swirl.gameObject.SetActive(true);
                _sparks.Play();
                _flash.transform.position = Origin();
                _flash.Emit(1);
                if (_cam) _cam.HitImpact();
                _shake = shotShake;
                _shockTime = muzzleRing ? 0f : -1f;
                EmitWind();
                if (impactFrames && _impactFrame) BeginImpactFrame();
                break;
            case Phase.Fade:
                _sparks.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                _impactSparks.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                if (endExplosion) Explode(Origin() + _dir * _length);
                EmitResidue();
                break;
            case Phase.Idle:
                _root.gameObject.SetActive(false);
                _nextReady = Time.time + cooldown;
                LockInput(false);
                // 빔이 끝난 직후 잠깐 더 무적 (쏘던 자리에서 바로 맞지 않게)
                if (TryGetComponent(out PlayerVitals vitals)) vitals.GrantFullSafe(safeAfterBeam);
                break;
        }
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f || GameMenu.IsOpen) return;

        UpdateSeeThrough();
        if (_phase != Phase.Idle)
        {
            _phaseTime += dt;
            // 다 모으면 컷인이 끝나고 조준 단계로. 조준 시간이 지나거나 왼쪽 클릭하면 쏨
            if (_phase == Phase.Charge && _phaseTime >= ChargeDuration) Next(aimTime > 0f ? Phase.Aim : Phase.Extend);
            else if (_phase == Phase.Aim && (_phaseTime >= aimTime || FirePressed())) Next(Phase.Extend);
            else if (_phase == Phase.Extend && _phaseTime >= extendTime) Next(Phase.Hold);
            else if (_phase == Phase.Hold && _phaseTime >= HoldDuration) Next(Phase.Fade);
            else if (_phase == Phase.Fade && _phaseTime >= fadeTime) Next(Phase.Idle);
        }
        if (_phase != Phase.Idle) UpdateBeam(dt);
        UpdateCamera(dt);
        if (_impactFrameTime >= 0f) UpdateImpactFrame(dt);
        if (_blastTime >= 0f) UpdateBlast(dt);
    }

    // ───────────────────────── 조준 표시 ─────────────────────────

    LineRenderer _guide, _guideMark;

    /// <summary>조준 단계의 점선(총구 → 닿을 곳)과 닿을 자리의 반짝이는 표시. 빔 파티클과 같은 셰이더(더하기 합성)</summary>
    void BuildAimGuide(Shader particleShader)
    {
        var dash = new Material(particleShader);
        dash.SetFloat("_Star", 0f);
        dash.SetFloat("_Core", 0.45f);
        dash.SetFloat("_Glow", 0.5f);
        dash.SetFloat("_Intensity", 1.6f);
        // 줄 방향으로 늘어난 알맹이가 이어져 점선이 됨
        _guide = NewGuideLine("BeamAimGuide", dash, LineTextureMode.Tile);
        _guide.textureScale = new Vector2(0.35f, 1f);

        var mark = new Material(particleShader);
        mark.SetFloat("_Star", 1.2f);
        mark.SetFloat("_Core", 0.2f);
        mark.SetFloat("_Intensity", 2.2f);
        _guideMark = NewGuideLine("BeamAimMark", mark, LineTextureMode.Stretch);
    }

    LineRenderer NewGuideLine(string name, Material material, LineTextureMode mode)
    {
        var go = new GameObject(name);
        go.transform.SetParent(_root, false);
        var line = go.AddComponent<LineRenderer>();
        line.useWorldSpace = true;
        line.positionCount = 2;
        line.sharedMaterial = material;
        line.textureMode = mode;
        line.alignment = LineAlignment.View;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        line.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        go.SetActive(false);
        return line;
    }

    /// <summary>조준 단계에서만: 빔이 나갈 길을 점선으로, 닿을 자리를 표시. 쏠 때가 다가올수록 빨리 깜빡이고 표시가 조여듦</summary>
    void UpdateAimGuide(Vector3 origin)
    {
        bool on = aimGuide && _phase == Phase.Aim && _guide && _guideMark;
        if (_guide) _guide.gameObject.SetActive(on);
        if (_guideMark) _guideMark.gameObject.SetActive(on);
        if (!on) return;

        float k = Mathf.Clamp01(_phaseTime / Mathf.Max(0.01f, aimTime));
        float blink = 0.7f + 0.3f * Mathf.Sin(_phaseTime * Mathf.Lerp(10f, 30f, k));
        Color color = aimGuideColor;
        color.a *= blink;
        Vector3 end = origin + _dir * _length;

        _guide.SetPosition(0, origin + _dir * Mathf.Min(chargeRadius, _length * 0.5f)); // 빛 구슬 바깥에서 시작
        _guide.SetPosition(1, end);
        _guide.widthMultiplier = aimGuideWidth;
        _guide.startColor = _guide.endColor = color;

        // 닿을 자리: 카메라를 향한 정사각형 하나. 아무것에도 닿지 않으면 작게
        float size = Mathf.Lerp(2.4f, 1f, k) * (_hasHit ? 1f : 0.5f);
        Vector3 right = _camera ? _camera.transform.right : transform.right;
        _guideMark.SetPosition(0, end - right * (size * 0.5f));
        _guideMark.SetPosition(1, end + right * (size * 0.5f));
        _guideMark.widthMultiplier = size;
        _guideMark.startColor = _guideMark.endColor = color;
    }

    /// <summary>조준하는 동안 왼쪽 클릭: 바로 쏨 (조준 단계에 막 들어온 순간의 클릭은 받지 않음)</summary>
    bool FirePressed()
    {
        var mouse = Mouse.current;
        return clickToFire && mouse != null && _phaseTime > 0.1f && mouse.leftButton.wasPressedThisFrame;
    }

    /// <summary>몸이 빔 방향을 바라보게 (스킬을 쓰는 동안 계속)</summary>
    void FaceBeam()
    {
        Vector3 flat = _dir;
        flat.y = 0f;
        if (_mover && flat.sqrMagnitude > 0.001f) _mover.transform.rotation = Quaternion.LookRotation(flat, Vector3.up);
    }

    void UpdateBeam(float dt)
    {
        // 연출 카메라를 쓰면 Q를 누른 순간 조준점이 가리키던 곳을 계속 정확히 겨눔 (몸이 돌며 총구가 움직여도 그 점을 향함).
        // 연출 카메라가 꺼져 있으면 지금 조준점을 부드럽게 따라감
        FaceBeam(); // 총구 자리를 재기 전에 몸부터 돌림
        Vector3 origin = Origin();
        bool follow = !CinemaOn;
        if (follow) _aimTarget = AimPoint();
        Vector3 want = _aimTarget - origin;
        if (want.sqrMagnitude > 0.25f)
            _dir = follow ? Vector3.Slerp(_dir, want.normalized, 1f - Mathf.Exp(-aimFollow * dt)).normalized : want.normalized;
        FaceBeam();
        _root.SetPositionAndRotation(origin, Quaternion.LookRotation(_dir));
        _length = CastLength(origin, _dir, out _hasHit, out _hitCollider);

        // 애니메이션처럼 1/24초마다 두께가 바뀜
        _flickTimer -= dt;
        if (_flickTimer <= 0f)
        {
            _flickTimer = 1f / 24f;
            _flick = 1f + Random.Range(-flicker, flicker);
        }

        // 빛 구슬: 모으기 · 뻗기 동안 커짐 (블렌드 1~41프레임, 크기 0.23 → 1)
        float chargeSpan = ChargeDuration + extendTime;
        float charged = _phase switch
        {
            Phase.Charge => _phaseTime / chargeSpan,
            Phase.Aim => ChargeDuration / chargeSpan,   // 다 모은 크기 그대로 기다림
            Phase.Extend => (ChargeDuration + _phaseTime) / chargeSpan,
            _ => 1f,
        };
        float grow = _phase switch
        {
            Phase.Charge or Phase.Aim => 0f,
            Phase.Extend => EaseOut(_phaseTime / extendTime),
            Phase.Hold => 1f,
            _ => 1f - Mathf.Clamp01(_phaseTime / fadeTime),
        };
        float fade = _phase == Phase.Fade ? Mathf.Clamp01(grow / 0.35f) : 1f; // 끝날 때는 가는 선이 될 때까지 밝기를 유지했다가 사라짐
        _charged = charged;

        float ball = chargeRadius * Mathf.Lerp(0.23f, 1f, EaseOut(charged)) * _flick * (_phase == Phase.Fade ? grow : 1f);
        if (_phase == Phase.Aim) ball *= 1f + 0.08f * Mathf.Sin(_phaseTime * 18f);   // 기다리는 동안 일렁임
        _charge.localScale = Vector3.one * ball;
        _chargeMat.SetFloat(FadeId, fade);
        UpdateAimGuide(origin);

        if (_phase != Phase.Charge && _phase != Phase.Aim)
        {
            // 뻗을 때는 앞으로 쭉 뻗고, 끝날 때는 길이는 그대로 둔 채 가는 선으로 줄어듦
            float r = coreRadius * (_phase == Phase.Fade ? grow * grow : grow) * _flick;
            float len = _phase == Phase.Fade ? _length : _length * grow;
            _core.localScale = new Vector3(r, r, len);
            _swirl.localScale = new Vector3(r, r, len * swirlLengthShare);
            _spin = Mathf.Repeat(_spin + swirlSpin * dt, 360f);
            _swirl.localRotation = Quaternion.Euler(0f, 0f, _spin);
            _coreMat.SetFloat(FadeId, fade);
            _swirlMat.SetFloat(FadeId, fade);
            SetWiden(_coreMat, len);
            SetWiden(_swirlMat, len * swirlLengthShare);

            bool hitting = _hasHit && grow > 0.5f && _phase != Phase.Fade;
            if (hitting) Damage(dt);
            _impact.gameObject.SetActive(_hasHit && grow > 0.5f);
            if (_impact.gameObject.activeSelf)
            {
                _impact.localPosition = new Vector3(0f, 0f, len);
                _impact.localScale = Vector3.one * coreRadius * 2.6f * _flick * grow * Widen(len);
                _impactMat.SetFloat(FadeId, fade);
            }
            _impactSparks.transform.position = origin + _dir * len;
            if (hitting && !_impactSparks.isEmitting) _impactSparks.Play();
            else if (!hitting && _impactSparks.isEmitting) _impactSparks.Stop(true, ParticleSystemStopBehavior.StopEmitting);

            _sparks.transform.SetPositionAndRotation(origin, _root.rotation);
            if (_phase != Phase.Fade) EmitSparkles(origin, len, dt);
        }
        else
        {
            _gather.transform.position = origin;
        }

        _light.intensity = Mathf.Lerp(3f, 20f, _phase == Phase.Charge || _phase == Phase.Aim ? charged : grow) * fade;
        UpdateFiringFx(origin, _phase == Phase.Fade ? _length : _length * grow, grow, fade, charged, dt);
    }

    // ───────────────────────── 조준 · 길이 ─────────────────────────

    Vector3 Origin() => _muzzle ? _muzzle.position : transform.position + Vector3.up * 1.2f + transform.forward * 0.4f;

    Vector3 AimPoint()
    {
        if (!_gun) TryGetComponent(out _gun);
        Camera camera = _cam ? _cam.GetComponent<Camera>() : Camera.main;
        if (_gun) return _gun.AimPoint(camera);
        return Origin() + transform.forward * maxRange;
    }

    /// <summary>빔이 닿는 길이. 플레이어 자신과 트리거는 무시</summary>
    float CastLength(Vector3 origin, Vector3 dir, out bool hit, out Collider hitCollider)
    {
        int count = Physics.RaycastNonAlloc(origin, dir, _hits, maxRange, ~0, QueryTriggerInteraction.Ignore);
        float best = maxRange;
        hit = false;
        hitCollider = null;
        for (int i = 0; i < count; i++)
        {
            if (_hits[i].transform.IsChildOf(transform)) continue;
            if (_hits[i].distance < best) { best = _hits[i].distance; hit = true; hitCollider = _hits[i].collider; }
        }
        return Mathf.Max(0.05f, best);
    }

    /// <summary>빔에 닿은 보스에게 damageInterval마다 피해</summary>
    void Damage(float dt)
    {
        _damageTimer += dt;
        if (_damageTimer < damageInterval) return;
        float elapsed = _damageTimer;
        _damageTimer = 0f;
        var boss = _hitCollider ? _hitCollider.GetComponentInParent<BossTarget>() : null;
        if (boss == null || boss.IsDead) return;
        // 유지 시간이 늘어난 만큼 1초당 피해를 낮춤: 끝까지 다 맞혔을 때의 피해는 holdTime 동안 damagePerSecond로 맞힌 것과 같음
        float hold = Mathf.Max(0.1f, HoldDuration);
        _damageCarry += damagePerSecond * (holdTime / hold) * elapsed;
        int damage = Mathf.FloorToInt(_damageCarry);
        if (damage <= 0) return;
        _damageCarry -= damage;
        // 빔을 끝까지 다 맞히면 경직 게이지가 난이도 비율만큼 참 (맞은 시간에 비례)
        boss.TakeHit(damage, _dir, null, false, Difficulty.BeamStunShare * elapsed / hold);
    }

    // ───────────────────────── 연출 카메라 ─────────────────────────

    /// <summary>
    /// 스킬을 쓰는 동안 카메라를 총구 오른쪽 뒤의 고정된 구도로 옮김 (컷신처럼).
    /// 자유시점 카메라(PlayerOrbitCamera)가 자리를 잡은 뒤 그 위에 섞어 덮으므로, 섞는 정도를 내리면 원래 카메라로 부드럽게 돌아옴
    /// </summary>
    void UpdateCamera(float dt)
    {
        if (_camera == null) return;
        if (!CinemaOn) { _camWeight = 0f; BlastShake(dt); return; }
        // 빔이 끝난 뒤에도 폭발이 커지는 동안은 구도를 잡고 있다가 원래 카메라로 돌아감
        bool hold = _phase != Phase.Idle || (_blastTime >= 0f && _blastTime < blastTime * 0.5f);
        float target = hold ? 1f : 0f;
        float time = target > _camWeight ? shotBlendIn : shotBlendOut;
        _camWeight = Mathf.MoveTowards(_camWeight, target, dt / Mathf.Max(0.01f, time));
        if (_camWeight <= 0f) { BlastShake(dt); return; }

        // 구도는 그대로 두고 캐릭터를 따라감 (점프 · 이동 관성으로 움직여도 화면 밖으로 나가지 않게). 높이는 살짝 늦게 따라가 덜 출렁임
        Vector3 follow = transform.TransformPoint(_anchorLocal);
        _shotOrigin.x = follow.x;
        _shotOrigin.z = follow.z;
        _shotOrigin.y = Mathf.SmoothDamp(_shotOrigin.y, follow.y, ref _anchorYVelocity, 0.08f, Mathf.Infinity, dt);

        Vector3 forward = _dir;
        forward.y = 0f;
        forward = forward.sqrMagnitude > 1e-4f ? forward.normalized : transform.forward;
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        Vector3 offset = Vector3.Lerp(shotFar, shotNear, EaseOut(_charged));   // 모으는 동안 천천히 다가감
        Vector3 position = _shotOrigin + right * offset.x + Vector3.up * offset.y - forward * offset.z;
        Quaternion rotation = Quaternion.LookRotation(_shotOrigin + _dir * shotLookAhead - position);

        _shake = Mathf.MoveTowards(_shake, 0f, dt * Mathf.Max(0.01f, shotShake) * 3f);
        Vector2 jitter = Random.insideUnitCircle * _shake;
        position += rotation * new Vector3(jitter.x, jitter.y, 0f);

        float w = Mathf.SmoothStep(0f, 1f, _camWeight);
        var t = _camera.transform;
        t.SetPositionAndRotation(Vector3.Lerp(t.position, position, w), Quaternion.Slerp(t.rotation, rotation, w));
        _camera.fieldOfView = Mathf.Lerp(_camera.fieldOfView, shotFov, w);
        BlastShake(dt);
    }

    /// <summary>폭발 흔들림: 카메라가 자리를 잡은 뒤 위치 · 기울기를 마구 흔들고 점점 잦아듦 (카메라는 매 프레임 자리를 새로 잡으므로 쌓이지 않음)</summary>
    void BlastShake(float dt)
    {
        if (_blastShakeAmount <= 0f) return;
        _blastShakeAmount = Mathf.MoveTowards(_blastShakeAmount, 0f, dt * blastShake / Mathf.Max(0.05f, blastShakeTime));
        float k = _blastShakeAmount;
        var t = _camera.transform;
        t.position += t.rotation * (Random.insideUnitSphere * k);
        t.rotation *= Quaternion.Euler(Random.Range(-1f, 1f) * k * 3f, Random.Range(-1f, 1f) * k * 3f, Random.Range(-1f, 1f) * k * 6f);
    }

    // ───────────────────────── 끝 폭발 ─────────────────────────

    void BuildBlast(Shader beamShader, Mesh sphereMesh, float sphereRadius)
    {
        _blastRoot = new GameObject("BeamBlastVFX").transform;

        // 가운데 불덩이: 빛 구슬과 같은 3단 색, 줄무늬가 빠르게 흐름
        _blastMat = new Material(_chargeMat);
        _blastMat.SetVector("_NoiseScale", new Vector4(10f, 4f, 0f, 0f));
        _blastMat.SetFloat("_StreakAmount", 0.45f);
        _blastMat.SetFloat("_ScrollSpeed", 7f);
        _blast = Ball("Blast", sphereMesh, sphereRadius, _blastMat);
        _blast.SetParent(_blastRoot, false);

        // 바깥 충격파: 바깥색 위주로 얇게 퍼지는 껍질
        _blastShellMat = new Material(_chargeMat);
        _blastShellMat.SetVector("_NoiseScale", new Vector4(14f, 3f, 0f, 0f));
        _blastShellMat.SetFloat("_MidEdge", 0.9f);
        _blastShellMat.SetFloat("_CoreEdge", 0.99f);
        _blastShellMat.SetFloat("_StreakAmount", 0.9f);
        _blastShellMat.SetFloat("_StreakCut", 0.55f);
        _blastShellMat.SetFloat("_Intensity", 0.7f);
        _blastShell = Ball("BlastShell", sphereMesh, sphereRadius, _blastShellMat);
        _blastShell.SetParent(_blastRoot, false);

        var lightObject = new GameObject("BlastLight");
        lightObject.transform.SetParent(_blastRoot, false);
        _blastLight = lightObject.AddComponent<Light>();
        _blastLight.type = LightType.Point;
        _blastLight.color = _light.color;
        _blastLight.shadows = LightShadows.None;
        _blastLight.enabled = false;

        Color pink = _light.color;
        Color light = Color.Lerp(pink, Color.white, 0.6f);

        // 사방으로 터져 나가는 불꽃
        _blastSparks = NewSystem("BlastSparks", _dotMat, out var main, out var emission, out var shape);
        _blastSparks.transform.SetParent(_blastRoot, false);
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.9f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(blastRadius * 2.5f, blastRadius * 6f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.06f * particleScale, 0.16f * particleScale);
        main.startColor = new ParticleSystem.MinMaxGradient(light, Color.white);
        main.gravityModifier = 1.2f;
        emission.enabled = false;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = blastRadius * 0.2f;
        var sr = _blastSparks.GetComponent<ParticleSystemRenderer>();
        sr.renderMode = ParticleSystemRenderMode.Stretch;
        sr.velocityScale = 0.04f;
        sr.lengthScale = 1.5f;
        FadeSize(_blastSparks, 1f, 0f);

        // 터지는 순간 크게 번쩍
        _blastFlash = NewSystem("BlastFlash", _starMat, out main, out emission, out shape);
        _blastFlash.transform.SetParent(_blastRoot, false);
        main.loop = false;
        main.startLifetime = 0.22f;
        main.startSpeed = 0f;
        main.startSize = blastRadius * 3.5f;
        main.startColor = Color.white;
        emission.enabled = false;
        shape.enabled = false;
        FadeSize(_blastFlash, 1f, 0.4f);

        _blast.gameObject.SetActive(false);
        _blastShell.gameObject.SetActive(false);
    }

    void Explode(Vector3 at)
    {
        _blastTime = 0f;
        _blastShakeAmount = blastShake;
        _blastRoot.position = at;
        _blastRoot.rotation = Random.rotation;
        _blastRoot.gameObject.SetActive(true);
        _blastSparks.Emit(Mathf.RoundToInt(160 * Mathf.Clamp(particleScale / 4f, 0.5f, 2f)));
        _blastFlash.Emit(1);
        if (_cam) _cam.HitImpact();
        Sfx.At("Beam_Blast", at);
        UpdateBlast(0f);

        if (blastDamage <= 0) return;
        var hit = new HashSet<BossTarget>();
        foreach (var c in Physics.OverlapSphere(at, blastRadius, ~0, QueryTriggerInteraction.Collide))
        {
            var boss = c.GetComponentInParent<BossTarget>();
            if (boss == null || boss.IsDead || !hit.Add(boss)) continue;
            Vector3 push = boss.transform.position - at;
            boss.TakeHit(blastDamage, push.sqrMagnitude > 1e-4f ? push.normalized : _dir, null, false, 0f);
        }
    }

    /// <summary>불덩이는 순식간에 커졌다 줄며 사라지고, 충격파는 계속 퍼지며 옅어짐. 애니메이션처럼 1/24초마다 크기가 툭툭 바뀜.
    /// 튄 불꽃은 끝난 뒤에도 제 수명대로 날아가다 사라짐</summary>
    void UpdateBlast(float dt)
    {
        _blastTime += dt;
        float t = _blastTime / Mathf.Max(0.05f, blastTime);
        bool on = t < 1f;
        _blast.gameObject.SetActive(on);
        _blastShell.gameObject.SetActive(on);
        _blastLight.enabled = on;
        if (!on) { _blastTime = -1f; return; }

        int step = Mathf.FloorToInt(_blastTime * 24f);
        float flick = 1f + ((step * 7919) % 3 - 1) * flicker * 0.6f;

        float core = EaseOut(Mathf.Clamp01(t * 3f)) * Mathf.Lerp(1f, 0.55f, Mathf.Clamp01((t - 0.3f) / 0.7f));
        _blast.localScale = Vector3.one * blastRadius * 0.75f * core * flick;
        _blastMat.SetFloat(FadeId, 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.4f, 1f, t)));

        _blastShell.localScale = Vector3.one * blastRadius * EaseOut(t) * 1.15f;
        _blastShell.localRotation = Quaternion.Euler(0f, _blastTime * 220f, 0f);
        _blastShellMat.SetFloat(FadeId, (1f - t) * (1f - t));

        _blastLight.range = blastRadius * 5f;
        _blastLight.intensity = 40f * (1f - t) * (1f - t);
    }

    // ───────────────────────── 임팩트 프레임 ─────────────────────────

    /// <summary>카메라 바로 앞에 화면 전체를 덮는 사각형을 붙여 둠 (평소에는 꺼 둠)</summary>
    void BuildImpactFrame()
    {
        var shader = Resources.Load<Shader>("ImpactFrame");
        if (shader == null || _camera == null) return;

        CopyScene(false);

        var mesh = new Mesh { name = "ImpactFrameQuad" };
        mesh.vertices = new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f) };
        mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1000f); // 화면에 늘 보이는 것으로 침 (정점 위치는 셰이더가 화면에 맞춤)

        _impactFrame = new GameObject("ImpactFrame");
        _impactFrame.transform.SetParent(_camera.transform, false);
        _impactFrame.transform.localPosition = new Vector3(0f, 0f, 1f);
        _impactFrame.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = _impactFrame.AddComponent<MeshRenderer>();
        _impactFrameMat = new Material(shader);
        r.sharedMaterial = _impactFrameMat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        _impactFrame.SetActive(false);
    }

    /// <summary>
    /// 빔이 뻗는 순간부터 impactFrameRate로 impactFrameCount장: 흰 바탕에 검은 그림자 ↔ 검은 바탕에 흰 그림자로 번갈아 뒤집히고,
    /// 세 번째 장은 빔 색으로 물듦. 집중선은 장마다 새로 그림 (총구에서 퍼짐)
    /// </summary>
    void BeginImpactFrame()
    {
        CopyScene(true);
        _impactFrameTime = 0f;
        // 실루엣으로 그릴 캐릭터 렌더러 (총 · 의상 포함, 지금 켜져 있는 것만)
        _silRenderers.Clear();
        if (impactSilhouette)
            foreach (var r in GetComponentsInChildren<Renderer>(false))
            {
                if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
                if (r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly) continue;
                if ((_camera.cullingMask & (1 << r.gameObject.layer)) == 0) continue;
                if (r is SkinnedMeshRenderer || (r is MeshRenderer && r.TryGetComponent(out MeshFilter mf) && mf.sharedMesh)) _silRenderers.Add(r);
            }
        if (_beamParticleRenderers == null)
        {
            var list = new List<Renderer>(_root.GetComponentsInChildren<ParticleSystemRenderer>(true));
            list.AddRange(_fxRenderers);
            _beamParticleRenderers = list.ToArray();
        }
    }

    /// <summary>
    /// 빔이 뻗는 순간부터 impactFrameRate로 impactFrameCount장: 흰 바탕 + 검은 실루엣 ↔ 검은 바탕 + 흰 실루엣으로 번갈아 뒤집힘.
    /// 캐릭터와 빔은 바탕과 반대 색 실루엣, 집중선은 장마다 새로 그림 (총구에서 퍼짐). 그동안 빔 파티클은 숨김
    /// </summary>
    void UpdateImpactFrame(float dt)
    {
        _impactFrameTime += dt;
        int frame = Mathf.FloorToInt(_impactFrameTime * Mathf.Max(1f, impactFrameRate));
        // 정해진 장 수가 끝나면 마지막 장을 잔상으로 남겨 서서히 옅어지게 함 (그동안 빔 · 파티클은 원래 색으로 돌아와 잔상 위로 보임)
        float tail = _impactFrameTime - impactFrameCount / Mathf.Max(1f, impactFrameRate);
        float opacity = 1f;
        if (tail >= 0f)
        {
            if (!impactFrames || tail >= impactAfterimage) { EndImpactFrame(); return; }
            opacity = 1f - tail / Mathf.Max(0.01f, impactAfterimage);
            opacity *= opacity;
            frame = impactFrameCount - 1;
        }
        else if (!impactFrames) { EndImpactFrame(); return; }
        bool afterimage = tail >= 0f;
        _impactFrame.SetActive(true);
        Vector3 center = _camera.WorldToViewportPoint(Origin());
        if (center.z < 0f) center = new Vector3(0.5f, 0.5f, 0f);
        bool whiteBack = frame % 2 == 0;
        Color dark = _impactFrameMat.GetColor(DarkId);
        Color ink = whiteBack ? dark : Color.white;   // 실루엣 색 = 바탕의 반대
        _impactFrameMat.SetFloat(InvertId, whiteBack ? 1f : 0f);
        _impactFrameMat.SetColor(LightId, Color.white);
        _impactFrameMat.SetVector(CenterId, new Vector4(center.x, center.y, 0f, 0f));
        _impactFrameMat.SetFloat(SceneId, impactKeepScene ? 1f : 0f);
        _impactFrameMat.SetFloat(ThresholdId, impactThreshold);
        _impactFrameMat.SetFloat(LinesId, impactLines);
        _impactFrameMat.SetFloat(SeedId, frame + 1);
        _impactFrameMat.SetFloat(OpacityId, opacity);

        SetBeamSilhouette(impactSilhouette && !afterimage, ink);
        foreach (var pr in _beamParticleRenderers) if (pr) pr.enabled = afterimage;
        ink.a = opacity;
        if (impactSilhouette) DrawSilhouette(ink);
    }

    /// <summary>임팩트 프레임 셰이더는 불투명 물체가 그려진 화면을 읽음. 화면 전체를 복사하는 일이라 그동안에만 켬</summary>
    void CopyScene(bool on)
    {
        if (_camera && _camera.TryGetComponent(out UniversalAdditionalCameraData data))
            data.requiresColorOption = on ? CameraOverrideOption.On : CameraOverrideOption.Off;
    }

    void EndImpactFrame()
    {
        if (_impactFrame) CopyScene(false);
        _impactFrameTime = -1f;
        if (_impactFrame) _impactFrame.SetActive(false);
        if (_coreMat) SetBeamSilhouette(false, Color.black);
        if (_beamParticleRenderers != null)
            foreach (var pr in _beamParticleRenderers) if (pr) pr.enabled = true;
    }

    /// <summary>빔 · 빛 구슬을 한 색으로 덮어 그리게 하거나(임팩트 프레임) 원래대로 더해 그리게 함</summary>
    void SetBeamSilhouette(bool on, Color ink)
    {
        foreach (var m in new[] { _coreMat, _swirlMat, _chargeMat, _impactMat })
        {
            m.SetFloat(SilhouetteId, on ? 1f : 0f);
            m.SetColor(SilColorId, ink);
            m.SetFloat(SrcBlendId, (float)UnityEngine.Rendering.BlendMode.One);
            m.SetFloat(DstBlendId, on ? (float)UnityEngine.Rendering.BlendMode.Zero : (float)UnityEngine.Rendering.BlendMode.One);
        }
    }

    /// <summary>
    /// 캐릭터를 이번 프레임에만 한 색으로 다시 그림 (화면을 덮는 임팩트 프레임 위). 스키닝된 메시는 지금 자세를 굳혀서 그림.
    /// 머리카락처럼 알파로 잘라 내는 재질은 그 텍스처의 알파로 똑같이 잘라 냄
    /// </summary>
    void DrawSilhouette(Color ink)
    {
        if (_silMat == null)
        {
            var shader = Resources.Load<Shader>("FlatSilhouette");
            if (shader == null) return;
            _silMat = new Material(shader);
            _silProps = new MaterialPropertyBlock();
        }
        foreach (var r in _silRenderers)
        {
            if (!r || !r.enabled || !r.gameObject.activeInHierarchy) continue;
            Mesh mesh;
            Matrix4x4 matrix;
            if (r is SkinnedMeshRenderer skinned)
            {
                if (!skinned.sharedMesh) continue;
                if (!_baked.TryGetValue(skinned, out mesh) || !mesh)
                {
                    mesh = new Mesh { name = skinned.name + "_Silhouette" };
                    mesh.MarkDynamic();
                    _baked[skinned] = mesh;
                }
                skinned.BakeMesh(mesh, true);
                Transform t = skinned.transform;
                matrix = Matrix4x4.TRS(t.position, t.rotation, Vector3.one);
            }
            else
            {
                mesh = r.GetComponent<MeshFilter>().sharedMesh;
                matrix = r.transform.localToWorldMatrix;
            }
            var materials = r.sharedMaterials;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                Material source = materials.Length > 0 ? materials[Mathf.Min(s, materials.Length - 1)] : null;
                _silProps.Clear();
                _silProps.SetColor(ColorId, ink);
                Texture alphaTex = null;
                string texName = source && source.HasProperty("_BaseMap") ? "_BaseMap" : source && source.HasProperty("_MainTex") ? "_MainTex" : null;
                if (texName != null) alphaTex = source.GetTexture(texName);
                if (alphaTex != null && UsesAlpha(source))
                {
                    Vector2 scale = source.GetTextureScale(texName), offset = source.GetTextureOffset(texName);
                    _silProps.SetTexture(MainTexId, alphaTex);
                    _silProps.SetVector(MainTexStId, new Vector4(scale.x, scale.y, offset.x, offset.y));
                    _silProps.SetFloat(CutoffId, source.HasProperty("_Cutoff") ? Mathf.Max(0.05f, source.GetFloat("_Cutoff")) : 0.5f);
                }
                else
                {
                    _silProps.SetTexture(MainTexId, Texture2D.whiteTexture);
                    _silProps.SetVector(MainTexStId, new Vector4(1f, 1f, 0f, 0f));
                    _silProps.SetFloat(CutoffId, -1f);
                }
                Graphics.DrawMesh(mesh, matrix, _silMat, r.gameObject.layer, _camera, s, _silProps, false, false);
            }
        }
    }

    /// <summary>알파로 잘라 내거나 반투명으로 그리는 재질인지 (머리카락 · 장식 카드 등)</summary>
    static bool UsesAlpha(Material m)
    {
        if (m == null) return false;
        if (m.IsKeywordEnabled("_ALPHATEST_ON") || m.renderQueue >= 2450) return true;
        return m.HasProperty("_AlphaClip") && m.GetFloat("_AlphaClip") > 0.5f;
    }

    static readonly int DarkId = Shader.PropertyToID("_Dark");
    static readonly int OpacityId = Shader.PropertyToID("_Opacity");
    static readonly int SceneId = Shader.PropertyToID("_SceneAmount");
    static readonly int SilhouetteId = Shader.PropertyToID("_Silhouette");
    static readonly int SilColorId = Shader.PropertyToID("_SilColor");
    static readonly int SrcBlendId = Shader.PropertyToID("_SrcBlend");
    static readonly int DstBlendId = Shader.PropertyToID("_DstBlend");
    static readonly int ColorId = Shader.PropertyToID("_Color");
    static readonly int MainTexId = Shader.PropertyToID("_MainTex");
    static readonly int MainTexStId = Shader.PropertyToID("_MainTex_ST");
    static readonly int CutoffId = Shader.PropertyToID("_Cutoff");

    static readonly int InvertId = Shader.PropertyToID("_Invert");
    static readonly int LightId = Shader.PropertyToID("_Light");
    static readonly int CenterId = Shader.PropertyToID("_Center");
    static readonly int ThresholdId = Shader.PropertyToID("_Threshold");
    static readonly int LinesId = Shader.PropertyToID("_LineAmount");
    static readonly int SeedId = Shader.PropertyToID("_Seed");

    /// <summary>총구에서 meters만큼 떨어진 곳의 굵기 배율 (셰이더 C/AnimeBeam과 같은 식)</summary>
    float Widen(float meters) => Mathf.Min(1f + widenPerMeter * Mathf.Max(0f, meters), Mathf.Max(1f, widenMax));

    void SetWiden(Material m, float worldLength)
    {
        m.SetFloat(BeamLengthId, worldLength);
        m.SetFloat(WidenId, widenPerMeter);
        m.SetFloat(WidenMaxId, widenMax);
    }

    static readonly int BeamLengthId = Shader.PropertyToID("_BeamLength");
    static readonly int WidenId = Shader.PropertyToID("_Widen");
    static readonly int WidenMaxId = Shader.PropertyToID("_WidenMax");

    static float EaseOut(float t)
    {
        t = Mathf.Clamp01(t);
        return 1f - (1f - t) * (1f - t) * (1f - t);
    }

    static readonly int FadeId = Shader.PropertyToID("_Fade");

    // ───────────────────────── 만들기 ─────────────────────────

    bool Build()
    {
        var shapes = Resources.Load<GameObject>("Effects/BeamShapes");
        var beamShader = Resources.Load<Shader>("AnimeBeam");
        var particleShader = Resources.Load<Shader>("BeamParticle");
        if (!shapes || !beamShader || !particleShader)
        {
            Debug.LogWarning("BeamSkill: Resources의 빔 모양(Effects/BeamShapes)이나 셰이더(AnimeBeam, BeamParticle)를 찾지 못해 빔을 끕니다.");
            return false;
        }
        Mesh coreMesh = null, swirlMesh = null, chargeMesh = null;
        foreach (var mf in shapes.GetComponentsInChildren<MeshFilter>(true))
            if (mf.name.Contains("BeamCore")) coreMesh = mf.sharedMesh;
            else if (mf.name.Contains("BeamSwirl")) swirlMesh = mf.sharedMesh;
            else if (mf.name.Contains("BeamCharge")) chargeMesh = mf.sharedMesh;
        if (!coreMesh || !swirlMesh || !chargeMesh)
        {
            Debug.LogWarning("BeamSkill: BeamShapes.fbx에서 BeamCore · BeamSwirl · BeamCharge 메시를 찾지 못해 빔을 끕니다.");
            return false;
        }

        _root = new GameObject("BeamVFX").transform;

        // 기둥 메시: 가장 긴 축을 빔 방향(+Z)으로 돌리고, 가운데 기둥의 반지름이 1, 길이가 1이 되게 맞춤
        MeshAxis(coreMesh, out Vector3 coreAxis, out float coreLength, out float coreRadiusMesh);
        MeshAxis(swirlMesh, out Vector3 swirlAxis, out float swirlLength, out _);

        _coreMat = BeamMaterial(beamShader, coreAxis, coreLength);
        _coreMat.SetVector("_NoiseScale", new Vector4(5f, 6f, 0f, 0f));
        _coreMat.SetFloat("_StreakAmount", 0.25f);
        _coreMat.SetFloat("_ScrollSpeed", 6f);
        _core = Pillar("Core", coreMesh, coreAxis, coreLength, coreRadiusMesh, _coreMat);

        _swirlMat = BeamMaterial(beamShader, swirlAxis, swirlLength);
        _swirlMat.SetVector("_NoiseScale", new Vector4(7f, 4f, 0f, 0f));
        _swirlMat.SetFloat("_StreakAmount", 0.85f);
        _swirlMat.SetFloat("_StreakCut", 0.5f);
        _swirlMat.SetFloat("_ScrollSpeed", 4f);
        _swirlMat.SetFloat("_MidEdge", 0.6f);
        _swirlMat.SetFloat("_CoreEdge", 0.92f);
        _swirlMat.SetFloat("_EndSoft", 0.25f);
        _swirlMat.SetFloat("_Intensity", 0.8f);
        _swirl = Pillar("Swirl", swirlMesh, swirlAxis, swirlLength, coreRadiusMesh, _swirlMat);

        float sphereRadius = Mathf.Max(chargeMesh.bounds.extents.x, chargeMesh.bounds.extents.y, chargeMesh.bounds.extents.z);
        _chargeMat = BeamMaterial(beamShader, Vector3.up, sphereRadius);
        _chargeMat.SetVector("_NoiseScale", new Vector4(8f, 3f, 0f, 0f));
        _chargeMat.SetFloat("_StreakAmount", 0.3f);
        _chargeMat.SetFloat("_EndSoft", 0f);
        _chargeMat.SetFloat("_MidEdge", 0.3f);
        _chargeMat.SetFloat("_CoreEdge", 0.65f);
        _charge = Ball("Charge", chargeMesh, sphereRadius, _chargeMat);

        _impactMat = new Material(_chargeMat);
        _impact = Ball("Impact", chargeMesh, sphereRadius, _impactMat);

        var lightObject = new GameObject("BeamLight");
        lightObject.transform.SetParent(_root, false);
        lightObject.transform.localPosition = new Vector3(0f, 0f, 0.3f);
        _light = lightObject.AddComponent<Light>();
        _light.type = LightType.Point;
        _light.color = outerColor.linear.maxColorComponent > 0f ? (outerColor / outerColor.maxColorComponent) : Color.magenta;
        _light.range = 25f;
        _light.shadows = LightShadows.None;

        _dotMat = new Material(particleShader);
        _dotMat.SetFloat("_Star", 0f);
        _dotMat.SetFloat("_Core", 0.35f);
        _starMat = new Material(particleShader);
        _starMat.SetFloat("_Star", 1.2f);
        _starMat.SetFloat("_Core", 0.18f);
        BuildParticles();
        BuildImpactFrame();
        BuildBlast(beamShader, chargeMesh, sphereRadius);
        BuildFiringFx();
        KillSilhouetteScreen.Keep(_root);
        KillSilhouetteScreen.Keep(_blastRoot);
        BuildAimGuide(particleShader);

        _root.gameObject.SetActive(false);
        return true;
    }

    Material BeamMaterial(Shader shader, Vector3 axis, float length)
    {
        var m = new Material(shader);
        m.SetColor("_Color", outerColor);
        m.SetColor("_MidColor", midColor);
        m.SetColor("_CoreColor", coreColor);
        m.SetVector("_Axis", axis);
        m.SetFloat("_AxisLength", length);
        return m;
    }

    /// <summary>메시의 가장 긴 축(원점에서 뻗는 쪽)과 그 길이, 그 축에 수직인 반지름</summary>
    static void MeshAxis(Mesh mesh, out Vector3 axis, out float length, out float radius)
    {
        Bounds b = mesh.bounds;
        int k = 0;
        for (int i = 1; i < 3; i++)
            if (b.size[i] > b.size[k]) k = i;
        float sign = b.center[k] >= 0f ? 1f : -1f;
        axis = Vector3.zero;
        axis[k] = sign;
        length = sign > 0f ? b.max[k] : -b.min[k];
        radius = 0f;
        for (int i = 0; i < 3; i++)
            if (i != k) radius = Mathf.Max(radius, b.extents[i]);
    }

    /// <summary>빔 기둥: 바깥(holder)의 크기 (반지름, 반지름, 길이)가 곧 실제 크기(m)가 되게 메시를 맞춰 둠</summary>
    Transform Pillar(string name, Mesh mesh, Vector3 axis, float length, float radius, Material material)
    {
        var holder = new GameObject(name).transform;
        holder.SetParent(_root, false);
        var body = new GameObject(name + "Mesh").transform;
        body.SetParent(holder, false);
        body.localRotation = Quaternion.FromToRotation(axis, Vector3.forward);
        Vector3 scale = Vector3.one / Mathf.Max(1e-4f, radius);
        for (int i = 0; i < 3; i++)
            if (Mathf.Abs(axis[i]) > 0.5f) scale[i] = 1f / Mathf.Max(1e-4f, length);
        body.localScale = scale;
        body.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = body.gameObject.AddComponent<MeshRenderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        // 셰이더가 멀리 갈수록 굵게 넓히므로, 화면 가장자리에서 잘려 사라지지 않게 범위를 넉넉히 잡음
        Bounds bounds = mesh.bounds;
        bounds.Expand(Vector3.one * radius * 16f);
        r.localBounds = bounds;
        return holder;
    }

    /// <summary>빛 구슬: 바깥의 크기가 곧 반지름(m)</summary>
    Transform Ball(string name, Mesh mesh, float radius, Material material)
    {
        var holder = new GameObject(name).transform;
        holder.SetParent(_root, false);
        var body = new GameObject(name + "Mesh").transform;
        body.SetParent(holder, false);
        body.localScale = Vector3.one / Mathf.Max(1e-4f, radius);
        body.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = body.gameObject.AddComponent<MeshRenderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        return holder;
    }

    // ───────────────────────── 발사 연출 ─────────────────────────

    void BuildFiringFx()
    {
        var shader = Resources.Load<Shader>("EnergyWisp");
        Color pink = _light.color;

        if (shader != null)
        {
            // 모으기: 손을 휘감아 도는 초승달 모양 에너지 (머리는 밝고 꼬리는 흐려짐)
            var arc = RibbonMesh("WispArc", 32, 230f, 1f, 0.42f, true);
            int n = Mathf.Max(0, chargeWisps);
            _wisps = new Transform[n];
            _wispMats = new Material[n];
            _wispBase = new Quaternion[n];
            _wispAxes = new Vector3[n];
            _wispSpeeds = new float[n];
            _wispSizes = new float[n];
            _wispAngles = new float[n];
            for (int i = 0; i < n; i++)
            {
                var m = WispMaterial(shader, i * 3.7f);
                m.SetVector("_NoiseScale", new Vector4(6f, 2f, 0f, 0f));
                m.SetVector("_Scroll", new Vector4(-3f, 0f, 0f, 0f));
                m.SetFloat("_TailSoft", 0.75f);
                m.SetFloat("_HeadSoft", 0.12f);
                m.SetFloat("_Breakup", 0.55f);
                _wispMats[i] = m;
                _wisps[i] = FxMesh("Wisp" + i, arc, m);
                _wispBase[i] = Random.rotation;
                _wispAxes[i] = Random.onUnitSphere;
                _wispSpeeds[i] = Random.Range(420f, 780f);
                _wispSizes[i] = Random.Range(0.85f, 1.3f);
                _wispAngles[i] = Random.Range(0f, 360f);
            }

            // 총구 고리: 빔과 수직인 커다란 빛 고리 (옆에서 보면 세로로 선 빛의 칼날), 바깥으로 뻗는 결이 흐름
            var ring = RibbonMesh("FlareRing", 72, 360f, 0.78f, 0.44f, false);
            _ringMat = WispMaterial(shader, 1.3f);
            _ringMat.SetFloat("_Center", 0.78f);
            _ringMat.SetFloat("_HalfWidth", 0.5f);
            _ringMat.SetFloat("_TailSoft", 0f);
            _ringMat.SetFloat("_HeadSoft", 0f);
            _ringMat.SetVector("_NoiseScale", new Vector4(36f, 1.5f, 0f, 0f));
            _ringMat.SetVector("_Scroll", new Vector4(0.2f, -2f, 0f, 0f));
            _ringMat.SetFloat("_Breakup", 0.75f);
            _ringMat.SetFloat("_EdgeCut", 0.16f);
            _ringMat.SetFloat("_CoreCut", 0.5f);
            _ringMat.SetFloat("_Glow", 0.5f);
            _ring = FxMesh("MuzzleRing", ring, _ringMat);

            // 발사 순간 앞으로 퍼져 나가는 충격파 고리
            _shockMat = new Material(_ringMat);
            _shockMat.SetFloat("_Center", 0.9f);
            _shockMat.SetFloat("_HalfWidth", 0.3f);
            _shockMat.SetVector("_NoiseScale", new Vector4(48f, 1f, 0f, 0f));
            _shockMat.SetFloat("_Breakup", 0.4f);
            _shockRing = FxMesh("ShockRing", ring, _shockMat);
        }

        // 빔을 따라 바닥 · 주변을 물들이는 빛
        _beamLights = new Light[3];
        for (int i = 0; i < _beamLights.Length; i++)
        {
            var go = new GameObject("BeamLight" + (i + 1));
            go.transform.SetParent(_root, false);
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = pink;
            l.shadows = LightShadows.None;
            _beamLights[i] = l;
        }

        // 빔을 따라 흘러가는 가는 빛줄기 (발사 순간 바람 줄기도 같이 씀)
        _streaks = NewSystem("BeamStreaks", _dotMat, out var main, out var emission, out var shape);
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.12f, 0.25f);
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.025f * particleScale, 0.05f * particleScale);
        main.startColor = new ParticleSystem.MinMaxGradient(Color.Lerp(pink, Color.white, 0.7f), Color.white);
        emission.enabled = false;
        shape.enabled = false;
        var sr = _streaks.GetComponent<ParticleSystemRenderer>();
        sr.renderMode = ParticleSystemRenderMode.Stretch;
        sr.velocityScale = 0.06f;
        sr.lengthScale = 1f;
        FadeSize(_streaks, 1f, 0.3f);

        // 빔이 사라진 자리에 남아 흩날리는 먼지 (빔이 꺼져도 남도록 폭발 쪽에 둠)
        var dustShader = Resources.Load<Shader>("SoftDust");
        if (dustShader == null) return;
        _residue = NewSystem("BeamDust", new Material(dustShader), out main, out emission, out shape);
        _residue.transform.SetParent(_blastRoot, false);
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(residueTime * 0.6f, residueTime);
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(coreRadius * 1.2f, coreRadius * 2.8f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.gravityModifier = -0.02f;   // 아주 살짝 떠오름
        main.maxParticles = 600;
        emission.enabled = false;
        shape.enabled = false;
        // 바람에 휘날리듯 흐트러지며, 점점 느려짐
        var noise = _residue.noise;
        noise.enabled = true;
        noise.strength = 1.2f;
        noise.frequency = 0.35f;
        noise.scrollSpeed = 0.4f;
        var limit = _residue.limitVelocityOverLifetime;
        limit.enabled = true;
        limit.limit = 20f;
        limit.drag = 1.2f;
        var spin = _residue.rotationOverLifetime;
        spin.enabled = true;
        spin.z = new ParticleSystem.MinMaxCurve(-0.8f, 0.8f);
        // 퍼지며 커지고, 금방 짙어졌다가 천천히 옅어짐
        var size = _residue.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.6f, 1f, 1.8f));
        var color = _residue.colorOverLifetime;
        color.enabled = true;
        var fadeOut = new Gradient();
        fadeOut.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(0.6f, 0.5f), new GradientAlphaKey(0f, 1f) });
        color.color = fadeOut;
    }

    Material WispMaterial(Shader shader, float seed)
    {
        var m = new Material(shader);
        m.SetColor("_Color", outerColor);
        m.SetColor("_CoreColor", coreColor);
        m.SetFloat("_Seed", seed);
        return m;
    }

    Transform FxMesh(string name, Mesh mesh, Material material)
    {
        var go = new GameObject(name);
        go.transform.SetParent(_root, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        _fxRenderers.Add(r);
        go.SetActive(false);
        return go.transform;
    }

    /// <summary>XY 평면의 원호 띠 (Z축을 돎). u: 원호를 따라 0→1, v: 안쪽 0 → 바깥 1. taper면 양 끝이 가늘어짐</summary>
    static Mesh RibbonMesh(string name, int segments, float arcDegrees, float radius, float width, bool taper)
    {
        var vertices = new Vector3[(segments + 1) * 2];
        var uvs = new Vector2[vertices.Length];
        var triangles = new int[segments * 6];
        bool full = arcDegrees >= 359.9f;
        for (int i = 0; i <= segments; i++)
        {
            float u = i / (float)segments;
            float a = (full ? u : u - 0.5f) * arcDegrees * Mathf.Deg2Rad;
            var d = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
            float w = width * 0.5f * (taper ? 0.2f + 0.8f * Mathf.Sin(u * Mathf.PI) : 1f);
            vertices[i * 2] = d * (radius - w);
            vertices[i * 2 + 1] = d * (radius + w);
            uvs[i * 2] = new Vector2(u, 0f);
            uvs[i * 2 + 1] = new Vector2(u, 1f);
            if (i == segments) break;
            int t = i * 6, v = i * 2;
            triangles[t] = v; triangles[t + 1] = v + 1; triangles[t + 2] = v + 2;
            triangles[t + 3] = v + 1; triangles[t + 4] = v + 3; triangles[t + 5] = v + 2;
        }
        var mesh = new Mesh { name = name, vertices = vertices, uv = uvs, triangles = triangles };
        mesh.RecalculateBounds();
        return mesh;
    }

    void UpdateFiringFx(Vector3 origin, float len, float grow, float fade, float charged, float dt)
    {
        // 소용돌이: 모으는 동안 커지며 빠르게 돌고, 쏘는 순간 확 퍼지며 사라짐
        if (_wisps != null)
        {
            bool on = _phase == Phase.Charge || _phase == Phase.Aim || _phase == Phase.Extend;
            float burst = _phase == Phase.Extend ? EaseOut(_phaseTime / Mathf.Max(0.01f, extendTime)) : 0f;
            for (int i = 0; i < _wisps.Length; i++)
            {
                _wisps[i].gameObject.SetActive(on);
                if (!on) continue;
                _wispBase[i] = Quaternion.AngleAxis(90f * dt, _wispAxes[i]) * _wispBase[i];
                _wispAngles[i] = Mathf.Repeat(_wispAngles[i] + _wispSpeeds[i] * (1f + charged) * dt, 360f);
                _wisps[i].localRotation = _wispBase[i] * Quaternion.Euler(0f, 0f, _wispAngles[i]);
                float size = chargeRadius * _wispSizes[i] * Mathf.Lerp(0.45f, 1.25f, EaseOut(charged)) * (1f + burst * 1.6f) * _flick;
                _wisps[i].localScale = Vector3.one * size;
                _wispMats[i].SetFloat(FadeId, Mathf.Lerp(0.35f, 1f, charged) * (1f - burst));
            }
        }

        // 총구 고리: 쏘는 동안 계속 일렁이며 돎
        if (_ring)
        {
            bool on = muzzleRing && _phase != Phase.Charge && _phase != Phase.Aim;
            _ring.gameObject.SetActive(on);
            if (on)
            {
                _ring.localPosition = new Vector3(0f, 0f, coreRadius * 0.3f);
                _ring.localRotation = Quaternion.Euler(0f, 0f, -_spin * 0.35f);
                _ring.localScale = Vector3.one * coreRadius * 3.6f * grow * _flick;
                _ringMat.SetFloat(FadeId, fade);
            }
        }

        // 충격파: 발사 순간 앞으로 밀려 나가며 커지고 옅어짐
        if (_shockRing)
        {
            if (_shockTime >= 0f) _shockTime += dt;
            float t = _shockTime / 0.4f;
            bool on = _shockTime >= 0f && t < 1f;
            _shockRing.gameObject.SetActive(on);
            if (on)
            {
                float e = EaseOut(t);
                _shockRing.localPosition = new Vector3(0f, 0f, Mathf.Lerp(0.3f, 4f, e) * coreRadius);
                _shockRing.localScale = Vector3.one * coreRadius * Mathf.Lerp(2f, 11f, e);
                _shockMat.SetFloat(FadeId, (1f - t) * (1f - t));
            }
            else _shockTime = -1f;
        }

        // 빔을 따라 놓인 빛 (바닥이 빔 색으로 물듦)
        if (_beamLights != null)
            for (int i = 0; i < _beamLights.Length; i++)
            {
                float k = (i + 1f) / (_beamLights.Length + 1f);
                var l = _beamLights[i];
                l.enabled = _phase != Phase.Charge && _phase != Phase.Aim;
                l.transform.position = origin + _dir * len * k;
                l.range = 8f + coreRadius * Widen(len * k) * 6f;
                l.intensity = _light.intensity * 0.6f;
            }

        // 빔을 따라 앞으로 흘러가는 빛줄기
        if (beamStreaks && _streaks && (_phase == Phase.Extend || _phase == Phase.Hold) && len > 0.5f)
        {
            _streakCarry += dt * (50f + len * 2f);
            int count = Mathf.FloorToInt(_streakCarry);
            _streakCarry -= count;
            Quaternion rot = _root.rotation;
            var p = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                Vector2 ring = Random.insideUnitCircle.normalized;
                float along = Random.Range(0f, len * 0.9f);
                p.position = origin + _dir * along + rot * new Vector3(ring.x, ring.y, 0f) * coreRadius * Widen(along) * Random.Range(1.05f, 2.3f);
                p.velocity = _dir * Random.Range(25f, 55f);
                _streaks.Emit(p, 1);
            }
        }
    }

    /// <summary>발사 순간 총구에서 앞으로 터져 나가는 희뿌연 바람 줄기</summary>
    void EmitWind()
    {
        if (!beamStreaks || !_streaks) return;
        Vector3 origin = Origin();
        var p = new ParticleSystem.EmitParams();
        for (int i = 0; i < 60; i++)
        {
            Vector3 d = Vector3.Slerp(_dir, Random.onUnitSphere, Random.Range(0f, 0.3f));
            if (Vector3.Dot(d, _dir) < 0.3f) d = _dir;
            p.position = origin + d * Random.Range(0.2f, 1.5f) * coreRadius * 2f;
            p.velocity = d * Random.Range(30f, 75f);
            p.startLifetime = Random.Range(0.18f, 0.35f);
            p.startSize = Random.Range(0.06f, 0.14f) * particleScale;
            p.startColor = Color.Lerp(new Color(0.75f, 0.7f, 0.85f), Color.white, Random.value);
            _streaks.Emit(p, 1);
        }
    }

    /// <summary>빔이 끝나는 순간 빔이 있던 자리 전체에 먼지를 남김: 빔 바깥으로 밀려 나가며 휘날리다 옅어짐</summary>
    void EmitResidue()
    {
        if (!residue || !_residue) return;
        _blastRoot.gameObject.SetActive(true);
        Vector3 origin = Origin();
        Quaternion rot = Quaternion.LookRotation(_dir);
        int count = Mathf.Clamp(Mathf.RoundToInt(_length * 4f), 30, 260);
        var p = new ParticleSystem.EmitParams();
        for (int i = 0; i < count; i++)
        {
            float along = Random.Range(0f, _length);
            float width = coreRadius * Widen(along);
            Vector2 disc = Random.insideUnitCircle;
            Vector3 radial = rot * new Vector3(disc.x, disc.y, 0f);
            p.position = origin + _dir * along + radial * width * 1.1f;
            p.velocity = radial.normalized * Random.Range(1.5f, 5f) + _dir * Random.Range(0.5f, 3f) + Vector3.up * Random.Range(0f, 1.2f);
            p.startSize = width * Random.Range(1.2f, 2.8f);
            p.startColor = Color.Lerp(residueColor, Color.white, Random.Range(0f, 0.25f)) * new Color(1f, 1f, 1f, residueColor.a);
            _residue.Emit(p, 1);
        }
    }

    // ───────────────────────── 파티클 ─────────────────────────

    void BuildParticles()
    {
        Color pink = outerColor.maxColorComponent > 0f ? outerColor / outerColor.maxColorComponent : Color.magenta;
        Color light = Color.Lerp(pink, Color.white, 0.6f);

        // 모으기: 주변에서 총구로 빨려 들어가는 반짝임
        _gather = NewSystem("BeamGather", _starMat, out var main, out var emission, out var shape);
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.5f);
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.06f * particleScale, 0.14f * particleScale);
        main.startColor = new ParticleSystem.MinMaxGradient(pink, light);
        emission.rateOverTime = 90f;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.9f * particleScale;
        shape.radiusThickness = 0f;
        var vel = _gather.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.Local;
        vel.radial = new ParticleSystem.MinMaxCurve(-shape.radius * 2f); // 수명 동안 구슬까지 닿게
        vel.x = vel.y = vel.z = new ParticleSystem.MinMaxCurve(0f);
        FadeSize(_gather, 1f, 0.2f);

        // 뻗기 · 유지: 총구에서 앞쪽으로 튀는 불꽃 (늘어난 모양)
        _sparks = NewSystem("BeamSparks", _dotMat, out main, out emission, out shape);
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.15f, 0.3f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(10f, 26f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.04f * particleScale, 0.09f * particleScale);
        main.startColor = new ParticleSystem.MinMaxGradient(light, Color.white);
        emission.rateOverTime = 140f;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 40f;
        shape.radius = coreRadius * 0.5f;
        var sr = _sparks.GetComponent<ParticleSystemRenderer>();
        sr.renderMode = ParticleSystemRenderMode.Stretch;
        sr.velocityScale = 0.06f;
        sr.lengthScale = 1.5f;
        FadeSize(_sparks, 1f, 0f);

        // 빔을 따라 흩날리는 반짝임 (위치는 코드에서 직접 뿌림)
        _sparkles = NewSystem("BeamSparkles", _starMat, out main, out emission, out shape);
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.3f, 0.6f);
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.07f * particleScale, 0.16f * particleScale);
        main.startColor = new ParticleSystem.MinMaxGradient(pink, Color.white);
        emission.enabled = false;
        shape.enabled = false;
        FadeSize(_sparkles, 1f, 0f);

        // 닿은 곳: 사방으로 튀는 불꽃
        _impactSparks = NewSystem("BeamImpactSparks", _dotMat, out main, out emission, out shape);
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.2f, 0.45f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(8f, 22f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.05f * particleScale, 0.12f * particleScale);
        main.startColor = new ParticleSystem.MinMaxGradient(light, Color.white);
        main.gravityModifier = 0.6f;
        emission.rateOverTime = 180f;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = coreRadius * 2f;
        var ir = _impactSparks.GetComponent<ParticleSystemRenderer>();
        ir.renderMode = ParticleSystemRenderMode.Stretch;
        ir.velocityScale = 0.05f;
        ir.lengthScale = 1.2f;
        FadeSize(_impactSparks, 1f, 0f);

        // 뻗는 순간 총구에서 크게 한 번 번쩍
        _flash = NewSystem("BeamFlash", _starMat, out main, out emission, out shape);
        main.startLifetime = 0.14f;
        main.startSpeed = 0f;
        main.startSize = 1.4f * particleScale;
        main.startColor = Color.white;
        emission.enabled = false;
        shape.enabled = false;
        FadeSize(_flash, 1f, 0.3f);
    }

    ParticleSystem NewSystem(string name, Material material, out ParticleSystem.MainModule main,
        out ParticleSystem.EmissionModule emission, out ParticleSystem.ShapeModule shape)
    {
        var go = new GameObject(name);
        go.transform.SetParent(_root, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        main = ps.main;
        main.playOnAwake = false;
        main.loop = true;
        main.duration = 1f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 800;
        emission = ps.emission;
        shape = ps.shape;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        return ps;
    }

    static void FadeSize(ParticleSystem ps, float from, float to)
    {
        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, from, 1f, to));
    }

    void EmitSparkles(Vector3 origin, float length, float dt)
    {
        _sparkleCarry += dt * Mathf.Clamp(length * 6f, 10f, 120f);
        int count = Mathf.FloorToInt(_sparkleCarry);
        _sparkleCarry -= count;
        if (count <= 0) return;
        Quaternion rot = _root.rotation;
        var p = new ParticleSystem.EmitParams();
        for (int i = 0; i < count; i++)
        {
            Vector2 ring = Random.insideUnitCircle.normalized;
            Vector3 radial = rot * new Vector3(ring.x, ring.y, 0f);
            float along = Random.Range(0f, length);
            p.position = origin + _dir * along + radial * coreRadius * Widen(along) * Random.Range(1.2f, 2.6f);
            p.velocity = radial * Random.Range(0.4f, 1.6f) + _dir * Random.Range(0.5f, 2f);
            _sparkles.Emit(p, 1);
        }
    }
}
