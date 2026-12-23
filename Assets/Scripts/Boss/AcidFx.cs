using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 염산의 겉모습 (시안 C2 "붓결만 남김"). 판정은 AcidShot · AcidPuddle이 하고 여기서는 그리기만 합니다.
///  - 뱉는 순간: 입 앞에서 터지는 물막과 흘러내리는 방울
///  - 날아가는 동안: 출렁이며 꼬리를 끄는 덩어리와 떨어지는 방울
///  - 맞은 자리: 찢어지며 퍼지는 물보라 (C가 맞으면 몸 뒤에 그려 C를 가리지 않음)
///  - 웅덩이: 실제로 밟히는 반지름대로 퍼지고 줄어듦, 거품과 옅은 김
///  - 중독된 동안: C의 몸에서 떨어지는 방울과 거품
/// 모두 한 메시에 담아 한 번에 그림 (Resources/AcidPaint.shader). 시간 정지 중에는 같이 멈춥니다. 수치는 모두 임시 값입니다.
/// </summary>
[DefaultExecutionOrder(1000)] // 카메라가 움직인 뒤
public class AcidFx : MonoBehaviour
{
    public const string ShaderPath = "AcidPaint";

    // 셰이더의 종류 번호와 같은 순서
    enum Kind { Drop, Ball, Burst, Puddle, Wisp, Bubble }

    struct Bit
    {
        public Kind kind;
        public Vector3 at, velocity, facing;  // facing: 물보라가 향하는 쪽
        public float born, life, size, height, gravity, floor;
        public float fan;                     // 물보라가 퍼지는 각도의 절반 (라디안)
        public int seed;
        public bool flat;                     // 바닥에 눕힘
        public bool follow;                   // C를 따라 움직임
        public bool behind;                   // C의 몸 뒤에 그림
    }

    enum From { Bits, Puddles, Shots }
    struct Order { public float far; public From from; public int index; }

    const float AllAround = 3.2f;
    const float Margin = 1.12f;               // 가장자리가 잘리지 않을 여유 (셰이더와 같은 값)
    const float MaxStep = 0.016f;             // 날아가는 동안 방울을 떨어뜨리는 간격(초)

    static AcidFx _current;
    static int _seed;
    static readonly Comparison<Order> FarFirst = (a, b) => b.far.CompareTo(a.far);

    readonly List<Bit> _bits = new List<Bit>(512);
    readonly List<Order> _order = new List<Order>(512);
    readonly List<Vector3> _vertices = new List<Vector3>(2048);
    readonly List<Vector4> _shapes = new List<Vector4>(2048), _states = new List<Vector4>(2048);
    readonly List<Vector2> _meters = new List<Vector2>(2048);
    readonly List<int> _triangles = new List<int>(3072);
    Mesh _mesh;
    Material _material;
    Texture2D _noise;
    MeshRenderer _renderer;
    Transform _camera, _player;
    PlayerVitals _vitals;
    Vector3 _playerAt, _playerVelocity;
    float _now, _dripIn, _bubbleIn, _hazeIn;

    static AcidFx Current => _current ? _current : _current = new GameObject("AcidFx").AddComponent<AcidFx>();

    /// <summary>로딩 화면 동안 미리 만들어 둠. 싸우다 처음 쓸 때 만들면 화면이 멈칫함</summary>
    public static void Warm() => _ = Current;

    // ───────────────────────── 부르는 곳 ─────────────────────────

