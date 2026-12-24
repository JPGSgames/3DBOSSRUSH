using UnityEngine;

/// <summary>
/// 땅에 구멍을 내고 솟아 있는 지렁이 보스의 몸. 모델에 애니메이션이 없어서 뼈를 코드로 움직입니다.
/// 구멍에서 나온 길이(extension)와 고개를 숙인 정도(curl)로 몸의 곡선을 만들고 뼈를 그 위에 늘어놓습니다.
/// 쫓아다닐 때(WormChase)는 머리가 지나온 길(WormPath)을 몸통이 따라가고, 그 위에 무게와 힘(WormWeight)이 얹힙니다.
/// 대기 · 피격 · 쓰러짐은 스스로 하고, 등장 연출은 BossEntrance가 값을 움직입니다. 구멍 · 돌 · 먼지는 WormHole이 그립니다.
/// 쫓아다니는 동안 많이 맞으면(막힌 공격 포함) 쓰러져 잠깐 기절합니다(stunThreshold). 크기는 scale로 키웁니다.
/// 기절해 누워 있는 동안은 총알이 몸통에도 들어가고(stunBodyDamage) 헤드샷은 더 아픕니다(stunHeadDamage).
/// 수치는 모두 임시 값입니다.
/// </summary>
[RequireComponent(typeof(BossTarget), typeof(WormHole))]
[DefaultExecutionOrder(-10)] // 카메라(0)보다 먼저 몸을 놓아야, 카메라가 같은 프레임의 몸을 봄
public class WormBoss : MonoBehaviour
{
    [Tooltip("FBX 모델 (뼈: head → body → body.001 … tail)")]
    public Transform model;
    [Tooltip("크기 배율: 모델과 몸 굵기 · 길이 · 판정 · 구멍이 함께 커짐 (임시 값)")]
    public float scale = 3f;

    [Header("Pose")]
    [Tooltip("땅 위로 나와 있는 몸 길이 (m)")]
    public float standLength = 13f;
    [Tooltip("크게 키웠을 때 서 있는 길이의 상한: 신전 천장(약 29 m)에 머리가 닿지 않게 (m, 임시 값)")]
    public float maxStandLength = 32f;
    [Tooltip("플레이어를 따라 도는 속도 (도/초)")]
    public float turnSpeed = 45f;
    [Tooltip("맞았을 때 뒤로 밀리는 정도 (도)")]
    public float recoilAngle = 9f;
    [Tooltip("쓰러지는 데 걸리는 시간 (초)")]
    public float fallTime = 1.3f;

    [Header("Hit Area")]
    public float bodyRadius = 1.5f;
    [Tooltip("헤드샷으로 치는 입 안 눈의 반지름 (m)")]
    public float eyeRadius = 0.87f;
    [Tooltip("몸에 닿은 플레이어를 밀어내는 가장 빠른 속도 (m/초)")]
    public float pushSpeed = 14f;
    [Tooltip("쫓아다니는 동안 몸에 닿은 플레이어가 받는 피해")]
    public int touchDamage = 15;

    [Header("총 피해 (임시 값)")]
    [Tooltip("몸을 맞혔을 때의 피해 배율 (피해가 들어가는 공격만: 물 탄환 · 저격총 · 빔 · 분신)")]
    public float bodyDamage = 1f;
    [Tooltip("헤드샷의 체력 피해 배율. 총의 헤드샷 배율(2배)에 더 곱해짐")]
    public float headDamage = 0.4f;
    [Tooltip("헤드샷이 기절 게이지를 채우는 배율. 총의 헤드샷 배율(2배)에 더 곱해짐")]
    public float headStunBoost = 1.5f;
    [Tooltip("기절해 누워 있는 동안 헤드샷 피해에 곱하는 배율")]
    public float stunHeadDamage = 1.5f;
    [Tooltip("기절해 누워 있는 동안 총알이 몸통에 주는 피해: 평소 헤드샷 피해의 이만큼 (평소에는 몸통에 피해 없음)")]
    public float stunBodyDamage = 0.5f;

    [Header("기절 (임시 값)")]
    [Tooltip("쫓아다니는 동안 맞은 피해(막힌 공격 포함)가 쌓여 이만큼이 되면 쓰러져 기절. 게이지는 줄지 않음")]
    public float stunThreshold = 150f;
    [Tooltip("기절해 누워 있는 시간 (초)")]
    public float stunTime = 8f;

    [Header("전투 음악")]
    [Tooltip("Resources/Music의 곡 이름. 뒤에 _Rhythm, _Band, _Rush를 붙인 세 파일을 함께 틂")]
    public string music = "Worm";
    [Tooltip("곡의 빠르기 (BPM, 4박자). 기절에서 깨어날 때 악기가 마디 첫 박에 맞춰 들어옴")]
    public float musicBpm = 138f;

    /// <summary>난이도를 곱한 기절 게이지 한도</summary>
    float StunThreshold => stunThreshold * Difficulty.StunThreshold * stunScale;
    /// <summary>기절 게이지가 차야 하는 양의 추가 배율 (2페이즈)</summary>
    [System.NonSerialized] public float stunScale = 1f;
    /// <summary>헤드샷이 기절 게이지를 채우는 추가 배율 (2페이즈 똬리 중에는 절반)</summary>
    [System.NonSerialized] public float headStunCut = 1f;
    /// <summary>몸에 닿아도 피해 없이 밀어내기만 함 (2페이즈 똬리)</summary>
    [System.NonSerialized] public bool harmless;

    /// <summary>기절해 땅에 누워 있음 (움직이지 않고, 닿아도 아프지 않음)</summary>
    public bool Stunned { get; private set; }
    /// <summary>true인 동안은 서 있는 자세(지진 충격파 패턴)여도 경직 게이지를 지우지 않고 계속 채움</summary>
    [System.NonSerialized] public bool keepStun;
    /// <summary>true인 동안은 기절에서 깨어나지 않음 (눈에 카드를 던지는 중, EyeCardThrow)</summary>
    [System.NonSerialized] public bool holdStun;
    // 매우 어려움: 기절에서 깨어난 뒤 다시 땅속으로 들어갈 때까지 경직 게이지가 오르지 않음
    bool _stunImmune;
    /// <summary>기절하려면 머리가 평소보다 이만큼(m) 더 높이 나와야 함. 땅속에서 곧장 솟아 쓰러질 때 WormChase가 정함</summary>
    [System.NonSerialized] public float stunRise;
    /// <summary>기절 게이지 (0~1). 기절 중에는 남은 기절 시간</summary>
    /// <summary>경직 게이지가 가득 찼는지 (충격파 패턴이 끊기고 쓰러질 때)</summary>
    public bool StunFull => _stunGauge >= StunThreshold - 0.01f;
    public float StunShare => Stunned ? _stunLeft / Mathf.Max(0.01f, stunTime) : _stunGauge / Mathf.Max(1f, StunThreshold);

    /// <summary>몸을 다 놓은 직후</summary>
    public event System.Action Posed;

    /// <summary>땅 높이 (구멍이 난 바닥)</summary>
    public float Ground => transform.position.y;
    /// <summary>머리 뼈에서 꼬리 뼈까지 몸을 따라 잰 길이</summary>
    public float SpineLength => _count > 0 ? _offset[_count - 1] : 0f;

    /// <summary>완전히 땅속에 숨는 길이</summary>
    public float HiddenLength => -4.5f * scale;

    // 등장 연출이 움직이는 값
    [System.NonSerialized] public float extension;
    [System.NonSerialized] public float curl = 1f;
    [System.NonSerialized] public float spin;
    [System.NonSerialized] public float roar;

    // 돌진(WormChase)이 움직이는 값
    /// <summary>머리를 플레이어 쪽으로 돌려 노려보는 정도 (0~1)</summary>
    [System.NonSerialized] public float stare;
    /// <summary>등장 연출 중의 연기. 걸려 있는 동안 서 있는 몸의 모양을 정함 (BossEntrance)</summary>
    [System.NonSerialized] public WormEntranceAct act;
    /// <summary>몸에 닿았을 때 피해의 배수</summary>
    [System.NonSerialized] public float strike = 1f;
    /// <summary>돌진에 마지막으로 맞힌 시각 (2페이즈 재돌진이 빗나갔는지 판단)</summary>
    [System.NonSerialized] public float chargeHitAt;

    [Header("무게 · 힘 (보이는 몸과 판정이 함께 움직임, 임시 값)")]
    public WormWeight weight = new WormWeight();
    /// <summary>몸이 쏠리고 처지고 출렁이는 정도 (0~1). 뛰어넘을 때 1, 기어가기 · 돌진은 0</summary>
    [System.NonSerialized] public float sway;
    /// <summary>높이 솟은 채 힘으로 버티는 정도 (0~1)</summary>
    [System.NonSerialized] public float brace;

    const float EruptTime = 0.9f;   // 땅에서 솟아난 직후로 치는 시간 (초)
    const float EruptRadius = 3.5f; // 솟아난 자리에서 이 안에 있으면 솟는 몸에 맞은 것 (m)
    Vector3 _eruptAt;
    float _eruptFor;

    /// <summary>머리가 땅을 뚫고 나온 자리. 그 직후 근처에서 닿으면 큰 공격</summary>
    public void Erupt(Vector3 at)
    {
        _eruptAt = at;
        _eruptFor = EruptTime;
    }

    /// <summary>쫓아다니는 중이면 머리가 가는 길. 서 있으면 null</summary>
    public WormPath Path { get; private set; }
    /// <summary>길 위에서 머리 뼈가 있는 거리</summary>
    [System.NonSerialized] public float headAt;
    /// <summary>머리 뼈에서 꼬리 끝까지</summary>
    public float BodyLength => _offset[_count - 1] + 3f;
    /// <summary>늘이지 않은 몸 길이</summary>
    public float BaseLength => _offset[_count - 1] / _stretch + 3f;
    /// <summary>몸을 이 배율까지 늘임 (2페이즈 똬리). 1이 보통</summary>
    [System.NonSerialized] public float stretchTo = 1f;
    float _stretch = 1f;

    void UpdateStretch(float dt)
    {
        float next = Mathf.MoveTowards(_stretch, Mathf.Max(1f, stretchTo), dt * 1.5f);
        if (next == _stretch) return;
        for (int i = 0; i < _count; i++) _offset[i] *= next / _stretch;
        _stretch = next;
    }

