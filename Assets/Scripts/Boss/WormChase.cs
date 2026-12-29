using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 지렁이 보스의 이동. 플레이어 근처 아무 곳에나 마커를 만들고, 머리가 닿으면 플레이어 근처에 새 마커를 만들어 계속 쫓아다닙니다.
/// 마커마다 땅속과 땅 위를 번갈아 갑니다: 땅속으로 마커 밑까지 가서 뚫고 나옴 → 땅 위로 다음 마커까지 가서(뛰어넘거나 기어감) 파고듦.
/// 가끔은 돌진합니다: 플레이어와 떨어진 곳에서 솟아 노려보며 몸을 움츠렸다가(예고), 플레이어가 있던 곳을 바닥에 붙어 빠르게 뚫고 지나감.
/// 마커는 게임 화면에는 안 보이고 씬 뷰에서 기즈모로 보입니다. 몸에 닿은 피해는 WormBoss가 줍니다. 수치는 모두 임시 값입니다.
/// </summary>
[RequireComponent(typeof(WormBoss))]
public partial class WormChase : MonoBehaviour
{
    [Tooltip("싸움이 시작된 뒤 쫓아오기 전까지 서 있는 시간 (초)")]
    public float startDelay = 1.5f;

    [Header("Marker")]
    [Tooltip("마커와 플레이어 사이 거리 (m)")]
    public float markerMin = 3.5f;
    public float markerMax = 10f;
    [Tooltip("매우 어려움에서 솟을 자리를 플레이어 둘레 이 거리 안에서 고름 (엉뚱한 곳에서 솟지 않게)")]
    public float veryHardMarkerMax = 6f;
    [Tooltip("솟은 뒤 땅 위로 뛰어넘어 파고들 자리까지의 가장 짧은 거리 (m). 솟자마자 바로 찍지 않게")]
    public float leapMinDistance = 9f;
    [Tooltip("마커 사이의 가장 짧은 거리 (m). 몸이 꺾이지 않게")]
    public float markerSpacing = 11f;

    [Header("Speed (m/s)")]
    public float underSpeed = 26f;
    public float leapSpeed = 13f;
    [Tooltip("뛰어넘는 길이 이보다 길면 공중에 떠 있는 구간을 빠르게 (m, 임시 값). 솟을 때와 파고들 때 속도는 그대로")]
    [System.NonSerialized] public float leapFarLength = 26f;
    [Tooltip("먼 뛰어넘기의 공중 구간을 빠르게 하는 최대 배수 (1 = 끔, 임시 값)")]
    [System.NonSerialized] public float leapFarBoost = 2.8f;
    public float crawlSpeed = 10f;
    [Tooltip("기어가는 거리가 이보다 멀면 가운데 구간을 빠르게 (m, 임시 값). 멀리 달아난 플레이어가 바닥에 드러난 머리를 오래 쏘지 못하게")]
    [System.NonSerialized] public float crawlFarLength = 18f;
    [Tooltip("먼 기어가기의 가운데 구간을 빠르게 하는 최대 배수 (1 = 끔, 임시 값)")]
    [System.NonSerialized] public float crawlFarBoost = 2.8f;
    public float acceleration = 25f;

    [Header("뛰어넘기의 무게 (임시 값)")]
    [Tooltip("솟구치고 내리꽂히는 순간의 빠르기 (꼭대기와의 비율로 씀)")]
    public float leapFast = 1.45f;
    [Tooltip("꼭대기에서의 빠르기. leapFast와 같으면 예전처럼 일정한 속도")]
    public float leapSlowest = 0.42f;
    [Tooltip("뛰어넘는 데 걸리는 시간 = 일정한 속도일 때 × 이 값")]
    [Range(1f, 1.3f)] public float leapTime = 1.25f;

    [Header("Move")]
    [Tooltip("땅속으로 내려가는 깊이 (클수록 오래 숨음)")]
    public float diveDepth = 20f;
    [Tooltip("땅 위로 갈 때 뛰어넘지 않고 기어갈 확률 (마커가 충분히 멀 때)")]
    [Range(0f, 1f)] public float crawlChance = 0.5f;
    public float crawlSway = 2.2f;

    [Header("Charge (돌진)")]
    [Tooltip("돌진하고 나서 다음 돌진까지 적어도 이만큼은 평소처럼 솟아오름 (번)")]
    public int chargeRest = 2;
    [Tooltip("쉰 뒤에 솟아오를 때마다 돌진할 확률")]
    [Range(0f, 1f)] public float chargeChance = 0.6f;
    [Tooltip("돌진을 준비하며 솟는 자리와 플레이어 사이 거리 (m)")]
    public float chargeMin = 15f;
    public float chargeMax = 21f;
    [Tooltip("노려보며 움츠리는 예고 시간 (초). 피할 틈")]
    public float chargeWindup = 0.9f;
    public float chargeSpeed = 34f;
    [Tooltip("플레이어가 있던 곳을 지나 더 나아가는 거리 (m)")]
    public float chargePast = 11f;
    [Tooltip("돌진에 부딪힌 피해 = 평소 피해 × 이 값")]
    public float chargeStrike = 2f;

    [Header("돌진 페이크 (어려움 1번 · 매우 어려움 2번까지) · 매우 어려움 전용 따라오기")]
    [Tooltip("돌진할 때 페이크(앞으로 가는 척)를 섞을 확률")]
    [Range(0f, 1f)] public float feintChance = 0.5f;
    [Tooltip("첫 페이크 뒤 한 번 더 움츠렸다 튀는 척할 확률 (처음 페이크 확률은 feintChance)")]
    [Range(0f, 1f)] public float secondFeintChance = 0.25f;
    [Tooltip("두 번째 페이크 전에 다시 움츠리는 시간 (초)")]
    public float feintRetract = 0.3f;
    [Tooltip("페이크: 앞으로 튀어 나가는 척하는 시간 (초)")]
    public float feintLunge = 0.15f;
    [Tooltip("페이크: 움츠렸던 자리보다 더 앞으로 나가는 거리 (몸 크기 배수)")]
    public float feintForward = 2f;
    [Tooltip("페이크 뒤 실제로 돌진하기까지 굳어 있는 시간 (초)")]
    public float feintPause = 0.5f;
    [Tooltip("따라오는 구간에서 뛰어넘는 속도 배율 (1 = 평소, 낮을수록 느림)")]
    [Range(0.3f, 1f)] public float trackLegSpeed = 0.78f;
    [Tooltip("따라올 때 플레이어가 달리는 방향으로 이만큼(초) 앞을 노림 (0이면 지금 자리)")]
    public float trackLead = 0f;
    [Tooltip("따라오는 뛰어넘기가 플레이어 발밑이 아니라 이만큼(m) 앞(머리 쪽)에 파고듦")]
    public float trackStopShort = 5f;
    [Tooltip("따라오는 자리가 머리에서 이보다 가까우면 새로 정하지 않음 (나오자마자 바로 찍지 않게, m)")]
    public float trackMinDistance = 9f;
    [Tooltip("땅 위로 솟은 뒤, 파고들 자리가 플레이어를 따라올 확률 (솟기 전까지는 늘 기본 패턴과 같음)")]
    [Range(0f, 1f)] public float trackChance = 0.5f;
    [Tooltip("따라오다 멈추는 때: 파고들기 이만큼(초) 전부터는 자리가 고정 (피할 여유)")]
    public float emergeGrace = 0.4f;

    [Header("염산 뱉기 (보통 이상)")]
    [Tooltip("돌진 자리에서 돌진 대신 염산을 뱉을 확률 (나머지는 돌진 · 돌진 페이크)")]
    [Range(0f, 1f)] public float acidChance = 0.35f;
    [Tooltip("한 번에 뱉는 염산 수")]
    public int acidShots = 3;
    [Tooltip("목을 뒤로 젖혀 모으고 첫 염산을 뱉기까지 (초)")]
    public float acidGather = 0.5f;
    [Tooltip("염산 사이 간격 (초). 몸을 다시 젖혔다가 휘두르는 시간")]
    public float acidInterval = 0.7f;
    [Tooltip("염산이 직선으로 날아가는 속도 (m/s). 느릴수록 피하기 쉬움. 숙인 머리가 가까워 이보다 빠르면 보고 피할 틈이 없음")]
    public float acidSpeed = 28f;   // 임시 값
    [Tooltip("맞았을 때 바로 받는 피해 (× 난이도 보스 피해)")]
    public int acidDamage = 10;
    [Tooltip("중독 도트: 1초마다 이만큼 (× 난이도 보스 피해), 아래 시간 동안")]
    public int acidPoison = 4;
    public float acidPoisonTime = 5f;
    [Tooltip("염산 지름 (m)")]
    public float acidSize = 5.2f;
    [Tooltip("염산이 바닥에 맞은 자리에 웅덩이가 남는 시간 (초). 밟고 있으면 중독")]
    public float acidPuddleTime = 10f;
    [Tooltip("다 뱉은 뒤 땅으로 돌아가기 전에 멈추는 시간 (초)")]
    public float acidRecover = 0f;

    [Header("매우 어려움: 솟기 · 뛰어넘기 속도 배율")]
    [Tooltip("속도가 바뀔 때(뛰어넘기 ↔ 땅속) 따라잡는 가속 배율. 높을수록 패턴 사이에 느려지는 구간이 짧음")]
    public float veryHardAccel = 1.8f;
    [Tooltip("땅속으로 가서 빨간 원에서 솟기까지의 속도 배율 (1 = 평소, 낮을수록 느림 · 예고 시간이 길어짐)")]
    [Range(0.5f, 1f)] public float underSlow = 0.85f;
    [Tooltip("솟은 뒤 땅 위로 뛰어넘어 파고들기까지의 속도 배율")]
    [Range(0.5f, 1f)] public float leapSlow = 0.75f;

