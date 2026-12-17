using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 모든 화면 UI(메뉴 · HUD · 안내 글자)가 같이 쓰는 A안 "서브컬처 액션" 스타일.
/// 짙은 먹색 판 위의 흰 글자, 노란 포인트 색, 오른쪽으로 기울어진 얇은 막대와 버튼.
/// 글꼴: 한글은 Noto Sans KR(축소본), 숫자 · 라틴 제목은 Chakra Petch. 둘 다 SIL OFL 1.1 (Assets/Resources/Fonts/OFL-*.txt).
/// 크기 값은 모두 720p 기준 픽셀이고 부르는 쪽이 화면 배율(scale)을 곱해 넘깁니다.
/// </summary>
public static class UiTheme
{
    // ───────────────────────── 색 ─────────────────────────
    public static readonly Color Ink = new Color32(11, 12, 16, 255);          // 가장 어두운 글자 · 판
    public static readonly Color Plate = new Color32(9, 10, 15, 214);          // 반투명 판
    public static readonly Color Line = new Color(1f, 1f, 1f, 0.28f);          // 가는 테두리
    public static readonly Color Text = new Color32(244, 245, 247, 255);
    public static readonly Color Muted = new Color32(201, 205, 213, 255);
    public static readonly Color Dim = new Color32(158, 163, 174, 255);
    public static readonly Color Accent = new Color32(242, 225, 76, 255);       // 노란 포인트
    public static readonly Color AccentDeep = new Color32(138, 111, 0, 255);
    public static readonly Color Danger = new Color32(255, 59, 85, 255);        // 보스 체력 · 위험
    public static readonly Color Stamina = new Color32(77, 227, 255, 255);
    public static readonly Color Mana = new Color32(176, 124, 255, 255);

    /// <summary>메뉴 버튼 · 판이 기우는 정도 (tan 14°)</summary>
    public const float MenuSkew = 0.25f;
    /// <summary>HUD 막대가 기우는 정도 (tan 24°)</summary>
    public const float BarSkew = 0.45f;

    // ───────────────────────── 글꼴 ─────────────────────────
    public enum Face { Body, Bold, Black, Display, DisplayItalic }

    static readonly Font[] _fonts = new Font[5];
    static readonly bool[] _tried = new bool[5];
    static readonly string[] _paths =
    {
        "Fonts/NotoSansKR-Medium", "Fonts/NotoSansKR-Bold", "Fonts/NotoSansKR-Black",
        "Fonts/ChakraPetch-SemiBold", "Fonts/ChakraPetch-BoldItalic",
    };

    /// <summary>글꼴. 못 불러오면 null (Unity 기본 글꼴로 그려짐)</summary>
    public static Font FontOf(Face face)
    {
        int i = (int)face;
        if (!_tried[i])
        {
            _tried[i] = true;
            _fonts[i] = Resources.Load<Font>(_paths[i]);
            if (_fonts[i] == null) Debug.LogWarning($"UiTheme: 글꼴을 찾지 못했습니다 (Resources/{_paths[i]})");
        }
        return _fonts[i];
    }

    static readonly Dictionary<long, GUIStyle> _styles = new Dictionary<long, GUIStyle>();

    /// <summary>글자 스타일 (글꼴 · 크기 · 정렬마다 하나를 만들어 다시 씀). 색은 Label에서 정함</summary>
    public static GUIStyle Style(Face face, float size, TextAnchor align = TextAnchor.MiddleLeft, bool wrap = false)
    {
        int px = Mathf.Max(1, Mathf.RoundToInt(size));
        long key = ((long)face << 40) | ((long)align << 32) | ((long)(wrap ? 1 : 0) << 31) | (uint)px;
        if (_styles.TryGetValue(key, out var style) && style != null) return style;
        style = new GUIStyle
        {
            font = FontOf(face), fontSize = px, alignment = align, wordWrap = wrap, clipping = TextClipping.Overflow,
            richText = false, padding = new RectOffset(0, 0, 0, 0), margin = new RectOffset(0, 0, 0, 0),
        };
        style.normal.textColor = Text;
        _styles[key] = style;
        return style;
    }