    public BossTarget Target { get; private set; }
    public Vector3 HeadPosition => _points[0];
    /// <summary>등뼈 마디의 수와 자리 (0 = 머리)</summary>
    public int JointCount => _count;
    public Vector3 JointAt(int index) => _points[index];
    /// <summary>머리 충돌체</summary>
    public Collider HeadCollider => _colliders[0];

    const int MaxJoints = 18;
    const float SampleStep = 0.25f;
    const float TouchRadius = 0.45f; // 플레이어 몸 반지름
    /// <summary>입 끝의 위치와 입이 향한 방향 (소리지르는 효과용)</summary>
    public Vector3 MouthPoint => _points[0] + _headFrame * Vector3.forward * MouthDepth;
    public Vector3 MouthForward => _headFrame * Vector3.forward;

    float MouthDepth => 1.9f * scale;   // 모델의 입 가장자리: 머리 뼈에서 앞으로
    float MouthRadius => 1.3f * scale;  // 입이 벌어진 반지름
    const float FlopTime = 4f;       // 쫓아다니다 쓰러질 때 몸이 늘어지는 시간

    readonly Transform[] _joints = new Transform[MaxJoints];
    readonly Quaternion[] _rest = new Quaternion[MaxJoints];
    readonly Vector3[] _size = new Vector3[MaxJoints];
    readonly float[] _offset = new float[MaxJoints]; // 머리 뼈에서 몸을 따라 잰 거리
    readonly Vector3[] _points = new Vector3[MaxJoints];
    int _count;
    Transform _eye;
    Quaternion _eyeRest;
    Vector3 _eyeScale;

    Quaternion _headFrame;

    Vector3[] _curve = new Vector3[128]; // 서 있는 몸의 곡선 (크기에 맞춰 Awake에서 다시 잡음)
    readonly CapsuleCollider[] _colliders = new CapsuleCollider[MaxJoints]; // 0 = 머리

    WormHole _hole;
    SimplePlayerMover _mover;
    PlayerVitals _vitals;
    CharacterController _playerBody;
    Transform _player;

    // 쫓아다니다 쓰러질 때: 관절을 점으로 보고 중력으로 떨어뜨림
    readonly Vector3[] _last = new Vector3[MaxJoints];
    readonly bool[] _buried = new bool[MaxJoints];
    float _flop = -1f;

    // 락온 구도에 알려 주는 값 (드나들 때 화면이 튀지 않게 천천히)
    Vector3 _lock, _lockVelocity;
    float _height, _heightVelocity;

    float _yaw;
    float _recoil, _recoilVelocity;

    [Header("저격에 맞은 반응 (임시 값, 보이기만 함)")]
    [Tooltip("서 있을 때 뒤로 젖혀지는 각도 (도)")]
    public float sniperBend = 58f;
    [Tooltip("서 있을 때 옆으로 틀어지는 각도 (도)")]
    public float sniperTwist = 22f;
    [Tooltip("돌아다닐 때 머리가 밀려나는 거리 (m, 보스 크기 1 기준). 목 아래로 갈수록 적게")]
    public float sniperShove = 1.5f;
    float _struckFor = -1f, _struck;   // 저격에 맞은 뒤 지난 시간(풀리기 전에는 음수 아래), 지금 꺾인 정도
    float _struckWait;
    Vector3 _struckTo;
    float _fall;       // 0 = 서 있음, 1 = 뒤로 쓰러짐
    float _fallClock;
    bool _ready;
    float _stunGauge, _stunLeft;

    // 기절 모션: 정해진 자세 없이, 몸은 마디 사이 거리를 지키며 중력으로 털썩 쓰러짐(쫓다 죽을 때와 같은 점 · 막대 방식).
    // 누운 모양은 쓰러진 대로이고, 바닥에 닿으면 미끄러지지 않고 그 자리에 멈춤 (다가가 공격할 수 있게).
    // 땅속 마디는 기절 내내 굴 속 제자리에 박혀 있음 (나와 있던 몸만 쓰러짐).
    //   땅속 몸을 땅 위로 꺼내는 방식(구멍으로 끌어내기, 한꺼번에 · 차례로 솟아오르기)은 미끄러지거나 툭 튀어나오거나
    //   힘없이 떠올라 죽은 것처럼 보였음. 정신을 잃은 지렁이가 땅속 몸을 스스로 빼낼 까닭도 없음
    readonly Vector3[] _stunFrom = new Vector3[MaxJoints];  // 기절할 때 마디 자리 (땅속 마디는 기절 내내 여기 머묾)
    readonly bool[] _stunLanded = new bool[MaxJoints];
    readonly Vector3[] _stunHoles = new Vector3[MaxJoints]; // 몸이 땅을 드나드는 구멍 (둘레 바닥이 움푹함)
    int _stunHoleCount;
    float _lie;                 // 0 = 길을 따라 움직이는 방향, 1 = 누운 몸 방향 (기절 · 깨어남 때 뼈가 한 번에 돌지 않게 섞음)
    const float StunSettleTime = 2.2f;  // 이때부터 깨어나기 직전까지 몸이 멈춤 (초, 임시 값)
    const float StunFloorGrip = 0.002f; // 바닥에 닿은 마디가 1초 뒤에도 남기는 수평 속도의 비율 (작을수록 빨리 멈춤)
    const float StunMaxSpeed = 9f;      // 쓰러지는 마디가 가장 빨리 움직이는 속도 (m/s, 크기 배율을 곱함)
    const float StunWakeTime = 1f;       // 깨어나기 전 고개를 드는 시간 (초)
    const float StunLiftHeight = 1.5f;   // 깨어나며 머리가 드는 높이 (m, 크기 배율을 곱함, 임시 값)
    const float StunLiftLength = 5f;     // 깨어나며 함께 드는 앞 몸 길이 (m, 크기 배율을 곱함, 임시 값)
    Transform[] _stars;
    Material _starMaterial;
    Mesh _starMesh;
    float _starShow;

    // 난이도에 따라 몸 크기가 바뀜: 처음 값을 기억해 두고 거기에 배율을 곱함
    WormChase _chase;
    /// <summary>머리와 눈이 보는 자리: 지렁이가 노리는 곳 (시간 정지 직후에는 정지 전의 자리)</summary>
    Vector3 LookAt
    {
        get
        {
            Vector3 target = PhantomDecoy.FocusOr(_player.position);
            return _chase || TryGetComponent(out _chase) ? _chase.AimAt(target) : target;
        }
    }
    float _baseScale;
    Vector3 _model0;
    float _body0, _eye0, _stand0;

    void ApplyScale()
    {
        if (_baseScale <= 0f || !model) return;
        float s = _baseScale * Difficulty.BossSize;
        scale = s;
        model.localScale = _model0 * s;
        bodyRadius = _body0 * s;
        eyeRadius = _eye0 * s;
        standLength = Mathf.Min(_stand0 * s, Mathf.Max(_stand0, maxStandLength));
        if (TryGetComponent(out WormBurrow burrow)) burrow.Rescale(s);
    }

    void Awake()
    {
        Target = GetComponent<BossTarget>();
        Target.useBodyTilt = false;
        Target.wormBar = true;
        Target.music = music;
        Target.musicBar = 240f / musicBpm;
        _hole = GetComponent<WormHole>();
        _yaw = transform.eulerAngles.y;

        var player = FindFirstObjectByType<SimplePlayerMover>();
        if (player)
        {
            _player = player.transform;
            _mover = player;
            _vitals = PlayerVitals.Of(player);
            _playerBody = player.GetComponent<CharacterController>();
        }

        // 크게: 모델을 키우고 몸 크기에 딸린 값도 같이 (뼈 사이 거리는 키운 모델에서 잼)
        if (model && scale > 0f)
        {
            _baseScale = scale;
            _model0 = model.localScale;
            _body0 = bodyRadius;
            _eye0 = eyeRadius;
            _stand0 = standLength;
            ApplyScale();
        }

        // 등장할 때 솟구치는 높이(서 있는 길이의 1.3배)까지 담을 만큼
        _curve = new Vector3[Mathf.Max(128, Mathf.CeilToInt(standLength * 1.5f / SampleStep) + 4)];

        FindJoints();
        _ready = _count > 1;
        if (!_ready)
        {
            Debug.LogError("[WormBoss] 모델에서 head / body 뼈를 찾지 못했습니다.", this);
            return;
        }
        weight.Init(_count);
        for (int i = 0; i < _count; i++) _swayKeep[i] = 1f;
        BuildColliders();
        // 헤드샷은 기절해 누워 있으면 1.5배. 몸통은 평소에 총알이 막히지만(PlayerGun.headshotOnly) 기절 중에는 헤드샷의 절반이 들어감
        Target.damageGate = _ => bodyDamage;
        Target.headDamageScale = () => Stunned ? headDamage * stunHeadDamage : headDamage;
        Target.headStunScale = () => headStunBoost * headStunCut;
        Target.openBody = () => Stunned ? headDamage * stunBodyDamage : 0f;
        foreach (var r in model.GetComponentsInChildren<SkinnedMeshRenderer>()) r.updateWhenOffscreen = true;
        Stand();
    }

    void OnEnable()
    {
        Target.Damaged += OnDamaged;
        Target.Restored += OnRestored;
        Target.Struck += OnStruck;
        Target.StruckShare += OnStruckShare;
        Difficulty.Changed += ApplyScale;
    }

    void OnDisable()
    {
        Target.Damaged -= OnDamaged;
        Target.Restored -= OnRestored;
        Target.Struck -= OnStruck;
        Target.StruckShare -= OnStruckShare;
        Difficulty.Changed -= ApplyScale;
    }

    // ───────────────────────── 상태 ─────────────────────────

    /// <summary>땅속에 숨음 (등장 전). fighting = 싸우는 중이라 뚫려 있던 구멍을 바로 지우지 않고 무너지게 둠</summary>
    public void Hide(bool fighting = false)
    {
        if (!_ready) return;
        LeavePath();
        extension = HiddenLength;
        curl = spin = roar = 0f;
        model.gameObject.SetActive(false);
        if (fighting) _hole.CloseAll();
        else _hole.ResetAll(0f);
        FacePlayer(360f);
        Pose();
    }

    /// <summary>땅 위로 나와 싸울 준비가 된 자세</summary>
    public void Stand()
    {
        if (!_ready) return;
        LeavePath();
        extension = standLength;
        curl = 1f;
        spin = roar = 0f;
        Target.barReveal = 1f;
        model.gameObject.SetActive(true);
        _hole.ResetAll(1f);
        FacePlayer(360f);
        Pose();
    }

