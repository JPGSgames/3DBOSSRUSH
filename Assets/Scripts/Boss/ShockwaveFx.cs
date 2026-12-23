using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 지진 충격파의 겉모습 (시안 A "흙먼지"). 판정은 Shockwave가 하고 여기서는 그리기만 합니다.
///  - 먼지 벽: 뛰어넘어야 하는 높이만큼 구르며 다가오는 흙먼지. 밑은 어둡고 윗선은 밝음
///  - 지나간 자리: 바닥에 쓸린 먼지, 남아서 가라앉는 먼지 덩이, 튀는 자갈
///  - 고함: 소리지르는 입 앞에서 퍼지는 가는 붓 자국
/// 벽은 바닥 높이만 따라갑니다 (C · 보스 · 기둥을 타고 오르지 않음). 시간 정지 중에는 같이 멈춥니다. 수치는 모두 임시 값입니다.
/// </summary>
[DefaultExecutionOrder(1000)] // 카메라가 움직인 뒤
public class ShockwaveFx : MonoBehaviour
{
    public const string ShaderPath = "DustPaint";

    // 셰이더의 종류 번호와 같은 순서
    internal enum Kind { Wall, Ground, Puff, Pebble, Roar, Parted, Swept }

    struct Bit
    {
        public Kind kind;
        public Vector3 at, velocity;
        public Vector3 facing;             // 고함이 향하는 쪽
        public float born, life, width, height;
        public float floor;                // 자갈이 닿을 바닥
        public int seed;
        public bool charge;                // 돌진 · 기어가기 먼지: C를 가리는 자리에서는 옅게
    }

    const int Segments = 128;              // 원을 나눈 개수
    const float FloorStep = 0.5f;          // 바닥 높이를 재는 간격 (m)
    const float NearDust = 32f;            // 카메라에서 이보다 멀면 먼지 덩이를 드물게, 자갈은 없음 (m)
    const float Aside = 10f;               // 카메라 뒤쪽은 이 거리 안에서만 일어남 (m)
    const float PuffsPerArea = 0.26f, PebblesPerArea = 0.15f; // 훑고 지나간 넓이 1 m²마다
    static readonly float[] Behind = { -1.6f, -0.8f, 0f, 0.8f, 1.8f, 3f, 4.6f, 6.4f, 8.2f }; // 바닥 먼지의 고리들: 벽 뒤로 몇 m

    static ShockwaveFx _current;
    static readonly RaycastHit[] Hits = new RaycastHit[32];

    readonly List<Bit> _bits = new List<Bit>(1024);
    readonly List<Vector3> _vertices = new List<Vector3>(8192);
    readonly List<Vector4> _shapes = new List<Vector4>(8192), _states = new List<Vector4>(8192);
    readonly List<int> _triangles = new List<int>(16384);
    readonly Vector3[] _directions = new Vector3[Segments + 1];
    readonly System.Random _random = new System.Random(5); // 게임의 Random 순서를 건드리지 않음
    Comparison<Bit> _farFirst;
    Mesh _mesh;
    Material _material;
    Texture2D _noise;
    MeshRenderer _renderer;
    Vector3 _eye, _look, _center;
    float[] _floor;                        // 중심에서 FloorStep마다의 바닥 높이
    float _now;
    int _count;

    static ShockwaveFx Current => _current ? _current : _current = new GameObject("ShockwaveFx").AddComponent<ShockwaveFx>();

    /// <summary>로딩 화면 동안 미리 만들어 둠. 싸우다 처음 쓸 때 만들면 화면이 멈칫함</summary>
    public static void Warm() => _ = Current;

    // ───────────────────────── 부르는 곳 ─────────────────────────

    /// <summary>충격파가 하나 나감: 그릴 준비를 하고 바닥 높이를 재 둠</summary>
    public static void Begin(Vector3 center)
    {
        var fx = Current;
        if (fx._floor == null || (fx._center - center).sqrMagnitude > 0.01f) fx.MeasureFloor(center);
    }

