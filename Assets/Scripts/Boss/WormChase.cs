using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 지렁이 보스의 이동. 플레이어 근처 아무 곳에나 마커를 만들고, 머리가 닿으면 플레이어 근처에 새 마커를 만들어 계속 쫓아다닙니다.
/// 마커마다 땅속과 땅 위를 번갈아 갑니다: 땅속으로 마커 밑까지 가서 뚫고 나옴 → 땅 위로 다음 마커까지 가서(뛰어넘거나 기어감) 파고듦.
/// 가끔은 돌진합니다: 플레이어와 떨어진 곳에서 솟아 노려보며 몸을 움츠렸다가(예고), 플레이어가 있던 곳을 바닥에 붙어 빠르게 뚫고 지나감.
/// 플레이어가 올라타면(WormBoss.ridden) 쫓기를 멈추고 고개를 높이 든 채 버티며 몸부림치고(WormRider), 떨어지면 다시 쫓습니다.
/// 마커는 게임 화면에는 안 보이고 씬 뷰에서 기즈모로 보입니다. 몸에 닿은 피해는 WormBoss가 줍니다. 수치는 모두 임시 값입니다.
/// </summary>
[RequireComponent(typeof(WormBoss))]
public class WormChase : MonoBehaviour
{
    [Tooltip("싸움이 시작된 뒤 쫓아오기 전까지 서 있는 시간 (초)")]
    public float startDelay = 1.5f;

    [Header("Marker")]
    [Tooltip("마커와 플레이어 사이 거리 (m)")]
    public float markerMin = 3.5f;
    public float markerMax = 10f;
    [Tooltip("마커 사이의 가장 짧은 거리 (m). 몸이 꺾이지 않게")]
    public float markerSpacing = 11f;

    [Header("Speed (m/s)")]
    public float underSpeed = 26f;
    public float leapSpeed = 13f;
    public float crawlSpeed = 10f;
    public float acceleration = 25f;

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

    [Header("올라탔을 때")]
    [Tooltip("플레이어가 올라타면 머리를 드는 높이 (m, 임시 값)")]
    public float rideRearHeight = 7f;

    [Header("Underground (땅속)")]
    [Tooltip("튀어나오기 몇 m 전부터 그 자리에 경고 원을 보여 줄지 (땅속 속도 26 m/s면 30 m ≈ 1.2초). 임시 값")]
    public float warnLead = 30f;

    public Vector3 Marker { get; private set; }
    public bool Chasing => _boss && _boss.Path != null;
    /// <summary>지금까지 닿은 마커 수</summary>
    public int MarkersReached { get; private set; }

