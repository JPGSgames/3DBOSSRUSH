using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 총알이 맞은 자리의 "붓 불꽃" (시안 A, 2026-12-22 사용자 선택). 저격 명중과 같은 마른 붓질의 불꽃이 터지고,
/// 물감 불티가 튀고, 맞은 곳 둘레만 잠깐 밝아졌다가 그을립니다. 테두리를 두른 도형과 보스 온몸의 붉은 물듦을 대신합니다.
/// 살아 있는 이펙트를 모두 메시 하나에 매 프레임 다시 그립니다 (그리기는 Resources/BrushHit.shader, 늘 카메라를 봄).
/// 게임 시간으로 움직이되 명중 순간 정지 때는 실제 시간으로 흘러, 불꽃이 화면에 붙들려 있지 않습니다. 수치는 모두 임시 값입니다.
/// </summary>
[DefaultExecutionOrder(1000)] // 보스와 카메라의 자리가 다 정해진 뒤
public class BrushHitFx : MonoBehaviour
{
    const float HitSize = 0.85f;          // 보스를 맞힌 불꽃의 반지름 (m, 14 m 앞 기준)
    const float HeadSize = 1.35f;         // 헤드샷 배율
    const float StoneSize = 0.75f;        // 바닥 · 벽 배율
    const float ReferenceDistance = 14f;  // 이 거리에서 위 크기 그대로. 가까우면 작게, 멀면 크게 그려 화면을 덮거나 안 보이지 않게
    const float Life = 0.8f, BurstLife = 0.5f;   // 그을음까지 다 사라지는 때, 불꽃이 다 사라지는 때 (초)
    const float BurstExtent = 2.2f, LightExtent = 2.6f;   // 그리는 네모의 반 너비 (불꽃 반지름의 배수)

    // 색 묶음 (어두운 끝 → 본색 → 밝은 색 → 가운데). 순서: 튕김 · 피해 · 돌 · 불 · 얼음 · 물 · 바람 · 땅 · 금빛
    const int Graze = 0, Wound = 1, Stone = 2, FirstElement = 3, Gold = 8;
    static readonly string[] Palettes =
    {
        "4b2233 b06a62 efc08c fff2d8", "4a0719 bf1f33 ff8b3d fff0cf", "5b4640 a98863 e2c792 fff3d8",
        "6a1606 e2500f ffae3c fff3c8", "23506e 5fb9d8 b9f1ff f6ffff", "142a6b 2f6fe0 8cc4ff eef8ff",
        "1f5a48 55c793 b8ffd2 f5fff4", "46301e 9a6b38 dcb173 fff1d2",
        "c48a2c d99a2b ffdf85 fffbe6",   // 금빛은 끝까지 금빛으로 사라짐: 어두운 끝이 눈알 위에서 갈라진 금처럼 보였음
    };

    class Fx
    {
        public float age = -1f;           // 처음 그리는 프레임에 0
        public float size, light, burn;
        public int seed, palette, dabs;
        public Vector3 at, local, away;   // away: 튀는 방향
        public Transform on;              // 맞은 것이 움직이면 따라감
        public bool all;                  // 사방으로 튐 (보스 피해). 아니면 away 쪽 부채꼴
        public Element? element;
    }

    static BrushHitFx _instance;
    static int _seed;

    readonly List<Fx> _live = new List<Fx>();
    readonly List<Vector3> _vertices = new List<Vector3>();
    readonly List<Color> _colors = new List<Color>();
    readonly List<Vector4> _a = new List<Vector4>(), _b = new List<Vector4>();
    readonly List<int> _paint = new List<int>(), _spill = new List<int>();
    readonly Vector4[] _palette = new Vector4[Palettes.Length * 4];   // 셰이더의 _BhPalette와 같은 크기
    Mesh _mesh;
    Material _paintMaterial, _lightMaterial;
    MeshRenderer _renderer;

    // 지금 그리는 이펙트의 종이: 가운데와 화면의 오른쪽 · 위 (길이 = 불꽃 반지름)
    Vector3 _center, _right, _up;

    // ───────────────────────── 부르는 곳 ─────────────────────────

