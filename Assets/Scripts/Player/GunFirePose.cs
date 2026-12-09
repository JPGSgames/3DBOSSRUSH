using UnityEngine;

/// <summary>
/// 격발 모션.
/// - 서 있을 때: Blender로 만든 클립 FireOne(한 손 격발, 0.4초)을 Animator의 FireBody 레이어(허리 위만)로 재생합니다.
///   클립은 정면 수평으로 쏘는 동작이라, 애니메이션이 끝난 뒤 오른팔을 조준한 곳 쪽으로 돌려 맞춥니다(반동은 클립 그대로).
/// - 걷거나 달리는 중: 다리는 기존 클립 그대로 두고, 코드로 만든 임시 자세(오른팔을 조준한 곳으로 뻗음)만 겹칩니다.
/// - 서 있는 정도(Stand)에 따라 둘이 섞입니다. 슬라이딩 · 점프 때는 Cancel로 빠르게 내려 클립으로 돌아갑니다.
/// - 머리: 쏘는 동안 조준한 곳을 봅니다(목과 머리를 돌림). 다리와 골반은 서 있어도 달려도 원래 자세 그대로(몸 방향은 안 돎).
/// - 허리 위(상체): 조준점이 정면에서 크게 벌어져 팔이 혼자 닿지 못하면(뒤쪽 등) 허리를 비틀어(최대 waistMax) 총구가 그쪽을 향하게 함.
///   총알은 총구에서 조준점 방향으로 나가므로 총구가 조준점을 향해야 어긋나지 않음.
/// FireTwo(양손 조준 뒤 격발)도 C.fbx에 들어 있지만, 우클릭 조준이 생길 때까지 쓰지 않습니다. (docs/CHARACTER_C.md)
/// 코드 자세의 수치는 임시 값입니다.
/// </summary>
[DefaultExecutionOrder(60)] // CCharacterAnim(50)이 자세를 다 고친 뒤, CCostumeSprings(100)가 의상을 움직이기 전
public class GunFirePose : MonoBehaviour
{
    [Header("코드 자세: 올리기 · 내리기 (초, 임시 값)")]
    public float raiseTime = 0.08f;
    public float lowerTime = 0.2f;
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

    [Header("머리 (임시 값)")]
    [Tooltip("조준하는 동안 머리가 조준한 곳을 보는 정도. 0이면 안 돌림")]
    [Range(0f, 1f)] public float headShare = 1f;
    [Tooltip("머리가 몸 정면에서 좌우로 돌 수 있는 최대 각도 (도)")]
    public float headYawLimit = 70f;
    [Tooltip("머리가 몸 정면에서 위아래로 돌 수 있는 최대 각도 (도)")]
    public float headPitchLimit = 35f;
    [Tooltip("머리를 돌릴 때 목이 맡는 비율 (나머지는 머리 뼈)")]
    [Range(0f, 1f)] public float neckShare = 0.4f;
    [Tooltip("움직이며 쏠 때 발사 순간 머리가 뒤로 젖혀지는 각도 (도). 서 있을 때는 클립(FireOne)의 머리 반동을 따름")]
    public float headKick = 6f;
    [Tooltip("조준하기 시작할 때 머리가 돌아가는 시간 (초). 팔보다 먼저 봄")]
    public float headRaiseTime = 0.1f;
    [Tooltip("조준이 끝나고 머리가 돌아오는 시간 (초)")]
    public float headLowerTime = 0.3f;

    [Header("허리 비틀기 (임시 값)")]
    [Tooltip("허리 위(상체)가 비틀릴 수 있는 최대 각도 (도). 골반 · 다리는 돌지 않음. 팔 보정(maxAimTurn)과 합치면 정면에서 ±180°(바로 뒤)까지 총구가 닿음")]
    public float waistMax = 90f;
    [Tooltip("팔이 허리를 비틀지 않고 혼자 닿는 각도 (도). 조준점이 총구 기준 방향에서 이보다 벌어진 만큼부터 허리를 비틂")]
    public float waistStart = 60f;
    [Tooltip("허리가 비틀어지는 시간 (초). 첫 발이 나가기 전(클립 준비 시간)에 총구가 닿을 만큼 빨라야 함")]
    public float waistRaiseTime = 0.07f;
    [Tooltip("조준이 끝나고 허리가 돌아오는 시간 (초)")]
    public float waistLowerTime = 0.25f;
    [Tooltip("허리가 비틀어지는 최대 속도 (도/초)")]
    public float waistMaxSpeed = 720f;