    /// <summary>입에서 뱉는 순간. size는 덩어리 지름(m), floor는 방울이 떨어질 바닥 높이</summary>
    public static void Spit(Vector3 from, Vector3 direction, float size, float floor, Transform player, PlayerVitals vitals)
    {
        var fx = Current;
        fx._player = player;
        fx._vitals = vitals;
        int s = ++_seed;
        fx.Add(new Bit { kind = Kind.Burst, at = from, facing = direction, size = size, fan = 0.8f, life = 0.26f });
        for (int i = 0; i < 34; i++)
        {
            int n = i * 9;
            fx.Add(new Bit
            {
                kind = Kind.Drop, at = from + InBox(s, n) * 0.9f, velocity = direction * Rand(s, n + 3, 8f, 30f) + InBox(s, n + 4) * 6f,
                gravity = 16f, floor = floor, size = Rand(s, n + 7, 0.044f, 0.154f), life = Rand(s, n + 8, 0.5f, 1f),
            });
        }
        for (int i = 0; i < 6; i++) // 입가에서 흘러내림
            fx.Add(new Bit
            {
                kind = Kind.Drop, born = 0.05f * i, at = from + InBox(s, 400 + i * 4) * 1.4f, velocity = direction * 2f + Vector3.down * 2f,
                gravity = 13f, floor = floor, size = Rand(s, 403 + i * 4, 0.1f, 0.22f), life = 1.6f,
            });
    }

    /// <summary>날아가며 방울을 흘림. shed는 남은 시간을 이어 두는 자리</summary>
    public static void Trail(Vector3 from, Vector3 to, Vector3 velocity, float size, float floor, float dt, ref float shed)
    {
        for (shed += Mathf.Min(dt, 0.1f); shed >= MaxStep; shed -= MaxStep)
        {
            int s = ++_seed;
            Current.Add(new Bit
            {
                kind = Kind.Drop, at = Vector3.Lerp(from, to, Rand(s, 9)) - velocity.normalized * (size * 0.4f) + InBox(s, 0) * (size * 0.32f),
                velocity = velocity * Rand(s, 3, 0.15f, 0.5f) + InBox(s, 4) * 2.5f,
                gravity = 14f, floor = floor, size = Rand(s, 7, 0.03f, 0.135f), life = Rand(s, 8, 0.3f, 0.7f),
            });
        }
    }

    /// <summary>C나 벽 · 보스 몸에 부딪혀 터짐</summary>
    public static void Hit(Vector3 at, Vector3 normal, float radius, float floor)
    {
        var fx = Current;
        fx.Add(new Bit { kind = Kind.Burst, at = at + normal * 0.4f, facing = normal, size = radius * 1.6f, fan = AllAround, life = 0.34f, behind = fx.NearPlayer(at) });
        fx.Scatter(at, normal, radius, floor);
    }

    /// <summary>바닥에 떨어져 퍼짐: 바닥에 번지는 자국 + 위로 솟는 물보라</summary>
    public static void Splash(Vector3 at, float radius)
    {
        var fx = Current;
        fx.Add(new Bit { kind = Kind.Burst, at = at + Vector3.up * 0.06f, flat = true, size = radius * 2.1f, fan = AllAround, life = 0.5f });
        fx.Add(new Bit { kind = Kind.Burst, at = at, facing = Vector3.up, size = radius * 1.05f, fan = 1.45f, life = 0.36f, behind = fx.NearPlayer(at) });
        fx.Scatter(at, Vector3.up, radius, at.y);
    }

    public static void Clear()
    {
        if (_current) _current._bits.Clear();
    }

    // ───────────────────────── 움직임 ─────────────────────────

    void Add(Bit bit)
    {
        bit.born += _now;
        bit.seed = ++_seed % 97;
        _bits.Add(bit);
    }

    bool NearPlayer(Vector3 at) => _player && (_player.position - at).sqrMagnitude < 2.6f * 2.6f;

