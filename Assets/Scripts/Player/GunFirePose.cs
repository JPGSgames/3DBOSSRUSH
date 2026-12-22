using UnityEngine;

/// <summary>
/// 격발 모션.
/// - 서 있을 때: Blender로 만든 클립 FireOne(한 손 격발, 0.4초)을 Animator의 FireBody 레이어(허리 위만)로 재생합니다.
///   클립은 정면 수평으로 쏘는 동작이라, 애니메이션이 끝난 뒤 오른팔을 조준한 곳 쪽으로 돌려 맞춥니다(반동은 클립 그대로).
///   계속 쏘는 동안은 쏜 뒤의 정지 포즈에서 팔을 내리지 않고 기다렸다가, 다음 발은 팔이 올라간 프레임부터 이어 갑니다
///   (매 발마다 팔이 내려갔다 홱 올라오며 튀지 않게). 이어 붙일 때 생기는 자세 차이는 짧게 섞어 없앱니다.
/// - 걷거나 달리는 중: 다리는 기존 클립 그대로 두고, 코드로 만든 임시 자세(오른팔을 조준한 곳으로 뻗음)만 겹칩니다.
/// - 서 있는 정도(Stand)에 따라 둘이 섞입니다. 슬라이딩 · 점프 때는 Cancel로 빠르게 내려 클립으로 돌아갑니다.
/// - 오른팔이 혼자 돌 수 있는 범위는 가슴 기준으로 제한합니다(안쪽 armInMax, 바깥쪽 armOutMax, 위아래 armPitchMax).
///   안쪽(왼쪽)으로 많이 돌리면 팔이 가슴을 뚫고 지나가므로, 그 너머는 허리 위를 비틀어 맞춥니다.
/// - 허리 위(상체): 조준점이 팔의 범위를 넘으면 그만큼 허리를 비틀어(최대 waistMax) 총구가 그쪽을 향하게 함. 골반 · 다리는 안 돎.
/// - 머리: 쏘는 동안 조준한 곳을 봅니다(목과 머리를 돌림). 한계는 실제 가슴 뼈 방향 기준이라 달리며 상체가 숙여져도
///   목이 그만큼 더 꺾이지 않습니다. 머리가 도는 속도에도 한계가 있어 조준점이 갑자기 바뀌어도 홱 돌지 않습니다.
/// - 우클릭 조준(AimStance): 두 손 자세 · 걸음은 CCharacterAnim이 트는 Aim 클립이 만듭니다. 여기서는 총구가 조준점을 향하게
///   상체를 돌리고, 위아래는 상체와 두 팔이 나눠 맡으며, 발사 반동은 AimFire 클립을 더하기 레이어로 겹칩니다. 코드 자세 · 허리 비틀기 · 머리 돌리기는 쓰지 않습니다.
/// FireTwo(양손 조준 뒤 격발)도 C.fbx에 들어 있지만 쓰지 않습니다. (docs/CHARACTER_C.md)
/// 코드 자세의 수치는 임시 값입니다.
/// </summary>
[DefaultExecutionOrder(60)] // CCharacterAnim(50)이 자세를 다 고친 뒤, CCostumeSprings(100)가 의상을 움직이기 전
public class GunFirePose : MonoBehaviour
{
    [Header("코드 자세: 올리기 · 내리기 (초, 임시 값)")]
    public float raiseTime = 0.08f;
    public float lowerTime = 0.2f;
    [Tooltip("우클릭 조준으로 팔을 올리는 시간")]
    public float aimRaiseTime = 0.14f;
    [Tooltip("우클릭 조준을 풀 때 팔을 내리는 시간")]
    public float aimLowerTime = 0.4f;
    [Tooltip("슬라이딩 · 점프로 끊길 때 내리는 시간")]
    public float cancelTime = 0.06f;

    [Header("코드 자세: 팔 (임시 값)")]
    [Tooltip("팔을 뻗는 정도. 1이면 완전히 폄")]
    [Range(0.6f, 1f)] public float reachShare = 0.92f;
    [Tooltip("팔꿈치가 향하는 쪽 (캐릭터 기준: 오른쪽, 아래, 앞)")]
    public Vector3 elbowSide = new Vector3(0.5f, -0.8f, -0.2f);

    [Header("코드 자세: 반동 (임시 값)")]
    [Tooltip("총구가 튀어 오르는 각도 (도)")]
    public float kickAngle = 7f;
    [Tooltip("팔이 뒤로 밀리는 거리 (m)")]
    public float kickBack = 0.05f;
    [Tooltip("반동이 사라지는 빠르기")]
    public float kickDecay = 12f;
    [Tooltip("움직이는 중에 상체가 뒤로 젖혀지는 각도 (도)")]
    public float moveLean = 2f;
    [Tooltip("이 속도(m/s) 이상이면 움직이며 쏘는 것으로 침")]
    public float moveSpeed = 1.5f;

    [Header("오른팔이 혼자 도는 범위 (가슴 기준, 도, 임시 값)")]
    [Tooltip("안쪽(왼쪽)으로. 이보다 크면 팔이 가슴을 뚫고 지나감. 그 너머는 허리가 맡음")]
    public float armInMax = 25f;
    [Tooltip("바깥쪽(오른쪽)으로")]
    public float armOutMax = 60f;
    [Tooltip("위아래로")]
    public float armPitchMax = 45f;

