using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 지렁이 2페이즈 (체력 절반 미만). 맵 한가운데에서 솟아 소리를 지르며 시작하고, 기존 패턴 사이에 세 패턴이 섞입니다:
/// 염산 세 갈래 · 되돌아 재돌진 · 똬리 조이기. 세 개를 섞은 순서로 한 번씩 돌립니다.
/// 수치와 모양은 모두 임시 값입니다.
/// </summary>
public partial class WormChase
{
    [Header("2페이즈 (체력 절반 미만, 임시 값)")]
    [Tooltip("시작하며 소리를 지르는 시간 (초)")]
    public float enrageRoar = 2.8f;
    [Tooltip("2페이즈 패턴 사이에 평소처럼 솟는 수")]
    public int patternRest = 1;
    [Tooltip("체력을 절반 아래로 깎고 바로 2페이즈를 시작하는 시험 키 (에디터 · 개발 빌드에서만)")]
    public Key phase2Key = Key.F5;

    [Header("2페이즈: 염산 세 갈래")]
    [Tooltip("양옆 염산이 가운데에서 벌어지는 각도")]
    public float tripleSpread = 28f;
    [Tooltip("세 갈래일 때 염산 크기 배율 (피할 틈을 주려고 33% 줄임)")]
    [System.NonSerialized] public float tripleSizeScale = 0.6f;

    [Header("2페이즈: 되돌아 재돌진")]
    [Tooltip("돌아서는 원의 반지름 (m)")]
    public float turnRadius = 6f;
    public float turnSpeed = 24f;
    // 돌아선 뒤 다시 달려들기까지 (초). 매번 이 사이에서 뽑아 박자를 못 외우게 함
    [System.NonSerialized] public float rechargeMin = 0.6f, rechargeMax = 1.4f;
    [System.NonSerialized] public float chainWait = 0.6f;   // 염산을 다 뱉고 바로 돌진하기까지 (초)
    [System.NonSerialized] public float trailGap = 7f, trailLife = 6f, trailRadius = 2.5f;   // 돌진 자국 웅덩이의 간격 · 시간 · 반지름
    [System.NonSerialized] public float coilHeadStun = 0.5f;   // 똬리 중 헤드샷이 기절 게이지를 채우는 배율
    float _wait;
    Vector3 _lastDrop;
    [Tooltip("첫 돌진이 평소보다 더 나아간 뒤 돌아섬 (m). 벽 · 기둥이 있으면 그 앞까지만")]
    public float turnOvershoot = 14f;

    [Header("2페이즈: 똬리 조이기")]
    [Tooltip("감기 시작할 때 / 다 감았을 때의 반지름 (m). 몸통 반지름을 뺀 만큼이 안쪽 빈 자리")]
    public float ringRadius = 22f;
    public float ringHoldRadius = 20f;
    public float coilRounds = 1.05f;
    [Tooltip("에워싸는 속도 (m/s)")]
    public float ringSpeed = 65f;
    [Tooltip("다 감은 뒤 덮치기 전까지 서서히 조여 이 반지름이 됨 (m)")]
    public float ringEndRadius = 13f;
    public float coilLungeSpeed = 40f;
    [Tooltip("다 감은 뒤 덮치기까지 (초). 그동안 눈을 맞힐 수 있음")]
    public float coilHold = 2.8f;
    [Tooltip("똬리를 푸는 데 필요한 헤드샷 수")]
    [System.NonSerialized] public int coilBreakHits = 3;
    public int coilDamage = 35;
    [System.NonSerialized] public float retreatSpeed = 30f;   // 똬리를 풀며 땅속으로 빠지는 속도 (m/s)
    [System.NonSerialized] public float phase2Stun = 1.25f;   // 2페이즈에 기절 게이지가 차야 하는 양의 배율
    bool _untangle;   // 똬리를 튼 채 기절함: 깨어나면 공격하지 않고 땅속으로

    enum Pattern { None, TripleAcid, DoubleCharge, Coil }

    bool _phase2, _enraging;
    Pattern _pattern;
    readonly List<Pattern> _queue = new List<Pattern>();
    float _clock, _goal;
    int _left, _hits2;
    bool _locked;
    Vector3 _center, _aim;
    float _chargeFrom, _stretch = 1f;
    PlayerOrbitCamera _orbit;
    float _radius;   // 지금 똬리의 반지름
    float _ringUntil;   // 파고든 뒤에도 몸 고리가 남아 있는 동안 카메라를 붙잡는 시각
    (List<Vector3> points, Vector3 up, float start) _ring;
    readonly List<Transform> _marks = new List<Transform>();

