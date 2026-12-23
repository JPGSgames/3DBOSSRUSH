using UnityEngine;

/// <summary>
/// 캐릭터 C의 애니메이션. 이동 코드(SimplePlayerMover)가 움직이고, 여기서는 그에 맞는 동작을 고릅니다.
/// - Idle: 대기
/// - Step0/1 (StepShort~StepLong): 짧게 톡 누름(0.2초 이하). 앞발을 내딛고 뒷발이 따라붙는 작은 걸음.
///   누른 길이만큼 두 클립을 섞어 보폭을 이동 거리에 맞춤. 계속 누르면 출발 동작으로 이어짐
/// - Run (GunRunLean, C_run.fbx + GunSprint, C_sprint.fbx): 달리기. 실제 속도에 맞춰 재생. 전력질주 중에는 SprintBlend로
///   전력질주 클립에 섞음 (블렌드 트리라 두 클립의 발 위상이 늘 같음)
/// - RunStart: 제자리에서 출발. 시계가 아니라 출발 후 이동한 거리로 재생 위치를 정해 디딘 발이 미끄러지지 않음
/// - RunStop0..7: 달리다 멈추기. 달리기 주기의 어느 지점에서 뗐는지에 맞는 것을 골라, 지금 속도로 재생 위치를 정함
/// - StopSettle: 멈춘 뒤 대기 자세로 돌아오기. 시계대로
/// - TapStop0..7, TapSettle: 짧게 눌렀다 뗌. 정지 · 마무리 동작을 속도만큼만 대기 자세에 섞어 한 발 받치고 느긋하게 일어섬
/// - RunReverse0..3: 급반전의 미끄러짐. 달리기 주기의 지점에 맞는 것을 골라, 지금 속도로 재생 위치를 정함
/// - RunReverseGo: 돌아선 뒤 박차고 나가기. 이동한 거리로 재생 위치를 정함
/// - AirL0/R0/L1/R1: 점프의 공중 동작(JumpAir와 JumpAirL/R을 속도로 섞음). 수직 속도로 재생 위치를 정함
/// - Land: 제자리 착지(한 발을 앞에 딛고 받은 뒤 뒷발을 모음). 떨어진 속도로 깊이를 섞고 시계대로. 이동 키를 누르면 바로 끝남
/// - LandRunL/R: 달리며 착지해 한 걸음 디디고 달리기로. 이동한 거리로 재생 위치를 정함
/// - SlideStart, SlideHold: 회피 슬라이딩. 이동 코드의 슬라이딩 진행 비율로 재생
/// - SlideEnd, SlideEndRun: 일어서기. 이동 키를 놓았으면 대기로, 누르고 있으면 달리기로
/// 방향을 틀 때는 모델을 도는 안쪽으로 살짝 기울입니다.
/// 우클릭 조준(양손) 중에는 몸이 조준하는 쪽을 보고(SimplePlayerMover), 아래 클립을 씁니다(출발 · 정지 클립은 쓰지 않음).
/// - AimIn: 서 있다가 두 손 자세로 (0.2초), AimHold: 겨눈 채 서 있기
/// - AimWalkF/B/L/R: 앞 · 뒤 · 왼쪽 · 오른쪽 걸음. 이동한 거리로 재생 위치를 정함. 대각선은 가까운 클립을 고르고,
///   남는 각도만큼 AimWalkPose가 골반과 다리를 돌려 디딘 발이 가는 방향 그대로 지나가게 함
/// 계산은 원본 프로젝트(c-unity)의 PlayerAnimBridge에서 가져왔습니다. (docs/CHARACTER_C.md)
/// </summary>
[RequireComponent(typeof(Animator))]
[DefaultExecutionOrder(50)] // 이동 코드가 움직인 뒤, Animator가 계산하기 전
public class CCharacterAnim : MonoBehaviour
{
    [Tooltip("달리기 클립(GunRunLean)이 만들어진 속도 (m/s, 키 1.8 m 기준). 씬에도 저장돼 있어 값을 바꾸면 씬도 같이 바꿔야 함")]
    public float runClipSpeed = 7f;

    [Tooltip("전력질주 클립(GunSprint)이 만들어진 속도 (m/s, 키 1.8 m 기준)")]
    public float sprintClipSpeed = 9.5f;

    [Header("방향을 틀 때 기울이기")]
    [Tooltip("옆 방향 가속 1 m/s²당 기울기 (도)")]
    public float leanPerAccel = 0.4f;
    public float maxLean = 14f;

    // 짧게 톡 누른 것은 작은 걸음. 이 시간보다 오래 눌러야 출발 동작을 시작
    const float TapHold = 0.2f;                  // 초
    // 걸음에서 이어 달릴 때: 걸음이 앞에 디딘 발과 같은 발이 막 닿는 출발 클립의 시각으로 합류하고,
    // 그 발은 땅에 붙여 둠. 앞부분부터 이으면 두 발이 바닥에서 자리를 맞바꾸느라 휙 끌림
    const float JoinLeftAt = 0.39f, JoinRightAt = 0.19f;      // RunStart 안의 시각 (초)
    const float PinFor = 0.55f, PinRelease = 0.4f;            // 합류한 뒤 이만큼 갈 때까지 고정, 이만큼 더 가며 놓음 (m)
    // 걸음 클립이 만들어진 값: 두 클립은 이 길이만큼 눌렀을 때의 이동 거리에 발을 맞춤
    const float StepShortHeld = 0.1f, StepLongHeld = 0.2f, StepLength = 27f / 60f;
    // 달리기 쪽으로 넘어갈 때: 다리는 빨리 섞어 제대로 딛게 하고(길면 발이 떠서 주춤거림),
    // 골반 · 상체 · 팔은 천천히 따라가게 해서 몸이 확 숙여지지 않게 함
    const float ToRunFade = 0.16f;                       // 다리 (초)
    const float EaseSlow = 4f, EaseFast = 14f;           // 몸이 따라가는 빠르기: 처음 → 나중
    const float EaseRise = 0.55f, EaseEnd = 0.75f;       // 초
    static readonly string[] EaseBones =
    {
        "hips", "spine.001", "spine", "neck", "head",
        "shoulder.L", "upper_arm.L", "fore_arm.L", "shoulder.R", "upper_arm.R", "fore_arm.R"
    };
    // 옆 · 뒤로 톡 누를 때(락온)는 걸음 클립이 없어, 대기 자세로 가는 쪽으로 살짝 기우뚱함
    const float HopLeanPerSpeed = 3f, HopLeanMax = 5f;   // 속도 1 m/s당 기울기, 최대 (도)
    const float HopSpring = 190f, HopDamping = 15f;      // 기울기가 따라가는 용수철: 살짝 넘어갔다 돌아옴

    // 급반전 클립이 만들어진 값과 길이
    const float ClipReverseDecel = 30f, ClipLaunchAccel = 24f, ClipReversePause = 0.07f;
    const float ReverseLength = 14f / 60f, GoLength = 22f / 60f;
    const int Reverses = 4;
    const float ReverseEndPhase = 0.12f; // 박차기가 끝날 때의 달리기 주기 위치

    // 슬라이딩 클립의 길이: 앞부분(눕기)과 나머지(미끄러짐)
    const float SlideStartLength = 17f / 60f, SlideHoldLength = 19f / 60f;
    const float SlideRunPhase = 0.5f;    // SlideEndRun이 끝나는 달리기 주기 위치 (오른발 착지)

    // 점프 · 착지 클립의 길이와 고르는 기준
    const float AirLength = 72f / 60f, LandRunLength = 18f / 60f;
    const float AirFallFrom = 0.41f;     // 발판에서 걸어 떨어지면 공중 클립의 이 시각(내려오는 중)부터
    const float AirCatchUp = 3f;         // 짧게 뛴 점프는 클립을 이 배속까지 당겨 따라감
    const float AirReady = 0.45f;        // 이 시각부터는 달리는 착지(LandRun)의 첫 자세와 거의 같음
    const float AirStepReady = 0.55f;    // 제자리 점프(JumpAirStep)는 이 시각부터 착지(LandStep)의 첫 자세와 같음
    const float AirStandBelow = 1.5f, AirRunAbove = 5f;  // m/s: 아래면 제자리 점프, 위면 달리는 점프
    const float LandMin = 3f;            // m/s: 이보다 살살 닿으면 착지 동작 없음
    const float LandLight = 6f, LandHard = 12f;          // m/s: 가장 얕은 ~ 가장 깊은 착지
    const float LandShort = 0.4f, LandLong = 0.6f;       // 제자리 착지에서 뒷발을 모아 일어서는 시간 (초, 임시 값)
    const float LandRunAbove = 3f;       // m/s: 이보다 빠르게 이동 키를 누른 채 닿으면 달려 나감