    [Header("머리 (임시 값)")]
    [Tooltip("조준하는 동안 머리가 조준한 곳을 보는 정도. 0이면 안 돌림")]
    [Range(0f, 1f)] public float headShare = 1f;
    [Tooltip("머리가 가슴 정면에서 좌우로 돌 수 있는 최대 각도 (도)")]
    public float headYawLimit = 55f;
    [Tooltip("머리가 가슴 정면에서 위로 들 수 있는 최대 각도 (도)")]
    public float headPitchUp = 25f;
    [Tooltip("머리가 가슴 정면에서 아래로 숙일 수 있는 최대 각도 (도)")]
    public float headPitchDown = 30f;
    [Tooltip("머리가 도는 최대 속도 (도/초). 조준점이 갑자기 바뀌어도 홱 돌지 않게")]
    public float headTurnSpeed = 900f;
    [Tooltip("머리를 돌릴 때 목이 맡는 비율 (나머지는 머리 뼈)")]
    [Range(0f, 1f)] public float neckShare = 0.4f;
    [Tooltip("움직이며 쏠 때 발사 순간 머리가 뒤로 젖혀지는 각도 (도). 서 있을 때는 클립(FireOne)의 머리 반동을 따름")]
    public float headKick = 6f;
    [Tooltip("조준하기 시작할 때 머리가 돌아가는 시간 (초). 팔보다 먼저 봄")]
    public float headRaiseTime = 0.1f;
    [Tooltip("조준이 끝나고 머리가 돌아오는 시간 (초)")]
    public float headLowerTime = 0.3f;

    [Header("허리 비틀기 (임시 값)")]
    [Tooltip("허리 위(상체)가 비틀릴 수 있는 최대 각도 (도). 골반 · 다리는 돌지 않음")]
    public float waistMax = 90f;
    [Tooltip("허리가 비틀어지는 시간 (초)")]
    public float waistRaiseTime = 0.06f;
    [Tooltip("조준이 끝나고 허리가 돌아오는 시간 (초)")]
    public float waistLowerTime = 0.25f;
    [Tooltip("허리가 비틀어지는 최대 속도 (도/초)")]
    public float waistMaxSpeed = 900f;

    [Header("클립 (Blender FireOne)")]
    public string bodyLayerName = "FireBody";
    public string clipState = "FireOne";
    [Tooltip("클립이 시작해 총이 나가는 프레임까지 (60fps 기준 8프레임). build_gunfire.py의 ONE_FIRE")]
    public float shotTime = 8f / 60f;
    [Tooltip("클립 길이 (24프레임)")]
    public float clipLength = 24f / 60f;
    [Tooltip("클립이 올라오고 내려갈 때 레이어가 섞이는 시간")]
    public float layerFade = 0.05f;
    [Tooltip("계속 쏘는 동안 멈춰 기다리는 프레임 (쏜 뒤 정지 포즈의 끝, 팔이 내려가기 직전). build_gunfire.py의 ONE_RAISE_END")]
    public float holdTime = 16f / 60f;
    [Tooltip("계속 쏠 때 다음 발을 시작하는 프레임 (팔이 다 올라간 뒤)")]
    public float chainStart = 4f / 60f;
    [Tooltip("다음 발로 이어 붙일 때 이전 자세에서 섞어 넘어가는 시간 (초)")]
    public float chainBlend = 0.08f;
    [Tooltip("클립이 총을 쏘는 순간, 총구가 몸 정면에서 얼마나 벗어나 있는지 (도: 오른쪽 +, 위 +). 처음 한 번은 이 값을 쓰고, 이후에는 쏠 때마다 직접 잰 값으로 고침. 리볼버 프리팹과 클립의 권총 모양이 달라서 생기는 차이")]
    public Vector2 clipBarrelOffset = new Vector2(17f, -1f);

    [Header("우클릭 조준: 두 손 (임시 값)")]
    public string aimLayerName = "AimFire";
    [Tooltip("총구를 조준점으로 맞추는 보정이 켜지고 꺼지는 시간 (초). AimIn 클립 길이에 맞춤")]
    public float aimBlendTime = 0.2f;
    [Tooltip("위아래로 겨눌 수 있는 최대 각도 (도)")]
    public float aimPitchLimit = 45f;
    [Tooltip("위아래 각도 중 상체(허리 · 가슴)가 맡는 비율. 나머지는 두 팔이 듦. 1이면 상체만 젖혀져 높이 겨눌 때 허리가 뒤로 꺾임")]
    [Range(0f, 1f)] public float aimTorsoShare = 0.35f;
    [Tooltip("팔이 든 각도 중 머리도 따라 보는 비율")]
    [Range(0f, 1f)] public float aimHeadShare = 0.4f;
    [Tooltip("상체가 좌우로 돌 수 있는 최대 각도 (도). 몸이 조준하는 쪽으로 도는 동안 먼저 따라감")]
    public float aimYawLimit = 50f;

    /// <summary>총구로 겨눌 곳 (월드). PlayerGun이 매 프레임 넣어 줌</summary>
    [HideInInspector] public Vector3 aimPoint;

    /// <summary>재장전 모션(ReloadAnim)이 덮는 정도 (0~1). 그만큼 조준 보정 · 허리 비틀기 · 머리 돌리기를 거둠</summary>
    [System.NonSerialized] public float suppress;

    /// <summary>머리가 조준점을 덜 보는 정도 (0~1). 아주 가까이서 높은 곳을 겨눌 때 고개가 뒤로 꺾이지 않게 (EyeCardThrow)</summary>
    [System.NonSerialized] public float headCalm;

    /// <summary>0보다 크면 코드 자세의 팔과 고개를 이 시간(초)에 걸쳐 천천히 들고 내림. 서 있어도 코드 자세를 씀 (EyeCardThrow)</summary>
    [System.NonSerialized] public float ease;

    /// <summary>우클릭으로 조준하는 중: 서 있어도 클립 대신 코드 자세로 팔을 든 채 겨눔 (PlayerGun이 정함)</summary>
    [System.NonSerialized] public bool holdAim;

    /// <summary>코드 자세의 팔을 들고 있어야 하는지 (PlayerGun이 정함)</summary>
    public bool Aiming
    {
        get => _aiming;
        set
        {
            _aiming = value;
            if (value) _cancelled = false;
        }
    }

