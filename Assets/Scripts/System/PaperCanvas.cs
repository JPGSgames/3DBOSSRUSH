using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 종이를 오려 붙인 듯한 2D 그림을 그리는 판. 단색 도형 · 글자 · 구멍만 쓰고, 계단 현상을 없앤 텍스처 한 장에 모아 화면에 얹습니다.
/// 좌표는 1280×720 기준(왼쪽 위가 0, 0)이고 화면 가운데에 맞춰 커집니다. 화면비가 달라 남는 자리에도 그대로 그릴 수 있습니다.
/// Begin → 그리기 → End 순서로 한 프레임에 한 번 부르고, OnGUI에서 Present로 얹습니다.
/// 도형 · 이펙트 모음은 PaperCanvas.Shapes.cs에 있습니다.
/// </summary>
public sealed partial class PaperCanvas
{
    public const float W = 1280f, H = 720f;
    const float Tau = Mathf.PI * 2f;

    enum Pass { Ink, Cut, Type, Present, Image }

    /// <summary>x' = a·x + c·y + e, y' = b·x + d·y + f</summary>
    struct Affine { public float a, b, c, d, e, f; }

    struct Batch { public Pass pass; public Material material; public int start; }

    /// <summary>도형의 투명도. 쓰고 나면 1로 되돌릴 것</summary>
    public float Alpha = 1f;

    /// <summary>기준 좌표 1이 화면에서 몇 픽셀인지</summary>
    public float Unit { get; private set; } = 1f;

    /// <summary>화면에 보이는 폭 · 높이 (기준 좌표). 16:9면 1280 × 720</summary>
    public Vector2 View { get; private set; } = new Vector2(W, H);

    readonly List<Vector3> _vertices = new List<Vector3>(16384);
    readonly List<Color32> _colors = new List<Color32>(16384);
    readonly List<Vector2> _uvs = new List<Vector2>(16384);
    readonly List<int> _indices = new List<int>(32768);
    readonly List<Batch> _batches = new List<Batch>(64);
    readonly Stack<Affine> _stack = new Stack<Affine>();
    Affine _m;

    Mesh _mesh;
    CommandBuffer _commands;
    RenderTexture _target;
    Material _ink, _black, _bold;
    bool _fontMoved;    // 그리는 도중 글꼴 텍스처가 다시 만들어짐 → 글자 자리가 틀어졌으니 한 번 더 그려야 함
    int _width, _height;

    public bool Ready => _ink != null;

    public PaperCanvas()
    {
        var shader = Resources.Load<Shader>("PaperInk");
        if (shader == null || !shader.isSupported)
        {
            Debug.LogWarning("PaperCanvas: Resources/PaperInk 셰이더를 쓸 수 없습니다");
            return;
        }
        _ink = Make(shader);
        _black = Make(shader);
        _bold = Make(shader);
        _mesh = new Mesh { hideFlags = HideFlags.HideAndDontSave, indexFormat = IndexFormat.UInt32 };
        _mesh.MarkDynamic();
        _commands = new CommandBuffer { name = "PaperCanvas" };
        Font.textureRebuilt += OnFontRebuilt;
    }

    static Material Make(Shader shader) =>
        new Material(shader) { hideFlags = HideFlags.HideAndDontSave };

    public void Dispose()
    {
        Font.textureRebuilt -= OnFontRebuilt;
        foreach (var material in new[] { _ink, _black, _bold })
            if (material) Object.Destroy(material);
        DisposeImages();
        if (_mesh) Object.Destroy(_mesh);
        if (_target) { _target.Release(); Object.Destroy(_target); }
        _commands?.Dispose();
        _ink = null;
    }

    /// <summary>화면만 한 그림(계단 현상 제거용으로 네 배)을 내려놓음. 다시 그리면 새로 만듦</summary>
    public void Release()
    {
        if (!_target) return;
        _target.Release();
        Object.Destroy(_target);
        _target = null;
    }

    void OnFontRebuilt(Font font) => _fontMoved = true;