    /// <param name="on">맞은 것. 움직이면 이펙트가 따라감</param>
    public static void Hit(Vector3 point, Vector3 normal, bool onBoss, bool headshot, Element? element, Transform on = null) =>
        Add(new Fx
        {
            at = point, away = normal, on = on, element = element, all = onBoss,
            size = HitSize * (!onBoss ? StoneSize : headshot ? HeadSize : 1f),
            palette = element.HasValue ? FirstElement + (int)element.Value : onBoss ? Wound : Stone,
            dabs = onBoss ? 17 : 10, light = onBoss ? 1.35f : 1f, burn = onBoss ? 0.6f : 0.18f,
        });

    /// <summary>체력 피해가 안 들어간 명중: 총알이 살갗에서 튕겨 나감 (빛바랜 색, 튕기는 쪽으로만)</summary>
    public static void Deflect(Vector3 point, Vector3 normal, Vector3 direction, Element? element, Transform on = null) =>
        Add(new Fx
        {
            at = point, away = Vector3.Reflect(direction, normal), on = on, element = element, size = HitSize,
            palette = element.HasValue ? FirstElement + (int)element.Value : Graze, dabs = 10, light = 1f, burn = 0.6f,
        });

    /// <summary>눈에 카드가 박히거나 터지는 큰 명중 (EyeCardThrow): 사방으로 튀는 금빛. 붉은 묶음은 피처럼, 그을음은 금이 간 것처럼 보여 쓰지 않음 (2026-12-22 사용자)</summary>
    public static void Burst(Vector3 point, Vector3 away, float size, Transform on) =>
        Add(new Fx { at = point, away = away, on = on, all = true, size = size, palette = Gold, dabs = 34, light = 1.6f, burn = 0f });

    /// <summary>로딩 화면 동안 미리 만들어 둠. 싸우다 처음 쓸 때 만들면 화면이 멈칫함</summary>
    public static void Warm() => Ready();

    static bool Ready()
    {
        if (_instance) return true;
        var shader = Resources.Load<Shader>("BrushHit");
        if (!shader) { Debug.LogWarning("[BrushHitFx] Resources/BrushHit 셰이더가 없어 명중 이펙트를 건너뜁니다."); return false; }
        _instance = new GameObject("BrushHitFx").AddComponent<BrushHitFx>();
        _instance.Build(shader);
        return true;
    }

    static void Add(Fx fx)
    {
        if (!Ready()) return;
        if (fx.on) fx.local = fx.on.InverseTransformPoint(fx.at);
        fx.seed = ++_seed;
        _instance._live.Add(fx);
    }

    void Build(Shader shader)
    {
        for (int i = 0; i < Palettes.Length; i++)
        {
            string[] four = Palettes[i].Split(' ');
            for (int k = 0; k < 4; k++)
            {
                ColorUtility.TryParseHtmlString("#" + four[k], out Color c);
                _palette[i * 4 + k] = c.linear;
            }
        }
        _mesh = new Mesh { name = "BrushHitFx", subMeshCount = 2 };
        _mesh.MarkDynamic();
        _lightMaterial = Make(shader, 3099, BlendMode.DstColor, BlendMode.SrcColor, CompareFunction.Always);
        _lightMaterial.SetFloat("_Light", 1f);
        _paintMaterial = Make(shader, 3100, BlendMode.One, BlendMode.OneMinusSrcAlpha, CompareFunction.LessEqual); // 먼지보다 앞에
        _paintMaterial.SetFloat("_SrcA", (float)BlendMode.One);   // 덮은 정도를 알파에 남김 (처치 실루엣이 먹으로 칠할 때 씀)
        _paintMaterial.SetFloat("_DstA", (float)BlendMode.OneMinusSrcAlpha);
        gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
        _renderer = gameObject.AddComponent<MeshRenderer>();
        _renderer.sharedMaterials = new[] { _lightMaterial, _paintMaterial };
        _renderer.shadowCastingMode = ShadowCastingMode.Off;
        _renderer.receiveShadows = false;
        KillSilhouetteScreen.Keep(_renderer);
    }

    Material Make(Shader shader, int queue, BlendMode src, BlendMode dst, CompareFunction depth)
    {
        var m = new Material(shader) { renderQueue = queue };
        m.SetFloat("_Src", (float)src);
        m.SetFloat("_Dst", (float)dst);
        m.SetFloat("_ZTest", (float)depth);
        m.SetVectorArray("_BhPalette", _palette);
        return m;
    }

    void OnDestroy()
    {
        Destroy(_mesh);
        Destroy(_paintMaterial);
        Destroy(_lightMaterial);
    }

