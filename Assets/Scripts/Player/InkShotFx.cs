using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 총 이펙트 "잉크 컷" (시안 A, 2026-12-22 사용자 선택): 총구 섬광 · 탄 궤적. 명중은 BrushHitFx가 그림.
/// 가는 검은 테두리를 두른 납작한 흰색 · 진홍 도형이 두세 프레임 번쩍이고, 가는 조각 몇 개로 갈라져 빠르게 사라집니다.
/// 살아 있는 이펙트를 모두 메시 하나에 매 프레임 다시 그립니다 (파티클 · 텍스처 없음, 늘 카메라를 봄).
/// 게임 시간으로 움직입니다. 수치는 모두 임시 값입니다.
/// </summary>
[DefaultExecutionOrder(1000)] // 총과 카메라의 자리가 다 정해진 뒤
public class InkShotFx : MonoBehaviour
{
    const float MuzzleHold = 0.034f, MuzzleSplit = 0.1f, MuzzleEnd = 0.34f;

    static readonly Color Ink = new Color32(0x1b, 0x10, 0x16, 255), White = new Color32(0xff, 0xf8, 0xec, 255),
        Crimson = new Color32(0xd8, 0x1d, 0x45, 255);

    enum Kind { Muzzle, Tracer }

    struct Fx
    {
        public Kind kind;
        public float start, life, width;
        public int seed;
        public Vector3 at, to;            // Tracer: 총구 → 맞은 곳
        public Vector3 normal;            // Muzzle: 쏜 방향
        public Transform follow;          // Muzzle: 섬광은 총구를 따라감 (연기는 at에 남음)
        public Color main;
    }

    static InkShotFx _instance;
    static int _seed;

    readonly List<Fx> _live = new List<Fx>();
    readonly List<Vector3> _vertices = new List<Vector3>();
    readonly List<Color> _colors = new List<Color>();
    readonly List<int> _triangles = new List<int>();
    readonly List<Vector2> _shape = new List<Vector2>();
    Mesh _mesh;
    Material _material;
    MeshRenderer _renderer;

    // 지금 그리는 이펙트의 종이: 가운데와 화면의 오른쪽 · 위
    Vector3 _center, _right, _up;

    // ───────────────────────── 부르는 곳 ─────────────────────────

    public static void Muzzle(Transform muzzle, Vector3 origin, Vector3 direction, Color? color) =>
        Add(new Fx { kind = Kind.Muzzle, life = MuzzleEnd, at = origin, normal = direction, follow = muzzle, main = color ?? Crimson });

    /// <param name="width">굵기 배율 (물 속성 관통탄은 굵게)</param>
    public static void Tracer(Vector3 from, Vector3 to, Color? color, float width = 1f) =>
        Add(new Fx { kind = Kind.Tracer, life = 0.075f, at = from, to = to, main = color ?? Ink, width = width });

    /// <summary>로딩 화면 동안 미리 만들어 둠. 싸우다 처음 쓸 때 만들면 화면이 멈칫함</summary>
    public static void Warm()
    {
        if (!_instance) _instance = new GameObject("InkShotFx").AddComponent<InkShotFx>();
    }

    static void Add(Fx fx)
    {
        Warm();
        fx.start = Time.time;
        fx.seed = ++_seed;
        _instance._live.Add(fx);
    }

    // ───────────────────────── 그리기 ─────────────────────────

    void Awake()
    {
        _mesh = new Mesh { name = "InkShotFx" };
        _mesh.MarkDynamic();
        _material = new Material(Shader.Find("Sprites/Default")) { renderQueue = 3100 }; // 먼지보다 앞에
        gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
        _renderer = gameObject.AddComponent<MeshRenderer>();
        _renderer.sharedMaterial = _material;
        _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        _renderer.receiveShadows = false;
        KillSilhouetteScreen.Keep(_renderer);
    }

    void OnDestroy()
    {
        Destroy(_mesh);
        Destroy(_material);
    }

    void LateUpdate()
    {
        var cam = Camera.main;
        Redraw(cam ? cam.transform : null, Time.time);
    }

    void Redraw(Transform cam, float now)
    {
        _vertices.Clear();
        _colors.Clear();
        _triangles.Clear();
        for (int i = _live.Count - 1; i >= 0; i--)
            if (now - _live[i].start >= _live[i].life) _live.RemoveAt(i);
        _renderer.enabled = cam && _live.Count > 0;
        if (!_renderer.enabled) return;

        foreach (var fx in _live)
        {
            float t = now - fx.start;
            if (fx.kind == Kind.Tracer) DrawTracer(fx, t, cam);
            else DrawMuzzle(fx, t, cam);
        }
        _mesh.Clear();
        _mesh.SetVertices(_vertices);
        _mesh.SetColors(_colors);
        _mesh.SetTriangles(_triangles, 0);
    }