    [Header("땅속에서 솟을 자리 (플레이어 이동 예측)")]
    [Tooltip("땅속으로 가며 솟을 자리를 고를 때, 플레이어가 이만큼(초) 뒤에 있을 자리를 노림 (솟기까지 걸리는 시간 정도)")]
    public float markerLead = 1.1f;
    [Tooltip("예측으로 앞서 보는 거리의 한계 (m)")]
    public float maxLead = 9f;

    [Header("지진 충격파 (보통 이상)")]
    [Tooltip("패턴(땅속으로 들어간 횟수)이 이만큼 지나야 충격파가 나옴. 확률이 1이면 정확히 그 뒤에 한 번 나오고 다시 셈 (번)")]
    public int quakeRest = 8;
    [Tooltip("쉰 뒤에 땅속으로 들어갈 때마다 충격파를 칠 확률")]
    [Range(0f, 1f)] public float quakeChance = 1f;
    [Tooltip("연달아 퍼뜨리는 충격파 수")]
    public int quakeWaveCount = 5;
    [Tooltip("충격파 사이 간격 (초)")]
    public float quakeInterval = 1.19f;
    [Tooltip("솟기 전 땅이 흔들리는 시간 (초)")]
    public float quakeRumble = 0.7f;
    [Tooltip("소리를 지르기 시작하고 첫 충격파가 나가기까지 (초)")]
    public float quakeStart = 0.35f;
    [Tooltip("충격파가 퍼지는 속도 (m/s)")]
    public float quakeSpeed = 16.5f;
    [Tooltip("충격파가 사라지는 반지름 (m). 맵 전체를 덮는 크기로 맞추세요")]
    public float quakeRadius = 70f;
    [Tooltip("충격파 벽의 두께 · 높이 (m). 이보다 높이 점프해야 피함")]
    public float quakeWidth = 2.2f;
    public float quakeHeight = 1.15f;
    [Tooltip("충격파 때 솟는 높이 배율 (1 = 컷신과 같음). 천장에 닿지 않게 낮춤")]
    [Range(0.3f, 1f)] public float quakeRise = 0.75f;
    [Tooltip("충격파 피해 (× 난이도 보스 피해)")]
    public int quakeDamage = 18;
    [Tooltip("다 퍼뜨린 뒤 땅으로 돌아가기 전에 멈추는 시간 (초)")]
    public float quakeRecover = 0f;

    [Header("솟을 때 튀는 돌덩이 (돌진 · 염산)")]
    [Tooltip("땅에서 솟아오를 때 사방으로 튀는 돌덩이 수. 총으로 맞히면 부서지고 바닥에 닿으면 3초 뒤 사라짐")]
    public int rockCount = 7;


    [Header("Underground (땅속)")]
    [Tooltip("튀어나오기 몇 m 전부터 그 자리에 경고 원을 보여 줄지 (땅속 속도 26 m/s면 30 m ≈ 1.2초). 임시 값")]
    public float warnLead = 30f;

    public Vector3 Marker { get; private set; }
    public bool Chasing => _boss && _boss.Path != null;
    /// <summary>지금까지 닿은 마커 수</summary>
    public int MarkersReached { get; private set; }

    enum Act { Roam, ToCharge, ToQuake, Quake, Rear, Windup, Feint, Spit, Charge, Stunned,
        // 2페이즈 패턴 (Stunned 뒤에 둘 것)
        Turn, TurnWait, Coil, CoilHold, CoilLunge, Open, Retreat }
    /// <summary>지금 돌진(예고 포함)하는 중인지</summary>
    public bool Charging => _act == Act.Rear || _act == Act.Windup || _act == Act.Feint || _act == Act.Spit || _act == Act.Charge;

    /// <summary>돌진 · 염산 같은 특수 패턴 사이에 평소 솟기를 거치는 수 (매우 어려움은 하나 적게 = 특수 패턴 간격이 짧음)</summary>
    /// <summary>보스 체력이 절반 미만인지 (매우 어려움: 이때부터 땅 위 뛰어넘기가 모두 플레이어를 따라옴)</summary>
    bool LowHealth => _boss && _boss.Target && _boss.Target.maxHealth > 0 && _boss.Target.Health * 2 < _boss.Target.maxHealth;
    int ChargeRest => Difficulty.VeryHard ? Mathf.Max(0, chargeRest - 1) : chargeRest;

    float S => _boss.scale;            // 몸 크기 배율
    float PullBack => 2.2f * S;       // 움츠리며 물러나는 길이
    const float ChargeAcceleration = 110f;
    float MouthLength => 2.7f * S;    // 머리 뼈에서 입 끝까지
    float CrawlHeight => 1.75f * S;
    const float CrawlMinDistance = 18f;

    /// <summary>길이 땅을 뚫는 자리</summary>
    class Crossing
    {
        public float at;
        public Vector3 point;
        public WormHole.Ring ring;
        public bool open;
        public bool emerges; // 머리가 땅속에서 뚫고 나오는 자리
        public bool warned;  // 예고 소리를 냈는지
        public float rubbedAt; // 몸이 구멍 둘레를 긁은 것을 여기까지 셈함
    }

    readonly List<Crossing> _crossings = new List<Crossing>();
    readonly RaycastHit[] _hits = new RaycastHit[16];
    readonly Collider[] _overlaps = new Collider[16];

    WormBoss _boss;
    BossTarget _target;
    WormHole _hole;
    WormBurrow _burrow;
    Transform _player;
    /// <summary>보스가 노리는 자리: 환영 분신이 있으면 분신, 없으면 플레이어</summary>
    /// <summary>지렁이가 노리는 자리. 시간 정지 중과 풀린 직후에는 정지 전의 자리</summary>
    Vector3 Focus => AimAt(PhantomDecoy.FocusOr(_player.position));
    /// <summary>시간 정지로 조준이 끊겼으면 붙잡아 둔 자리, 아니면 target</summary>
    public Vector3 AimAt(Vector3 target) => _aimLocked ? _aimLockAt : target;

    [Tooltip("시간 정지가 풀린 뒤 플레이어를 다시 노리기까지 (초, 임시 값)")]
    [System.NonSerialized] public float timeStopBlind = 2f;
    bool _aimLocked;
    Vector3 _aimLockAt;
    float _aimLockUntil;

    // 시간을 멈추면 그때 자리를 붙잡아 두고, 풀린 뒤 timeStopBlind초 동안(뱉던 염산은 끝까지) 그 자리를 노림
    void UpdateAimLock()
    {
        if (TimeStop.Active)
        {
            if (!_aimLocked) { _aimLockAt = Focus; _aimLocked = true; }
            _aimLockUntil = Time.time + timeStopBlind;
        }
        else if (_aimLocked && Time.time >= _aimLockUntil && _act != Act.Spit)
        {
            _aimLocked = false;
            _focusTrail.Clear();   // 붙잡았던 자리에서 튄 것을 달린 속도로 잘못 재지 않게
        }
    }
    float _waited, _speed, _legSpeed, _dustTime;
    bool _under;
    Act _act;
    int _rested;       // 마지막 돌진 뒤 평소처럼 솟아오른 수
    float _windup, _windupAt;
    bool _passed;      // 돌진하는 머리가 플레이어를 지나쳤는지
    bool _feint;       // 이번 돌진에 페이크를 섞는지
    bool _quakeBurst, _quakeRoar;
    float _ripple;
    Vector3 _homePos;  // 맵 한가운데 (처음 서 있던 자리)
    int _sinceQuake;
    float _quakeTime;
    int _quakeDone;
    bool _acid;        // 이번에는 돌진 대신 염산을 뱉는지
    float _spitTime;
    int _spitDone;
    float _feintTime, _feintFrom, _retarget;
    bool _leaping;     // 이번 땅 위 구간이 무게를 싣고 뛰어넘는(내리꽂는) 구간인지
    float _leapTop, _leapGain; // 꼭대기 높이(땅에서 입까지), 걸리는 시간을 맞추는 속도 배율
    bool _trackLeg;    // 이번 땅 위 구간에서 파고들 자리가 플레이어를 따라오는지

    void Awake()
    {
        _boss = GetComponent<WormBoss>();
        _hole = GetComponent<WormHole>();
        _burrow = GetComponent<WormBurrow>();
        if (!_burrow) _burrow = gameObject.AddComponent<WormBurrow>();
        if (_boss && _boss.Target) _boss.Target.bulletImmune = () => _act == Act.Quake;
        var player = FindFirstObjectByType<SimplePlayerMover>();
        if (player) _player = player.transform;
        _target = GetComponent<BossTarget>();
    }

    void OnEnable()
    {
        if (_target) { _target.Restored += ResetPattern; _target.HeadShot += OnHeadShot; }
    }

    void OnDisable()
    {
        if (_target) { _target.Restored -= ResetPattern; _target.HeadShot -= OnHeadShot; }
    }