    // ───────────────────────── 그리기 ─────────────────────────

    void LateUpdate()
    {
        var effects = CameraEffects.Current;
        float dt = Time.timeScale > 0f && effects != null && effects.HitStopping ? Mathf.Min(Time.unscaledDeltaTime, 0.05f) : Time.deltaTime;
        for (int i = _live.Count - 1; i >= 0; i--)
        {
            var fx = _live[i];
            fx.age = fx.age < 0f ? 0f : fx.age + dt;
            if (fx.age >= Life) _live.RemoveAt(i);
            else if (fx.on) fx.at = fx.on.TransformPoint(fx.local);
        }
        var cam = Camera.main;
        _renderer.enabled = cam && _live.Count > 0;
        if (!_renderer.enabled) return;

        _vertices.Clear(); _colors.Clear(); _a.Clear(); _b.Clear(); _paint.Clear(); _spill.Clear();
        foreach (var fx in _live) Draw(fx, cam.transform);
        _mesh.Clear();
        _mesh.subMeshCount = 2;
        _mesh.SetVertices(_vertices);
        _mesh.SetColors(_colors);
        _mesh.SetUVs(0, _a);
        _mesh.SetUVs(1, _b);
        _mesh.SetTriangles(_spill, 0);
        _mesh.SetTriangles(_paint, 1);
    }

    void Draw(Fx fx, Transform cam)
    {
        float distance = Vector3.Distance(cam.position, fx.at);
        float size = fx.size * Mathf.Clamp(Mathf.Pow(distance / ReferenceDistance, 0.7f), 0.3f, 2f);
        // 굽은 몸이나 바닥에 반쯤 묻히지 않게 카메라 쪽으로 당겨 그림 (당긴 만큼 줄여 화면에서의 크기는 그대로)
        float pull = Mathf.Min(size * 1.6f, distance * 0.4f), scale = size * (distance - pull) / Mathf.Max(0.01f, distance);
        _center = fx.at + (cam.position - fx.at).normalized * pull;
        _right = cam.right * scale;
        _up = cam.up * scale;

        // 튀는 방향이 화면에서 거의 안 보이면(카메라 쪽으로 튐) 위로 비스듬히
        var away = new Vector2(Vector3.Dot(fx.away, cam.right), Vector3.Dot(fx.away, cam.up));
        bool seen = away.magnitude > 0.3f * fx.away.magnitude && away.sqrMagnitude > 1e-6f;
        float axis = seen ? Mathf.Atan2(away.y, away.x) + (Hash(fx.seed, 0) - 0.5f) * 0.4f
            : Mathf.PI * 0.5f + (Hash(fx.seed, 0) < 0.5f ? -1f : 1f) * (0.45f + 0.5f * Hash(fx.seed, 1));
        float seed = fx.seed % 97;

        // 빛과 그을음
        int first = _vertices.Count;
        Quad(LightExtent, new Color(fx.light, 0f, 0f, 0f), new Vector4(fx.age, seed, fx.burn, fx.palette), _spill);
        for (int i = first; i < _vertices.Count; i++) _a[i] = new Vector4(fx.at.x, fx.at.y, fx.at.z, size);

        if (fx.age < BurstLife)
        {
            first = _vertices.Count;
            Quad(BurstExtent, Color.clear, new Vector4(Mathf.Cos(axis), Mathf.Sin(axis), fx.all ? 0.35f : 0.95f, fx.palette), _paint);
            for (int i = first; i < _vertices.Count; i++) _a[i] = new Vector4(_a[i].x, _a[i].y, fx.age, seed);
        }
        Dabs(fx, axis);
    }

