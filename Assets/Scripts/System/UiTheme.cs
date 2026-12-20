using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 모든 화면 UI(메뉴 · HUD · 안내 글자)가 같이 쓰는 리볼버 스타일.
/// C의 리볼버에서 가져온 진홍 · 검정 · 흰색과 트럼프 카드. 메뉴는 흰 카드 판, 게임 화면 위의 HUD는 먹색 판에 흰 글자.
/// 메인메뉴 첫 화면(실린더와 탄)은 CylinderMenu · PaperCanvas가 그립니다.
/// 글꼴: 한글은 Noto Sans KR(축소본), 숫자 · 라틴 제목은 Chakra Petch. 둘 다 SIL OFL 1.1 (Assets/Resources/Fonts/OFL-*.txt).
/// 크기 값은 모두 720p 기준 픽셀이고 부르는 쪽이 화면 배율(scale)을 곱해 넘깁니다.
/// </summary>
public static class UiTheme
{
    // ───────────────────────── 색 ─────────────────────────
    public static readonly Color Ink = new Color32(11, 8, 10, 255);            // 가장 어두운 글자 · 판
    public static readonly Color Plate = new Color32(11, 8, 10, 214);          // HUD의 반투명 판
    public static readonly Color Line = new Color(1f, 1f, 1f, 0.28f);          // 가는 테두리
    public static readonly Color Text = new Color32(250, 246, 248, 255);
    public static readonly Color Muted = new Color32(217, 203, 209, 255);
    public static readonly Color Dim = new Color32(166, 148, 156, 255);
    public static readonly Color Accent = new Color32(255, 132, 168, 255);     // 분홍 포인트 (보스 체력 · 위험의 빨강과 구분되게 밝음)
    public static readonly Color Crimson = new Color32(205, 61, 103, 255);     // 리볼버 바탕의 진홍
    public static readonly Color Hot = new Color32(242, 51, 99, 255);          // 카드 위의 제목 · 누르는 버튼
    public static readonly Color Red = new Color32(255, 0, 64, 255);           // 하트 · 다이아 무늬
    public static readonly Color CardRow = new Color32(245, 237, 240, 255);    // 흰 카드 위의 버튼 · 줄
    public static readonly Color CardMute = new Color32(227, 213, 218, 255);   // 흰 카드 위의 선 · 꺼진 스위치
    public static readonly Color CardSub = new Color32(122, 102, 109, 255);    // 흰 카드 위의 흐린 글자
    public static readonly Color Danger = new Color32(255, 59, 85, 255);       // 보스 체력 · 위험
    public static readonly Color Stamina = new Color32(77, 227, 255, 255);
    public static readonly Color Mana = new Color32(176, 124, 255, 255);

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

