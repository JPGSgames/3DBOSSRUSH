using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 저격의 조준 · 격발 · 명중을 신전 벽과 같은 붓 질감으로 그림 (SniperSkill이 부름, docs/intent/sniper-climax.md, 시안 I "그림 위주").
///  - 조준경: 렌즈 안의 먼지가 겨눌수록 멎고, 가장자리가 흐려지고, 테가 진홍으로 빛남
///  - 격발: 총구 불꽃, 큰 고리 바로 뒤에 작은 고리가 붙은 쌍 4개(사용자 그림의 배치), 붓선 하나로 남는 탄길, 충격파가 바닥을 훑는 먼지
///  - 명중: 진홍 → 주황 → 크림으로 겹쳐 바른 불꽃, 물감 불티, 부서져 튀는 껍질과 돌
/// 불티 · 조각의 움직임은 게임 시간(쏜 뒤의 슬로모션을 따름), 불꽃이 꺼지는 빠르기는 실제 시간입니다.
/// 그리기는 SniperPaintScreen(화면 패스)과 Resources/SniperPaint.shader. 크기 · 시간 · 개수는 모두 임시 값입니다.
/// </summary>
[DefaultExecutionOrder(120)] // SniperSkill(115)이 값을 넣은 뒤
public class SniperPaintFx : MonoBehaviour
{
    public enum HitKind { None, World, Boss }

    const int MoteCount = 420, HitRocks = 84, FloorRocks = 150;
    const float LastSeconds = 4f;      // 쏜 뒤 이만큼(게임 시간) 지나면 모두 사라져 있음
    const float RockLife = 2.6f;       // 조각이 누워 있다가 작아지기 시작하는 때

    struct Spark { public Vector3 at, velocity; public float age, life, width, heat, drag; public int id; }
    class Rock { public Transform t; public Renderer r; public Vector3 velocity, spin; public float radius, delay; public bool live, rest; }

    static SniperPaintFx _current;
    readonly List<Spark> _sparks = new List<Spark>(900);
    readonly List<Rock> _rocks = new List<Rock>(HitRocks + FloorRocks);
    readonly Vector4[] _motes = new Vector4[MoteCount];
    readonly Vector3[] _moteVelocity = new Vector3[MoteCount];
    bool _motesOut, _motesBlown;
    int _motesFrame = -1;

    readonly List<Vector3> _v = new List<Vector3>();
    readonly List<Color> _c = new List<Color>();
    readonly List<Vector4> _u = new List<Vector4>(), _u1 = new List<Vector4>();
    readonly List<int> _t = new List<int>();
    Mesh _glow, _ringMesh, _dabs;
    Mesh[] _rockShapes;
    Material _shell, _stone;
    SniperPaintScreen _screen;

    Vector3 _muzzle, _end, _dir, _side, _up, _normal, _feet;
    float _floor, _game, _shotAt, _releaseAt, _expo = 1f;
    bool _fired, _burst;
    HitKind _hit;

    Vector4 _draw;                     // 준비될 때까지의 고조 (Draw)
    Vector4 _scope, _sight;            // SniperSkill이 매 프레임 넣음 (조준경이 아니면 _scope.x = 0)
    float _steady;                     // 겨눔이 잦아든 정도 0~1 (먼지가 멎고 주변이 살짝 어두워짐)
    float _near = 1f;   // 가까이서 맞을 때 명중 효과를 줄이는 비율
    Vector3 _eye, _right, _camUp, _forward;
    Matrix4x4 _vp;
    float _aspect = 16f / 9f;

    /// <summary>쏜 뒤의 연출이 아직 남아 있는지</summary>
    public bool Playing => _fired;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => _current = null;

    /// <summary>처음 부를 때 만들어 둠 (저격총을 꺼낼 때). 쏘는 순간에 만들면 화면이 멈칫함</summary>
    public static SniperPaintFx Get()
    {
        if (_current) return _current;
        var shader = Resources.Load<Shader>("SniperPaint");
        var skin = Resources.Load<Shader>("AnimeSurface");
        if (!shader || !skin) { Debug.LogWarning("[SniperPaintFx] Resources/SniperPaint 또는 AnimeSurface 셰이더가 없어 저격 연출을 건너뜁니다."); return null; }
        _current = new GameObject("SniperPaintFx").AddComponent<SniperPaintFx>();
        _current.Build(shader, skin);
        return _current;
    }

