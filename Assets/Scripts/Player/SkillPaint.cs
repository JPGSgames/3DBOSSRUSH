using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 플레이어 스킬의 이펙트 (저격 제외). 2026-12-23 사용자가 고른 시안: 분신 A 붓 잔상 · 내 회복 A 감아오르는 붓 · 보스 회복 B 땅에서 빨아올림 ·
/// 시간 정지 A 색이 빠지는 세상 · 불 A 불길 · 얼음 B 얼음 결정 · 바람 B 베인 자국 · 땅 B 돌 껍질 · 빔 B 꼬인 광선.
/// 빔의 사선(흑백 화면과 집중선)은 없애고, 만화 느낌(납작한 색 끊김 · 별 모양 터짐 · 또렷한 윤곽)은 줄여 달라는 주문이 있었습니다.
/// 살아 있는 붓자국을 모두 메시 하나에 매 프레임 다시 그립니다 (Resources/SkillPaint.shader).
/// 보스 몸의 이펙트는 SkillPaintBoss, 플레이어 둘레는 SkillPaintPlayer, 빔은 SkillPaintBeam에 있습니다. 수치는 모두 임시 값입니다.
/// </summary>
[DefaultExecutionOrder(1001)] // 보스와 카메라의 자리가 다 정해진 뒤
public partial class SkillPaint : MonoBehaviour
{
    public const string ShaderPath = "SkillPaint";

    enum Kind { Stroke, Strand, Mist, Flame, Stone, Ice, Ground, Glow }   // 셰이더의 종류 번호와 같은 순서
    enum Tint { Ghost, Smoke, Fire, Frost, Wind, Rock, Heal, BossHeal, Cold, Dust, Beam }   // Palettes와 같은 순서

    // 어두운 끝 → 본색 → 밝은 색 → 가운데
    static readonly string[] Palettes =
    {
        "1b1b3a 565c93 a9b1d8 eef0f6", "2b2629 655d5c a89c92 ddd2c2", "2e0f08 a83d14 e88f45 ffe0a6", "27444f 7ea6b5 c3dde3 eff8f8",
        "2d4a42 7fa898 bcd9ca f0f7ee", "352a24 74604e a8937b d9cab0", "2c4a3e 6b9678 b9d2ab f4f7e2", "39372a 747a50 b0b286 ebe8cf",
        "2a3558 6379a3 b3c4de f0f4fa", "6b5b66 a3907f d3c2a6 f7ecd2", "3b1230 a8426f e3a0b5 fff0e8",
    };

    // 붓자국 하나
    class Mark
    {
        public Kind kind;
        public Tint tint;
        public Vector3 at, velocity, axis = Vector3.up;   // axis: 불길 · 얼음이 뻗는 쪽
        public Func<Vector3> on;                          // 붙어 있는 것의 자리 (있으면 at은 거기서부터의 차이)
        public Func<float, float, Vector3> path;          // (나이, 길 위의 0~1) → 자리. 붓줄이 지나가는 길
        public float drag, lift, floor = -1e6f;           // 느려지는 정도, 위로 당기는 힘, 이 높이에서 멈춤
        public float age, delay, life = 1f, fadeIn = 0.06f, fadeAt = 0.7f;   // fadeAt: 수명의 이만큼부터 옅어짐
        public float size = 1f, tall, from = 1f, to = 1f; // 반지름(붓줄은 폭의 반), 세로(0이면 size와 같음), 수명 동안의 크기 배율
        public float alpha = 1f, heat, dry, turn, spin;   // heat: 밝기 더하기, dry: 붓이 마른 정도
        public float trail = 0.05f;                       // 붓줄의 길이: 길이 있으면 꼬리가 늦게 출발하는 정도, 없으면 속도에 곱하는 시간 (초)
        public float flow, wide = 1f;                     // 빔 가닥: 결이 흐르는 빠르기 (m/s), 끝의 굵기 배율
        public float inner;                               // 바닥 고리의 안쪽 반지름 (0~1)
        public float soft = 4f, near;                     // 물체와 만나는 곳을 부드럽게 (클수록 또렷, 0이면 안 함), 카메라 쪽으로 당겨 그리는 거리 (m)
        public bool world;                                // 보스 쪽 시간으로 움직임 (시간 정지 중에는 멈춤)
        public bool airy;                                 // 카메라에 가까울수록 옅음: 곁에서 터져도 보스가 보이게
        public bool quiet;                                // 공격이 아닌 것: 처치 실루엣 화면에서는 안 그림
        public float seed, depth;
        public int order;