    /// <summary>새 게임 · 불러오기 · 다시 도전 · 부활: 하던 패턴(충격파 · 염산 · 돌진 · 땅속 이동)을 모두 버리고 처음 상태로 (그대로면 서 있는 채 충격파가 이어져 시작하자마자 나옴)</summary>
    void ResetPattern()
    {
        _act = Act.Roam;
        _surfacing = false;
        _under = false;
        _rested = 0;
        _sinceQuake = 0;
        _quakeTime = 0f;
        _quakeDone = 0;
        _quakeBurst = _quakeRoar = false;
        _acid = _feint = false;
        _trackLeg = false;
        _leaping = false;
        _spitTime = 0f;
        _spitDone = 0;
        _waited = 0f;
        _speed = 0f;
        _crossings.Clear();
        ResetPhase2();
        _aimLocked = false;
        if (_boss) { _boss.keepStun = false; _boss.roar = 0f; }
    }

    // WormBoss.LateUpdate가 몸을 놓기 전에 머리를 움직임
    void Update()
    {
        if (_player) UpdateAimLock();
        float dt = Time.deltaTime * _boss.Target.SpeedScale * TimeStop.WorldScale * Difficulty.BossSpeed;   // 난이도: 쉬움은 느리게, 어려움은 빠르게   // 둔화면 느리게, 경직이면 멈춤
        if (!_player || dt <= 0f || GameMenu.IsOpen || _boss.Target.IsDead) return;
        RecordFocus();
        UpdateCoilExtras();
        if (TestPhase2Pressed()) return;
        // 매우 어려움: 솟기까지(땅속)와 솟은 뒤 뛰어넘기를 조금 느리게 해 슬라이딩으로 피할 틈을 늘림
        if (Difficulty.VeryHard && _act == Act.Roam && !_under) dt *= leapSlow;   // 땅속 이동은 어려움과 같은 속도

        if (!Chasing && _act == Act.Quake)
        {
            Quake(Time.deltaTime * TimeStop.WorldScale);   // 첫 컷신의 서 있는 동작을 쓰므로 길을 따라가지 않는 상태
            return;
        }
        if (!Chasing)
        {
            // 서 있는 자세로 되돌려지면(새 게임 · 불러오기) 여기서 다시 시작
            _crossings.Clear();
            _waited += dt;
            if (_waited < startDelay) return;
            Begin();
        }

        // 기절: 그 자리에 누워 멈춤. 깨어나면 다시 쫓음
        if (_boss.Stunned)
        {
            if (_act != Act.Stunned) LieDown();
            UpdateCrossings(dt);
            return;
        }
        if (_act == Act.Stunned)
        {
            _act = Act.Roam;
            KeepCrossings();
            Resume();
        }
        if (!_boss.StunFull) _surfacing = false;
        else if (!_surfacing && (_act == Act.Roam || _act == Act.ToCharge || _act == Act.ToQuake)
                 && _boss.HeadPosition.y <= transform.position.y + _boss.bodyRadius) SurfaceForStun();
        // 체력이 절반 아래인데 아직 땅속에서 다음 공격을 하러 가는 중이면: 그 공격은 버리고 2페이즈로
        if (EnragePending && !_boss.StunFull && (_act == Act.ToCharge || _act == Act.ToQuake)
            && _boss.HeadPosition.y < transform.position.y - 1f) StartEnrageBurrow();
        if (_act == Act.Rear) RearUp(dt);
        else if (_act == Act.Windup) Windup(dt);
        else if (_act == Act.Feint) Feint(dt);
        else if (_act == Act.Spit) Spit(dt);
        else if (_act == Act.Quake) Quake(dt);
        else if (PatternTick(dt)) { }
        else
        {
            if (_leaping && _act == Act.Roam && !_under) _speed = Mathf.MoveTowards(_speed, LeapSpeed(_boss.headAt + MouthLength), LeapAcceleration * dt);
            else if (_crawlBoost > 1f && _act == Act.Roam && !_under) _speed = Mathf.MoveTowards(_speed, CrawlSpeed(_boss.headAt + MouthLength), LeapAcceleration * dt);
            else _speed = Mathf.MoveTowards(_speed, _legSpeed, (_act == Act.Charge ? ChargeAcceleration : acceleration * (Difficulty.VeryHard ? veryHardAccel : 1f)) * dt);
            _boss.headAt += _speed * dt;
            // 입이 마커에 닿으면 새 마커
            if (_boss.Path.End - _boss.headAt <= MouthLength + 0.5f) ReachMarker();
        }
        // 지진 충격파처럼 길을 버리고 서 있는 동작으로 넘어갔으면 이 프레임은 여기서 끝
        if (!Chasing) return;
        _boss.stare = Mathf.MoveTowards(_boss.stare, _act == Act.Rear || _act == Act.Windup || _act == Act.Feint || _act == Act.Spit || _act == Act.Quake || _act > Act.Stunned ? 1f : 0f, dt * 4f);
        if (_act != Act.Windup && _act != Act.Spit && _act != Act.Quake && _act <= Act.Stunned) _boss.roar = Mathf.MoveTowards(_boss.roar, 0f, dt * 3f);

        FeelWeight(dt);
        TrackPlayer(dt);
        UpdateCrossings(dt);
        TrailDust(dt);
        ShakeCamera();
        MoveSound();
        _boss.Path.Forget(_boss.headAt - _boss.BodyLength - 3f);
    }

    void Begin()
    {
        _waited = 0f;
        _speed = 0f;
        MarkersReached = 0;
        _act = Act.Roam;
        _rested = 0;
        _sinceQuake = 0;
        _homePos = transform.position;
        _boss.StartPath(out float groundAt);
        _crossings.Clear();
        _crossings.Add(new Crossing { at = groundAt, point = transform.position, ring = _hole.Home, open = true });

        // 서 있던 높이에서 첫 마커로 내리꽂음
        _under = false;
        _legSpeed = leapSpeed;
        Marker = PickMarker(_boss.HeadPosition, true);
        _boss.Path.CurveTo(Marker, Arrive(_boss.HeadPosition, Marker, -1f), 4f, 6f);
        AddCrossing();
        BeginLeap(1f);
    }

    // ───────────────────────── 무게 ─────────────────────────

    const float LeapAcceleration = 60f;

    /// <summary>
    /// 지금부터 길 끝까지를 무게를 싣고 감: 높이 오를수록 느려지고 떨어지며 빨라짐 (던진 돌처럼 높이로 속도가 정해짐).
    /// 걸리는 시간은 일정한 속도(_legSpeed)로 갈 때(들어온 속도에서 줄이는 구간 포함)의 time배가 되게 맞춤
    /// </summary>
    void BeginLeap(float time)
    {
        _leaping = true;
        _leapGain = 1f;
        float from = _boss.headAt + MouthLength, to = _boss.Path.End;
        _leapTop = TopOf(from, to);
        _leapFrom = from;
        _leapBoost = Mathf.Clamp((to - from) / leapFarLength, 1f, leapFarBoost);
        const float Step = 0.5f;
        float spent = 0f, length = 0f;
        for (float at = from; at < to; at += Step)
        {
            spent += Step / LeapShape(at);
            length += Step;
        }
        if (length <= 0f) return;
        // 예전처럼 _legSpeed로 곧바로 맞춰 갔을 때 걸릴 시간
        float slow = acceleration * (Difficulty.VeryHard ? veryHardAccel : 1f);
        float change = Mathf.Abs(_speed - _legSpeed) / slow, covered = change * (_speed + _legSpeed) * 0.5f;
        float steady = covered < length ? change + (length - covered) / _legSpeed : length / Mathf.Max(1f, (_speed + _legSpeed) * 0.5f);
        _leapGain = spent / (_legSpeed * steady * Mathf.Max(0.1f, time));
    }

    float TopOf(float from, float to)
    {
        float top = 1f;
        for (float at = from; at < to; at += 0.5f) top = Mathf.Max(top, _boss.Path.Position(at).y - transform.position.y);
        return top;
    }

    /// <summary>높이에 따른 빠르기: 운동 에너지가 높이만큼 줄어듦</summary>
    float LeapShape(float at)
    {
        float high = Mathf.Clamp01((_boss.Path.Position(at).y - transform.position.y) / _leapTop);
        return Mathf.Sqrt(Mathf.Lerp(leapFast * leapFast, leapSlowest * leapSlowest, high));
    }

    float _leapBoost = 1f, _leapFrom;   // 먼 뛰어넘기에서 가운데 구간에 곱하는 배수, 뛰기 시작한 곳
    const float LeapEdge = 10f;

    float LeapSpeed(float at)
    {
        return _legSpeed * _leapGain * LeapShape(at) * Mathf.Lerp(1f, _leapBoost, Middle(at, _leapFrom));
    }

    /// <summary>솟을 때와 파고들 때(양 끝 LeapEdge m)는 0, 그 사이는 1</summary>
    float Middle(float at, float from) => Mathf.Clamp01(Mathf.Min(at - from, _boss.Path.End - at) / LeapEdge);

    float _crawlBoost = 1f, _crawlFrom; // 먼 기어가기에서 가운데 구간에 곱하는 배수 (1이면 늘 crawlSpeed), 기어가기 시작한 곳

    float CrawlSpeed(float at) => crawlSpeed * Mathf.Lerp(1f, _crawlBoost, Middle(at, _crawlFrom));