    /// <summary>그림자를 깐 글자. shadow는 그림자 진하기 (0이면 그림자 없음)</summary>
    public static void Label(Rect rect, string text, GUIStyle style, Color color, float shadow = 0.6f, float offset = 1.5f)
    {
        if (string.IsNullOrEmpty(text) || color.a <= 0f) return;
        Color keep = style.normal.textColor;
        if (shadow > 0f)
        {
            style.normal.textColor = new Color(0f, 0f, 0f, shadow * color.a);
            GUI.Label(new Rect(rect.x + offset, rect.y + offset, rect.width, rect.height), text, style);
        }
        style.normal.textColor = color;
        GUI.Label(rect, text, style);
        style.normal.textColor = keep;
    }

    /// <summary>글자가 차지하는 폭</summary>
    public static float Width(string text, GUIStyle style) => style.CalcSize(new GUIContent(text)).x;

    // ───────────────────────── 도형 ─────────────────────────

    public static Color Fade(Color c, float alpha) => new Color(c.r, c.g, c.b, c.a * alpha);

    /// <summary>색칠한 사각형</summary>
    public static void Fill(Rect rect, Color color)
    {
        if (rect.width <= 0f || rect.height <= 0f || color.a <= 0f) return;
        var old = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = old;
    }

    /// <summary>테두리 선만 (안쪽으로 width만큼)</summary>
    public static void Outline(Rect r, Color color, float width)
    {
        Fill(new Rect(r.x, r.y, r.width, width), color);
        Fill(new Rect(r.x, r.yMax - width, r.width, width), color);
        Fill(new Rect(r.x, r.y + width, width, r.height - width * 2f), color);
        Fill(new Rect(r.xMax - width, r.y + width, width, r.height - width * 2f), color);
    }

    /// <summary>
    /// 이 안에서 그린 것은 pivotY 높이를 기준으로 오른쪽으로 기울어짐 (위가 오른쪽).
    /// 반드시 EndSkew(돌려받은 값)으로 닫을 것.
    /// </summary>
    public static Matrix4x4 BeginSkew(float pivotY, float skew)
    {
        // GUI.matrix는 GUILayout 영역(BeginArea)의 위치를 더한 뒤 화면 좌표에 적용되므로 기준 높이도 화면 좌표로 바꿈
        Matrix4x4 old = GUI.matrix;
        float screenY = GUIUtility.GUIToScreenPoint(new Vector2(0f, pivotY)).y;
        Matrix4x4 shear = Matrix4x4.identity;
        shear.m01 = -skew; // x' = x - skew * (y - pivotY): 위로 갈수록 오른쪽
        shear.m03 = skew * screenY;
        GUI.matrix = shear * old;
        return old;
    }

    public static void EndSkew(Matrix4x4 old) => GUI.matrix = old;

    /// <summary>기울어진 평행사변형 (rect의 세로 가운데를 기준으로 기울임)</summary>
    public static void Skewed(Rect rect, Color color, float skew)
    {
        var old = BeginSkew(rect.center.y, skew);
        Fill(rect, color);
        EndSkew(old);
    }

    /// <summary>기울어진 테두리</summary>
    public static void SkewedOutline(Rect rect, Color color, float width, float skew)
    {
        var old = BeginSkew(rect.center.y, skew);
        Outline(rect, color, width);
        EndSkew(old);
    }

    /// <summary>45° 돌린 정사각형 (마름모)</summary>
    public static void Diamond(Vector2 center, float size, Color color)
    {
        var old = GUI.matrix;
        GUIUtility.RotateAroundPivot(45f, center);
        Fill(new Rect(center.x - size * 0.5f, center.y - size * 0.5f, size, size), color);
        GUI.matrix = old;
    }

    // ───────────────────────── 막대 ─────────────────────────

    /// <summary>기울어진 막대 하나. trail = 방금 잃은 만큼(밝은 색), fill = 지금 값</summary>
    public struct BarLook
    {
        public float fill, trail;
        public Color fillTop, fillBottom, trailColor;
        public float ticks;        // 눈금 개수 (0이면 없음)
        public bool frame;         // 바깥 테두리
        public float alpha;
    }