        public Vector3 anchor;                            // 이번 프레임에 붙어 있는 것의 자리

        public Vector3 Place(float k) => path != null ? anchor + path(age, k) : anchor + at;
    }

    static SkillPaint _instance;
    static bool _missing;
    static Texture2D _noise;

    readonly List<Mark> _marks = new List<Mark>();
    readonly List<Func<float, bool>> _running = new List<Func<float, bool>>(), _starting = new List<Func<float, bool>>();   // 매 프레임 할 일. false를 돌려주면 끝
    readonly System.Random _random = new System.Random(7);   // 게임의 난수를 건드리지 않음
    readonly List<Vector3> _vertices = new List<Vector3>();
    readonly List<Vector4> _a = new List<Vector4>(), _b = new List<Vector4>(), _c = new List<Vector4>();
    readonly List<int> _triangles = new List<int>();
    Mesh _mesh;
    Material _material;
    MeshRenderer _renderer;
    Vector3 _eye, _right, _up, _ahead;
    int _order;

    /// <summary>붓결을 만드는 잡음. 분신 · 시간 정지 셰이더도 같이 씀</summary>
    public static Texture2D Noise
    {
        get
        {
            if (_noise) return _noise;
            const int Size = 256;
            var random = new System.Random(3);
            var values = new ushort[Size * Size];
            for (int i = 0; i < values.Length; i++) values[i] = (ushort)random.Next(65536);
            _noise = new Texture2D(Size, Size, TextureFormat.R16, false, true) { name = "SkillPaintNoise", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
            _noise.SetPixelData(values, 0);
            _noise.Apply(false, true);
            return _noise;
        }
    }

    // 셰이더가 없으면 null (이펙트만 빠지고 스킬은 그대로 동작)
    static SkillPaint Me
    {
        get
        {
            if (_instance || _missing) return _instance;
            var shader = Resources.Load<Shader>(ShaderPath);
            if (!shader)
            {
                _missing = true;
                Debug.LogWarning("[SkillPaint] Resources/SkillPaint 셰이더가 없어 스킬 이펙트를 건너뜁니다.");
                return null;
            }
            _instance = new GameObject("SkillPaint").AddComponent<SkillPaint>();
            _instance.Build(shader);
            return _instance;
        }
    }

    /// <summary>처음 쓸 때 멈칫하지 않게 미리 만들어 둠 (로딩 화면)</summary>
    public static void Warm()
    {
        var worm = FindFirstObjectByType<WormBoss>();
        if (Me && worm) _instance.Skin(worm);
    }

    /// <summary>새 게임 · 불러오기 · 다시 도전</summary>
    public static void Clear()
    {
        if (!_instance) return;
        _instance._marks.Clear();
        _instance._running.Clear();
        _instance._starting.Clear();
        _instance.ForgetBoss();
        _instance._strands.Clear();
    }

    void Build(Shader shader)
    {
        var colors = new Vector4[Palettes.Length * 4];
        for (int i = 0; i < Palettes.Length; i++)
        {
            string[] four = Palettes[i].Split(' ');
            for (int k = 0; k < 4; k++)
            {
                ColorUtility.TryParseHtmlString("#" + four[k], out Color c);
                colors[i * 4 + k] = c.linear;
            }
        }
        _material = new Material(shader);
        _material.SetTexture("_Noise", Noise);
        _material.SetVectorArray("_SkPalette", colors);
        _mesh = new Mesh { name = "SkillPaint", indexFormat = IndexFormat.UInt32 };
        _mesh.MarkDynamic();
        gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
        _renderer = gameObject.AddComponent<MeshRenderer>();
        _renderer.sharedMaterial = _material;
        _renderer.shadowCastingMode = ShadowCastingMode.Off;
        _renderer.receiveShadows = false;
        _renderer.enabled = false;
        KillSilhouetteScreen.Keep(_renderer);
    }

    void OnDestroy()
    {
        Destroy(_mesh);
        Destroy(_material);
    }

    // ───────────────────────── 만드는 데 쓰는 것 ─────────────────────────

    float Range(float from, float to) => from + (float)_random.NextDouble() * (to - from);
    bool Chance(float share) => _random.NextDouble() < share;

    /// <summary>고른 방향. up이 0보다 크면 위쪽 반구로만 (작을수록 납작하게)</summary>
    Vector3 Direction(float up = 0f)
    {
        float y = Range(-1f, 1f), a = Range(0f, Mathf.PI * 2f), r = Mathf.Sqrt(1f - y * y);
        if (up > 0f) y = Mathf.Abs(y) * up;
        return new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r).normalized;
    }