    /// <summary>몸에 무게를 얼마나 실을지: 뛰어넘고 파고들 때는 쏠림 · 출렁임, 솟아 노려볼 때는 버티기. 기어가기 · 돌진은 예전 그대로</summary>
    void FeelWeight(float dt)
    {
        bool crawling = !_under && !_leaping;
        bool roaming = _act == Act.ToCharge || _act == Act.ToQuake || (_act == Act.Roam && !crawling);
        // 솟아서 노려보는 동안: 목을 둥글게 숙임 (2페이즈에서 염산 뒤에 돌진으로 이어지는 틈까지)
        bool rearing = _act == Act.Rear || _act == Act.Windup || _act == Act.Feint || _act == Act.Spit
            || (_act == Act.TurnWait && _pattern == Pattern.TripleAcid);
        // 돌진으로 튀어 나갈 때는 반만큼 천천히 폄: 바로 펴면 숙였던 머리가 위로 치솟았다가 내려옴
        _boss.weight.arch = Mathf.MoveTowards(_boss.weight.arch, rearing ? 1f : 0f, dt * (_act == Act.Charge ? 2f : 4f));
        _boss.sway = roaming || _act == Act.Rear ? 1f : 0f;
        _boss.brace = _act == Act.Windup || _act == Act.Spit || _act == Act.TurnWait || _act == Act.CoilHold ? 1f
            : _act == Act.Feint ? 0.4f
            : _act == Act.Rear && _boss.Path.End - _boss.headAt < 1.5f * S ? 1f : 0f;
    }

    void ReachMarker()
    {
        if (_act == Act.Charge && _pattern == Pattern.TripleAcid) _pattern = Pattern.None;
        if (_act == Act.Charge && _pattern == Pattern.DoubleCharge)
        {
            if (_left > 0) { EndFirstCharge(); return; }
            _pattern = Pattern.None;
        }
        MarkersReached++;
        Vector3 from = Marker;
        _under = !_under;
        _boss.strike = 1f;
        if (_act == Act.ToCharge)
        {
            // 땅을 뚫고 솟는 순간 큼지막한 돌덩이가 사방으로 튀어 올랐다가 떨어짐 (돌진 · 돌진 페이크 · 염산 공통)
            BossRock.Burst(from, rockCount, S, _hole);
            if (_pattern != Pattern.None) RearPattern(from);
            else Rear(from);
            return;
        }
        if (_act == Act.ToQuake)
        {
            // 경직 게이지가 가득 차 있으면 충격파를 치지 않고 평소처럼 솟음 (숨은 채 끊기면 투명해져 맞지 않던 문제)
            if (!_boss.StunFull)
            {
                StartQuake();        // 맵 한가운데에서 첫 컷신처럼 솟아 소리를 지름
                return;
            }
            _act = Act.Roam;
        }
        _act = Act.Roam;
        _trackLeg = false;
        _leaping = false;
        _crawlBoost = 1f;
        if (_under && EnragePending && !_boss.StunFull)
        {
            StartEnrageBurrow();
            return;
        }
        else if (_under && _phase2 && _rested >= patternRest && !_boss.StunFull)
        {
            StartPattern();
            return;
        }
        else if (_under && Difficulty.SpecialPatterns && _sinceQuake >= quakeRest && Random.value < quakeChance)
        {
            _act = Act.ToQuake;
            _sinceQuake = 0;
            Marker = Ground(_homePos);
        }
        else if (_under && _rested >= ChargeRest && Random.value < chargeChance && PickChargeStart(from, out Vector3 start))
        {
            _act = Act.ToCharge;
            _sinceQuake++;
            _rested = 0;
            Marker = start;
        }
        else
        {
            if (_under) { _rested++; _sinceQuake++; }
            Marker = PickMarker(from, !_under);
        }
        if (_under) Dig();
        else
        {
            SurfaceTo(from);
            // 매우 어려움: 뛰어넘는 구간이면 가끔 파고들 자리가 플레이어를 따라옴 (기어가는 구간은 제외)
            _trackLeg = Difficulty.VeryHard && _act == Act.Roam && Mathf.Approximately(_legSpeed, leapSpeed) && Random.value < trackChance;
            if (_trackLeg) _legSpeed = leapSpeed * trackLegSpeed;
            if (!Mathf.Approximately(_legSpeed, crawlSpeed)) BeginLeap(leapTime);
        }
        AddCrossing();
    }

    bool _surfacing; // 경직 게이지가 차서 쓰러지려고 솟는 중

    /// <summary>땅속에서 경직 게이지가 가득 차면: 가던 길을 버리고 바로 위로 뚫고 나옴 (나오면 WormBoss가 쓰러뜨림)</summary>
    void SurfaceForStun()
    {
        _surfacing = true;
        _act = Act.Roam;
        _trackLeg = false;
        _crawlBoost = 1f;
        var path = _boss.Path;
        path.Cut(_boss.headAt);
        for (int i = _crossings.Count - 1; i >= 0; i--)
        {
            if (_crossings[i].open) continue;
            if (_crossings[i].ring != null) _hole.Close(_crossings[i].ring);
            _crossings.RemoveAt(i);
        }
        Marker = Ground(path.EndPoint + Flat(path.EndDirection) * 3f * S);
        path.CurveTo(Marker, Vector3.up, 2f * S, 2f * S);
        _under = true; // 솟아 나오는 구멍으로 표시
        AddCrossing();
        _under = false;
        path.CurveTo(Marker + Vector3.up * (6f * S), Vector3.up, 2f * S, 2f * S);
        _boss.stunRise = 2f * S; // 머리만 살짝 나온 채 쓰러지지 않게 더 솟은 뒤 쓰러짐
        _legSpeed = underSpeed;
        _speed = Mathf.Max(_speed, underSpeed);
    }

    // ───────────────────────── 기절 ─────────────────────────

    /// <summary>기절에서 깨어나 다시 쫓기 시작: 누운 자리에서 먼저 고개를 들고 첫 마커로 내리꽂음</summary>
    void Resume()
    {
        if (_untangle)
        {
            _untangle = false;
            _under = false;
            StartRetreat(Flat(_boss.Path.EndDirection));
            return;
        }
        _act = Act.Roam;
        _under = false;
        _rested = 0;
        _speed = 0f;
        _legSpeed = leapSpeed;
        var path = _boss.Path;
        Vector3 dir = Flat(path.EndDirection);
        path.CurveTo(Ground(path.EndPoint + dir * 2f * S) + Vector3.up * (4.5f * S), (dir + Vector3.up * 1.2f).normalized, 1.5f * S, 2f * S);
        Marker = PickMarker(_boss.HeadPosition, true);
        path.CurveTo(Marker, Arrive(path.EndPoint, Marker, -1f), 4f * S, 6f * S);
        AddCrossing();
        BeginLeap(1f);
    }

    /// <summary>기절해 쓰러짐: 가던 길과 아직 안 닿은 구멍을 버림</summary>
    void LieDown()
    {
        _untangle |= _pattern == Pattern.Coil || _act == Act.Retreat;
        _act = Act.Stunned;
        _lainAt = _boss.headAt;
        _pattern = Pattern.None;
        ClearMarks();
        _boss.strike = 1f;
        _speed = 0f;
        _under = false;
        _boss.Path.Cut(_boss.headAt);
        for (int i = _crossings.Count - 1; i >= 0; i--)
        {
            if (_crossings[i].open) continue;
            if (_crossings[i].ring != null) _hole.Close(_crossings[i].ring);
            _crossings.RemoveAt(i);
        }
    }

    float _lainAt; // 쓰러질 때 머리가 있던 거리

    /// <summary>깨어나면 길을 처음부터 다시 만들어 거리도 새로 셈: 몸이 꽂혀 있는 구멍의 자리를 새 길의 거리로 옮김 (그대로 두면 꼬리가 지나간 것을 몰라 구멍이 메워지지 않음)</summary>
    void KeepCrossings()
    {
        float moved = _boss.headAt - _lainAt;
        foreach (var c in _crossings)
        {
            c.at += moved;
            c.rubbedAt = _boss.headAt;
        }
    }

    // ───────────────────────── 돌진 ─────────────────────────

    /// <summary>플레이어와 떨어져 있고, 사이에 기둥이나 벽이 없는 바닥</summary>
    bool PickChargeStart(Vector3 from, out Vector3 start)
    {
        Vector3 player = Ground(Focus);
        start = player;
        float best = float.NegativeInfinity;
        for (int i = 0; i < 40; i++)
        {
            Vector3 offset = Quaternion.Euler(0f, Random.value * 360f, 0f) * Vector3.forward * Random.Range(chargeMin, chargeMax);
            if (!FindGround(player + offset, out Vector3 point) || NearWall(point)) continue;
            // 플레이어 바로 옆의 기둥은 괜찮음: 그 앞에서 파고듦
            Vector3 near = player + (point - player).normalized * 4f;
            if (Blocked(point + Vector3.up * 2.4f, near + Vector3.up * 2.4f, 1.8f)) continue;
            Vector3 flat = point - from;
            flat.y = 0f;
            float score = Mathf.Min(flat.magnitude - markerSpacing, 0f);
            if (score > best) { best = score; start = point; }
            if (score >= 0f) break;
        }
        return best > -4f;
    }

    // 솟아서 머리를 두는 자리 (크기 배율 1 기준 m, 임시 값): 플레이어 앞 RearKeep에서 멈추고 RearHigh만큼 솟음.
    // 더 다가가거나 더 높으면 머리가 플레이어 머리 위로 가서, 입(그 안의 눈)이 플레이어가 아니라 앞쪽 허공을 봄
    const float RearKeep = 3.5f, RearHigh = 6f;