    /// <summary>2페이즈인지</summary>
    public bool Phase2 => _phase2;

    bool EnragePending => !_phase2 && LowHealth;

    void ResetPhase2()
    {
        _phase2 = _enraging = false;
        _pattern = Pattern.None;
        _queue.Clear();
        ClearMarks();
        _ringUntil = 0f;
        _untangle = false;
        UpdateCoilExtras();
    }

    float _refill;

    int HalfHealth => (_boss.Target.maxHealth + 1) / 2;

    /// <summary>2페이즈를 여는 소리를 지르는 동안 체력이 절반까지 차오름</summary>
    void Refill(float dt)
    {
        var target = _boss.Target;
        _refill += target.maxHealth * 0.25f * dt;   // 1초에 최대 체력의 25%
        int amount = Mathf.Min((int)_refill, HalfHealth - target.Health);
        _refill -= (int)_refill;
        target.Heal(amount);
    }

    void FinishEnrage()
    {
        _boss.Target.Heal(HalfHealth - _boss.Target.Health);   // 다 못 찬 만큼 마저
        _enraging = false;
        _phase2 = true;
        Debug.Log("[보스] 2페이즈 시작");
    }

    int Scaled(int damage) => Mathf.Max(1, Mathf.RoundToInt(damage * Difficulty.BossDamage));

    // ── 2페이즈 피해 (임시 값). 보통 · 어려움은 정한 값, 쉬움 · 매우 어려움은 난이도 배수(fallback) ──
    static int ByLevel(int normal, int hard, int fallback) =>
        Difficulty.Current == Difficulty.Level.Normal ? normal : Difficulty.Current == Difficulty.Level.Hard ? hard : fallback;

    // 염산은 보통의 정한 값이 원래 값의 절반이라, 쉬움도 그 값에 난이도 배수를 곱함 (원래 값에 곱하면 보통보다 아파짐)
    int AcidByLevel(int normal, int hard, int original) =>
        ByLevel(normal, hard, Scaled(Difficulty.Current == Difficulty.Level.Easy ? normal : original));

    int TripleHitDamage => AcidByLevel(5, 10, acidDamage);
    int PoisonDamage => _phase2 ? AcidByLevel(3, 4, acidPoison) : Scaled(acidPoison);
    int CoilHitDamage => ByLevel(32, 42, Scaled(coilDamage));
    /// <summary>2페이즈에서 돌진이 아닌 몸 스침의 피해 (fallback = 원래 값)</summary>
    public int GrazeDamage(int fallback) => _phase2 ? ByLevel(15, 18, fallback) : fallback;

    /// <summary>시험 키: 체력을 절반 바로 아래로 깎고, 가던 길을 버리고 곧장 맵 가운데에서 2페이즈를 시작</summary>
    bool TestPhase2Pressed()
    {
        var kb = Keyboard.current;
        if (!Debug.isDebugBuild || kb == null || !kb[phase2Key].wasPressedThisFrame) return false;
        if (_phase2 || _enraging || _boss.Stunned) return false;
        var target = _boss.Target;
        if (!LowHealth) target.TakeDot(target.Health - (target.maxHealth - 1) / 2);
        if (!Chasing && _act != Act.Quake) Begin();
        _surfacing = false;
        _trackLeg = false;
        _leaping = false;
        StartQuake();
        return true;
    }

    // ───────────────────────── 고르기 ─────────────────────────

    /// <summary>땅속으로 들어간 순간 다음 2페이즈 패턴을 고르고, 솟을 자리를 정함</summary>
    void StartPattern()
    {
        if (_queue.Count == 0)
        {
            for (var p = Pattern.TripleAcid; p <= Pattern.Coil; p++) _queue.Insert(Random.Range(0, _queue.Count + 1), p);
        }
        // 벽 · 기둥에 붙어 있어 빙 두를 자리가 없으면 똬리는 다음 차례로 미룸
        int next = 0;
        if (_queue[0] == Pattern.Coil && !RingClear(Ground(Focus)))
        {
            if (_queue.Count == 1) _queue.Add(Pattern.DoubleCharge);
            next = 1;
        }
        _pattern = _queue[next];
        _queue.RemoveAt(next);
        _rested = 0;
        _sinceQuake++;
        _left = 0;
        Debug.Log($"[보스] 2페이즈 패턴: {PatternLabel(_pattern)}");

        _act = Act.ToCharge;
        if (_pattern == Pattern.Coil) Marker = CoilStart();
        else if (!PickChargeStart(Marker, out Vector3 spot)) Marker = PickMarker(Marker, false);
        else Marker = spot;
        Dig();
        AddCrossing();
    }