    Mark Add(Mark mark)
    {
        mark.order = _order++;
        if (mark.seed == 0f) mark.seed = Range(1f, 90f);
        mark.age = -mark.delay;
        _marks.Add(mark);
        return mark;
    }

    void Run(Func<float, bool> step) => _starting.Add(step);

    /// <summary>1초에 rate번 나오는 것이 이번 프레임에 몇 번 나오는지 (프레임 수가 달라도 같은 양)</summary>
    static int Due(ref float carry, float rate, float dt)
    {
        carry += rate * dt;
        int count = Mathf.FloorToInt(carry);
        carry -= count;
        return Mathf.Min(count, 12);   // 멈칫한 다음 프레임에 몰아 나오지 않게
    }

    static float EaseOut(float k, float power = 3f) => 1f - Mathf.Pow(1f - Mathf.Clamp01(k), power);

    static readonly RaycastHit[] _hits = new RaycastHit[16];

    /// <summary>그 자리 바닥의 높이 (보스 · 플레이어는 빼고). 못 찾으면 fallback</summary>
    static float GroundUnder(Vector3 at, float fallback)
    {
        int count = Physics.RaycastNonAlloc(at + Vector3.up * 0.5f, Vector3.down, _hits, 14f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue, y = fallback;
        for (int i = 0; i < count; i++)
        {
            var hit = _hits[i];
            if (hit.distance >= best || hit.collider.GetComponentInParent<BossTarget>() || hit.collider.GetComponentInParent<SimplePlayerMover>()) continue;
            best = hit.distance;
            y = hit.point.y;
        }
        return y;
    }

    // 튀는 불티
    void Sparks(Vector3 at, int count, Tint tint, float slow, float fast, float thin, float thick, float life, float lift, float drag, float up = 0f, float spread = 0.1f, float heat = 0.3f, float trail = 0.05f)
    {
        for (int i = 0; i < count; i++)
        {
            var d = Direction(up);
            Add(new Mark
            {
                kind = Kind.Stroke, tint = tint, at = at + d * spread, velocity = d * Range(slow, fast), size = Range(thin, thick), life = life * Range(0.5f, 1.1f),
                lift = lift, drag = drag, heat = heat + Range(-0.15f, 0.15f), trail = trail, fadeAt = 0.4f, fadeIn = 0.01f, soft = 6f,
            });
        }
    }

    // 피어오르며 퍼지는 덩이
    Mark Cloud(Vector3 at, Vector3 velocity, Tint tint, float size, float life, float alpha, float heat = 0f, float drag = 2.6f, float lift = 0.7f) => Add(new Mark
    {
        kind = Kind.Mist, tint = tint, at = at, velocity = velocity, drag = drag, lift = lift, size = size, from = 0.4f, to = 1.5f, life = life, alpha = alpha, heat = heat,
        fadeIn = 0.05f, fadeAt = 0.25f, turn = Range(-0.8f, 0.8f), spin = Range(-0.25f, 0.25f), soft = 1.2f,
    });

    // 바닥에 쓸리는 먼지 고리
    void Sweep(Vector3 at, float from, float to, float life, float alpha, float inner = 0.45f, Tint tint = Tint.Dust, bool quiet = false)
    {
        at.y = GroundUnder(at, at.y) + 0.04f;
        Add(new Mark { kind = Kind.Ground, tint = tint, at = at, size = to, from = from / to, life = life, alpha = alpha, inner = inner, heat = 0.08f, fadeAt = 0.3f, quiet = quiet });
    }

    // 바닥을 따라 밀려 나가는 먼지 덩이
    void DustRing(Vector3 at, int count, float radius, float size, float speed, float life, bool quiet = false)
    {
        float ground = GroundUnder(at, at.y);
        for (int i = 0; i < count; i++)
        {
            float a = (i + Range(0f, 1f)) / count * Mathf.PI * 2f, s = size * Range(0.6f, 1.4f);
            var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            var puff = Cloud(new Vector3(at.x, ground + s * 0.35f, at.z) + d * radius, d * (speed * Range(0.6f, 1.2f)), Tint.Dust, s, life * Range(0.75f, 1.25f), 0.62f, 0f, 3.2f, 0.35f);
            puff.quiet = quiet;
        }
    }

    // ───────────────────────── 움직이고 그리기 ─────────────────────────

    void LateUpdate()
    {
        var camera = Camera.main;
        if (!camera) return;
        float dt = Time.deltaTime, held = dt * TimeStop.WorldScale;
        _eye = camera.transform.position;
        _right = camera.transform.right;
        _up = camera.transform.up;
        _ahead = camera.transform.forward;

        _running.AddRange(_starting);
        _starting.Clear();
        for (int i = _running.Count - 1; i >= 0; i--)
            if (!_running[i](dt)) _running.RemoveAt(i);

        for (int i = _marks.Count - 1; i >= 0; i--)
        {
            var m = _marks[i];
            float step = m.world ? held : dt;
            m.age += step;
            if (m.age >= m.life) { _marks.RemoveAt(i); continue; }
            if (m.age < 0f) continue;
            m.velocity = m.velocity * Mathf.Exp(-m.drag * step) + Vector3.up * (m.lift * step);
            m.at += m.velocity * step;
            if (m.at.y < m.floor)
            {
                m.at.y = m.floor;
                m.velocity = Vector3.zero;
                m.lift = m.spin = 0f;
            }
            if (m.on != null) m.anchor = m.on();
            m.depth = (m.anchor + m.at - _eye).sqrMagnitude;
        }
        _marks.Sort((x, y) =>
        {
            bool gx = x.kind == Kind.Ground, gy = y.kind == Kind.Ground;
            if (gx != gy) return gx ? -1 : 1;   // 바닥에 깔린 것부터
            int far = y.depth.CompareTo(x.depth);
            return far != 0 ? far : x.order.CompareTo(y.order);
        });

        _vertices.Clear(); _a.Clear(); _b.Clear(); _c.Clear(); _triangles.Clear();
        bool hush = KillSilhouette.Playing;
        foreach (var m in _marks)
            if (m.age >= 0f && !(hush && m.quiet)) Draw(m);
        _renderer.enabled = _vertices.Count > 0;
        if (!_renderer.enabled) return;
        _mesh.Clear();
        _mesh.SetVertices(_vertices);
        _mesh.SetUVs(0, _a);
        _mesh.SetUVs(1, _b);
        _mesh.SetUVs(2, _c);
        _mesh.SetTriangles(_triangles, 0, false);
        _mesh.bounds = new Bounds(_eye, Vector3.one * 900f);
    }

    // 화면에서의 자리는 그대로 두고 깊이만 앞으로 (굽은 몸에 묻히지 않게)
    Vector3 Pull(Vector3 at, float near)
    {
        if (near <= 0f) return at;
        Vector3 to = _eye - at;
        float distance = to.magnitude;
        return at + to * (Mathf.Min(near, distance * 0.5f) / distance);
    }

    void Draw(Mark m)
    {
        float k = m.age / m.life, grow = Mathf.Lerp(m.from, m.to, EaseOut(k, 2.6f));
        float alpha = m.alpha * Mathf.Clamp01(m.age / Mathf.Max(0.001f, m.fadeIn));
        bool line = m.kind == Kind.Stroke || m.kind == Kind.Strand;
        if (!line || m.path == null) alpha *= Mathf.Clamp01((1f - k) / Mathf.Max(0.001f, 1f - m.fadeAt));   // 길을 따라가는 붓줄은 꼬리가 머리를 따라잡으며 사라짐
        Vector3 at = line ? m.anchor + m.at : m.Place(k);
        if (m.kind != Kind.Ground && m.kind != Kind.Strand) alpha *= Mathf.InverseLerp(0.5f, 1.6f, Vector3.Dot(at - _eye, _ahead));   // 카메라 바로 앞은 비움
        if (m.airy) alpha *= Mathf.InverseLerp(3f, 10.5f, Vector3.Distance(at, _eye));
        if (alpha <= 0.003f) return;
        if (line) { DrawLine(m, at, k, alpha, m.size * grow); return; }

        float wide = m.size * grow, tall = (m.tall > 0f ? m.tall : m.size) * grow, bottom = -1f;
        Vector3 x = _right, y = _up;
        switch (m.kind)
        {
            case Kind.Ground:
                x = Vector3.right;
                y = Vector3.forward;
                break;
            case Kind.Flame:
                y = (Vector3.up + m.axis * 0.45f).normalized;
                x = Vector3.Cross(y, at - _eye).normalized;
                bottom = 0f;
                break;
            case Kind.Ice:
                y = m.axis;
                x = Vector3.Cross(y, at - _eye).normalized;
                at += y * (tall * 0.55f);
                break;
            default:
                float turn = m.turn + m.spin * m.age, cos = Mathf.Cos(turn), sin = Mathf.Sin(turn);
                (x, y) = (x * cos + y * sin, y * cos - x * sin);
                break;
        }
        Quad(m, at, x * wide, y * tall, bottom, k, alpha);
    }

    void Quad(Mark m, Vector3 at, Vector3 x, Vector3 y, float bottom, float k, float alpha)
    {
        int n = _vertices.Count;
        for (int i = 0; i < 4; i++)
        {
            float u = i == 0 || i == 3 ? -1f : 1f, v = i < 2 ? bottom : 1f;
            _vertices.Add(Pull(at + x * u + y * v, m.near));
            Pack(m, u, v, k, alpha, m.inner);
        }
        _triangles.Add(n); _triangles.Add(n + 1); _triangles.Add(n + 2);
        _triangles.Add(n); _triangles.Add(n + 2); _triangles.Add(n + 3);
    }

    void Pack(Mark m, float u, float v, float k, float alpha, float extra)
    {
        _a.Add(new Vector4(u, v, (int)m.kind, m.seed));
        _b.Add(new Vector4(k, alpha, extra, (int)m.tint));
        _c.Add(new Vector4(m.age, m.heat, m.dry, m.kind == Kind.Ground || m.kind == Kind.Stone || m.kind == Kind.Ice ? 0f : m.soft));
    }

    const int PathSteps = 26, DartSteps = 5;
    readonly Vector3[] _points = new Vector3[PathSteps + 1];

    void DrawLine(Mark m, Vector3 at, float k, float alpha, float half)
    {
        int n = m.path != null ? PathSteps : DartSteps;
        if (m.kind == Kind.Strand)
            for (int i = 0; i <= n; i++) _points[i] = m.path(m.age, i / (float)n);
        else if (m.path != null)
        {
            float head = Mathf.Min(1f, EaseOut(k * 1.15f, 1.7f)), tail = Mathf.Pow(Mathf.Clamp01((k - m.trail) / (1f - m.trail)), 1.3f);
            if (head - tail < 0.004f) return;
            for (int i = 0; i <= n; i++) _points[i] = m.anchor + m.path(m.age, Mathf.Lerp(tail, head, i / (float)n));
        }
        else
        {
            Vector3 reach = m.velocity.normalized * Mathf.Max(half * 2.2f, m.velocity.magnitude * m.trail * 0.5f);
            for (int i = 0; i <= n; i++) _points[i] = at + Vector3.Lerp(-reach, reach, i / (float)n);
        }

        float length = 0f;
        for (int i = 1; i <= n; i++) length += Vector3.Distance(_points[i], _points[i - 1]);
        length /= half;
        int first = _vertices.Count;
        for (int i = 0; i <= n; i++)
        {
            float v = i / (float)n;
            Vector3 along = _points[Mathf.Min(n, i + 1)] - _points[Mathf.Max(0, i - 1)];
            Vector3 side = Vector3.Cross(along, _points[i] - _eye).normalized * (half * Mathf.Lerp(1f, m.wide, v));
            for (int j = -1; j <= 1; j += 2)
            {
                _vertices.Add(Pull(_points[i] + side * j, m.near));
                Pack(m, j, v, m.kind == Kind.Strand ? m.flow * m.age / half : k, alpha, length);
            }
            if (i == n) break;
            int q = first + i * 2;
            _triangles.Add(q); _triangles.Add(q + 1); _triangles.Add(q + 3);
            _triangles.Add(q); _triangles.Add(q + 3); _triangles.Add(q + 2);
        }
    }
}
