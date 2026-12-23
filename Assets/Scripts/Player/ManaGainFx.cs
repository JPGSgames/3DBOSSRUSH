using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 보스를 맞혀 마나를 얻는 이펙트 (시안 B "떠도는 불티", 2026-12-23 사용자 선택). 맞은 자리에서 보라 불티가 튀어 잠깐 떠 있다가
/// 하나씩 C의 몸으로 빨려 듭니다. 불티 하나가 몸에 닿는 순간 Q 카드나 마나 막대에도 붓자국 하나가 꽂히고, 그 몫만큼 마나가 차 보입니다.
/// 마나 자체는 맞힌 즉시 오르므로(PlayerVitals.AddMana) Q를 쓸 수 있는 때는 달라지지 않습니다.
/// 살아 있는 것을 모두 메시 하나에 매 프레임 다시 그립니다 (Resources/ManaPaint.shader). 크기는 720p 화면의 픽셀, 수치는 모두 임시 값입니다.
/// </summary>
[DefaultExecutionOrder(1001)] // 보스와 카메라의 자리가 다 정해진 뒤
public class ManaGainFx : MonoBehaviour
{
    public const string ShaderPath = "ManaPaint";

    const int BodyFlecks = 14, HeadFlecks = 22;
    const float HudFlight = 0.24f;       // 카드 · 막대로 꽂히는 붓자국이 나는 시간 (초). 불티가 몸에 닿을 때 같이 닿음
    const float FlowTime = 0.13f;        // 막대로 들어온 마나가 오른쪽 끝에서 찬 곳까지 흐르는 시간 (초). 그만큼 먼저 막대 끝에 닿음
    const float WispDelay = 0.60f, WispLife = 0.42f;   // 몸을 감아 오르는 붓줄
    const float SplashDelay = 0.56f, SplashLife = 0.55f;   // 카드와 막대 뒤를 쓸고 가는 붓질
    const int Steps = 26;

    struct Fleck
    {
        public Vector3 at, speed;        // 떠 있는 동안의 자리와 속도. 빨려 들기 시작하면 at이 출발점
        public Vector2 bend, end;        // 몸으로 휘어 들어가는 길, 몸에서 닿는 곳
        public float age, hang, fly, size, length, seed, mana;
        public bool card;                // 화면에서는 카드로 (아니면 마나 막대로)
        public Vector2 from;             // 화면에서 날아오는 방향과 거리
        public float Landing => hang + fly;
    }

    // 한 번 맞힐 때마다 하나: 몸을 감는 붓줄과 카드 · 막대 뒤의 붓질
    struct Gain
    {
        public float age, seed;
        public bool big, card;
    }

    static ManaGainFx _instance;

    // HUD가 그릴 때마다 알려 주는 자리 (화면 비율, 왼쪽 위가 0). 레이아웃 수치를 두 곳에 두지 않으려고
    static Vector2 _cardAt, _barAt;   // 카드 가운데, 마나 막대의 오른쪽 끝
    static int _cardFrame = -9, _barFrame = -9;   // 마지막으로 그려진 프레임. 메뉴 · 컷신처럼 HUD가 없을 때는 붓자국도 없음
    public static void CardAt(Vector2 at) { _cardAt = Share(at); _cardFrame = Time.frameCount; }
    public static void BarAt(Vector2 end) { _barAt = Share(end); _barFrame = Time.frameCount; }
    /// <summary>지금 막대 안을 흐르는 마나들 (0 = 막대의 오른쪽 끝, 1 = 찬 곳에 닿음). PlayerVitals가 막대 안에 그림</summary>
    public static IReadOnlyList<float> Flowing => _flowing;
    static readonly List<float> _flowing = new List<float>();
    static bool CardShown => Time.frameCount - _cardFrame <= 2;
    static bool BarShown => Time.frameCount - _barFrame <= 2;
    static Vector2 Share(Vector2 at) => new Vector2(at.x / Screen.width, at.y / Screen.height);