    static string PatternLabel(Pattern p) => p switch
    {
        Pattern.TripleAcid => "염산 세 갈래",
        Pattern.DoubleCharge => "되돌아 재돌진",
        Pattern.Coil => "똬리 조이기",
        _ => "",
    };

    // ───────────────────────── 솟아서 시작 ─────────────────────────

    void RearPattern(Vector3 from)
    {
        if (_pattern == Pattern.Coil) { BeginCoil(from); return; }
        Rear(from);
        // 재돌진의 첫 돌진은 난이도와 상관없이 페이크를 두 번까지 섞음
        _feint = _pattern == Pattern.DoubleCharge && Random.value < feintChance;
        _acid = _pattern == Pattern.TripleAcid;
        _left = _pattern == Pattern.DoubleCharge ? 1 : 0;   // 남은 재돌진 수
    }

    int MaxFeints => _pattern == Pattern.DoubleCharge ? 2 : Difficulty.MaxFeints;

    // ───────────────────────── 패턴 진행 ─────────────────────────

    /// <summary>2페이즈 패턴 전용 상태면 진행하고 true</summary>
    bool PatternTick(float dt)
    {
        switch (_act)
        {
            case Act.Turn: Turn(dt); return true;
            case Act.TurnWait: TurnWait(dt); return true;
            case Act.Coil: Coil(dt); return true;
            case Act.CoilHold: CoilHold(dt); return true;
            case Act.CoilLunge: CoilLunge(dt); return true;
            case Act.Open: Open(dt); return true;
            case Act.Retreat: Retreat(dt); return true;
            default: return false;
        }
    }

    /// <summary>길 끝까지 감. 다 갔으면 true</summary>
    bool Advance(float dt, float speed, float acceleration2 = 60f)
    {
        _speed = Mathf.MoveTowards(_speed, speed, acceleration2 * dt);
        float left = _boss.Path.End - _boss.headAt;
        _boss.headAt += Mathf.Min(left, _speed * dt);
        return _boss.Path.End - _boss.headAt <= 0.05f;
    }

    /// <summary>고개를 든 채 잠깐 멈춤 (반격할 틈). 끝나면 파고듦</summary>
    void StartOpen(float seconds)
    {
        _act = Act.Open;
        _clock = 0f;
        _goal = seconds;
    }

    void Open(float dt)
    {
        HoldInside();
        if (!Advance(dt, 9f)) return;
        _speed = 0f;
        _clock += dt;
        if (_clock >= _goal) EndPattern();
    }

    void EndPattern(Vector3? dive = null)
    {
        bool coil = _pattern == Pattern.Coil;
        _pattern = Pattern.None;
        ClearMarks();
        if (coil) StartRetreat(dive ?? Flat(_boss.Path.EndDirection));
        else StartDive(dive);
    }

    /// <summary>똬리가 끝나면: 공격하지 않고 땅속으로 파고들어, 몸이 다 들어갈 때까지 계속 내려감</summary>
    void StartRetreat(Vector3 direction)
    {
        _act = Act.Retreat;
        _boss.strike = 1f;
        _ringUntil = Time.time + 3f;
        var path = _boss.Path;
        Marker = Ground(Ground(path.EndPoint) + direction * 7f);
        path.CurveTo(Marker, (direction * 0.5f - Vector3.up).normalized, 5f, 4f);
        AddCrossing();
        path.LineTo(Marker + Vector3.down * (_boss.BodyLength + 4f));
        _speed = Mathf.Max(_speed, 9f);
    }