    /// <summary>두 손 조준 자세를 쓰는 중인지</summary>
    public bool TwoHanded => _aimLayer >= 0 && _mover != null && _mover.AimStance && !_cancelled;
    /// <summary>팔이 다 올라가 쏠 수 있는지</summary>
    public bool Ready => TwoHanded ? _aim >= 0.7f : _weight >= 0.95f;
    /// <summary>코드 자세가 얼마나 적용되는지 (0~1)</summary>
    public float Weight => _weight;
    /// <summary>서 있는 정도 (1 서 있음 ~ 0 움직임)</summary>
    public float Stand => _stand;
    /// <summary>클립이 재생 중인지</summary>
    public bool ClipActive => _clipActive;
    /// <summary>허리 위를 비튼 각도 (도, 오른쪽 +)</summary>
    public float WaistTwist => _twist;
    /// <summary>총구가 가리키는 방향과 조준점 방향의 차이 (도). 총알은 조준점으로 나가므로 0에 가까워야 어긋나지 않음</summary>
    public float MuzzleToAim => _muzzle == null ? 0f : Vector3.Angle(_muzzle.forward, aimPoint - _muzzle.position);
    /// <summary>서 있을 때 클립을 시작해서 총이 나가기까지 걸리는 시간 (움직일 때는 0). 정지 포즈에서 이어 쏘면 그만큼 짧음</summary>
    public float ShotLead => !TwoHanded && _stand >= 0.5f && _animator != null && _bodyLayer >= 0 ? shotTime - (_held ? chainStart : 0f) : 0f;

    SimplePlayerMover _mover;
    Animator _animator;
    Transform _muzzle;
    Transform _shoulderL, _upperArmL, _foreArmL, _handL;
    Transform _shoulder, _upperArm, _foreArm, _hand, _spine, _chest, _neck, _head;
    Vector3 _headFrontLocal;              // 머리 뼈 기준으로 머리가 보는 쪽 (처음 자세에서 몸 정면)
    Vector3 _chestFrontLocal, _chestUpLocal;   // 가슴 뼈 기준의 정면 · 위 (처음 자세에서 잼)
    float _headWeight;
    Vector2 _headLook;                    // 머리가 보는 쪽 (가슴 기준 yaw, pitch). 속도 한계를 두고 따라감
    bool _headLookValid;
    float _twist, _twistVelocity;   // 허리 위를 비튼 각도 (도, 오른쪽 +)
    int _twistSide;                 // 바로 뒤를 겨눌 때 어느 쪽으로 비틀던 중인지 (-1, 0, 1). 뒤를 지날 때 반대쪽으로 확 돌지 않게
    int _bodyLayer = -1, _aimLayer = -1;
    float _aim;                 // 두 손 조준의 총구 맞춤이 적용되는 정도 (0~1)
    float _shotAt = -10f;       // 두 손으로 마지막으로 쏜 시각
    Vector3 _aimBarrel;         // 조준 클립에서 총구가 향하는 방향 (몸 기준, 반동 없을 때 잰 값)
    bool _aimBarrelKnown;
    const float AimShotLength = 24f / 60f;
    bool _aiming, _cancelled, _heldAim;   // _heldAim: 우클릭 조준을 풀고 아직 팔을 내리는 중
    float _weight, _kick, _stand = 1f;
    float _armLength;
    // 클립
    bool _clipActive, _shotDone, _held;
    float _clipStart, _layerWeight;
    Vector3 _barrelLocal;      // 클립이 격발하는 순간 총구 방향 (몸 기준)
    bool _barrelKnown;
    // 다음 발로 이어 붙일 때 섞기
    Transform[] _blendBones;
    Quaternion[] _lastPose, _blendFrom;
    float _blendAge = -1f;

    public void Setup(SimplePlayerMover mover, Transform muzzle)
    {
        _mover = mover;
        _muzzle = muzzle;
        _animator = GetComponent<Animator>();
        if (_animator != null)
        {
            _bodyLayer = _animator.GetLayerIndex(bodyLayerName);
            _aimLayer = _animator.GetLayerIndex(aimLayerName);
            if (_aimLayer < 0) Debug.LogWarning("GunFirePose: Animator에 " + aimLayerName + " 레이어가 없어 두 손 조준을 쓰지 않습니다. (Tools ▸ Gun ▸ Set Up Fire Clips)");
            if (_bodyLayer < 0) Debug.LogWarning("GunFirePose: Animator에 " + bodyLayerName + " 레이어가 없어 서 있을 때도 코드 자세를 씁니다. (Tools ▸ Gun ▸ Set Up Fire Clips)");
        }
        // 메시와 이름이 같은 뼈가 있어서 렌더러가 붙은 것은 건너뜀
        Transform Find(string name)
        {
            foreach (var t in GetComponentsInChildren<Transform>(true))
                if (t.name == name && t.GetComponent<Renderer>() == null) return t;
            return null;
        }
        _shoulder = Find("shoulder.R");
        _shoulderL = Find("shoulder.L");
        _upperArmL = Find("upper_arm.L");
        _foreArmL = Find("fore_arm.L");
        _handL = Find("hand.L");
        _upperArm = Find("upper_arm.R");
        _foreArm = Find("fore_arm.R");
        _hand = Find("hand.R");
        _spine = Find("spine.001");   // 허리쪽
        _chest = Find("spine");       // 가슴쪽
        _neck = Find("neck");
        _head = Find("head");
        // 머리 · 가슴이 보는 쪽: 아직 애니메이션이 자세를 만들기 전(원래 모델 자세)에는 몸 정면을 봄. 뼈 축 방향을 몰라도 되게 이때 재 둠
        if (_head != null) _headFrontLocal = Quaternion.Inverse(_head.rotation) * mover.transform.forward;
        else Debug.LogWarning("GunFirePose: 머리 뼈(head)를 찾지 못해 머리는 돌리지 않습니다.");
        if (_chest != null)
        {
            _chestFrontLocal = Quaternion.Inverse(_chest.rotation) * mover.transform.forward;
            _chestUpLocal = Quaternion.Inverse(_chest.rotation) * mover.transform.up;
        }
        if (_upperArm == null || _foreArm == null || _hand == null || muzzle == null)
        {
            Debug.LogWarning("GunFirePose: 오른팔 뼈나 Muzzle을 찾지 못해 격발 모션을 쓰지 않습니다.");
            enabled = false;
            return;
        }
        _blendBones = new[] { _spine, _chest, _neck, _head, _shoulder, _upperArm, _foreArm, _hand, _shoulderL, _upperArmL, _foreArmL, _handL };
        _lastPose = new Quaternion[_blendBones.Length];
        _blendFrom = new Quaternion[_blendBones.Length];
    }