    void DrawMuzzle(in Fx fx, float t, Transform cam)
    {
        Vector3 at = fx.follow ? fx.follow.position : fx.at;
        float unit = Mathf.Clamp(0.1f * Vector3.Distance(cam.position, at), 0.28f, 0.55f); // 섬광 길이 (m)
        Paper(at, cam, 0.03f, 1f);
        Vector2 along = OnPaper(fx.normal);
        // 뒤에서 보면 총구가 화면 안쪽을 향해 섬광이 점으로 줄어듦: 짧아진 만큼 별 모양으로 채움
        float side = Mathf.Clamp01(along.magnitude);
        float angle = side > 0.02f ? Mathf.Atan2(along.y, along.x) : Mathf.PI * 0.5f;
        float reach = unit * Mathf.Lerp(0.5f, 1f, side);

        if (t < MuzzleHold)
        {
            float front = unit * 0.25f * (1f - side);
            for (int pass = 0; pass < 3; pass++)
            {
                Color color = pass == 0 ? Ink : pass == 1 ? fx.main : White;
                float line = pass == 0 ? unit * 0.016f : 0f, inner = pass == 2 ? 0.8f : 1f, thin = pass == 2 ? 0.62f : 1f;
                if (front > unit * 0.05f) Star(Vector2.zero, 7, front * (pass == 2 ? 0.6f : 1f), front * (pass == 2 ? 0.25f : 0.42f), fx.seed, angle, 1f, line, color);
                Wedge(Vector2.zero, angle, 0f, reach * inner, unit * 0.3f * thin, 0.25f, line, color);
                for (int s = -1; s <= 1; s += 2)
                {
                    Wedge(Vector2.zero, angle + s * 0.62f, 0f, reach * 0.48f * inner, unit * 0.16f * thin, 0.25f, line, color);
                    if (pass < 2) Wedge(Vector2.zero, angle + s * 1.5f, 0f, reach * 0.28f, unit * 0.1f, 0.25f, line, color);
                }
            }
        }
        else if (t < MuzzleSplit)
        {
            // 세 조각으로 갈라져 앞으로 빠져나감
            float k = (t - MuzzleHold) / (MuzzleSplit - MuzzleHold);
            for (int s = -1; s <= 1; s++)
            {
                float length = reach * (s == 0 ? 1.08f : 0.6f);
                Outlined(Vector2.zero, angle + s * 0.55f, Mathf.Lerp(reach * 0.16f, length * 0.88f, EaseOut(k)), length * (1f + 0.08f * k),
                    unit * (s == 0 ? 0.15f : 0.07f) * (1f - k), 0.5f, unit * 0.012f, fx.main);
            }
        }
        if (t <= MuzzleHold) return;

        // 연기: 납작한 흰 조각 두 개가 떠오르며 가늘어짐
        Paper(fx.at + fx.normal * (unit * 0.2f), cam, 0.03f, 1f);
        float smoke = (t - MuzzleHold) / (MuzzleEnd - MuzzleHold), thick = unit * 0.075f * (1f - smoke);
        for (int i = 0; i < 2; i++)
        {
            float length = unit * (i == 0 ? 0.36f : 0.24f);
            var c = along * (unit * 0.25f * EaseOut(smoke)) + new Vector2(i * unit * 0.07f, unit * (0.22f * smoke + 0.07f * i));
            Outlined(c, (along.x < 0f ? Mathf.PI : 0f) + (along.x < 0f ? -0.25f : 0.25f), -length * 0.45f, length * 0.55f, thick, 0.45f, unit * 0.007f, White);
        }
    }

    void DrawTracer(in Fx fx, float t, Transform cam)
    {
        // 꼬리가 총구에서 맞은 곳까지 빠르게 따라붙으며 사라짐
        float k = t / fx.life;
        Vector3 tail = Vector3.Lerp(fx.at, fx.to, k * k), head = fx.to;
        float fade = fx.width * (1f - 0.8f * k);
        Ribbon(tail, head, cam, 0.0065f * fade, 0.0034f * fade, fx.main);
        Ribbon(tail, head, cam, 0.0036f * fade, 0.0014f * fade, White);
    }

    // ───────────────────────── 도형 ─────────────────────────

    void Paper(Vector3 at, Transform cam, float pull, float scale)
    {
        _center = at + (cam.position - at).normalized * pull;
        _right = cam.right * scale;
        _up = cam.up * scale;
    }

    Vector2 OnPaper(Vector3 world) => new Vector2(Vector3.Dot(world, _right.normalized), Vector3.Dot(world, _up.normalized));

