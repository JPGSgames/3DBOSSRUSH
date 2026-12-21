using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 총 발사: 마우스 왼쪽 버튼. 누르고 있어도 발사 간격(fireInterval)이 지나야 다음 발이 나갑니다.
/// 재장전은 남은 탄 수와 상관없이 늘 같은 시간이 걸리고 한 번에 가득 찹니다: 남은 탄까지 모두 쏟아 내고 6발을 한 손짓에 연달아 넣습니다.
/// 리볼버라 6발을 다 쏘면 자동으로 재장전하고, 재장전하는 동안은 쏠 수 없습니다.
/// 조준점은 화면 가운데(락온 중이면 락온한 보스)이고, 총구(Muzzle)에서 그 점을 향해 쏩니다.
/// 맞은 보스는 BossTarget.TakeHit으로 피해를 받습니다.
/// 씬을 고치지 않도록 플레이가 시작되면 SimplePlayerMover가 있는 오브젝트에 자동으로 붙습니다.
/// 탄 · 장전 · 조준 방식은 아직 기획 전이라 모든 수치가 임시 값입니다.
/// 격발 모션은 GunFirePose가 맡습니다: 서 있을 때는 Blender 클립 FireOne을 재생하고 클립의 격발 프레임에 총이 나가며,
/// 움직일 때는 코드로 만든 임시 오른팔 자세가 겹칩니다. 슬라이딩 · 공중에서는 모션 없이(전과 같이) 쏩니다.
/// 우클릭으로 조준하는 동안은 쏘지 않아도 팔을 들어 겨누고, 걸으면 AimWalkPose가 조준 걸음을 만듭니다.
/// 쏠 때마다 실린더 뼈(CLYINDER)가 총열 축으로 한 칸(60도) 돕니다.
/// 재장전 모션(실린더 열기 · 탄피 · 탄 날려 넣기 · 손바닥으로 닫기)은 ReloadAnim이 맡고, 시간과 소리는 여기서 정합니다.
/// 쏠 때 다리와 골반은 원래 자세 그대로이고(서 있어도 달려도 몸 방향은 안 바뀜), 머리 · 허리 위 · 오른팔(GunFirePose)이
/// 조준점을 향합니다. 총알은 총구에서 조준점으로 나가고, 뒤쪽 조준도 허리 위를 비틀어 총구가 그쪽을 향하게 합니다.
/// </summary>
public class PlayerGun : MonoBehaviour
{
    [Header("발사 (모두 임시 값)")]
    [Tooltip("한 발당 피해")]
    public int damage = 8;
    [Tooltip("한 번에 들어가는 탄 수 (리볼버)")]
    public int magazineSize = 6;
    [Tooltip("한 발과 다음 발 사이 최소 간격 (초). 누르고 있어도 이 간격마다 한 발씩만 나감")]
    public float fireInterval = 0.4f;
    public float range = 80f;
    [Tooltip("쏜 뒤에도 머리 · 허리 위 · 오른팔이 조준한 쪽을 향한 채 있는 시간 (초). 다리와 골반은 돌지 않음")]
    public float faceTime = 0.35f;

    [Header("조준 퍼짐 · 크로스헤어 (모두 임시 값, 각도는 도 단위 반각)")]
    [Tooltip("가만히 서서 오래 겨눴을 때의 퍼짐 (가장 정확)")]
    public float minSpread = 0.5f;
    [Tooltip("움직이거나 공중에 있을 때의 퍼짐 (가장 부정확)")]
    public float maxSpread = 4f;
    [Tooltip("점프 · 낙하 등 공중에 있을 때의 퍼짐 (움직일 때보다 더 벌어짐)")]
    public float jumpSpread = 7f;
    [Tooltip("한 발 쏠 때마다 늘어나는 퍼짐")]
    public float fireKick = 1.5f;
    [Tooltip("가만히 있을 때 퍼짐이 좁아지는 속도 (도/초)")]
    public float shrinkRate = 2.5f;
    [Tooltip("움직일 때 퍼짐이 벌어지는 속도 (도/초)")]
    public float growRate = 14f;
    [Tooltip("움직임으로 보는 최소 속도 (m/s)")]
    public float moveThreshold = 0.3f;
    [Tooltip("줌했을 때 퍼짐 배율 (작을수록 더 정확)")]
    [Range(0.1f, 1f)] public float zoomSpreadScale = 0.5f;
    public Color crosshairColor = Color.white;

    [Header("헤드샷 (임시 값)")]
    [Tooltip("머리에 맞았을 때 피해 배수")]
    public float headshotMultiplier = 2f;
    [Tooltip("물 말고 다른 속성 탄환이 맞았을 때 기본 공격보다 세지는 배율")]
    public float elementalDamageMultiplier = 1.5f;
    [Tooltip("조준선이 빨갛게 표시되는 시간 (초)")]
    public float headshotMarkTime = 0.4f;
    public Color headshotColor = new Color(1f, 0.12f, 0.1f, 1f);

    [Header("줌 이동 (임시 값)")]
    [Tooltip("줌하는 동안 이동 속도 배율 (작을수록 느림)")]
    [Range(0.1f, 1f)] public float zoomMoveScale = 0.25f;   // 임시 값. 조준 걸음 클립이 이 속도(7 × 0.25 = 1.75 m/s, 달리기 속도를 올리기 전 5.8 × 0.30)에 맞춰져 있음

    [Header("실린더 (임시 값)")]
    [Tooltip("한 발 쏠 때마다 실린더가 도는 각도 (도). 6발이라 60도면 한 칸")]
    public float cylinderStep = 60f;
    [Tooltip("한 칸 도는 데 걸리는 시간 (초). 발사 간격보다 짧아야 함")]
    public float cylinderTime = 0.14f;

    [Header("머리만 피해 (나중에 쓸 스위치)")]
    [Tooltip("켜면 머리를 맞혔을 때만 피해가 들어감. 물 속성(관통탄)은 몸통도 피해가 들어가는 예외. 지금은 켜 둠(몸샷은 피해 없이 기절 게이지만 참)")]
    public bool headshotOnly = true;

    [Header("속성 탄환 (임시 값)")]
    [Tooltip("물 속성: 피해 배수 (관통하면서 더 아프게)")]
    public float waterDamageMultiplier = 3.2f;
    [Tooltip("물 속성 줄기의 굵기")]
    public float waterWidth = 0.18f;

    [Header("이펙트")]
    public Color tracerColor = new Color(1f, 0.85f, 0.4f, 1f);
    public float tracerWidth = 0.04f;
    public float tracerTime = 0.06f;
    public float flashTime = 0.05f;