    /// <summary>
    /// 쏠 차례인지 PlayerGun이 매 프레임 물어봄. 서 있으면 클립을 시작하고 총이 나가는 프레임에 true,
    /// 움직이면 코드 자세의 팔이 다 올라간 뒤 true.
    /// begin: 지금 다음 발을 시작해도 되는지(발사 간격에서 클립의 준비 시간을 뺀 때가 지남), due: 발사 간격이 지났는지
    /// </summary>
    public bool TryFire(bool begin, bool due)
    {
        if (ShotLead <= 0f) return due && Ready;
        float t = Time.time - _clipStart;
        if (_clipActive && !_held && t >= clipLength) _clipActive = false;
        if (!_clipActive || _held)
        {
            if (!begin) return false;
            // 정지 포즈에서 기다리던 중이면 팔이 올라간 프레임부터 이어 가고, 자세 차이는 섞어 넘어감
            float from = _held ? chainStart : 0f;
            if (_held) StartChainBlend();
            _held = false;
            _clipActive = true;
            _shotDone = false;
            _clipStart = Time.time - from;
            _animator.Play(clipState, _bodyLayer, from / clipLength);
            return false;
        }
        if (!_shotDone && t >= shotTime)
        {
            _shotDone = true;
            return true;
        }
        return false;
    }

    CPoseInertia _inertia;   // CCharacterAnim이 붙임

    void KickInertia()
    {
        if (_inertia || TryGetComponent(out _inertia)) _inertia.Kick();
    }

    /// <summary>발사 순간: 코드 자세는 총구가 튀어 오르고 팔이 밀림 (클립이 도는 중에는 클립이 반동을 가짐). strength = 평소 한 발의 몇 배</summary>
    public void Kick(float strength = 1f)
    {
        if (!TwoHanded)
        {
            _kick = strength;
            return;
        }
        _shotAt = Time.time;
        _animator.Play("AimFire", _aimLayer, 0f);   // 상태 이름 (GunClipSetup.AimLayer)
    }

    /// <summary>슬라이딩 · 점프가 시작됨: 격발을 끊고 빠르게 내림</summary>
    public void Cancel()
    {
        if (!_cancelled && (_weight > 0f || _clipActive || TwoHanded)) KickInertia(); // 매 프레임 불리므로 끊기는 순간에만
        _cancelled = true;
        holdAim = false;
        _kick = 0f;
        _clipActive = false;
        _held = false;
        _blendAge = -1f;
        _shotAt = -10f;
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (_mover == null) return;

        if (dt > 0f)
        {
            bool two = TwoHanded;
            _aim = Mathf.MoveTowards(_aim, two ? 1f : 0f, dt / Mathf.Max(0.01f, aimBlendTime));
            if (two)
            {
                // 두 손 자세는 클립이 만듦: 한 손 코드 자세 · FireOne은 내려 둠 (조준을 풀 때 한 손 자세가 잠깐 나오지 않게)
                _weight = 0f;
                _clipActive = _held = false;
                _heldAim = false;
            }
            float target = _aiming && !_cancelled && !two ? 1f : 0f;
            _heldAim = (holdAim && !two) || (_heldAim && _weight > 0f);
            float time = _cancelled ? cancelTime : target > _weight ? (holdAim ? aimRaiseTime : raiseTime) : _heldAim ? Mathf.Max(lowerTime, aimLowerTime) : lowerTime;
            if (ease > 0f && !_cancelled) time = Mathf.Max(time, ease);
            _weight = Mathf.MoveTowards(_weight, target, dt / Mathf.Max(0.01f, time));
            _kick *= Mathf.Exp(-kickDecay * dt);
            float standTarget = !holdAim && ease <= 0f && _mover.Speed < moveSpeed && !_mover.Pushing ? 1f : 0f;
            _stand = Mathf.MoveTowards(_stand, standTarget, dt / 0.15f);
            float headTarget = _aiming && !_cancelled && !two ? 1f : 0f;
            _headWeight = Mathf.MoveTowards(_headWeight, headTarget,
                dt / Mathf.Max(0.01f, ease, headTarget > _headWeight ? headRaiseTime : headLowerTime));
            UpdateHold();
            if (_clipActive && !_held && Time.time - _clipStart >= clipLength) _clipActive = false;
        }

        // 클립: 서 있는 정도만큼 FireBody 레이어를 섞음. 조준 보정은 팔이 올라가 있는 동안만
        float clipWeight = 0f;
        if (_animator != null && _bodyLayer >= 0)
        {
            if (dt > 0f)
                _layerWeight = Mathf.MoveTowards(_layerWeight, _clipActive ? 1f : 0f, dt / Mathf.Max(0.01f, layerFade));
            clipWeight = _layerWeight * _stand * (1f - _aim);
            _animator.SetLayerWeight(_bodyLayer, clipWeight);
        }
        // 두 손 반동 레이어는 쏜 직후에만 켬
        if (_aimLayer >= 0)
            _animator.SetLayerWeight(_aimLayer, Time.time - _shotAt < AimShotLength + 0.05f ? _aim : 0f);
        bool clipPose = clipWeight > 0.001f && _clipActive;
        float free = 1f - suppress;   // 재장전 자세 위에는 조준 보정을 얹지 않음
        float since = clipPose ? Time.time - _clipStart : 0f;
        // 격발 직전(반동 전)의 총구 방향을 재 둠: 보정의 기준이 됨. 허리를 비틀기 전(애니메이션 그대로)에 재야 함.
        // 이어 붙이며 섞는 중에는 자세가 클립 그대로가 아니니 재지 않음. 잰 값은 조금씩 따라가 기준이 한 번에 튀지 않게
        if (clipPose && suppress <= 0f && _blendAge < 0f && since >= shotTime - 0.03f && since < shotTime && _stand >= 0.99f && _layerWeight >= 0.99f)
        {
            Vector3 measured = _mover.transform.InverseTransformDirection(_muzzle.forward);
            _barrelLocal = _barrelKnown ? Vector3.Slerp(_barrelLocal, measured, 0.5f) : measured;
            _barrelKnown = true;
        }

        // 허리 위: 팔이 혼자 닿지 못하게 벌어진 만큼 비틀어, 아래 팔 보정 · 코드 자세가 그 위에서 총구를 맞춤
        UpdateWaist(dt);
        if (clipPose && free > 0.001f) AimClip(clipWeight * ArmRaised(since) * free, aimPoint);

        // 코드 자세: 움직이는 만큼
        float procedural = Mathf.SmoothStep(0f, 1f, _weight) * (_bodyLayer >= 0 ? 1f - _stand : 1f) * (1f - _aim) * free;
        if (procedural > 0.001f) Apply(procedural, _kick, aimPoint);
        if (_aim * free > 0.001f) AimUpperBody(Mathf.SmoothStep(0f, 1f, _aim) * free, aimPoint);

        // 다음 발로 이어 붙인 직후: 이전 프레임의 자세에서 섞어 넘어감
        ChainBlend(dt);

        // 머리: 몸이 어떻게 움직이든(클립 · 코드 자세) 마지막에 조준한 곳을 보게 함. 발사하면 뒤로 젖혀짐(서 있으면 클립의 표, 움직이면 코드 반동)
        float clipLift = clipPose ? HeadLift(since) : 0f;
        float lift = Mathf.Lerp(headKick * _kick, clipLift, _stand * _layerWeight);
        AimHead(Mathf.SmoothStep(0f, 1f, _headWeight) * headShare * (1f - headCalm) * free, aimPoint, lift, dt);
    }