    /// <summary>하던 공격이 끝나 머리가 땅에 들어가면: 몸을 마저 다 묻고 곧바로 2페이즈 시작</summary>
    void StartEnrageBurrow()
    {
        var path = _boss.Path;
        float mouth = _boss.headAt + MouthLength + 1f;
        if (mouth < path.End) path.Cut(mouth);   // 입 앞에 남은 길까지만 (방금 닿은 구멍은 그대로 지나감)
        // 아직 안 닿은 구멍은 버림
        for (int i = _crossings.Count - 1; i >= 0; i--)
        {
            if (_crossings[i].open || _crossings[i].at <= mouth) continue;
            if (_crossings[i].ring != null) _hole.Close(_crossings[i].ring);
            _crossings.RemoveAt(i);
        }
        _act = Act.Retreat;
        _pattern = Pattern.None;
        _leaping = _trackLeg = false;
        ClearMarks();
        Vector3 end = path.EndPoint;
        float floor = Mathf.Min(end.y, transform.position.y);
        path.CurveTo(new Vector3(end.x, floor - 8f, end.z) + Flat(path.EndDirection) * 4f, Vector3.down, 3f, 3f);
        path.LineTo(path.EndPoint + Vector3.down * (_boss.BodyLength + 4f));
        _speed = Mathf.Max(_speed, 9f);
    }

    /// <summary>다 들어갔으면 새 구멍 밑에서 다시 시작: 평소처럼 솟은 뒤 다음 공격을 고름</summary>
    void Retreat(float dt)
    {
        _boss.roar = Mathf.MoveTowards(_boss.roar, 0f, dt * 3f);
        if (!Advance(dt, retreatSpeed)) return;
        if (EnragePending && !_boss.StunFull) { StartQuake(); return; }   // 맵 가운데에서 소리를 지르며 2페이즈 시작
        Vector3 hole = PickMarker(Marker, false);
        _boss.Burrowed(hole, diveDepth);
        LeaveCrossings();
        Marker = hole;
        _boss.Path.CurveTo(hole, Vector3.up, 2f, 2f);
        AddCrossing();
        _act = Act.Roam;
        _under = true;
        _rested = 0;
        _legSpeed = underSpeed;
    }

    void ClearMarks()
    {
        foreach (var m in _marks) if (m) Destroy(m.gameObject);
        _marks.Clear();
    }

    // ── 되돌아 재돌진 ──

    /// <summary>첫 돌진의 입이 끝자리에 닿은 순간. 맞혔으면 그대로 파고들고, 빗나갔으면 돌아섬</summary>
    void EndFirstCharge()
    {
        _left = 0;
        var path = _boss.Path;
        Vector3 d = Flat(path.EndDirection);
        _boss.strike = 1f;
        if (_boss.chargeHitAt >= _chargeFrom)
        {
            _pattern = Pattern.None;
            Marker = Ground(path.EndPoint + d * 6f);
            path.CurveTo(Marker, (d - Vector3.up * 1.3f).normalized, 3f, 2f);
            AddCrossing();
            return;
        }

        // 벽 · 기둥이 먼 쪽(둘 다 비었으면 플레이어 쪽)으로 반원을 그려 돌아섬
        Vector3 end = path.EndPoint;
        Vector3 side = Vector3.Cross(Vector3.up, d);
        if (Vector3.Dot(Focus - end, side) < 0f) side = -side;
        if (TurnBlocked(end, side) && !TurnBlocked(end, -side)) side = -side;
        float r = turnRadius, h = r * 0.55f;
        path.CurveTo(end + (d + side) * r, side, h, h);
        Vector3 turned = end + side * (r * 2f);
        path.CurveTo(turned, -d, h, h);
        // 돌아선 뒤 머리를 높이 들어 내려다봄: 몸에 가려지지 않고, 위에서 내리꽂듯 다시 돌진
        Vector3 floor = Ground(turned);
        Vector3 gap = Focus - floor;
        gap.y = 0f;
        Vector3 toward = Flat(gap);
        float reach = Mathf.Clamp(gap.magnitude - 4f * S, 0f, 6f * S);   // 플레이어 4S m 앞까지 다가가 내려다봄
        path.CurveTo(floor + Vector3.up * (7f * S) + toward * reach, (toward - Vector3.up * 0.9f).normalized, 4f * S, 3f * S);   // 목을 활처럼 굽혀 눈이 아래를 향함
        _act = Act.Turn;
        _wait = Random.Range(rechargeMin, rechargeMax);
        _boss.Voice("Boss_Growl");
        Debug.Log("[보스] 돌진 빗나감: 돌아서 다시 돌진");
    }