    // ───────────────────────── 한 프레임 ─────────────────────────

    public void Begin(int width, int height)
    {
        _width = Mathf.Max(1, width);
        _height = Mathf.Max(1, height);
        Unit = Mathf.Min(_width / W, _height / H);
        View = new Vector2(_width / Unit, _height / Unit);
        _m = new Affine { a = Unit, d = Unit, e = (_width - W * Unit) * 0.5f, f = (_height - H * Unit) * 0.5f };
        _stack.Clear();
        _vertices.Clear();
        _colors.Clear();
        _uvs.Clear();
        _indices.Clear();
        _batches.Clear();
        _fontMoved = false;
        Alpha = 1f;
    }

    /// <summary>모은 도형을 텍스처에 그림. false면 글꼴 텍스처가 바뀐 것이니 같은 그림을 한 번 더 그려야 함</summary>
    public bool End()
    {
        if (!Ready) return true;
        if (_fontMoved) return false;
        if (_target == null || _target.width != _width || _target.height != _height)
        {
            if (_target) { _target.Release(); Object.Destroy(_target); }
            _target = new RenderTexture(_width, _height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear)
            {
                name = "PaperCanvas", antiAliasing = 4, hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Bilinear,
            };
        }

        _mesh.Clear();
        _mesh.SetVertices(_vertices);
        _mesh.SetColors(_colors);
        _mesh.SetUVs(0, _uvs);
        _mesh.subMeshCount = _batches.Count;
        _commands.Clear();
        _commands.SetRenderTarget(_target);
        _commands.ClearRenderTarget(false, true, Color.clear);
        _commands.SetViewProjectionMatrices(Matrix4x4.identity, Matrix4x4.Ortho(0f, _width, _height, 0f, -1f, 1f));
        for (int i = 0; i < _batches.Count; i++)
        {
            int end = i + 1 < _batches.Count ? _batches[i + 1].start : _indices.Count;
            _mesh.SetTriangles(_indices, _batches[i].start, end - _batches[i].start, i, false);
            _commands.DrawMesh(_mesh, Matrix4x4.identity, _batches[i].material, i, (int)_batches[i].pass);
        }
        Graphics.ExecuteCommandBuffer(_commands);
        return true;
    }