    void Build(Shader shader, Shader skin)
    {
        _glow = NewMesh("SniperGlow");
        _ringMesh = NewMesh("SniperRings");
        _dabs = NewMesh("SniperDabs");
        _screen = new SniperPaintScreen(shader) { glow = _glow, rings = _ringMesh, dabs = _dabs };
        _shell = new Material(skin) { color = new Color(0.42f, 0.07f, 0.14f) };   // 보스 껍질
        _stone = new Material(skin) { color = new Color(0.62f, 0.54f, 0.58f) };   // 신전 돌
        _rockShapes = new Mesh[7];
        for (int i = 0; i < _rockShapes.Length; i++) _rockShapes[i] = RockShape(i);
        for (int i = 0; i < HitRocks + FloorRocks; i++)
        {
            var go = new GameObject("SniperRock");
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = _rockShapes[i % _rockShapes.Length];
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = _stone;
            r.enabled = false;
            if (i >= HitRocks) r.shadowCastingMode = ShadowCastingMode.Off;   // 바닥의 잔돌은 그림자가 안 보일 만큼 작음
            _rocks.Add(new Rock { t = go.transform, r = r });
        }
    }

    static Mesh NewMesh(string name)
    {
        var m = new Mesh { name = name, indexFormat = IndexFormat.UInt32, hideFlags = HideFlags.HideAndDontSave };
        m.MarkDynamic();
        return m;
    }