    /// <summary>솟아오르기 전 땅이 흔들리며 먼지가 새어 나옴</summary>
    public void Rumble(float strength)
    {
        _hole.Rumble(_hole.Home, strength);
        Sfx.Loop("Boss_Rumble", transform.position, 0.25f + 0.75f * strength);
    }

    /// <summary>머리에서 나는 목소리</summary>
    public void Voice(string sound, float volume = 1f, float pitch = 1f) =>
        Sfx.On(sound, HeadCollider ? HeadCollider.transform : transform, volume, pitch);

    /// <summary>내던 목소리를 끊음 (기절 · 쓰러짐이 다른 소리를 덮을 때)</summary>
    void Hush()
    {
        foreach (string sound in Voices) Sfx.Stop(sound);
    }
    static readonly string[] Voices = { "Boss_Entrance", "Boss_RoarLong", "Boss_Growl", "Boss_Feint", "Boss_Lunge", "Boss_Hurt", "Boss_Stun", "Boss_Wake", "Boss_Thrash" };

    /// <summary>땅을 뚫고 나오는 순간</summary>
    public void BurstOut()
    {
        model.gameObject.SetActive(true);
        _hole.Burst(_hole.Home, 1f);
        EruptionFx.Erupt(transform.position, scale, _player, true);
        Sfx.At("Boss_Erupt", transform.position);
    }

    /// <summary>서 있는 자세 그대로 길을 만들어 따라가기 시작함. groundAt = 길이 구멍을 지나는 거리</summary>
    /// <summary>온몸이 땅속에 들어간 뒤, 다른 구멍 밑에서 길을 새로 시작함</summary>
    public void Burrowed(Vector3 hole, float depth)
    {
        var path = new WormPath(hole + Vector3.down * (BodyLength + depth), Vector3.up, Vector3.forward);
        path.LineTo(hole + Vector3.down * depth);
        Path = path;
        headAt = path.End;
        weight.Reset();
    }

    public void StartPath(out float groundAt)
    {
        Vector3 ground = transform.position;
        float below = BodyLength - extension + 4f;
        var path = new WormPath(ground + Vector3.down * below, Vector3.up, Frame(0f) * Vector3.up);
        path.LineTo(ground);
        groundAt = path.End;
        int n = Mathf.Min(Mathf.FloorToInt(extension / SampleStep), _curve.Length - 1);
        for (int i = 1; i <= n; i++) path.LineTo(_curve[i]);
        path.LineTo(_points[0]);
        Path = path;
        headAt = path.End;
        weight.Reset();
        sway = brace = 0f;
    }

    void LeavePath()
    {
        Path = null;
        weight.Reset();
        sway = brace = 0f;
        _flop = -1f;
        _lie = 0f;
        stare = 0f;
        strike = 1f;
        Stunned = false;
        if (!keepStun)
        {
            _stunGauge = _stunLeft = 0f;
            Target.stunShare = -1f;
        }
        _eruptFor = 0f;
    }

    // ───────────────────────── 기절 ─────────────────────────

    // 쫓아다니는 동안 맞은 공격(막힌 것 포함)이 기절 게이지를 채움
    void OnStruckShare(float share)
    {
        if (_stunImmune || (Path == null && !keepStun) || Stunned || Target.IsDead || share <= 0f) return;
        _stunGauge = Mathf.Min(StunThreshold, _stunGauge + StunThreshold * share);
    }

    void OnStruck(int damage)
    {
        if (_stunImmune || (Path == null && !keepStun) || Stunned || Target.IsDead) return;
        _stunGauge = Mathf.Min(StunThreshold, _stunGauge + damage);
    }

    void UpdateStun(float dt)
    {
        if (Target.IsDead) { Target.stunShare = -1f; return; }
        // 땅속으로 들어갔으면(또는 서 있는 자세로 바뀌면) 다시 경직 게이지가 오름
        if (_stunImmune && (Path == null || _points[0].y < Ground - 0.3f)) _stunImmune = false;
        if (Path == null)
        {
            // 충격파 패턴 중: 경직 게이지를 그대로 보여 주고 계속 채움 (쓰러지지는 않음)
            Target.stunShare = keepStun ? StunShare : -1f;
            Target.stunned = false;
            return;
        }
        if (Stunned)
        {
            _stunLeft -= dt;
            if (holdStun) _stunLeft = Mathf.Max(_stunLeft, StunWakeTime + 0.1f);
            roar = Mathf.MoveTowards(roar, 0f, dt * 1.2f);
            if (_stunLeft <= 0f) Recover();
        }
        // 게이지가 차도 머리가 땅 위에 나와 있어야 쓰러짐 (땅속이면 나올 때까지 기다림)
        // 게이지는 줄지 않고 쌓이기만 함 (기절하면 비워짐)
        else if (_stunGauge >= StunThreshold && _points[0].y > Ground + bodyRadius + stunRise) Stun(dt);
        Target.stunShare = StunShare;
        Target.stunned = Stunned;
    }

    /// <summary>힘이 빠져 쓰러짐: 땅 위에 나와 있던 몸만 털썩 넘어지고, 땅속 몸은 구멍에 박힌 채 둠 (WormChase가 멈춤)</summary>
    void Stun(float dt)
    {
        Stunned = true;
        stunRise = 0f;
        _stunLeft = stunTime;
        _stunGauge = 0f;
        _flop = -1f;
        stare = 0f;
        roar = 1f; // 비명: 눈을 부릅뜸
        weight.Reset(); // 흔들리던 자리 그대로 쓰러짐
        _stunHead = _headFrame;
        Hush();
        Voice("Boss_Stun");
        _hole.Dust(6, 4f, 1.5f, 3f, _points[0]);

        // 넘어지는 쪽: 머리가 가던 쪽 (누운 모양은 정하지 않고 쓰러진 대로 둠)
        Vector3 go = _points[0] - _points[2];
        go.y = 0f;
        if (go.sqrMagnitude < 1e-4f) go = Quaternion.Euler(0f, _yaw, 0f) * Vector3.forward;
        go = go.normalized;
        // 높이 솟아 있었으면 앞으로 넘어짐 (구멍 위에서 제자리로 접혀 뭉치지 않게). 앞이 벽 · 기둥이면 덜 넘어짐
        float topple = Mathf.Clamp01((_points[0].y - Ground) / (6f * scale));
        if (Physics.SphereCast(_points[0], bodyRadius, go, out RaycastHit wall, 6f * scale, ~0, QueryTriggerInteraction.Ignore) && IsStunObstacle(wall.collider))
            topple *= Mathf.Clamp01(wall.distance / (6f * scale));
        // 그쪽에 플레이어가 서 있으면 옆으로 비껴 넘어짐 (덮쳐서 밀어내지 않고 바로 옆에 누워 곧장 공격할 수 있게)
        go = SpareThePlayer(go, _points[0].y - Ground + bodyRadius);

        // 땅 위 마디: 가던 쪽으로 조금 밀려 나가고, 머리는 비명과 함께 앞 위로 휙 젖혀졌다가 앞으로 넘어짐
        //   (구멍 쪽 몸이 땅속에 붙잡혀 있어 그 자리를 축으로 넘어짐)
        // 땅속 마디: 기절 내내 굴 속 제자리에 박혀 있음
        for (int i = 0; i < _count; i++)
        {
            _stunLanded[i] = false;
            _stunFrom[i] = _points[i];
            _buried[i] = _points[i].y < Ground;
            if (_buried[i])
            {
                _last[i] = _points[i];
                continue;
            }
            float at = headAt - _offset[i];
            float lift = 5f * scale * Mathf.Clamp01(1f - _offset[i] / (8f * scale));
            _last[i] = _points[i] - (Path.Direction(at) * 2f + (Vector3.up * 0.6f + go * (0.3f + 0.6f * topple)) * lift) * dt;
        }
        // 몸이 땅을 드나드는 구멍: 땅 위 마디와 땅속 마디 사이에서 몸이 땅과 만나는 곳
        _stunHoleCount = 0;
        for (int i = 1; i < _count; i++)
        {
            if (_buried[i] == _buried[i - 1]) continue;
            Vector3 a = _points[i - 1], b = _points[i];
            _stunHoles[_stunHoleCount++] = Vector3.Lerp(a, b, (a.y - Ground) / (a.y - b.y));
        }
    }

    /// <summary>
    /// 넘어지는 쪽(go)에 플레이어가 서 있으면 옆으로 비껴 넘어지는 쪽.
    /// 큰 몸이 플레이어 위로 떨어지면 몸 밖으로 멀리 밀어내므로, 바로 옆(몸 굵기 + 2.5 m)에 눕게 함
    /// </summary>
    Vector3 SpareThePlayer(Vector3 go, float reach)
    {
        if (!_player) return go;
        Vector3 to = _player.position - _points[0];
        to.y = 0f;
        Vector3 side = Vector3.Cross(Vector3.up, go);
        float along = Vector3.Dot(to, go), across = Vector3.Dot(to, side);
        float clear = bodyRadius + 2.5f;
        if (along <= -bodyRadius || along >= reach + bodyRadius || Mathf.Abs(across) >= clear) return go;
        float ahead = Mathf.Max(along, 1f);
        float turn = (Mathf.Atan2(clear, ahead) - Mathf.Atan2(Mathf.Abs(across), ahead)) * Mathf.Rad2Deg;
        // 플레이어가 오른쪽에 있으면 왼쪽으로, 왼쪽(또는 바로 앞)에 있으면 오른쪽으로
        return Quaternion.AngleAxis(Mathf.Min(turn, 60f) * (across >= 0f ? -1f : 1f), Vector3.up) * go;
    }

    /// <summary>깨어남: 누운 몸을 따라 길을 다시 만들어 이어서 움직임 (WormChase가 다시 쫓음)</summary>
    void Recover()
    {
        // 깨어나며 든 고개 그대로 길을 만듦 (든 고개가 바닥으로 튀지 않게)
        _stunLeft = 0f;
        _stunImmune = Difficulty.VeryHard;
        Voice("Boss_Wake");
        Stunned = false;
        int tail = _count - 1;
        Vector3 back = _points[tail] - _points[tail - 1];
        back = back.sqrMagnitude > 1e-4f ? back.normalized : Vector3.down;
        var path = new WormPath(_points[tail] + back * 4f, -back, Vector3.up);
        for (int i = tail; i >= 0; i--) path.LineTo(_points[i]);
        Path = path;
        headAt = path.End;
        _flop = -1f;
        weight.Reset();
    }