    // 출발 · 정지 클립이 만들어진 값. 클립을 다시 만들지 않으면 바꾸지 않습니다.
    const float ClipTopSpeed = 7f, ClipAccelTime = 0.6f, ClipStopDecel = 14f;
    const float SprintLength = 28f / 60f;
    const float SprintFrom = 6f;          // 이 속도(m/s)부터 전력질주 클립
    // 달리기 ↔ 전력질주는 두 클립의 발이 모두 공중에 있는 구간(반 주기 안의 위상)에서만 섞음: 보폭이 달라
    // 발이 땅에 있을 때 섞으면 디딘 발이 미끄러짐. 위상이 SwapShare만큼 가는 동안 다 바뀜
    const float FlightFrom = 0.25f, FlightTo = 0.47f, SwapShare = 0.16f;
    const float SprintFade = 0.15f;       // 달리는 상태가 아닐 때(점프 · 정지 등) 섞은 것을 거두는 시간 (초)
    // 정지 · 급반전 클립은 ClipTopSpeed까지만 맞음. 이보다 빠르면 달리는 동작을 유지함
    const float FasterThanClips = ClipTopSpeed + 0.1f;
    const float RunLength = 30f / 60f, StartLength = 36f / 60f, StopLength = 40f / 60f, SettleLength = 20f / 60f;
    const int Stops = 8;

    // 짧게 눌렀다 뗐을 때: 정지 동작을 속도만큼만 옅게 섞어, 한 번 딛고 느긋하게 일어섬
    const float TapFrom = 0.48f;          // 정지 클립의 이 시각부터 (거의 다 선 지점: 받친 자세가 오래 멈춰 있지 않게)
    const float TapLight = 0.35f, TapDeep = 0.7f;  // 섞는 비율: 살짝 눌렀을 때 ~ 달리기에 가까울 때
    const float TapSettlePace = 0.65f;    // 일어서는 동작의 빠르기. 1보다 작으면 느긋하게

    // (RunStart 안의 시각, 그때의 달리기 주기 위치). 마지막 지점에서 Run으로 이어짐
    static readonly Vector2[] StartKeys =
        { new(0f, -0.05f), new(0.2f, 0.5f), new(0.4f, 1f), new(0.6f, 1.5f) };

    // 달리기 / 대기를 가르는 속도 (m/s). 두 값을 다르게 두어 경계에서 깜빡이지 않게 함
    const float RunAbove = 0.6f, IdleBelow = 0.4f;
    const float StartBelow = 2f;     // 이보다 느릴 때만 출발 동작을 시작 (m/s)
    const float StopShare = 0.7f;    // 최고 속도의 이 비율보다 빠를 때 떼면 정지 동작

    static readonly int RunSpeedId = Animator.StringToHash("RunSpeed");
    static readonly int SprintBlendId = Animator.StringToHash("SprintBlend");
    static readonly int StartTimeId = Animator.StringToHash("StartTime");
    static readonly int StopTimeId = Animator.StringToHash("StopTime");
    static readonly string[] StopStates =
        { "RunStop0", "RunStop1", "RunStop2", "RunStop3", "RunStop4", "RunStop5", "RunStop6", "RunStop7" };
    static readonly int TapWeightId = Animator.StringToHash("TapWeight");
    static readonly int TapTimeId = Animator.StringToHash("TapTime");
    static readonly int ReverseTimeId = Animator.StringToHash("ReverseTime");
    static readonly int GoTimeId = Animator.StringToHash("GoTime");
    static readonly string[] ReverseStates = { "RunReverse0", "RunReverse1", "RunReverse2", "RunReverse3" };
    static readonly int AirBlendId = Animator.StringToHash("AirBlend");
    static readonly int[] AirTimeIds = { Animator.StringToHash("AirTime0"), Animator.StringToHash("AirTime1") };
    static readonly int[] StepSizeIds = { Animator.StringToHash("StepSize0"), Animator.StringToHash("StepSize1") };
    static readonly int[] StepTimeIds = { Animator.StringToHash("StepTime0"), Animator.StringToHash("StepTime1") };
    static readonly int LandDepthId = Animator.StringToHash("LandDepth");
    static readonly int LandTimeId = Animator.StringToHash("LandTime");
    static readonly int SlideTimeId = Animator.StringToHash("SlideTime");

    // 조준 걸음 (build_aim2.py의 GAME_SPEED · N · IN_N과 같음. 클립을 다시 만들지 않으면 바꾸지 않음)
    static readonly int AimPhaseId = Animator.StringToHash("AimPhase");
    const float AimCycle = 1.74f * 40f / 60f;     // 한 주기(두 걸음)에 가는 거리 (m)
    const float AimInLength = 12f / 60f;
    const float AimWalkAbove = 0.25f, AimStandBelow = 0.12f;   // m/s: 걷기 시작 · 서기
    const float AimStartPhase = 0.75f;            // 서 있다가 걷기 시작하는 지점: 두 발이 스쳐 지나는 때
    const float AimCatchUp = 2.2f;                // 달리다 들어올 때 걸음이 종종거리지 않게 (m/s)
    static readonly string[] AimWalks = { "AimWalkF", "AimWalkR", "AimWalkB", "AimWalkL" };
    static readonly float[] AimYaw = { 0f, 90f, 180f, -90f };   // 위 클립들이 가는 방향 (도, 오른쪽 +)
    const float AimSideFrom = 60f, AimBackFrom = 115f;          // 옆 · 뒤 클립으로 바뀌는 각도
    const float AimSectorHold = 8f;               // 경계에서 왔다 갔다 하지 않게 지금 클립을 더 붙드는 각도

    Animator _animator;
    CCostumeSprings _springs;
    AimWalkPose _aimWalk;
    CPoseInertia _inertia;
    float _aimPhase, _aimInTime, _aimWarp;
    int _aimDir;                  // 지금 걸음 클립 (AimWalks의 번호)
    CharacterController _body;
    SimplePlayerMover _mover;

    string _shown = "Idle";
    float _sprint;                // 전력질주 클립을 섞는 정도 (0~1)
    float _startDist;             // 출발 후 이동한 거리 (m)
    float _stepTime, _stepSize;   // 작은 걸음: 클립 안의 시각, 보폭 (0 짧게 ~ 1 길게)
    int _stepSlot;                // 걸음 중에 또 톡 누르면 섞을 수 있게 상태를 두 벌 번갈아 씀
    float _stopTime, _stopPhase;  // 정지 클립 안의 시각, 그 클립이 갈라져 나온 달리기 주기 위치
    float _settleTime;
    float _tapTime;
    float _reverseTime, _goDist, _goClock;  // 급반전: 미끄러짐 클립 안의 시각, 돌아선 뒤 이동한 거리와 시간
    string _airSide = "R", _landSide = "L";  // 뛰어오른 발, 착지하는 발
    int _airSlot;                 // 공중에서 다시 뛸 때 섞을 수 있게 상태를 두 벌 번갈아 씀
    float _airTime, _fallSpeed;
    float _landTime, _landDist, _landDepth;

