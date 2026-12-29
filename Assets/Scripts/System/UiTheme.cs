using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 모든 화면 UI(메뉴 · HUD · 안내 글자)가 같이 쓰는 리볼버 스타일.
/// C의 리볼버에서 가져온 진홍 · 검정 · 흰색과 트럼프 카드. 메뉴는 흰 카드 판, 게임 화면 위의 HUD는 먹색 판에 흰 글자.
/// 메인메뉴 첫 화면(실린더와 탄)은 CylinderMenu · PaperCanvas가 그립니다.
/// 글꼴: 한글은 Noto Sans KR(축소본), 일본어는 Noto Sans JP(축소본), 숫자 · 라틴 제목은 Chakra Petch. 모두 SIL OFL 1.1 (Assets/Resources/Fonts/OFL-*.txt).
/// 크기 값은 모두 720p 기준 픽셀이고 부르는 쪽이 화면 배율(scale)을 곱해 넘깁니다.
/// </summary>
public static class UiTheme
{
    // ───────────────────────── 색 ─────────────────────────
    public static readonly Color Ink = new Color32(11, 8, 10, 255);            // 가장 어두운 글자 · 판
    public static readonly Color Plate = new Color32(11, 8, 10, 214);          // HUD의 반투명 판
    public static readonly Color Trough = new Color32(74, 48, 56, 255);         // 막대의 빈 부분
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

    static readonly Font[] _fonts = new Font[8];
    static readonly bool[] _tried = new bool[8];
    static readonly string[] _paths =
    {
        "Fonts/NotoSansKR-Medium", "Fonts/NotoSansKR-Bold", "Fonts/NotoSansKR-Black",
        "Fonts/ChakraPetch-SemiBold", "Fonts/ChakraPetch-BoldItalic",
        "Fonts/NotoSansJP-Medium", "Fonts/NotoSansJP-Bold", "Fonts/NotoSansJP-Black", // 일본어일 때의 Body · Bold · Black
    };

    /// <summary>글꼴 표에서의 자리. 본문 글꼴 셋만 언어마다 다르고 숫자 · 라틴 제목은 같이 씀</summary>
    static int IndexOf(Face face, Lang.Id language) => language == Lang.Id.Japanese && face < Face.Display ? (int)face + 5 : (int)face;

    /// <summary>지금 언어의 글꼴. 못 불러오면 null (Unity 기본 글꼴로 그려짐)</summary>
    public static Font FontOf(Face face) => FontOf(face, Lang.Current);

    public static Font FontOf(Face face, Lang.Id language) => FontAt(IndexOf(face, language));

    static Font FontAt(int i)
    {
        if (!_tried[i])
        {
            _tried[i] = true;
            _fonts[i] = Resources.Load<Font>(_paths[i]);
            if (_fonts[i] == null) Debug.LogWarning($"UiTheme: 글꼴을 찾지 못했습니다 (Resources/{_paths[i]})");
        }
        return _fonts[i];
    }

    /// <summary>
    /// 글꼴마다 처음 쓸 때 준비하느라 멈칫하지 않게 글자 폭을 한 번씩 재어 둠 (로딩 화면).
    /// Display 글꼴에는 한글이 없어서, 한글을 넣으면 대신할 글꼴을 찾느라 오히려 오래 걸림
    /// </summary>
    public static void Warm()
    {
        for (int i = 0; i <= (int)Face.DisplayItalic; i++)
            Width((Face)i < Face.Display ? Lang.T("건너뛰기") + " 0123456789" : "Space / ESC 0123456789", Style((Face)i, 14f * Screen.height / 720f));
    }

    static readonly Dictionary<long, GUIStyle> _styles = new Dictionary<long, GUIStyle>();

    /// <summary>글자 스타일 (글꼴 · 크기 · 정렬마다 하나를 만들어 다시 씀). 색은 Label에서 정함</summary>
    public static GUIStyle Style(Face face, float size, TextAnchor align = TextAnchor.MiddleLeft, bool wrap = false) =>
        Style(face, size, align, wrap, Lang.Current);