    readonly List<Fleck> _flecks = new List<Fleck>();
    readonly List<Gain> _gains = new List<Gain>();
    readonly System.Random _random = new System.Random(41);   // 게임의 난수를 건드리지 않음
    readonly List<Vector3> _vertices = new List<Vector3>();
    readonly List<Color> _colors = new List<Color>();
    readonly List<Vector4> _shape = new List<Vector4>();
    readonly List<int> _world = new List<int>(), _hud = new List<int>();
    readonly Vector3[] _path = new Vector3[Steps + 1];
    PlayerVitals _vitals;
    Mesh _mesh;
    Material _worldMaterial, _hudMaterial;
    MeshRenderer _renderer;
    Vector3 _eye, _ahead, _right, _up;
    float _pixel;    // 1 m 앞에서 720p 한 픽셀의 크기 (m)
    float _aspect;

    // ───────────────────────── 부르는 곳 ─────────────────────────

    /// <summary>보스를 맞혀 마나를 얻음. mana는 불티가 닿는 대로 나누어 vitals.ReceiveMana로 넘김. 그릴 수 없으면 false</summary>
    /// <param name="ready">Q를 이미 쓸 수 있으면 카드 뒤의 붓질은 생략 (다 찬 카드를 계속 흔들지 않게)</param>
    public static bool Play(PlayerVitals vitals, Vector3 point, bool headshot, float mana, bool ready)
    {
        var camera = Camera.main;
        if (!camera) return false;
        if (!_instance)
        {
            var shader = Resources.Load<Shader>(ShaderPath);
            if (!shader) { Debug.LogWarning("[ManaGainFx] Resources/ManaPaint 셰이더가 없어 마나 이펙트를 건너뜁니다."); return false; }
            _instance = new GameObject("ManaGainFx").AddComponent<ManaGainFx>();
            _instance.Build(shader);
        }
        _instance.Begin(camera, vitals, point, headshot, mana, ready);
        return true;
    }

    /// <summary>새 게임 · 불러오기 · 다시 도전</summary>
    public static void Clear()
    {
        if (!_instance) return;
        _instance._flecks.Clear();
        _instance._gains.Clear();
        _flowing.Clear();
    }

    void Build(Shader shader)
    {
        _mesh = new Mesh { name = "ManaGainFx" };
        _mesh.MarkDynamic();
        _worldMaterial = new Material(shader) { renderQueue = 3101 };   // 붓 불꽃 바로 앞
        _hudMaterial = new Material(shader) { renderQueue = 3900 };
        _hudMaterial.SetFloat("_ZTest", (float)CompareFunction.Always);
        _hudMaterial.SetFloat("_Screen", 1f);
        gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
        _renderer = gameObject.AddComponent<MeshRenderer>();
        _renderer.sharedMaterials = new[] { _worldMaterial, _hudMaterial };
        _renderer.shadowCastingMode = ShadowCastingMode.Off;
        _renderer.receiveShadows = false;
    }

    void OnDestroy()
    {
        _flowing.Clear();
        Destroy(_mesh);
        Destroy(_worldMaterial);
        Destroy(_hudMaterial);
    }

    float Range(float from, float to) => from + (float)_random.NextDouble() * (to - from);

    void Begin(Camera camera, PlayerVitals vitals, Vector3 point, bool headshot, float mana, bool ready)
    {
        _vitals = vitals;
        Vector3 right = camera.transform.right, up = camera.transform.up, back = (camera.transform.position - point).normalized;
        float distance = Vector3.Distance(camera.transform.position, point);   // 멀어도 화면에서 같은 크기로 퍼지게
        int count = headshot ? HeadFlecks : BodyFlecks;
        for (int i = 0; i < count; i++)
        {
            float around = (i + Range(0f, 1f)) / count * Mathf.PI * 2f, small = Mathf.Pow(Range(0f, 1f), 1.6f), side = Range(0f, 1f) < 0.38f ? -1f : 1f;
            bool card = i % 2 == 0;
            // 카드는 왼쪽 위에서, 막대는 오른쪽에서 (둘 다 C가 있는 쪽, 다른 막대에 가리지 않는 쪽)
            float angle = (card ? Range(60f, 215f) : Range(-16f, 34f)) * Mathf.Deg2Rad;
            _flecks.Add(new Fleck
            {
                at = point + back * 0.3f,
                speed = (right * Mathf.Cos(around) + up * (Mathf.Sin(around) * 0.85f + 0.25f) + back * Range(0.2f, 0.7f)) * (distance * Range(0.75f, 1.9f)),
                bend = new Vector2(side * Range(0.9f, 2f), Range(0.2f, 1.3f)),
                end = new Vector2(Range(-0.13f, 0.13f), Range(-0.1f, 0.6f)),
                hang = Range(0.20f, 0.46f), fly = Range(0.34f, 0.42f),
                size = (5.4f + 5.6f * small) * (headshot ? 1.12f : 1f), length = Range(3.4f, 5.6f), seed = Range(0f, 150f),
                mana = mana / count, card = card,
                from = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * Range(80f, 150f),
            });
        }
        _gains.Add(new Gain { seed = Range(0f, 150f), big = headshot, card = !ready });
    }