    // 날아감 · 일어나기 · 사망 · 움찔 (KnockdownClipSetup이 컨트롤러에 넣음)
    static readonly int DownTimeId = Animator.StringToHash("DownTime");
    /// <summary>보스가 나올 때 흔들리는 땅에 떠밀려 비틀거리는 클립(C_quake.fbx)의 길이 (초)</summary>
    public const float QuakeLength = 4.7f;
    const float QuakeCapeAt = 1.6f;   // 크게 주저앉기 시작해 망토 · 치마가 바닥에 닿을 수 있는 때
    const float FlinchLength = 0.4f;
    const float SlideFollow = 0.16f, RiseFollow = 0.14f, ReverseFollow = 0.1f; // 초 (임시 값)
    const float FlinchHalfLife = 0.02f;           // 맞는 순간은 둔해지지 않게 짧게 이음 (임시 값)
    PlayerVitals _vitals;         // 맞아 쓰러진 상태
    int _flinchLayer = -1;
    int _flinches;                // 지금까지 보여준 움찔
    float _flinchFor = -1f;
    Transform _visual;            // 모델의 부모. 기울기와 급반전의 남는 각도를 여기에 줌
    Quaternion _visualRest;
    Vector3 _lastVelocity;
    float _lean, _yawOffset;
    Vector2 _hop, _hopVelocity;   // 톡 누름의 기우뚱
    float _held;                  // 이동 키를 계속 누른 시간 (초)

    // 발 바닥 보정: 허벅지, 정강이, 발, 발가락 (왼 · 오른), 대기 자세에서 바닥으로부터의 높이
    Transform[][] _legs;
    float[][] _soles;
    float _footHold;
    // 합류할 때 땅에 붙여 두는 발: 어느 다리 (-1이면 없음), 자리와 각도, 합류한 지점
    int _pin = -1;
    Vector3 _pinAt;
    Quaternion _pinTurn;
    float _pinFrom;
    // 지난 프레임에 화면에 보인 발의 자리와 각도 (이번 프레임의 몸 이동이 섞이기 전)
    readonly Vector3[] _footAt = new Vector3[2];
    readonly Quaternion[] _footTurn = new Quaternion[2];

    // 몸을 천천히 따라가게 하기: 뼈, 지금까지 따라간 각도와 골반 위치, 시작한 뒤의 시간 (끝나면 -1)
    Transform[] _easeBones;
    Quaternion[] _eased;
    Vector3 _easedHips;
    float _easeAge = -1f;

    /// <summary>지금 보여주는 동작 이름</summary>
    public string Shown => _shown;
    /// <summary>전력질주 클립을 섞는 정도 (0~1). CGunArmSteady가 읽음</summary>
    public float SprintBlend => _sprint;
    /// <summary>발(0 왼쪽, 1 오른쪽)이 서 있을 때보다 얼마나 떠 있는지 (m). 발목과 발가락 중 낮은 쪽. CFootSounds가 읽음</summary>
    public float FootLift(int side)
    {
        if (_legs == null || _soles == null) return 0f;
        float floor = _visual.position.y;
        return Mathf.Min(_legs[side][2].position.y - floor - _soles[side][0], _legs[side][3].position.y - floor - _soles[side][1]);
    }

    float RunCycle => runClipSpeed * RunLength;   // 달리기 한 주기에 이동하는 거리 (m)
    float StopAbove => StopShare * _mover.moveSpeed;

    void Start()
    {
        _animator = GetComponent<Animator>();
        if (!TryGetComponent(out _springs)) _springs = gameObject.AddComponent<CCostumeSprings>(); // 모자 · 망토 · 치마 · 머리카락
        if (!TryGetComponent<CGunArmSteady>(out _)) gameObject.AddComponent<CGunArmSteady>(); // 총 든 오른팔이 덜렁거리지 않게
        if (!TryGetComponent<CArmSkirtClear>(out _)) gameObject.AddComponent<CArmSkirtClear>(); // 손이 치마에 파묻히지 않게
        if (!TryGetComponent(out _aimWalk)) _aimWalk = gameObject.AddComponent<AimWalkPose>(); // 우클릭 조준 걸음
        if (!TryGetComponent(out _inertia)) _inertia = gameObject.AddComponent<CPoseInertia>(); // 동작이 바뀌는 곳의 튐을 없앰
        if (!TryGetComponent<CFootSounds>(out _)) gameObject.AddComponent<CFootSounds>(); // 발소리
        _body = GetComponentInParent<CharacterController>();
        _mover = GetComponentInParent<SimplePlayerMover>();
        if (_mover) _vitals = PlayerVitals.Of(_mover);
        _visual = transform.parent;
        if (_visual) _visualRest = _visual.localRotation;
        _flinchLayer = _animator.GetLayerIndex("Flinch");
        var bones = new System.Collections.Generic.Dictionary<string, Transform>();
        foreach (var t in GetComponentsInChildren<Transform>()) bones[t.name] = t;
        string[] sides = { ".L", ".R" };
        _legs = new Transform[2][];
        for (int i = 0; i < 2; i++)
        {
            if (!bones.TryGetValue("tight" + sides[i], out var thigh) || !bones.TryGetValue("leg" + sides[i], out var shin)
                || !bones.TryGetValue("foot" + sides[i], out var foot) || !bones.TryGetValue("toe" + sides[i], out var toe))
            {
                _legs = null;
                break;
            }
            _legs[i] = new[] { thigh, shin, foot, toe };
        }
        if (_legs != null && System.Array.TrueForAll(EaseBones, bones.ContainsKey))
        {
            _easeBones = System.Array.ConvertAll(EaseBones, n => bones[n]);
            _eased = new Quaternion[_easeBones.Length];
        }
    }

    // 모델의 기울기와 방향
    void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (_mover == null || _visual == null || dt <= 0f) return;

        Vector3 velocity = _body.velocity;
        velocity.y = 0f;
        float side = Vector3.Dot((velocity - _lastVelocity) / dt, _mover.transform.right);
        _lastVelocity = velocity;
        bool dodge = _mover.Dodging || _mover.Rising;
        float target = _mover.Strafing || _mover.Airborne || dodge || _mover.Down
            ? 0f : Mathf.Clamp(-side * leanPerAccel, -maxLean, maxLean);
        if (_springs) _springs.sliding = dodge || _mover.Down || (Quaking && BossEntrance.Clock > QuakeCapeAt); // 망토 · 치마가 바닥을 뚫지 않게, 속옷은 치마색으로
        _lean = Mathf.Lerp(_lean, target, 1f - Mathf.Exp(-10f * dt));

        // 급반전 클립은 180도를 돕니다. 나갈 방향이 180도가 아니면, 모자라는 각도를 미끄러지는 동안 마저 돌립니다
        if (_mover.Sliding)
        {
            float to = Mathf.Atan2(_mover.ReverseTo.x, _mover.ReverseTo.z) * Mathf.Rad2Deg;
            float rest = Mathf.DeltaAngle(_mover.transform.eulerAngles.y + 180f, to);
            _yawOffset = rest * Mathf.SmoothStep(0f, 1f, _reverseTime / (ReverseLength - 2f / 60f));
        }
        else if (_mover.JustTurned) _yawOffset = 0f; // 몸이 새 방향으로 돌아섬
        else _yawOffset = Mathf.Lerp(_yawOffset, 0f, 1f - Mathf.Exp(-12f * dt));

        // 대기 자세로 옮겨 가는 동안(톡 누름)의 기우뚱
        Vector2 want = Vector2.zero; // x: 앞으로, y: 옆으로
        if (_shown == "Idle" && !_mover.Airborne && !_mover.Aiming)
        {
            Vector3 local = _mover.transform.InverseTransformDirection(velocity);
            want = Vector2.ClampMagnitude(new Vector2(local.z, -local.x) * HopLeanPerSpeed, HopLeanMax);
        }
        float step = Mathf.Min(dt, 1f / 30f);
        _hopVelocity += ((want - _hop) * HopSpring - _hopVelocity * HopDamping) * step;
        _hop += _hopVelocity * step;