    /// <summary>지금 언어가 아닌 언어의 글꼴로 쓰는 글자 스타일 (설정의 언어 이름)</summary>
    public static GUIStyle Style(Face face, float size, TextAnchor align, bool wrap, Lang.Id language)
    {
        int px = Mathf.Max(1, Mathf.RoundToInt(size)), font = IndexOf(face, language);
        long key = ((long)font << 40) | ((long)align << 32) | ((long)(wrap ? 1 : 0) << 31) | (uint)px;
        if (_styles.TryGetValue(key, out var style) && style != null) return style;
        style = new GUIStyle
        {
            font = FontAt(font), fontSize = px, alignment = align, wordWrap = wrap, clipping = TextClipping.Overflow,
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

    /// <summary>먹색 테두리를 두른 글자. 판 없이 게임 화면 위에 바로 쓰는 글자용</summary>
    public static void InkLabel(Rect rect, string text, GUIStyle style, Color color, float width)
    {
        for (int i = 0; i < 8; i++)
        {
            float a = i * Mathf.PI / 4f;
            Label(new Rect(rect.x + Mathf.Cos(a) * width, rect.y + Mathf.Sin(a) * width, rect.width, rect.height), text, style, Fade(Ink, color.a), 0f);
        }
        Label(rect, text, style, color, 0f);
    }

    /// <summary>글자가 차지하는 폭</summary>
    public static float Width(string text, GUIStyle style) => style.CalcSize(new GUIContent(text)).x;

    /// <summary>키 이름의 글꼴. 숫자 글꼴에는 한글 · 일본어가 없어서 "우클릭" 같은 이름은 본문 글꼴로</summary>
    public static Face KeyFace(string key)
    {
        foreach (char ch in key) if (ch >= '\u2e80') return Face.Black;
        return Face.Display;
    }

    /// <summary>폭에 들어가는 글자 크기 (넘치지 않으면 size 그대로). 바꾼 키의 이름이 길 때</summary>
    static float FitSize(string text, Face face, float size, float width) =>
        Mathf.Min(size, size * width / Mathf.Max(1f, Width(text, Style(face, size))));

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
        public float slab;         // 막대를 감싸는 먹색 판의 두께 (720p 기준 픽셀)
        public float alpha;
    }

    public static void Bar(Rect bar, float scale, BarLook look)
    {
        float a = look.alpha, round = 2f * scale;
        if (look.slab > 0f) Card(Grow(bar, look.slab * scale), Fade(Ink, a), 6f * scale);
        Card(bar, Fade(Trough, a), round);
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

    /// <summary>연출 중 오른쪽 아래 "Space / ESC 건너뛰기": 키 이름은 둥근 테두리 상자, 설명은 흐린 글자. rect 오른쪽 끝에 맞춤</summary>
    public static void SkipHint(Rect rect, float scale)
    {
        if (Event.current.type != EventType.Repaint) return;
        var words = Style(Face.Bold, 14f * scale, TextAnchor.MiddleRight);
        var keys = Style(Face.Display, 13f * scale, TextAnchor.MiddleCenter);
        const string key = "Space / ESC";
        string label = Lang.T("건너뛰기");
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

    static Texture2D _disc, _wideDisc, _ring, _lockMark, _lockEdge, _star, _arrow;

    // ───────────────────────── 리볼버 실린더 ─────────────────────────
    /// <summary>약실 중심이 놓이는 반지름 (실린더 반지름 1 기준)</summary>
    public const float ChamberOrbit = 0.57f;
    /// <summary>약실 구멍 반지름 (실린더 반지름 1 기준)</summary>
    public const float ChamberRadius = 0.235f;

    static readonly Dictionary<int, Texture2D> _cylinders = new Dictionary<int, Texture2D>(), _bodies = new Dictionary<int, Texture2D>();

    /// <summary>
    /// 리볼버 실린더 몸통 (흰색, 색은 GUI.color로). 약실 구멍은 뚫려 있고,
    /// 테두리에는 약실 사이마다 오목한 홈이 패여 있음. 첫 약실이 맨 위, 시계 방향
    /// </summary>
    public static Texture2D Cylinder(int chambers) => CylinderPicture(chambers, true, _cylinders);

    /// <summary>약실 구멍을 뚫지 않은 실린더 몸통 (흰색). 약실이 움직이거나 합쳐질 때 씀 (SniperChamber)</summary>
    public static Texture2D CylinderBody(int chambers) => CylinderPicture(chambers, false, _bodies);

    static Texture2D CylinderPicture(int chambers, bool holes, Dictionary<int, Texture2D> made)
    {
        chambers = Mathf.Max(1, chambers);
        if (made.TryGetValue(chambers, out var tex) && tex) return tex;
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
                if (holes) d = Mathf.Min(d, (p - at * ChamberOrbit).magnitude - ChamberRadius);
                float flute = hole + Mathf.PI / chambers;
                var notch = new Vector2(Mathf.Sin(flute), Mathf.Cos(flute));
                d = Mathf.Min(d, (p - notch * 1.1f).magnitude - 0.27f); // 홈 깊이 약 0.14
            }
            return Mathf.Clamp01(d / aa + 0.5f);
        });
        made[chambers] = tex;
        return tex;
    }