    /// <summary>물감 불티: 짧고 굵은 붓자국이 튀어 나가며 식음</summary>
    void Dabs(Fx fx, float axis)
    {
        Flight look = FlightOf(fx.element);
        float fan = fx.all ? Mathf.PI * 2f : fx.palette == Graze ? 1.7f : 2.5f;
        int count = Mathf.RoundToInt(fx.dabs * look.count);
        for (int i = 0; i < count; i++)
        {
            float k = fx.age / ((0.2f + 0.3f * Hash(fx.seed, i * 5 + 1)) * look.life);
            if (k >= 1f) continue;
            float angle = axis + ((i + Hash(fx.seed, i * 5 + 2)) / count - 0.5f) * fan;
            float speed = 5f + 11f * Mathf.Pow(Hash(fx.seed, i * 5 + 3), 1.5f);
            Vector2 head = At(fx.age), tail = At(fx.age - 0.028f - 0.01f * Hash(fx.seed, i));
            float width = (0.022f + 0.034f * Hash(fx.seed, i * 5 + 4)) * look.width * Mathf.Pow(1f - k, 0.6f);
            Dab(tail, head, width, i * 3.1f + fx.seed % 31, Ramp(fx.palette, Mathf.Clamp01(1.02f - k - (i % 3) * 0.16f)));

            Vector2 At(float t)
            {
                t = Mathf.Max(0f, t);
                float gone = 1f - Mathf.Exp(-t * 9f), turn = angle + look.swirl * gone, far = 0.18f + speed * gone / 9f;
                return new Vector2(Mathf.Cos(turn) * far, Mathf.Sin(turn) * far - 3f * look.gravity * t * t);
            }
        }
    }

    // ───────────────────────── 속성별 불티 ─────────────────────────

    struct Flight { public float count, width, life, gravity, swirl; }

    static Flight FlightOf(Element? element)
    {
        var f = new Flight { count = 1f, width = 1f, life = 1f, gravity = 1f };
        switch (element)
        {
            case Element.Fire: f.gravity = -1f; f.width = 1.2f; f.life = 1.25f; break;            // 불티가 위로
            case Element.Ice: f.count = 0.8f; f.width = 0.8f; f.life = 1.3f; break;               // 가늘고 오래감
            case Element.Water: f.count = 1.5f; f.gravity = 2f; break;                            // 물방울이 많이, 아래로
            case Element.Wind: f.width = 0.75f; f.swirl = 1.1f; f.gravity = 0f; break;            // 휘돌아 나감
            case Element.Earth: f.count = 0.8f; f.width = 1.6f; f.gravity = 2.2f; break;          // 굵은 흙덩이
        }
        return f;
    }

    // ───────────────────────── 도형 ─────────────────────────

    Color Ramp(int palette, float v)
    {
        int first = palette * 4;
        Vector4 c = v < 0.34f ? Vector4.Lerp(_palette[first], _palette[first + 1], v / 0.34f)
            : v < 0.68f ? Vector4.Lerp(_palette[first + 1], _palette[first + 2], (v - 0.34f) / 0.34f)
            : Vector4.Lerp(_palette[first + 2], _palette[first + 3], (v - 0.68f) / 0.32f);
        c.w = 1f;
        return c;
    }

    static float Hash(int seed, int i)
    {
        uint h = (uint)(seed * 73856093) ^ (uint)(i * 19349663);
        h = (h ^ (h >> 16)) * 0x45d9f3b;
        h = (h ^ (h >> 16)) * 0x45d9f3b;
        return ((h ^ (h >> 16)) & 0xffffff) / 16777216f;
    }

    void Quad(float extent, Color color, Vector4 b, List<int> triangles)
    {
        int first = _vertices.Count;
        for (int i = 0; i < 4; i++)
        {
            var p = new Vector2(i == 0 || i == 3 ? -extent : extent, i < 2 ? -extent : extent);
            Push(p, p, color, b);
        }
        Face(first, triangles);
    }

    void Dab(Vector2 tail, Vector2 head, float width, float seed, Color color)
    {
        Vector2 along = head - tail, side = new Vector2(-along.y, along.x).normalized * width;
        int first = _vertices.Count;
        var flat = new Vector4(0f, 0f, 0f, -1f);
        Push(tail - side, new Vector4(-1f, 0f, seed), color, flat);
        Push(tail + side, new Vector4(1f, 0f, seed), color, flat);
        Push(head + side, new Vector4(1f, 1f, seed), color, flat);
        Push(head - side, new Vector4(-1f, 1f, seed), color, flat);
        Face(first, _paint);
    }

    void Push(Vector2 p, Vector4 a, Color color, Vector4 b)
    {
        _vertices.Add(_center + _right * p.x + _up * p.y);
        _colors.Add(color);
        _a.Add(a);
        _b.Add(b);
    }

    static void Face(int first, List<int> triangles)
    {
        triangles.Add(first); triangles.Add(first + 1); triangles.Add(first + 2);
        triangles.Add(first); triangles.Add(first + 2); triangles.Add(first + 3);
    }
}