        _visual.localRotation = Quaternion.Euler(_hop.x, _yawOffset, _lean + _hop.y) * _visualRest;
        EaseBody(dt);
        KeepFeetUp(dt);
        HoldPinned();
        if (_legs != null)
            for (int i = 0; i < 2; i++)
            {
                _footAt[i] = _legs[i][2].position;
                _footTurn[i] = _legs[i][2].rotation;
            }
    }

    // 걸음이 디딘 발을 그 자리에 두고, 출발 클립이 그 발을 드는 즈음부터 놓아 줌
    void HoldPinned()
    {
        if (_pin < 0) return;
        float gone = _startDist - _pinFrom;
        if (_shown != "RunStart" || _mover.Airborne || gone >= PinFor + PinRelease)
        {
            _pin = -1;
            return;
        }
        float hold = 1f - Mathf.SmoothStep(0f, 1f, (gone - PinFor) / PinRelease);
        var leg = _legs[_pin];
        Reach(leg[0], leg[1], leg[2], Vector3.Lerp(leg[2].position, _pinAt, hold),
              Quaternion.Slerp(leg[2].rotation, _pinTurn, hold));
    }

    // 지금 보이는 자세에서 시작해, 몸은 새 동작을 천천히 따라감
    void StartEase()
    {
        if (_easeBones == null) return;
        for (int i = 0; i < _easeBones.Length; i++) _eased[i] = _easeBones[i].localRotation;
        _easedHips = _easeBones[0].localPosition; // 첫 뼈가 골반
        _easeAge = 0f;
    }

    // 골반과 상체를 늦추고, 발은 동작이 둔 자리에 그대로 둠 (무릎이 맞춰 감)
    void EaseBody(float dt)
    {
        if (_easeAge < 0f) return;
        _easeAge += dt;
        if (_easeAge >= EaseEnd || _mover.Airborne || _mover.Sliding || _mover.Dodging || _mover.AimStance)
        {
            _easeAge = -1f;
            return;
        }
        Transform footL = _legs[0][2], footR = _legs[1][2];
        Vector3 atL = footL.position, atR = footR.position;
        Quaternion turnL = footL.rotation, turnR = footR.rotation;
        float follow = 1f - Mathf.Exp(-Mathf.Lerp(EaseSlow, EaseFast, _easeAge / EaseRise) * dt);
        // 끝날 때까지 남은 늦음을 다 없앰 (안 그러면 끝나는 프레임에 팔이 튐. 팔이 빠른 전력질주에서 크게 보였음)
        follow = Mathf.Lerp(follow, 1f, Mathf.InverseLerp(EaseRise, EaseEnd, _easeAge));
        _easedHips = Vector3.Lerp(_easedHips, _easeBones[0].localPosition, follow);
        _easeBones[0].localPosition = _easedHips;
        for (int i = 0; i < _easeBones.Length; i++)
        {
            _eased[i] = Quaternion.Slerp(_eased[i], _easeBones[i].localRotation, follow);
            _easeBones[i].localRotation = _eased[i];
        }
        Reach(_legs[0][0], _legs[0][1], footL, atL, turnL);
        Reach(_legs[1][0], _legs[1][1], footR, atR, turnR);
    }

    // 짧게 누른 동작은 걸음 자세와 받치는 자세를 섞는 동안 발이 바닥 아래로 지나감:
    // 그 구간에서만, 대기 자세의 발 높이보다 내려간 발은 무릎을 접어 바닥 위에 둠
    void KeepFeetUp(float dt)
    {
        if (_legs == null) return;
        float floor = _visual.position.y;
        if (_soles == null) // 첫 프레임은 대기 자세
        {
            _soles = new float[2][];
            for (int i = 0; i < 2; i++)
                _soles[i] = new[] { _legs[i][2].position.y - floor, _legs[i][3].position.y - floor };
            return;
        }
        bool tapping = (_shown.StartsWith("Tap") || _shown == "Step0" || _shown == "Step1") && !_mover.Airborne;
        _footHold = tapping ? 1f : IsDodge(_shown) ? 0f : Mathf.MoveTowards(_footHold, 0f, dt / 0.2f);
        if (_footHold <= 0f || _mover.Airborne) return;
        for (int i = 0; i < 2; i++)
        {
            var leg = _legs[i];
            float need = Mathf.Max(_soles[i][0] - (leg[2].position.y - floor), _soles[i][1] - (leg[3].position.y - floor));
            if (need > 0.005f) Lift(leg[0], leg[1], leg[2], need * Mathf.Min(_footHold, 1f));
        }
    }

    // 발목을 height만큼 올림. 발의 각도는 그대로
    void Lift(Transform thigh, Transform shin, Transform foot, float height) =>
        Reach(thigh, shin, foot, foot.position + Vector3.up * height, foot.rotation);

    // 발목이 target에 가도록 무릎과 허벅지를 돌리고, 발은 turn 각도로 둠
    void Reach(Transform thigh, Transform shin, Transform foot, Vector3 target, Quaternion turn)
    {
        float a = Vector3.Distance(thigh.position, shin.position), b = Vector3.Distance(shin.position, foot.position);
        float d = Mathf.Clamp(Vector3.Distance(thigh.position, target), Mathf.Abs(a - b) + 0.001f, a + b - 0.001f);
        Vector3 up = thigh.position - shin.position, down = foot.position - shin.position;
        Vector3 axis = Vector3.Cross(up, down);
        if (axis.sqrMagnitude < 1e-8f) axis = _mover.transform.right;
        float knee = Mathf.Acos(Mathf.Clamp((a * a + b * b - d * d) / (2f * a * b), -1f, 1f)) * Mathf.Rad2Deg;
        shin.rotation = Quaternion.AngleAxis(knee - Vector3.Angle(up, down), axis) * shin.rotation;
        thigh.rotation = Quaternion.FromToRotation(foot.position - thigh.position, target - thigh.position) * thigh.rotation;
        foot.rotation = turn;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (_mover == null || dt <= 0f) return; // 일시정지

        Vector3 velocity = _body.velocity;
        velocity.y = 0f;
        float speed = velocity.magnitude;
        float travel = Mathf.Lerp(RunCycle, sprintClipSpeed * SprintLength, _sprint), was = _sprint;
        if (_shown == "Run" && speed >= SprintFrom)
        {
            float step = Mathf.Repeat(RunPhase(), 0.5f);
            float target = _mover.Sprinting ? 1f : 0f;
            // 이번 공중 구간 안에 다 바꿀 수 있을 때만 (반만 섞인 채 발이 닿지 않게)
            if (step >= FlightFrom && step + Mathf.Abs(target - _sprint) * SwapShare <= FlightTo)
                _sprint = Mathf.MoveTowards(_sprint, target, speed * dt / (travel * SwapShare));
        }
        else _sprint = Mathf.MoveTowards(_sprint, 0f, dt / SprintFade);
        if (_inertia && _sprint != was) _inertia.Kick(_inertia.halfLife, dt); // 섞는 시간이 4프레임쯤이라 그대로 두면 급함
        _animator.SetFloat(SprintBlendId, _sprint);
        if (_springs) _springs.sprint = _sprint;
        // 블렌드 트리의 한 주기 길이와 가는 거리가 섞는 정도를 따라 바뀌므로, 배속 = 속도 × 길이 ÷ 거리
        float cycle = Mathf.Lerp(RunLength, SprintLength, _sprint);
        travel = Mathf.Lerp(RunCycle, sprintClipSpeed * SprintLength, _sprint);
        // 너무 느리게 재생하면 슬로 모션처럼 보여서 하한을 둠
        _animator.SetFloat(RunSpeedId, Mathf.Clamp(speed * cycle / travel, 0.5f, 2f));

        bool pushing = _mover.Pushing;
        _held = pushing ? _held + dt : 0f;
        Flinching(dt);
        if (Quaking)
        {
            _animator.SetFloat(DownTimeId, BossEntrance.Clock / QuakeLength);
            Cross("Quake", 0.1f);
            return;
        }
        if (_shown == "Quake") Cross("Idle", 0.2f);
        if (_mover.Down)
        {
            Downed();
            return;
        }
        if (IsDown(_shown)) // 다 일어섬 (클립 끝이 대기의 첫 자세) · 다시 도전
        {
            bool revived = _shown == "Death" || _shown == "DownDie";
            Cut("Idle", 0f);
            if (revived && _inertia) _inertia.Reset(); // 누운 자세에서 이어지지 않게
        }
        // 앞으로 가는 중인지. 방향 전환 중에는 몸이 아직 돌고 있으므로, 옆걸음일 때만 따짐
        bool forward = !_mover.Strafing || Vector3.Dot(velocity, _mover.transform.forward) > 0.7f * speed;
        bool blocked = pushing && speed < IdleBelow && _mover.Speed >= StartBelow; // 벽에 막혀 제자리
        bool fromStand = pushing && forward && speed > 0.01f && _mover.Speed < StartBelow;
        // 서 있거나 서는 중에 새로 누름: TapHold만큼 누른 뒤에 출발 동작에 중간부터 합류
        bool tap = pushing && _held <= TapHold + 0.001f && _mover.Speed < StopAbove;
        bool join = pushing && !tap && forward && speed > 0.01f && _mover.Speed < StopAbove;

        if (_mover.Airborne) Flying(speed, dt);
        else if (IsAir(_shown)) Touchdown(speed, pushing, forward, dt);
        else if (_mover.Dodging) SlidingDown();
        else if (_mover.Rising) Standing(pushing);
        else if (IsDodge(_shown)) Stood(pushing);
        else if (_mover.Sliding && speed > FasterThanClips && !IsSlide(_shown))
        {
            _reverseTime = 0f; // 급반전 클립이 시작하는 속도까지는 달리는 동작
            Cross("Run", 0.1f, Mathf.Repeat(PhaseNow(), 1f) * RunLength);
        }
        else if (_mover.Sliding) Reversing(speed, dt);
        else if (IsSlide(_shown))
        {
            if (_mover.JustTurned) Turned(speed, dt);
            else Cross(pushing ? "Run" : "Idle", 0.15f); // 공격 등으로 급반전이 끊김
        }
        else if (_mover.AimStance) Aim(velocity, speed, dt);
        else if (IsAim(_shown)) LeaveAim(speed, pushing);
        else if (_shown == "RunReverseGo") Bursting(speed, pushing, forward, dt);
        else if (_shown == "Land") Landing(speed, pushing, dt);
        else if (_shown.StartsWith("LandRun")) LandingRun(speed, pushing, forward, dt);
        else if (_shown == "Step0" || _shown == "Step1") Stepping(speed, pushing, tap, join, dt);
        // 서 있거나 일어서는 중에 새로 누름: 작은 걸음을 바로 시작
        else if (tap && forward && speed > 0.01f && (_shown == "Idle" || _shown == "StopSettle" || _shown == "TapSettle"))
            StartStep(dt);
        else if (_shown == "RunStart") Starting(speed, pushing, forward, blocked, dt);
        else if (_shown.StartsWith("RunStop")) Stopping(speed, pushing, tap, forward, dt);
        else if (_shown == "StopSettle") Settling(speed, pushing && !tap, join, dt);
        else if (_shown.StartsWith("TapStop")) Tapping(speed, pushing && !tap, join, dt);
        else if (_shown == "TapSettle") TapSettling(speed, pushing && !tap, join, dt);
        else if (_shown == "Run")
        {
            if (!pushing && forward && speed >= StopAbove) Brake(RunPhase(), speed, dt);
            else if (speed <= IdleBelow)
            {
                if (fromStand) Push(speed, dt, 0.08f);
                else Cross("Idle", 0.25f);
            }
        }
        else if (!tap) // Idle. 톡 누르는 동안은 자세를 그대로 둠
        {
            if (join) Push(speed, dt, ToRunFade);
            else if (speed > RunAbove && (pushing || speed >= StopAbove)) Cross("Run", 0.17f);
        }
        if (!_mover.AimStance) _aimWarp = Mathf.MoveTowardsAngle(_aimWarp, 0f, 600f * dt);
        _aimWalk.warp = _aimWarp;
        _aimWalk.aiming = IsAim(_shown);
    }

    // ---------------- 맞음 · 쓰러짐 ----------------

    static bool IsDown(string state) => state == "KnockAway" || state == "GetUp" || state == "Death" || state == "DownDie";

    // 조작이 없는 동안: 맞은 뒤의 시간으로 클립의 재생 위치를 정함 (이동 코드의 거리와 맞음)
    /// <summary>보스 등장 연출에서 땅이 흔들려 중심을 못 잡는 동안</summary>
    static bool Quaking => BossEntrance.Clock >= 0f && BossEntrance.Clock < QuakeLength;

    void Downed()
    {
        float clock = _vitals.KnockClock;
        string state;
        float at;
        if (clock >= 0f && clock < PlayerVitals.KnockTime) (state, at) = ("KnockAway", clock / PlayerVitals.KnockTime);
        else if (clock >= 0f && _vitals.IsDead) (state, at) = ("DownDie", (clock - PlayerVitals.KnockTime) / PlayerVitals.DownDieTime);
        else if (clock >= 0f) (state, at) = ("GetUp", (clock - PlayerVitals.KnockTime) / PlayerVitals.GetUpTime);
        else (state, at) = ("Death", _vitals.DownClock / PlayerVitals.DieTime);

        _animator.SetFloat(DownTimeId, Mathf.Clamp01(at));
        // 이어지는 클립끼리는 자세가 같아 바로, 서 있는 동작에서 들어갈 때는 아주 짧게 섞음
        if (state != _shown)
        {
            if (IsDown(_shown)) Cut(state, 0f);
            else Cross(state, 0.05f);
        }
        _pin = -1;
        _easeAge = -1f;
        _footHold = 0f;
        _aimWarp = 0f;
        _aimWalk.warp = 0f;
        _aimWalk.aiming = false;
    }

    // 작은 공격: 하던 동작은 그대로 두고 허리 위에 움찔을 겹침
    void Flinching(float dt)
    {
        if (!_vitals || _flinchLayer < 0) return;
        if (_vitals.Flinches != _flinches)
        {
            _flinches = _vitals.Flinches;
            _flinchFor = 0f;
            _animator.Play("Flinch", _flinchLayer, 0f);
            if (_inertia) _inertia.Kick(FlinchHalfLife);
        }
        if (_flinchFor >= 0f)
        {
            _flinchFor += dt;
            if (_flinchFor >= FlinchLength || _mover.Down) { _flinchFor = -1f; if (_inertia) _inertia.Kick(); }
        }
        _animator.SetLayerWeight(_flinchLayer, _flinchFor >= 0f ? 1f : 0f);
    }

    // ---------------- 우클릭 조준 ----------------

    static bool IsAim(string state) => state.StartsWith("Aim");

    void Aim(Vector3 velocity, float speed, float dt)
    {
        bool stepping = _shown.StartsWith("AimWalk");
        if (speed <= (stepping ? AimStandBelow : AimWalkAbove))
        {
            _aimWarp = Mathf.MoveTowardsAngle(_aimWarp, 0f, 300f * dt);
            if (_shown == "AimIn")
            {
                _aimInTime += dt;
                if (_aimInTime >= AimInLength) Cross("AimHold", 0.05f);
            }
            else if (_shown == "Idle")
            {
                _aimInTime = 0f;
                Cross("AimIn", 0.06f);
            }
            else Cross("AimHold", 0.18f);
            return;
        }

        Vector3 local = _mover.transform.InverseTransformDirection(velocity);
        float heading = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;   // 몸 기준 (0 앞, 오른쪽 +)
        if (!stepping)
        {
            _aimDir = AimDirection(heading);
            // 달리던 중이면 발 순서를 이어받음
            bool running = _shown == "Run" || _shown == "RunStart" || _shown.StartsWith("RunStop") || _shown.StartsWith("LandRun");
            _aimPhase = running ? Mathf.Repeat(PhaseNow(), 1f) : AimStartPhase;
            _animator.SetFloat(AimPhaseId, _aimPhase);
            Cross(AimWalks[_aimDir], _shown == "AimHold" || _shown == "AimIn" ? 0.14f : 0.2f);
        }
        else if (!InSector(_aimDir, heading, AimSectorHold))
        {
            _aimDir = AimDirection(heading);
            Cross(AimWalks[_aimDir], 0.18f);
        }
        _aimPhase = Mathf.Repeat(_aimPhase + Mathf.Min(speed, AimCatchUp) * dt / AimCycle, 1f);
        _animator.SetFloat(AimPhaseId, _aimPhase);
        _aimWarp = Mathf.MoveTowardsAngle(_aimWarp, Mathf.DeltaAngle(AimYaw[_aimDir], heading), 600f * dt);
    }

    static bool InSector(int dir, float heading, float margin)
    {
        float off = Mathf.Abs(heading);
        switch (dir)
        {
            case 0: return off <= AimSideFrom + margin;
            case 1: return heading > AimSideFrom - margin && heading < AimBackFrom + margin;
            case 2: return off >= AimBackFrom - margin;
            default: return heading < -AimSideFrom + margin && heading > -AimBackFrom - margin;
        }
    }

    static int AimDirection(float heading)
    {
        for (int i = 0; i < 3; i++)
            if (InSector(i, heading, 0f)) return i;
        return 3;
    }

    // 조준을 풀었음: 계속 가면 걷던 발 순서 그대로 달리기로, 아니면 대기로
    void LeaveAim(float speed, bool pushing)
    {
        if (pushing && speed > RunAbove) Cross("Run", 0.2f, _shown.StartsWith("AimWalk") ? _aimPhase * RunLength : 0f);
        else Cross("Idle", pushing ? 0.15f : 0.28f);
    }

    // ---------------- 출발 ----------------

    // 가속 곡선 v = top (1 - (1 - t/T)^2) 을 따라 t초에 이동한 거리
    static float StartDist(float time)
    {
        float s = Mathf.Clamp01(time / ClipAccelTime);
        return ClipTopSpeed * ClipAccelTime * (s * s - s * s * s / 3f);
    }

    // 위의 역함수: dist만큼 이동했을 때의 클립 시각
    static float StartTime(float dist)
    {
        float d = Mathf.Clamp(dist / (ClipTopSpeed * ClipAccelTime), 0f, 2f / 3f);
        float u = 2f * Mathf.Cos(Mathf.Acos(Mathf.Clamp(1.5f * d - 1f, -1f, 1f)) / 3f - 2f * Mathf.PI / 3f);
        return ClipAccelTime * Mathf.Clamp01(1f - u);
    }

    // 출발 클립의 time초 지점이 달리기 주기의 어디에 해당하는지 (StartKeys를 부드럽게 이음)
    float StartPhase(float time)
    {
        var k = StartKeys;
        int n = k.Length, i = 0;
        time = Mathf.Clamp(time, k[0].x, k[n - 1].x);
        while (i < n - 2 && time > k[i + 1].x) i++;
        float Slope(int j) => j == 0 ? (k[1].y - k[0].y) / (k[1].x - k[0].x)
            : j == n - 1 ? ClipTopSpeed / RunCycle
            : (k[j + 1].y - k[j - 1].y) / (k[j + 1].x - k[j - 1].x);
        float h = k[i + 1].x - k[i].x, s = (time - k[i].x) / h, s2 = s * s, s3 = s2 * s;
        return (2f * s3 - 3f * s2 + 1f) * k[i].y + (s3 - 2f * s2 + s) * h * Slope(i)
             + (-2f * s3 + 3f * s2) * k[i + 1].y + (s3 - s2) * h * Slope(i + 1);
    }

    void Push(float speed, float dt, float fade)
    {
        float s = 1f - Mathf.Sqrt(Mathf.Max(0f, 1f - speed / ClipTopSpeed));
        _startDist = StartDist(s * ClipAccelTime) + 0.5f * speed * dt;
        _animator.SetFloat(StartTimeId, Mathf.Clamp01(StartTime(_startDist) / StartLength));
        Cross("RunStart", fade);
    }

    // 앞에 있는 발을 골라, 그 발이 닿는 지점부터 출발 클립을 이어 가고 발을 붙여 둠
    void Pin()
    {
        if (_legs == null) return;
        if (_soles == null) return;
        _pin = Vector3.Dot(_footAt[0] - _footAt[1], _mover.transform.forward) >= 0f ? 0 : 1;
        _pinAt = _footAt[_pin];
        _pinAt.y = _visual.position.y + _soles[_pin][0]; // 덜 내려온 발은 바닥에 붙임
        _pinTurn = _footTurn[_pin];
        _startDist = _pinFrom = StartDist(_pin == 0 ? JoinLeftAt : JoinRightAt);
        _animator.SetFloat(StartTimeId, StartTime(_startDist) / StartLength);
    }

    void Starting(float speed, bool pushing, bool forward, bool blocked, float dt)
    {
        float before = _startDist;
        _startDist += speed * dt;
        if (!pushing)
        {
            if (forward && speed >= StopAbove) Brake(StartPhase(StartTime(before)), speed, dt);
            else if (forward && speed >= RunAbove) TapStop(StartPhase(StartTime(before)), speed);
            else Cross("Idle", 0.3f);
            return;
        }
        if (blocked) { Cross("Idle", 0.2f); return; }
        if (!forward) { Cross("Run", 0.15f); return; }

        float end = StartDist(StartLength);
        if (_startDist < end) _animator.SetFloat(StartTimeId, StartTime(_startDist) / StartLength);
        else Cut("Run", Mathf.Repeat(StartKeys[StartKeys.Length - 1].y + (_startDist - end) / RunCycle, 1f));
    }

    // ---------------- 정지 ----------------

    // 줄어든 속도에 해당하는 정지 클립 시각. 반 프레임을 더해 이동 코드와 거리를 맞춤
    static float BrakeTime(float speed, float dt) =>
        (ClipTopSpeed - Mathf.Min(speed, ClipTopSpeed)) / ClipStopDecel + 0.5f * dt;

    // 정지 클립이 time초까지 이동한 거리
    static float Braked(float time)
    {
        float s = Mathf.Min(time, ClipTopSpeed / ClipStopDecel);
        return ClipTopSpeed * s - 0.5f * ClipStopDecel * s * s;
    }

    // speed에서 키를 떼면 더 가는 거리
    static float BrakeDist(float speed) => speed * speed / (2f * ClipStopDecel);

    // 달리다 키를 뗌: 지금 달리기 자세와 가장 가까운 정지 클립을 고름
    void Brake(float phase, float speed, float dt)
    {
        if (speed > FasterThanClips) // 전력질주에서 뗌: 정지 클립이 시작하는 속도까지는 달리는 동작
        {
            Cross("Run", 0.1f, Mathf.Repeat(phase, 1f) * RunLength);
            return;
        }
        _stopTime = BrakeTime(speed, dt);
        float leaves = Mathf.Repeat(phase + (speed * dt - Braked(_stopTime)) / RunCycle, 1f);
        int k = Mathf.RoundToInt(leaves * Stops) % Stops;
        _stopPhase = k / (float)Stops;
        _animator.SetFloat(StopTimeId, _stopTime / StopLength);
        Cross(StopStates[k], 0.06f);
    }

    void Stopping(float speed, bool pushing, bool tap, bool forward, float dt)
    {
        if (pushing && !tap) // 다 멈추기 전에 다시 누름
        {
            _footHold = 2f; // 받치던 자세에서 섞는 동안 발 바닥 보정
            StartEase();
            if (forward && speed < StartBelow && _mover.Speed < StartBelow) Push(speed, dt, 0.18f);
            else
            {
                float phase = _stopPhase + Braked(_stopTime) / RunCycle;
                Cross("Run", ToRunFade, Mathf.Repeat(phase, 1f) * RunLength);
            }
            return;
        }
        // 속도에 맞추되 거꾸로 감지는 않음 (멈추는 중에 톡 누르면 속도가 다시 오름)
        _stopTime = !pushing && speed > 0.05f ? Mathf.Max(_stopTime, BrakeTime(speed, dt)) : _stopTime + dt;
        if (_stopTime < StopLength) _animator.SetFloat(StopTimeId, _stopTime / StopLength);
        else
        {
            _settleTime = 0f;
            Cut("StopSettle", 0f); // 정지 클립 마지막 자세에서 이어짐
        }
    }

    void Settling(float speed, bool pushing, bool join, float dt)
    {
        _settleTime += dt;
        if (pushing) // 누르면 바로 끝냄
        {
            if (join) Push(speed, dt, 0.2f);
            else if (speed > RunAbove) Cross("Run", 0.2f);
            return;
        }
        if (_settleTime >= SettleLength) Cut("Idle", 0f); // 클립 끝이 대기의 첫 자세
    }

    // ---------------- 작은 걸음 ----------------

    // held초 눌렀다 뗐을 때 가는 거리 (m)
    static float TapTravel(float held)
    {
        float rest = 1f - Mathf.Clamp01(held / ClipAccelTime);
        float v = ClipTopSpeed * (1f - rest * rest);
        return StartDist(held) + BrakeDist(v);
    }

    void StartStep(float dt)
    {
        _stepSlot = 1 - _stepSlot;
        _stepTime = dt;
        _stepSize = 0f;
        _animator.SetFloat(StepSizeIds[_stepSlot], 0f);
        _animator.SetFloat(StepTimeIds[_stepSlot], dt / StepLength);
        Cross("Step" + _stepSlot, 0.06f);
    }

    void Stepping(float speed, bool pushing, bool tap, bool join, float dt)
    {
        if (join) // 계속 누름: 출발 동작으로. 섞는 동안에도 발 바닥 보정 (1이 넘는 만큼 더 오래)
        {
            StartEase();
            Push(speed, dt, ToRunFade);
            Pin();
            _footHold = 2f;
            return;
        }
        if (pushing && !tap && speed > RunAbove) { Cross("Run", 0.15f); return; }
        // 걸음 중에 또 톡: 뒷발이 거의 따라붙었으면 새 걸음, 아니면 하던 걸음을 이어 감 (발이 되감기지 않게)
        if (tap && _held <= dt * 1.5f && _stepTime > 0.3f) { StartStep(dt); return; }
        if (pushing) // 오래 누를수록 큰 걸음
        {
            float size = Mathf.InverseLerp(TapTravel(StepShortHeld), TapTravel(StepLongHeld), TapTravel(_held));
            _stepSize = Mathf.Max(_stepSize, size);
            _animator.SetFloat(StepSizeIds[_stepSlot], _stepSize);
        }
        _stepTime += dt;
        if (_stepTime >= StepLength) Cut("Idle", 0f); // 클립 끝이 대기의 첫 자세
        else _animator.SetFloat(StepTimeIds[_stepSlot], _stepTime / StepLength);
    }

    // ---------------- 짧게 눌렀다 떼기 ----------------

    void TapStop(float phase, float speed)
    {
        // 지금 앞에 나간 발에 맞는 정지 클립을 고름
        int k = Mathf.RoundToInt(Mathf.Repeat(phase - Braked(TapFrom) / RunCycle, 1f) * Stops) % Stops;
        _stopTime = TapFrom;
        _stopPhase = k / (float)Stops;
        _animator.SetFloat(TapWeightId, Mathf.Lerp(TapLight, TapDeep, Mathf.InverseLerp(RunAbove, StopAbove, speed)));
        _animator.SetFloat(StopTimeId, _stopTime / StopLength);
        Cross("TapStop" + k, 0.16f);
    }

    void Tapping(float speed, bool pushing, bool join, float dt)
    {
        if (pushing) { Resume(speed, join, dt); return; }
        _stopTime += dt;
        if (_stopTime < StopLength) _animator.SetFloat(StopTimeId, _stopTime / StopLength);
        else
        {
            _tapTime = 0f;
            _animator.SetFloat(TapTimeId, 0f);
            Cut("TapSettle", 0f);
        }
    }

    void TapSettling(float speed, bool pushing, bool join, float dt)
    {
        if (pushing) { Resume(speed, join, dt); return; }
        _tapTime += dt * TapSettlePace;
        if (_tapTime >= SettleLength) Cut("Idle", 0f);
        else _animator.SetFloat(TapTimeId, _tapTime / SettleLength);
    }

    // 다 서기 전에 다시 누름
    void Resume(float speed, bool join, float dt)
    {
        if (join) Push(speed, dt, 0.18f);
        else if (speed > RunAbove) Cross("Run", 0.18f);
    }

    // ---------------- 급반전 ----------------

    static bool IsSlide(string state) => state.StartsWith("RunReverse") && state != "RunReverseGo";

    // 박차기 클립이 끝까지 이동하는 거리 (처음 ClipReversePause초는 웅크린 채 멈춤)
    float GoDist => 0.5f * ClipLaunchAccel * (GoLength - ClipReversePause) * (GoLength - ClipReversePause);

    // 돌아선 뒤 박차기 클립 시각: 멈춘 동안은 시계대로, 움직이면 이동한 거리로
    float GoTime() => _goDist > 1e-4f ? ClipReversePause + Mathf.Sqrt(2f * _goDist / ClipLaunchAccel)
        : Mathf.Min(_goClock, ClipReversePause);

    // 지금 보여주는 동작이 달리기 주기의 어디에 있는지
    float PhaseNow()
    {
        if (_shown == "Run") return RunPhase();
        if (_shown == "RunStart") return StartPhase(StartTime(_startDist));
        if (_shown.StartsWith("RunStop")) return _stopPhase + Braked(_stopTime) / RunCycle;
        if (_shown.StartsWith("LandRun")) return LandRunPhase();
        if (_shown == "RunReverseGo") return ReverseEndPhase - (GoDist - _goDist) / RunCycle;
        return 0f;
    }

    // 미끄러짐: 지금 속도로 재생 위치를 정함. 처음에는 달리기 자세와 가장 가까운 클립을 고름
    void Reversing(float speed, float dt)
    {
        float slow = ClipTopSpeed - Mathf.Min(speed, ClipTopSpeed);
        _reverseTime = Mathf.Clamp(slow / ClipReverseDecel + 0.5f * dt, 0f, ReverseLength);
        _animator.SetFloat(ReverseTimeId, _reverseTime / ReverseLength);
        if (IsSlide(_shown)) return;

        float slid = ClipTopSpeed * _reverseTime - 0.5f * ClipReverseDecel * _reverseTime * _reverseTime;
        float leaves = Mathf.Repeat(PhaseNow() + (speed * dt - slid) / RunCycle, 1f);
        Cross(ReverseStates[Mathf.RoundToInt(leaves * Reverses) % Reverses], 0.06f);
        Follow(ReverseFollow);
    }

    // 몸이 새 방향으로 돌아선 프레임: 미끄러짐 마지막 자세에서 박차기로 바로 이어짐
    void Turned(float speed, float dt)
    {
        _goDist = speed * dt;
        _goClock = 0f;
        _animator.SetFloat(GoTimeId, GoTime() / GoLength);
        Cut("RunReverseGo", 0f);
    }

    void Bursting(float speed, bool pushing, bool forward, float dt)
    {
        _goDist += speed * dt;
        _goClock += dt;
        float phase = ReverseEndPhase + (_goDist - GoDist) / RunCycle;
        if (!pushing)
        {
            if (forward && speed >= StopAbove) Brake(phase, speed, dt);
            else Cross("Idle", 0.25f);
            return;
        }
        if (speed < IdleBelow && _mover.Speed >= StartBelow) { Cross("Idle", 0.2f); return; } // 벽에 막힘

        float time = GoTime();
        if (time >= GoLength) Cut("Run", Mathf.Repeat(phase, 1f));
        else _animator.SetFloat(GoTimeId, time / GoLength);
    }

    // ---------------- 회피 슬라이딩 ----------------

    static bool IsDodge(string state) => state.StartsWith("Slide");

    // 눕기 → 미끄러짐. 두 클립은 이어지는 자세가 같아 바로 바꿈
    void SlidingDown()
    {
        float time = _mover.SlideProgress * (SlideStartLength + SlideHoldLength);
        bool first = time < SlideStartLength;
        _animator.SetFloat(SlideTimeId,
            first ? time / SlideStartLength : (time - SlideStartLength) / SlideHoldLength);
        if (_mover.JustDodged || !IsDodge(_shown))
        {
            Cross(first ? "SlideStart" : "SlideHold", 0.1f);
            Follow(SlideFollow);
        }
        else if (!first && _shown == "SlideStart") Cut("SlideHold", 0f);
    }

    // 일어서기: 누르고 있으면 달리기로 이어지는 쪽, 아니면 대기로 이어지는 쪽 (첫 자세는 같음)
    void Standing(bool pushing)
    {
        _animator.SetFloat(SlideTimeId, _mover.StandProgress);
        string state = pushing ? "SlideEndRun" : "SlideEnd";
        if (_shown == state) return;
        if (_shown == "SlideStart" || _shown == "SlideHold") Cut(state, 0f);
        else Cross(state, 0.1f);
        Follow(RiseFollow, true);
    }

    // 다 일어섬: 클립의 끝 자세에서 바로 이어짐
    void Stood(bool pushing)
    {
        if (_shown == "SlideEndRun" && pushing) Cut("Run", SlideRunPhase);
        else if (_shown == "SlideEnd" && !pushing) Cut("Idle", 0f);
        else Cross(pushing ? "Run" : "Idle", 0.15f);
    }

    // ---------------- 점프 · 착지 ----------------

    static bool IsAir(string state) => state.StartsWith("Air");

    // 지금 수직 속도가 최대 높이 점프의 몇 초 지점인지 (공중 클립의 시각)
    float AirClock(float vy) => vy > 0f
        ? (_mover.JumpVelocity - vy) / _mover.RiseGravity
        : _mover.jumpApexTime + -vy / _mover.FallGravity;

    // 공중: 클립이 수직 속도를 따라감. 거꾸로는 가지 않음
    void Flying(float speed, float dt)
    {
        _animator.SetFloat(AirBlendId, Mathf.InverseLerp(AirStandBelow, AirRunAbove, speed));
        float vy = _mover.VerticalSpeed;
        float clock = AirClock(vy);
        if (_mover.JustJumped || !IsAir(_shown))
        {
            if (!IsAir(_shown)) _airSide = PushLeg();
            _airSlot = 1 - _airSlot;
            _airTime = Mathf.Max(clock, _mover.JustJumped ? 0f : AirFallFrom);
            _animator.SetFloat(AirTimeIds[_airSlot], _airTime / AirLength);
            // 슬라이딩 자세에서 뛰면 몸을 일으킬 시간을 조금 더 줌
            Cross("Air" + _airSide + _airSlot, IsDodge(_shown) ? 0.12f : _mover.JustJumped ? 0.06f : 0.15f);
        }
        else
        {
            _airTime += Mathf.Clamp(clock - _airTime, 0f, AirCatchUp * dt);
            _animator.SetFloat(AirTimeIds[_airSlot], Mathf.Min(_airTime / AirLength, 1f));
        }
        _fallSpeed = -vy;
    }

    // 뛰어오르는 발: 달리는 중이면 마지막으로 디딘 발
    string PushLeg()
    {
        if (_shown != "Run" && _shown != "RunStart" && !_shown.StartsWith("LandRun")) return "R";
        float phase = Mathf.Max(0f, PhaseNow());
        return Mathf.Repeat(phase, 1f) < 0.5f ? "L" : "R";
    }

    // 착지: 세게 떨어질수록 깊게
    void Touchdown(float speed, bool pushing, bool forward, float dt)
    {
        float impact = _fallSpeed + _mover.FallGravity * dt;
        _landDepth = Mathf.Clamp01((impact - LandLight) / (LandHard - LandLight));
        _animator.SetFloat(LandDepthId, _landDepth);
        bool ready = _airTime >= AirReady;
        float running = Mathf.InverseLerp(AirStandBelow, AirRunAbove, speed);
        if (impact < LandMin) Cross(speed > RunAbove ? "Run" : "Idle", 0.15f);
        else if (pushing && forward && speed >= LandRunAbove)
        {
            _landSide = _airSide == "R" ? "L" : "R"; // 한 발로 뛰어 다른 발로 닿음
            _landDist = 0f;
            _animator.SetFloat(LandTimeId, 0f);
            Cross("LandRun" + _landSide, ready && running > 0.95f ? 0.04f : 0.1f);
        }
        else if (!pushing && forward && speed >= StopAbove) Brake(_airSide == "R" ? 0f : 0.5f, speed, dt);
        else if (!(pushing && CancelLanding(speed, dt)))
        {
            _landTime = 0f;
            _animator.SetFloat(LandTimeId, 0f);
            Cross("Land", _airTime >= AirStepReady && running < 0.05f ? 0.04f : 0.1f);
        }
    }

    // 이동 키를 누르면 착지 동작을 바로 끝냄
    bool CancelLanding(float speed, float dt)
    {
        if (speed > 0.01f && speed < StartBelow) Push(speed, dt, 0.15f);
        else if (speed > RunAbove) Cross("Run", 0.15f);
        else return false;
        return true;
    }

    void Landing(float speed, bool pushing, float dt)
    {
        _landTime += dt;
        if (pushing && CancelLanding(speed, dt)) return;
        float length = Mathf.Lerp(LandShort, LandLong, _landDepth);
        if (_landTime >= length) Cut("Idle", 0f); // 클립 끝이 대기의 첫 자세
        else _animator.SetFloat(LandTimeId, _landTime / length);
    }

    // 달리는 착지가 달리기 주기의 어디에 있는지: 클립 하나가 딱 한 걸음(반 주기)이고, 끝나면 달리기와 같은 빠르기로 이어짐
    float LandRunPhase()
    {
        float clip = runClipSpeed * LandRunLength;   // 클립이 가는 거리
        return (_landSide == "L" ? 0f : 0.5f) + 0.5f * Mathf.Min(1f, _landDist / clip) + Mathf.Max(0f, _landDist - clip) / RunCycle;
    }

    void LandingRun(float speed, bool pushing, bool forward, float dt)
    {
        if (!pushing && forward && speed >= StopAbove) { Brake(LandRunPhase(), speed, dt); return; }
        if (speed < IdleBelow) { Cross("Idle", 0.2f); return; }
        _landDist += speed * dt;
        float time = _landDist / runClipSpeed;
        if (time >= LandRunLength) Cross("Run", 0.1f, Mathf.Repeat(LandRunPhase(), 1f) * RunLength);
        else _animator.SetFloat(LandTimeId, time / LandRunLength);
    }

    // ---------------- 공통 ----------------

    // 섞으면서 넘어감. at = 새 동작의 시작 시각 (초)
    void Cross(string state, float fade, float at = 0f)
    {
        if (state == _shown) return;
        if (_inertia) _inertia.Kick(_inertia.halfLife, fade);
        _animator.CrossFadeInFixedTime(state, fade, 0, at);
        _shown = state;
    }

    // 클립 자체가 처음부터 빠르게 움직이는 동작: 섞는 시간보다 오래 이전 움직임에서 따라감
    void Follow(float seconds, bool handOver = false)
    {
        if (_inertia) _inertia.Kick(_inertia.halfLife, seconds, handOver);
    }

    /// <summary>
    /// 보스 등장 연출의 첫 화면부터 휘청이는 클립의 첫 자세로 섬. 화면이 바뀌는 순간이라 섞지 않음
    /// (섞으면 대기 자세로 들고 있던 총이 첫 화면에서 툭 떨어져 보임)
    /// </summary>
    public void BeginQuake()
    {
        if (_animator == null) return;
        _animator.SetFloat(DownTimeId, 0f);
        _animator.Play("Quake", 0, 0f);
        _animator.Update(0f);   // 총 컷신이 막 끝나 게임 시간이 아직 멈춰 있는 프레임에도 자세가 바뀌게
        _shown = "Quake";
        if (_inertia) _inertia.Reset();
        if (TryGetComponent(out CGunArmSteady arm)) arm.Restart();
    }

    // 자세가 같은 지점에서 바로 바꿈
    void Cut(string state, float normalizedTime)
    {
        if (_inertia) _inertia.Kick();
        _animator.Play(state, 0, normalizedTime);
        _shown = state;
    }

    float RunPhase()
    {
        var info = _animator.IsInTransition(0)
            ? _animator.GetNextAnimatorStateInfo(0)
            : _animator.GetCurrentAnimatorStateInfo(0);
        return Mathf.Repeat(info.normalizedTime, 1f);
    }
}