    /// <summary>
    /// 계속 쏘는 동안(조준이 이어지는 동안) 쏜 뒤의 정지 포즈에서 클립을 멈춰 둠. 조준이 끝나면 멈춘 곳에서 이어 팔을 내림
    /// </summary>
    void UpdateHold()
    {
        if (_animator == null || _bodyLayer < 0) return;
        bool keep = _clipActive && _shotDone && _aiming && !_cancelled && _stand >= 0.5f;
        if (!keep)
        {
            _held = false;   // 멈췄던 곳(_clipStart 기준)에서 그대로 이어 재생됨
            return;
        }
        if (_held || Time.time - _clipStart >= holdTime)
        {
            _held = true;
            _clipStart = Time.time - holdTime;
            _animator.Play(clipState, _bodyLayer, holdTime / clipLength);
        }
    }

    void StartChainBlend()
    {
        if (_blendBones == null) return;
        for (int i = 0; i < _blendBones.Length; i++) _blendFrom[i] = _lastPose[i];
        _blendAge = 0f;
    }

    // 허리 · 양팔 · 목 · 머리의 마지막 자세를 기억하고, 이어 붙인 직후에는 그 자세에서 지금 자세로 섞음.
    // 왼팔은 클립의 반동 자세(벌어짐)에서 팔이 올라간 프레임 자세로 바뀌므로 함께 섞어야 튀지 않음. 머리는 이 뒤에 AimHead가 조준 쪽으로 돌림
    void ChainBlend(float dt)
    {
        if (_blendBones == null) return;
        if (_blendAge >= 0f)
        {
            _blendAge += dt;
            float w = Mathf.SmoothStep(0f, 1f, _blendAge / Mathf.Max(0.01f, chainBlend));
            for (int i = 0; i < _blendBones.Length; i++)
                if (_blendBones[i]) _blendBones[i].localRotation = Quaternion.Slerp(_blendFrom[i], _blendBones[i].localRotation, w);
            if (w >= 1f) _blendAge = -1f;
        }
        for (int i = 0; i < _blendBones.Length; i++)
            if (_blendBones[i]) _lastPose[i] = _blendBones[i].localRotation;
    }

    /// <summary>비튼 허리 위(가슴)가 향하는 방향. 비틀지 않았으면 몸 방향 그대로</summary>
    Quaternion ChestFrame => Quaternion.AngleAxis(_twist, _mover.transform.up) * _mover.transform.rotation;

    /// <summary>실제 가슴 뼈가 향하는 방향 (애니메이션의 숙임 · 기울기 · 허리 비틀기를 모두 포함)</summary>
    Quaternion ChestBoneFrame => _chest == null
        ? ChestFrame
        : Quaternion.LookRotation(_chest.rotation * _chestFrontLocal, _chest.rotation * _chestUpLocal);

    /// <summary>클립이 격발하는 순간 총구가 향하는 방향 (몸 기준)</summary>
    Vector3 BarrelLocal => _barrelKnown
        ? _barrelLocal
        : Quaternion.Euler(-clipBarrelOffset.y, clipBarrelOffset.x, 0f) * Vector3.forward;

    static void YawPitch(Vector3 local, out float yaw, out float pitch)
    {
        local.Normalize();
        yaw = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
        pitch = Mathf.Asin(Mathf.Clamp(local.y, -1f, 1f)) * Mathf.Rad2Deg;
    }

    /// <summary>
    /// want(월드 방향)를 reference(월드 방향, 팔이 원래 향하는 쪽)에서 팔이 혼자 돌 수 있는 범위 안으로 줄임. 가슴(비튼 허리) 기준
    /// </summary>
    Vector3 ClampToArm(Vector3 want, Vector3 reference)
    {
        Quaternion frame = ChestFrame;
        Quaternion inv = Quaternion.Inverse(frame);
        YawPitch(inv * reference, out float ry, out float rp);
        YawPitch(inv * want, out float wy, out float wp);
        float dy = Mathf.Clamp(Mathf.DeltaAngle(ry, wy), -armInMax, armOutMax);
        float p = Mathf.Clamp(wp, rp - armPitchMax, rp + armPitchMax);
        return frame * (Quaternion.Euler(-p, ry + dy, 0f) * Vector3.forward);
    }