    float StunElapsed => stunTime - _stunLeft;
    Quaternion _stunHead;                // 기절하는 순간 머리가 향하던 쪽
    const float StunSnapTime = 0.18f;    // 거기서 비명을 지르며 젖혀지기까지 (초). 한 프레임에 돌아가 튀지 않게

    bool IsStunObstacle(Collider c) => !c.transform.IsChildOf(transform) && !(c is CharacterController) && !c.attachedRigidbody && c != _wallProbe;

    // 쓰러지는 몸이 벽 · 기둥을 뚫지 않게: 마디를 구로 보고 겹친 만큼 옆으로 밀어냄.
    // 신전 벽은 오목한 메시라 ComputePenetration에 쓸 구 충돌체를 따로 둠 (맵 아래 멀리, 트리거라 아무것도 건드리지 않음)
    SphereCollider _wallProbe;
    static readonly Collider[] _wallHits = new Collider[16];

    float ReadyWallProbe()
    {
        if (!_wallProbe)
        {
            var go = new GameObject("WormStunWallProbe") { layer = 2 }; // Ignore Raycast
            go.transform.position = new Vector3(0f, -10000f, 0f);
            _wallProbe = go.AddComponent<SphereCollider>();
            _wallProbe.isTrigger = true;
        }
        return _wallProbe.radius = bodyRadius * 0.9f;
    }

    readonly float[] _swayFit = new float[MaxJoints];  // 벽에 닿지 않고 쏠릴 수 있는 비율 (이번 프레임)
    readonly float[] _swayKeep = new float[MaxJoints]; // 실제로 쓰는 비율: 천천히 따라가 몸이 튀지 않게

    /// <summary>쏠린 몸이 길 위의 자리보다 벽 · 기둥에 더 깊이 파고들지 않게, 파고드는 마디와 그 옆 마디의 쏠림을 부드럽게 줄임</summary>
    void KeepSwayOffWalls()
    {
        float r = ReadyWallProbe(), least = 1f;
        for (int i = 0; i < _count; i++)
        {
            _swayFit[i] = 1f;
            Vector3 rail = weight.RailPoint(i);
            if (_points[i].y < Ground || (_points[i] - rail).sqrMagnitude < 0.01f) continue;
            float now = WallDepth(_points[i], r);
            if (now <= 0f) continue;
            float allowed = WallDepth(rail, r) + 0.05f;
            if (now <= allowed) continue;
            float low = 0f, high = 1f;
            for (int pass = 0; pass < 4; pass++)
            {
                float middle = (low + high) * 0.5f;
                if (WallDepth(Vector3.Lerp(rail, _points[i], middle), r) > allowed) high = middle;
                else low = middle;
            }
            _swayFit[i] = low;
            least = Mathf.Min(least, low);
        }
        for (int i = 0; i < _count; i++)
        {
            float fit = _swayFit[i];
            for (int step = 1; step <= 3; step++)
            {
                float ease = step * 0.25f;
                if (i >= step) fit = Mathf.Min(fit, Mathf.Lerp(_swayFit[i - step], 1f, ease));
                if (i + step < _count) fit = Mathf.Min(fit, Mathf.Lerp(_swayFit[i + step], 1f, ease));
            }
            // 숙인 목은 온몸을 같은 비율로 펴야 한 마디만 꺾이지 않음
            fit = Mathf.Lerp(fit, least, weight.arch);
            // 줄일 때는 빨리, 풀릴 때는 천천히 (켜졌다 꺼졌다 하며 떨지 않게)
            float keep = _swayKeep[i];
            _swayKeep[i] = Mathf.Lerp(keep, fit, 1f - Mathf.Exp((fit < keep ? -30f : -2f) * _poseDt));
            if (_swayKeep[i] < 0.999f) _points[i] = Vector3.Lerp(weight.RailPoint(i), _points[i], _swayKeep[i]);
        }
    }

    /// <summary>p에 둔 몸 굵기의 구가 벽 · 기둥에 옆으로 파고든 깊이 (바닥 · 천장은 세지 않음)</summary>
    float WallDepth(Vector3 p, float r)
    {
        float deepest = 0f;
        int n = Physics.OverlapSphereNonAlloc(p, r, _wallHits, ~0, QueryTriggerInteraction.Ignore);
        for (int j = 0; j < n; j++)
        {
            var c = _wallHits[j];
            if (!IsStunObstacle(c) || c.GetComponentInParent<BossRock>()) continue;   // 솟으며 튀긴 돌덩이는 벽이 아님
            if (!Physics.ComputePenetration(_wallProbe, p, Quaternion.identity, c, c.transform.position, c.transform.rotation, out Vector3 dir, out float depth)) continue;
            dir.y = 0f;
            if (dir.sqrMagnitude >= 0.09f) deepest = Mathf.Max(deepest, dir.magnitude * depth);
        }
        return deepest;
    }

    void PushOutOfWalls()
    {
        float r = ReadyWallProbe();
        // 안쪽 = 몸 가운데 쪽 (지나온 길은 맵 안이라 몸 대부분은 맵 안에 있음)
        Vector3 centre = Vector3.zero;
        for (int i = 0; i < _count; i++) centre += _points[i];
        centre /= Mathf.Max(1, _count);
        for (int i = 0; i < _count; i++)
        {
            if (_buried[i]) continue;
            Vector3 p = _points[i];
            int n = Physics.OverlapSphereNonAlloc(p, r, _wallHits, ~0, QueryTriggerInteraction.Ignore);
            for (int j = 0; j < n; j++)
            {
                var c = _wallHits[j];
                if (!IsStunObstacle(c)) continue;
                if (!Physics.ComputePenetration(_wallProbe, p, Quaternion.identity, c, c.transform.position, c.transform.rotation, out Vector3 dir, out float depth)) continue;
                // 바닥은 이미 따로 받치므로 옆으로만. 몸 바깥쪽으로 미는 쪽이면(이미 벽 속 깊이) 밀지 않고 옆 마디가 끌어들이게 둠
                Vector3 push = dir * depth;
                push.y = 0f;
                Vector3 inward = centre - p;
                inward.y = 0f;
                if (Vector3.Dot(push, inward) < 0f && inward.sqrMagnitude > 1f) continue;
                p += push;
            }
            _points[i] = p;
        }
    }

    /// <summary>
    /// 기절한 동안의 몸: 마디 사이 거리를 지키며 중력으로 털썩 쓰러져 쓰러진 모양 그대로 누움 (바닥에 닿으면 미끄러지지 않음).
    /// 땅속 몸은 구멍에 박힌 채 움직이지 않음.
    /// 자리를 잡으면(StunSettleTime) 깨어나기 직전까지 멈춰 있고, 깨어나기 직전에 고개를 듦.
    /// </summary>
    void StunStep(float dt)
    {
        float t = StunElapsed;
        float rise = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(stunTime - StunWakeTime, stunTime, t));
        // 누운 동안은 가만히 (다가가 공격할 수 있게)
        if (t >= StunSettleTime && rise <= 0f)
        {
            for (int i = 0; i < _count; i++) _last[i] = _points[i];
            return;
        }

        float floor = Ground + bodyRadius * 0.95f;
        float gravity = 16f * Mathf.Max(1f, scale);
        // 처음엔 털썩 쓰러지게 덜 붙잡고, 자리를 잡아 갈 때는 출렁이지 않게 더 붙잡음
        float keep = Mathf.Pow(t < 1.2f ? 0.6f : 0.05f, dt);
        float liftLength = StunLiftLength * scale;
        float liftHeight = StunLiftHeight * scale;

        // 1. 땅 위 마디: 이어받은 움직임 + 중력, 깨어날 때는 고개를 드는 힘
        for (int i = 0; i < _count; i++)
        {
            if (_buried[i]) continue;
            Vector3 move = (_points[i] - _last[i]) * keep;
            // 바닥에 닿은 마디는 미끄러지지 않음 (큰 몸이 얼음 위처럼 밀려 나가 플레이어를 밀어내지 않게)
            if (_points[i].y <= FloorAt(_points[i], floor) + 0.05f)
            {
                float grip = Mathf.Pow(StunFloorGrip, dt);
                move.x *= grip;
                move.z *= grip;
            }
            move = Vector3.ClampMagnitude(move, StunMaxSpeed * scale * dt);
            _last[i] = _points[i];
            _points[i] += move + Vector3.down * (gravity * dt * dt);

            // 앞 몸을 듦 (머리일수록 높이)
            float front = Mathf.Clamp01(1f - _offset[i] / liftLength);
            float want = FloorAt(_points[i], floor) + rise * front * front * liftHeight;
            if (_points[i].y < want) _points[i].y = Mathf.Lerp(_points[i].y, want, 1f - Mathf.Exp(-5f * dt));
        }

        // 2. 땅속 마디: 굴 속 제자리 (Pull이 조금씩 움직인 만큼 되돌림)
        for (int i = 0; i < _count; i++)
            if (_buried[i]) _points[i] = _last[i] = _stunFrom[i];

        // 3. 마디 사이 거리 지키기 + 바닥. 마디가 몸 굵기만큼 짧아서, 쫓다 죽을 때보다 덜 꺾이게 하고
        //    떨어진 마디끼리는 몸 굵기만큼 밀어내 무너질 때 서로 파고들어 엉키지 않게 함
        float apart = bodyRadius * 1.7f;
        for (int pass = 0; pass < 12; pass++)
        {
            for (int i = 1; i < _count; i++)
            {
                Pull(i - 1, i, _offset[i] - _offset[i - 1], 1f);
                if (i > 1) Pull(i - 2, i, (_offset[i] - _offset[i - 2]) * 0.94f, 0.6f, true);
            }
            for (int i = 0; i < _count; i++)
                for (int j = i + 3; j < _count; j++)
                    if (!_buried[i] || !_buried[j]) Pull(i, j, apart, 0.5f, true);
            for (int i = 0; i < _count; i++)
            {
                if (_buried[i]) continue;
                float under = FloorAt(_points[i], floor);
                if (_points[i].y < under) _points[i].y = under;
            }
            if (pass % 3 == 2) PushOutOfWalls();
        }