    // ───────────────────────── 그리기 ─────────────────────────

    void LateUpdate()
    {
        var effects = CameraEffects.Current;
        // 붓 불꽃과 같이 명중 순간 정지 때는 실제 시간으로
        float dt = Time.timeScale > 0f && effects != null && effects.HitStopping ? Mathf.Min(Time.unscaledDeltaTime, 0.05f) : Time.deltaTime;
        var camera = Camera.main;
        _vertices.Clear(); _colors.Clear(); _shape.Clear(); _world.Clear(); _hud.Clear(); _flowing.Clear();
        if (camera) See(camera);

        // 조준경 안이나 저격 연출 중에는 카메라가 C를 따라가지 않아 불티가 렌즈로 날아듦: 화면의 카드 · 막대만
        bool world = camera && _vitals && !SniperSkill.OwnView;
        for (int i = _flecks.Count - 1; i >= 0; i--)
        {
            var f = _flecks[i];
            bool flying = f.age < f.Landing;
            f.age += dt;
            if (f.age < f.hang)
            {
                f.speed = f.speed * Mathf.Exp(-9f * dt) + _up * (0.1f * Vector3.Distance(_eye, f.at) * dt);
                f.at += f.speed * dt;
            }
            if (flying && f.age >= f.Landing && _vitals) _vitals.ReceiveMana(f.mana);
            if (f.age > f.Landing + 0.12f) { _flecks.RemoveAt(i); continue; }
            _flecks[i] = f;
            if (world) DrawFleck(f);
            if (camera) DrawInflow(f);
            float flow = (f.age - f.Landing) / FlowTime + 1f;
            if (!f.card && flow > 0f && flow < 1f) _flowing.Add(flow);
        }
        for (int i = _gains.Count - 1; i >= 0; i--)
        {
            var g = _gains[i];
            g.age += dt;
            if (g.age > SplashDelay + SplashLife + 0.1f) { _gains.RemoveAt(i); continue; }
            _gains[i] = g;
            if (world) DrawWisps(g);
            if (camera) DrawSplash(g);
        }

        _renderer.enabled = _vertices.Count > 0;
        if (!_renderer.enabled) return;
        _mesh.Clear();
        _mesh.subMeshCount = 2;
        _mesh.SetVertices(_vertices);
        _mesh.SetColors(_colors);
        _mesh.SetUVs(0, _shape);
        _mesh.SetTriangles(_world, 0, false);
        _mesh.SetTriangles(_hud, 1, false);
        _mesh.bounds = new Bounds(_eye, Vector3.one * 1000f);
    }

