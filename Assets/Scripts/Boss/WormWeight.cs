using UnityEngine;

/// <summary>
/// 지렁이 몸의 무게와 힘. 길(WormPath) 위에 놓인 마디를 스프링으로 흔들어, 레일 위를 미끄러지는 느낌을 없앱니다.
/// - 관성: 휘는 길을 빠르게 지나면 몸이 바깥으로 쏠리고, 느려지면 무게로 처짐. 옆 마디로 번져 출렁임
/// - 충격: 땅에 파고들거나 솟는 순간의 울림이 몸을 타고 머리에서 꼬리로 지나감 (그 자리가 불룩해짐)
/// - 뱉기: 목을 뒤로 젖혀 모았다가 밑동부터 휘둘러 채찍처럼 던짐. 뱉을 덩어리가 목을 타고 올라옴
/// - 숙이기: 솟아서 노려볼 때 목 한 마디만 꺾이지 않고, 윗몸 전체를 고르게 휘어 숙임
/// - 버티기: 높이 솟아 멈추면 무게에 눌려 내려앉았다가 힘으로 밀어 올리고, 힘주는 동안 떪. 밑동은 조여져 굵어짐
/// 땅을 드나드는 자리에서는 흔들림이 0이라 몸이 구멍을 벗어나지 않습니다. 수치는 모두 임시 값입니다.
/// </summary>
[System.Serializable]
public class WormWeight
{
    [Tooltip("전체 세기 (0 = 예전처럼 길을 그대로 따라감)")]
    [Range(0f, 1.5f)] public float amount = 1f;
    [Tooltip("몸이 되돌아오는 빠르기 (1/초). 낮을수록 무겁고 크게 출렁임")]
    public float spring = 3.4f;
    [Tooltip("출렁임이 잦아드는 정도 (1 = 출렁이지 않음)")]
    [Range(0.05f, 1f)] public float damping = 0.3f;
    [Tooltip("옆 마디로 번지는 세기")]
    public float link = 34f;
    [Tooltip("몸을 끌어내리는 무게 (m/s², 크기 배율 1 기준)")]
    public float gravity = 4.5f;
    [Tooltip("휘는 길에서 바깥으로 쏠리는 세기")]
    public float swing = 1f;
    [Tooltip("파고들 때 몸을 타고 가는 충격의 세기 (m/s², 크기 배율 1 기준)")]
    public float shock = 26f;
    [Tooltip("가장 크게 벗어나는 거리 (m, 크기 배율 1 기준)")]
    public float reach = 1.1f;
    [Tooltip("힘줄 때 몸이 굵어지는 비율")]
    [Range(0f, 0.2f)] public float bulge = 0.09f;
    [Tooltip("힘주며 떠는 폭 (m, 크기 배율 1 기준)")]
    public float tremble = 0.008f;

    [Header("염산 뱉기")]
    [Tooltip("모을 때 몸을 뒤로 젖히는 각도 (도)")]
    public float spitDraw = 21f;
    [Tooltip("뱉을 때 앞으로 휘두르는 각도 (도)")]
    public float spitThrow = 19f;
    [Tooltip("뱉을 덩어리가 목을 타고 올라올 때 굵어지는 비율")]
    [Range(0f, 0.4f)] public float gulp = 0.2f;

    /// <summary>솟아서 플레이어를 노려보며 둥글게 숙이는 정도 (0~1)과 바라보는 곳. WormChase · WormBoss가 정함</summary>
    [System.NonSerialized] public float arch;
    [System.NonSerialized] public Vector3 gaze;
    [Tooltip("숙일 때 목 끝이 향하는 각도의 한계 (도, 0 = 똑바로 위, 90 = 수평)")]
    [System.NonSerialized] public float archMost = 120f;
    [Tooltip("솟은 길이 가운데 아래쪽 이만큼은 숙이지 않고 서 있음 (0~1). 클수록 머리가 높음")]
    [System.NonSerialized] public float archFrom = 0.35f;
    [Tooltip("휘는 구간의 길이(크기 배율 1 기준 1 m)마다 휘는 각도의 한계 (도). 작을수록 완만함")]
    [System.NonSerialized] public float archPer = 30f;
    [Tooltip("숙일 때 서 있는 아랫몸을 뒤로 젖히는 각도 (도). 클수록 머리가 플레이어에게서 물러남")]
    [System.NonSerialized] public float archLean = 22f;
    [Tooltip("플레이어가 옆으로 움직일 때 목이 좌우로 따라 도는 한계 (도)")]
    [System.NonSerialized] public float archSide = 25f;
    [Tooltip("목 끝에서 머리가 더 꺾일 수 있는 각도 (도)")]
    [System.NonSerialized] public float headTurn = 26f;