    [Header("클립 (Blender FireOne)")]
    public string bodyLayerName = "FireBody";
    public string clipState = "FireOne";
    [Tooltip("클립이 시작해 총이 나가는 프레임까지 (60fps 기준 8프레임). build_gunfire.py의 ONE_FIRE")]
    public float shotTime = 8f / 60f;
    [Tooltip("클립 길이 (24프레임)")]
    public float clipLength = 24f / 60f;
    [Tooltip("클립이 올라오고 내려갈 때 레이어가 섞이는 시간")]
    public float layerFade = 0.05f;
    [Tooltip("조준 보정으로 팔을 돌릴 수 있는 최대 각도 (도). 허리 비틂(waistMax)과 합쳐 바로 뒤까지 닿아야 함")]
    public float maxAimTurn = 100f;
    [Tooltip("클립이 총을 쏘는 순간, 총구가 몸 정면에서 얼마나 벗어나 있는지 (도: 오른쪽 +, 위 +). 처음 한 번은 이 값을 쓰고, 이후에는 쏠 때마다 직접 잰 값으로 고침. 리볼버 프리팹과 클립의 권총 모양이 달라서 생기는 차이")]
    public Vector2 clipBarrelOffset = new Vector2(17f, -1f);

    /// <summary>총구로 겨눌 곳 (월드). PlayerGun이 매 프레임 넣어 줌</summary>
    [HideInInspector] public Vector3 aimPoint;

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

    /// <summary>코드 자세의 팔이 다 올라가 쏠 수 있는지</summary>
    public bool Ready => _weight >= 0.95f;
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
    /// <summary>서 있을 때 클립을 시작해서 총이 나가기까지 걸리는 시간 (움직일 때는 0)</summary>
    public float ShotLead => _stand >= 0.5f && _animator != null && _bodyLayer >= 0 ? shotTime : 0f;

    SimplePlayerMover _mover;
    Animator _animator;
    Transform _muzzle;
    Transform _upperArm, _foreArm, _hand, _spine, _chest, _neck, _head;
    Vector3 _headFrontLocal;   // 머리 뼈 기준으로 머리가 보는 쪽 (처음 자세에서 몸 정면)
    float _headWeight;
    float _twist, _twistVelocity;   // 허리 위를 비튼 각도 (도, 오른쪽 +)
    int _twistSide;                 // 바로 뒤를 겨눌 때 어느 쪽으로 비틀던 중인지 (-1, 0, 1). 뒤를 지날 때 반대쪽으로 확 돌지 않게
    int _bodyLayer = -1;
    bool _aiming, _cancelled;
    float _weight, _kick, _stand = 1f;
    float _armLength;
    // 클립
    bool _clipActive, _shotDone;
    float _clipStart, _layerWeight;
    Vector3 _barrelLocal;      // 클립이 격발하는 순간 총구 방향 (몸 기준)
    bool _barrelKnown;

    public void Setup(SimplePlayerMover mover, Transform muzzle)
    {
        _mover = mover;
        _muzzle = muzzle;
        _animator = GetComponent<Animator>();
        if (_animator != null)
        {
            _bodyLayer = _animator.GetLayerIndex(bodyLayerName);
            if (_bodyLayer < 0) Debug.LogWarning("GunFirePose: Animator에 " + bodyLayerName + " 레이어가 없어 서 있을 때도 코드 자세를 씁니다. (Tools ▸ Gun ▸ Set Up Fire Clips)");
        }
        // 메시와 이름이 같은 뼈가 있어서 렌더러가 붙은 것은 건너뜀
        Transform Find(string name)
        {
            foreach (var t in GetComponentsInChildren<Transform>(true))
                if (t.name == name && t.GetComponent<Renderer>() == null) return t;
            return null;
        }
        _upperArm = Find("upper_arm.R");
        _foreArm = Find("fore_arm.R");
        _hand = Find("hand.R");
        _spine = Find("spine.001");   // 허리쪽
        _chest = Find("spine");       // 가슴쪽
        _neck = Find("neck");
        _head = Find("head");
        // 머리가 보는 쪽: 아직 애니메이션이 자세를 만들기 전(원래 모델 자세)에는 머리가 몸 정면을 봄. 뼈 축 방향을 몰라도 되게 이때 재 둠
        if (_head != null) _headFrontLocal = Quaternion.Inverse(_head.rotation) * mover.transform.forward;
        else Debug.LogWarning("GunFirePose: 머리 뼈(head)를 찾지 못해 머리는 돌리지 않습니다.");
        if (_upperArm == null || _foreArm == null || _hand == null || muzzle == null)
        {
            Debug.LogWarning("GunFirePose: 오른팔 뼈나 Muzzle을 찾지 못해 격발 모션을 쓰지 않습니다.");
            enabled = false;
        }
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
        if (_clipActive && t >= clipLength) _clipActive = false;
        if (!_clipActive)
        {
            if (!begin) return false;
            _clipActive = true;
            _shotDone = false;
            _clipStart = Time.time;
            _animator.Play(clipState, _bodyLayer, 0f);
            return false;
        }
        if (!_shotDone && t >= shotTime)
        {
            _shotDone = true;
            return true;
        }
        return false;
    }