    /// <summary>가장자리가 매끈한 흰 원</summary>
    public static Texture2D Disc => _disc ? _disc : _disc = Picture(64, p => Mathf.Clamp01((1f - p.magnitude) * 32f));

    /// <summary>크게 그리거나 기울여도 가장자리가 매끈한 흰 원</summary>
    public static Texture2D WideDisc => _wideDisc ? _wideDisc : _wideDisc = Picture(256, p => Mathf.Clamp01((1f - p.magnitude) * 42f));

    /// <summary>흰 고리 (두께 약 12%)</summary>
    public static Texture2D Ring => _ring ? _ring : _ring = Picture(96, p => Mathf.Clamp01((0.12f - Mathf.Abs(p.magnitude - 0.88f)) * 48f));

    /// <summary>모서리가 다섯인 별 (흰색). 기절 게이지의 표시</summary>
    public static Texture2D Star => _star ? _star : _star = Picture(96, p =>
    {
        // 한 갈래의 반쪽으로 접어서, 바깥 꼭짓점과 안쪽 꼭짓점을 잇는 변의 안쪽인지 봄
        float step = Mathf.PI / 5f, a = Mathf.Abs(Mathf.Repeat(Mathf.Atan2(p.x, p.y) + step, step * 2f) - step);
        var q = new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * p.magnitude;
        Vector2 tip = new Vector2(0f, 0.96f), edge = new Vector2(Mathf.Sin(step), Mathf.Cos(step)) * 0.46f - tip;
        float inside = ((q.x - tip.x) * edge.y - (q.y - tip.y) * edge.x) / edge.magnitude;
        return Mathf.Clamp01(inside * 40f + 0.5f);
    });

    /// <summary>위쪽을 가리키는 세모 (흰색)</summary>
    static Texture2D Arrow => _arrow ? _arrow : _arrow = Picture(64, p =>
        Mathf.Clamp01(Mathf.Min((0.8f - p.y - Mathf.Abs(p.x) * 1.5f) * 0.55f, p.y + 0.6f) * 28f));

    /// <summary>락온 표시: 상하좌우에서 가운데로 뾰족해지는 쐐기 네 개 (흰색)</summary>
    public static Texture2D LockMark => _lockMark ? _lockMark : _lockMark = Picture(128, p => LockWedge(p, 0f));

    /// <summary>락온 표시의 테두리 (LockMark 뒤에 먹색으로 깖)</summary>
    public static Texture2D LockEdge => _lockEdge ? _lockEdge : _lockEdge = Picture(128, p => LockWedge(p, 0.055f));