    /// <summary>
    /// 허리 위를 비틂. 조준점이 팔의 범위(총구가 평소 향하는 방향에서 안쪽 armInMax, 바깥쪽 armOutMax)를 넘은 만큼 비틀고(최대 waistMax).
    /// spine.001(허리)과 spine(가슴)이 반씩 나눠 돌고, 골반(hips)과 몸 방향은 건드리지 않음.
    /// </summary>
    void UpdateWaist(float dt)
    {
        bool on = _aiming && !_cancelled && !TwoHanded && _spine != null && suppress < 0.5f;
        float goal = 0f;
        if (!on) _twistSide = 0;
        else
        {
            Vector3 to = aimPoint - _spine.position;
            to.y = 0f;
            if (to.sqrMagnitude > 0.04f)
            {
                Vector3 local = _mover.transform.InverseTransformDirection(to);
                Vector3 barrel = BarrelLocal;
                // 총구가 평소 향하는 방향(오른쪽으로 약간 치우침)에서 조준점까지 팔이 돌아야 하는 각도
                float a = Mathf.DeltaAngle(0f, Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg - Mathf.Atan2(barrel.x, barrel.z) * Mathf.Rad2Deg);
                // 오른쪽으로 비틀 때와 왼쪽으로 비틀 때 중 총구가 조준점에 더 가까이 닿는 쪽을 고름(총 든 팔은 바깥쪽으로 더 많이 돎).
                // 뒤를 지날 때 허리가 왔다 갔다 하지 않게, 반대쪽이 확실히(15° 넘게) 나을 때만 바꿈
                float toRight = Mathf.Repeat(a, 360f), toLeft = 360f - toRight;
                float missRight = Mathf.Max(0f, toRight - waistMax - armOutMax), missLeft = Mathf.Max(0f, toLeft - waistMax - armInMax);
                if (_twistSide == 0) _twistSide = missRight <= missLeft ? 1 : -1;
                else if (_twistSide > 0 ? missRight - missLeft > 15f : missLeft - missRight > 15f) _twistSide = -_twistSide;
                a = _twistSide > 0 ? toRight : -toLeft;
                goal = a >= 0f
                    ? Mathf.Clamp(a - armOutMax, 0f, waistMax)
                    : -Mathf.Clamp(-a - armInMax, 0f, waistMax);
            }
            else goal = _twist;   // 바로 위 · 아래를 겨눔: 방향이 불안정하니 그대로 둠
        }

        if (dt > 0f)
        {
            float time = _cancelled ? cancelTime : Mathf.Abs(goal) >= Mathf.Abs(_twist) ? waistRaiseTime : waistLowerTime;
            _twist = Mathf.SmoothDamp(_twist, goal, ref _twistVelocity, Mathf.Max(0.01f, time), waistMaxSpeed, dt);
        }
        if (Mathf.Abs(_twist) < 0.01f) return;

        Vector3 up = _mover.transform.up;
        float share = _chest != null ? 0.5f : 1f;
        if (_spine) _spine.rotation = Quaternion.AngleAxis(_twist * share, up) * _spine.rotation;
        if (_chest) _chest.rotation = Quaternion.AngleAxis(_twist * share, up) * _chest.rotation;
    }

    /// <summary>
    /// 두 손 조준: 조준 클립은 총을 몸 정면 수평으로 들고 있으므로, 그 방향에서 조준점까지의 차이를 맞춤.
    /// 좌우는 허리 · 가슴이 반씩 돌고, 위아래는 상체(aimTorsoShare)와 두 팔이 나눠 맡음. 팔은 오른팔을 어깨에서 들고
    /// 왼손은 그만큼 따라가게 해(TwoBone) 두 손이 벌어지지 않게 함.
    /// 총구 방향은 반동이 없을 때 잰 값을 기준으로 삼아, 클립의 반동은 그대로 남음
    /// </summary>
    void AimUpperBody(float weight, Vector3 aim)
    {
        if (_spine == null || _chest == null) return;
        Transform body = _mover.transform;
        bool calm = suppress <= 0f && _aim >= 0.99f && Time.time - _shotAt > AimShotLength + 0.1f && !_animator.IsInTransition(0);
        if (calm)
        {
            Vector3 measured = body.InverseTransformDirection(_muzzle.forward);
            _aimBarrel = _aimBarrelKnown ? Vector3.Slerp(_aimBarrel, measured, 0.1f) : measured;
            _aimBarrelKnown = true;
        }
        Vector3 barrel = _aimBarrelKnown ? _aimBarrel : body.InverseTransformDirection(_muzzle.forward);
        Vector3 to = aim - _muzzle.position;
        if (to.sqrMagnitude < 0.25f) return;
        YawPitch(barrel, out float by, out float bp);
        YawPitch(body.InverseTransformDirection(to), out float wy, out float wp);
        float yaw = Mathf.Clamp(Mathf.DeltaAngle(by, wy), -aimYawLimit, aimYawLimit);
        float pitch = Mathf.Clamp(wp - bp, -aimPitchLimit, aimPitchLimit);
        Vector3 side = body.rotation * (Quaternion.Euler(0f, by + yaw, 0f) * Vector3.right);
        bool arms = _upperArmL != null && _foreArmL != null && _handL != null;
        float torso = arms ? aimTorsoShare : 1f;
        Quaternion turn = Quaternion.AngleAxis(-pitch * torso * weight, side) * Quaternion.AngleAxis(yaw * weight, body.up);
        Quaternion half = Quaternion.Slerp(Quaternion.identity, turn, 0.5f);
        _spine.rotation = half * _spine.rotation;
        _chest.rotation = half * _chest.rotation;
        if (!arms) return;

        LiftArms(-pitch * (1f - torso) * weight, side);
        // 상체와 팔이 돌면 총구 자리도 옮겨 가므로, 새 자리에서 본 각도의 차이를 한 번 더 맞춤
        YawPitch(body.InverseTransformDirection(aim - _muzzle.position), out _, out float wp2);
        LiftArms(-(Mathf.Clamp(wp2 - bp, -aimPitchLimit, aimPitchLimit) - pitch) * weight, side);
    }