    /// <summary>발사 순간: 코드 자세는 총구가 튀어 오르고 팔이 밀림 (클립이 도는 중에는 클립이 반동을 가짐)</summary>
    public void Kick() => _kick = 1f;

    /// <summary>슬라이딩 · 점프가 시작됨: 격발을 끊고 빠르게 내림</summary>
    public void Cancel()
    {
        _cancelled = true;
        _kick = 0f;
        _clipActive = false;
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (_mover == null) return;

        if (dt > 0f)
        {
            float target = _aiming && !_cancelled ? 1f : 0f;
            float time = _cancelled ? cancelTime : target > _weight ? raiseTime : lowerTime;
            _weight = Mathf.MoveTowards(_weight, target, dt / Mathf.Max(0.01f, time));
            _kick *= Mathf.Exp(-kickDecay * dt);
            float standTarget = _mover.Speed < moveSpeed && !_mover.Pushing ? 1f : 0f;
            _stand = Mathf.MoveTowards(_stand, standTarget, dt / 0.15f);
            float headTarget = _aiming && !_cancelled ? 1f : 0f;
            _headWeight = Mathf.MoveTowards(_headWeight, headTarget,
                dt / Mathf.Max(0.01f, headTarget > _headWeight ? headRaiseTime : headLowerTime));
            if (_clipActive && Time.time - _clipStart >= clipLength) _clipActive = false;
        }

        // 클립: 서 있는 정도만큼 FireBody 레이어를 섞음. 조준 보정은 팔이 올라가 있는 동안만
        float clipWeight = 0f;
        if (_animator != null && _bodyLayer >= 0)
        {
            if (dt > 0f)
                _layerWeight = Mathf.MoveTowards(_layerWeight, _clipActive ? 1f : 0f, dt / Mathf.Max(0.01f, layerFade));
            clipWeight = _layerWeight * _stand;
            _animator.SetLayerWeight(_bodyLayer, clipWeight);
        }
        bool clipPose = clipWeight > 0.001f && _clipActive;
        float since = clipPose ? Time.time - _clipStart : 0f;
        // 격발 직전(반동 전)의 총구 방향을 재 둠: 보정의 기준이 됨. 허리를 비틀기 전(애니메이션 그대로)에 재야 함
        if (clipPose && since >= shotTime - 0.03f && since < shotTime && _stand >= 0.99f && _layerWeight >= 0.99f)
        {
            _barrelLocal = _mover.transform.InverseTransformDirection(_muzzle.forward);
            _barrelKnown = true;
        }

        // 허리 위: 팔이 혼자 닿지 못하게 벌어진 만큼 비틀어, 아래 팔 보정 · 코드 자세가 그 위에서 총구를 맞춤
        UpdateWaist(dt);
        if (clipPose) AimClip(clipWeight * ArmRaised(since), aimPoint);

        // 코드 자세: 움직이는 만큼
        float procedural = Mathf.SmoothStep(0f, 1f, _weight) * (_bodyLayer >= 0 ? 1f - _stand : 1f);
        if (procedural > 0.001f) Apply(procedural, _kick, aimPoint);

        // 머리: 몸이 어떻게 움직이든(클립 · 코드 자세) 마지막에 조준한 곳을 보게 함. 발사하면 뒤로 젖혀짐(서 있으면 클립의 표, 움직이면 코드 반동)
        float clipLift = clipPose ? HeadLift(since) : 0f;
        float lift = Mathf.Lerp(headKick * _kick, clipLift, _stand * _layerWeight);
        AimHead(Mathf.SmoothStep(0f, 1f, _headWeight) * headShare, aimPoint, lift);
    }

