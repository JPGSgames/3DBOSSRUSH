using UnityEngine;

/// <summary>
/// 땅에 구멍을 내고 솟아 있는 지렁이 보스의 몸. 모델에 애니메이션이 없어서 뼈를 코드로 움직입니다.
/// 구멍에서 나온 길이(extension)와 고개를 숙인 정도(curl)로 몸의 곡선을 만들고 뼈를 그 위에 늘어놓습니다.
/// 쫓아다닐 때(WormChase)는 머리가 지나온 길(WormPath)을 몸통이 그대로 따라갑니다.
/// 대기 · 피격 · 쓰러짐은 스스로 하고, 등장 연출은 BossEntrance가 값을 움직입니다. 구멍 · 돌 · 먼지는 WormHole이 그립니다.
/// 수치는 모두 임시 값입니다.
/// </summary>
[RequireComponent(typeof(BossTarget), typeof(WormHole))]
public class WormBoss : MonoBehaviour
{
    [Tooltip("FBX 모델 (뼈: head → body → body.001 … tail)")]
    public Transform model;

    [Header("Pose")]
    [Tooltip("땅 위로 나와 있는 몸 길이 (m)")]
    public float standLength = 13f;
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

    /// <summary>완전히 땅속에 숨는 길이</summary>
    public const float HiddenLength = -4.5f;

    // 등장 연출이 움직이는 값
    [System.NonSerialized] public float extension;
    [System.NonSerialized] public float curl = 1f;
    [System.NonSerialized] public float spin;
    [System.NonSerialized] public float roar;

    // 돌진(WormChase)이 움직이는 값
    /// <summary>머리를 플레이어 쪽으로 돌려 노려보는 정도 (0~1)</summary>
    [System.NonSerialized] public float stare;
    /// <summary>몸에 닿았을 때 피해의 배수</summary>
    [System.NonSerialized] public float strike = 1f;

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

    public BossTarget Target { get; private set; }
    public Vector3 HeadPosition => _points[0];

    const int MaxJoints = 18;
    const float SampleStep = 0.25f;
    const float TouchRadius = 0.45f; // 플레이어 몸 반지름
    const float MouthDepth = 1.9f;   // 모델의 입 가장자리: 머리 뼈에서 앞으로
    const float MouthRadius = 1.3f;  // 입이 벌어진 반지름
    const float FlopTime = 4f;       // 쫓아다니다 쓰러질 때 몸이 늘어지는 시간

    readonly Transform[] _joints = new Transform[MaxJoints];
    readonly Quaternion[] _rest = new Quaternion[MaxJoints];
    readonly float[] _offset = new float[MaxJoints]; // 머리 뼈에서 몸을 따라 잰 거리
    readonly Vector3[] _points = new Vector3[MaxJoints];
    int _count;
    Transform _eye;
    Quaternion _eyeRest;
    Vector3 _eyeScale;

    Quaternion _headFrame;

    readonly Vector3[] _curve = new Vector3[128];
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
    float _fall;       // 0 = 서 있음, 1 = 뒤로 쓰러짐
    float _fallClock;
    bool _ready;

    void Awake()
    {
        Target = GetComponent<BossTarget>();
        Target.useBodyTilt = false;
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

        FindJoints();
        _ready = _count > 1;
        if (!_ready)
        {
            Debug.LogError("[WormBoss] 모델에서 head / body 뼈를 찾지 못했습니다.", this);
            return;
        }
        BuildColliders();
        foreach (var r in model.GetComponentsInChildren<SkinnedMeshRenderer>()) r.updateWhenOffscreen = true;
        Stand();
    }

    void OnEnable()
    {
        Target.Damaged += OnDamaged;
        Target.Restored += OnRestored;
    }

    void OnDisable()
    {
        Target.Damaged -= OnDamaged;
        Target.Restored -= OnRestored;
    }

    // ───────────────────────── 상태 ─────────────────────────