    // 면이 거친 돌: 공을 울퉁불퉁하게 만들고 몇 군데를 평평하게 깨뜨림
    static Mesh RockShape(int seed)
    {
        var rnd = new System.Random(seed * 77 + 3);
        float N() => (float)rnd.NextDouble();
        var cuts = new Vector4[9];
        for (int i = 0; i < cuts.Length; i++)
        {
            var d = new Vector3(N() * 2f - 1f, N() * 2f - 1f, N() * 2f - 1f).normalized;
            cuts[i] = new Vector4(d.x, d.y, d.z, Mathf.Lerp(0.42f, 0.8f, N()));
        }
        var stretch = new Vector3(Mathf.Lerp(0.7f, 1.35f, N()), Mathf.Lerp(0.5f, 0.9f, N()), Mathf.Lerp(0.7f, 1.1f, N()));
        const int Around = 10, Down = 7;   // 공을 나눈 수
        Vector3 Point(int a, int d)
        {
            float u = (a % Around) * Mathf.PI * 2f / Around, w = d * Mathf.PI / Down;
            var p = new Vector3(Mathf.Sin(w) * Mathf.Cos(u), Mathf.Cos(w), Mathf.Sin(w) * Mathf.Sin(u));
            foreach (var c in cuts)
            {
                float over = Vector3.Dot(p, c) - c.w;
                if (over > 0f) p -= (Vector3)c * over;
            }
            p *= 1f + 0.10f * (Mathf.PerlinNoise(p.x * 3f + seed, p.y * 3f + p.z * 2f) - 0.5f) + 0.05f * (Mathf.PerlinNoise(p.z * 9f, p.x * 9f + p.y * 7f) - 0.5f);
            return Vector3.Scale(p, stretch);
        }
        var v = new List<Vector3>();
        for (int d = 0; d < Down; d++)
            for (int a = 0; a < Around; a++)
            {
                Vector3 p00 = Point(a, d), p10 = Point(a + 1, d), p01 = Point(a, d + 1), p11 = Point(a + 1, d + 1);
                if (d > 0) { v.Add(p00); v.Add(p10); v.Add(p11); }
                if (d < Down - 1) { v.Add(p00); v.Add(p11); v.Add(p01); }
            }
        var t = new int[v.Count];
        for (int i = 0; i < t.Length; i++) t[i] = i;
        var m = new Mesh { name = "SniperRock", hideFlags = HideFlags.HideAndDontSave };
        m.SetVertices(v);
        m.SetTriangles(t, 0);
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    void OnEnable() => RenderPipelineManager.beginCameraRendering += OnCamera;
    void OnDisable() => RenderPipelineManager.beginCameraRendering -= OnCamera;

    void OnDestroy()
    {
        if (_current == this) _current = null;
        foreach (var o in new Object[] { _glow, _ringMesh, _dabs, _shell, _stone, _screen?.material }) if (o) Destroy(o);
        if (_rockShapes != null) foreach (var m in _rockShapes) if (m) Destroy(m);
    }

    // ───────────────────────── SniperSkill이 부르는 것 ─────────────────────────

    /// <summary>모두 지움 (새 게임 · 다시 도전 · 저격총을 새로 꺼낼 때)</summary>
    public void Clear()
    {
        _fired = _burst = _motesOut = false;
        _scope = Vector4.zero;
        _steady = 0f;
        _expo = 1f;
        _sparks.Clear();
        foreach (var r in _rocks) Hide(r);
    }

    static void Hide(Rock r) { r.live = false; r.r.enabled = false; }

    /// <summary>조준경 화면. radius: 렌즈 반지름(화면 높이 비율), outside: 바깥 어두움, shade: 눈을 대는 순간의 어두움, open: 렌즈가 열린 정도</summary>
    public void Scope(float radius, float outside, float shade, float open, bool ready, float readyAgo, float timeLeft, float steady)
    {
        _scope = new Vector4(radius, outside, shade, open);
        _sight = new Vector4(ready ? 1f : 0f, readyAgo, timeLeft, 0f);
        _steady = steady;
    }

    /// <summary>준비될 때까지의 고조. tension: 렌즈 가장자리로 조여 오는 붓자국 0~1, notches: 테두리에 켜진 칸 (0~6),
    /// pulse: 방금 켜진 칸의 번쩍임, strength: 칸의 진하기 (준비되면 온전한 테두리에 자리를 넘기고 사라짐)</summary>
    public void Draw(float tension, int notches, float pulse, float strength) => _draw = new Vector4(tension, notches, pulse, strength);

    public void NoScope() => _scope = Vector4.zero;

    /// <summary>한 발. releaseAt: 멈춤이 풀리는 실제 시간 (명중 · 충격파는 이때 터짐)</summary>
    public void Fire(Vector3 muzzle, Vector3 end, HitKind hit, Vector3 normal, Vector3 feet, float releaseAt)
    {
        foreach (var r in _rocks) Hide(r);
        _sparks.Clear();
        _muzzle = muzzle;
        _end = end;
        _hit = hit;
        _dir = (end - muzzle).sqrMagnitude > 1e-6f ? (end - muzzle).normalized : Vector3.forward;
        _side = Vector3.Cross(Vector3.up, _dir);
        _side = _side.sqrMagnitude > 1e-4f ? _side.normalized : Vector3.right;
        _up = Vector3.Cross(_dir, _side);
        _normal = hit == HitKind.World && normal.sqrMagnitude > 0.1f ? Vector3.Slerp(-_dir, normal, 0.6f) : Vector3.Slerp(-_dir, Vector3.up, 0.12f);
        _floor = feet.y;
        _feet = feet;
        // 코앞에서 맞으면 불티 · 조각 · 연기가 화면을 덮지 않게 작게 (카메라는 C의 어깨 뒤 3.5m쯤)
        _near = Mathf.Clamp((Vector3.Distance(muzzle, end) + 3.5f) / 13f, 0.35f, 1f);
        _shotAt = Time.unscaledTime;
        _releaseAt = releaseAt;
        _game = 0f;
        _fired = true;
        _burst = _motesBlown = false;
        NoScope();
        for (int i = 0; i < 110; i++)
        {
            Vector3 d = (_dir + Random.insideUnitSphere * 0.55f).normalized;
            Add(muzzle + _dir * 0.1f, d * Mathf.Lerp(6f, 42f, Mathf.Pow(Random.value, 1.6f)), Mathf.Lerp(0.10f, 0.45f, Random.value * Random.value),
                Random.Range(0.006f, 0.016f), Random.Range(3f, 9f), 5f);
        }
    }

    void Add(Vector3 at, Vector3 velocity, float life, float width, float heat, float drag) =>
        _sparks.Add(new Spark { at = at, velocity = velocity, life = life, width = width, heat = heat, drag = drag, id = _sparks.Count });

    // ───────────────────────── 움직임 ─────────────────────────

    // 멈춤이 풀리는 순간: 맞은 자리의 불티와 조각, 충격파에 튀는 바닥의 잔돌
    void Burst()
    {
        _burst = true;
        if (_hit != HitKind.None)
        {
            // 불티는 열세 갈래로 뭉쳐 튐 (고르게 퍼지면 민들레처럼 보임)
            var jet = new Vector3[13];
            for (int i = 0; i < jet.Length; i++) jet[i] = (_normal * Random.Range(0.1f, 1f) + Random.onUnitSphere * 0.95f).normalized;
            for (int i = 0; i < 760; i++)
            {
                Vector3 d = i % 3 == 0
                    ? (Vector3.ProjectOnPlane(Random.onUnitSphere, _dir).normalized + _normal * 0.25f).normalized
                    : (jet[i % 13] + Random.insideUnitSphere * (i % 4 == 0 ? 0.6f : 0.16f)).normalized;
                float speed = Mathf.Lerp(4f, 95f, Mathf.Pow(Random.value, 1.9f)) * 1.25f * (0.45f + 0.8f * (i % 13 * 7 % 13) / 13f);
                Add(_end + (_normal * 0.15f + Random.insideUnitSphere * 0.2f) * _near, d * (speed * _near), Mathf.Lerp(0.25f, 1.25f, Random.value * Random.value),
                    Random.Range(0.012f, 0.034f) * _near, Random.Range(4f, 12f), Random.Range(1.6f, 3.6f));
            }
            int pieces = _hit == HitKind.Boss ? HitRocks : HitRocks / 2;
            for (int i = 0; i < pieces; i++)
            {
                float s = Mathf.Lerp(0.05f, 0.62f, Mathf.Pow(Random.value, 3.2f)) * _near;
                Vector3 d = (_normal * 0.55f + Random.insideUnitSphere * 1.15f + Vector3.up * 0.3f).normalized;
                Throw(_rocks[i], _end + (_normal * 0.3f + Random.insideUnitSphere * 0.7f) * _near, d * (Mathf.Lerp(30f, 11f, s / 0.62f) * Random.Range(0.6f, 1.35f)), s,
                    _hit == HitKind.Boss && i % 5 < 3 ? _shell : _stone, 0f);
            }
        }
        for (int i = 0; i < FloorRocks; i++)
        {
            float a = Random.value * Mathf.PI * 2f, d = Mathf.Lerp(1.6f, 26f, Mathf.Sqrt(Random.value));
            var o = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            Throw(_rocks[HitRocks + i], _feet + o * d + Vector3.up * 0.05f,
                o * Random.Range(2f, 7f) + Vector3.up * (Random.Range(1.5f, 6.5f) * Mathf.Lerp(1f, 0.6f, d / 26f)),
                Mathf.Lerp(0.025f, 0.15f, Mathf.Pow(Random.value, 3f)), _stone, d / 46f);
        }
    }

    static void Throw(Rock r, Vector3 at, Vector3 velocity, float radius, Material material, float delay)
    {
        r.t.SetPositionAndRotation(at, Random.rotation);
        r.t.localScale = Vector3.one * radius;
        r.r.sharedMaterial = material;
        r.r.enabled = delay <= 0f;
        r.velocity = velocity;
        r.spin = Random.insideUnitSphere * Mathf.Lerp(900f, 260f, radius / 0.6f);
        r.radius = radius;
        r.delay = delay;
        r.live = true;
        r.rest = false;
    }

    void LateUpdate()
    {
        // 겨눌수록 주변이 살짝 어두워지고, 쏘거나 풀면 돌아옴
        _expo = Mathf.MoveTowards(_expo, _scope.x > 0f ? Mathf.Lerp(1f, 0.85f, _steady) : 1f, Time.unscaledDeltaTime * (_scope.x > 0f ? 1f : 0.3f));
        if (!_fired) return;
        float dt = Time.deltaTime;
        _game += dt;
        if (!_burst && Time.unscaledTime >= _releaseAt) Burst();
        if (_game > LastSeconds) { Clear(); return; }

        for (int i = _sparks.Count - 1; i >= 0; i--)
        {
            var s = _sparks[i];
            s.age += dt;
            if (s.age > s.life)
            {
                _sparks[i] = _sparks[_sparks.Count - 1];
                _sparks.RemoveAt(_sparks.Count - 1);
                continue;
            }
            s.velocity = s.velocity * Mathf.Exp(-s.drag * dt) + Vector3.down * (9.8f * dt);
            s.at += s.velocity * dt;
            if (s.at.y < _floor + 0.02f && s.velocity.y < 0f)
            {
                s.at.y = _floor + 0.02f;
                s.velocity.y *= -0.45f;
                s.velocity *= 0.7f;
            }
            _sparks[i] = s;
        }

        float shrink = 1f - Mathf.SmoothStep(0f, 1f, (_game - RockLife) / 0.7f);
        foreach (var r in _rocks)
        {
            if (!r.live) continue;
            if (shrink <= 0f) { Hide(r); continue; }
            if (r.delay > 0f)
            {
                r.delay -= dt;
                if (r.delay > 0f) continue;
                r.r.enabled = true;
            }
            if (!r.rest)
            {
                r.velocity += Vector3.down * (13f * dt);
                Vector3 p = r.t.position + r.velocity * dt;
                float low = _floor + r.radius * 0.6f;
                if (p.y < low && r.velocity.y < 0f)
                {
                    p.y = low;
                    r.velocity = new Vector3(r.velocity.x * 0.55f, -r.velocity.y * 0.32f, r.velocity.z * 0.55f);
                    r.spin *= 0.5f;
                    r.rest = r.velocity.magnitude < 0.8f;
                }
                r.t.position = p;
                r.t.Rotate(r.spin * dt, Space.World);
            }
            // 카메라 바로 앞을 지나는 큰 조각은 C를 가리지 않게 작아짐
            float near = r.radius < 0.12f ? 1f : Mathf.Clamp01((Vector3.Distance(r.t.position, _eye) - 5f) / 4f);
            r.t.localScale = Vector3.one * (r.radius * near * shrink);
        }
    }

    // ───────────────────────── 그리기 ─────────────────────────

    void OnCamera(ScriptableRenderContext context, Camera camera)
    {
        bool scope = _scope.x > 0f;
        if (!scope && !_fired && _expo > 0.999f) return;
        if (camera.cameraType != CameraType.Game || camera != Camera.main) return;
        var renderer = camera.GetUniversalAdditionalCameraData().scriptableRenderer;
        if (renderer == null) return;

        var t = camera.transform;
        _eye = t.position; _right = t.right; _camUp = t.up; _forward = t.forward;
        Matrix4x4 proj = camera.projectionMatrix, view = camera.worldToCameraMatrix;
        _vp = proj * view;
        _aspect = proj.m11 / proj.m00;
        var tan = new Vector4(1f / proj.m00, 1f / proj.m11, _aspect, 0f);

        var m = _screen.material;
        m.SetMatrix("_SpVP", GL.GetGPUProjectionMatrix(proj, true) * view);
        m.SetVector("_SpCam", _eye);
        m.SetVector("_SpRt", _right);
        m.SetVector("_SpUp", _camUp);
        m.SetVector("_SpFwd", _forward);
        m.SetVector("_SpTan", tan);
        m.SetVector("_SpScope", _scope);
        m.SetVector("_SpSight", _sight);
        m.SetVector("_SpDraw", _draw);
        m.SetFloat("_SpExpo", _expo);

        BuildGlow(tan);
        if (_fired)
        {
            BuildDabs();
            BuildRings();
            SetShot(m);
        }
        if (_fired != m.IsKeywordEnabled("_SP_SHOT")) { if (_fired) m.EnableKeyword("_SP_SHOT"); else m.DisableKeyword("_SP_SHOT"); }
        _screen.shot = _fired;
        renderer.EnqueuePass(_screen);
    }

    void SetShot(Material m)
    {
        float left = Time.unscaledTime - _releaseAt, r = Mathf.Max(0f, left);
        bool open = left >= 0f, struck = open && _hit != HitKind.None;
        float soft = GameSettings.FlashScale;   // 총구와 맞은 자리에서 확 터지는 빛
        float flash = soft * Mathf.Exp(-22f * r), hit = struck ? soft * Mathf.Exp(-9f * r) : 0f;
        Vector4 muzzle = OnScreen(_muzzle), ahead = OnScreen(_muzzle + _dir * 1.5f), end = OnScreen(_end);
        // 화면에서의 크기는 시안의 거리(28m)에서와 같게, 멀면 작고 가까우면 조금 크게
        float size = Mathf.Clamp(28f / Mathf.Max(1f, end.z), 0.4f, 1.35f);
        var to = new Vector2((ahead.x - muzzle.x) * _aspect, ahead.y - muzzle.y);
        to = to.sqrMagnitude > 1e-8f ? to.normalized : Vector2.right;

        m.SetVector("_SpMuzzle", _muzzle);
        m.SetVector("_SpEnd", _end);
        m.SetVector("_SpFeet", _feet);
        m.SetVector("_SpShotDir", _dir);
        m.SetVector("_SpHitN", _normal);
        m.SetFloat("_SpFloor", _floor);
        m.SetFloat("_SpNow", Time.unscaledTime - _shotAt);
        m.SetVector("_SpL1", new Vector3(1f, 0.60f, 0.30f) * (130f * flash));
        m.SetVector("_SpL2", new Vector3(1f, 0.56f, 0.28f) * (560f * hit * _near * _near));
        m.SetVector("_SpMuzzlePos", muzzle);
        m.SetVector("_SpHitPos", end);
        m.SetVector("_SpGas", new Vector4(to.x, to.y, 1.15f, muzzle.z > 0.1f ? soft * Mathf.Exp(-26f * r) : 0f));
        m.SetFloat("_SpGasSeed", 3f + r * 2.5f);
        m.SetVector("_SpHitFire", new Vector4(struck && end.z > 0.1f ? soft * 1.3f * Mathf.Exp(-11f * r) : 0f, 1.45f * size, 5f + r * 3f));

        // 먼지 · 연기는 느려진 시간을 따름
        float g = open ? _game : 0f;
        float thick = open ? 3.25f * Mathf.Clamp01(g * 14f) * Mathf.Exp(-1.35f * g) : 0f;
        m.SetVector("_SpDust", new Vector4(30f * (1f - Mathf.Exp(-2.3f * g)), 4.4f * Mathf.Clamp01(0.35f + g * 1.6f), thick, 4.7f));
        float hitSmoke = struck ? 2.4f * Mathf.Exp(-5f * g) : 0f, muzzleSmoke = open ? 1.1f * Mathf.Exp(-5.5f * g) : 0f;
        m.SetVector("_SpPuffB", new Vector4(Mathf.Lerp(0.5f, 4.4f, 1f - Mathf.Exp(-3.6f * g)) * _near, g * 1.8f, hitSmoke > 0.01f ? hitSmoke : 0f, 11f));
        m.SetVector("_SpPuffA", new Vector4(Mathf.Lerp(0.2f, 1.0f, 1f - Mathf.Exp(-5f * g)), g * 2.2f, muzzleSmoke > 0.01f ? muzzleSmoke : 0f, 23f));
        _screen.dust = thick > 0.02f || hitSmoke > 0.01f;
    }

    Vector4 OnScreen(Vector3 at)
    {
        Vector4 c = _vp * new Vector4(at.x, at.y, at.z, 1f);
        float w = Mathf.Abs(c.w) < 1e-4f ? 1e-4f : c.w;
        return new Vector4(c.x / w * 0.5f + 0.5f, c.y / w * 0.5f + 0.5f, c.w, 0f);
    }

    void Begin() { _v.Clear(); _c.Clear(); _u.Clear(); _u1.Clear(); _t.Clear(); }

    void Push(Mesh m)
    {
        m.Clear();
        if (_v.Count == 0) return;
        m.SetVertices(_v);
        m.SetColors(_c);
        m.SetUVs(0, _u);
        m.SetUVs(1, _u1);
        m.SetTriangles(_t, 0, false);
        m.bounds = new Bounds(Vector3.zero, Vector3.one * 2000f);
    }

    // 카메라를 보는 가는 띠 하나
    void Streak(Vector3 a, Vector3 b, float wa, float wb, Color c, float seed = 0f)
    {
        Vector3 s = Vector3.Cross(b - a, a - _eye).normalized;
        int f = _v.Count;
        _v.Add(a - s * wa); _v.Add(a + s * wa); _v.Add(b + s * wb); _v.Add(b - s * wb);
        _u.Add(new Vector4(-1.4f, 0f, seed)); _u.Add(new Vector4(1.4f, 0f, seed)); _u.Add(new Vector4(1.4f, 1f, seed)); _u.Add(new Vector4(-1.4f, 1f, seed));
        for (int i = 0; i < 4; i++) { _c.Add(c); _u1.Add(default); }
        _t.Add(f); _t.Add(f + 1); _t.Add(f + 2); _t.Add(f); _t.Add(f + 2); _t.Add(f + 3);
    }

    // 불티 다섯 중 둘만 굵은 붓자국으로 그림 (크림 → 주황 → 진홍으로 식음). 나머지는 번짐에만 보탬
    void BuildDabs()
    {
        Begin();
        foreach (var s in _sparks)
        {
            if (s.id * 7 % 10 >= 4) continue;
            int n = s.id + 1;
            float q = 1f - s.age / s.life, d = Vector3.Distance(s.at, _eye);
            float w = Mathf.Max(s.width * 3.4f, d * 0.0021f) * Mathf.Pow(q, 0.45f) * (0.6f + n * 37 % 100 / 100f);
            Color c = q > 0.72f ? new Color(1f, 0.90f, 0.70f) : q > 0.42f ? new Color(0.98f, 0.52f, 0.20f) : new Color(0.70f, 0.10f, 0.09f);
            float speed = s.velocity.magnitude;
            Vector3 dir = speed > 1e-3f ? s.velocity / speed : Vector3.up;
            float len = Mathf.Clamp(speed * 0.03f, w * 4f, 2.6f) * (0.35f + 1.3f * (n * 53 % 100) / 100f);
            Streak(s.at - dir * len, s.at + dir * w, w, w, c, n % 97);
        }
        // 탄길: 한순간 붓선 하나로 남았다가 총구 쪽부터 지워짐
        float r = Mathf.Max(0f, Time.unscaledTime - _releaseAt), k = Mathf.Exp(-8f * r);
        if (k > 0.06f)
        {
            Vector3 far = _hit == HitKind.None ? _muzzle + _dir * 70f : _end + _dir * 0.3f;
            Vector3 tail = Vector3.Lerp(_muzzle, far, 1f - Mathf.Exp(-6f * r));
            Streak(tail - _dir * 0.01f, far, 0.0042f * Vector3.Distance(_muzzle, _eye) * k, 0.0034f * Vector3.Distance(far, _eye) * k, new Color(1f, 0.86f, 0.64f));
        }
        Push(_dabs);
    }

    void BuildGlow(Vector4 tan)
    {
        Begin();
        foreach (var s in _sparks)
        {
            float q = Mathf.Pow(1f - s.age / s.life, 1.4f), px = Vector3.Distance(s.at, _eye) * 0.0011f;
            float w = Mathf.Max(s.width * (0.5f + 0.5f * q), px);
            Color hot = Color.Lerp(new Color(1f, 0.16f, 0.03f), new Color(1f, 0.72f, 0.36f), q * q) * (s.heat * q * Mathf.Min(1f, s.width / px + 0.3f));
            Streak(s.at - s.velocity * 0.024f - s.velocity.normalized * w, s.at + s.velocity.normalized * w, w * 0.5f, w, hot);
        }
        BuildMotes(tan);
        Push(_glow);
    }

    // 빛 받은 먼지: 겨누면 공기가 멎고, 쏘면 탄길 밖으로 쓸려 나감.
    // 조준하며 돌아봐도 렌즈 안에 늘 있도록, 보이는 원뿔을 벗어난 먼지는 반대쪽에서 다시 들어옴
    void BuildMotes(Vector4 tan)
    {
        bool seen = _scope.x > 0f && _scope.w > 0f;
        if (!seen && !(_fired && _motesOut)) { _motesOut = false; return; }
        const float Spread = 1.25f;
        if (!_motesOut)
        {
            _motesOut = true;
            for (int i = 0; i < MoteCount; i++)
            {
                float z = Mathf.Lerp(1.5f, 26f, Random.value), h = z * tan.y * Spread;
                Vector3 p = _eye + _forward * z + _right * (Random.Range(-1f, 1f) * h) + _camUp * (Random.Range(-1f, 1f) * h);
                _motes[i] = new Vector4(p.x, p.y, p.z, Random.Range(0.35f, 1f));
                _moteVelocity[i] = new Vector3(Random.Range(-1f, 1f), Random.Range(-0.2f, 0.9f), Random.Range(-1f, 1f));
            }
        }
        bool blow = _fired && !_motesBlown && Time.unscaledTime >= _releaseAt;
        if (blow) _motesBlown = true;
        float dt = _motesFrame == Time.frameCount ? 0f : _fired ? Time.deltaTime : Time.unscaledDeltaTime * (1f - 0.97f * _steady);
        _motesFrame = Time.frameCount;   // 한 프레임에 두 번 그려도 한 번만 움직임
        float slow = _fired ? Mathf.Exp(-2.4f * dt) : 1f, gone = _fired ? Mathf.Exp(-2.2f * _game) * 0.5f : _scope.w;
        if (gone < 0.02f) { _motesOut = false; return; }
        float fov = 2f * Mathf.Atan(tan.y) / (Mathf.PI / 3f);
        for (int i = 0; i < MoteCount; i++)
        {
            Vector3 p = _motes[i];
            float size = _motes[i].w;
            if (blow) _moteVelocity[i] = Vector3.ProjectOnPlane(p - _muzzle, _dir).normalized * Random.Range(12f, 40f) + _dir * Random.Range(3f, 14f);
            _moteVelocity[i] *= slow;
            p += _moteVelocity[i] * dt;
            Vector3 to = p - _eye;
            float z = Vector3.Dot(to, _forward);
            if (!_fired)
            {
                if (z < 1f || z > 27f) { z = z < 1f ? 26f : 1.5f; p = _eye + _forward * z; to = p - _eye; }
                float h = z * tan.y * Spread, x = Vector3.Dot(to, _right), y = Vector3.Dot(to, _camUp);
                p += _right * (Mathf.Repeat(x + h, 2f * h) - h - x) + _camUp * (Mathf.Repeat(y + h, 2f * h) - h - y);
            }
            _motes[i] = new Vector4(p.x, p.y, p.z, size);
            if (z < 0.7f) continue;
            float focus = Mathf.Abs(z - 24f) / 24f, w = z * fov * Mathf.Lerp(0.0022f, 0.0075f, focus) * size;
            Vector3 tail = _fired ? _moteVelocity[i] * 0.02f : Vector3.zero;
            Streak(p - _camUp * w - tail, p + _camUp * w, w * 0.7f, w * 0.7f, new Color(1f, 0.90f, 0.76f) * (Mathf.Lerp(3.2f, 0.26f, focus) * size * gone));
        }
    }

    // 소닉붐: 큰 고리 바로 뒤에 작은 고리가 붙은 쌍 4개, 뒤로 갈수록 작아짐 (사용자 그림의 배치 그대로)
    void BuildRings()
    {
        Begin();
        const float Scale = 1.35f;
        float length = Vector3.Distance(_muzzle, _end), span = Mathf.Min(length - 0.4f, 34f), gap = Mathf.Max(1.2f, span / 3.6f);
        for (int i = 3; i >= 0; i--)
        {
            float k = i / 3f, at = 0.4f + gap * i;
            if (at >= length) continue;
            float after = at + gap * Mathf.Lerp(0.27f, 0.18f, k);
            if (after < length) Ring(_muzzle + _dir * after, _side, _up, Mathf.Lerp(1.15f, 0.65f, k) * Scale, (_game - (i * 2 + 1) * 0.008f - after / 400f) / 0.75f, i * 2 + 1, Scale, true);
            Ring(_muzzle + _dir * at, _side, _up, Mathf.Lerp(3f, 1.5f, k) * Scale, (_game - i * 2 * 0.008f - at / 400f) / 0.8f, i * 2, Scale, true);
        }
        if (Time.unscaledTime >= _releaseAt)
        {
            // 선 없이 공기만 밀어내는 압력: 맞은 자리와 총구
            if (_hit != HitKind.None) Ring(_end + _normal * 0.4f, _right, _camUp, 5.5f, _game / 0.45f, 20, 1.5f, false);
            Ring(_muzzle, _right, _camUp, 9f, _game / 0.7f, 21, 2.6f, false);
        }
        Push(_ringMesh);
    }

    void Ring(Vector3 at, Vector3 x, Vector3 y, float radius, float t, int seed, float power, bool line)
    {
        if (t <= 0f || t >= 1f) return;
        Vector4 center = OnScreen(at);
        if (center.z < 0.1f) return;
        const int N = 96;
        float R = radius * Mathf.Lerp(0.25f, 1.5f, 1f - Mathf.Pow(1f - t, 3f)), w = radius * Mathf.Lerp(0.20f, 0.34f, t);
        float push = -0.0236f * power * Mathf.Pow(1f - t, 1.25f), ink = line ? 0.95f * Mathf.Pow(1f - t, 1.5f) : 0f;
        int first = _v.Count;
        for (int i = 0; i <= N; i++)
        {
            float a = i * Mathf.PI * 2f / N, cos = Mathf.Cos(a), sin = Mathf.Sin(a);
            Vector3 d = x * cos + y * sin;
            float n = 0.65f + 0.7f * Mathf.PerlinNoise(cos * 1.6f + seed * 3.1f + 9f, sin * 1.6f + 9f);
            Vector4 s = OnScreen(at + d * R);
            var o = new Vector2((s.x - center.x) * _aspect, s.y - center.y);
            float m = o.magnitude;
            o = m > 1e-4f && s.z > 0.1f ? o / m : Vector2.zero;
            float amount = push * n * Mathf.Clamp01(m * 5f);
            for (int e = -1; e <= 1; e += 2)
            {
                _v.Add(at + d * Mathf.Max(0.01f, R + e * w));
                _c.Add(Color.white);
                _u.Add(new Vector4(e, cos * 3f + seed, sin * 3f, 0f));
                _u1.Add(new Vector4(o.x * amount / _aspect, o.y * amount, ink * n, 0f));
            }
        }
        for (int i = 0; i < N; i++)
        {
            int f = first + i * 2;
            _t.Add(f); _t.Add(f + 1); _t.Add(f + 3); _t.Add(f); _t.Add(f + 3); _t.Add(f + 2);
        }
    }
}