    enum Act { Roam, ToCharge, Rear, Windup, Charge, Ridden, Stunned }
    /// <summary>지금 돌진(예고 포함)하는 중인지</summary>
    public bool Charging => _act == Act.Rear || _act == Act.Windup || _act == Act.Charge;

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
    }

    readonly List<Crossing> _crossings = new List<Crossing>();
    readonly RaycastHit[] _hits = new RaycastHit[16];
    readonly Collider[] _overlaps = new Collider[16];

    WormBoss _boss;
    WormHole _hole;
    WormBurrow _burrow;
    Transform _player;
    /// <summary>보스가 노리는 자리: 환영 분신이 있으면 분신, 없으면 플레이어</summary>
    Vector3 Focus => PhantomDecoy.FocusOr(_player.position);
    float _waited, _speed, _legSpeed, _dustTime;
    bool _under;
    Act _act;
    int _rested;       // 마지막 돌진 뒤 평소처럼 솟아오른 수
    float _windup, _windupAt;
    bool _passed;      // 돌진하는 머리가 플레이어를 지나쳤는지

    void Awake()
    {
        _boss = GetComponent<WormBoss>();
        _hole = GetComponent<WormHole>();
        _burrow = GetComponent<WormBurrow>();
        if (!_burrow) _burrow = gameObject.AddComponent<WormBurrow>();
        var player = FindFirstObjectByType<SimplePlayerMover>();
        if (player) _player = player.transform;
    }

    // WormBoss.LateUpdate가 몸을 놓기 전에 머리를 움직임
    void Update()
    {
        float dt = Time.deltaTime * _boss.Target.SpeedScale * TimeStop.WorldScale * Difficulty.BossSpeed;   // 난이도: 쉬움은 느리게, 어려움은 빠르게   // 둔화면 느리게, 경직이면 멈춤
        if (!_player || dt <= 0f || GameMenu.IsOpen || _boss.Target.IsDead) return;

        if (!Chasing)
        {
            // 서 있는 자세로 되돌려지면(새 게임 · 불러오기) 여기서 다시 시작
            _crossings.Clear();
            _waited += dt;
            if (_waited < startDelay) return;
            Begin();
        }

        // 기절: 그 자리에 누워 멈춤. 깨어나면 올라타 있으면 고개를 들고, 아니면 다시 쫓음
        if (_boss.Stunned)
        {
            if (_act != Act.Stunned) LieDown();
            UpdateCrossings(dt);
            return;
        }
        if (_act == Act.Stunned)
        {
            _act = Act.Roam;
            if (!_boss.ridden) Resume(true);
        }
        if (_boss.ridden && _act != Act.Ridden) StartRidden();
        if (_act == Act.Ridden) Ridden(dt);
        else if (_act == Act.Rear) RearUp(dt);
        else if (_act == Act.Windup) Windup(dt);
        else
        {
            _speed = Mathf.MoveTowards(_speed, _legSpeed, (_act == Act.Charge ? ChargeAcceleration : acceleration) * dt);
            _boss.headAt += _speed * dt;
            // 입이 마커에 닿으면 새 마커
            if (_boss.Path.End - _boss.headAt <= MouthLength + 0.5f) ReachMarker();
        }
        _boss.stare = Mathf.MoveTowards(_boss.stare, _act == Act.Rear || _act == Act.Windup ? 1f : 0f, dt * 4f);
        if (_act != Act.Windup) _boss.roar = Mathf.MoveTowards(_boss.roar, 0f, dt * 3f);

        UpdateCrossings(dt);
        TrailDust(dt);
        ShakeCamera();
        _boss.Path.Forget(_boss.headAt - _boss.BodyLength - 3f);
    }

    void Begin()
    {
        _waited = 0f;
        _speed = 0f;
        MarkersReached = 0;
        _act = Act.Roam;
        _rested = 0;
        _boss.StartPath(out float groundAt);
        _crossings.Clear();
        _crossings.Add(new Crossing { at = groundAt, point = transform.position, ring = _hole.Home, open = true });

        // 서 있던 높이에서 첫 마커로 내리꽂음
        _under = false;
        _legSpeed = leapSpeed;
        Marker = PickMarker(_boss.HeadPosition, true);
        _boss.Path.CurveTo(Marker, Arrive(_boss.HeadPosition, Marker, -1f), 4f, 6f);
        AddCrossing();
    }

    void ReachMarker()
    {
        MarkersReached++;
        Vector3 from = Marker;
        _under = !_under;
        _boss.strike = 1f;
        if (_act == Act.ToCharge)
        {
            Rear(from);
            return;
        }
        _act = Act.Roam;
        if (_under && _rested >= chargeRest && Random.value < chargeChance && PickChargeStart(from, out Vector3 start))
        {
            _act = Act.ToCharge;
            _rested = 0;
            Marker = start;
        }
        else
        {
            if (_under) _rested++;
            Marker = PickMarker(from, !_under);
        }
        if (_under) Dig();
        else SurfaceTo(from);
        AddCrossing();
    }

    // ───────────────────────── 올라탔을 때 ─────────────────────────

    /// <summary>가던 길을 버리고, 땅 위로 고개를 높이 들어 버팀 (땅속이었으면 먼저 뚫고 나옴)</summary>
    void StartRidden()
    {
        _act = Act.Ridden;
        _boss.strike = 1f;
        var path = _boss.Path;
        path.Cut(_boss.headAt);
        // 아직 닿지 않은 구멍은 취소
        for (int i = _crossings.Count - 1; i >= 0; i--)
        {
            if (_crossings[i].open) continue;
            if (_crossings[i].ring != null) _hole.Close(_crossings[i].ring);
            _crossings.RemoveAt(i);
        }
        _under = false;
        float ground = transform.position.y;
        Vector3 dir = Flat(path.EndDirection);
        if (path.EndPoint.y < ground + 0.5f)
        {
            Marker = Ground(path.EndPoint + dir * 3f);
            path.CurveTo(Marker, Vector3.up, 2f, 2f);
            AddCrossing();
        }
        Vector3 top = Ground(path.EndPoint + dir * 3f * S) + Vector3.up * (rideRearHeight * S);
        path.CurveTo(top, (dir + Vector3.up * 0.4f).normalized, 3f * S, 3f * S);
        _speed = Mathf.Min(_speed, 8f);
    }

    void Ridden(float dt)
    {
        float left = _boss.Path.End - _boss.headAt;
        _speed = Mathf.Min(Mathf.MoveTowards(_speed, 9f, acceleration * dt), Mathf.Sqrt(2f * 30f * Mathf.Max(0f, left)) + 0.3f);
        _boss.headAt += Mathf.Min(left, _speed * dt);
        if (_boss.ridden) return;
        // 떨어뜨림: 처음처럼 높은 데서 첫 마커로 내리꽂고 다시 쫓음
        Resume(false);
    }

    /// <summary>다시 쫓기 시작: 첫 마커로 내리꽂음. rise면 누운 자리에서 먼저 고개를 듦</summary>
    void Resume(bool rise)
    {
        _act = Act.Roam;
        _under = false;
        _rested = 0;
        _speed = 0f;
        _legSpeed = leapSpeed;
        var path = _boss.Path;
        if (rise)
        {
            Vector3 dir = Flat(path.EndDirection);
            path.CurveTo(Ground(path.EndPoint + dir * 2f * S) + Vector3.up * (4.5f * S), (dir + Vector3.up * 1.2f).normalized, 1.5f * S, 2f * S);
        }
        Marker = PickMarker(_boss.HeadPosition, true);
        path.CurveTo(Marker, Arrive(path.EndPoint, Marker, -1f), 4f * S, 6f * S);
        AddCrossing();
    }

    /// <summary>기절해 쓰러짐: 가던 길과 아직 안 닿은 구멍을 버림</summary>
    void LieDown()
    {
        _act = Act.Stunned;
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

    /// <summary>구멍에서 솟아 머리를 플레이어 쪽으로 듦</summary>
    void Rear(Vector3 from)
    {
        _act = Act.Rear;
        Vector3 toward = Flat(Focus - from);
        _boss.Path.CurveTo(from + Vector3.up * (6.5f * S) + toward * (4.5f * S), toward - Vector3.up * 0.25f, 5f * S, 4f * S);
    }

    void RearUp(float dt)
    {
        CameraEffects.Current?.Windup(0.4f); // 솟아 노려볼 때부터 조여듦
        float left = _boss.Path.End - _boss.headAt;
        _speed = Mathf.Min(_speed, Mathf.Sqrt(2f * 40f * Mathf.Max(0f, left)) + 0.5f); // 다 솟으면 멈춤
        _boss.headAt += Mathf.Min(left, _speed * dt);
        if (_boss.Path.End - _boss.headAt > 0.05f) return;
        _act = Act.Windup;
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
            Vector3 hole = _crossings[_crossings.Count - 1].point;
            _hole.Dust(1, 2.5f, 1f, 2.2f, hole);
            if (Random.value < 0.6f) _hole.Pebbles(1, hole);
        }
        if (k >= 1f) StartCharge();
    }

    /// <summary>지금 플레이어가 있는 곳을 향해 길을 정함. 달려드는 동안에는 방향을 바꾸지 않아 옆으로 피할 수 있음</summary>
    void StartCharge()
    {
        _act = Act.Charge;
        _legSpeed = chargeSpeed;
        _boss.strike = chargeStrike;
        _passed = false;
        CameraEffects.Current?.Slam(0.75f); // 튀어나가는 순간
        var path = _boss.Path;
        Vector3 from = Ground(path.EndPoint);
        Vector3 to = Focus - from;
        to.y = 0f;
        Vector3 toward = Flat(to);
        // 벽이나 기둥 앞에서 파고듦
        float length = to.magnitude + chargePast;
        Vector3 high = Vector3.up * (2.6f * S);
        int count = Physics.SphereCastNonAlloc(from + high, 1.6f * S, toward, _hits, length + 3f, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
            if (_hits[i].distance > 0f && IsTerrain(_hits[i].collider)) length = Mathf.Min(length, _hits[i].distance - 1f);
        length = Mathf.Max(length, 13f);

        Marker = Ground(from + toward * length);
        Vector3 crawl = Vector3.up * CrawlHeight;
        path.CurveTo(Ground(from + toward * 8f) + crawl, toward, 3f, 4f);
        path.LineTo(Marker - toward * 4f + crawl);
        path.CurveTo(Marker, (toward - Vector3.up * 1.3f).normalized, 2.5f, 2f);
        AddCrossing();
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
        _boss.Path.CurveTo(Marker, Arrive(Marker, Focus, 1f), diveDepth / 0.7f);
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

        // 나와서 엎드림 → 좌우로 구불거리며 기어감 → 파고듦
        _legSpeed = crawlSpeed;
        Vector3 side = Vector3.Cross(Vector3.up, forward);
        Vector3 start = from + forward * 7f + Vector3.up * CrawlHeight;
        Vector3 end = Marker - forward * 5f + Vector3.up * CrawlHeight;
        path.CurveTo(start, forward, 4.5f, 3f);
        float length = Vector3.Distance(start, end);
        float sign = Random.value < 0.5f ? -1f : 1f;
        int n = Mathf.CeilToInt(length / 0.5f);
        for (int i = 1; i <= n; i++)
        {
            float k = (float)i / n;
            float fade = Mathf.SmoothStep(0f, 1f, Mathf.Min(k, 1f - k) * 4f); // 처음과 끝은 곧게
            path.LineTo(Vector3.Lerp(start, end, k) + side * (sign * crawlSway * fade * Mathf.Sin(k * length / 15f * Mathf.PI * 2f)));
        }
        path.CurveTo(Marker, (forward - Vector3.up * 1.3f).normalized, 2.5f, 2f);
    }

    // ───────────────────────── 마커 ─────────────────────────

    /// <summary>플레이어 근처의 바닥에서 아무 곳이나. 벽 너머나 기둥에 걸리는 곳은 피함</summary>
    // 지렁이가 둘일 때(매우 어려움) 서로 같은 곳으로 내리꽂거나 같은 구멍에서 나오지 않게 서로의 마커를 피함
    static readonly System.Collections.Generic.List<WormChase> Others = new System.Collections.Generic.List<WormChase>();
    const float OtherSpacing = 14f;   // 다른 지렁이의 마커 · 머리에서 이만큼은 떨어지게 (m, 임시 값)

    void OnEnable() { if (!Others.Contains(this)) Others.Add(this); }
    void OnDisable() => Others.Remove(this);

    /// <summary>다른 지렁이와 너무 가까운 정도 (0 = 충분히 멈, 클수록 가까움)</summary>
    float OtherPenalty(Vector3 point)
    {
        float penalty = 0f;
        foreach (var other in Others)
        {
            if (other == this || other == null || !other.Chasing) continue;
            Vector3 a = other.Marker - point;
            Vector3 b = other._boss.HeadPosition - point;
            a.y = b.y = 0f;
            float near = Mathf.Min(a.magnitude, b.magnitude);
            if (near < OtherSpacing) penalty += (OtherSpacing - near) * 2f;
        }
        return penalty;
    }

    Vector3 PickMarker(Vector3 from, bool overGround)
    {
        Vector3 player = Focus;
        Vector3 heading = _boss.Path.EndDirection;
        heading.y = 0f;
        Vector3 best = player;
        float bestScore = float.NegativeInfinity;
        for (int i = 0; i < 40; i++)
        {
            float angle = Random.value * 360f;
            Vector3 offset = Quaternion.Euler(0f, angle, 0f) * Vector3.forward * Random.Range(markerMin, markerMax);
            if (!FindGround(player + offset, out Vector3 point)) continue;
            if (Blocked(player + Vector3.up, point + Vector3.up * 2f, 0.3f)) continue;

            Vector3 flat = point - from;
            flat.y = 0f;
            float score = Mathf.Min(flat.magnitude - markerSpacing, 0f); // 너무 가까운 정도
            // 땅 위에서는 나온 방향에서 크게 꺾지 않게 (땅속에서는 깊이 돌 수 있음)
            if (overGround) score -= Mathf.Max(0f, Vector3.Angle(heading, flat) - 60f) * 0.1f;
            if (NearWall(point)) score -= 8f;
            score -= OtherPenalty(point);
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
                if (coming && left < 16f) // 나오기 전에 그 자리가 흔들려 피할 틈을 줌
                {
                    c.ring ??= _hole.Take(c.point);
                    _hole.Rumble(c.ring, 1f - Mathf.Clamp01(left / 16f));
                    CameraEffects.Current?.Rumble(c.point, 1f - Mathf.Clamp01(left / 16f));
                }
                if (left > 0f) continue;
                c.ring ??= _hole.Take(c.point);
                _hole.Burst(c.ring, coming ? 1f : 0.45f);
                if (c.emerges) _boss.Erupt(c.point);
                CameraEffects.Current?.Quake(c.point, coming ? 1f : 0.45f);
                c.open = true;
            }
            else if (_boss.headAt - c.at > _boss.BodyLength) // 꼬리까지 지나감
            {
                _hole.Close(c.ring);
                _crossings.RemoveAt(i);
            }
        }
    }

    /// <summary>땅속을 지나는 동안(과 바닥을 쓸며 돌진하는 동안) 땅에서 먼지가 올라와 위치를 알려 줌</summary>
    void TrailDust(float dt)
    {
        if (!_under && _act != Act.Charge) return;
        // 땅속 머리 위로 흙더미가 따라다님 (쏘면 맞음)
        Vector3 above = _boss.HeadPosition;
        if (_under && above.y < transform.position.y - 1.5f) _burrow.Follow(new Vector3(above.x, transform.position.y, above.z));
        _dustTime += dt;
        if (_dustTime < 0.05f) return;
        _dustTime = 0f;
        Vector3 head = _boss.HeadPosition;
        if (_under && head.y > transform.position.y - 2.5f) return;
        head.y = transform.position.y;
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

    void OnDrawGizmos()
    {
        if (!Application.isPlaying || !Chasing) return;
        Gizmos.color = _under ? new Color(1f, 0.5f, 0.1f) : Color.cyan;
        Gizmos.DrawSphere(Marker, 0.4f);
        Gizmos.DrawWireSphere(Marker, 1.5f);
        Gizmos.DrawLine(_boss.HeadPosition, Marker);
    }
}