    public static void Bar(Rect bar, float scale, BarLook look)
    {
        float a = look.alpha;
        var old = BeginSkew(bar.center.y, BarSkew);
        if (look.frame) Outline(Grow(bar, 3f * scale), Fade(Line, a), Mathf.Max(1f, 1f * scale));
        Fill(bar, Fade(Plate, a * 0.85f));
        if (look.trail > look.fill) Fill(Part(bar, look.trail), Fade(look.trailColor, a));
        Rect now = Part(bar, look.fill);
        if (now.width > 0f)
        {
            Fill(now, Fade(look.fillBottom, a));
            Fill(new Rect(now.x, now.y, now.width, now.height * 0.5f), Fade(look.fillTop, a));
        }
        if (look.ticks > 1f)
        {
            float w = Mathf.Max(1f, 1f * scale);
            int n = Mathf.RoundToInt(look.ticks);
            for (int i = 1; i < n; i++)
                Fill(new Rect(bar.x + bar.width * i / n - w * 0.5f, bar.y, w, bar.height), Fade(Ink, a * 0.55f));
        }
        EndSkew(old);
    }

    public static Rect Part(Rect bar, float share) => new Rect(bar.x, bar.y, bar.width * Mathf.Clamp01(share), bar.height);

    public static Rect Grow(Rect r, float by) => new Rect(r.x - by, r.y - by, r.width + by * 2f, r.height + by * 2f);

    /// <summary>
    /// 화면 가운데 안내 글자: 글자 폭에 맞춘 기울어진 어두운 띠 위에, 띠 왼쪽 끝에 짧은 노란 표시.
    /// rect는 가로 전체(가운데 정렬 기준)와 띠 높이. color.a로 전체가 사라짐.
    /// </summary>
    public static void DrawBanner(Rect rect, string text, GUIStyle style, Color color, float scale)
    {
        if (string.IsNullOrEmpty(text) || color.a <= 0f) return;
        float a = color.a;
        float width = Mathf.Min(rect.width - 20f * scale, Width(text, style) + 64f * scale);
        var plate = new Rect(rect.center.x - width * 0.5f, rect.y, width, rect.height);
        Skewed(plate, Fade(Plate, a * 0.8f), MenuSkew);
        var old = BeginSkew(plate.center.y, MenuSkew);
        Fill(new Rect(plate.x, plate.y, 4f * scale, plate.height), Fade(Accent, a));
        EndSkew(old);
        Label(plate, text, style, color, 0.6f, 1.5f * scale);
    }

    /// <summary>연출 중 오른쪽 아래 "Space / ESC 건너뛰기": 키 이름은 기울어진 테두리 상자, 설명은 흐린 글자. rect 오른쪽 끝에 맞춤</summary>
    public static void SkipHint(Rect rect, float scale)
    {
        if (Event.current.type != EventType.Repaint) return;
        var words = Style(Face.Bold, 14f * scale, TextAnchor.MiddleRight);
        var keys = Style(Face.Display, 13f * scale, TextAnchor.MiddleCenter);
        const string label = "건너뛰기", key = "Space / ESC";
        float labelWidth = Width(label, words);
        Label(rect, label, words, new Color(1f, 1f, 1f, 0.7f), 0.5f, 1f * scale);
        float keyWidth = Width(key, keys) + 18f * scale;
        var box = new Rect(rect.xMax - labelWidth - 12f * scale - keyWidth, rect.center.y - 11f * scale, keyWidth, 22f * scale);
        SkewedOutline(box, new Color(1f, 1f, 1f, 0.5f), Mathf.Max(1f, 1f * scale), MenuSkew);
        Label(box, key, keys, new Color(1f, 1f, 1f, 0.85f), 0f);
    }

    // ───────────────────────── 버튼 ─────────────────────────

    public enum ButtonKind { Normal, Primary, Selected }