    /// <summary>구멍에서 솟아 머리를 플레이어 쪽으로 듦</summary>
    void Rear(Vector3 from)
    {
        _act = Act.Rear;
        _acid = Difficulty.SpecialPatterns && Random.value < acidChance;
        _feint = !_acid && Difficulty.MaxFeints > 0 && Random.value < feintChance;
        Vector3 toward = Flat(Focus - from);
        // 플레이어가 가까우면 앞으로 덜 내밂: 머리가 플레이어를 지나쳐 솟으면 돌진이 뒤로 꺾여 바로 땅에 찍힘
        Vector3 gap = Focus - from;
        gap.y = 0f;
        float reach = Mathf.Clamp(gap.magnitude - RearKeep * S, 0f, 4.5f * S);
        _boss.Path.CurveTo(from + Vector3.up * (RearHigh * S) + toward * reach, toward - Vector3.up * 0.5f, 5f * S, 4f * S);
    }

    void RearUp(float dt)
    {
        CameraEffects.Current?.Windup(0.4f); // 솟아 노려볼 때부터 조여듦
        float left = _boss.Path.End - _boss.headAt;
        _speed = Mathf.Min(_speed, Mathf.Sqrt(2f * 40f * Mathf.Max(0f, left)) + 0.5f); // 다 솟으면 멈춤
        _boss.headAt += Mathf.Min(left, _speed * dt);
        if (_boss.Path.End - _boss.headAt > 0.05f) return;
        _act = Act.Windup;
        _boss.Voice("Boss_Growl");
        _windup = 0f;
        _windupAt = _boss.headAt;
        _speed = 0f;
    }

    /// <summary>예고: 노려보며 몸을 천천히 움츠림</summary>
    void Windup(float dt)
    {
        _windup += dt;
        float k = Mathf.Clamp01(_windup / Mathf.Max(0.01f, chargeWindup));
        _boss.headAt = _windupAt - PullBack * Mathf.SmoothStep(0f, 1f, k);
        _boss.roar = Mathf.Min(1f, k * 2f);
        CameraEffects.Current?.Windup(Mathf.Lerp(0.4f, 1f, k));
        _dustTime += dt;
        if (_dustTime >= 0.06f && _crossings.Count > 0)
        {
            _dustTime = 0f;
            var hole = _crossings[_crossings.Count - 1].ring;
            if (hole != null) _hole.Rub(hole, 0.9f); // 움츠리며 떠는 몸이 흙을 긁음
        }
        if (k >= 1f)
        {
            if (_acid) StartSpit();
            else if (_feint) StartFeint();
            else StartCharge();
        }
    }

    /// <summary>페이크: 움츠렸다가 앞으로 튀어 나가는 척하고 멈춤. 잠깐 뒤에 (가끔 한 번 더 움츠렸다 튀는 척한 뒤) 그때 플레이어 위치로 진짜 돌진</summary>
    void StartFeint()
    {
        _act = Act.Feint;
        _feintCount = 1;
        // 움츠렸던 자리를 넘어 플레이어 쪽으로 더 나아가는 길을 이음 (두 번째 페이크도 같은 자리까지)
        Vector3 end = _boss.Path.EndPoint;
        _boss.Path.LineTo(end + Flat(Focus - end) * (feintForward * S));
        BeginLunge();
        CameraEffects.Current?.Slam(0.3f);
    }

    // 0 = 앞으로 튀는 척, 1 = 멈춰 굳음, 2 = (두 번째 페이크 전) 다시 움츠림
    int _feintPhase, _feintCount;

    void BeginLunge()
    {
        _feintPhase = 0;
        _feintTime = 0f;
        _feintFrom = _boss.headAt;
        Sfx.Stop("Boss_Growl", 0.06f);
        _boss.Voice("Boss_Feint");
    }

    void Feint(float dt)
    {
        _feintTime += dt;
        float end = _boss.Path.End;
        if (_feintPhase == 0)
        {
            float k = Mathf.Clamp01(_feintTime / Mathf.Max(0.01f, feintLunge));
            _boss.headAt = Mathf.Lerp(_feintFrom, end, Mathf.SmoothStep(0f, 1f, k));
            _boss.roar = Mathf.Max(0f, 1f - k);
            if (k >= 1f) { _feintPhase = 1; _feintTime = 0f; }
        }
        else if (_feintPhase == 1)
        {
            _boss.headAt = end;
            if (_feintTime < feintPause) return;
            if (_feintCount < MaxFeints && Random.value < secondFeintChance)
            {
                // 한 번 더: 다시 움츠렸다가 튀는 척
                _feintCount++;
                _feintPhase = 2;
                _feintTime = 0f;
                _feintFrom = _boss.headAt;
            }
            else StartCharge();
        }
        else
        {
            float k = Mathf.Clamp01(_feintTime / Mathf.Max(0.01f, feintRetract));
            _boss.headAt = Mathf.Lerp(_feintFrom, _windupAt - PullBack, Mathf.SmoothStep(0f, 1f, k));
            _boss.roar = Mathf.Min(1f, k * 2f);
            if (k >= 1f)
            {
                BeginLunge();
                CameraEffects.Current?.Slam(0.3f);
            }
        }
    }

    /// <summary>염산: 몸을 뒤로 젖혀 모았다가 앞으로 휘두르며 한 발씩 뱉고, 마지막에 휘두른 힘으로 그대로 땅에 파고들어 다음 길을 이음</summary>
    void StartSpit()
    {
        _act = Act.Spit;
        _spitTime = 0f;
        _spitDone = 0;
    }

    void Spit(float dt)
    {
        _spitTime += dt;
        int shots = Mathf.Max(1, acidShots);
        _boss.weight.Spit(_spitTime, acidGather, acidInterval, shots);
        // 몸을 휘두르는 만큼 구멍에서도 조금 끌려 나왔다가 들어감
        float lash = WormWeight.Lash(_spitTime, acidGather, acidInterval, shots);
        _boss.headAt = _windupAt - PullBack + PullBack * 0.25f * lash;
        // 모을 때는 입을 다물고, 뱉으며 벌림
        _boss.roar = Mathf.MoveTowards(_boss.roar, lash > -0.4f && _spitDone + (lash > 0f ? 1 : 0) > 0 ? 1f : 0.25f, dt * (lash > 0f ? 14f : 4f));
        if (_spitDone < shots && _spitTime >= acidGather + _spitDone * acidInterval)
        {
            if (_spitDone == 0) Sfx.Stop("Boss_Growl", 0.06f);
            _spitDone++;
            FireAcid(_spitDone == shots);
        }
        if (_spitDone >= shots && _spitTime >= acidGather + (shots - 1) * acidInterval + acidRecover)
        {
            if (_pattern == Pattern.TripleAcid) ChainCharge();
            else StartDive();
        }
    }

    /// <summary>
    /// 지진 충격파: 맵 한가운데(처음 서 있던 자리)에서 첫 컷신의 등장 동작(땅 흔들림 → 솟구침 → 소리지름)을 그대로 쓰고,
    /// 소리를 지르는 동안 충격파가 맵 전체로 원을 그리며 퍼짐 (점프로만 피함). 끝나면 서 있는 자세에서 다시 쫓아다님.
    /// </summary>
    void StartQuake()
    {
        _act = Act.Quake;
        _quakeTime = 0f;
        _quakeDone = 0;
        _quakeBurst = _quakeRoar = false;
        _enraging = EnragePending;
        _pattern = Pattern.None;
        ClearMarks();
        _speed = 0f;
        _crossings.Clear();
        _boss.keepStun = true;   // 숨어도 경직 게이지는 그대로 두고 계속 채움
        _boss.Hide(true);   // 길을 버리고 서 있는 동작으로 넘어감 (땅속에 숨음)
    }

    void Quake(float dt)
    {
        // 경직 게이지가 가득 차면 패턴이 끊기고 쓰러짐 (길로 돌아가면 머리가 땅 위라 곧바로 기절)
        if (_quakeBurst && !_enraging && _boss.StunFull)   // 아직 숨어 있는 동안(솟기 전)에는 끊지 않음: 숨은 채 끊기면 투명해져 맞지 않음
        {
            _boss.roar = 0f;
            DiveHome();
            return;
        }
        _quakeTime += dt;
        if (_quakeTime < quakeRumble)
        {
            float k = _quakeTime / quakeRumble;
            _boss.Rumble(k);
            CameraEffects.Current?.Rumble(_homePos, k);
            return;
        }
        if (!_quakeBurst)
        {
            _quakeBurst = true;
            _boss.BurstOut();
            CameraEffects.Current?.Quake(_homePos, 1f);
        }

        // 첫 컷신과 같은 솟구침: 길게 솟았다가 몸을 낮추며 자리를 잡음
        float t = _quakeTime - quakeRumble;
        float full = _boss.standLength * quakeRise;
        float peak = Mathf.Min(full * 1.15f, full + 2.5f);
        _boss.extension = t < 0.75f
            ? Mathf.Lerp(_boss.HiddenLength, peak, 1f - Mathf.Pow(1f - t / 0.75f, 2.5f))
            : Mathf.Lerp(peak, full, Mathf.SmoothStep(0f, 1f, (t - 0.75f) / 1.3f));
        _boss.spin = 300f * Mathf.Pow(1f - Mathf.Clamp01(t / 1.5f), 2f);
        _boss.curl = Mathf.SmoothStep(0f, 1f, (t - 0.8f) / 1.5f);

        // 자리를 잡은 뒤 소리를 지르는 동안 충격파
        int waves = Mathf.Max(1, quakeWaveCount - Difficulty.QuakeWaveCut);
        float roarStart = 1.9f;
        float firstWave = roarStart + quakeStart;
        if (_enraging) waves = 0;   // 2페이즈 시작에는 충격파 없이 소리만 지름
        float lastWave = firstWave + (waves - 1) * quakeInterval;
        float roarEnd = _enraging ? roarStart + enrageRoar : lastWave + 0.6f;
        if (!_quakeRoar && t >= roarStart)
        {
            _quakeRoar = true;
            _boss.Voice("Boss_RoarLong");
        }
        if (_enraging && _quakeRoar) Refill(dt);
        _boss.roar = Mathf.InverseLerp(roarStart, roarStart + 0.18f, t) * (1f - Mathf.InverseLerp(roarEnd - 0.35f, roarEnd, t));
        // 소리지르는 동안 입 앞에 퍼지는 붓 자국
        _ripple -= dt;
        if (_boss.roar > 0.5f && _ripple <= 0f)
        {
            _ripple = 0.13f;
            ShockwaveFx.Roar(_boss.MouthPoint, _boss.MouthForward, S);
        }
        while (_quakeDone < waves && t >= firstWave + _quakeDone * quakeInterval)
        {
            _quakeDone++;
            Debug.Log($"[충격파] {_quakeDone}/{waves}번째 충격파");
            Shockwave.Spawn(_homePos, quakeSpeed * Difficulty.HazardSpeed, quakeRadius, quakeWidth, quakeHeight,
                Mathf.Max(1, Mathf.RoundToInt(quakeDamage * Difficulty.BossDamage)), _player);
            CameraEffects.Current?.Slam(1f);
            _hole.Dust(6, 5f * S, 1.5f, 3f, _homePos, _hole.radius * S);
        }
        if (t >= roarEnd + quakeRecover)
        {
            // 서 있는 자세에서 다시 쫓기 시작 (싸움이 시작될 때와 같음)
            _boss.roar = 0f;
            if (_enraging) FinishEnrage();
            DiveHome();
        }
    }