    static float LockWedge(Vector2 p, float grow)
    {
        float along = Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.y)), across = Mathf.Min(Mathf.Abs(p.x), Mathf.Abs(p.y));
        // 바깥(0.86)에서 가장 넓고 안쪽(0.42)에서 뾰족함
        float side = ((along - 0.42f) * 0.3f - across) * 0.96f, end = 0.86f - along;
        return Mathf.Clamp01((Mathf.Min(side, end) + grow) * 40f);
    }

    static readonly Texture2D[] _suits = new Texture2D[4];
    static readonly Texture2D[] _elements = new Texture2D[System.Enum.GetValues(typeof(Element)).Length];

    /// <summary>카드 무늬 그림을 미리 만들어 둠. OnGUI 안에서 만들면 그리던 화면 상태가 바뀌므로 시작할 때 부름</summary>
    public static void PrepareSuits()
    {
        for (int i = 0; i < _suits.Length; i++)
            if (!_suits[i]) _suits[i] = PaperCanvas.BakeSuit((PaperCanvas.Suit)i);
        for (int i = 0; i < _elements.Length; i++)
            if (!_elements[i]) _elements[i] = PaperCanvas.BakeElement((Element)i);
    }

    /// <summary>카드 무늬의 흰 그림 (월드에 놓는 카드가 재질로 씀)</summary>
    public static Texture2D SuitPicture(PaperCanvas.Suit suit)
    {
        PrepareSuits();
        return _suits[(int)suit];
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

    /// <summary>밑에서부터 share(0~1)만큼만 찬 카드 무늬</summary>
    public static void DrawSuitPart(PaperCanvas.Suit suit, Vector2 centre, float size, Color color, float share)
    {
        var picture = _suits[(int)suit];
        if (!picture || share <= 0f || color.a <= 0f || Event.current.type != EventType.Repaint) return;
        // 그림 안에서 무늬가 실제로 차지하는 위아래 (가운데 0, 크기 1)
        float top = suit == PaperCanvas.Suit.Heart ? -0.36f : -0.6f, bottom = suit == PaperCanvas.Suit.Heart ? 0.55f : 0.53f;
        const float m = PaperCanvas.SuitMargin * 0.5f;
        float from = Mathf.Lerp(bottom, top, Mathf.Clamp01(share));
        var old = GUI.color;
        GUI.color = color;
        GUI.DrawTextureWithTexCoords(new Rect(centre.x - size * m, centre.y + size * from, size * m * 2f, size * (m - from)), picture,
            new Rect(0f, 0f, 1f, (m - from) / (m * 2f)));
        GUI.color = old;
    }

    /// <summary>속성 무늬</summary>
    public static void DrawElement(Element element, Vector2 centre, float size, Color color)
    {
        var picture = _elements[(int)element];
        float half = size * PaperCanvas.SuitMargin * 0.5f;
        if (picture) Draw(new Rect(centre.x - half, centre.y - half, half * 2f, half * 2f), picture, color);
    }

    // ───────────────────────── 트럼프 카드 (HUD) ─────────────────────────

    const float CardRatio = 0.72f, CardMargin = 1.06f;
    static Texture2D _playingCard;

    /// <summary>기울여도 가장자리가 매끈한 카드 한 장 (흰색). 높이 2, 폭 2 × CardRatio</summary>
    static Texture2D PlayingCardFace => _playingCard ? _playingCard : _playingCard = Picture(256, p =>
    {
        const float r = 0.17f;
        var q = new Vector2(Mathf.Abs(p.x) * CardRatio, Mathf.Abs(p.y)) * CardMargin - new Vector2(CardRatio - r, 1f - r);
        float d = new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f)).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - r;
        return Mathf.Clamp01(0.5f - d * 100f);
    });

    /// <summary>
    /// 기울어진 트럼프 카드의 판. 돌려준 뒤에는 카드와 같이 기울어진 채로 그려지므로, 다 그리면 GUI.matrix를 되돌려야 함.
    /// turn은 뒤집히는 중의 폭 비율 (1 = 정면, 0 = 옆면)
    /// </summary>
    public static void PlayingCard(Vector2 centre, float height, float angle, float turn, Color face, Color edge, Color shadow, float scale)
    {
        GUIUtility.RotateAroundPivot(angle, centre);
        if (turn < 1f) GUIUtility.ScaleAroundPivot(new Vector2(Mathf.Max(0.02f, turn), 1f), centre);
        Sheet(centre + new Vector2(4f, 5f) * scale, height + 3f * scale, shadow);
        Sheet(centre, height + 4f * scale, edge);
        Sheet(centre, height, face);

        static void Sheet(Vector2 at, float h, Color color)
        {
            float w = h * CardRatio * CardMargin;
            h *= CardMargin;
            Draw(new Rect(at.x - w * 0.5f, at.y - h * 0.5f, w, h), PlayingCardFace, color);
        }
    }

    /// <summary>키 하나 (둥근 네모에 글자). 이름이 길면 왼쪽으로 길어져 오른쪽 끝이 그대로임 (centre는 한 글자일 때의 가운데)</summary>
    public static void KeyCap(Vector2 centre, string key, bool on, float scale, float alpha = 1f)
    {
        float width = Mathf.Max(22f, Width(key, Style(KeyFace(key), 14f * scale)) / scale + 8f);
        centre.x -= (width - 22f) * 0.5f * scale;
        var rect = new Rect(centre.x - width * 0.5f * scale, centre.y - 11f * scale, width * scale, 22f * scale);
        Card(Grow(rect, 1.5f * scale), Fade(on ? Ink : Muted, alpha), 6f * scale);
        Card(rect, Fade(on ? Text : Ink, alpha), 5f * scale);
        Label(rect, key, Style(KeyFace(key), 14f * scale, TextAnchor.MiddleCenter), Fade(on ? Ink : Muted, alpha), 0f);
    }

    /// <summary>게임 속 자리에 띄우는 "지금 이 키" 표시: 진홍 마름모에 누를 키</summary>
    public static void KeyMark(Vector2 at, string key, float scale)
    {
        Diamond(at, 48f * scale, Ink);
        Diamond(at, 42f * scale, Text);
        Diamond(at, 38f * scale, Hot);
        Label(new Rect(at.x - 30f * scale, at.y - 30f * scale, 60f * scale, 60f * scale), key,
            Style(KeyFace(key), FitSize(key, KeyFace(key), 28f * scale, 36f * scale), TextAnchor.MiddleCenter), Color.white, 0.5f, 1.5f * scale);
    }

    /// <summary>카드 귀퉁이의 키 이름. 길면 카드 안쪽으로 늘어나고, 그래도 넘치면 줄어듦</summary>
    public static void KeyCorner(Rect rect, string key, float size, Color color)
    {
        var face = KeyFace(key);
        bool wide = Width(key, Style(face, size)) > rect.width;
        if (wide) rect = new Rect(rect.x + rect.width * 0.22f, rect.y, rect.width * 1.9f, rect.height);
        Label(rect, key, Style(face, FitSize(key, face, size, rect.width), wide ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter), color, 0f);
    }

    // ───────────────────────── 못 쓸 때의 반응 ─────────────────────────

    const float DenyTime = 0.45f;

    /// <summary>막힌 시각(unscaledTime)부터 두 번 붉게 깜빡이는 정도 (0~1)</summary>
    public static float DenyFlash(float at)
    {
        float k = (Time.unscaledTime - at) / DenyTime;
        return k < 0f || k >= 1f ? 0f : 0.5f + 0.5f * Mathf.Cos(k * Mathf.PI * 3f);
    }

    /// <summary>막힌 시각부터 좌우로 흔들리는 거리 (픽셀)</summary>
    public static float DenyShake(float at, float scale)
    {
        float left = 1f - (Time.unscaledTime - at) / DenyTime;
        return left <= 0f || left > 1f ? 0f : 6f * scale * left * left * Mathf.Sin((1f - left) * 34f);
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