    void See(Camera camera)
    {
        _eye = camera.transform.position;
        _ahead = camera.transform.forward;
        _right = camera.transform.right;
        _up = camera.transform.up;
        _pixel = Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad) / 360f;
        _aspect = camera.aspect;
    }

    /// <summary>그 자리에서 720p 한 픽셀의 크기 (m)</summary>
    float Pixel(Vector3 at) => Mathf.Max(0.3f, Vector3.Dot(at - _eye, _ahead)) * _pixel;

    // 튀어 떠 있을 때는 짧은 불티, 빨려 들 때는 길게 늘어난 붓줄
    void DrawFleck(in Fleck f)
    {
        if (f.age < f.hang)
        {
            float pixel = Pixel(f.at), length = Mathf.Clamp(f.speed.magnitude * 0.035f / pixel, f.size * f.length, f.size * 11f) * pixel;
            Vector3 half = f.speed.normalized * (length * 0.5f);
            int n = Line(f.at - half, f.at + half, 7);
            float flicker = 0.35f * Mathf.Sin(f.age * 38f + f.seed) * Mathf.InverseLerp(0.08f, 0.2f, f.age);
            Ribbon(n, f.size, f.seed, new Color(0.75f + flicker, 0.05f, 1f, Mathf.Clamp01(f.age / 0.02f)), _world);
            return;
        }
        float k = (f.age - f.hang) / f.fly, head = Mathf.Min(1f, Mathf.Pow(k, 2.1f)), tail = Mathf.Pow(Mathf.Clamp01(k - 0.16f), 2.1f);
        if (head - tail < 0.003f) return;
        float distance = Vector3.Distance(_eye, f.at);
        Vector3 body = _vitals.transform.position - _ahead * 0.42f + _up * f.end.y + _right * f.end.x;   // C의 등 쪽 (카메라에서 보이게)
        Vector3 leave = f.at + f.speed.normalized * (distance * 0.05f) + _up * (distance * 0.035f);
        Vector3 enter = body + (f.at - body).normalized * 0.9f + _right * f.bend.x + _up * f.bend.y;
        for (int i = 0; i <= 14; i++) _path[i] = Curve(f.at, leave, enter, body, Mathf.Lerp(tail, head, i / 14f));
        Ribbon(14, f.size * 1.35f, f.seed, new Color(1f, 0.1f, 0f, 1f), _world);
    }

    // 몸을 감아 오르며 스며듦
    void DrawWisps(in Gain g)
    {
        int count = g.big ? 5 : 3;
        Vector3 at = _vitals.transform.position;
        for (int n = 0; n < count; n++)
        {
            float k = (g.age - WispDelay - n * 0.045f) / WispLife;
            if (k <= 0f || k >= 1f) continue;
            float tail = Mathf.Max(0f, k * 1.25f - 0.42f), head = Mathf.Min(1f, k * 1.25f), turn = g.seed + n * 2.4f;
            for (int i = 0; i <= 22; i++)
            {
                float s = Mathf.Lerp(tail, head, i / 22f), angle = turn + s * 3.6f, r = 0.62f * (1f - 0.4f * s);
                _path[i] = at + new Vector3(Mathf.Cos(angle) * r, -0.75f + s * 1.8f, Mathf.Sin(angle) * r);
            }
            Ribbon(22, 9f, g.seed + n * 9.1f, new Color(0.95f, k * 0.6f, 0f, 1f - k * k), _world);
        }
    }

    // ───────────────────────── 화면: 카드와 마나 막대로 들어옴 (HUD보다 먼저 그려져 카드 · 막대 뒤로 사라짐) ─────────────────────────

    /// <summary>화면 비율(왼쪽 위 0)을 화면 가운데에서 잰 720p 픽셀로 (위가 +)</summary>
    Vector2 Spot(Vector2 share) => new Vector2((share.x - 0.5f) * 720f * _aspect, (0.5f - share.y) * 720f);

    void DrawInflow(in Fleck f)
    {
        float k = (f.age - f.Landing + (f.card ? 0f : FlowTime) + HudFlight) / HudFlight;
        if (k <= 0f || !(f.card ? CardShown : BarShown)) return;
        Vector2 to = Spot(f.card ? _cardAt : _barAt), from = to + f.from, side = new Vector2(-f.from.y, f.from.x) * (0.35f * Mathf.Sign(f.bend.x));
        float head = Mathf.Min(1f, k * k), tail = Mathf.Pow(Mathf.Clamp01((k - 0.45f) / 1.05f), 1.6f);
        if (head - tail < 0.01f) return;
        for (int i = 0; i <= 12; i++)
        {
            float s = Mathf.Lerp(tail, head, i / 12f);
            _path[i] = Vector2.Lerp(Vector2.Lerp(from, (from + to) * 0.5f + side, s), Vector2.Lerp((from + to) * 0.5f + side, to, s), s);
        }
        Ribbon(12, f.size, f.seed + 5f, new Color(0.9f, 0.1f, 0f, Mathf.Clamp01(k * 5f)), _hud);
    }

    void DrawSplash(in Gain g)
    {
        float big = g.big ? 1.2f : 0.95f;
        if (g.card && CardShown)
        {
            // 넓은 붓이 한 번 비스듬히 쓸고, 작은 붓질이 엇갈려 따라감
            Vector2 card = Spot(_cardAt);
            Splash(g, 0f, card + new Vector2(4f, 8f), 34f + g.seed % 16f - 8f, 112f * big, 46f * big, 18f, 0.4f);
            Splash(g, 0.06f, card + new Vector2(-6f, -26f), -14f + g.seed % 13f - 6f, 84f * big, 25f * big, 18f, 0.2f);
        }
        if (BarShown)
        {
            // 오른쪽에서 막대 속으로 쓸고 들어감. 위는 스태미나 막대가 가리므로 아래로 조금 내려옴
            Splash(g, -0.06f, Spot(_barAt) + new Vector2(4f, -5f), 184f + g.seed % 7f - 3f, 92f * big, 24f * big, 5f, 0.3f);
        }
    }

    void Splash(in Gain g, float delay, Vector2 centre, float lean, float half, float width, float bow, float fine)
    {
        float k = (g.age - SplashDelay - delay) / SplashLife;
        if (k <= 0f || k >= 1f) return;
        float drawn = 1f - Mathf.Pow(1f - Mathf.Min(1f, k * 3.4f), 2.4f), angle = lean * Mathf.Deg2Rad;
        Vector2 along = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)), across = new Vector2(-along.y, along.x);
        for (int i = 0; i <= 18; i++)
        {
            float s = drawn * i / 18f * 2f - 1f;
            _path[i] = centre + along * (half * s) + across * (bow * (1f - s * s));
        }
        Ribbon(18, width * Mathf.Min(1f, 0.15f + drawn * 1.3f), g.seed + width, new Color(0.5f - 0.22f * k, 0.1f + 1.2f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.25f, 1f, k)), fine, 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 1f, k))), _hud);
    }

    // ───────────────────────── 도형 ─────────────────────────

    static Vector3 Curve(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t)
    {
        float u = 1f - t;
        return a * (u * u * u) + b * (3f * u * u * t) + c * (3f * u * t * t) + d * (t * t * t);
    }

    int Line(Vector3 from, Vector3 to, int steps)
    {
        for (int i = 0; i <= steps; i++) _path[i] = Vector3.Lerp(from, to, (float)i / steps);
        return steps;
    }

    /// <summary>_path[0..steps]를 따라가는 붓줄. half는 굵기의 절반 (720p 픽셀, 거리와 상관없이 같은 굵기). 화면용(_hud) 길은 화면 가운데에서 잰 720p 픽셀</summary>
    void Ribbon(int steps, float half, float seed, Color look, List<int> triangles)
    {
        bool flat = triangles == _hud;
        float length = 0f;
        for (int i = 1; i <= steps; i++) length += Vector3.Distance(_path[i], _path[i - 1]) / (flat ? 1f : Pixel(_path[i]));
        length /= half;
        int first = _vertices.Count;
        for (int i = 0; i <= steps; i++)
        {
            Vector3 at = _path[i], along = _path[Mathf.Min(steps, i + 1)] - _path[Mathf.Max(0, i - 1)];
            Vector3 side = flat ? new Vector3(-along.y, along.x).normalized * half : Vector3.Cross(along, at - _eye).normalized * (half * Pixel(at));
            Vector3 a = at - side, b = at + side;
            if (flat) { var share = new Vector3(1f / (360f * _aspect), 1f / 360f, 0f); a.Scale(share); b.Scale(share); }
            float y = (float)i / steps;
            _vertices.Add(a); _vertices.Add(b);
            _colors.Add(look); _colors.Add(look);
            _shape.Add(new Vector4(-1f, y, seed, length)); _shape.Add(new Vector4(1f, y, seed, length));
            if (i == steps) break;
            int k = first + i * 2;
            triangles.Add(k); triangles.Add(k + 1); triangles.Add(k + 3);
            triangles.Add(k); triangles.Add(k + 3); triangles.Add(k + 2);
        }
    }
}