    /// <summary>충격파가 끝나면 서 있던 자리 바로 아래 땅으로 곧장 파고들어 다음 패턴으로 이어감 (멀리 있는 플레이어 쪽으로 공중에서 미끄러지지 않게)</summary>
    void DiveHome()
    {
        _boss.keepStun = false;
        _waited = 0f;
        _speed = 0f;
        MarkersReached = 0;
        _act = Act.Roam;
        _rested = 0;
        _sinceQuake = 0;
        _trackLeg = false;
        _boss.StartPath(out float groundAt);
        _crossings.Clear();
        _crossings.Add(new Crossing { at = groundAt, point = transform.position, ring = _hole.Home, open = true });
        _under = false;
        _legSpeed = leapSpeed;
        Marker = Ground(_homePos);
        _boss.Path.CurveTo(Marker, Vector3.down, 3f * S, 4f * S);   // 서 있는 머리에서 바로 아래 구멍으로
        BeginLeap(1f);
    }

    void FireAcid(bool last)
    {
        Vector3 aim = Focus + Vector3.up * 1f;   // 뱉는 순간의 자리 (2페이즈에서도 앞을 노리지 않음: 달리면 피할 수 있게)
        Vector3 from = _boss.MouthPoint;   // 벌린 입에서 나옴
        from += (aim - from).normalized * (0.4f * S);
        _boss.Voice("Boss_Spit");
        int side = _pattern == Pattern.TripleAcid ? 1 : 0;   // 2페이즈 세 갈래: 가운데와 양옆
        for (int i = -side; i <= side; i++)
            AcidShot.Fire(from, from + Quaternion.Euler(0f, i * tripleSpread, 0f) * (aim - from), acidSpeed * Difficulty.HazardSpeed, _player,
                side == 1 ? TripleHitDamage : Scaled(acidDamage),
                PoisonDamage, acidPoisonTime, acidSize * Difficulty.AcidSize * (side == 1 ? tripleSizeScale : 1f), acidPuddleTime);
        _boss.weight.Shock(last ? 0.7f : 0.45f);   // 뱉은 반동이 머리에서 꼬리로 지나감
        CameraEffects.Current?.Slam(last ? 0.35f : 0.2f);
    }

    /// <summary>염산을 다 뱉고 가까운 땅으로 파고들어 다음 길로 이어감</summary>
    void StartDive(Vector3? direction = null)
    {
        _act = Act.Roam;
        _pattern = Pattern.None;
        _legSpeed = leapSpeed;
        _speed = 9f;   // 휘두르던 힘으로 이어서 파고듦
        _boss.strike = 1f;
        var path = _boss.Path;
        Vector3 from = Ground(path.EndPoint);
        Vector3 toward = direction ?? Flat(Focus - from);
        Marker = Ground(from + toward * 9f);
        path.CurveTo(Marker, Arrive(from, Marker, -1f), 6f);
        AddCrossing();
        BeginLeap(1f);
    }