    bool TurnBlocked(Vector3 end, Vector3 side) => Blocked(end, end + side * (turnRadius * 2f + _boss.bodyRadius), 1.6f * S);

    void Turn(float dt)
    {
        if (!Advance(dt, turnSpeed)) return;
        _act = Act.TurnWait;
        _clock = 0f;
        _speed = 0f;
        _windupAt = _boss.headAt;
    }

    void TurnWait(float dt)
    {
        _clock += dt;
        float k = Mathf.Clamp01(_clock / Mathf.Max(0.01f, _wait));
        _boss.headAt = _windupAt - 0.5f * PullBack * Mathf.SmoothStep(0f, 1f, k);
        _boss.roar = Mathf.Min(1f, k * 2f);
        CameraEffects.Current?.Windup(k);
        if (k >= 1f) StartCharge();
    }

    /// <summary>염산을 다 뱉자마자 파고들지 않고 곧장 돌진으로 이어 감</summary>
    void ChainCharge()
    {
        _act = Act.TurnWait;
        _clock = 0f;
        _left = 0;
        _wait = chainWait;
        _speed = 0f;
        _windupAt = _boss.headAt;
        _boss.Voice("Boss_Growl");
        Debug.Log("[보스] 염산에 이어 바로 돌진");
    }

    /// <summary>2페이즈에서 돌진이 지나간 길에 염산 웅덩이가 남음</summary>
    void ChargeTrail()
    {
        if (!_phase2 || _act != Act.Charge) return;
        Vector3 head = _boss.HeadPosition;
        Vector3 floor = Ground(head);
        if (head.y - floor.y > CrawlHeight + 2f || head.y < floor.y) return;
        Vector3 moved = floor - _lastDrop;
        moved.y = 0f;
        var vitals = HazardShapes.VitalsOf(_player);
        if (moved.magnitude < trailGap || !vitals) return;
        _lastDrop = floor;
        AcidPuddle.Create(floor, trailRadius, trailLife, _player, vitals, PoisonDamage);
    }

    /// <summary>2페이즈 돌진: 지금 자리가 아니라 가려는 자리를 노림 (닿는 데 걸리는 시간만큼 앞)</summary>
    Vector3 Lead(Vector3 from, float speed)
    {
        if (!_phase2) return Vector3.zero;
        Vector3 to = Focus - from;
        to.y = 0f;
        return PredictedMove(to.magnitude / Mathf.Max(1f, speed));
    }

    // ── 똬리 조이기 ──

    /// <summary>솟을 자리: 플레이어를 가운데로 둔 원 위, 맵 가운데 쪽</summary>
    Vector3 CoilStart()
    {
        Vector3 player = Ground(Focus);
        return Ground(player + Flat(_homePos - player) * ringRadius);
    }

    bool RingClear(Vector3 center)
    {
        for (int i = 0; i < 8; i++)
        {
            Vector3 p = center + Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward * ringRadius;
            if (!FindGround(p, out Vector3 g) || NearWall(g)) return false;
        }
        return true;
    }

    void BeginCoil(Vector3 from)
    {
        _act = Act.Coil;
        _hits2 = 0;
        _radius = ringHoldRadius;
        _feint = _acid = false;
        // 가운데는 감기 시작하는 순간의 플레이어 자리. 그사이 벽 쪽으로 갔으면 꼭 필요한 만큼만 안쪽으로
        _center = Ground(Focus);
        Vector3 home = Ground(_homePos);
        for (int i = 0; i < 40 && !RingClear(_center); i++) _center = Ground(Vector3.MoveTowards(_center, home, 0.5f));

        var path = _boss.Path;
        Vector3 radial = Flat(from - _center);
        float high = CrawlHeight;
        Vector3 Point(float degrees, float radius) => _center + Quaternion.Euler(0f, degrees, 0f) * radial * radius + Vector3.up * high;

        const float Lead = 45f;
        Vector3 tangent = Quaternion.Euler(0f, Lead + 90f, 0f) * radial;
        path.CurveTo(Point(Lead, ringRadius), tangent, 4f * S, 3f * S);
        float total = coilRounds * 360f;
        for (float a = 6f; a <= total; a += 6f) path.LineTo(Point(Lead + a, Mathf.Lerp(ringRadius, ringHoldRadius, a / total)));
        // 마지막에 머리를 안쪽으로 돌려 플레이어를 마주 봄
        float end = Lead + total + 55f;
        Vector3 inward = -(Quaternion.Euler(0f, end, 0f) * radial);
        path.CurveTo(Point(end, ringHoldRadius * 0.9f), inward, 4f, 3f);   // 머리는 고리에서 살짝만 안으로
        // 큰 원은 몸 길이(약 85m)로 다 두를 수 없어서, 똬리 동안만 몸을 늘여 빈틈을 없앰
        float around = (ringRadius + ringHoldRadius) * Mathf.PI + 20f;
        _stretch = Mathf.Max(1f, around / _boss.BaseLength);
        _boss.Voice("Boss_Growl");
    }