    /// <summary>
    /// 기울어진 버튼. 누르면 true. 글자는 똑바로, 판만 기울어짐.
    /// Primary = 흰 판에 검은 글자(마우스를 올리면 노랑), Selected = 노란 판(켜진 탭), Normal = 어두운 판에 왼쪽 선.
    /// </summary>
    public static bool Button(Rect rect, string text, ButtonKind kind, float scale, float fontSize, string number = null, float skew = MenuSkew)
    {
        bool enabled = GUI.enabled;
        bool hover = enabled && rect.Contains(Event.current.mousePosition);
        bool clicked = GUI.Button(rect, GUIContent.none, GUIStyle.none);
        if (Event.current.type != EventType.Repaint) return clicked;

        float a = enabled ? 1f : 0.35f;
        Color plate, textColor, numberColor;
        switch (kind)
        {
            case ButtonKind.Primary:
                plate = hover ? Accent : Text;
                textColor = Ink;
                numberColor = AccentDeep;
                break;
            case ButtonKind.Selected:
                plate = Accent;
                textColor = Ink;
                numberColor = AccentDeep;
                break;
            default:
                plate = hover ? new Color(1f, 1f, 1f, 0.15f) : new Color(1f, 1f, 1f, 0.06f);
                textColor = hover ? Text : Muted;
                numberColor = Dim;
                break;
        }
        // 뒤에 얇은 어두운 판을 깔아 밝은 배경 위에서도 보이게
        Skewed(rect, Fade(Plate, a * 0.6f), skew);
        Skewed(rect, Fade(plate, a), skew);
        if (kind == ButtonKind.Normal)
        {
            var old = BeginSkew(rect.center.y, skew);
            Fill(new Rect(rect.x, rect.y, 3f * scale, rect.height), Fade(hover ? Accent : new Color(1f, 1f, 1f, 0.35f), a));
            EndSkew(old);
        }

        var face = kind == ButtonKind.Normal ? Face.Bold : Face.Black;
        if (number != null)
        {
            var numStyle = Style(Face.Display, fontSize * 0.68f, TextAnchor.MiddleLeft);
            float pad = 22f * scale;
            Label(new Rect(rect.x + pad, rect.y, 40f * scale, rect.height), number, numStyle, Fade(numberColor, a), 0f);
            Label(new Rect(rect.x + pad + 34f * scale, rect.y, rect.width - pad - 34f * scale, rect.height), text,
                Style(face, fontSize, TextAnchor.MiddleLeft), Fade(textColor, a), 0f);
            if (kind == ButtonKind.Primary) Arrow(new Vector2(rect.xMax - 34f * scale, rect.center.y), scale, Fade(Ink, a));
        }
        else
        {
            Label(rect, text, Style(face, fontSize, TextAnchor.MiddleCenter), Fade(textColor, a), 0f);
        }
        return clicked;
    }

    /// <summary>오른쪽 화살표 (→)</summary>
    public static void Arrow(Vector2 at, float scale, Color color)
    {
        float t = 2.4f * scale;
        Fill(new Rect(at.x - 9f * scale, at.y - t * 0.5f, 16f * scale, t), color);
        var old = GUI.matrix;
        GUIUtility.RotateAroundPivot(45f, new Vector2(at.x + 7f * scale, at.y));
        Fill(new Rect(at.x + 7f * scale - 8f * scale, at.y - t * 0.5f, 8f * scale, t), color);
        GUI.matrix = old;
        GUIUtility.RotateAroundPivot(-45f, new Vector2(at.x + 7f * scale, at.y));
        Fill(new Rect(at.x + 7f * scale - 8f * scale, at.y - t * 0.5f, 8f * scale, t), color);
        GUI.matrix = old;
    }

    // ───────────────────────── 그림 ─────────────────────────

    static Texture2D _disc, _ring, _heart, _vignette;

    // ───────────────────────── 리볼버 실린더 ─────────────────────────
    /// <summary>약실 중심이 놓이는 반지름 (실린더 반지름 1 기준)</summary>
    public const float ChamberOrbit = 0.57f;
    /// <summary>약실 구멍 반지름 (실린더 반지름 1 기준)</summary>
    public const float ChamberRadius = 0.235f;

    static readonly Dictionary<int, Texture2D> _cylinders = new Dictionary<int, Texture2D>();