    const float WaveSpeed = 38f;    // 충격이 몸을 타고 가는 속도 (m/초)
    const float MaxSpeed = 20f;     // 쏠림을 셈할 때 치는 가장 빠른 속도 (순간적으로 튀는 동작에서 몸이 날아가지 않게)

    struct Pulse { public float front, strength, side; }

    Vector3[] _offset, _velocity, _rail;
    float[] _hold;                  // 마디가 흔들려도 되는 정도 (구멍 근처 0, 공중 1)
    /// <summary>마디마다 굵기 배율</summary>
    public float[] Girth { get; private set; }
    readonly Pulse[] _pulses = new Pulse[4];
    int _nextPulse;
    float _headWas, _speed, _live, _braceFor, _brace, _clock;
    bool _fresh = true;
    float _spitAt = -1f, _spitFirst, _spitGap;   // 뱉기 시작하고 흐른 시간 (음수 = 뱉지 않음)
    int _spitShots;
    bool _spitFed;
    float _bearing;                 // 숙이는 쪽 (도, 월드 기준)
    bool _archFresh = true;

    /// <summary>지금 몸이 길에서 벗어나 있는지</summary>
    public bool Moving => _live > 0.001f;

    public void Init(int count)
    {
        _offset = new Vector3[count];
        _velocity = new Vector3[count];
        _rail = new Vector3[count];
        _hold = new float[count];
        Girth = new float[count];
        for (int i = 0; i < count; i++) Girth[i] = 1f;
        Reset();
    }

    /// <summary>흔들림을 모두 지움 (길이 새로 만들어질 때)</summary>
    public void Reset()
    {
        // 굵기는 그대로 두어 천천히 돌아오게 함 (한 프레임에 홀쭉해지지 않게)
        for (int i = 0; i < _offset.Length; i++) _offset[i] = _velocity[i] = Vector3.zero;
        for (int i = 0; i < _pulses.Length; i++) _pulses[i].strength = 0f;
        _speed = _live = _braceFor = _brace = 0f;
        _spitAt = -1f;
        arch = 0f;
        _fresh = true;
    }

    /// <summary>머리에서 시작해 꼬리로 지나가는 충격</summary>
    public void Shock(float strength)
    {
        _pulses[_nextPulse] = new Pulse { front = 0f, strength = strength, side = _nextPulse % 2 == 0 ? 1f : -1f };
        _nextPulse = (_nextPulse + 1) % _pulses.Length;
    }

    /// <summary>뱉는 동안 매 프레임 부름: 시작하고 at초, 첫 발은 first초, 그다음은 gap초마다. 그만 부르면 휘두르던 힘으로 마저 움직임</summary>
    public void Spit(float at, float first, float gap, int shots)
    {
        _spitAt = at;
        _spitFirst = first;
        _spitGap = gap;
        _spitShots = shots;
        _spitFed = true;
    }

    /// <summary>뱉는 동작의 흐름: 0 = 가만히, -1 = 뒤로 젖혀 모음, +1 = 앞으로 휘두름. 뱉는 순간에 가장 빠르게 앞으로 지나감</summary>
    public static float Lash(float t, float first, float gap, int shots)
    {
        const float Before = 0.13f, After = 0.09f;   // 휘두르는 구간: 뱉기 전 · 뒤
        if (t <= 0f) return 0f;
        float from = 0f, start = 0f;
        for (int k = 0; k < shots; k++)
        {
            float release = first + k * gap;
            float draw = k == 0 ? -1.2f : -0.85f;                  // 첫 발은 크게 모음
            float fling = k == shots - 1 ? 1.15f : 0.85f;          // 마지막 발은 온 힘으로
            if (t < release - Before)
                // 다 젖힌 채 아주 잠깐 멈췄다가 휘두름
                return Mathf.Lerp(from, draw, Mathf.SmoothStep(0f, 1f, (t - start) / Mathf.Max(0.01f, (release - Before - start) * 0.92f)));
            if (t < release + After)
                return Mathf.Lerp(draw, fling, Mathf.SmoothStep(0f, 1f, (t - release + Before) / (Before + After)));
            from = fling;
            start = release + After;
        }
        return Mathf.Lerp(from, 0f, Mathf.SmoothStep(0f, 1f, (t - start) / 0.6f));
    }