    /// <summary>플레이어가 똬리 바깥으로 빠져나갔으면 취소하고 파고듦</summary>
    bool CoilEscaped()
    {
        Vector3 d = _player.position - _center;
        d.y = 0f;
        if (d.magnitude <= ringRadius + _boss.bodyRadius * 0.5f) return false;
        Debug.Log("[보스] 똬리를 빠져나감: 취소");
        _boss.Path.Cut(_boss.headAt);
        _boss.strike = 1f;
        EndPattern();
        return true;
    }

    /// <summary>몸이 지나간 방향은 벽이 됨: 그쪽으로 파고들면 안쪽으로 되밀림 (슬라이딩으로 뚫고 나가지 못하게)</summary>
    void HoldInside()
    {
        Vector3 d = _player.position - _center;
        d.y = 0f;
        float dist = d.magnitude;
        if (dist < 1f || HazardShapes.VitalsOf(_player) == null) return;
        var path = _boss.Path;
        float wall = float.MaxValue;
        float length = _boss.BodyLength - 3f;
        for (float back = 0f; back < length; back += 1.5f)
        {
            Vector3 p = path.Position(_boss.headAt - back);
            if (p.y < _center.y + 1f) continue;   // 아직 땅속인 몸
            Vector3 q = p - _center;
            q.y = 0f;
            // 머리 안쪽 굽이는 빼고, 둘레를 이루는 몸만 벽으로 봄
            if (q.magnitude < _radius - 1f || Vector3.Angle(q, d) > 16f) continue;
            wall = Mathf.Min(wall, q.magnitude);
        }
        if (wall == float.MaxValue) return;   // 아직 열려 있는 쪽
        float limit = wall - _boss.bodyRadius - 2.5f;   // 카메라가 설 자리를 남김
        if (dist <= limit || dist > wall) return;
        if (_player.TryGetComponent(out SimplePlayerMover mover))
            mover.Shove(-d / dist * Mathf.Min(dist - limit, 30f * Time.deltaTime));
    }

    /// <summary>똬리 동안만: 몸을 늘이고, 카메라가 몸속에 파묻히지 않게 고리 안쪽에 붙잡음</summary>
    void UpdateCoilExtras()
    {
        if (!_boss) return;
        _boss.stunScale = _phase2 ? phase2Stun : 1f;
        _boss.headStunCut = _pattern == Pattern.Coil ? coilHeadStun : 1f;
        // 똬리는 마지막 덮치기만 아프게: 감고 · 조이고 · 빠지는 동안에는 몸에 닿아도 밀리기만 함
        _boss.harmless = _act == Act.Coil || _act == Act.CoilHold || _act == Act.CoilLunge || _act == Act.Open || _act == Act.Retreat;
        ChargeTrail();
        _boss.stretchTo = _pattern == Pattern.Coil || _untangle ? Mathf.Max(1f, _stretch * _radius / ringHoldRadius) : 1f;
        bool inside = Time.time < _ringUntil || _untangle
            || _pattern == Pattern.Coil && (_act == Act.Coil || _act == Act.CoilHold || _act == Act.CoilLunge || _act == Act.Open);
        if (!_orbit && Camera.main) Camera.main.TryGetComponent(out _orbit);
        if (!_orbit) return;
        _orbit.ringCenter = _center;
        _orbit.ringRadius = inside ? _radius - _boss.bodyRadius - 0.5f : 0f;
    }