    /// <summary>
    /// 리볼버 실린더 몸통 (흰색, 색은 GUI.color로). 약실 구멍은 뚫려 있고,
    /// 테두리에는 약실 사이마다 오목한 홈이 패여 있음. 첫 약실이 맨 위, 시계 방향
    /// </summary>
    public static Texture2D Cylinder(int chambers)
    {
        chambers = Mathf.Max(1, chambers);
        if (_cylinders.TryGetValue(chambers, out var tex) && tex) return tex;
        const int size = 256;
        float aa = 2.4f / size;
        tex = Picture(size, p =>
        {
            float d = 0.97f - p.magnitude; // 안쪽이 +
            for (int i = 0; i < chambers; i++)
            {
                // y가 위쪽이므로 맨 위가 각도 0, 시계 방향으로 증가
                float hole = i * Mathf.PI * 2f / chambers;
                var at = new Vector2(Mathf.Sin(hole), Mathf.Cos(hole));
                d = Mathf.Min(d, (p - at * ChamberOrbit).magnitude - ChamberRadius);
                float flute = hole + Mathf.PI / chambers;
                var notch = new Vector2(Mathf.Sin(flute), Mathf.Cos(flute));
                d = Mathf.Min(d, (p - notch * 1.1f).magnitude - 0.27f); // 홈 깊이 약 0.14
            }
            return Mathf.Clamp01(d / aa + 0.5f);
        });
        _cylinders[chambers] = tex;
        return tex;
    }

    /// <summary>가장자리가 매끈한 흰 원</summary>
    public static Texture2D Disc => _disc ? _disc : _disc = Picture(64, p => Mathf.Clamp01((1f - p.magnitude) * 32f));

    /// <summary>흰 고리 (두께 약 12%)</summary>
    public static Texture2D Ring => _ring ? _ring : _ring = Picture(96, p => Mathf.Clamp01((0.12f - Mathf.Abs(p.magnitude - 0.88f)) * 48f));

    /// <summary>단색 하트 (흰색, 색은 GUI.color로)</summary>
    public static Texture2D Heart => _heart ? _heart : _heart = Picture(64, p =>
    {
        p *= 1.15f;
        var q = new Vector2(Mathf.Abs(p.x), p.y + 0.62f);
        float d = q.y + q.x > 1f
            ? (q - new Vector2(0.25f, 0.75f)).magnitude - Mathf.Sqrt(2f) / 4f
            : Mathf.Sqrt(Mathf.Min((q - new Vector2(0f, 1f)).sqrMagnitude, (q - Vector2.one * (0.5f * Mathf.Max(q.x + q.y, 0f))).sqrMagnitude)) * Mathf.Sign(q.x - q.y);
        return Mathf.Clamp01(-d * 40f);
    });

    /// <summary>왼쪽이 짙고 오른쪽으로 옅어지는 가로 그라데이션 (메인 메뉴 배경)</summary>
    public static Texture2D MenuShade
    {
        get
        {
            if (_vignette) return _vignette;
            const int w = 256;
            _vignette = new Texture2D(w, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            for (int x = 0; x < w; x++)
            {
                float t = x / (w - 1f);
                float alpha = t < 0.42f ? Mathf.Lerp(0.94f, 0.86f, t / 0.42f)
                    : t < 0.7f ? Mathf.Lerp(0.86f, 0.3f, (t - 0.42f) / 0.28f)
                    : Mathf.Lerp(0.3f, 0.55f, (t - 0.7f) / 0.3f);
                _vignette.SetPixel(x, 0, new Color(Ink.r, Ink.g, Ink.b, alpha));
            }
            _vignette.Apply();
            return _vignette;
        }
    }

    public static void Draw(Rect rect, Texture2D texture, Color color)
    {
        if (color.a <= 0f) return;
        var old = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(rect, texture);
        GUI.color = old;
    }

    /// <summary>p: 가운데 (0, 0), 가장자리 ±1, y는 위쪽. shape는 알파(0~1)</summary>
    static Texture2D Picture(int size, System.Func<Vector2, float> shape)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, true)
        {
            filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave,
        };
        var pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var p = new Vector2((x + 0.5f) / size * 2f - 1f, (y + 0.5f) / size * 2f - 1f);
                pixels[y * size + x] = new Color(1f, 1f, 1f, shape(p));
            }
        tex.SetPixels(pixels);
        tex.Apply(true);
        return tex;
    }
}