    /// <summary>뱉을 덩어리가 along(머리에서 잰 거리)을 지나는 정도 (0~1)</summary>
    float Lump(float along)
    {
        const float Rise = 58f;    // 목을 타고 올라오는 속도 (m/초)
        float most = 0f;
        for (int k = 0; k < _spitShots; k++)
        {
            float left = _spitFirst + k * _spitGap - _spitAt;
            if (left < -0.06f || left > 0.42f) continue;
            float d = (along - left * Rise) / 3.6f;
            most = Mathf.Max(most, Mathf.Exp(-d * d) * (k == 0 ? 1.2f : 1f));
        }
        return most;
    }

    /// <summary>
    /// 길의 모양 대신, 아랫몸은 조금 뒤로 젖혀 세우고 윗몸은 마디마다 같은 각도로 조금씩 휘어 플레이어 쪽으로 숙임 (마디 길이는 그대로).
    /// 길을 그대로 따르면 솟는 구간과 앞으로 뻗는 구간이 만나는 마디 하나가 크게 접힘
    /// </summary>
    void Arch(WormPath path, float headAt, float[] along, Vector3[] points, int count, int root, float ground, float scale, float dt)
    {
        Vector3 ahead = path.EndDirection;
        ahead.y = 0f;
        if (arch <= 0f || root < 2 || ahead.sqrMagnitude < 1e-4f) { _archFresh = true; return; }
        // 땅 위로 나온 길이 (root는 땅보다 조금 위일 수 있으므로 땅에 닿는 마디까지 봄)
        float outside = along[root];
        for (int i = 1; i < count; i++)
        {
            if (_rail[i].y > ground) continue;
            outside = Mathf.Lerp(along[i], along[i - 1], Mathf.InverseLerp(_rail[i].y, _rail[i - 1].y, ground));
            break;
        }
        if (outside < 0.1f) return;

        Vector3 to = gaze - _rail[0];
        float want = Mathf.Atan2(ahead.x, ahead.z) * Mathf.Rad2Deg;
        if (to.x * to.x + to.z * to.z > 1f)
            want += Mathf.Clamp(Mathf.DeltaAngle(want, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg), -archSide, archSide);
        _bearing = _archFresh ? want : Mathf.LerpAngle(_bearing, want, 1f - Mathf.Exp(-6f * dt));
        _archFresh = false;

        Vector3 axis = Quaternion.Euler(0f, _bearing, 0f) * Vector3.right;
        Vector3 foot = Quaternion.AngleAxis(-archLean, axis) * path.Direction(headAt - outside * (1f - archFrom));   // 뒤로 젖힌 뒤, 휘기 시작하는 곳의 몸 방향
        float leaning = Mathf.Atan2(Vector3.Dot(foot, Vector3.Cross(axis, Vector3.up)), foot.y) * Mathf.Rad2Deg; // 거기서 이미 기운 각도
        float most = Mathf.Max(0f, Mathf.Min(Vector3.Angle(foot, to), archMost - leaning, archPer * outside * (1f - archFrom) / scale));
        Vector3 was = points[root], at = was;
        for (int i = root - 1; i >= 0; i--)
        {
            Vector3 d = points[i] - was, rail = _rail[i] - _rail[i + 1];
            was = points[i];
            float high = 1f - (along[i] + along[i + 1]) * 0.5f / outside;   // 0 = 땅, 1 = 머리
            float up = Mathf.InverseLerp(archFrom, 1f, high), k = Mathf.SmoothStep(0f, 1f, arch) * _hold[i];
            if (up > 0f && rail.sqrMagnitude > 1e-6f)
            {
                Vector3 goal = Quaternion.AngleAxis(most * up, axis) * foot;
                d = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(rail, goal), k) * d;
                // 무게로 처진 만큼은 반만 남김 (다 얹으면 목 끝이 다시 접힘)
                d = Vector3.Slerp(d, goal * d.magnitude, 0.5f * k);
            }
            else d = Quaternion.AngleAxis(-archLean * k * Mathf.InverseLerp(0f, archFrom, high), axis) * d;   // 땅에서부터 서서히 젖힘
            at += d;
            points[i] = at;
        }
    }

    /// <summary>
    /// 구멍을 축으로 몸을 앞뒤로 휘두름 (마디 길이는 그대로). 밑동이 먼저 움직이고 머리가 마지막에 따라와 채찍처럼 보임.
    /// 모을 때는 윗목이 앞으로 말려 S자가 되고(이미 숙인 목은 더 말지 않음), 뱉을 때는 윗목까지 앞으로 풀림(이미 숙인 목은 플레이어를 덮치지 않게 덜 휘두름)
    /// </summary>
    void Swing(Vector3[] points, int root, Vector3 lean, float ground, float scale)
    {
        lean.y = 0f;
        if (lean.sqrMagnitude < 1e-4f || root >= points.Length) return;
        Vector3 axis = Vector3.Cross(Vector3.up, lean.normalized);
        Vector3 was = points[root], at = was;
        for (int i = root - 1; i >= 0; i--)
        {
            float high = Mathf.Clamp01((_rail[i].y - ground) / (6f * scale));
            float lash = Lash(_spitAt + 0.09f * (1f - high), _spitFirst, _spitGap, _spitShots);
            float neck = Mathf.SmoothStep(0f, 1f, (high - 0.45f) / 0.5f);
            float angle = lash < 0f ? lash * spitDraw * (1f - Mathf.Lerp(1.7f, 0.9f, arch) * neck) : lash * spitThrow * (0.75f + 0.75f * neck) * Mathf.Lerp(1f, 0.7f, arch);
            Vector3 d = points[i] - was;
            was = points[i];
            at += Quaternion.AngleAxis(angle * _hold[i] * _hold[0] * amount, axis) * d;
            points[i] = at;
        }
    }

    /// <summary>버티는 힘의 되풀이: 천천히 처졌다가(1) 힘껏 밀어 올림(0). heave = 밀어 올리는 중인 정도</summary>
    public static float Effort(float time, out float heave)
    {
        // 주기가 어긋나는 느린 물결로 박자를 흩뜨려 기계처럼 반복되지 않게
        float p = Mathf.Repeat(time / 2.6f + 0.13f * Mathf.Sin(time * 0.37f), 1f);
        const float Sink = 0.7f;
        if (p < Sink)
        {
            heave = 0f;
            return Mathf.SmoothStep(0f, 1f, p / Sink);
        }
        float k = (p - Sink) / (1f - Sink);
        heave = Mathf.Sin(k * Mathf.PI);
        return 1f - Mathf.SmoothStep(0f, 1f, k);
    }

    /// <summary>
    /// points(길 위의 마디)를 흔들어 놓음. sway = 쏠림 · 처짐을 얹는 정도, brace = 솟아 버티는 정도 (0~1).
    /// </summary>
    public void Apply(WormPath path, float headAt, float[] along, Vector3[] points, int count,
        float ground, float radius, float mouth, float scale, float sway, float brace, float dt)
    {
        if (_fresh) { _headWas = headAt; _fresh = false; }
        float speed = Mathf.Min(Mathf.Abs(headAt - _headWas) / Mathf.Max(1e-4f, dt), MaxSpeed);
        _headWas = headAt;
        _speed = Mathf.Lerp(_speed, speed, 1f - Mathf.Exp(-14f * dt));
        _clock += dt;

        float want = Mathf.Max(sway, brace) * amount;
        _live = Mathf.MoveTowards(_live, want, dt * (want > _live ? 4f : 3f));
        _braceFor = brace > 0.01f ? _braceFor + dt : 0f;
        _brace = Mathf.MoveTowards(_brace, brace, dt * 6f);

        for (int i = 0; i < _pulses.Length; i++)
        {
            _pulses[i].front += WaveSpeed * dt;
            _pulses[i].strength *= Mathf.Exp(-1.1f * dt);
            if (_pulses[i].front > along[count - 1] + 15f) _pulses[i].strength = 0f;
        }

        float span = 1.5f * scale;
        for (int i = 0; i < count; i++)
        {
            _rail[i] = points[i];
            // 구멍 근처에서는 흔들리지 않음. 머리는 입 끝까지 봐야 파고들 자리에 정확히 들어감
            float at = headAt - along[i];
            float low = Mathf.Min(points[i].y, path.Position(at - span).y, path.Position(at + span).y);
            if (along[i] < mouth) low = Mathf.Min(low, path.Position(at + mouth).y);
            _hold[i] = Mathf.SmoothStep(0f, 1f, (low - ground) / (1.6f * scale));
        }

        // 힘을 덜 쓸 때(기어가기 · 돌진)는 빳빳해져 곧 길로 돌아옴
        float omega = Mathf.Lerp(10f, spring, Mathf.Clamp01(_live));
        float damp = 2f * Mathf.Lerp(1f, damping, Mathf.Clamp01(_live)) * omega;

        // 버티는 무게: 멈춘 직후 온 무게가 실려 내려앉고, 곧 힘으로 밀어 올린 뒤에는 처졌다 밀기를 되풀이
        float settle = Mathf.SmoothStep(0f, 1f, (_braceFor - 0.42f) / 0.25f);
        float effort = Effort(_braceFor, out float heave);
        float load = Mathf.Lerp(3.6f, -0.3f + 1.5f * effort, settle);
        float strain = _brace * Mathf.Max(Mathf.SmoothStep(0f, 1f, _braceFor / 0.25f) * (1f - 0.65f * settle), heave);

        int steps = Mathf.Clamp(Mathf.CeilToInt(dt / 0.008f), 1, 8);
        float h = Mathf.Min(dt, 0.064f) / steps;
        float limit = reach * scale;
        for (int s = 0; s < steps; s++)
        {
            for (int i = 0; i < count; i++)
            {
                Vector3 force = Vector3.zero;
                if (_live > 0f && _hold[i] > 0f)
                {
                    float at = headAt - along[i];
                    const float Bend = 2.5f;
                    Vector3 ahead = path.Position(at + Bend), back = path.Position(at - Bend);
                    // 길이 휘는 쪽의 반대로 쏠림 (v² × 휜 정도)
                    Vector3 curve = (ahead + back - 2f * _rail[i]) / (Bend * Bend);
                    force -= Vector3.ClampMagnitude(curve * (_speed * _speed * swing), 9f * scale) * (1f - _brace);
                    // 무게. 솟아 버틸 때는 높은 윗몸일수록 크게 실림
                    float high = Mathf.Clamp01((_rail[i].y - ground) / (6f * scale));
                    float weight = Mathf.Lerp(0.8f, load * high * high, _brace);
                    force += Vector3.down * (gravity * scale * weight);
                    Vector3 forward = ahead - back;
                    forward.y = 0f;
                    // 윗몸이 앞으로 처지는 만큼 가운데는 뒤로 버팀 (S자로 눌림)
                    if (_brace > 0f)
                    {
                        float middle = Mathf.Sin(Mathf.PI * high) * (1f - high * 0.4f);
                        Vector3 lean = path.Direction(headAt);
                        lean.y = 0f;
                        force += lean.normalized * (gravity * scale * load * _brace * (0.5f * high * high * high - 0.8f * middle));
                    }
                    Vector3 side = Vector3.Cross(Vector3.up, forward);
                    side = side.sqrMagnitude > 1e-4f ? side.normalized : Vector3.zero;
                    foreach (var p in _pulses)
                    {
                        if (p.strength <= 0.01f) continue;
                        float k = (along[i] - p.front) / (2.6f * scale);
                        if (k * k > 6f) continue;
                        force += (Vector3.up + side * (0.55f * p.side)) * (shock * scale * p.strength * Mathf.Exp(-k * k));
                    }
                    force *= _hold[i] * Mathf.Clamp01(_live);
                }
                // 옆 마디가 끌고 감
                Vector3 pull = Vector3.zero;
                if (i > 0) pull += _offset[i - 1] - _offset[i];
                if (i + 1 < count) pull += _offset[i + 1] - _offset[i];
                force += pull * link - _offset[i] * (omega * omega) - _velocity[i] * damp;
                _velocity[i] += force * h;
            }
            for (int i = 0; i < count; i++) _offset[i] += _velocity[i] * h;
        }

        for (int i = 0; i < count; i++)
        {
            // 멀리 갈수록 덜 가게 (딱 끊기지 않게)
            Vector3 o = _offset[i] * _hold[i];
            float m = o.magnitude;
            if (m > 1e-4f) o *= limit * (float)System.Math.Tanh(m / limit) / m;
            points[i] = _rail[i] + o;
        }

        // 머리가 공중에 떠 있으면(구멍에서 머리까지) 마디 사이 길이를 지킴: 늘어나는 대신 휨
        int root = 0;
        while (root < count - 1 && _hold[root] > 0f) root++;
        for (int i = root - 1; i >= 0; i--)
        {
            float length = Vector3.Distance(_rail[i], _rail[i + 1]);
            Vector3 d = points[i] - points[i + 1];
            if (length < 1e-3f || d.sqrMagnitude < 1e-6f) { points[i] = points[i + 1]; continue; }
            points[i] = Vector3.Lerp(points[i], points[i + 1] + d.normalized * length, _hold[0]);
        }

        Arch(path, headAt, along, points, count, root, ground, scale, dt);

        if (_spitAt >= 0f)
        {
            if (!_spitFed) _spitAt += dt;
            _spitFed = false;
            if (_spitAt > _spitFirst + _spitShots * _spitGap + 1f) _spitAt = -1f;
            else if (_live > 0f) Swing(points, root, path.Direction(headAt), ground, scale);
        }

        for (int i = 0; i < count; i++)
        {
            // 힘주며 떪: 높은 쪽일수록 크게. 두 박자를 섞어 웅웅거리지 않게
            float high = Mathf.Clamp01((_rail[i].y - ground) / (6f * scale));
            if (strain > 0.01f && _hold[i] > 0f)
            {
                float t = _clock * 62f - i * 0.9f;
                Vector3 side = Vector3.Cross(Vector3.up, path.Direction(headAt)).normalized;
                points[i] += (side * Mathf.Sin(t) + Vector3.up * (0.6f * Mathf.Sin(t * 0.73f + 1.3f)))
                    * (tremble * scale * strain * high * _hold[i] * amount);
            }
            // 길보다 땅속으로 더 내려가지 않음
            float floor = Mathf.Min(_rail[i].y, ground + radius * 0.95f);
            if (points[i].y < floor) points[i].y = floor;

            // 굵기: 버틸 때 밑동이 조여지고 힘이 아래에서 위로 올라감 / 충격이 지나가는 자리가 불룩해짐
            float girth = 0f;
            if (_rail[i].y > ground - 2f * scale && i > 1)
            {
                float push = Mathf.Repeat(_braceFor * 0.9f, 1.3f);
                float rising = Mathf.Exp(-Mathf.Pow((high - push) / 0.22f, 2f));
                girth += _brace * ((1f - high) * (0.45f + 0.55f * strain) + 0.55f * rising);
                foreach (var p in _pulses)
                    if (p.strength > 0.01f) girth += p.strength * Mathf.Exp(-Mathf.Pow((along[i] - p.front) / (2f * scale), 2f));
            }
            float thick = 1f + bulge * amount * Mathf.Clamp(girth, 0f, 1.3f);
            if (_spitAt >= 0f && i > 1 && _live > 0f) thick += gulp * amount * Lump(along[i]) * _hold[i];
            Girth[i] = Mathf.Lerp(Girth[i], thick, 1f - Mathf.Exp((_spitAt >= 0f ? -30f : -16f) * dt));
        }
    }

    /// <summary>마디가 길에서 벗어난 만큼</summary>
    public Vector3 RailPoint(int i) => _rail[i];
}