    /// <summary>소리지르는 입 앞에서 퍼지는 자국. scale = 몸 크기 배율</summary>
    public static void Roar(Vector3 mouth, Vector3 forward, float scale)
    {
        if (forward.sqrMagnitude < 1e-4f) return;
        forward.Normalize();
        Current.Add(new Bit { kind = Kind.Roar, at = mouth, facing = forward, velocity = forward * (5.5f * scale), width = 0.83f * scale, height = 3.67f * scale, life = 0.55f });
    }

    /// <summary>돌진 · 기어가기가 일으킨 먼지 덩이. at은 바닥</summary>
    internal static void Puff(Vector3 at, Vector3 velocity, float size, float life) =>
        Current.Add(new Bit { kind = Kind.Puff, at = at, velocity = velocity, width = size, height = size * 0.85f, life = life, charge = true });

    /// <summary>돌진 · 기어가기에 튄 자갈. at은 바닥</summary>
    internal static void Pebble(Vector3 at, Vector3 velocity, float size) =>
        Current.Add(new Bit { kind = Kind.Pebble, at = at + Vector3.up * 0.15f, velocity = velocity, width = size, life = 1.6f, floor = at.y });

    /// <summary>같은 붓결로 그리는 재질 (ChargeFx · CrawlFx도 씀)</summary>
    internal static Material Paint => Current._material;

    /// <summary>먼지가 가리지 않아야 할 C. 돌진 · 기어가기가 시작될 때 정함</summary>
    internal static Transform KeepVisible;

    /// <summary>C가 가려지지 않게: 카메라와 C 사이의 돌진 · 기어가기 먼지는 옅게 (0~1)</summary>
    internal static float Unhide(Vector3 at, Vector3 eye)
    {
        if (!KeepVisible) return 1f;
        Vector3 to = KeepVisible.position - eye;
        float t = Mathf.Clamp01(Vector3.Dot(at - eye, to) / Mathf.Max(0.01f, to.sqrMagnitude));
        if (t >= 0.97f) return 1f; // C보다 뒤
        return Mathf.Lerp(0.3f, 1f, Mathf.InverseLerp(1f, 3f, (at - eye - to * t).magnitude));
    }

    /// <summary>at 자리의 바닥 높이. 바닥이 없으면 otherwise</summary>
    internal static float FloorAt(Vector3 at, float otherwise) => LowestFloor(new Vector3(at.x, otherwise + 25f, at.z), out float y) ? y : otherwise;

    public static void Clear()
    {
        if (_current) _current._bits.Clear();
    }

    // ───────────────────────── 바닥 ─────────────────────────

    // 신전 바닥은 중심에서 멀어질수록 계단처럼 높아짐. 다섯 방향을 재서 가운데 값을 씀 (기둥 · 벽에 걸린 방향은 버려짐)
    void MeasureFloor(Vector3 center)
    {
        _center = center;
        _floor = new float[Mathf.CeilToInt(80f / FloorStep)];
        var heights = new List<float>(5);
        float last = center.y;
        for (int i = 0; i < _floor.Length; i++)
        {
            heights.Clear();
            for (int k = 0; k < 5; k++)
            {
                float angle = 0.13f + k * 1.27f;
                Vector3 from = center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * Mathf.Max(3f, i * FloorStep) + Vector3.up * 25f;
                if (LowestFloor(from, out float y)) heights.Add(y);
            }
            if (heights.Count > 0)
            {
                heights.Sort();
                last = heights[heights.Count / 2];
            }
            _floor[i] = last;
        }
    }

    // 겹쳐 있으면 가장 낮은 윗면이 바닥 (기둥 꼭대기나 C의 머리가 아니라). 땅에 묻힌 보스 몸은 셈하지 않음
    static bool LowestFloor(Vector3 from, out float y)
    {
        y = float.MaxValue;
        int count = Physics.RaycastNonAlloc(from, Vector3.down, Hits, 60f, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            var hit = Hits[i];
            if (hit.normal.y < 0.7f || hit.point.y >= y || hit.collider.GetComponentInParent<BossTarget>() || hit.collider.GetComponentInParent<BossRock>()) continue;
            y = hit.point.y;
        }
        return y < float.MaxValue;
    }