    void Scatter(Vector3 at, Vector3 normal, float radius, float floor)
    {
        int s = ++_seed;
        bool behind = NearPlayer(at);
        for (int i = 0; i < 4; i++)
            Add(new Bit
            {
                kind = Kind.Wisp, at = at + InBox(s, 700 + i * 4) * (radius * 0.5f) + normal * 0.7f, velocity = Vector3.up * Rand(s, 720 + i, 0.6f, 1.5f),
                size = radius * 0.7f, height = radius * 0.7f, life = Rand(s, 730 + i, 0.6f, 1.1f), behind = behind,
            });
        Vector3 x = Vector3.Cross(normal, Mathf.Abs(normal.y) > 0.9f ? Vector3.right : Vector3.up).normalized, y = Vector3.Cross(normal, x);
        const int count = 60;
        for (int i = 0; i < count; i++)
        {
            int n = i * 5;
            float a = (i + Rand(s, n)) / count * Mathf.PI * 2f;
            Vector3 outward = x * Mathf.Cos(a) + y * Mathf.Sin(a);
            Add(new Bit
            {
                kind = Kind.Drop, at = at + outward * (radius * 0.3f) + normal * 0.2f,
                velocity = outward * Rand(s, n + 1, 2.5f, 9f) + normal * Rand(s, n + 2, 4f, 13f),
                gravity = 24f, floor = floor, size = i % 6 == 0 ? Rand(s, n + 3, 0.09f, 0.14f) : Rand(s, n + 3, 0.03f, 0.09f), life = 1.6f,
            });
        }
    }