    void Coil(float dt)
    {
        if (CoilEscaped()) return;
        HoldInside();
        _boss.roar = 0.3f;
        // 다 감고 고개를 안쪽으로 돌리는 끝자락에서는 느려짐 (머리가 한순간에 홱 꺾이며 멈추지 않게)
        _speed = Mathf.Min(_speed, Mathf.Max(10f, (_boss.Path.End - _boss.headAt) * 7f));
        if (!Advance(dt, ringSpeed, ChargeAcceleration)) return;
        _act = Act.CoilHold;
        _clock = 0f;
        _speed = 0f;
        _locked = false;
        _ring = _boss.Path.Snapshot();
        _boss.Voice("Boss_RoarLong");
    }

    void CoilHold(float dt)
    {
        if (CoilEscaped()) return;
        HoldInside();
        _clock += dt;
        float k = Mathf.Clamp01(_clock / coilHold);
        // 원이 서서히 좁아짐. 늘인 몸도 같은 비율로 줄여 겹치지 않게
        float squeeze = Mathf.Lerp(1f, ringEndRadius / ringHoldRadius, k);
        _radius = ringHoldRadius * squeeze;
        _boss.Path.Squeeze(_ring, _center, squeeze);
        _boss.headAt = _boss.Path.End;
        _boss.stretchTo = Mathf.Max(1f, _stretch * squeeze);
        _boss.roar = Mathf.Min(1f, k * 3f);   // 입을 벌려 눈이 드러남
        CameraEffects.Current?.Windup(k * 0.8f);
        if (!_locked && _clock >= coilHold - 0.9f)
        {
            _locked = true;
            Vector3 d = Focus - _center;
            d.y = 0f;
            _aim = d.magnitude < ringRadius ? Ground(Focus) : _center;
            ClearMarks();
            _marks.Add(HazardShapes.Disc(_aim));
            _boss.Voice("Boss_Feint");
        }
        // 고리 안에 있으면 덮치기는 피할 수 없음: 경고 원이 끝까지 따라감
        if (_locked && InsideCoil()) _aim = Ground(_player.position);
        if (_locked && _marks.Count > 0)
        {
            _marks[0].position = _aim + Vector3.up * 0.1f;
            float size = 10f * Mathf.Clamp01((_clock - (coilHold - 0.9f)) / 0.9f);
            _marks[0].localScale = new Vector3(size, 0.01f, size);
        }
        if (k < 1f) return;

        _act = Act.CoilLunge;
        _boss.strike = chargeStrike;
        _boss.Voice("Boss_Lunge");
        Vector3 to = _aim + Vector3.up * CrawlHeight;
        var path = _boss.Path;
        path.CurveTo(to, Flat(to - path.EndPoint) - Vector3.up * 0.3f, 3f, 3f);
    }

    void CoilLunge(float dt)
    {
        if (!Advance(dt, coilLungeSpeed, ChargeAcceleration)) return;
        _boss.strike = 1f;
        _speed = 0f;
        CameraEffects.Current?.Slam(1f);
        _hole.Dust(8, 5f * S, 1.5f, 3f, _aim);
        Vector3 away = _player.position - _center;
        away.y = 0f;
        var vitals = HazardShapes.VitalsOf(_player);
        int damage = CoilHitDamage;
        if (InsideCoil() && vitals && vitals.TakeHit(damage, away.normalized, true, true, unavoidable: true)) Debug.Log($"[보스 피해] 똬리 조이기에 맞음 / 피해 {damage}");
        ClearMarks();
        StartOpen(1f);
    }

    bool InsideCoil()
    {
        Vector3 d = _player.position - _center;
        d.y = 0f;
        return d.magnitude < ringRadius;
    }

    void OnHeadShot()
    {
        if (_act != Act.Coil && _act != Act.CoilHold && _act != Act.CoilLunge) return;   // 덮쳐 오는 머리를 맞혀도 셈
        _hits2++;
        Debug.Log($"[보스] 똬리 중 헤드샷 {_hits2}/{coilBreakHits}");
        if (_hits2 < coilBreakHits) return;
        // 똬리를 풀고 땅속으로. 가운데의 플레이어 쪽이 아니라 감던 방향(옆)으로 파고듦
        Vector3 along = Vector3.Cross(Vector3.up, Flat(_boss.HeadPosition - _center));
        _boss.Path.Cut(_boss.headAt);
        _boss.strike = 1f;
        EndPattern(along);
    }
}