    /// <summary>비튼 허리 위(가슴)가 향하는 방향. 비틀지 않았으면 몸 방향 그대로</summary>
    Quaternion ChestFrame => Quaternion.AngleAxis(_twist, _mover.transform.up) * _mover.transform.rotation;

    /// <summary>클립이 격발하는 순간 총구가 향하는 방향 (몸 기준)</summary>
    Vector3 BarrelLocal => _barrelKnown
        ? _barrelLocal
        : Quaternion.Euler(-clipBarrelOffset.y, clipBarrelOffset.x, 0f) * Vector3.forward;

    /// <summary>
    /// 허리 위를 비틂. 조준점이 총구가 평소 향하는 방향에서 waistStart보다 벌어진 만큼 비틀고(최대 waistMax), 나머지는 팔이 맡음.
    /// spine.001(허리)과 spine(가슴)이 반씩 나눠 돌고, 골반(hips)과 몸 방향은 건드리지 않음.
    /// </summary>
    void UpdateWaist(float dt)
    {
        bool on = _aiming && !_cancelled && _spine != null;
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
                int side = a >= 0f ? 1 : -1;
                // 바로 뒤 근처에서는 비틀던 쪽을 유지함 (뒤를 지날 때 허리가 반대쪽으로 한 바퀴 돌아가지 않게)
                if (Mathf.Abs(a) <= 150f || _twistSide == 0) _twistSide = side;
                else if (side != _twistSide) a += 360f * _twistSide;
                goal = Mathf.Sign(a) * Mathf.Clamp(Mathf.Abs(a) - waistStart, 0f, waistMax);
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
    /// 머리가 조준한 곳을 보게 함. 애니메이션이 만든 머리 방향에서 시작해 weight만큼만 조준 쪽으로 돌림(목이 일부, 머리 뼈가 나머지).
    /// 몸통과 다리는 건드리지 않음. 한계는 가슴(허리를 비틀었으면 비튼 쪽) 정면 기준 headYawLimit · headPitchLimit.
    /// lift(도)는 발사 반동으로 머리가 뒤로 젖혀지는(턱이 올라가는) 만큼
    /// </summary>
    void AimHead(float weight, Vector3 aim, float lift)
    {
        if (_head == null || weight <= 0.001f) return;
        Vector3 to = aim - _head.position;
        if (to.sqrMagnitude < 0.01f) return;

        Quaternion body = ChestFrame;
        Vector3 local = Quaternion.Inverse(body) * to.normalized;
        float yaw = Mathf.Clamp(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, -headYawLimit, headYawLimit);
        float pitch = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(local.y, -1f, 1f)) * Mathf.Rad2Deg, -headPitchLimit, headPitchLimit) + lift;
        Vector3 want = body * (Quaternion.Euler(-pitch, yaw, 0f) * Vector3.forward);

        Vector3 front = _head.rotation * _headFrontLocal;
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
    /// 오른팔을 어깨를 축으로 돌림. 클립이 만든 반동은 그대로 남음 (돌림 위에 얹힘).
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
            turn = Quaternion.FromToRotation(reference, to.normalized);
        }
        turn.ToAngleAxis(out float angle, out Vector3 axis);
        if (angle > 180f) angle -= 360f;
        angle = Mathf.Clamp(angle, -maxAimTurn, maxAimTurn);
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

        // 오른팔: 어깨에서 조준한 곳을 향해 뻗음. 반동 때는 겨냥을 위로 올리고 팔을 조금 뒤로 당김
        if (_armLength <= 0f)
            _armLength = Vector3.Distance(_upperArm.position, _foreArm.position) + Vector3.Distance(_foreArm.position, _hand.position);
        Vector3 shoulder = _upperArm.position;
        float distance = Mathf.Max(1f, Vector3.Distance(shoulder, aim));
        Vector3 aimLifted = aim + Vector3.up * (distance * Mathf.Tan(kickAngle * kick * Mathf.Deg2Rad));
        Vector3 dir = (aimLifted - shoulder).normalized;
        Vector3 handTarget = shoulder + dir * (_armLength * reachShare - kickBack * kick);
        Vector3 pole = right * elbowSide.x + Vector3.up * elbowSide.y + forward * elbowSide.z;
        TwoBone(_upperArm, _foreArm, _hand, handTarget, pole);

        // 손목: 총구가 겨눈 곳을 정확히 향하게 하고, 총의 윗면(Muzzle의 위)은 위로. 손이 돌면 총구 위치도 움직이니 몇 번 맞춤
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
    static void TwoBone(Transform upper, Transform lower, Transform end, Vector3 target, Vector3 pole)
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