    void Awake()
    {
        _noise = new Texture2D(256, 256, TextureFormat.R16, false, true) { name = "AcidNoise", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
        var values = new ushort[256 * 256];
        for (int i = 0; i < values.Length; i++) values[i] = (ushort)(Rand(i, 77) * 65535f);
        _noise.SetPixelData(values, 0);
        _noise.Apply(false, true);

        _material = new Material(Resources.Load<Shader>(ShaderPath)) { renderQueue = 3060 };
        _material.SetTexture("_Noise", _noise);
        _mesh = new Mesh { name = "AcidFx" };
        _mesh.MarkDynamic();
        gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
        _renderer = gameObject.AddComponent<MeshRenderer>();
        _renderer.sharedMaterial = _material;
        _renderer.shadowCastingMode = ShadowCastingMode.Off;
        _renderer.receiveShadows = false;
        SeeThroughScreen.MarkAttack(_renderer);
        _renderer.enabled = false;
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
        if (dt > 0f)
        {
            Move(dt);
            foreach (var puddle in AcidPuddle.All) Simmer(puddle, dt);
            DripFromPlayer(dt);
        }

        bool any = _bits.Count > 0 || AcidPuddle.All.Count > 0 || AcidShot.All.Count > 0;
        var camera = any ? Camera.main : null;
        _renderer.enabled = camera;
        if (camera) Build(camera.transform);
    }

    void Move(float dt)
    {
        for (int i = _bits.Count - 1; i >= 0; i--)
        {
            var bit = _bits[i];
            float age = _now - bit.born;
            if (age < 0f) continue;
            if (age >= bit.life)
            {
                RemoveAt(i);
                if (bit.kind == Kind.Bubble && !bit.follow) Pop(bit);
                continue;
            }
            if (bit.kind == Kind.Burst || bit.kind == Kind.Bubble && !bit.follow) continue;

            bit.velocity += Vector3.down * (bit.gravity * dt);
            bit.at += (bit.follow ? bit.velocity + _playerVelocity : bit.velocity) * dt;
            if (bit.gravity > 0f && bit.velocity.y < 0f && bit.at.y < bit.floor) // 바닥에 닿은 방울은 작은 자국
            {
                RemoveAt(i);
                if (bit.size > 0.07f)
                    Add(new Bit { kind = Kind.Burst, at = new Vector3(bit.at.x, bit.floor + 0.04f, bit.at.z), flat = true, size = bit.size * 2.6f, fan = AllAround, life = 0.38f });
                continue;
            }
            _bits[i] = bit;
        }
    }

    void RemoveAt(int i)
    {
        _bits[i] = _bits[_bits.Count - 1];
        _bits.RemoveAt(_bits.Count - 1);
    }

    void Pop(Bit bubble)
    {
        for (int k = 0; k < 3; k++)
            Add(new Bit
            {
                kind = Kind.Drop, at = bubble.at, velocity = new Vector3(Rand(bubble.seed, k) - 0.5f, 1.4f, Rand(bubble.seed, k + 5) - 0.5f) * 2f,
                gravity = 12f, floor = bubble.floor, size = bubble.size * 0.28f, life = 0.5f,
            });
    }

    // 웅덩이가 끓음. 사라질 때가 되면 뜸해짐
    void Simmer(AcidPuddle puddle, float dt)
    {
        float left = Mathf.Clamp01(puddle.Left / 1.5f);
        Vector3 at = puddle.transform.position;
        puddle.bubbleIn -= dt;
        puddle.hazeIn -= dt;
        if (puddle.bubbleIn <= 0f)
        {
            int s = ++_seed;
            puddle.bubbleIn = Rand(s, 0, 0.04f, 0.11f) / Mathf.Max(0.3f, left);
            float size = Rand(s, 3) < 0.25f ? Rand(s, 4, 0.14f, 0.21f) : Rand(s, 4, 0.05f, 0.11f);
            Add(new Bit { kind = Kind.Bubble, at = at + OnDisc(s, puddle.Radius * 0.72f) + Vector3.up * (size * 0.35f), size = size, life = Rand(s, 5, 0.5f, 1f), floor = at.y });
        }
        if (puddle.hazeIn <= 0f && left >= 1f)
        {
            int s = ++_seed;
            puddle.hazeIn = Rand(s, 6, 0.3f, 0.6f);
            float height = Rand(s, 9, 0.7f, 1.2f);
            Add(new Bit { kind = Kind.Wisp, at = at + OnDisc(s, puddle.Radius * 0.7f) + Vector3.up * (height * 0.9f), velocity = Vector3.up * 0.9f, size = height * 0.7f, height = height, life = Rand(s, 10, 0.9f, 1.5f) });
        }
    }

    // 중독된 동안 C의 몸에서 뚝뚝 떨어지고 거품이 피어오름
    void DripFromPlayer(float dt)
    {
        if (!_player || !_vitals) return;
        Vector3 at = _player.position; // 몸 한가운데
        _playerVelocity = Vector3.ClampMagnitude((at - _playerAt) / dt, 9f);
        _playerAt = at;
        if (!_vitals.Poisoned || _vitals.IsDead) return;

        _dripIn -= dt;
        _bubbleIn -= dt;
        _hazeIn -= dt;
        float floor = at.y - 1f;
        if (_dripIn <= 0f)
        {
            int s = ++_seed;
            _dripIn = Rand(s, 0, 0.05f, 0.12f);
            Add(new Bit { kind = Kind.Drop, at = at + Around(s, 0.3f, -0.5f, 0.6f), velocity = Vector3.down * 0.4f + _playerVelocity * 0.75f, gravity = 7f, floor = floor, size = Rand(s, 3, 0.035f, 0.07f), life = 0.8f });
        }
        if (_bubbleIn <= 0f)
        {
            int s = ++_seed;
            _bubbleIn = Rand(s, 0, 0.12f, 0.25f);
            Add(new Bit { kind = Kind.Bubble, at = at + Around(s, 0.4f, -0.3f, 0.95f), velocity = Vector3.up * 0.5f, size = Rand(s, 3, 0.04f, 0.1f), life = Rand(s, 4, 0.4f, 0.7f), floor = floor, follow = true });
        }
        if (_hazeIn <= 0f)
        {
            _hazeIn = 0.22f;
            Add(new Bit { kind = Kind.Wisp, at = at + InBox(++_seed, 40) * 0.3f, velocity = Vector3.up * 0.6f + _playerVelocity * 0.5f, size = 0.4f, height = 0.5f, life = 0.8f });
        }
    }

    // ───────────────────────── 그리기 (먼 것부터) ─────────────────────────

    void Build(Transform camera)
    {
        _camera = camera;
        _order.Clear();
        _vertices.Clear();
        _shapes.Clear();
        _states.Clear();
        _meters.Clear();
        _triangles.Clear();

        // 바닥에 눕는 것은 늘 먼저: 웅덩이 → 자국 → 나머지
        for (int i = 0; i < AcidPuddle.All.Count; i++) _order.Add(new Order { far = 1e6f - i, from = From.Puddles, index = i });
        for (int i = 0; i < _bits.Count; i++)
            if (_now >= _bits[i].born)
                _order.Add(new Order { far = _bits[i].flat ? 1e5f - i : Vector3.Distance(camera.position, _bits[i].at), from = From.Bits, index = i });
        for (int i = 0; i < AcidShot.All.Count; i++)
            _order.Add(new Order { far = Vector3.Distance(camera.position, AcidShot.All[i].transform.position), from = From.Shots, index = i });
        _order.Sort(FarFirst);

        foreach (var o in _order)
        {
            if (o.from == From.Bits) Draw(_bits[o.index]);
            else if (o.from == From.Shots) Draw(AcidShot.All[o.index]);
            else Draw(AcidPuddle.All[o.index]);
        }

        _mesh.Clear();
        _mesh.SetVertices(_vertices);
        _mesh.SetUVs(0, _shapes);
        _mesh.SetUVs(1, _states);
        _mesh.SetUVs(2, _meters);
        _mesh.SetTriangles(_triangles, 0, false);
        _mesh.bounds = new Bounds(camera.position, Vector3.one * 500f); // 늘 그림
    }

    void Draw(AcidPuddle puddle)
    {
        float spread = 1f - Mathf.Pow(1f - Mathf.Clamp01(puddle.Age / 0.22f), 3f), half = puddle.Radius / 0.88f; // 셰이더의 평균 가장자리가 실제 반지름에 오게
        Quad(Kind.Puddle, puddle.transform.position + Vector3.up * 0.05f, Vector3.right * half, Vector3.forward * half, puddle.Seed, spread, 0f, puddle.Age, 1f, half);
    }

    void Draw(AcidShot shot)
    {
        float half = shot.Size * 0.5f / 0.8f * Mathf.Lerp(0.55f, 1f, Mathf.Clamp01(shot.Age / 0.07f));
        Streak(Kind.Ball, shot.transform.position, shot.Velocity, half, 1f + 1.3f * Mathf.Clamp01(shot.Age / 0.1f), shot.Seed, 0f, shot.Age, half * 0.5f);
    }

    void Draw(in Bit bit)
    {
        float age = _now - bit.born, k = age / bit.life;
        Vector3 right = _camera.right, up = _camera.up;
        switch (bit.kind)
        {
            case Kind.Drop:
                float half = bit.size * Mathf.Clamp01((1f - k) * 4f) * Mathf.InverseLerp(1.5f, 5f, Vector3.Distance(_camera.position, bit.at)); // 카메라 코앞의 방울이 화면을 덮지 않게
                Streak(Kind.Drop, bit.at, bit.velocity, half, 1f + Mathf.Min(1.9f, bit.velocity.magnitude * 0.11f), bit.seed, k, age, 0f);
                break;
            case Kind.Burst when bit.flat:
                Quad(bit.kind, bit.at, Vector3.right * bit.size, Vector3.forward * bit.size, bit.seed, k, bit.fan, age, 1f, bit.size);
                break;
            case Kind.Burst:
                var aim = new Vector2(Vector3.Dot(bit.facing, right), Vector3.Dot(bit.facing, up));
                float side = Mathf.Clamp01(aim.magnitude);
                aim = side < 0.02f ? Vector2.up : aim.normalized;
                float fan = bit.fan > 3f ? bit.fan : Mathf.Lerp(AllAround, bit.fan, side * 1.3f); // 정면으로 보이면 사방으로
                Quad(bit.kind, bit.behind ? Behind(bit.at) : Pull(bit.at, bit.size * 0.25f), (right * aim.x + up * aim.y) * bit.size, (up * aim.x - right * aim.y) * bit.size, bit.seed, k, fan, age, 1f, bit.size);
                break;
            case Kind.Wisp:
                Quad(bit.kind, bit.behind ? Behind(bit.at) : bit.at, right * bit.size, Vector3.up * bit.height, bit.seed, k, 0f, age, bit.size / bit.height, bit.size);
                break;
            case Kind.Bubble:
                float swell = bit.size * Mathf.Sqrt(Mathf.Clamp01(k / 0.5f));
                Quad(bit.kind, bit.at, right * swell, up * swell, bit.seed, k, 0f, age, 1f, swell);
                break;
        }
    }

    Vector3 Pull(Vector3 at, float by) // 카메라 쪽으로 당겨 바닥 · 벽에 파묻히지 않게
    {
        Vector3 to = _camera.position - at;
        return at + to.normalized * Mathf.Min(by, to.magnitude * 0.3f);
    }

    Vector3 Behind(Vector3 at) => at + (at - _camera.position).normalized * 0.9f;

    // 나는 쪽으로 늘어난 사각형. 머리가 at에 오고, 화면 안쪽으로 날수록 덜 늘어남
    void Streak(Kind kind, Vector3 at, Vector3 velocity, float half, float aspect, int seed, float k, float age, float pull)
    {
        if (half <= 0.002f) return;
        Vector3 to = (_camera.position - at).normalized, flat = Vector3.ProjectOnPlane(velocity, to);
        float side = velocity.sqrMagnitude > 0.01f ? flat.magnitude / velocity.magnitude : 0f;
        Vector3 x = side > 0.02f ? flat.normalized : _camera.up, y = Vector3.Cross(to, x);
        aspect = 1.02f + (aspect - 1f) * side;
        Quad(kind, Pull(at, pull) - x * (half * (aspect - 1f)), x * (half * aspect), y * half, seed, k, Mathf.Clamp(x.y, -0.98f, 0.98f), age, aspect, half);
    }

    void Quad(Kind kind, Vector3 center, Vector3 x, Vector3 y, int seed, float k, float arg, float age, float aspect, float meters)
    {
        x *= Margin;
        y *= Margin;
        int n = _vertices.Count;
        for (int i = 0; i < 4; i++)
        {
            float u = i == 0 || i == 3 ? -1f : 1f, w = i < 2 ? -1f : 1f;
            _vertices.Add(center + x * u + y * w);
            _shapes.Add(new Vector4(u, w, (int)kind, seed));
            _states.Add(new Vector4(k, arg, age, aspect));
            _meters.Add(new Vector2(meters, 0f));
        }
        _triangles.Add(n); _triangles.Add(n + 1); _triangles.Add(n + 2);
        _triangles.Add(n); _triangles.Add(n + 2); _triangles.Add(n + 3);
    }

    // ───────────────────────── 난수 (게임의 Random 순서를 건드리지 않음) ─────────────────────────

    static float Rand(int s, int i)
    {
        unchecked
        {
            uint h = (uint)(s * 73856093) ^ (uint)(i * 19349663);
            h = (h ^ (h >> 16)) * 0x45d9f3b;
            h = (h ^ (h >> 16)) * 0x45d9f3b;
            return ((h ^ (h >> 16)) & 0xffffff) / 16777216f;
        }
    }
    static float Rand(int s, int i, float min, float max) => Mathf.Lerp(min, max, Rand(s, i));
    static Vector3 InBox(int s, int i) => new Vector3(Rand(s, i) - 0.5f, Rand(s, i + 1) - 0.5f, Rand(s, i + 2) - 0.5f) * 2f;
    static Vector3 OnDisc(int s, float radius) => Around(s, Mathf.Sqrt(Rand(s, 2)) * radius, 0f, 0f);
    static Vector3 Around(int s, float radius, float low, float high)
    {
        float a = Rand(s, 1) * Mathf.PI * 2f;
        return new Vector3(Mathf.Cos(a) * radius, Rand(s, 11, low, high), Mathf.Sin(a) * radius);
    }
}