    static Vector2 Direction(float angle) => new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));

    static float EaseOut(float k) => 1f - Mathf.Pow(1f - Mathf.Clamp01(k), 3f);

    static float Hash(int seed, int i)
    {
        uint h = (uint)(seed * 73856093) ^ (uint)(i * 19349663);
        h = (h ^ (h >> 16)) * 0x45d9f3b;
        h = (h ^ (h >> 16)) * 0x45d9f3b;
        return ((h ^ (h >> 16)) & 0xffffff) / 16777216f;
    }

    void Outlined(Vector2 c, float angle, float near, float far, float width, float back, float line, Color color)
    {
        if (width <= 0f) return;
        line *= Mathf.Clamp01(width / (line * 2f)); // 가늘어진 조각이 테두리만 남지 않게
        Wedge(c, angle, near, far, width, back, line, Ink);
        Wedge(c, angle, near, far, width, back, 0f, color);
    }

    /// <summary>한쪽이 뭉툭한 마름모 조각. back = 가장 굵은 곳의 자리 (0~1)</summary>
    void Wedge(Vector2 c, float angle, float near, float far, float width, float back, float line, Color color)
    {
        Vector2 d = Direction(angle), n = new Vector2(-d.y, d.x) * (width * 0.5f), middle = c + d * Mathf.Lerp(near, far, back);
        _shape.Clear();
        _shape.Add(c + d * near);
        _shape.Add(middle - n);
        _shape.Add(c + d * far);
        _shape.Add(middle + n);
        Fill(middle, line, color);
    }

    /// <summary>끝 길이가 제각각인 별. squash = 위아래로 눌린 정도, turn = 돌린 각도</summary>
    void Star(Vector2 c, int points, float outer, float inner, int seed, float turn, float squash, float line, Color color, float spread = 0.45f)
    {
        Vector2 x = Direction(turn), y = new Vector2(-x.y, x.x);
        _shape.Clear();
        for (int i = 0; i < points; i++)
        {
            float a = Mathf.PI * 2f * (i + (Hash(seed, i + 201) - 0.5f) * 0.45f) / points;
            Add(a, outer * (1f - spread * Hash(seed, i + 231)));
            Add(Mathf.PI * 2f * (i + 0.5f) / points, inner * (1f - 0.25f * Hash(seed, i + 261)));
        }
        Fill(c, line, color);

        void Add(float a, float r) => _shape.Add(c + x * (Mathf.Cos(a) * r) + y * (Mathf.Sin(a) * r * squash));
    }

    /// <summary>_shape(반시계 방향)를 가운데에서 부채꼴로 채움. line만큼 바깥으로 넓힘 (테두리)</summary>
    void Fill(Vector2 middle, float line, Color color)
    {
        color = color.linear; // 꼭짓점 색은 변환 없이 그대로 쓰임
        int first = _vertices.Count, n = _shape.Count;
        Push(middle, color);
        for (int i = 0; i < n; i++)
        {
            Vector2 p = _shape[i];
            if (line > 0f)
            {
                Vector2 a = (p - _shape[(i + n - 1) % n]).normalized, b = (_shape[(i + 1) % n] - p).normalized;
                Vector2 na = new Vector2(a.y, -a.x), nb = new Vector2(b.y, -b.x), m = na + nb;
                // 뾰족한 끝은 테두리도 뾰족하게, 너무 길어지지는 않게
                float cos = m.sqrMagnitude * 0.5f;
                p += m.sqrMagnitude < 1e-4f ? a * (line * 2.5f) : Vector2.ClampMagnitude(m / cos, 2.5f) * line;
            }
            Push(p, color);
            _triangles.Add(first);
            _triangles.Add(first + 1 + i);
            _triangles.Add(first + 1 + (i + 1) % n);
        }
    }

    void Push(Vector2 p, Color color)
    {
        _vertices.Add(_center + _right * p.x + _up * p.y);
        _colors.Add(color);
    }

    /// <summary>카메라를 보는 띠. 굵기는 거리에 곱하는 값이라 화면에서 일정함</summary>
    void Ribbon(Vector3 a, Vector3 b, Transform cam, float widthA, float widthB, Color color)
    {
        Vector3 toA = a - cam.position, toB = b - cam.position, side = Vector3.Cross(b - a, toA).normalized;
        Vector3 wa = side * (toA.magnitude * widthA * 0.5f), wb = side * (toB.magnitude * widthB * 0.5f);
        int first = _vertices.Count;
        _vertices.Add(a - wa);
        _vertices.Add(a + wa);
        _vertices.Add(b + wb);
        _vertices.Add(b - wb);
        color = color.linear;
        for (int i = 0; i < 4; i++) _colors.Add(color);
        _triangles.Add(first); _triangles.Add(first + 1); _triangles.Add(first + 2);
        _triangles.Add(first); _triangles.Add(first + 2); _triangles.Add(first + 3);
    }
}