    /// <summary>모서리가 둥근 판 (트럼프 카드 · 버튼 · 막대)</summary>
    public static void Card(Rect rect, Color color, float radius)
    {
        if (rect.width <= 0f || rect.height <= 0f || color.a <= 0f) return;
        GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, color, 0f, Mathf.Min(radius, rect.width * 0.5f, rect.height * 0.5f));
    }

    /// <summary>모서리가 둥근 테두리 선만</summary>
    public static void CardOutline(Rect rect, Color color, float width, float radius)
    {
        if (color.a <= 0f) return;
        GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, color, width, Mathf.Min(radius, rect.width * 0.5f, rect.height * 0.5f));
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

    /// <summary>가로 막대 하나. trail = 방금 잃은 만큼(밝은 색), fill = 지금 값</summary>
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
        float a = look.alpha, round = 2f * scale;
        if (look.frame) CardOutline(Grow(bar, 3f * scale), Fade(Line, a), Mathf.Max(1f, 1f * scale), 4f * scale);
        Card(bar, Fade(Plate, a * 0.85f), round);
        if (look.trail > look.fill) Card(Part(bar, look.trail), Fade(look.trailColor, a), round);
        Rect now = Part(bar, look.fill);
        if (now.width > 0f)
        {
            Card(now, Fade(look.fillBottom, a), round);
            Card(new Rect(now.x, now.y, now.width, now.height * 0.5f), Fade(look.fillTop, a), round);
        }
        if (look.ticks > 1f)
        {
            float w = Mathf.Max(1f, 1f * scale);
            int n = Mathf.RoundToInt(look.ticks);
            for (int i = 1; i < n; i++)
                Fill(new Rect(bar.x + bar.width * i / n - w * 0.5f, bar.y, w, bar.height), Fade(Ink, a * 0.55f));
        }
    }

    public static Rect Part(Rect bar, float share) => new Rect(bar.x, bar.y, bar.width * Mathf.Clamp01(share), bar.height);

    public static Rect Grow(Rect r, float by) => new Rect(r.x - by, r.y - by, r.width + by * 2f, r.height + by * 2f);

    /// <summary>
    /// 화면 가운데 안내 글자: 글자 폭에 맞춘 어두운 카드 위에, 양쪽 끝에 작은 분홍 ♦.
    /// rect는 가로 전체(가운데 정렬 기준)와 띠 높이. color.a로 전체가 사라짐.
    /// </summary>
    public static void DrawBanner(Rect rect, string text, GUIStyle style, Color color, float scale)
    {
        if (string.IsNullOrEmpty(text) || color.a <= 0f) return;
        float a = color.a;
        float width = Mathf.Min(rect.width - 20f * scale, Width(text, style) + 64f * scale);
        var plate = new Rect(rect.center.x - width * 0.5f, rect.y, width, rect.height);
        Card(plate, Fade(Plate, a * 0.8f), 8f * scale);
        DrawSuit(PaperCanvas.Suit.Diamond, new Vector2(plate.x + 16f * scale, plate.center.y), 14f * scale, Fade(Accent, a));
        DrawSuit(PaperCanvas.Suit.Diamond, new Vector2(plate.xMax - 16f * scale, plate.center.y), 14f * scale, Fade(Accent, a));
        Label(plate, text, style, color, 0.6f, 1.5f * scale);
    }

    /// <summary>연출 중 오른쪽 아래 "Space / ESC 건너뛰기": 키 이름은 둥근 테두리 상자, 설명은 흐린 글자. rect 오른쪽 끝에 맞춤</summary>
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
        CardOutline(box, new Color(1f, 1f, 1f, 0.5f), Mathf.Max(1f, 1f * scale), 5f * scale);
        Label(box, key, keys, new Color(1f, 1f, 1f, 0.85f), 0f);
    }

    // ───────────────────────── 버튼 ─────────────────────────

    public enum ButtonKind { Normal, Primary, Dark }

    /// <summary>
    /// 흰 카드 위의 버튼. 누르면 true.
    /// Normal = 옅은 판에 검은 글자, Primary = 진홍 판에 흰 글자, Dark = 검은 판에 흰 글자. 마우스를 올리면 진해짐.
    /// </summary>
    public static bool Button(Rect rect, string text, ButtonKind kind, float scale, float fontSize)
    {
        bool clicked = Plain(rect, kind, scale, out Color textColor);
        if (Event.current.type == EventType.Repaint)
            Label(rect, text, Style(kind == ButtonKind.Normal ? Face.Bold : Face.Black, fontSize, TextAnchor.MiddleCenter), textColor, 0f);
        return clicked;
    }

    /// <summary>글자 없는 버튼 판. textColor는 위에 쓸 글자색</summary>
    public static bool Plain(Rect rect, ButtonKind kind, float scale, out Color textColor)
    {
        bool enabled = GUI.enabled;
        bool hover = enabled && rect.Contains(Event.current.mousePosition);
        float a = enabled ? 1f : 0.4f;
        textColor = Fade(kind == ButtonKind.Normal && !hover ? Ink : Color.white, a);
        bool clicked = GUI.Button(rect, GUIContent.none, GUIStyle.none);
        if (Event.current.type != EventType.Repaint) return clicked;

        Color plate = kind == ButtonKind.Primary ? (hover ? Red : Hot) : kind == ButtonKind.Dark ? (hover ? Hot : Ink) : hover ? Ink : CardRow;
        Card(rect, Fade(plate, a), 8f * scale);
        return clicked;
    }

    // ───────────────────────── 그림 ─────────────────────────

    static Texture2D _disc, _ring, _heart;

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

    static readonly Texture2D[] _suits = new Texture2D[4];

    /// <summary>카드 무늬 그림을 미리 만들어 둠. OnGUI 안에서 만들면 그리던 화면 상태가 바뀌므로 시작할 때 부름</summary>
    public static void PrepareSuits()
    {
        for (int i = 0; i < _suits.Length; i++)
            if (!_suits[i]) _suits[i] = PaperCanvas.BakeSuit((PaperCanvas.Suit)i);
    }

    /// <summary>카드 무늬. upsideDown이면 카드 오른쪽 아래 귀퉁이처럼 뒤집음</summary>
    public static void DrawSuit(PaperCanvas.Suit suit, Vector2 centre, float size, Color color, bool upsideDown = false)
    {
        var picture = _suits[(int)suit];
        if (!picture || Event.current.type != EventType.Repaint) return;
        float half = size * PaperCanvas.SuitMargin * 0.5f;
        var old = GUI.color;
        GUI.color = color;
        GUI.DrawTextureWithTexCoords(new Rect(centre.x - half, centre.y - half, half * 2f, half * 2f), picture,
            upsideDown ? new Rect(1f, 1f, -1f, -1f) : new Rect(0f, 0f, 1f, 1f));
        GUI.color = old;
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