    // 두 손을 붙인 채 팔을 side 축으로 degrees만큼 돌림 (음수가 위): 오른팔은 어깨에서, 왼손은 오른손을 따라감
    void LiftArms(float degrees, Vector3 side)
    {
        if (Mathf.Abs(degrees) < 0.01f) return;
        Quaternion lift = Quaternion.AngleAxis(degrees, side);
        Vector3 grip = _handL.position - _hand.position;          // 오른손에서 왼손까지
        Vector3 elbow = _foreArmL.position - _upperArmL.position;
        Quaternion handTurn = _handL.rotation;
        _upperArm.rotation = lift * _upperArm.rotation;
        TwoBone(_upperArmL, _foreArmL, _handL, _hand.position + lift * grip, lift * elbow);
        _handL.rotation = lift * handTurn;
        if (_neck != null) _neck.rotation = Quaternion.AngleAxis(degrees * aimHeadShare, side) * _neck.rotation;
    }

    /// <summary>
    /// 머리가 조준한 곳을 보게 함. 애니메이션이 만든 머리 방향에서 시작해 weight만큼만 조준 쪽으로 돌림(목이 일부, 머리 뼈가 나머지).
    /// 몸통과 다리는 건드리지 않음. 한계는 실제 가슴 뼈 정면 기준 headYawLimit · headPitchUp · headPitchDown이고,
    /// 보는 쪽은 headTurnSpeed보다 빠르게 바뀌지 않음. lift(도)는 발사 반동으로 머리가 뒤로 젖혀지는(턱이 올라가는) 만큼
    /// </summary>
    void AimHead(float weight, Vector3 aim, float lift, float dt)
    {
        if (_head == null) return;
        if (weight <= 0.001f)
        {
            _headLookValid = false;
            return;
        }
        Quaternion body = ChestBoneFrame;
        Quaternion inv = Quaternion.Inverse(body);
        Vector3 front = _head.rotation * _headFrontLocal;

        Vector3 to = aim - _head.position;
        float yaw, pitch;
        if (to.sqrMagnitude < 0.01f)
        {
            if (!_headLookValid) return;
            yaw = _headLook.x;
            pitch = _headLook.y;
        }
        else
        {
            YawPitch(inv * to, out yaw, out pitch);
            yaw = Mathf.Clamp(yaw, -headYawLimit, headYawLimit);
            pitch = Mathf.Clamp(pitch, -headPitchDown, headPitchUp);
        }
        // 처음에는 애니메이션의 머리 방향에서 출발. 이후 보는 쪽은 속도 한계를 두고 따라감
        if (!_headLookValid)
        {
            YawPitch(inv * front, out float fy, out float fp);
            _headLook = new Vector2(fy, fp);
            _headLookValid = true;
        }
        float step = headTurnSpeed * Mathf.Max(dt, 0f);
        _headLook = Vector2.MoveTowards(_headLook, new Vector2(yaw, pitch), step);

        Vector3 want = body * (Quaternion.Euler(-(_headLook.y + lift), _headLook.x, 0f) * Vector3.forward);
        Vector3 goal = Vector3.Slerp(front, want, weight);
        if (_neck != null)
            _neck.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(front, goal), neckShare) * _neck.rotation;
        Vector3 now = _head.rotation * _headFrontLocal;
        _head.rotation = Quaternion.FromToRotation(now, goal) * _head.rotation;
    }

    /// <summary>애니메이션이 만든 머리 방향과 몸 정면의 차이 (도). 머리 방향 기준이 맞는지 확인용</summary>
    public float HeadFrontOffset => _head == null ? 0f : Vector3.Angle(_head.rotation * _headFrontLocal, _mover.transform.forward);

    // 클립 FireOne(build_gunfire.py의 ONE 표)을 프레임(60fps)마다 옮긴 값. 0프레임부터 24프레임까지, 사이는 직선으로 이음
    // 팔이 올라가 있는 정도 (0 = 내려옴, 1 = 조준): 4프레임에 올라가 17프레임까지 들고 있다가 마지막 7프레임에 내려옴
    static readonly float[] ArmRaisedTable =
    {
        0.00f, 0.26f, 0.66f, 0.92f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f,
        1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 0.97f, 0.89f, 0.74f, 0.54f, 0.32f, 0.12f, 0.00f,
    };
    // 발사로 머리가 뒤로 젖혀지는 각도 (도, 턱이 올라가는 쪽 +): 클립의 head_pitch 중 뒤로 젖힌 값. 8프레임에 쏘고 10~12프레임에 살짝 젖혀져 유지 뒤 돌아옴
    // (상체 반동을 줄이면서 머리도 같이 줄임: 전에는 11.5°까지 젖혀져 서 있을 때 어색하다는 지적이 있었음)
    static readonly float[] HeadLiftTable =
    {
        0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 2f, 3.5f, 4f,
        4f, 3.8f, 3.6f, 3.4f, 3.2f, 2.6f, 1.9f, 1.3f, 0.8f, 0.4f, 0.1f, 0f,
    };

    static float Frames(float[] table, float seconds)
    {
        float f = Mathf.Clamp(seconds * 60f, 0f, table.Length - 1f);
        int i = Mathf.Min((int)f, table.Length - 2);
        return Mathf.Lerp(table[i], table[i + 1], f - i);
    }

    static float ArmRaised(float seconds) => Frames(ArmRaisedTable, seconds);

    static float HeadLift(float seconds) => Frames(HeadLiftTable, seconds);

    /// <summary>
    /// 클립의 자세에서 총구는 (격발 때) 몸 기준으로 정해진 방향을 향하므로, 그 방향에서 조준한 곳으로 가도록
    /// 오른팔을 어깨를 축으로 돌림. 돌리는 범위는 팔이 혼자 돌 수 있는 만큼(ClampToArm)이고, 넘는 만큼은 허리가 맡음.
    /// 클립이 만든 반동은 그대로 남음 (돌림 위에 얹힘).
    /// </summary>
    void AimClip(float weight, Vector3 aim)
    {
        Vector3 reference = (ChestFrame * BarrelLocal).normalized;
        // 팔을 어깨 축으로 돌리면 총구 위치도 호를 그리며 움직이니, 돌린 뒤의 총구 위치에서 조준점을 보도록 몇 번 맞춤.
        // 조준점이 먼 보통의 경우(보스 등)는 이것으로 맞고, 1~2 m로 아주 가까우면 다 맞지 않음(알려진 한계)
        Vector3 pivot = _upperArm.position;
        Vector3 muzzleNow = _muzzle.position;
        Quaternion turn = Quaternion.identity;
        for (int i = 0; i < 3; i++)
        {
            Vector3 to = aim - (pivot + turn * (muzzleNow - pivot));
            if (to.sqrMagnitude < 0.01f) return;
            turn = Quaternion.FromToRotation(reference, ClampToArm(to.normalized, reference));
        }
        turn.ToAngleAxis(out float angle, out Vector3 axis);
        if (angle > 180f) angle -= 360f;
        _upperArm.rotation = Quaternion.AngleAxis(angle * weight, axis) * _upperArm.rotation;
    }

    /// <summary>
    /// 코드 자세를 적용함. weight 0이면 애니메이션 그대로, 1이면 격발 자세. kick은 반동(0~1).
    /// 모든 계산은 애니메이션이 만든 자세에서 시작해, 끝난 뒤 weight만큼만 섞어 남깁니다.
    /// </summary>
    public void Apply(float weight, float kick, Vector3 aim)
    {
        Transform[] bones = { _spine, _chest, _upperArm, _foreArm, _hand };
        var from = new Quaternion[bones.Length];
        for (int i = 0; i < bones.Length; i++) from[i] = bones[i] ? bones[i].localRotation : Quaternion.identity;

        Quaternion chest = ChestFrame;   // 허리를 비틀었으면 그 방향 기준 (팔꿈치 · 반동이 가슴을 따라가게)
        Vector3 right = chest * Vector3.right;
        Vector3 forward = chest * Vector3.forward;

        // 상체: 반동에 뒤로 조금 젖혀짐
        float lean = moveLean * kick;
        if (_spine) _spine.rotation = Quaternion.AngleAxis(-lean * 0.5f, right) * _spine.rotation;
        if (_chest) _chest.rotation = Quaternion.AngleAxis(-lean * 0.5f, right) * _chest.rotation;

        // 오른팔: 어깨에서 조준한 곳을 향해 뻗음(팔이 혼자 돌 수 있는 범위 안에서). 반동 때는 겨냥을 위로 올리고 팔을 조금 뒤로 당김
        if (_armLength <= 0f)
            _armLength = Vector3.Distance(_upperArm.position, _foreArm.position) + Vector3.Distance(_foreArm.position, _hand.position);
        Vector3 shoulder = _upperArm.position;
        float distance = Mathf.Max(1f, Vector3.Distance(shoulder, aim));
        Vector3 aimDir = ClampToArm((aim - shoulder).normalized, chest * BarrelLocal);
        Vector3 aimClamped = shoulder + aimDir * distance;
        Vector3 aimLifted = aimClamped + Vector3.up * (distance * Mathf.Tan(kickAngle * kick * Mathf.Deg2Rad));
        Vector3 dir = (aimLifted - shoulder).normalized;
        Vector3 handTarget = shoulder + dir * (_armLength * reachShare - kickBack * kick);
        Vector3 pole = right * elbowSide.x + Vector3.up * elbowSide.y + forward * elbowSide.z;
        TwoBone(_upperArm, _foreArm, _hand, handTarget, pole);

        // 손목: 총구가 겨눈 곳을 향하게 하고, 총의 윗면(Muzzle의 위)은 위로. 손이 돌면 총구 위치도 움직이니 몇 번 맞춤
        for (int i = 0; i < 3; i++)
        {
            Vector3 toAim = aimLifted - _muzzle.position;
            if (toAim.sqrMagnitude < 0.0001f) break;
            Quaternion want = Quaternion.LookRotation(toAim.normalized, Vector3.up);
            _hand.rotation = want * Quaternion.Inverse(_muzzle.rotation) * _hand.rotation;
        }

        // 애니메이션 자세와 weight만큼 섞음 (부모부터 차례로)
        var to = new Quaternion[bones.Length];
        for (int i = 0; i < bones.Length; i++) to[i] = bones[i] ? bones[i].localRotation : Quaternion.identity;
        for (int i = 0; i < bones.Length; i++)
            if (bones[i]) bones[i].localRotation = Quaternion.Slerp(from[i], to[i], weight);
    }

    // 뼈 두 개(어깨-팔꿈치-손)로 손이 target에 가게 함. pole은 팔꿈치가 향하는 쪽
    internal static void TwoBone(Transform upper, Transform lower, Transform end, Vector3 target, Vector3 pole)
    {
        Vector3 p0 = upper.position, p1 = lower.position, p2 = end.position;
        float a = Vector3.Distance(p0, p1), b = Vector3.Distance(p1, p2);
        Vector3 toTarget = target - p0;
        float d = Mathf.Clamp(toTarget.magnitude, Mathf.Abs(a - b) + 0.001f, a + b - 0.001f);
        Vector3 u = toTarget.normalized;
        float cosA = Mathf.Clamp((a * a + d * d - b * b) / (2f * a * d), -1f, 1f);
        Vector3 perp = pole - u * Vector3.Dot(pole, u);
        if (perp.sqrMagnitude < 1e-6f) perp = Vector3.Cross(u, Vector3.up);
        Vector3 elbow = p0 + u * (a * cosA) + perp.normalized * (a * Mathf.Sqrt(1f - cosA * cosA));

        upper.rotation = Quaternion.FromToRotation(p1 - p0, elbow - p0) * upper.rotation;
        lower.rotation = Quaternion.FromToRotation(end.position - lower.position, target - lower.position) * lower.rotation;
    }
}