    /// <summary>지금 플레이어가 있는 곳을 향해 길을 정함. 달려드는 동안에는 방향을 바꾸지 않아 옆으로 피할 수 있음</summary>
    void StartCharge()
    {
        _act = Act.Charge;
        _legSpeed = chargeSpeed;
        _boss.strike = chargeStrike;
        _chargeFrom = Time.time;
        bool turnsBack = _pattern == Pattern.DoubleCharge && _left > 0;
        _passed = false;
        CameraEffects.Current?.Slam(0.75f); // 튀어나가는 순간
        Sfx.Stop("Boss_Growl", 0.06f);
        _boss.Voice("Boss_Lunge");
        var path = _boss.Path;
        Vector3 from = Ground(path.EndPoint);
        Vector3 to = Focus + Lead(from, chargeSpeed) - from;
        to.y = 0f;
        Vector3 toward = Flat(to);
        _lastDrop = from;
        // 벽이나 기둥 앞에서 파고듦
        float length = to.magnitude + chargePast + (turnsBack ? turnOvershoot : 0f);
        Vector3 high = Vector3.up * (2.6f * S);
        int count = Physics.SphereCastNonAlloc(from + high, 1.6f * S, toward, _hits, length + 3f, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
            if (_hits[i].distance > 0f && IsTerrain(_hits[i].collider) && !_hits[i].collider.GetComponentInParent<BossRock>()) length = Mathf.Min(length, _hits[i].distance - (turnsBack ? turnRadius + _boss.bodyRadius : 1f));   // 돌 자리를 남김
        length = Mathf.Max(length, 13f);

        Marker = Ground(from + toward * length);
        Vector3 crawl = Vector3.up * CrawlHeight;
        path.CurveTo(Ground(from + toward * 8f) + crawl, toward, 3f, 4f);
        if (turnsBack) path.LineTo(Marker + crawl);
        else
        {
            path.LineTo(Marker - toward * 4f + crawl);
            path.CurveTo(Marker, (toward - Vector3.up * 1.3f).normalized, 2.5f, 2f);
            AddCrossing();
        }
        ChargeFx.Begin(_boss, _player);
    }

    static Vector3 Flat(Vector3 v)
    {
        v.y = 0f;
        return v.sqrMagnitude > 0.01f ? v.normalized : Vector3.forward;
    }

    // ───────────────────────── 길 ─────────────────────────

    /// <summary>마커를 뚫는 방향: 나아가는 쪽으로 기운 위(+1) 또는 아래(-1)</summary>
    static Vector3 Arrive(Vector3 from, Vector3 to, float vertical)
    {
        Vector3 flat = to - from;
        flat.y = 0f;
        return (flat.normalized * 0.5f + Vector3.up * vertical).normalized;
    }

    /// <summary>땅속으로 깊이 내려갔다가 마커에서 플레이어 쪽으로 기울어 뚫고 나옴 (다음 마커가 플레이어 건너편이 되어 머리 위로 넘어감)</summary>
    void Dig()
    {
        _legSpeed = underSpeed;
        var path = _boss.Path;
        float startAt = path.End;
        path.CurveTo(Marker, Arrive(Marker, Focus, 1f), diveDepth / 0.7f);
        if (_act == Act.ToQuake)
        {
            // 중앙에 도착했을 때 몸통이 아직 땅 위에 남아 있지 않게: 땅속 길이를 몸 길이 이상으로 늘림
            float need = _boss.BodyLength + 8f;
            float length = path.End - startAt;
            if (length < need)
            {
                path.Cut(startAt);
                path.LineTo(path.EndPoint + path.EndDirection * (need - length + 6f));
                path.CurveTo(Marker, Arrive(Marker, Focus, 1f), diveDepth / 0.7f);
            }
        }
    }

    /// <summary>땅 위로 나와 마커로 파고듦. 멀면 기어가기도 함</summary>
    void SurfaceTo(Vector3 from)
    {
        var path = _boss.Path;
        Vector3 flat = Marker - from;
        flat.y = 0f;
        float distance = flat.magnitude;
        Vector3 forward = flat / Mathf.Max(0.01f, distance);

        if (distance < CrawlMinDistance || Random.value >= crawlChance)
        {
            _legSpeed = leapSpeed;
            path.CurveTo(Marker, Arrive(from, Marker, -1f), Mathf.Clamp(distance * 0.55f, 6f, 11f));
            return;
        }

        // 나와서 엎드림 → 좌우로 구불거리며 기어감 → 파고듦. 멀수록 가운데를 빠르게 지나가 머리가 드러나 있는 시간이 늘어지지 않음
        _legSpeed = crawlSpeed;
        _crawlFrom = path.End;
        _crawlBoost = Mathf.Clamp(distance / crawlFarLength, 1f, crawlFarBoost);
        Vector3 side = Vector3.Cross(Vector3.up, forward);
        Vector3 start = from + forward * 7f + Vector3.up * CrawlHeight;
        Vector3 end = Marker - forward * 5f + Vector3.up * CrawlHeight;
        path.CurveTo(start, forward, 4.5f, 3f);
        float length = Vector3.Distance(start, end);
        float sign = Random.value < 0.5f ? -1f : 1f;
        float wave = 15f * _crawlBoost; // 빠를수록 크게 굽이쳐 몸을 흔드는 박자는 그대로
        int n = Mathf.CeilToInt(length / 0.5f);
        for (int i = 1; i <= n; i++)
        {
            float k = (float)i / n;
            float fade = Mathf.SmoothStep(0f, 1f, Mathf.Min(k, 1f - k) * 4f); // 처음과 끝은 곧게
            path.LineTo(Vector3.Lerp(start, end, k) + side * (sign * crawlSway * fade * Mathf.Sin(k * length / wave * Mathf.PI * 2f)));
        }
        path.CurveTo(Marker, (forward - Vector3.up * 1.3f).normalized, 2.5f, 2f);
        CrawlFx.Begin(_boss, _player);
    }

    // ───────────────────────── 마커 ─────────────────────────

    float _emergedAt = -99f;

    /// <summary>지금 하고 있는 패턴 이름 (피해를 받았을 때 콘솔에 남기는 용도)</summary>
    public string PatternName
    {
        get
        {
            float since = Time.time - _emergedAt;
            switch (_act)
            {
                case Act.Charge: return _feint ? "돌진 (페이크 뒤)" : "돌진";
                case Act.Feint: return "돌진 페이크 (앞으로 튀는 척)";
                case Act.Windup: return _acid ? "염산 준비 (움츠림)" : "돌진 준비 (움츠림)";
                case Act.Rear: return "돌진 · 염산 준비 (솟아 노려봄)";
                case Act.Spit: return "염산 뱉기";
                case Act.Stunned: return "기절";
                default: if (_act > Act.Stunned) return PatternLabel(_pattern); break;
            }
            if (_under)
            {
                Vector3 toCircle = Marker - _player.position;
                toCircle.y = 0f;
                Vector3 toHead = _boss.HeadPosition - _player.position;
                toHead.y = 0f;
                return $"땅속 이동 (머리는 땅속, 몸이 닿음 / 플레이어와 머리 {toHead.magnitude:0.0}m · 솟을 자리 {toCircle.magnitude:0.0}m / 직전 뛰어넘기 따라오기: {_trackLeg}, 솟은 지 {since:0.00}초)";
            }
            string leg = Mathf.Approximately(_legSpeed, crawlSpeed) ? "기어가기" : _trackLeg ? "뛰어넘기 (자리 따라오는 패턴)" : "뛰어넘기";
            return $"땅 위 {leg}, 솟은 지 {since:0.00}초";
        }
    }

    /// <summary>플레이어 근처의 바닥에서 아무 곳이나. 벽 너머나 기둥에 걸리는 곳은 피함</summary>
    Vector3 PickMarker(Vector3 from, bool overGround)
    {
        Vector3 player = Focus;
        // 땅속으로 가면 솟기까지 시간이 걸리니, 달리는 플레이어가 그때 있을 자리를 노림 (가만히 서 있으면 그 자리)
        if (!overGround) player += PredictedMove(Difficulty.VeryHard ? markerLead * 0.6f : markerLead);
        Vector3 heading = _boss.Path.EndDirection;
        heading.y = 0f;
        Vector3 best = player;
        float bestScore = float.NegativeInfinity;
        for (int i = 0; i < 40; i++)
        {
            float angle = Random.value * 360f;
            Vector3 offset = Quaternion.Euler(0f, angle, 0f) * Vector3.forward * Random.Range(markerMin, Difficulty.VeryHard ? Mathf.Min(markerMax, Mathf.Max(markerMin + 0.5f, veryHardMarkerMax)) : markerMax);
            if (!FindGround(player + offset, out Vector3 point)) continue;
            if (Blocked(player + Vector3.up, point + Vector3.up * 2f, 0.3f)) continue;

            Vector3 flat = point - from;
            flat.y = 0f;
            float score = Mathf.Min(flat.magnitude - markerSpacing, 0f); // 너무 가까운 정도
            // 땅 위에서는 나온 방향에서 크게 꺾지 않게 (땅속에서는 깊이 돌 수 있음)
            if (overGround) score -= Mathf.Max(0f, Vector3.Angle(heading, flat) - 60f) * 0.1f;
            // 솟은 자리에서 너무 가까운 곳에 파고들면 솟자마자 바로 찍힘: 크게 감점
            if (overGround && flat.magnitude < leapMinDistance) score -= (leapMinDistance - flat.magnitude) * 3f;
            if (NearWall(point)) score -= 8f;
            if (overGround && Blocked(Ground(from) + Vector3.up * 2.4f, point + Vector3.up * 2.4f, 1.8f)) score -= 20f;
            if (score > bestScore) { bestScore = score; best = point; }
            if (score >= 0f) break;
        }
        return Ground(best);
    }

    Vector3 Ground(Vector3 p) => FindGround(p, out Vector3 g) ? g : new Vector3(p.x, transform.position.y, p.z);

    bool FindGround(Vector3 at, out Vector3 point)
    {
        at.y = transform.position.y + 4f;
        int count = Physics.RaycastNonAlloc(at, Vector3.down, _hits, 8f, ~0, QueryTriggerInteraction.Ignore);
        float top = float.NegativeInfinity;
        for (int i = 0; i < count; i++)
            if (IsTerrain(_hits[i].collider) && _hits[i].normal.y > 0.7f
                && Mathf.Abs(_hits[i].point.y - transform.position.y) < 1.5f) top = Mathf.Max(top, _hits[i].point.y);
        point = new Vector3(at.x, top, at.z);
        return top > float.NegativeInfinity;
    }

    bool Blocked(Vector3 a, Vector3 b, float radius)
    {
        Vector3 d = b - a;
        float length = d.magnitude;
        if (length < 0.01f) return false;
        int count = Physics.SphereCastNonAlloc(a, radius, d / length, _hits, length, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
            if (_hits[i].distance > 0f && IsTerrain(_hits[i].collider)) return true;
        return false;
    }

    bool NearWall(Vector3 point)
    {
        int count = Physics.OverlapSphereNonAlloc(point + Vector3.up * 3f, 2.6f, _overlaps, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
            if (IsTerrain(_overlaps[i])) return true;
        return false;
    }

    bool IsTerrain(Collider c) => !c.transform.IsChildOf(transform) && !c.transform.IsChildOf(_player);

    // ───────────────────────── 구멍 · 먼지 ─────────────────────────

    // 땅속을 지나 닿는 마커는 뚫고 솟아나는 자리
    void AddCrossing() => _crossings.Add(new Crossing { at = _boss.Path.End, point = Marker, emerges = _under });

    // 플레이어의 지난 자리 (달리는 속도를 재서 앞을 노리는 데 씀)
    readonly List<(float time, Vector3 position)> _focusTrail = new List<(float, Vector3)>();

    void RecordFocus()
    {
        _focusTrail.Add((Time.time, Focus));
        while (_focusTrail.Count > 1 && Time.time - _focusTrail[0].time > 1.5f) _focusTrail.RemoveAt(0);
    }

    /// <summary>플레이어가 지금 속도로 seconds초 더 가면 움직일 수평 거리 (최근 자취로 속도를 잼, 최대 maxLead m)</summary>
    Vector3 PredictedMove(float seconds)
    {
        if (_focusTrail.Count < 2) return Vector3.zero;
        var last = _focusTrail[_focusTrail.Count - 1];
        var first = last;
        foreach (var f in _focusTrail)
            if (last.time - f.time <= 0.4f) { first = f; break; }
        float span = last.time - first.time;
        if (span < 0.05f) return Vector3.zero;
        Vector3 v = (last.position - first.position) / span;
        v.y = 0f;
        return Vector3.ClampMagnitude(v * seconds, maxLead);
    }

    /// <summary>파고들기 이만큼 전부터는 따라오던 자리가 굳음 (땅 위 속도 기준)</summary>
    float LockDistance => leapSpeed * trackLegSpeed * Mathf.Max(1f, Difficulty.BossSpeed) * emergeGrace * (_leaping ? Mathf.Max(1f, _leapGain * leapFast) : 1f);

    /// <summary>
    /// 매우 어려움: 솟기 전까지는 기본 패턴과 똑같고, 땅 위로 솟은 뒤 뛰어넘는 동안 파고들 자리가 플레이어를 따라옴.
    /// 파고들기 emergeGrace초 전에 자리가 굳어 그 사이에 피할 수 있음. 따라올 때마다 아직 안 지나온 길을 잘라 새 자리로 다시 이음.
    /// </summary>
    void TrackPlayer(float dt)
    {
        if (!_trackLeg) return;
        if (_act != Act.Roam || _under || _crossings.Count == 0) { _trackLeg = false; return; }
        var c = _crossings[_crossings.Count - 1];
        if (c.open) return;
        float left = _boss.Path.End - _boss.headAt;
        if (left <= LockDistance + 3f) return;   // 곧 파고듦: 자리를 굳힘
        _retarget -= dt;
        if (_retarget > 0f) return;
        _retarget = 0.1f;
        // 플레이어의 지금 자리에서 달리는 방향으로 trackLead초 앞을 노림 (옛 자리를 쫓지 않게)
        Vector3 delayed = Focus + PredictedMove(trackLead);
        // 플레이어 발밑이 아니라 trackStopShort m 앞(머리 쪽)에 파고듦: 몸이 구멍으로 한참 끌려 들어가며 쓸고 가서 피할 수 없던 것을 줄임
        Vector3 towardPlayer = delayed - _boss.HeadPosition;
        towardPlayer.y = 0f;
        if (towardPlayer.magnitude > trackStopShort + trackMinDistance * 0.5f)
            delayed -= towardPlayer.normalized * trackStopShort;
        Vector3 target = Ground(delayed);
        Vector3 flat = target - Marker;
        flat.y = 0f;
        if (flat.sqrMagnitude < 0.36f) return;
        // 나오자마자 발밑으로 곧바로 찍지 않게: 머리에서 너무 가까운 자리는 따라가지 않음
        Vector3 fromHead = target - _boss.HeadPosition;
        fromHead.y = 0f;
        if (fromHead.magnitude < trackMinDistance) return;

        var path = _boss.Path;
        path.Cut(_boss.headAt + 2f);
        float handle = Mathf.Clamp(Vector3.Distance(path.EndPoint, target) * 0.5f, 4f, 9f);
        Marker = target;
        path.CurveTo(Marker, Arrive(path.EndPoint, Marker, -1f), handle);
        c.at = path.End;
        c.point = Marker;
        // 새 길의 꼭대기가 더 높으면 거기서 가장 느려지게
        if (_leaping) _leapTop = Mathf.Max(_leapTop, TopOf(_boss.headAt + MouthLength, path.End));
    }

    // 충격파를 치러 솟는 자리면 가운데 구멍을 씀: 흔들리던 자리가 그대로 솟는 자리로 이어짐 (그리로 가려고 파고드는 자리는 평소처럼 새 구멍)
    WormHole.Ring NewHole(Crossing c) => c.emerges && _act == Act.ToQuake ? _hole.NextHome() : _hole.Take(c.point);

    /// <summary>길을 새로 시작하기 전에 지금까지의 구멍을 모두 메움 (메우지 않고 잊으면 계속 뚫려 있음)</summary>
    void LeaveCrossings()
    {
        foreach (var c in _crossings) if (c.ring != null) _hole.Close(c.ring);
        _crossings.Clear();
    }

    const float TailLead = 2f; // 가는 꼬리 끝이 남았을 때부터 메워지기 시작함 (m, 몸 크기 배율 1일 때. BodyLength에는 꼬리 뒤의 여유 3 m가 들어 있음)

    void UpdateCrossings(float dt)
    {
        for (int i = _crossings.Count - 1; i >= 0; i--)
        {
            var c = _crossings[i];
            float left = c.at - MouthLength - _boss.headAt; // 입이 땅에 닿기까지
            if (!c.open)
            {
                bool coming = _under && i == _crossings.Count - 1;
                if (coming && left < warnLead) _burrow.Warn(c.point, 1f - Mathf.Clamp01(left / warnLead));
                if (coming && left < warnLead && !c.warned)
                {
                    // 바닥이 갈라지는 소리. 가장 커지는 때(1.25초)가 솟는 순간과 맞게 빠르기를 정함
                    c.warned = true;
                    float seconds = left / Mathf.Max(1f, _speed * dt / Mathf.Max(1e-4f, Time.deltaTime));
                    Sfx.At("Boss_Warn", c.point, 1f, Mathf.Clamp(1.25f / Mathf.Max(0.1f, seconds), 0.75f, 1.35f));
                    MusicPlayer.Dip(1.2f);
                }
                const float rumbleLead = 16f;
                if (coming && left < rumbleLead) // 나오기 전에 그 자리가 흔들려 피할 틈을 줌
                {
                    c.ring ??= NewHole(c);
                    _hole.Rumble(c.ring, 1f - Mathf.Clamp01(left / rumbleLead));
                    CameraEffects.Current?.Rumble(c.point, 1f - Mathf.Clamp01(left / rumbleLead));
                }
                if (left > 0f) continue;
                c.ring ??= NewHole(c);
                _hole.Burst(c.ring, coming ? 1f : 0.45f);
                if (c.emerges) _burrow.EndWarn();
                Sfx.At(coming || c.emerges ? "Boss_Erupt" : "Boss_Dive", c.point);
                if (c.emerges)
                {
                    _boss.Erupt(c.point);
                    if (_act != Act.Rear) EruptionFx.Erupt(c.point, S, _player, false); // 돌진 · 염산을 하려고 솟을 때는 ReachMarker가 크게 터뜨림
                    _emergedAt = Time.time;
                }
                CameraEffects.Current?.Quake(c.point, coming ? 1f : 0.45f);
                c.open = true;
                _boss.weight.Shock(_act == Act.Charge ? 0f : coming || c.emerges ? 0.6f : 1f); // 충격이 몸을 타고 지나감
                c.rubbedAt = _boss.headAt;
            }
            else if (_boss.headAt - c.at > _boss.BodyLength - TailLead * S) // 꼬리 끝이 막 지나감
            {
                _hole.Close(c.ring);
                _crossings.RemoveAt(i);
            }
            else if (c.ring != null)
            {
                if (c.rubbedAt > 0f) _hole.Rub(c.ring, Mathf.Min(3f, Mathf.Abs(_boss.headAt - c.rubbedAt)));
                c.rubbedAt = _boss.headAt;
            }
        }
    }

    /// <summary>땅속을 지나는 동안 땅에서 먼지가 올라와 위치를 알려 줌 (바닥을 쓸며 돌진할 때의 먼지는 ChargeFx)</summary>
    void TrailDust(float dt)
    {
        if (!_under) return;
        // 땅속 머리 위로 흙더미가 따라다님 (쏘면 맞음)
        Vector3 above = _boss.HeadPosition;
        if (_under && above.y < transform.position.y - 1.5f) _burrow.Follow(new Vector3(above.x, transform.position.y, above.z), false);   // 땅속에서 움직이는 동안(돌진 · 염산 · 충격파로 넘어갈 때 포함)에는 바위 파편이 따라다니지 않음
        _dustTime += dt;
        if (_dustTime < 0.05f) return;
        _dustTime = 0f;
        Vector3 head = _boss.HeadPosition;
        if (_under && head.y > transform.position.y - 2.5f) return;
        head.y = ShockwaveFx.FloorAt(head, transform.position.y);
        _hole.Dust(1, 1.5f, 1f, 2.4f, head);
        if (Random.value < 0.35f) _hole.Pebbles(1, head);
    }

    /// <summary>지렁이가 움직이는 동안 카메라를 흔듦: 땅속이나 바닥 가까이를 지날 때 크게, 몸이 구멍을 드나드는 동안에도</summary>
    void ShakeCamera()
    {
        var fx = CameraEffects.Current;
        if (fx == null) return;
        Vector3 head = _boss.HeadPosition;
        if (_act == Act.Charge)
        {
            fx.Charge(head);
            // 머리가 플레이어 옆을 지나가는 순간 한 번 더, 가까이 스칠수록 크게
            Vector3 to = _player.position - head;
            to.y = 0f;
            if (!_passed && Vector3.Dot(to, _boss.Path.Direction(_boss.headAt)) <= 0f)
            {
                _passed = true;
                fx.Slam(Mathf.Lerp(0.45f, 1f, Mathf.InverseLerp(9f, 3f, to.magnitude)));
            }
        }

        float floor = transform.position.y;
        float height = head.y - floor;
        if (_speed > 1f) fx.Move(new Vector3(head.x, floor, head.z), height < -8f ? 0.45f : height < 3.5f ? 1f : 0.4f);
        if (_speed <= 1f) return;
        foreach (var c in _crossings)
            if (c.open && _boss.headAt - c.at < _boss.BodyLength) fx.Move(c.point, 0.75f);
    }

    /// <summary>움직이는 동안 이어지는 소리: 땅속이면 땅이 우는 소리, 위면 몸이 돌바닥을 쓰는 소리 (드나드는 구멍에서도)</summary>
    void MoveSound()
    {
        if (_speed <= 1f) return;
        float floor = transform.position.y;
        Vector3 head = _boss.HeadPosition;
        if (head.y < floor - 1f)
            Sfx.Loop("Boss_Burrow", new Vector3(head.x, floor, head.z), Mathf.Clamp01(_speed / underSpeed), Mathf.Lerp(0.85f, 1.1f, _speed / underSpeed));
        bool charging = _act == Act.Charge;
        if (head.y >= floor - 1f && head.y < floor + 4f * S)
            Sfx.Loop("Boss_Crawl", head, charging ? 1f : 0.6f * Mathf.Clamp01(_speed / leapSpeed), charging ? 1.25f : 1f);
        if (charging) Sfx.Loop("Boss_Rumble", head, 0.8f, 1.15f);
        foreach (var c in _crossings)
            if (c.open && _boss.headAt - c.at < _boss.BodyLength) Sfx.Loop("Boss_Crawl", c.point, 0.7f * Mathf.Clamp01(_speed / leapSpeed));
    }

    void OnDrawGizmos()
    {
        if (!Application.isPlaying || !Chasing) return;
        Gizmos.color = _under ? new Color(1f, 0.5f, 0.1f) : Color.cyan;
        Gizmos.DrawSphere(Marker, 0.4f);
        Gizmos.DrawWireSphere(Marker, 1.5f);
        Gizmos.DrawLine(_boss.HeadPosition, Marker);
    }
}