    /// <summary>땅속에 숨음 (등장 전)</summary>
    public void Hide()
    {
        if (!_ready) return;
        LeavePath();
        extension = HiddenLength;
        curl = spin = roar = 0f;
        model.gameObject.SetActive(false);
        _hole.ResetAll(0f);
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
    public void Rumble(float strength) => _hole.Rumble(_hole.Home, strength);

    /// <summary>땅을 뚫고 나오는 순간</summary>
    public void BurstOut()
    {
        model.gameObject.SetActive(true);
        _hole.Burst(_hole.Home, 1f);
    }

    /// <summary>서 있는 자세 그대로 길을 만들어 따라가기 시작함. groundAt = 길이 구멍을 지나는 거리</summary>
    public void StartPath(out float groundAt)
    {
        Vector3 ground = transform.position;
        float below = BodyLength - extension + 4f;
        var path = new WormPath(ground + Vector3.down * below, Vector3.up, Frame(0f) * Vector3.up);
        path.LineTo(ground);
        groundAt = path.End;
        int n = Mathf.FloorToInt(extension / SampleStep);
        for (int i = 1; i <= n; i++) path.LineTo(_curve[i]);
        path.LineTo(_points[0]);
        Path = path;
        headAt = path.End;
    }

    void LeavePath()
    {
        Path = null;
        _flop = -1f;
        stare = 0f;
        strike = 1f;
        _eruptFor = 0f;
    }

    void OnDamaged(Vector3 direction)
    {
        _recoilVelocity += recoilAngle * 9f;
        _fallClock = 0f;
        if (Target.IsDead) CameraEffects.Current?.BossDeath(); // 죽은 보스는 더 맞지 않으므로 한 번만 불림
    }

    void OnRestored()
    {
        _recoil = _recoilVelocity = 0f;
        _fallClock = Target.IsDead ? fallTime : 0f;
        _fall = Target.IsDead ? 1f : 0f;
        Stand();
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime * TimeStop.WorldScale;   // 시간 정지 스킬 중에는 보스가 멈춤
        if (!_ready || dt <= 0f) return;

        if (Path != null)
        {
            if (Target.IsDead) Flop(dt);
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
        Pose();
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
            }
        }
        if (_flop >= FlopTime) return;
        bool was = _flop < 0.7f;
        _flop += dt;
        if (was && _flop >= 0.7f) Land();

        float damp = Mathf.Pow(_flop > 1f ? 0.02f : 0.35f, dt);
        for (int i = 0; i < _count; i++)
        {
            Vector3 move = (_points[i] - _last[i]) * damp;
            _last[i] = _points[i];
            _points[i] += _buried[i] ? Vector3.zero : move + Vector3.down * (16f * dt * dt);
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

    void Pull(int a, int b, float length, float stiffness, bool onlyPush = false)
    {
        Vector3 d = _points[b] - _points[a];
        float now = d.magnitude;
        if (now < 1e-4f) { if (length > 0.01f) _points[b] += Vector3.forward * 0.01f; return; }
        if (onlyPush && now >= length) return;
        // 땅속에 묻힌 마디는 거의 움직이지 않음
        float wa = _buried[a] ? 0.05f : 1f, wb = _buried[b] ? 0.05f : 1f;
        d *= (now - length) / now * stiffness / (wa + wb);
        _points[a] += d * wa;
        _points[b] -= d * wb;
    }

    /// <summary>쓰러진 몸이 바닥에 닿는 순간의 먼지</summary>
    void Land()
    {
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
        pitch += 4f * v * curl * Mathf.Sin(time * 1.3f + v * 3f);
        pitch -= _recoil * v;
        pitch -= 34f * roar * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 1f, v)); // 포효할 때 고개를 들어 입을 정면으로
        float side = 7f * v * curl * Mathf.Sin(time * 0.8f + v * 2.5f);
        side += 3f * roar * v * Mathf.Sin(time * 46f);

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

    void Pose()
    {
        if (Path == null) PlaceStanding();
        else if (_flop < 0f)
            for (int i = 0; i < _count; i++) _points[i] = Path.Position(headAt - _offset[i]);

        // 부모(머리)부터 차례로 놓아야 자식 위치가 어긋나지 않음
        for (int i = 0; i < _count; i++)
        {
            Vector3 up = Path == null ? Frame(extension - _offset[i]) * Vector3.up : Path.Up(headAt - _offset[i]);
            Vector3 along = i + 1 < _count ? _points[i] - _points[i + 1] : _points[i - 1] - _points[i];
            if (i == 0) // 머리 뼈와 첫 몸 뼈는 같은 자리라 길의 방향을 씀
                along = Path == null ? Frame(extension) * Vector3.forward
                    : _flop < 0f ? Path.Direction(headAt) : _points[0] - _points[2];
            Quaternion frame = Quaternion.LookRotation(along, up);
            if (i == 0)
            {
                if (stare > 0f && _player && !Target.IsDead)
                    frame = Quaternion.RotateTowards(frame, Quaternion.LookRotation(PhantomDecoy.FocusOr(_player.position) + Vector3.up - _points[0], up), 40f * stare);
                _headFrame = frame;
            }
            _joints[i].SetPositionAndRotation(_points[i], frame * _rest[i]);
        }

        PoseEye();
        PlaceColliders();
        ReportBody();
    }

    /// <summary>구멍에서 솟아 있는 자세</summary>
    void PlaceStanding()
    {
        _curve[0] = transform.position;
        int samples = Mathf.Clamp(Mathf.CeilToInt(extension / SampleStep) + 2, 2, _curve.Length);
        for (int i = 1; i < samples; i++)
            _curve[i] = _curve[i - 1] + Frame((i - 0.5f) * SampleStep) * Vector3.forward * SampleStep;
        for (int i = 0; i < _count; i++) _points[i] = PointAt(extension - _offset[i]);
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

    /// <summary>입 안의 눈이 플레이어를 쳐다봄. 포효할 때 부릅뜸</summary>
    void PoseEye()
    {
        if (!_eye) return;
        Quaternion head = _headFrame;
        Quaternion look = head;
        if (_player && !Target.IsDead)
            look = Quaternion.RotateTowards(head,
                Quaternion.LookRotation(PhantomDecoy.FocusOr(_player.position) + Vector3.up - _eye.position, head * Vector3.up), 16f);
        _eye.rotation = look * _eyeRest;
        _eye.localScale = _eyeScale * (1f + 0.12f * roar);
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
            Vector3 a, b; // 마디의 앞뒤 끝
            if (i == 0)
            {
                Vector3 forward = _headFrame * Vector3.forward;
                a = _points[0] + forward * 1.2f;
                b = _points[0];
            }
            else
            {
                a = _points[i - 1];
                b = _points[i];
            }
            bool on = solid && Mathf.Max(a.y, b.y) > ground;
            if (c.enabled != on) c.enabled = on;
            if (!on) continue;
            c.transform.SetPositionAndRotation((a + b) * 0.5f, Quaternion.LookRotation(a - b));
            // 환영 분신에 닿으면 분신이 터져 보스가 폭발 피해를 입음
            if (PhantomDecoy.Current != null) PhantomDecoy.Current.TouchedBy(a, b, bodyRadius, Target);
            if (!_playerBody) continue;

            // 움직이는 몸에 끼이지 않게, 막는 대신 옆으로 밀어냄 (껐다 켠 충돌체는 무시 설정이 풀려서 매번 알려 줌)
            if (_playerBody.enabled) Physics.IgnoreCollision(c, _playerBody, true);
            Vector3 push = PushOut(a, b);
            if (push.sqrMagnitude > shove.sqrMagnitude) shove = push;
        }
        if (!_mover || shove == Vector3.zero || GameMenu.IsOpen || _mover.Dead) return;
        _mover.Shove(Vector3.ClampMagnitude(shove, pushSpeed * Time.deltaTime));
        // 가만히 서 있을 때(싸움 시작 직후)는 닿아도 아프지 않음
        if (Path == null || !_vitals) return;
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
        _vitals.TakeHit(Mathf.RoundToInt(touchDamage * strike), away, charged || erupted);
    }

    /// <summary>플레이어가 마디(a–b)에 파고든 만큼의 수평 방향</summary>
    Vector3 PushOut(Vector3 a, Vector3 b)
    {
        Vector3 player = _playerBody.bounds.center;
        Vector3 ab = b - a;
        float k = Mathf.Clamp01(Vector3.Dot(player - a, ab) / Mathf.Max(1e-4f, ab.sqrMagnitude));
        Vector3 away = player - (a + ab * k);
        // 플레이어는 세로로 긴 몸: 높이 차이는 키의 절반만큼 깎아 줌
        float up = Mathf.Max(0f, Mathf.Abs(away.y) - _playerBody.height * 0.5f + TouchRadius);
        float reach = bodyRadius + TouchRadius;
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
            c.height = i == 0 ? 4f : _offset[i] - _offset[i - 1] + bodyRadius * 1.6f;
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
    Vector3 EyeCenter => _eye.position + _eye.rotation * Quaternion.Inverse(_eyeRest) * Vector3.forward * 0.35f;

    void OnDrawGizmosSelected()
    {
        if (!_eye) return;
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(EyeCenter, eyeRadius);
    }
}