    [Header("소리 (재장전 소리는 비워 두면 Resources/Sounds의 것을 씀. 발사 · 명중은 Sfx)")]
    [Range(0f, 1f)] public float volume = 1f;
    [Tooltip("총 발사 소리 크기 (전체 크기에 곱함)")]
    [Range(0f, 1f)] public float shotVolume = 0.7f;
    [Tooltip("재장전 때 탄이 하나씩 연달아 들어가는 간격 (초, 임시 값). 6발을 한 손짓에 넣으므로 재장전 시간은 늘 같음")]
    public float roundGap = 0.06f;
    [Tooltip("연달아 들어가는 탄 넣는 소리의 크기 (겹쳐 울리므로 한 발보다 작게)")]
    [Range(0f, 1f)] public float roundVolume = 0.6f;
    [Tooltip("재장전을 시작할 때 한 번")]
    public AudioClip reloadStartClip;
    [Tooltip("탄이 하나 들어갈 때마다 한 번 (짧은 간격으로 겹쳐 울림)")]
    public AudioClip reloadBulletClip;
    [Tooltip("재장전을 끝낼 때 한 번")]
    public AudioClip reloadEndClip;

    float _spread;           // 줌을 반영하기 전의 퍼짐
    float _headshotUntil;
    Camera _camera;
    public float CurrentSpread => _spread * Mathf.Lerp(1f, zoomSpreadScale, _cam ? _cam.ZoomAmount : 0f);