    float FloorAt(float radius)
    {
        float x = Mathf.Clamp(radius / FloorStep, 0f, _floor.Length - 1.001f);
        int i = (int)x;
        return Mathf.Lerp(_floor[i], _floor[i + 1], x - i);
    }

    // ───────────────────────── 움직임 ─────────────────────────

    void Awake()
    {
        _noise = new Texture2D(256, 256, TextureFormat.R16, false, true) { name = "DustNoise", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
        var values = new ushort[256 * 256];
        for (int i = 0; i < values.Length; i++) values[i] = (ushort)_random.Next(65536);
        _noise.SetPixelData(values, 0);
        _noise.Apply(false, true);

        _material = new Material(Resources.Load<Shader>(ShaderPath)) { renderQueue = 3040 };
        _material.SetTexture("_Noise", _noise);
        _mesh = new Mesh { name = "ShockwaveFx", indexFormat = IndexFormat.UInt32 };
        _mesh.MarkDynamic();
        gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
        _renderer = gameObject.AddComponent<MeshRenderer>();
        _renderer.sharedMaterial = _material;
        _renderer.shadowCastingMode = ShadowCastingMode.Off;
        _renderer.receiveShadows = false;
        SeeThroughScreen.MarkAttack(_renderer);
        _renderer.enabled = false;

        for (int i = 0; i <= Segments; i++)
        {
            float angle = i % Segments * Mathf.PI * 2f / Segments;
            _directions[i] = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
        }
        _farFirst = (a, b) => (b.at - _eye).sqrMagnitude.CompareTo((a.at - _eye).sqrMagnitude);
    }

    void OnDestroy()
    {
        Destroy(_mesh);
        Destroy(_material);
        Destroy(_noise);
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime * TimeStop.WorldScale;
        _now += dt;
        var camera = _bits.Count > 0 || Shockwave.All.Count > 0 ? Camera.main : null;
        if (camera)
        {
            _eye = camera.transform.position;
            _look = camera.transform.forward;
        }
        if (dt > 0f)
        {
            Move(dt);
            if (camera)
                foreach (var wave in Shockwave.All) Kick(wave);
        }
        _renderer.enabled = camera;
        if (camera) Build(camera.transform);
    }

    void Add(Bit bit)
    {
        bit.born = _now;
        bit.seed = ++_count % 97;
        _bits.Add(bit);
    }

    void Move(float dt)
    {
        float drag = Mathf.Exp(-2.6f * dt);
        for (int i = _bits.Count - 1; i >= 0; i--)
        {
            var bit = _bits[i];
            if (bit.kind == Kind.Pebble) bit.velocity += Vector3.down * (22f * dt);
            else if (bit.kind == Kind.Puff) bit.velocity *= drag;
            bit.at += bit.velocity * dt;
            if (_now - bit.born >= bit.life || bit.kind == Kind.Pebble && bit.at.y < bit.floor)
            {
                _bits[i] = _bits[_bits.Count - 1];
                _bits.RemoveAt(_bits.Count - 1);
            }
            else _bits[i] = bit;
        }
    }

    // 벽이 이번 프레임에 훑은 자리에서 먼지와 자갈이 일어남
    void Kick(Shockwave wave)
    {
        float from = wave.dusted, to = wave.Radius;
        wave.dusted = to;
        if (to <= from) return;
        float area = Mathf.PI * (to * to - from * from);
        for (int i = Whole(area * PuffsPerArea); i > 0; i--)
        {
            Vector3 at = OnRing(wave.Center, from, to, out Vector3 outward, out float radius);
            if (Unseen(at) || (at - _eye).sqrMagnitude > NearDust * NearDust && Rand(0f, 1f) > 0.2f) continue;
            float grown = Mathf.Lerp(0.55f, 1f, Shockwave.Rise(radius));
            Add(new Bit { kind = Kind.Puff, at = at - outward * Rand(0f, 0.8f), velocity = outward * Rand(2f, 7f), width = Rand(1.3f, 2.3f) * grown, height = Rand(1.1f, 2f) * grown, life = Rand(0.55f, 1.15f) });
        }
        for (int i = Whole(area * PebblesPerArea); i > 0; i--)
        {
            Vector3 at = OnRing(wave.Center, from, to, out Vector3 outward, out _);
            if (Unseen(at) || (at - _eye).sqrMagnitude > NearDust * NearDust) continue;
            Add(new Bit { kind = Kind.Pebble, at = at + Vector3.up * 0.1f, velocity = outward * Rand(2f, 8f) + Vector3.up * Rand(3f, 7.5f), width = Rand(0f, 1f) < 0.15f ? Rand(0.12f, 0.2f) : Rand(0.04f, 0.1f), life = 1.4f, floor = at.y });
        }
    }

    bool Unseen(Vector3 at)
    {
        Vector3 to = at - _eye;
        return Vector3.Dot(to, _look) < 0f && to.sqrMagnitude > Aside * Aside;
    }

    Vector3 OnRing(Vector3 center, float from, float to, out Vector3 outward, out float radius)
    {
        float angle = Rand(0f, Mathf.PI * 2f);
        radius = Rand(from, to);
        outward = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
        Vector3 at = center + outward * radius;
        at.y = FloorAt(radius);
        return at;
    }

    int Whole(float amount) => (int)(amount + Rand(0f, 1f)); // 소수는 확률로
    float Rand(float min, float max) => min + (float)_random.NextDouble() * (max - min);

    // ───────────────────────── 그리기 (바닥 → 벽 → 먼 것부터) ─────────────────────────

    void Build(Transform camera)
    {
        _vertices.Clear();
        _shapes.Clear();
        _states.Clear();
        _triangles.Clear();

        foreach (var wave in Shockwave.All) Ground(wave);
        foreach (var wave in Shockwave.All)
        {
            // 두께가 느껴지게 뒤로 갈수록 조금 높고 옅은 세 겹
            Wall(wave, -1.5f, 1.35f, 0.55f, 2);
            Wall(wave, -0.75f, 1.2f, 0.8f, 1);
            Wall(wave, 0f, 1.05f, 1f, 0);
        }

        _bits.Sort(_farFirst);
        Vector3 right = Vector3.ProjectOnPlane(camera.right, Vector3.up).normalized;
        foreach (var bit in _bits)
        {
            float age = _now - bit.born, k = age / bit.life;
            switch (bit.kind)
            {
                case Kind.Puff:
                    float size = 0.45f + 0.75f * (1f - Mathf.Pow(1f - k, 2.5f));
                    float alpha = Mathf.InverseLerp(2.5f, 6f, Vector3.Distance(_eye, bit.at)) * Mathf.Clamp01(k / 0.08f); // 카메라 코앞의 먼지가 화면을 덮지 않게
                    if (bit.charge) alpha *= Unhide(bit.at + Vector3.up * (bit.height * 0.5f), _eye);
                    Quad(bit, bit.at, right * (bit.width * size), Vector3.up * (bit.height * size), 0f, alpha, k, age);
                    break;
                case Kind.Pebble:
                    float turn = bit.seed + age * 9f;
                    Vector3 x = camera.right * Mathf.Cos(turn) + camera.up * Mathf.Sin(turn), y = camera.up * Mathf.Cos(turn) - camera.right * Mathf.Sin(turn);
                    Quad(bit, bit.at, x * bit.width, y * bit.width, -1f, 1f, k, age);
                    break;
                case Kind.Roar:
                    float reach = Mathf.Lerp(bit.width, bit.height, 1f - (1f - k) * (1f - k));
                    var turned = Quaternion.LookRotation(bit.facing);
                    Quad(bit, bit.at, turned * Vector3.right * reach, turned * Vector3.up * reach, -1f, 0.75f * (1f - k), k, age);
                    break;
            }
        }

        _mesh.Clear();
        _mesh.SetVertices(_vertices);
        _mesh.SetUVs(0, _shapes);
        _mesh.SetUVs(1, _states);
        _mesh.SetTriangles(_triangles, 0, false);
        _mesh.bounds = new Bounds(_eye, Vector3.one * 600f); // 늘 그림
    }

    void Ground(Shockwave wave)
    {
        int n = _vertices.Count, rings = Behind.Length;
        for (int j = 0; j < rings; j++)
        {
            float r = Mathf.Max(0.5f, wave.Radius + wave.Width * 0.35f - Behind[j]), y = FloorAt(r) + 0.05f;
            float alpha = Seen(wave) * Mathf.InverseLerp(1.5f, 4f, r);
            for (int i = 0; i <= Segments; i++) Point(wave, _directions[i], r, y, Kind.Ground, wave.Seed, Behind[j], alpha, r + Behind[j]);
        }
        Stitch(n, rings);
    }

    void Wall(Shockwave wave, float offset, float tall, float alpha, int layer)
    {
        const float top = 1.3f; // 솟은 먼지가 잘리지 않을 여유
        float r = wave.Radius + wave.Width * 0.35f + offset;
        if (r < 2f) return;
        // 보스 가까이에서도 다가오는 것이 보이게, 낮을 때도 조금은 솟아 있음
        float height = wave.Height * Mathf.Lerp(0.25f, 1f, Shockwave.Rise(wave.Radius)) * tall * top, y = FloorAt(r);
        int n = _vertices.Count;
        for (int j = 0; j < 2; j++)
            for (int i = 0; i <= Segments; i++) Point(wave, _directions[i], r - j * 0.25f, y + j * height, Kind.Wall, wave.Seed + layer * 13, j * top, alpha * Seen(wave), r);
        Stitch(n, 2);
    }

    // 몸 바로 곁에서 나타나 끝에서 사라짐
    static float Seen(Shockwave wave) => Mathf.InverseLerp(2.5f, 6f, wave.Radius) * Mathf.InverseLerp(wave.MaxRadius, wave.MaxRadius - 10f, wave.Radius);

    void Point(Shockwave wave, Vector3 direction, float r, float y, Kind kind, int seed, float x, float alpha, float radius)
    {
        Vector3 at = wave.Center + direction * r;
        at.y = y;
        _vertices.Add(at);
        _shapes.Add(new Vector4(direction.x, direction.z, (int)kind, seed));
        _states.Add(new Vector4(x, alpha, radius, _now));
    }

    void Stitch(int first, int rings)
    {
        const int row = Segments + 1;
        for (int j = 0; j < rings - 1; j++)
            for (int i = 0; i < Segments; i++)
            {
                int a = first + j * row + i, b = a + row;
                _triangles.Add(a); _triangles.Add(b); _triangles.Add(a + 1);
                _triangles.Add(a + 1); _triangles.Add(b); _triangles.Add(b + 1);
            }
    }

    // bottom: 아래쪽 자리 (-1이면 at이 가운데, 0이면 at이 바닥)
    void Quad(in Bit bit, Vector3 at, Vector3 x, Vector3 y, float bottom, float alpha, float k, float age)
    {
        int n = _vertices.Count;
        for (int i = 0; i < 4; i++)
        {
            float u = i == 0 || i == 3 ? -1f : 1f, w = i < 2 ? bottom : 1f;
            _vertices.Add(at + x * u + y * w);
            _shapes.Add(new Vector4(u, w, (int)bit.kind, bit.seed));
            _states.Add(new Vector4(0f, alpha, k, age));
        }
        _triangles.Add(n); _triangles.Add(n + 1); _triangles.Add(n + 2);
        _triangles.Add(n); _triangles.Add(n + 2); _triangles.Add(n + 3);
    }
}