        // 4. 바닥에 처음 털썩 닿는 마디: 소리와 먼지
        for (int i = 0; i < _count; i++)
        {
            if (_buried[i] || _stunLanded[i] || _points[i].y > FloorAt(_points[i], floor) + 0.05f) continue;
            _stunLanded[i] = true;
            if (i % 2 != 0) continue;
            Sfx.At("Boss_BodyFall", _points[i], 0.85f);
            _hole.Dust(3, 3f * scale, 1.2f, 2.5f, new Vector3(_points[i].x, Ground + 0.3f, _points[i].z));
        }
    }

    /// <summary>
    /// 기절해 쓰러지는 몸이 닿는 바닥 높이: 몸이 땅으로 들어가는 구멍 둘레는 움푹함
    /// (구멍으로 들어가는 몸이 바닥 높이로 들려 땅속 마디와 서로 당기다 튀어 오르지 않게)
    /// </summary>
    float FloorAt(Vector3 p, float floor)
    {
        float deep = Ground - bodyRadius, reach = bodyRadius * 1.5f, at = floor;
        for (int h = 0; h < _stunHoleCount; h++)
        {
            Vector3 d = p - _stunHoles[h];
            d.y = 0f;
            float m = d.magnitude;
            if (m >= reach) continue;
            float hole = Mathf.Lerp(deep, floor, Mathf.SmoothStep(0f, 1f, m / reach));
            at = Mathf.Min(at, hole);
        }
        return at;
    }

    // 기절한 머리 위를 도는 별
    void UpdateStars(float dt)
    {
        _starShow = Mathf.MoveTowards(_starShow, Stunned && !Target.IsDead && StunElapsed > 0.8f ? 1f : 0f, dt * 3f);
        if (_stars == null)
        {
            if (_starShow <= 0f) return;
            BuildStars();
        }
        Vector3 center = _points[0] + Vector3.up * (bodyRadius + 1.3f * scale);
        for (int j = 0; j < _stars.Length; j++)
        {
            var star = _stars[j];
            bool on = _starShow > 0f;
            if (star.gameObject.activeSelf != on) star.gameObject.SetActive(on);
            if (!on) continue;
            float angle = Time.time * 160f + j * 360f / _stars.Length;
            Vector3 dir = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
            star.position = center + dir * (1.9f * scale) + Vector3.up * (0.35f * scale * Mathf.Sin(Time.time * 3f + j * 1.7f));
            star.rotation = Quaternion.LookRotation(dir) * Quaternion.Euler(0f, 0f, Time.time * 240f + j * 40f);
            star.localScale = Vector3.one * (0.6f * scale * _starShow);
        }
    }

    void BuildStars()
    {
        // 납작한 오각별. 앞뒤 면은 점을 따로 두어 양쪽 모두 밝게 (같이 쓰면 법선이 상쇄돼 검게 보임)
        var vertices = new Vector3[22];
        var normals = new Vector3[22];
        for (int f = 0; f < 2; f++)
        {
            vertices[f * 11] = Vector3.zero;
            for (int i = 0; i < 10; i++)
            {
                float a = i * Mathf.PI / 5f;
                float r = i % 2 == 0 ? 0.5f : 0.22f;
                vertices[f * 11 + i + 1] = new Vector3(Mathf.Sin(a) * r, Mathf.Cos(a) * r, 0f);
            }
            for (int i = 0; i < 11; i++) normals[f * 11 + i] = f == 0 ? Vector3.back : Vector3.forward;
        }
        var triangles = new int[60];
        for (int i = 0; i < 10; i++)
        {
            int a = i + 1, b = (i + 1) % 10 + 1;
            triangles[i * 6] = 0; triangles[i * 6 + 1] = a; triangles[i * 6 + 2] = b;
            triangles[i * 6 + 3] = 11; triangles[i * 6 + 4] = 11 + b; triangles[i * 6 + 5] = 11 + a;
        }
        _starMesh = new Mesh { name = "StunStar", vertices = vertices, normals = normals, triangles = triangles };
        _starMaterial = new Material(Resources.Load<Shader>("AnimeSurface") ?? Resources.Load<Shader>("Toon")) { color = new Color(1f, 0.86f, 0.25f) };
        if (_starMaterial.HasProperty("_OutlineWidth")) _starMaterial.SetFloat("_OutlineWidth", 0f);
        _stars = new Transform[5];
        for (int j = 0; j < _stars.Length; j++)
        {
            var go = new GameObject("StunStar");
            go.AddComponent<MeshFilter>().sharedMesh = _starMesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = _starMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _stars[j] = go.transform; // 보스의 자식으로 두지 않음 (맞아서 빨개질 때 같이 물들지 않게)
        }
    }

    void OnDestroy()
    {
        if (_wallProbe) Destroy(_wallProbe.gameObject);
        if (_stars != null) foreach (var s in _stars) if (s) Destroy(s.gameObject);
        if (_starMaterial) Destroy(_starMaterial);
        if (_starMesh) Destroy(_starMesh);
    }

    void OnDamaged(Vector3 direction)
    {
        _recoilVelocity += recoilAngle * 9f;
        _fallClock = 0f;
        if (!Target.IsDead) return;
        CameraEffects.Current?.BossDeath(); // 죽은 보스는 더 맞지 않으므로 한 번만 불림
        KillSilhouette.Play(this, _player);
        Hush();
        Voice("Boss_Death");
    }

    /// <summary>
    /// 저격에 맞아 크게 꺾임: 확 젖혀졌다가 출렁이며 돌아옴. 여기는 보이는 반응만 (2초 경직은 SniperSkill이 BossStatus로 검).
    /// delay: 쏜 순간의 멈춤이 풀릴 때까지 (실제 초)
    /// </summary>
    public void SniperHit(Vector3 direction, float delay)
    {
        direction.y = 0f;
        _struckTo = direction.sqrMagnitude > 1e-4f ? direction.normalized : -transform.forward;
        _struckWait = Mathf.Max(0f, delay);
        _struckFor = 0f;
    }

    // 쏜 뒤의 슬로모션 안에서도 확 꺾이도록 실제 시간으로 움직임 (멈춘 화면 · 시간 정지 중에는 멈춤)
    void UpdateStruck()
    {
        _struck = 0f;
        if (_struckFor < 0f) return;
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
        if (_struckWait > 0f) { _struckWait -= dt; return; }
        if (!GameMenu.IsOpen && TimeStop.WorldScale > 0f) _struckFor += dt;
        const float Rise = 0.1f, Hold = 0.22f;
        float t = _struckFor;
        if (t > 2.4f) { _struckFor = -1f; return; }
        _struck = t < Rise ? 1f - Mathf.Pow(1f - t / Rise, 3f)
            : t < Rise + Hold ? 1f
            : Mathf.Exp(-2.1f * (t - Rise - Hold)) * Mathf.Cos(4.6f * (t - Rise - Hold)) * Mathf.Clamp01((2.4f - t) / 0.5f);
        _struck *= (1f - _lie) * (1f - _fall);   // 쓰러지거나 기절하면 그쪽 자세가 이김
    }

    // 돌아다닐 때: 땅 위에 나온 머리와 목이 맞은 쪽으로 밀려나고 위로 들림
    void Shove()
    {
        float reach = sniperShove * scale * _struck;
        Vector3 to = (_struckTo + Vector3.up * 0.55f) * reach;
        for (int i = 0; i < _count; i++)
        {
            float neck = 1f - Mathf.Clamp01(_offset[i] / Mathf.Max(1f, SpineLength * 0.45f));
            float above = Mathf.Clamp01((_points[i].y - Ground) / 2f);
            _points[i] += to * (neck * neck * above);
        }
    }

    void OnRestored()
    {
        _struckFor = -1f;
        _struck = 0f;
        keepStun = false; // 충격파 도중에 다시 시작해도 기절 게이지가 넘어가지 않게
        _stunGauge = _stunLeft = 0f;
        Stunned = false;
        _stunImmune = false;
        stunRise = 0f;
        _recoil = _recoilVelocity = 0f;
        Sfx.Stop("Boss_Death");
        KillSilhouette.Stop();
        Hush(); // 지르던 소리가 다시 시작한 뒤까지 이어지지 않게
        _fallClock = Target.IsDead ? fallTime : 0f;
        _fall = Target.IsDead ? 1f : 0f;
        Stand();
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime * TimeStop.WorldScale;   // 시간 정지 스킬 중에는 보스가 멈춤
        if (!_ready || dt <= 0f) return;

        UpdateStun(dt);
        if (Path != null)
        {
            if (Target.IsDead)
            {
                Stunned = false; // 기절한 채 쓰러지면 누운 몸 그대로 늘어짐
                Flop(dt);
            }
            else if (Stunned) StunStep(dt);
        }
        else if (Target.IsDead)
        {
            bool landed = _fall >= 1f;
            _fallClock += dt;
            float k = Mathf.Clamp01(_fallClock / fallTime);
            _fall = k * k * k;
            if (!landed && _fall >= 1f) Land();
        }
        else if (!GameMenu.IsOpen) FacePlayer(turnSpeed * dt);

        // 맞으면 휘청였다 돌아오는 스프링
        _recoilVelocity += (-60f * _recoil - 9f * _recoilVelocity) * dt;
        _recoil = Mathf.Clamp(_recoil + _recoilVelocity * dt, -25f, 25f);
        _lie = Mathf.MoveTowards(_lie, Stunned ? 1f : 0f, dt / 0.4f);
        UpdateEyeStrike(dt * Target.SpeedScale);
        UpdateStruck();
        _poseDt = dt * Target.SpeedScale;
        Pose();
        UpdateStars(dt);
    }

    void FacePlayer(float maxAngle)
    {
        if (!_player) return;
        Vector3 to = PhantomDecoy.FocusOr(_player.position) - transform.position;
        to.y = 0f;
        if (to.sqrMagnitude < 1f) return;
        _yaw = Mathf.MoveTowardsAngle(_yaw, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, maxAngle);
    }

    /// <summary>쫓아다니던 몸에 힘이 빠져, 땅 위에 나온 부분이 바닥으로 늘어짐</summary>
    void Flop(float dt)
    {
        float floor = transform.position.y + bodyRadius * 0.85f;
        if (_flop < 0f)
        {
            _flop = 0f;
            for (int i = 0; i < _count; i++)
            {
                // 나아가던 속도를 조금 이어받고, 한 줄로 서지 않게 옆으로 살짝 흩뜨림
                Vector3 side = Vector3.Cross(Vector3.up, Path.Direction(headAt - _offset[i]));
                _last[i] = _points[i] - (Path.Direction(headAt - _offset[i]) * 2f + side * Mathf.Sin(i * 1.1f)) * dt;
                _buried[i] = _points[i].y < transform.position.y;
                // 기절: 머리가 위로 휙 젖혀졌다가 쓰러짐
                if (Stunned) _last[i] -= Vector3.up * (5f * scale * Mathf.Clamp01(1f - _offset[i] / (8f * scale)) * dt);
            }
        }
        if (_flop >= FlopTime) return;
        bool was = _flop < 0.7f;
        _flop += dt;
        if (was && _flop >= 0.7f) Land();

        // 기절은 털썩 빨리 쓰러지게 (큰 몸이 천천히 내려앉지 않게): 덜 붙잡고 더 세게 끌어내림
        float damp = Mathf.Pow(_flop > (Stunned ? 2.2f : 1f) ? 0.02f : Stunned ? 0.6f : 0.35f, dt);
        float gravity = Stunned ? 16f * Mathf.Max(1f, scale) : 16f;
        for (int i = 0; i < _count; i++)
        {
            Vector3 move = (_points[i] - _last[i]) * damp;
            _last[i] = _points[i];
            _points[i] += _buried[i] ? Vector3.zero : move + Vector3.down * (gravity * dt * dt);
        }
        for (int pass = 0; pass < 12; pass++)
        {
            for (int i = 1; i < _count; i++)
            {
                Pull(i - 1, i, _offset[i] - _offset[i - 1], 1f);
                // 한 관절에서 접히지 않게
                if (i > 1) Pull(i - 2, i, (_offset[i] - _offset[i - 2]) * 0.86f, 0.5f, true);
            }
            for (int i = 0; i < _count; i++)
                if (!_buried[i] && _points[i].y < floor) _points[i].y = floor;
        }
    }

    /// <summary>거의 움직이지 않는 마디: 땅속에 묻힌 마디, 기절해 바닥에 누운 마디</summary>
    bool Held(int i) => _buried[i] || (Stunned && _stunLanded[i]);

    void Pull(int a, int b, float length, float stiffness, bool onlyPush = false)
    {
        Vector3 d = _points[b] - _points[a];
        float now = d.magnitude;
        if (now < 1e-4f) { if (length > 0.01f) _points[b] += Vector3.forward * 0.01f; return; }
        if (onlyPush && now >= length) return;
        // 땅속에 묻힌 마디와 기절해 누운 마디는 거의 움직이지 않음 (뒤늦게 쓰러지는 몸이 누운 몸을 밀어내지 않게)
        float wa = Held(a) ? 0.05f : 1f, wb = Held(b) ? 0.05f : 1f;
        d *= (now - length) / now * stiffness / (wa + wb);
        _points[a] += d * wa;
        _points[b] -= d * wb;
    }

    /// <summary>쓰러진 몸이 바닥에 닿는 순간의 먼지</summary>
    void Land()
    {
        Sfx.At("Boss_Collapse", _points[0]);
        for (int i = 0; i < _count; i++)
        {
            if (_points[i].y < transform.position.y + 0.5f) continue;
            Vector3 at = _points[i];
            at.y = transform.position.y + 0.3f;
            _hole.Dust(5, 4f, 1.5f, 3f, at);
        }
    }

    // ───────────────────────── 자세 ─────────────────────────

    /// <summary>구멍에서 u만큼 나온 곳의 몸 방향 (+Z = 머리 쪽)</summary>
    Quaternion Frame(float u)
    {
        float time = Time.time;
        float v = extension > 0.1f ? Mathf.Clamp01(u / extension) : 0f;

        // 아래는 살짝 뒤로 젖히고 위에서 앞으로 크게 숙인 S자
        float pitch = curl * (-24f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(v / 0.62f))
            + 118f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.42f, 1f, v)));
        // 무거운 윗몸이 천천히 처지고, 아랫몸이 뒤로 버티다 힘껏 밀어 올림 (힘주는 동안 떪)
        float hold = weight.amount * curl * (1f - 0.6f * roar) * (1f - _fall);
        float sink = WormWeight.Effort(time, out float heave) - 0.4f;
        pitch += hold * (32f * sink * v * v - 24f * sink * Mathf.Sin(Mathf.PI * Mathf.Clamp01(v / 0.62f)));
        pitch += hold * heave * 0.12f * v * Mathf.Sin(time * 58f + v * 9f);
        pitch += 2.5f * v * curl * Mathf.Sin(time * 1.3f + v * 3f);
        pitch -= (_recoil + sniperBend * _struck) * v;
        pitch -= 34f * roar * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 1f, v)); // 포효할 때 고개를 들어 입을 정면으로
        float side = 7f * v * curl * Mathf.Sin(time * 0.8f + v * 2.5f);
        side += sniperTwist * _struck * v;
        side += 3f * roar * v * Mathf.Sin(time * 46f);
        if (act != null) act.Bend(v, ref pitch, ref side);

        if (_fall > 0f)
        {
            // 밑동에서 꺾여 뒤로 넘어가 바닥에 길게 누움
            float down = -90f * Mathf.SmoothStep(0f, 1f, Mathf.Max(0f, u) / 3.4f);
            pitch = Mathf.Lerp(pitch, down, _fall);
            side *= 1f - _fall;
        }
        return Quaternion.Euler(0f, _yaw + side, 0f) * Quaternion.Euler(pitch - 90f, 0f, 0f)
            * Quaternion.Euler(0f, 0f, spin * Mathf.Clamp01(v * 1.5f));
    }

    Vector3 PointAt(float u)
    {
        if (u <= 0f) return transform.position + Vector3.up * u;
        float i = Mathf.Min(u / SampleStep, _curve.Length - 2);
        int a = (int)i;
        return Vector3.LerpUnclamped(_curve[a], _curve[a + 1], i - a);
    }

    float _poseDt;   // 이번 프레임에 몸이 흐른 시간 (둔화 · 시간 정지 포함)

    void Pose()
    {
        UpdateStretch(_poseDt);
        if (Path == null) PlaceStanding();
        else if (!Stunned && _flop < 0f)
        {
            for (int i = 0; i < _count; i++) _points[i] = Path.Position(headAt - _offset[i]);
            if (_player) weight.gaze = LookAt + Vector3.up;
            weight.Apply(Path, headAt, _offset, _points, _count, Ground, bodyRadius, MouthDepth + 0.8f * scale, scale,
                sway, brace, _poseDt);
            if (weight.Moving || weight.arch > 0f) KeepSwayOffWalls();
        }
        else for (int i = 0; i < _count; i++) weight.Girth[i] = Mathf.MoveTowards(weight.Girth[i], 1f, _poseDt * 0.3f);
        if (Path != null && !Stunned && _flop < 0f && Mathf.Abs(_struck) > 0.001f) Shove();

        // 부모(머리)부터 차례로 놓아야 자식 위치가 어긋나지 않음
        for (int i = 0; i < _count; i++)
        {
            // 누운 몸은 등이 위를 봄. 기절 · 깨어남 때는 길의 방향과 섞어 뼈가 한 프레임에 돌지 않게
            Vector3 up = Path == null ? Frame(extension - _offset[i]) * Vector3.up
                : _lie >= 1f ? Vector3.up : Vector3.Slerp(Path.Up(headAt - _offset[i]), Vector3.up, _lie);
            Vector3 along = i + 1 < _count ? _points[i] - _points[i + 1] : _points[i - 1] - _points[i];
            if (i == 0) // 머리 뼈와 첫 몸 뼈는 같은 자리라 길의 방향을 씀
            {
                Vector3 body = _points[0] - _points[2];
                if (Path == null) along = Frame(extension) * Vector3.forward;
                else if (_flop >= 0f || _lie >= 1f) along = body;
                else if (_lie <= 0f || body.sqrMagnitude < 1e-6f) along = Path.Direction(headAt);
                else along = Vector3.Slerp(Path.Direction(headAt), body.normalized, _lie);
                // 목이 처지거나 쏠린 만큼 머리도 같이 기욺
                if (Path != null && !Stunned && _flop < 0f && weight.Moving && _count > 2)
                    along = Quaternion.FromToRotation(weight.RailPoint(0) - weight.RailPoint(2), body) * along;
            }
            if (i == 0 && _lie > 0f) along = FaceUpFromFloor(along.normalized);
            Quaternion frame = Quaternion.LookRotation(along, up);
            if (i == 0)
            {
                if (act != null) frame = act.Aim(frame, _points[0], up);
                if (_eyeJolt != 0f) frame = Quaternion.AngleAxis(-_eyeJolt, frame * Vector3.right) * frame;
                if (stare > 0f && _player && !Target.IsDead)
                    frame = Quaternion.RotateTowards(frame, Quaternion.LookRotation(LookAt + Vector3.up - _points[0], up), 40f * stare);
                // 솟아서 숙일 때는 목이 이미 플레이어 쪽으로 휘어 있으므로, 머리는 목 끝에서 조금만 더 꺾음
                if (weight.arch > 0f && _player && Path != null && !Stunned && _flop < 0f && !Target.IsDead && _count > 2)
                {
                    // 향하는 쪽만 돌림 (틀끼리 돌리면 위에서 내려다볼 때 머리가 옆으로 비틀리다 한순간에 뒤집힘)
                    Vector3 neck = (_points[1] - _points[2]).normalized;
                    Vector3 look = Vector3.RotateTowards(neck, (LookAt + Vector3.up - _points[0]).normalized, weight.headTurn * Mathf.Deg2Rad, 0f);
                    frame = Quaternion.Slerp(frame, Quaternion.FromToRotation(neck, look) * Quaternion.LookRotation(neck, up), Mathf.SmoothStep(0f, 1f, weight.arch));
                }
                if (Path != null && Mathf.Abs(_struck) > 0.001f)   // 머리도 맞은 쪽으로 젖혀짐
                    frame = Quaternion.AngleAxis(sniperBend * 0.7f * _struck * Mathf.Clamp01((_points[0].y - Ground) / 2f), Vector3.Cross(Vector3.up, _struckTo)) * frame;
                if (Stunned && StunElapsed < StunSnapTime) frame = Quaternion.Slerp(_stunHead, frame, Mathf.SmoothStep(0f, 1f, StunElapsed / StunSnapTime));
                _headFrame = frame;
            }
            _joints[i].SetPositionAndRotation(_points[i], frame * _rest[i]);
            // 굵기: 부모 뼈의 배율이 물려 내려오므로 나눠서 마디마다 따로
            if (i > 0) _joints[i].localScale = _size[i] * (weight.Girth[i] / weight.Girth[i - 1]);
        }

        PoseEye();
        PlaceColliders();
        ReportBody();
        Posed?.Invoke();
    }

    /// <summary>p에서 가장 가까운 등뼈 위의 점과 그 거리(along)</summary>
    public float NearestAlong(Vector3 p, out Vector3 point)
    {
        float best = float.MaxValue, bestAlong = 0f;
        point = _points[0];
        for (int i = 0; i + 1 < _count; i++)
        {
            Vector3 a = _points[i], ab = _points[i + 1] - a;
            float k = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
            Vector3 q = a + ab * k;
            float d = (p - q).sqrMagnitude;
            if (d >= best) continue;
            best = d;
            point = q;
            bestAlong = Mathf.Lerp(_offset[i], _offset[i + 1], k);
        }
        return bestAlong;
    }

    /// <summary>구멍에서 솟아 있는 자세</summary>
    void PlaceStanding()
    {
        _curve[0] = transform.position;
        int samples = Mathf.Clamp(Mathf.CeilToInt(extension / SampleStep) + 2, 2, _curve.Length);
        for (int i = 1; i < samples; i++)
            _curve[i] = _curve[i - 1] + Frame((i - 0.5f) * SampleStep) * Vector3.forward * SampleStep;
        WormWeight.Effort(Time.time, out float heave);
        float hold = weight.amount * curl * (1f - _fall) * weight.bulge;
        for (int i = 0; i < _count; i++)
        {
            float u = extension - _offset[i];
            _points[i] = PointAt(u);
            // 버티는 밑동이 굵어짐
            float low = 1f - Mathf.Clamp01(Mathf.Abs(u) / Mathf.Max(1f, extension * 0.6f));
            weight.Girth[i] = i > 1 ? 1f + hold * low * (0.5f + 0.5f * heave) : 1f;
            if (act != null && i > 1) weight.Girth[i] += act.Girth(Mathf.Clamp01(u / Mathf.Max(1f, extension)));
        }
    }

    /// <summary>락온 카메라에 몸의 자리와 크기를 알려 줌. 쫓아다닐 때는 땅 위로 가장 높이 나온 마디, 모두 묻혔으면 머리 위 땅</summary>
    void ReportBody()
    {
        float ground = transform.position.y;
        int top = 0;
        for (int i = 1; i < _count; i++) if (_points[i].y > _points[top].y) top = i;
        float height = Mathf.Max(2f, _points[top].y - ground + bodyRadius);
        if (Path == null)
        {
            _lock = PointAt(Mathf.Max(0.5f, extension * 0.55f));
            _height = height;
            _lockVelocity = Vector3.zero;
            _heightVelocity = 0f;
            Target.SetBody(transform.position, _height, bodyRadius, _lock);
            return;
        }
        bool buried = _points[top].y < ground - 0.5f;
        Vector3 at = buried ? new Vector3(_points[0].x, ground + 0.5f, _points[0].z) : _points[top];
        at.y = Mathf.Max(at.y, ground + 0.5f);
        _lock = Vector3.SmoothDamp(_lock, at, ref _lockVelocity, 0.12f);
        _height = Mathf.SmoothDamp(_height, Mathf.Max(6f, height), ref _heightVelocity, 0.5f);
        Target.SetBody(new Vector3(_lock.x, ground, _lock.z), _height, bodyRadius, _lock);
    }

    // ───────────────────────── 기절한 얼굴 · 눈 (EyeCardThrow) ─────────────────────────

    /// <summary>쓰러진 얼굴이 자리를 잡았고 아직 깨어나지 않음: 눈 앞에 서서 카드를 던질 수 있음</summary>
    public bool EyeOpen => Stunned && !Target.IsDead && _eye && StunElapsed >= FaceSettleTime && _faceStill > 0.15f && _stunLeft > StunWakeTime;
    /// <summary>머리가 향한 틀 (+Z = 입이 향한 쪽)</summary>
    public Quaternion HeadFrame => _headFrame;
    /// <summary>눈에 붙는 이펙트의 부모 (머리 뼈)</summary>
    public Transform EyeSocket => _eye ? _eye.parent : _joints[0];
    /// <summary>눈알 뼈. 꽂힌 카드의 부모: 눈알이 떨면 카드도 같이 떨어야 붙여 놓은 것처럼 보이지 않음</summary>
    public Transform EyeBone => _eye ? _eye : _joints[0];
    /// <summary>카드가 날아와 터질 때까지: 빙글빙글 돌던 눈알이 가운데서 멎음</summary>
    [System.NonSerialized] public bool eyeCalm;
    /// <summary>눈알 앞쪽의 가운데 (모델에서 잰 값)</summary>
    // 눈알은 뿌리를 축으로 돌아서 도는 동안 가운데도 움직임. 카드가 날아오면 멈추므로 멈춘 때의 자리를 씀
    public Vector3 Eyeball => (_eye ? _eye.position : _points[0]) + _headFrame * Vector3.forward * (0.713f * scale);
    /// <summary>가운데에서 direction 쪽으로 나간 눈알 표면. 눈알은 뒤로 길쭉해서 정면에서 벗어날수록 멂 (두 모델 모두 40° 안에서 오차 2 cm)</summary>
    public Vector3 EyeSurface(Vector3 direction) =>
        Eyeball + direction * ((0.453f + 0.27f * (1f - Vector3.Dot(direction, _headFrame * Vector3.forward))) * scale);

    const float FaceSettleTime = 1.7f;   // 쓰러지기 시작해서 얼굴이 옆을 보고 누울 때까지 (초, 임시 값)
    float _face;                         // 얼굴을 옆으로 누인 정도 (0~1)
    Vector3 _faceTo;
    float _faceStill;                    // 머리가 굴러가지 않고 멈춰 있은 시간. 높은 데서 떨어지면 늦게 멈춤
    Vector3 _faceAt, _faceWas;
    float _eyeJolt, _eyeJoltSize, _eyeHurt, _eyeShake, _eyePress, _eyeSpin = 1f, _eyeStruckFor = -1f;

    /// <summary>눈을 세게 맞음: 머리가 뒤로 젖혀졌다 흔들리고, 눈알이 움츠러들며 떨다가 멎음. degrees = 젖혀지는 각도 (클수록 오래 떪)</summary>
    public void StrikeEye(float degrees, float scream)
    {
        _eyeStruckFor = 0f;
        _eyeJoltSize = degrees;
        roar = Mathf.Max(roar, scream);
    }

    void UpdateEyeStrike(float dt)
    {
        Vector3 toward = _headFrame * Vector3.forward;
        bool still = Stunned && (_points[0] - _faceAt).magnitude <= 1.5f * dt && Vector3.Angle(toward, _faceWas) <= 25f * dt;
        _faceStill = still ? _faceStill + dt : 0f;
        _faceAt = _points[0];
        _faceWas = toward;

        if (_eyeStruckFor < 0f) return;
        _eyeStruckFor += dt;
        float t = _eyeStruckFor - 0.07f;
        _eyeJolt = _eyeJoltSize * (t < 0f ? 1f + t / 0.07f : Mathf.Exp(-3.6f * t) * Mathf.Cos(11f * t));
        _eyeHurt = Mathf.Clamp01(1f - _eyeStruckFor / 1.4f);
        _eyeShake = Mathf.Exp(-_eyeStruckFor * 24f / Mathf.Max(1f, _eyeJoltSize));
        _eyePress = Mathf.Exp(-9f * _eyeStruckFor) * Mathf.Cos(38f * _eyeStruckFor);
        if (_eyeStruckFor > 2.2f || !Stunned && !Target.IsDead) { _eyeStruckFor = -1f; _eyeJolt = _eyeHurt = _eyeShake = _eyePress = 0f; }
    }

    /// <summary>쓰러지는 동안 목이 꺾이며 얼굴이 옆을 보게 누움. 바닥이나 천장을 보고 누우면 눈 앞에 설 수 없음</summary>
    Vector3 FaceUpFromFloor(Vector3 along)
    {
        if (Stunned) _face = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.25f, FaceSettleTime, StunElapsed));
        var flat = new Vector3(along.x, 0f, along.z);
        bool sure = flat.magnitude > 0.35f;   // 거의 위아래를 보고 있으면 어느 옆인지 알 수 없음
        if (_faceTo == Vector3.zero || Stunned && StunElapsed < 0.25f)
        {
            if (!sure)
            {
                flat = _points[0] - _points[Mathf.Min(6, _count - 1)];
                flat.y = 0f;
            }
            _faceTo = flat.sqrMagnitude > 1e-3f ? flat.normalized : transform.forward;
        }
        else if (sure) _faceTo = Vector3.Slerp(_faceTo, flat.normalized, 1f - Mathf.Exp(-6f * Time.deltaTime));
        // 깨어나는 동안(_lie가 0으로)은 원래 방향으로 돌아감
        return Vector3.Slerp(along, (_faceTo + Vector3.up * 0.12f).normalized, _face * _lie);
    }

    /// <summary>입 안의 눈이 플레이어를 쳐다봄. 포효할 때 부릅뜸</summary>
    void PoseEye()
    {
        if (!_eye) return;
        Quaternion head = _headFrame;
        Quaternion look = head;
        if (_player && !Target.IsDead)
            look = Quaternion.RotateTowards(head,
                Quaternion.LookRotation(LookAt + Vector3.up - _eye.position, head * Vector3.up), 16f);
        if (Stunned)
        {
            // 기절: 눈알이 빙글빙글 돎. 카드가 날아오면 멎고, 맞은 직후에는 떪
            bool stop = eyeCalm || _eyeHurt > 0f;
            _eyeSpin = Mathf.MoveTowards(_eyeSpin, stop ? 0f : 1f, Time.deltaTime / (stop ? 0.12f : 0.5f));
            float a = Time.time * 9f, spin = 24f * Mathf.SmoothStep(0f, 1f, _eyeSpin), shake = 5f * _eyeShake;
            look = head * Quaternion.Euler(Mathf.Sin(a) * spin + Mathf.Sin(Time.time * 47f) * shake, Mathf.Cos(a) * spin + Mathf.Sin(Time.time * 39f) * shake, 0f);
        }
        _eye.rotation = look * _eyeRest;
        _eye.localScale = _eyeScale * (1f - 0.07f * _eyePress + 0.12f * (_eyeHurt > 0f ? 0f : Mathf.Max(roar, 0.6f * Mathf.Clamp01(_struck))));
    }

    /// <summary>마디의 앞뒤 끝 (0 = 머리)</summary>
    void Ends(int i, out Vector3 a, out Vector3 b)
    {
        a = i == 0 ? _points[0] + _headFrame * Vector3.forward * (1.2f * scale) : _points[i - 1];
        b = _points[i];
    }

    // 모델이 몸 판정보다 튀어나온 폭 (m, 임시 값): 머리의 볼 · 뿔, 꼬리 끝을 두른 깃. 카메라가 몸속인지 볼 때만 씀
    const float HeadBulge = 1.2f, TailBulge = 2.4f;

    /// <summary>화면에 그려지는 몸 한 마디의 두 끝과 굵기. 충돌체와 달리 쓰러진 뒤에도 있고, 뼈가 땅 밑이어도 살이 땅 위로 나와 있으면 셈. 다 묻힌 마디나 숨은 몸이면 false</summary>
    public bool Flesh(int i, out Vector3 a, out Vector3 b, out float radius)
    {
        Ends(i, out a, out b);
        radius = i == 0 ? bodyRadius + 0.1f + HeadBulge : bodyRadius * Mathf.Max(weight.Girth[i - 1], weight.Girth[i]);
        if (i > 0 && i == _count - 1)
        {
            // 깃은 마지막 마디의 앞쪽 반을 두름 (굵어진 만큼 뒤로 더 나가지 않게 끝을 당김)
            b = (a + b) * 0.5f;
            radius += TailBulge;
        }
        return model.gameObject.activeSelf && Mathf.Max(a.y, b.y) + radius > transform.position.y;
    }

    /// <summary>p에서 그려지는 몸 겉면까지의 거리 (m, 몸속이면 음수)</summary>
    public float SkinGap(Vector3 p)
    {
        float gap = float.MaxValue;
        for (int i = 0; i < _count; i++)
        {
            if (!Flesh(i, out Vector3 a, out Vector3 b, out float radius)) continue;
            Vector3 ab = b - a;
            float k = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(1e-4f, ab.sqrMagnitude));
            gap = Mathf.Min(gap, Vector3.Distance(p, a + ab * k) - radius);
        }
        return gap;
    }

    void PlaceColliders()
    {
        _eruptFor = Mathf.Max(0f, _eruptFor - Time.deltaTime);
        bool solid = !Target.IsDead && model.gameObject.activeSelf;
        float ground = transform.position.y;
        Vector3 shove = Vector3.zero;
        for (int i = 0; i < _count; i++)
        {
            var c = _colliders[i];
            if (!c) continue;
            Ends(i, out Vector3 a, out Vector3 b);
            bool on = solid && Mathf.Max(a.y, b.y) > ground;
            if (c.enabled != on) c.enabled = on;
            if (!on) continue;
            c.transform.SetPositionAndRotation((a + b) * 0.5f, Quaternion.LookRotation(a - b));
            float thick = i == 0 ? 1f : Mathf.Max(weight.Girth[i - 1], weight.Girth[i]);
            if (i > 0) c.radius = bodyRadius * thick; // 불룩해진 만큼 판정도
            // 환영 분신에 닿으면 분신이 터져 보스가 폭발 피해를 입음
            if (PhantomDecoy.Current != null) PhantomDecoy.Current.TouchedBy(a, b, bodyRadius, Target);
            if (!_playerBody) continue;

            // 움직이는 몸에 끼이지 않게, 막는 대신 옆으로 밀어냄 (껐다 켠 충돌체는 무시 설정이 풀려서 매번 알려 줌)
            if (_playerBody.enabled) Physics.IgnoreCollision(c, _playerBody, true);
            Vector3 push = PushOut(a, b, bodyRadius * thick);
            if (push.sqrMagnitude > shove.sqrMagnitude) shove = push;
        }
        if (!_mover || shove == Vector3.zero || GameMenu.IsOpen || _mover.Dead) return;
        _mover.Shove(Vector3.ClampMagnitude(shove, pushSpeed * Time.deltaTime));
        // 가만히 서 있을 때(싸움 시작 직후)는 닿아도 아프지 않음
        // 기절해 누워 있으면 밀어내기만
        if (Path == null || Stunned || harmless || !_vitals) return;
        // 큰 공격: 돌진, 또는 땅에서 솟아나는 몸. 나머지 스침은 작은 공격
        Vector3 fromHole = _player.position - _eruptAt;
        fromHole.y = 0f;
        bool erupted = _eruptFor > 0f && fromHole.magnitude <= EruptRadius;
        bool charged = strike > 1f;
        Vector3 away = shove.normalized;
        if (charged)
        {
            Vector3 ahead = _headFrame * Vector3.forward; // 달려오는 쪽으로 튕겨 나가되, 옆으로도 비켜남
            ahead.y = 0f;
            away += ahead.normalized;
        }
        else if (erupted && fromHole.sqrMagnitude > 0.01f) away = fromHole.normalized;
        // 돌진은 난이도마다 정한 값, 나머지 접촉은 touchDamage에 난이도 배수
        if (!_chase) _chase = GetComponent<WormChase>();
        int touch = charged ? Difficulty.ChargeDamage : Mathf.RoundToInt(touchDamage * strike * Difficulty.BossDamage);
        if (!charged && _chase) touch = _chase.GrazeDamage(touch);
        if (_vitals.TakeHit(touch, away, charged || erupted))
        {
            if (charged) chargeHitAt = Time.time;
            if (!_chase) _chase = GetComponent<WormChase>();
            string how = charged ? "돌진에 부딪힘" : erupted ? "솟아오르는 몸에 맞음" : "몸에 스침";
            Debug.Log($"[보스 피해] {how} / 패턴: {(_chase ? _chase.PatternName : "?")} / 피해 {touch}");
        }
    }

    /// <summary>플레이어가 마디(a–b)에 파고든 만큼의 수평 방향</summary>
    Vector3 PushOut(Vector3 a, Vector3 b, float radius)
    {
        Vector3 player = _playerBody.bounds.center;
        Vector3 ab = b - a;
        float k = Mathf.Clamp01(Vector3.Dot(player - a, ab) / Mathf.Max(1e-4f, ab.sqrMagnitude));
        Vector3 away = player - (a + ab * k);
        // 플레이어는 세로로 긴 몸: 높이 차이는 키의 절반만큼 깎아 줌
        float up = Mathf.Max(0f, Mathf.Abs(away.y) - _playerBody.height * 0.5f + TouchRadius);
        float reach = radius + TouchRadius;
        if (up >= reach) return Vector3.zero;
        reach = Mathf.Sqrt(reach * reach - up * up);
        away.y = 0f;
        float distance = away.magnitude;
        if (distance >= reach) return Vector3.zero;
        Vector3 direction = distance > 0.05f ? away / distance : Vector3.Cross(Vector3.up, ab).normalized;
        return direction * (reach - distance);
    }

    // ───────────────────────── 준비 ─────────────────────────

    void FindJoints()
    {
        if (!model) return;
        // 쉬는 자세에서 머리는 모델의 +Z를 봄
        Quaternion inverse = Quaternion.Inverse(model.rotation);
        Transform head = null;
        // 메시 오브젝트도 이름이 head라서 뼈(자식이 있는 쪽)를 고름
        foreach (var t in model.GetComponentsInChildren<Transform>(true))
            if (t.name == "head" && t.childCount > 0) head = t;

        for (var t = head; t && _count < MaxJoints; t = NextBone(t))
        {
            _joints[_count] = t;
            _rest[_count] = inverse * t.rotation;
            _size[_count] = t.localScale;
            // 머리 뼈와 첫 몸 뼈는 같은 자리라 거리가 0
            _offset[_count] = _count == 0 ? 0f : _offset[_count - 1] + Vector3.Distance(_joints[_count - 1].position, t.position);
            _count++;
        }
        if (!head) return;
        _eye = head.Find("eye");
        if (!_eye) return;
        _eyeRest = inverse * _eye.rotation;
        _eyeScale = _eye.localScale;
    }

    static Transform NextBone(Transform bone)
    {
        foreach (Transform child in bone)
            if (child.name.StartsWith("body") || child.name == "tail") return child;
        return null;
    }

    void BuildColliders()
    {
        for (int i = 0; i < _colliders.Length && i < _count; i++)
        {
            // 첫 몸 마디는 머리와 같은 자리
            if (i > 0 && _offset[i] - _offset[i - 1] < 0.01f) continue;
            var go = new GameObject(i == 0 ? "HeadHit" : "BodyHit" + i);
            go.transform.SetParent(transform, false);
            var c = go.AddComponent<CapsuleCollider>();
            c.direction = 2;
            c.radius = i == 0 ? bodyRadius + 0.1f : bodyRadius;
            c.height = i == 0 ? 4f * scale : _offset[i] - _offset[i - 1] + bodyRadius * 1.6f;
            _colliders[i] = c;
        }
        if (_eye) Target.headTest = HitsEye;
    }

    /// <summary>총알이 입 안의 눈에 맞았는지. 머리 충돌체가 눈을 덮고 있어서, 머리에 맞은 총알의 길이
    /// 벌어진 입을 지나 눈에 닿는지로 봄 (옆 · 뒤에서 쏘면 살에 막힘)</summary>
    bool HitsEye(RaycastHit hit, Vector3 direction)
    {
        if (hit.collider != _colliders[0]) return false;
        Quaternion inverse = Quaternion.Inverse(_headFrame);
        Vector3 from = inverse * (hit.point - _points[0]), way = inverse * direction;
        if (way.z > -0.05f) return false; // 앞에서 들어온 총알만
        Vector3 mouth = from + way * ((MouthDepth - from.z) / way.z);
        if (new Vector2(mouth.x, mouth.y).sqrMagnitude > MouthRadius * MouthRadius) return false;
        Vector3 to = inverse * (EyeCenter - _points[0]) - mouth;
        return (to - way * Vector3.Dot(to, way)).sqrMagnitude <= eyeRadius * eyeRadius;
    }

    /// <summary>눈알의 가운데 (뼈는 눈 뒤쪽에 있음)</summary>
    public Vector3 EyeCenter => _eye.position + _eye.rotation * Quaternion.Inverse(_eyeRest) * Vector3.forward * (0.35f * scale);

    void OnDrawGizmosSelected()
    {
        if (!_eye) return;
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(EyeCenter, eyeRadius);
    }
}