    ElementalAmmo _elemental;
    readonly RaycastHit[] _pierceHits = new RaycastHit[32];
    readonly HashSet<BossTarget> _pierced = new HashSet<BossTarget>();
    AudioSource _audio;
    float _reloadStartedAt;
    int _bulletsPlayed, _spentRounds;
    bool _endPlayed;
    SimplePlayerMover _mover;
    PlayerOrbitCamera _cam;
    Transform _muzzle;
    Light _flash;
    Transform _cylinder;         // 리볼버의 실린더 뼈 (CLYINDER)
    Quaternion _cylinderRest;
    Vector3 _cylinderRestAt;
    Vector3 _cylinderAxis;       // 실린더 뼈 기준의 총열 방향
    float _cylinderFrom, _cylinderTo, _cylinderAt = -1f;   // 도는 중인 각도와 시작한 시각
    GunFirePose _pose;
    float _nextFireTime;
    float _poseUntil;      // 마지막 격발 요청 뒤 코드 자세의 팔을 들고 있는 시각
    float _queuedUntil;    // 팔이 올라가기 전에 뗀 짧은 클릭도 한 발은 나가게 기억해 둠
    int _ammo;
    int _pendingAmmo;   // 재장전 중에 받은 탄환 증감 (재장전이 끝나면 적용)
    float _reloadEndTime = -1f;   // 재장전이 끝나는 시각 (-1이면 재장전 중이 아님)
    public int Ammo => _ammo;
    /// <summary>총구를 pressPoint에 대고 있음 (지렁이 머리 위, WormRider): 팔이 그 점을 겨누고 보통 사격은 멈춤</summary>
    [System.NonSerialized] public bool pressing;
    [System.NonSerialized] public Vector3 pressPoint;
    /// <summary>지렁이 몸에 매달려 있음 (WormRider): 쏘지 않고 팔을 기어오르는 데 씀</summary>
    [System.NonSerialized] public bool holstered;
    /// <summary>지렁이에 매달린 채 쏨 (WormRider): 몸 클립 없이 쏘고, ClimbPose가 오른팔만 뻗어 ArmTarget을 겨눔</summary>
    [System.NonSerialized] public bool clinging;
    /// <summary>매달린 채 팔을 들어 겨누는 중 (쏘는 동안 · 쏜 뒤 faceTime · 우클릭 · 총구를 댄 동안)</summary>
    public bool ArmRaised { get; private set; }
    /// <summary>매달린 채 겨누는 점</summary>
    public Vector3 ArmTarget { get; private set; }
    float _armSince;
    /// <summary>매달린 채 팔을 든 뒤 첫 발까지 기다리는 시간 (팔이 다 올라갈 때까지)</summary>
    const float ArmRaiseTime = 0.1f;
    public bool IsReloading => _reloadEndTime >= 0f;
    /// <summary>쏘는 중이거나 쏜 뒤 faceTime 동안. 이 동안은 전력질주가 풀림 (SimplePlayerMover)</summary>
    public bool Shooting => Time.time < _poseUntil;
    float _flashUntil;
    Material _tracerMaterial;
    Material _particleMaterial;
    readonly RaycastHit[] _hits = new RaycastHit[16];

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        foreach (var mover in FindObjectsByType<SimplePlayerMover>(FindObjectsSortMode.None))
            if (!mover.TryGetComponent(out PlayerGun _)) mover.gameObject.AddComponent<PlayerGun>();
    }

    void Awake()
    {
        _ammo = magazineSize;
        _elemental = ElementalAmmo.Of(gameObject);
        _spread = maxSpread;
        _audio = gameObject.AddComponent<AudioSource>();
        _audio.playOnAwake = false;
        _audio.spatialBlend = 0f;
        if (reloadStartClip == null) reloadStartClip = Resources.Load<AudioClip>("Sounds/ReloadStart");
        if (reloadBulletClip == null) reloadBulletClip = Resources.Load<AudioClip>("Sounds/ReloadBullet");
        if (reloadEndClip == null) reloadEndClip = Resources.Load<AudioClip>("Sounds/ReloadEnd");
        _mover = GetComponent<SimplePlayerMover>();
        _cam = _mover ? _mover.orbitCamera : null;
        if (_cam == null) _cam = FindFirstObjectByType<PlayerOrbitCamera>();
        _camera = _cam ? _cam.GetComponent<Camera>() : Camera.main;

        // 총 프리팹의 총구. 없으면 가슴 높이에서 쏨
        foreach (var t in GetComponentsInChildren<Transform>(true))
            if (t.name == "Muzzle") { _muzzle = t; break; }
        FindCylinder();

        var lightObject = new GameObject("MuzzleFlash");
        lightObject.transform.SetParent(_muzzle ? _muzzle : transform, false);
        _flash = lightObject.AddComponent<Light>();
        _flash.type = LightType.Point;
        _flash.color = tracerColor;
        _flash.range = 4f;
        _flash.intensity = 4f;
        _flash.shadows = LightShadows.None;
        _flash.enabled = false;
    }

    void Start()
    {
        var anim = GetComponentInChildren<CCharacterAnim>();
        if (anim == null || _muzzle == null || _mover == null) return;
        if (!anim.TryGetComponent(out _pose)) _pose = anim.gameObject.AddComponent<GunFirePose>();
        _pose.Setup(_mover, _muzzle);
        if (!_pose.enabled) _pose = null;   // 팔 뼈를 못 찾으면 모션 없이 쏨 (모션을 기다리다 영영 못 쏘지 않게)
        if (!anim.TryGetComponent(out ReloadAnim reload)) reload = anim.gameObject.AddComponent<ReloadAnim>();
        reload.Setup(_mover, this, _pose, _muzzle);
    }

    void Update()
    {
        if (_flash.enabled && Time.time >= _flashUntil) _flash.enabled = false;

        if (IsReloading) UpdateReload();

        TurnCylinder();
        UpdateSpread();
        // 줌하는 동안 느리게 걸음 (줌 정도에 맞춰 부드럽게 바뀜)
        if (_mover) _mover.SpeedScale = Mathf.Lerp(1f, zoomMoveScale, _cam ? _cam.ZoomAmount : 0f);

        bool wasRaised = ArmRaised;
        ArmRaised = false;
        var mouse = Mouse.current;
        if (mouse == null || GameMenu.IsOpen || Time.timeScale <= 0f) return;
        // 빔(BeamSkill)을 쓰는 동안과 쓰러졌을 때는 쏘지 않음. 쏘던 자세도 풂
        if (BeamSkill.AnyActive || (_mover && _mover.Down))
        {
            if (_pose != null) { _pose.Aiming = false; _pose.Cancel(); }
            return;
        }
        if (holstered && !pressing)
        {
            if (_pose != null) { _pose.Aiming = _pose.holdAim = false; _pose.Cancel(); }
            return;
        }
        if (pressing)
        {
            if (clinging)
            {
                if (_pose != null) { _pose.Aiming = _pose.holdAim = false; _pose.Cancel(); }
                ArmRaised = true;
                ArmTarget = pressPoint;
                if (!wasRaised) _armSince = Time.time;
            }
            else if (_pose != null) { _pose.holdAim = _pose.Aiming = true; _pose.aimPoint = pressPoint; }
            return;
        }

        // R: 수동 재장전 (탄이 다 차 있거나 이미 재장전 중이면 무시)
        var kb = Keyboard.current;
        if (kb != null && kb.rKey.wasPressedThisFrame && !IsReloading && _ammo < magazineSize && !SniperSkill.Holding)
            StartReload();
        // 커서가 풀려 있으면 이 클릭은 커서를 다시 잡는 용도
        if (Cursor.lockState != CursorLockMode.Locked)
        {
            if (_pose != null) _pose.Aiming = _pose.holdAim = false;
            return;
        }

        // 누르고 있으면 최소 간격마다 한 발. 재장전 중에는 발사하지 않음
        // (서 있을 때는 클립이 시작해 격발 프레임에 총이 나가므로, 클립은 발사 간격보다 그만큼 먼저 시작함)
        if (mouse.leftButton.wasPressedThisFrame) _queuedUntil = Time.time + QueueTime;
        // 저격총을 든 동안(SniperSkill)은 그쪽이 좌클릭을 받음. 팔 자세(우클릭 조준)는 그대로
        bool wants = (mouse.leftButton.isPressed || Time.time < _queuedUntil) && !IsReloading && _ammo > 0 && !SniperSkill.Holding;
        bool busy = _mover != null && (_mover.Airborne || _mover.Dodging || _mover.Rising || _mover.Sliding);
        bool shoot;
        if (clinging)
        {
            // 매달린 채: 오른팔만 뻗어 겨누고(ClimbPose), 팔이 올라가면 쏨
            if (_pose != null) { _pose.Aiming = _pose.holdAim = false; _pose.Cancel(); }
            if (wants) _poseUntil = Time.time + faceTime;
            ArmRaised = AimHeld || Time.time < _poseUntil;
            ArmTarget = AimPoint(_camera ? _camera : Camera.main);
            if (ArmRaised && !wasRaised) _armSince = Time.time;
            shoot = wants && ArmRaised && Time.time - _armSince >= ArmRaiseTime && Time.time >= _nextFireTime;
        }
        else if (_pose == null || busy)
        {
            // 슬라이딩 · 공중에서는 모션 없이 전과 같이 바로 쏨. 쏘던 모션은 끊음
            if (_pose != null) { _pose.Aiming = _pose.holdAim = false; _pose.Cancel(); }
            shoot = wants && Time.time >= _nextFireTime;
        }
        else
        {
            if (wants) _poseUntil = Time.time + faceTime;
            _pose.holdAim = AimHeld;   // 우클릭을 누르는 동안은 쏘지 않아도 팔을 든 채 겨눔
            _pose.Aiming = AimHeld || Time.time < _poseUntil;
            _pose.aimPoint = AimPoint(_camera ? _camera : Camera.main);
            shoot = wants && _pose.TryFire(Time.time >= _nextFireTime - _pose.ShotLead, Time.time >= _nextFireTime);
        }
        if (shoot)
        {
            _queuedUntil = 0f;
            _nextFireTime = Time.time + fireInterval;
            // 속성 탄환이 있으면 그것부터 나가고, 일반 탄도 똑같이 한 발씩 줄어듦
            Element? special = null;
            if (_elemental != null && _elemental.Armed && _elemental.TryTake(out Element taken)) special = taken;
            _ammo--;
            Fire(special);
            // 마지막 탄을 쏘면 바로 재장전
            if (_ammo <= 0) StartReload();
        }
    }

    const float QueueTime = 0.3f;

    /// <summary>우클릭으로 조준하고 있는지</summary>
    // 저격총(SniperSkill)이 쏘려고 할 때도 우클릭처럼 팔을 든 채 겨눔
    bool AimHeld => (_cam != null && _cam.IsZooming) || SniperSkill.RaiseArm;

    /// <summary>총구 (리볼버 프리팹의 Muzzle). 저격총 스킬이 총열 방향을 잴 때 씀</summary>
    public Transform Muzzle => _muzzle;

    /// <summary>팔이 다 올라가 겨누고 있는지. 자세를 쓰지 않는 때(슬라이딩 · 공중 · 매달림)는 바로 true</summary>
    public bool ArmUp => _pose == null || !_pose.enabled || !_pose.Aiming || _pose.Ready;

    // ───────────────────────── 실린더 ─────────────────────────

    void FindCylinder()
    {
        if (_muzzle == null) return;
        foreach (var t in GetComponentsInChildren<Transform>(true))
            if (t.name == "CLYINDER") { _cylinder = t; break; }
        if (_cylinder == null)
        {
            Debug.LogWarning("PlayerGun: 실린더 뼈(CLYINDER)를 찾지 못해 실린더는 돌지 않습니다.");
            return;
        }
        _cylinderRest = _cylinder.localRotation;
        _cylinderRestAt = _cylinder.localPosition;
        _cylinderAxis = _cylinder.InverseTransformDirection(_muzzle.forward).normalized;
    }

    /// <summary>한 발: 실린더를 한 칸 돌림. 아직 도는 중이면 지금 각도에서 이어 다음 칸까지</summary>
    void StepCylinder()
    {
        if (_cylinder == null) return;
        _cylinderFrom = CylinderAngle();
        _cylinderTo += cylinderStep;
        _cylinderAt = Time.time;
    }

    float CylinderAngle()
    {
        if (_cylinderAt < 0f) return _cylinderTo;
        float left = 1f - Mathf.Clamp01((Time.time - _cylinderAt) / Mathf.Max(0.01f, cylinderTime));
        return Mathf.Lerp(_cylinderTo, _cylinderFrom, left * left * left);   // 확 돌다가 딱 멈춤
    }

    void TurnCylinder()
    {
        if (_cylinder == null || _cylinderAt < 0f) return;
        _cylinder.localRotation = _cylinderRest * Quaternion.AngleAxis(CylinderAngle(), _cylinderAxis);
        if (Time.time - _cylinderAt < cylinderTime) return;
        _cylinderAt = -1f;
        _cylinderTo = Mathf.Repeat(_cylinderTo, 360f);
    }

    /// <summary>
    /// 재장전 모션의 실린더: 쏠 때 도는 각도에 spin을 더하고, pivot(총열과 나란한 축이 지나는 점)을 축으로
    /// swing만큼 왼쪽으로 열어 둠. 둘 다 0이면 평소 자리
    /// </summary>
    public void PoseCylinder(float swing, float spin, Vector3 pivot)
    {
        if (_cylinder == null) return;
        _cylinder.localPosition = _cylinderRestAt;
        _cylinder.localRotation = _cylinderRest * Quaternion.AngleAxis(CylinderAngle() + spin, _cylinderAxis);
        if (swing <= 0f) return;
        Quaternion open = Quaternion.AngleAxis(swing, _muzzle.forward);
        _cylinder.SetPositionAndRotation(pivot + open * (_cylinder.position - pivot), open * _cylinder.rotation);
    }

    // 소리가 비어 있을 때 쓰는 길이 (초)
    const float FallbackStartTime = 0.4f, FallbackEndTime = 0.8f;

    /// <summary>탄 넣는 손짓 하나의 길이 (초): 첫 탄이 들어갈 차례부터, 마지막 탄의 차례에서 이만큼 지나면 마무리.
    /// 재장전 클립(build_reload.py의 T_TAIL)과 같은 값</summary>
    public const float ReloadGestureTail = 0.42f;

    public float ReloadStartLength => reloadStartClip ? reloadStartClip.length : FallbackStartTime;
    /// <summary>탄이 하나씩 들어가는 간격 (초)</summary>
    public float ReloadRoundGap => Mathf.Max(0.02f, roundGap);
    /// <summary>탄을 넣는 구간의 길이 (초): 시작이 끝난 뒤부터 마무리 소리까지</summary>
    public float ReloadLoadLength => (ReloadRounds - 1) * ReloadRoundGap + ReloadGestureTail;
    public float ReloadEndLength => reloadEndClip ? reloadEndClip.length : FallbackEndTime;
    /// <summary>재장전을 시작하고 지난 시간 (초). 재장전 중이 아니면 -1</summary>
    public float ReloadElapsed => IsReloading ? Time.time - _reloadStartedAt : -1f;
    /// <summary>이번 재장전에 넣는 탄 수 (늘 탄창 가득)</summary>
    public int ReloadRounds => Mathf.Max(1, magazineSize);
    /// <summary>이번 재장전에서 쏟아 내는 것 중 쏜 탄피 수. 나머지(ReloadRounds - 이것)는 쏘지 않은 탄째로 떨어짐</summary>
    public int ReloadSpentRounds => _spentRounds;

    /// <summary>새 게임 · 불러오기에서 총 상태를 처음으로: 탄창 가득, 재장전 · 속성 탄환 비움</summary>
    public void ResetState()
    {
        _ammo = magazineSize;
        _pendingAmmo = 0;
        _reloadEndTime = -1f;
        _bulletsPlayed = _spentRounds = 0;
        _queuedUntil = 0f;
        _nextFireTime = 0f;
        _spread = maxSpread;
        if (_elemental != null) _elemental.Clear();
    }

    /// <summary>탄환을 늘리거나 줄임 (스킬). 탄창 크기(최대)를 넘지 않고 0 아래로도 내려가지 않으며, 0이 되면 재장전. 재장전 중이면 끝난 뒤 적용</summary>
    /// <summary>재장전을 멈추고 지금 탄창으로 돌아감 (재장전 중 받은 탄환 증감은 그대로 반영)</summary>
    public void CancelReload()
    {
        if (!IsReloading) return;
        _reloadEndTime = -1f;
        _bulletsToLoad = _bulletsPlayed = 0;
        _ammo = Mathf.Clamp(_ammo + _pendingAmmo, 0, magazineSize);
        _pendingAmmo = 0;
    }

    public void AddAmmo(int delta)
    {
        if (IsReloading) { _pendingAmmo += delta; return; }
        _ammo = Mathf.Clamp(_ammo + delta, 0, magazineSize);
        if (_ammo <= 0) StartReload();
    }

    /// <summary>시작(남은 탄까지 모두 쏟음) → 한 손짓에 6발을 연달아 넣기 → 마무리. 남은 탄 수와 상관없이 늘 같은 시간</summary>
    void StartReload()
    {
        _spentRounds = Mathf.Clamp(magazineSize - _ammo, 0, ReloadRounds);
        _bulletsPlayed = 0;
        _endPlayed = false;
        _reloadStartedAt = Time.time;
        _reloadEndTime = Time.time + ReloadStartLength + ReloadLoadLength + ReloadEndLength;
        Play(reloadStartClip);
    }

    // Time.time 기준이라 일시정지하면 다음 소리도 함께 멈춤
    void UpdateReload()
    {
        float elapsed = Time.time - _reloadStartedAt;
        // 탄 넣는 소리는 탄이 날아가기 시작할 때 틀고, 소리 안의 딸깍이 탄이 들어가는 순간 (ReloadAnim의 Seat)
        if (_bulletsPlayed < ReloadRounds && elapsed >= ReloadStartLength + _bulletsPlayed * ReloadRoundGap)
        {
            _bulletsPlayed++;
            Play(reloadBulletClip, roundVolume);
        }
        if (!_endPlayed && _bulletsPlayed >= ReloadRounds && elapsed >= ReloadStartLength + ReloadLoadLength)
        {
            _endPlayed = true;
            Play(reloadEndClip);
        }
        if (Time.time >= _reloadEndTime)
        {
            _ammo = magazineSize;
            _reloadEndTime = -1f;
            if (_pendingAmmo != 0)
            {
                _ammo = Mathf.Clamp(_ammo + _pendingAmmo, 0, magazineSize);
                _pendingAmmo = 0;
                if (_ammo <= 0) StartReload();
            }
        }
    }

    void Play(AudioClip clip, float scale = 1f)
    {
        if (clip != null) _audio.PlayOneShot(clip, volume * scale);
    }

    /// <summary>총소리. 속성 탄환은 그 위에 속성 소리를 겹침</summary>
    void ShotSound(Element? element)
    {
        Sfx.Play("Gun_Shot", volume * shotVolume);
        if (element.HasValue) Sfx.Play("Shot_" + element.Value, volume * 0.8f);
    }

    /// <summary>헤드샷: 맑은 쇳소리와 함께 보스가 움찔하며 짧게 욺</summary>
    void HeadshotSound(BossTarget boss, Collider part)
    {
        Sfx.Play("Gun_Headshot", volume * 0.85f);   // 머리 연사에서 총소리와 겹쳐 찌그러지지 않게
        if (boss && !boss.IsDead) Sfx.On("Boss_Hurt", part ? part.transform : boss.transform);
    }

    /// <summary>가만히 있으면 점점 좁아지고, 움직이거나 공중에 있으면 벌어짐</summary>
    void UpdateSpread()
    {
        bool airborne = _mover != null && _mover.Airborne;
        bool moving = _mover != null && (_mover.Speed > moveThreshold || _mover.Sliding);
        if (airborne)
            _spread = Mathf.MoveTowards(_spread, jumpSpread, growRate * Time.deltaTime);
        else if (moving)
            _spread = Mathf.MoveTowards(_spread, maxSpread, growRate * Time.deltaTime);
        else
            _spread = Mathf.MoveTowards(_spread, minSpread, shrinkRate * Time.deltaTime);
    }

    /// <summary>방향을 원뿔 안(반각 angle도)의 무작위 방향으로 흩뜨림</summary>
    static Vector3 ApplySpread(Vector3 direction, float angle)
    {
        if (angle <= 0.001f) return direction;
        Vector3 side = Vector3.Cross(direction, Vector3.up);
        if (side.sqrMagnitude < 0.001f) side = Vector3.right;
        side.Normalize();
        float tilt = angle * Mathf.Sqrt(Random.value);   // 원 안에 고르게 퍼지게
        return Quaternion.AngleAxis(Random.value * 360f, direction) * (Quaternion.AngleAxis(tilt, side) * direction);
    }

    /// <summary>지금 겨누는 곳: 락온 중이면 보스, 아니면 화면 가운데가 닿는 곳</summary>
    public Vector3 AimPoint(Camera camera)
    {
        if (_cam != null && _cam.LockTarget != null) return _cam.LockTarget.LockPoint;
        return CenterPoint(camera, range);
    }

    /// <summary>락온과 상관없이 화면 가운데가 닿는 곳 (없으면 reach 앞). 저격 조준경(SniperSkill)도 씀</summary>
    public Vector3 CenterPoint(Camera camera, float reach)
    {
        if (camera == null) return transform.position + transform.forward * reach;
        Ray view = camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        // 카메라와 캐릭터 사이(카메라가 벽 뒤에 있을 때의 그 벽 등)는 조준으로 치지 않음: 화면 가운데 줄에서 캐릭터 깊이부터 찾음
        Vector3 body = _muzzle ? _muzzle.position : transform.position + Vector3.up * 1.2f;
        float skip = Mathf.Max(0f, Vector3.Dot(body - view.origin, view.direction));
        Vector3 start = view.origin + view.direction * skip;
        return TryHit(start, view.direction, reach * 1.5f, out RaycastHit viewHit)
            ? viewHit.point
            : start + view.direction * reach;
    }

    /// <summary>
    /// 저격총 스킬(SniperSkill)의 한 발: 퍼짐 없이 origin에서 aimPoint 쪽으로, 탄창의 탄은 쓰지 않음.
    /// 맞은 곳의 처리(헤드샷 · 머리만 피해 규칙 · 마나 · 명중률)는 일반 탄과 같고 피해만 damageScale배.
    /// 무언가에 맞았으면 true와 그 자리를 돌려줌. 총구 섬광 · 소리 · 궤적은 SniperSkill이 그림
    /// </summary>
    public bool FireSniper(Vector3 origin, Vector3 aimPoint, float damageScale, float reach, out RaycastHit hit, out bool hitBoss)
    {
        Vector3 direction = aimPoint - origin;
        direction = direction.sqrMagnitude > 1e-6f ? direction.normalized : transform.forward;
        _shotId++;
        RunStats.Shot();
        StepCylinder();
        hitBoss = false;
        if (!TryHit(origin, direction, reach, out hit)) return false;
        var boss = hit.collider.GetComponentInParent<BossTarget>();
        hitBoss = boss != null && !boss.IsDead;
        _damageScale = Mathf.Max(0f, damageScale);
        HitAt(hit, direction, null);
        _damageScale = 1f;
        return true;
    }

    float _damageScale = 1f;   // FireSniper 동안만 1이 아님

    void Fire(Element? element = null)
    {
        Camera camera = _cam ? _cam.GetComponent<Camera>() : Camera.main;
        if (camera == null) return;

        Vector3 origin = _muzzle ? _muzzle.position : transform.position + Vector3.up * 1.2f;

        // 1) 어디를 겨누는지: 락온 중이면 보스, 아니면 화면 가운데
        Vector3 aimPoint = AimPoint(camera);

        // 2) 총구에서 그 점을 향해 발사
        Vector3 direction = ApplySpread((aimPoint - origin).normalized, CurrentSpread);
        _spread = Mathf.Min(Mathf.Max(maxSpread * 1.5f, jumpSpread), _spread + fireKick);
        Vector3 end = origin + direction * range;
        _shotId++;
        RunStats.Shot();
        bool frozen = TimeStop.Active;
        if (frozen) SpawnFrozenBullet(origin, direction, element);   // 시간 정지 중: 그 자리에 멈춰 있다가 풀리면 날아감
        else if (element == Element.Water) end = FirePierce(origin, direction);
        else if (TryHit(origin, direction, range, out RaycastHit hit))
        {
            end = hit.point;
            HitAt(hit, direction, element);
        }

        StepCylinder();
        if (_cam) _cam.effects.Recoil();
        if (_pose != null) _pose.Kick();   // 코드 자세(움직일 때)의 반동. 서 있을 때는 클립이 반동을 가짐
        ShotSound(element);
        if (frozen) { }
        else if (element.HasValue)
            ShowTracer(origin, end, ElementalAmmo.ColorOf(element.Value), element == Element.Water ? waterWidth : tracerWidth * 1.5f);
        else ShowTracer(origin, end);
        _flash.enabled = true;
        _flashUntil = Time.time + flashTime;
    }

    /// <summary>pressPoint에 대고 한 발 (탄 하나를 씀). part는 맞힐 보스 충돌체. 피해가 들어갔으면 true</summary>
    public bool PointBlank(BossTarget boss, Collider part, int shotDamage)
    {
        if (IsReloading || _ammo <= 0) return false;
        _ammo--;
        Vector3 origin = _muzzle ? _muzzle.position : transform.position + Vector3.up * 1.2f;
        Vector3 direction = pressPoint - origin;
        direction = direction.sqrMagnitude > 1e-4f ? direction.normalized : -transform.up;
        bool hit = boss != null && boss.TakeHit(shotDamage, direction, part);
        RunStats.Shot();
        if (hit)
        {
            RunStats.Hit(true);
            ChargeMana(true);
            _headshotUntil = Time.time + headshotMarkTime;
            HeadshotSound(boss, part);
            if (_cam) _cam.HitImpact();
        }
        SpawnHitParticles(pressPoint, -direction, hit, hit);
        StepCylinder();
        if (_pose != null) _pose.Kick();
        ShotSound(null);
        ShowTracer(origin, pressPoint);
        _flash.enabled = true;
        _flashUntil = Time.time + flashTime;
        if (_ammo <= 0) StartReload();
        return hit;
    }

    /// <summary>보스를 맞히면 마나가 참 (난이도가 오를수록 적게, 헤드샷은 1.5배). 저절로는 차지 않음</summary>
    void ChargeMana(bool headshot)
    {
        if (_vitalsRef == null) _vitalsRef = GetComponent<PlayerVitals>();
        if (_vitalsRef != null) _vitalsRef.AddMana(Difficulty.ManaPerHit * (headshot ? 1.5f : 1f));
    }
    PlayerVitals _vitalsRef;

    // 결과 화면의 명중률: 관통탄이 한 발로 여러 번 맞아도 한 번만 셈
    int _shotId, _countedShotId = -1;

    /// <summary>맞은 곳 하나의 처리: 보스면 피해 · 헤드샷 · 속성 효과, 어디든 파편</summary>
    void HitAt(RaycastHit hit, Vector3 direction, Element? element)
    {
        // 지렁이가 솟을 때 튄 돌덩이: 총에 맞으면 부서짐
        var rock = hit.collider.GetComponentInParent<BossRock>();
        if (rock != null)
        {
            rock.Shatter();
            SpawnHitParticles(hit.point, hit.normal, false, false, element);
            HitEffects.Spawn(hit.point, hit.normal, false, element);
            return;
        }
        var boss = hit.collider.GetComponentInParent<BossTarget>();
        bool hitBoss = boss != null && !boss.IsDead;
        // 충격파 패턴 중에는 총알 · 속성 탄환(물 제외)이 보스에게 들어가지 않고 경직 게이지도 안 오름 (불꽃만 튐)
        if (hitBoss && element != Element.Water && boss.bulletImmune != null && boss.bulletImmune()) hitBoss = false;
        bool headshot = hitBoss && boss.IsHeadHit(hit, direction);
        // 머리만 피해 모드: 물 속성(관통탄)만 몸통에도 피해가 들어감
        bool noDamage = headshotOnly && !headshot && element != Element.Water;
        if (hitBoss && noDamage)
        {
            // 몸샷: 맞은 판정(반응 · 피격 표시 · 기절 게이지)은 있고 체력 피해만 없음. 속성 효과(도트 · 둔화 · 경직)는 걸림
            boss.Graze(Mathf.RoundToInt(damage * _damageScale), direction);
            ChargeMana(false);
            // 어려움: 보스가 몸샷을 맞았을 때 화상 · 출혈 도트 피해는 받지 않음 (둔화 · 경직은 걸림)
            bool dot = element == Element.Fire || element == Element.Wind;
            if (element.HasValue && (!dot || Difficulty.BodyShotDot)) BossStatus.Of(boss).Apply(element.Value);
            if (_cam) _cam.effects.HitConfirm(false);
        }
        else if (hitBoss)
        {
            float amount = damage * _damageScale;
            if (element == Element.Water) amount *= waterDamageMultiplier;
            else if (element.HasValue) amount *= elementalDamageMultiplier;
            if (headshot) amount *= headshotMultiplier;
            // 막힌 공격(지렁이 몸 등)은 보스를 맞힌 것으로 치지 않음: 피격 효과 · 헤드샷 표시 · 속성 효과 없이 불꽃만
            if (!boss.TakeHit(Mathf.RoundToInt(amount), direction, hit.collider, headshot)) hitBoss = headshot = false;
            else if (element.HasValue && element != Element.Water) BossStatus.Of(boss).Apply(element.Value);
            if (headshot)
            {
                _headshotUntil = Time.time + headshotMarkTime;
                HeadshotSound(boss, hit.collider);
            }
            if (hitBoss) ChargeMana(headshot);
            if (hitBoss && _cam) _cam.effects.HitConfirm(headshot);
        }
        if (hitBoss && _countedShotId != _shotId)
        {
            _countedShotId = _shotId;
            RunStats.Hit(headshot);
        }
        if (hitBoss && !headshot) Sfx.At("Hit_Flesh", hit.point);
        if (element.HasValue) Sfx.At("Hit_" + element.Value, hit.point, hitBoss ? 0.9f : 0.6f);
        SpawnHitParticles(hit.point, hit.normal, hitBoss, headshot, element);
        HitEffects.Spawn(hit.point, hit.normal, hitBoss, element);   // 맞은 자리의 번쩍임 · 고리 · 속성별 파편
    }

    // ───────────────────────── 시간 정지 중에 쏜 탄환 ─────────────────────────

    [Header("시간 정지 탄환 (임시 값)")]
    [Tooltip("정지가 풀린 뒤 탄환이 날아가는 속도 (m/s)")]
    public float frozenBulletSpeed = 90f;

    void SpawnFrozenBullet(Vector3 origin, Vector3 direction, Element? element)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = "FrozenBullet";
        Destroy(go.GetComponent<Collider>());
        go.transform.position = origin + direction * 0.4f;
        go.transform.localScale = Vector3.one * 0.14f;
        Color color = element.HasValue ? ElementalAmmo.ColorOf(element.Value) : tracerColor;
        var renderer = go.GetComponent<Renderer>();
        var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
        renderer.sharedMaterial = new Material(shader) { color = color };
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        var bullet = go.AddComponent<FrozenBullet>();
        bullet.gun = this;
        bullet.direction = direction;
        bullet.element = element;
        bullet.color = color;
    }

    /// <summary>시간 정지 중에 쏜 탄환: 정지가 끝나면 진행 방향으로 날아가 그때 닿는 것에 피해</summary>
    sealed class FrozenBullet : MonoBehaviour
    {
        public PlayerGun gun;
        public Vector3 direction;
        public Element? element;
        public Color color;
        readonly HashSet<BossTarget> _pierced = new HashSet<BossTarget>();
        float _traveled;

        void Update()
        {
            if (gun == null) { Destroy(gameObject); return; }
            if (TimeStop.Active || GameMenu.IsOpen || Time.deltaTime <= 0f) return;

            float step = gun.frozenBulletSpeed * Time.deltaTime;
            Vector3 from = transform.position;
            bool done = gun.AdvanceBullet(this, from, step, out Vector3 end);
            transform.position = end;
            _traveled += step;
            if (element.HasValue) gun.ShowTracer(from, end, color, element == Element.Water ? gun.waterWidth : gun.tracerWidth * 1.5f);
            else gun.ShowTracer(from, end);
            if (done || _traveled >= gun.range)
            {
                if (renderer_Material() != null) Destroy(renderer_Material());
                Destroy(gameObject);
            }
        }

        Material renderer_Material() => GetComponent<Renderer>() != null ? GetComponent<Renderer>().sharedMaterial : null;

        /// <summary>한 걸음 날아가며 닿은 것 처리. 끝났으면(막힘) true</summary>
        public bool Pierced(BossTarget boss) => _pierced.Add(boss);
    }

    bool AdvanceBullet(FrozenBullet bullet, Vector3 from, float step, out Vector3 end)
    {
        end = from + bullet.direction * step;
        if (bullet.element == Element.Water)
        {
            int count = Physics.RaycastNonAlloc(from, bullet.direction, _pierceHits, step, ~0, QueryTriggerInteraction.Ignore);
            System.Array.Sort(_pierceHits, 0, count, Comparer<RaycastHit>.Create((x, y) => x.distance.CompareTo(y.distance)));
            for (int i = 0; i < count; i++)
            {
                var hit = _pierceHits[i];
                if (hit.transform.IsChildOf(transform)) continue;
                var boss = hit.collider.GetComponentInParent<BossTarget>();
                if (boss == null) { end = hit.point; HitAt(hit, bullet.direction, Element.Water); return true; }
                if (boss.IsDead || !bullet.Pierced(boss)) continue;
                HitAt(hit, bullet.direction, Element.Water);
            }
            return false;
        }
        if (TryHit(from, bullet.direction, step, out RaycastHit first))
        {
            end = first.point;
            HitAt(first, bullet.direction, bullet.element);
            return true;
        }
        return false;
    }

    /// <summary>물 속성: 줄기가 보스를 뚫고 지나가며 닿은 보스마다 한 번씩 피해. 벽 · 바닥에서는 멈춤</summary>
    Vector3 FirePierce(Vector3 origin, Vector3 direction)
    {
        int count = Physics.RaycastNonAlloc(origin, direction, _pierceHits, range, ~0, QueryTriggerInteraction.Ignore);
        System.Array.Sort(_pierceHits, 0, count, Comparer<RaycastHit>.Create((x, y) => x.distance.CompareTo(y.distance)));
        _pierced.Clear();
        Vector3 end = origin + direction * range;
        for (int i = 0; i < count; i++)
        {
            var hit = _pierceHits[i];
            if (hit.transform.IsChildOf(transform)) continue;
            var boss = hit.collider.GetComponentInParent<BossTarget>();
            if (boss == null)
            {
                end = hit.point;
                HitAt(hit, direction, Element.Water);
                break;
            }
            if (boss.IsDead || !_pierced.Add(boss)) continue;
            HitAt(hit, direction, Element.Water);
        }
        return end;
    }

    void DrawCrosshair(float scale)
    {
        if (_camera == null) return;
        // 퍼짐 각도를 화면 픽셀로: 화면 높이의 절반이 시야각의 절반에 해당
        float halfFov = _camera.fieldOfView * 0.5f * Mathf.Deg2Rad;
        float gap = Mathf.Tan(CurrentSpread * Mathf.Deg2Rad) / Mathf.Tan(halfFov) * (Screen.height * 0.5f);
        gap = Mathf.Max(gap, 3f * scale);
        float length = 10f * scale, thick = 2f * scale, outline = 1f * scale;
        Vector2 c = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);

        bool marked = Time.time < _headshotUntil;
        Color color = marked ? headshotColor : IsReloading ? new Color(1f, 1f, 1f, 0.35f) : crosshairColor;
        var oldColor = GUI.color;
        // 위 · 아래 · 왼쪽 · 오른쪽 선. 어두운 테두리를 먼저 깔아 배경 위에서도 보이게 함
        for (int pass = 0; pass < 2; pass++)
        {
            float o = pass == 0 ? outline : 0f;
            GUI.color = pass == 0 ? new Color(0f, 0f, 0f, color.a * 0.8f) : color;
            GUI.DrawTexture(new Rect(c.x - thick / 2 - o, c.y - gap - length - o, thick + o * 2, length + o * 2), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(c.x - thick / 2 - o, c.y + gap - o, thick + o * 2, length + o * 2), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(c.x - gap - length - o, c.y - thick / 2 - o, length + o * 2, thick + o * 2), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(c.x + gap - o, c.y - thick / 2 - o, length + o * 2, thick + o * 2), Texture2D.whiteTexture);
        }
        // 가운데 분홍 점
        if (!marked && !IsReloading)
        {
            float dot = 3f * scale;
            GUI.color = new Color(0f, 0f, 0f, 0.6f);
            GUI.DrawTexture(new Rect(c.x - dot * 0.5f - outline, c.y - dot * 0.5f - outline, dot + outline * 2f, dot + outline * 2f), UiTheme.Disc);
            GUI.color = UiTheme.Accent;
            GUI.DrawTexture(new Rect(c.x - dot * 0.5f, c.y - dot * 0.5f, dot, dot), UiTheme.Disc);
        }
        // 헤드샷 직후: 가운데에 빨간 X
        if (marked)
        {
            var oldMatrix = GUI.matrix;
            GUIUtility.RotateAroundPivot(45f, c);
            float inner = 5f * scale, arm = 13f * scale, wide = 3.5f * scale;
            GUI.color = headshotColor;
            GUI.DrawTexture(new Rect(c.x - wide / 2, c.y - inner - arm, wide, arm), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(c.x - wide / 2, c.y + inner, wide, arm), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(c.x - inner - arm, c.y - wide / 2, arm, wide), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(c.x + inner, c.y - wide / 2, arm, wide), Texture2D.whiteTexture);
            GUI.matrix = oldMatrix;
        }
        GUI.color = oldColor;
    }

    void OnGUI()
    {
        if (GameMenu.IsOpen || BeamCutscene.Playing) return;
        float scale = Screen.height / 720f;
        if ((!_mover || !_mover.Dead) && !SniperSkill.Scoped) DrawCrosshair(scale);   // 조준경 안에서는 조준경의 십자선만
        if (Event.current.type == EventType.Repaint) DrawAmmo(scale);
    }

    // 탄 실린더 회전: 쏠 때마다 한 칸(360°/탄창)씩 돌아 다음 약실이 맨 위로 옴
    int _shownAmmo = -1;
    int _spins;          // 지금까지 돈 칸 수 (재장전해도 되돌리지 않음)
    float _cylinderAngle;

    static readonly Color CylinderColor = new Color32(222, 225, 231, 255); // 실린더 단색

    /// <summary>
    /// 오른쪽 아래: 리볼버 실린더 모양 탄 표시. 실린더는 한 가지 색이고 약실 구멍과 테두리 홈만 뚫려 있음.
    /// 탄이 든 약실은 같은 색 원으로 채워지고(가는 틈만 남음), 쏜 약실은 뚫린 구멍으로 보임.
    /// 쏠 때마다 실린더가 한 칸 돌아감. 그 왼쪽에 "남은 탄 / 탄창" 숫자, 재장전 중이면 "재장전 중".
    /// </summary>
    void DrawAmmo(float scale)
    {
        int size = Mathf.Max(1, magazineSize);
        if (_shownAmmo < 0) _shownAmmo = _ammo;
        if (_ammo < _shownAmmo) _spins += _shownAmmo - _ammo;
        _shownAmmo = _ammo;
        float step = 360f / size;
        float target = -_spins * step;
        // 빠르게 돌다가 살짝 감속하며 자리에 멈춤
        _cylinderAngle = Mathf.Lerp(_cylinderAngle, target, 1f - Mathf.Exp(-22f * Time.unscaledDeltaTime));
        if (Mathf.Abs(_cylinderAngle - target) < 0.05f) _cylinderAngle = target;

        float r = 46f * scale;
        var center = new Vector2(Screen.width - 40f * scale - r, Screen.height - 26f * scale - r);
        var body = new Rect(center.x - r, center.y - r, r * 2f, r * 2f);
        Color color = IsReloading ? UiTheme.Fade(CylinderColor, 0.55f) : CylinderColor;
        var texture = UiTheme.Cylinder(size);
        float orbit = r * UiTheme.ChamberOrbit, round = r * UiTheme.ChamberRadius * 0.78f;

        var oldMatrix = GUI.matrix;
        GUIUtility.RotateAroundPivot(_cylinderAngle, center);
        UiTheme.Draw(body, texture, color);
        // 탄: 맨 위 약실(_spins 번째)부터 시계 방향으로 남은 수만큼, 실린더와 같은 색
        for (int k = 0; k < _ammo; k++)
        {
            int chamber = (_spins + k) % size;
            float angle = chamber * Mathf.PI * 2f / size;
            var at = center + new Vector2(Mathf.Sin(angle), -Mathf.Cos(angle)) * orbit;
            UiTheme.Draw(new Rect(at.x - round, at.y - round, round * 2f, round * 2f), UiTheme.Disc, color);
        }
        GUI.matrix = oldMatrix;

        float right = body.x - 14f * scale;
        if (IsReloading)
        {
            var style = UiTheme.Style(UiTheme.Face.Black, 18f * scale, TextAnchor.MiddleRight);
            float blink = 0.7f + 0.3f * Mathf.Sin(Time.unscaledTime * 8f);
            UiTheme.Label(new Rect(right - 200f * scale, center.y - 16f * scale, 200f * scale, 32f * scale), "재장전 중", style,
                UiTheme.Fade(UiTheme.Accent, blink), 0.7f, 1.5f * scale);
            return;
        }
        var small = UiTheme.Style(UiTheme.Face.DisplayItalic, 20f * scale, TextAnchor.LowerRight);
        var big = UiTheme.Style(UiTheme.Face.DisplayItalic, 46f * scale, TextAnchor.LowerRight);
        string total = "/ " + magazineSize;
        float totalWidth = UiTheme.Width(total, small);
        var line = new Rect(right - 200f * scale, center.y - 30f * scale, 200f * scale, 52f * scale);
        UiTheme.Label(new Rect(line.x, line.y, line.width, line.height - 4f * scale), total, small, UiTheme.Muted, 0.6f, 1.5f * scale);
        UiTheme.Label(new Rect(line.x, line.y, line.width - totalWidth - 5f * scale, line.height), _ammo.ToString(), big,
            _ammo == 0 ? UiTheme.Danger : UiTheme.Text, 0.6f, 2f * scale);
    }

    /// <summary>자기 자신(플레이어와 그 자식)은 건너뛰고 가장 가까운 충돌체를 찾음</summary>
    bool TryHit(Vector3 origin, Vector3 direction, float distance, out RaycastHit result)
    {
        int count = Physics.RaycastNonAlloc(origin, direction, _hits, distance, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        result = default;
        bool found = false;
        for (int i = 0; i < count; i++)
        {
            if (_hits[i].transform.IsChildOf(transform)) continue;
            if (_hits[i].distance < best)
            {
                best = _hits[i].distance;
                result = _hits[i];
                found = true;
            }
        }
        return found;
    }

    /// <summary>맞은 자리에서 파편이 튀어 오름. 보스는 빨간 · 주황, 벽 · 바닥은 노란 불꽃 (임시 값)</summary>
    void SpawnHitParticles(Vector3 point, Vector3 normal, bool onBoss, bool headshot, Element? element = null)
    {
        if (_particleMaterial == null)
        {
            // 반투명이 되고 파티클 색을 그대로 쓰는 셰이더 + 가장자리가 부드러운 둥근 점
            _particleMaterial = new Material(Shader.Find("Sprites/Default")) { mainTexture = MakeDotTexture() };
        }

        var go = new GameObject("HitParticles");
        go.transform.SetPositionAndRotation(point + normal * 0.02f, Quaternion.LookRotation(normal));
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.duration = 0.5f;
        main.loop = false;
        main.playOnAwake = false;
        main.stopAction = ParticleSystemStopAction.Destroy;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.8f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(2f, onBoss ? 7f : 5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.06f, onBoss ? 0.2f : 0.12f);
        main.gravityModifier = 1.2f;
        main.startColor = onBoss
            ? new ParticleSystem.MinMaxGradient(new Color(1f, 0.15f, 0.1f), new Color(1f, 0.6f, 0.2f))
            : new ParticleSystem.MinMaxGradient(new Color(1f, 0.9f, 0.4f), new Color(1f, 0.6f, 0.2f));

        // 헤드샷은 기본 피격 파편과 같고 색만 빨강 계열
        if (headshot)
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.05f, 0.03f), new Color(0.7f, 0f, 0.02f));

        // 속성 탄환은 속성 색 파편
        if (element.HasValue)
        {
            Color c = ElementalAmmo.ColorOf(element.Value);
            main.startColor = new ParticleSystem.MinMaxGradient(c, Color.Lerp(c, Color.white, 0.6f));
        }

        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)(element.HasValue ? 30 : onBoss ? 22 : 12)) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 40f;
        shape.radius = 0.03f;

        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));

        var fade = ps.colorOverLifetime;
        fade.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        fade.color = gradient;

        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = _particleMaterial;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;

        ps.Play();
    }

    static Texture2D MakeDotTexture()
    {
        const int Size = 64;
        var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float dx = (x + 0.5f) / Size * 2f - 1f, dy = (y + 0.5f) / Size * 2f - 1f;
                float alpha = Mathf.Clamp01((1f - Mathf.Sqrt(dx * dx + dy * dy)) * 2f);
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        texture.Apply();
        return texture;
    }

    void ShowTracer(Vector3 from, Vector3 to, Color? color = null, float width = -1f)
    {
        if (_tracerMaterial == null)
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            _tracerMaterial = new Material(shader) { color = tracerColor };
        }

        var go = new GameObject("Tracer");
        var line = go.AddComponent<LineRenderer>();
        if (color.HasValue)
        {
            // 속성 탄환: 색마다 자기 재질로, 조금 더 오래 보임
            var tinted = new Material(_tracerMaterial) { color = color.Value };
            line.sharedMaterial = tinted;
            Destroy(tinted, tracerTime * 2f);
        }
        else line.sharedMaterial = _tracerMaterial;
        line.positionCount = 2;
        line.SetPosition(0, from);
        line.SetPosition(1, to);
        line.startWidth = line.endWidth = width > 0f ? width : tracerWidth;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        Destroy(go, color.HasValue ? tracerTime * 2f : tracerTime);
    }
}