    /// <summary>OnGUI의 Repaint에서 완성된 그림을 화면 전체에 얹음</summary>
    public void Present()
    {
        if (_target && Event.current.type == EventType.Repaint)
            Graphics.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), _target, _ink, (int)Pass.Present);
    }

    /// <summary>BakeSuit 그림 한 변이 무늬 크기의 몇 배인지 (둘레 여백)</summary>
    public const float SuitMargin = 1.2f;

    /// <summary>카드 무늬 하나를 흰 그림으로 구움 (다른 UI가 GUI.color로 색을 입혀 씀)</summary>
    public static Texture2D BakeSuit(Suit suit) => Bake((g, size) => g.DrawSuit(suit, W * 0.5f, H * 0.5f, size, White));

    /// <summary>속성 무늬 하나를 흰 그림으로 구움 (속성 탄환 카드)</summary>
    public static Texture2D BakeElement(Element element) => Bake((g, size) => g.DrawElement(element, W * 0.5f, H * 0.5f, size, White));

    static Texture2D Bake(System.Action<PaperCanvas, float> draw)
    {
        const int size = 128;
        var canvas = new PaperCanvas();
        if (!canvas.Ready) return null;
        canvas.Begin(size, size);
        draw(canvas, size / SuitMargin / canvas.Unit);
        canvas.End();

        var old = RenderTexture.active;
        RenderTexture.active = canvas._target;
        var picture = new Texture2D(size, size, TextureFormat.RGBA32, true)
        {
            filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave,
        };
        picture.ReadPixels(new Rect(0f, 0f, size, size), 0, 0, false);
        RenderTexture.active = old;
        var pixels = picture.GetPixels32();
        for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color32(255, 255, 255, pixels[i].a);
        picture.SetPixels32(pixels);
        picture.Apply(true);
        canvas.Dispose();
        return picture;
    }

    /// <summary>화면 픽셀(왼쪽 아래가 0, 0)을 기준 좌표로</summary>
    public Vector2 FromScreen(Vector2 pixel) =>
        new Vector2((pixel.x - (_width - W * Unit) * 0.5f) / Unit, (_height - pixel.y - (_height - H * Unit) * 0.5f) / Unit);

    /// <summary>기준 좌표의 네모를 OnGUI 좌표로</summary>
    public Rect ToScreen(Rect area) =>
        new Rect(area.x * Unit + (_width - W * Unit) * 0.5f, area.y * Unit + (_height - H * Unit) * 0.5f, area.width * Unit, area.height * Unit);

    // ───────────────────────── 자리 옮기기 ─────────────────────────

    public void Save() => _stack.Push(_m);
    public void Restore() => _m = _stack.Pop();

    public void Translate(float x, float y)
    {
        _m.e += _m.a * x + _m.c * y;
        _m.f += _m.b * x + _m.d * y;
    }

    public void Rotate(float radians)
    {
        float s = Mathf.Sin(radians), c = Mathf.Cos(radians);
        var m = _m;
        _m.a = m.a * c + m.c * s;
        _m.b = m.b * c + m.d * s;
        _m.c = m.c * c - m.a * s;
        _m.d = m.d * c - m.b * s;
    }

    public void Scale(float x, float y)
    {
        _m.a *= x;
        _m.b *= x;
        _m.c *= y;
        _m.d *= y;
    }

    // ───────────────────────── 삼각형 쌓기 ─────────────────────────

    void Use(Pass pass, Material material)
    {
        if (_batches.Count > 0)
        {
            var last = _batches[_batches.Count - 1];
            if (last.pass == pass && last.material == material) return;
            if (last.start == _indices.Count) _batches.RemoveAt(_batches.Count - 1); // 아무것도 안 그린 묶음
        }
        _batches.Add(new Batch { pass = pass, material = material, start = _indices.Count });
    }

    int Vertex(float x, float y, Color32 color, Vector2 uv = default)
    {
        _vertices.Add(new Vector3(_m.a * x + _m.c * y + _m.e, _m.b * x + _m.d * y + _m.f, 0f));
        _colors.Add(color);
        _uvs.Add(uv);
        return _vertices.Count - 1;
    }

    void Triangle(int a, int b, int c)
    {
        _indices.Add(a);
        _indices.Add(b);
        _indices.Add(c);
    }

    void Quad(int a, int b, int c, int d)
    {
        Triangle(a, b, c);
        Triangle(a, c, d);
    }

    Color32 Faded(Color32 color)
    {
        if (Alpha < 1f) color.a = (byte)(color.a * Mathf.Clamp01(Alpha));
        return color;
    }

    // ───────────────────────── 길 따라 채우기 ─────────────────────────

    readonly Vector2[] _path = new Vector2[512];
    int _count;

    public void Path() => _count = 0;

    public void To(float x, float y)
    {
        if (_count < _path.Length) _path[_count++] = new Vector2(x, y);
    }

    /// <summary>곡선을 몇 조각으로 나눌지. 화면에서 길수록 잘게 (크게 확대한 무늬가 각져 보이지 않게)</summary>
    int Steps(float length, int least) =>
        Mathf.Clamp(Mathf.CeilToInt(Mathf.Sqrt(length * Mathf.Sqrt(Mathf.Abs(_m.a * _m.d - _m.b * _m.c)))), least, 48);

    /// <summary>2차 곡선</summary>
    public void Curve(float cx, float cy, float x, float y)
    {
        var from = _path[_count - 1];
        Vector2 c = new Vector2(cx, cy), end = new Vector2(x, y);
        int n = Steps((c - from).magnitude + (end - c).magnitude, 8);
        for (int i = 1; i <= n; i++)
        {
            float t = i / (float)n, u = 1f - t;
            To(u * u * from.x + 2f * u * t * cx + t * t * x, u * u * from.y + 2f * u * t * cy + t * t * y);
        }
    }

    /// <summary>3차 곡선</summary>
    public void Curve(float ax, float ay, float bx, float by, float x, float y)
    {
        var from = _path[_count - 1];
        Vector2 a = new Vector2(ax, ay), b = new Vector2(bx, by), end = new Vector2(x, y);
        int n = Steps((a - from).magnitude + (b - a).magnitude + (end - b).magnitude, 12);
        for (int i = 1; i <= n; i++)
        {
            float t = i / (float)n, u = 1f - t, p = u * u * u, q = 3f * u * u * t, r = 3f * u * t * t, s = t * t * t;
            To(p * from.x + q * ax + r * bx + s * x, p * from.y + q * ay + r * by + s * y);
        }
    }

    public void Arc(float cx, float cy, float rx, float ry, float from, float to, int steps)
    {
        for (int i = 0; i <= steps; i++)
        {
            float a = Mathf.Lerp(from, to, i / (float)steps);
            To(cx + Mathf.Cos(a) * rx, cy + Mathf.Sin(a) * ry);
        }
    }

    /// <summary>볼록한 길을 채움</summary>
    public void Fill(Color32 color) => FillFrom(_path[0].x, _path[0].y, color);

    /// <summary>(x, y)에서 모든 점이 바로 보이는 길을 채움 (별 · 하트 · 톱니)</summary>
    public void FillFrom(float x, float y, Color32 color, bool cut = false)
    {
        if (_count < 3) return;
        color = Faded(color);
        Use(cut ? Pass.Cut : Pass.Ink, _ink);
        int centre = Vertex(x, y, color), first = Vertex(_path[0].x, _path[0].y, color), last = first;
        for (int i = 1; i < _count; i++)
        {
            int next = Vertex(_path[i].x, _path[i].y, color);
            Triangle(centre, last, next);
            last = next;
        }
        Triangle(centre, last, first);
    }

    readonly Vector2[] _left = new Vector2[64], _right = new Vector2[64];

    /// <summary>_left와 _right 사이를 띠로 채움</summary>
    void FillStrip(int n, Color32 color)
    {
        color = Faded(color);
        Use(Pass.Ink, _ink);
        int a = Vertex(_left[0].x, _left[0].y, color), b = Vertex(_right[0].x, _right[0].y, color);
        for (int i = 1; i < n; i++)
        {
            int c = Vertex(_left[i].x, _left[i].y, color), d = Vertex(_right[i].x, _right[i].y, color);
            Quad(a, c, d, b);
            a = c;
            b = d;
        }
    }

    // ───────────────────────── 기본 도형 ─────────────────────────

    public void Box(float x, float y, float w, float h, Color32 color)
    {
        color = Faded(color);
        Use(Pass.Ink, _ink);
        Quad(Vertex(x, y, color), Vertex(x + w, y, color), Vertex(x + w, y + h, color), Vertex(x, y + h, color));
    }

    /// <summary>화면비와 흔들림에 상관없이 화면을 다 덮음</summary>
    public void Cover(Color32 color) => Box(-900f, -900f, 3600f, 2600f, color);

    public void Round(float x, float y, float w, float h, float r, Color32 color)
    {
        r = Mathf.Min(r, w * 0.5f, h * 0.5f);
        const float q = Mathf.PI * 0.5f;
        Path();
        Arc(x + w - r, y + r, r, r, -q, 0f, 6);
        Arc(x + w - r, y + h - r, r, r, 0f, q, 6);
        Arc(x + r, y + h - r, r, r, q, q * 2f, 6);
        Arc(x + r, y + r, r, r, q * 2f, q * 3f, 6);
        Fill(color);
    }

    static int Smooth(float r) => r > 300f ? 160 : r > 60f ? 96 : 48;

    public void Disc(float x, float y, float rx, float ry, Color32 color, bool cut = false)
    {
        Path();
        Arc(x, y, rx, ry, 0f, Tau, Smooth(Mathf.Max(rx, ry)));
        FillFrom(x, y, color, cut);
    }

    public void Disc(float x, float y, float r, Color32 color) => Disc(x, y, r, r, color);

    /// <summary>뒤의 게임 화면이 보이는 둥근 구멍</summary>
    public void Hole(float x, float y, float r) => Disc(x, y, r, r, new Color32(0, 0, 0, 255), true);

    /// <summary>고리. r은 선 가운데의 반지름</summary>
    public void Ring(float x, float y, float r, float width, Color32 color)
    {
        color = Faded(color);
        Use(Pass.Ink, _ink);
        int n = Smooth(r), a = 0, b = 0;
        for (int i = 0; i <= n; i++)
        {
            float t = Tau * i / n, c = Mathf.Cos(t), s = Mathf.Sin(t);
            int p = Vertex(x + c * (r - width * 0.5f), y + s * (r - width * 0.5f), color);
            int q = Vertex(x + c * (r + width * 0.5f), y + s * (r + width * 0.5f), color);
            if (i > 0) Quad(a, b, q, p);
            a = p;
            b = q;
        }
    }

    // ───────────────────────── 글자 ─────────────────────────

    /// <summary>한 줄 글자. y는 글자의 세로 가운데, align은 -1 왼쪽 · 0 가운데 · 1 오른쪽</summary>
    public void Text(string text, float x, float y, float size, Color32 color, int align = -1, bool heavy = true) =>
        Text(text, x, y, size, color, align, heavy ? UiTheme.Face.Black : UiTheme.Face.Bold);

    /// <summary>굵은 한 줄 글자의 폭</summary>
    public float TextWidth(string text, float size)
    {
        var font = UiTheme.FontOf(UiTheme.Face.Black);
        if (!font || string.IsNullOrEmpty(text)) return 0f;
        int px = Mathf.Clamp(Mathf.RoundToInt(size * Unit), 6, 160);
        font.RequestCharactersInTexture(text, px);
        float width = 0f;
        foreach (char ch in text)
            if (font.GetCharacterInfo(ch, out var info, px)) width += info.advance * size / px;
        return width;
    }

    /// <summary>글꼴을 골라 쓰는 한 줄 글자 (숫자는 UiTheme.Face.Display)</summary>
    public void Text(string text, float x, float y, float size, Color32 color, int align, UiTheme.Face face) =>
        Text(text, x, y, size, color, align, face, Lang.Current);

    /// <summary>언어까지 골라 쓰는 한 줄 글자 (언어 이름, 플레이어가 지은 이름)</summary>
    public void Text(string text, float x, float y, float size, Color32 color, int align, UiTheme.Face face, Lang.Id language)
    {
        var font = UiTheme.FontOf(face, language);
        if (!font || string.IsNullOrEmpty(text)) return;
        int px = Mathf.Clamp(Mathf.RoundToInt(size * Unit), 6, 160);
        font.RequestCharactersInTexture(text, px);
        var material = TypeMaterial(face, font, language);
        material.mainTexture = font.material.mainTexture;

        float k = size / px, width = 0f;
        foreach (char ch in text)
            if (font.GetCharacterInfo(ch, out var info, px)) width += info.advance * k;
        x -= width * (align + 1) * 0.5f;
        y += size * 0.36f;

        color = Faded(color);
        Use(Pass.Type, material);
        foreach (char ch in text)
        {
            if (!font.GetCharacterInfo(ch, out var info, px)) continue;
            float l = x + info.minX * k, r = x + info.maxX * k, t = y - info.maxY * k, b = y - info.minY * k;
            Quad(Vertex(l, t, color, info.uvTopLeft), Vertex(r, t, color, info.uvTopRight),
                Vertex(r, b, color, info.uvBottomRight), Vertex(l, b, color, info.uvBottomLeft));
            x += info.advance * k;
        }
    }
}
