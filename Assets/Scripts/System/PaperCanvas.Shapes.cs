using System.Collections.Generic;
using UnityEngine;

/// <summary>실린더 메뉴가 쓰는 그림과 이펙트: 카드 무늬, 오려 만든 제목 글자, 탄, 실린더, 선 · 불꽃 · 트럼프 카드</summary>
public sealed partial class PaperCanvas
{
    // 리볼버 텍스처에서 가져온 색
    public static readonly Color32 Crimson = new Color32(205, 61, 103, 255);
    public static readonly Color32 Wine = new Color32(140, 43, 71, 255);
    public static readonly Color32 WineDark = new Color32(116, 35, 59, 255);
    public static readonly Color32 Deep = new Color32(90, 26, 46, 255);
    public static readonly Color32 Pink = new Color32(255, 132, 168, 255);
    public static readonly Color32 Hot = new Color32(242, 51, 99, 255);
    public static readonly Color32 Red = new Color32(255, 0, 64, 255);
    public static readonly Color32 Hollow = new Color32(38, 12, 21, 255); // 빈 약실 속
    public static readonly Color32 Ink = new Color32(11, 8, 10, 255);
    public static readonly Color32 White = new Color32(255, 255, 255, 255);
    static readonly Color32 CaseShade = new Color32(243, 201, 213, 255);
    static readonly Color32 NoseShine = new Color32(74, 58, 64, 255);

    /// <summary>씨앗마다 늘 같은 0~1 값 (그림이 프레임마다 떨리지 않게)</summary>
    public static float Rnd(float seed)
    {
        double x = System.Math.Sin(seed * 127.1 + 11.7) * 43758.5453;
        return (float)(x - System.Math.Floor(x));
    }

    public static float OutCubic(float t) => 1f - (1f - t) * (1f - t) * (1f - t);
    public static float OutQuart(float t) => 1f - (1f - t) * (1f - t) * (1f - t) * (1f - t);
    public static float InCubic(float t) => t * t * t;
    /// <summary>목표를 지나쳤다가 돌아옴</summary>
    public static float OutBack(float t, float s) => 1f + (s + 1f) * (t - 1f) * (t - 1f) * (t - 1f) + s * (t - 1f) * (t - 1f);
    /// <summary>t가 a~b를 지나는 동안 0 → 1</summary>
    public static float Seg(float t, float a, float b) => Mathf.Clamp01((t - a) / (b - a));

    static float Cos(float a) => Mathf.Cos(a);
    static float Sin(float a) => Mathf.Sin(a);

    // ───────────────────────── 제목 글자 ─────────────────────────

    // 손으로 놓은 다각형 (글자마다 100×120 칸). 첫 줄이 바깥, 나머지는 구멍
    static readonly Dictionary<char, float[][]> Letters = new Dictionary<char, float[][]>
    {
        ['3'] = new[] { new float[] { 6,2, 76,0, 97,22, 95,46, 82,59, 98,74, 96,98, 74,120, 2,117, 4,90, 58,92, 66,82, 58,71, 28,70, 29,48, 56,48, 64,38, 56,28, 5,29 } },
        ['D'] = new[] { new float[] { 0,2, 62,0, 100,30, 98,92, 64,120, 2,118 }, new float[] { 30,28, 54,27, 70,42, 69,80, 54,93, 31,92 } },
        ['B'] = new[] { new float[] { 0,0, 66,2, 94,24, 92,46, 78,58, 98,74, 96,100, 70,120, 2,118 }, new float[] { 30,24, 56,25, 64,35, 56,46, 31,46 }, new float[] { 30,70, 58,70, 67,82, 58,94, 31,94 } },
        ['O'] = new[] { new float[] { 28,0, 74,2, 100,30, 98,90, 70,120, 26,118, 0,88, 2,28 }, new float[] { 50,24, 72,60, 49,97, 29,59 } },
        ['S'] = new[] { new float[] { 24,0, 92,3, 90,30, 40,28, 32,36, 38,46, 78,48, 99,66, 96,98, 72,120, 4,117, 6,90, 58,91, 66,82, 58,73, 20,70, 0,52, 2,22 } },
        ['R'] = new[] { new float[] { 0,0, 68,2, 96,26, 94,54, 76,68, 102,118, 68,120, 46,76, 31,76, 32,119, 2,118 }, new float[] { 30,26, 56,27, 65,38, 56,50, 31,50 } },
        ['U'] = new[] { new float[] { 0,2, 31,0, 32,78, 42,92, 58,92, 68,78, 67,1, 98,0, 99,90, 74,120, 26,119, 1,92 } },
        ['H'] = new[] { new float[] { 0,0, 31,2, 31,44, 67,45, 66,1, 98,0, 99,119, 68,118, 68,74, 32,73, 31,120, 1,118 } },
        // 결과 화면의 등급 (S · A · B · C)
        ['A'] = new[] { new float[] { 0,120, 36,0, 66,0, 102,120, 70,120, 63,96, 39,96, 32,120 }, new float[] { 45,72, 58,72, 51,44 } },
        ['C'] = new[] { new float[] { 28,0, 96,2, 94,30, 44,30, 32,42, 32,78, 44,90, 96,90, 98,118, 26,120, 0,92, 0,28 } },
    };

    static readonly Dictionary<char, List<Vector2>> _letterQuads = new Dictionary<char, List<Vector2>>();

    /// <summary>글자를 가로로 얇게 썰어 사다리꼴 묶음으로 (구멍이 있어도 됨). 꼭짓점 4개씩</summary>
    static List<Vector2> LetterQuads(char ch)
    {
        if (_letterQuads.TryGetValue(ch, out var quads)) return quads;
        quads = new List<Vector2>();
        var levels = new SortedSet<float>();
        foreach (var loop in Letters[ch])
            for (int i = 1; i < loop.Length; i += 2) levels.Add(loop[i]);
        var ys = new List<float>(levels);
        var cuts = new List<Vector2>(); // x: 위쪽 가로 자리, y: 아래쪽 가로 자리
        for (int k = 0; k + 1 < ys.Count; k++)
        {
            float top = ys[k], bottom = ys[k + 1], middle = (top + bottom) * 0.5f;
            cuts.Clear();
            foreach (var loop in Letters[ch])
                for (int i = 0; i < loop.Length; i += 2)
                {
                    int j = (i + 2) % loop.Length;
                    float ax = loop[i], ay = loop[i + 1], bx = loop[j], by = loop[j + 1];
                    if (ay > middle == by > middle) continue;
                    float slope = (bx - ax) / (by - ay);
                    cuts.Add(new Vector2(ax + (top - ay) * slope, ax + (bottom - ay) * slope));
                }
            cuts.Sort((p, q) => (p.x + p.y).CompareTo(q.x + q.y));
            float lap = 0.3f; // 조각 사이에 실금이 보이지 않게 조금 겹침
            for (int i = 0; i + 1 < cuts.Count; i += 2)
            {
                quads.Add(new Vector2(cuts[i].x, top));
                quads.Add(new Vector2(cuts[i + 1].x, top));
                quads.Add(new Vector2(cuts[i + 1].y, bottom + lap));
                quads.Add(new Vector2(cuts[i].y, bottom + lap));
            }
        }
        _letterQuads[ch] = quads;
        return quads;
    }

    /// <summary>오려 붙인 제목. 글자마다 조금씩 기울고 어긋남</summary>
    public void Word(string text, float x, float y, float h, Color32 color, Color32 oColor, float seed)
    {
        float u = h / 120f;
        for (int i = 0; i < text.Length; i++)
        {
            char ch = text[i];
            if (ch == ' ') { x += 46f * u; continue; }
            Save();
            Translate(x + 50f * u, y + 60f * u + (Rnd(seed + i + 40) - 0.5f) * 9f * u);
            Rotate((Rnd(seed + i) - 0.5f) * 0.09f);
            Scale(u, u);
            Translate(-50f, -60f);
            var quads = LetterQuads(ch);
            var tint = Faded(ch == 'O' ? oColor : color);
            Use(Pass.Ink, _ink);
            for (int q = 0; q < quads.Count; q += 4)
                Quad(Vertex(quads[q].x, quads[q].y, tint), Vertex(quads[q + 1].x, quads[q + 1].y, tint),
                    Vertex(quads[q + 2].x, quads[q + 2].y, tint), Vertex(quads[q + 3].x, quads[q + 3].y, tint));
            Restore();
            x += 109f * u;
        }
    }

    // ───────────────────────── 카드 무늬 ─────────────────────────

    public enum Suit { Spade, Heart, Club, Diamond }

    /// <summary>카드 무늬. C의 총에 새겨진 모양처럼 끝이 길고 발이 떨어져 있음</summary>
    public void DrawSuit(Suit suit, float x, float y, float size, Color32 color)
    {
        Save();
        Translate(x, y);
        Scale(size / 100f, size / 100f);
        if (suit == Suit.Diamond)
        {
            Path();
            To(0f, -56f);
            Curve(14f, -20f, 42f, 0f);
            Curve(14f, 20f, 0f, 56f);
            Curve(-14f, 20f, -42f, 0f);
            Curve(-14f, -20f, 0f, -56f);
            FillFrom(0f, 0f, color);
        }
        else if (suit == Suit.Club)
        {
            Disc(0f, -28f, 21f, color);
            Disc(-23f, 6f, 21f, color);
            Disc(23f, 6f, 21f, color);
            Box(-9f, -22f, 18f, 30f, color);
        }
        else
        {
            float f = suit == Suit.Heart ? -1f : 1f, o = suit == Suit.Heart ? 0f : -6f;
            float Y(float v) => f * (v + o);
            Path();
            To(0f, Y(-54f));
            Curve(8f, Y(-26f), 42f, Y(-12f), 42f, Y(14f));
            Curve(42f, Y(38f), 12f, Y(42f), 0f, Y(20f));
            Curve(-12f, Y(42f), -42f, Y(38f), -42f, Y(14f));
            Curve(-42f, Y(-12f), -8f, Y(-26f), 0f, Y(-54f));
            FillFrom(0f, Y(8f), color);
        }
        if (suit == Suit.Spade || suit == Suit.Club)
        {
            Path();
            To(0f, 16f);
            Curve(3f, 42f, 20f, 52f);
            To(-20f, 52f);
            Curve(-3f, 42f, 0f, 16f);
            FillFrom(0f, 48f, color);
        }
        Restore();
    }

    // ───────────────────────── 탄 ─────────────────────────

    public struct Shell
    {
        public string name;
        public Suit suit;
        public bool red;
    }

    /// <summary>
    /// 옆에서 본 탄. (x, y)는 탄피 뒤쪽 가운데. turn 0 = 옆모습, 1 = 뒤에서 본 모습.
    /// spent면 쏘고 난 빈 탄피, silhouette를 주면 그 색의 그림자만.
    /// </summary>
    public void Bullet(float x, float y, float h, float length, float rotation, float turn, in Shell round, bool spent = false, Color32? silhouette = null)
    {
        float angle = turn * Mathf.PI * 0.5f, l = length * Cos(angle), edge = h * 0.5f * Sin(angle), hb = h * 0.94f;
        bool shadow = silhouette.HasValue;
        Color32 body = silhouette ?? White, shade = silhouette ?? CaseShade, nose = silhouette ?? Ink, shine = silhouette ?? NoseShine;
        Save();
        Translate(x, y);
        Rotate(rotation);
        if (l > 1f)
        {
            float cs = l * 0.72f;
            if (!spent)
            {
                Path();
                To(cs - 2f, -hb * 0.45f);
                Curve(cs + l * 0.14f, -hb * 0.45f, l - 2f, -hb * 0.3f, l, -hb * 0.13f);
                To(l, hb * 0.13f);
                Curve(l - 2f, hb * 0.3f, cs + l * 0.14f, hb * 0.45f, cs - 2f, hb * 0.45f);
                Fill(nose);
                Path();
                To(cs, -hb * 0.33f);
                Curve(cs + l * 0.15f, -hb * 0.33f, cs + l * 0.2f, -hb * 0.2f);
                To(cs, -hb * 0.2f);
                Fill(shine);
                Box(0f, -hb * 0.5f, cs, hb, body);
            }
            else
            {
                Disc(cs - 2f, 0f, h * 0.13f, hb * 0.47f, silhouette ?? Deep);
                Path(); // 찢어진 입구
                To(0f, -hb * 0.5f);
                To(cs - 6f, -hb * 0.5f);
                To(cs - 1f, -hb * 0.2f);
                To(cs - 9f, 0f);
                To(cs, hb * 0.22f);
                To(cs - 5f, hb * 0.5f);
                To(0f, hb * 0.5f);
                FillFrom(4f, 0f, body);
            }
            if (edge > 0.01f) Disc(0f, 0f, edge, hb * 0.5f, body);
            Box(0f, hb * 0.3f, cs - (spent ? 6f : 0f), hb * 0.2f, shade);
            if (!spent) Box(cs - l * 0.05f, -hb * 0.5f, 3f, hb, shade);
            if (turn < 0.04f)
            {
                Round(-h * 0.17f, -h * 0.5f, h * 0.14f, h, 3f, body);
                Box(-h * 0.05f, -hb * 0.4f, h * 0.06f, hb * 0.8f, body);
            }
            float words = 1f - Mathf.Clamp01(turn * 3f);
            if (words > 0f && !shadow)
            {
                float keep = Alpha;
                Alpha *= words;
                DrawSuit(round.suit, length * 0.1f, -h * 0.02f, h * 0.46f, round.red ? Red : Ink);
                Text(round.name, length * 0.19f, -h * 0.03f, h * 0.4f, Ink);
                Alpha = keep;
            }
        }
        Restore();
        if (turn > 0.04f && !shadow) CaseHead(x, y, h * 0.5f, Sin(angle), round);
    }

    /// <summary>약실에 꽂힌 탄을 뒤에서 본 모습. squash로 가로를 눌러 돌아가는 중간 모습을 만듦</summary>
    public void CaseHead(float x, float y, float r, float squash, in Shell round)
    {
        Save();
        Translate(x, y);
        Scale(Mathf.Max(squash, 0.02f), 1f);
        Disc(0f, 0f, r, White);
        Ring(0f, 0f, r * 0.83f, r * 0.07f, Crimson);
        Disc(0f, 0f, r * 0.52f, round.red ? Red : Ink);
        DrawSuit(round.suit, 0f, 0f, r * 0.62f, White);
        Restore();
    }

    // ───────────────────────── 실린더 ─────────────────────────

    public const float Orbit = UiTheme.ChamberOrbit, Chamber = UiTheme.ChamberRadius;

    static Vector2[] _outline;

    /// <summary>약실 사이마다 홈이 팬 실린더 테두리 (반지름 1, 1도마다)</summary>
    static Vector2[] Outline
    {
        get
        {
            if (_outline != null) return _outline;
            _outline = new Vector2[360];
            for (int d = 0; d < 360; d++)
            {
                float m = (d % 60 - 30) * Mathf.Deg2Rad, r = 1f, q = 0.27f * 0.27f - 1.1f * 1.1f * Sin(m) * Sin(m);
                if (q > 0f) r = Mathf.Min(1f, 1.1f * Cos(m) - Mathf.Sqrt(q));
                float a = d * Mathf.Deg2Rad;
                _outline[d] = new Vector2(Sin(a) * r, -Cos(a) * r);
            }
            return _outline;
        }
    }

    /// <summary>약실 가운데. degrees는 맨 위가 0, 시계 방향</summary>
    public static Vector2 HoleAt(float cx, float cy, float radius, float degrees)
    {
        float a = degrees * Mathf.Deg2Rad;
        return new Vector2(cx + Sin(a) * radius * Orbit, cy - Cos(a) * radius * Orbit);
    }

    public void CylinderDisc(float cx, float cy, float radius, float degrees, Color32 color)
    {
        float c = Cos(degrees * Mathf.Deg2Rad), s = Sin(degrees * Mathf.Deg2Rad);
        Path();
        foreach (var p in Outline) To(cx + (p.x * c - p.y * s) * radius, cy + (p.x * s + p.y * c) * radius);
        FillFrom(cx, cy, color);
    }

    /// <summary>실린더 가운데의 톱니 별</summary>
    public void Ratchet(float cx, float cy, float radius, float degrees, Color32 star, Color32 pip)
    {
        Save();
        Translate(cx, cy);
        Rotate(degrees * Mathf.Deg2Rad);
        Path();
        for (int i = 0; i < 12; i++)
        {
            float r = radius * (i % 2 == 1 ? 0.17f : 0.27f), t = (i * 30f + (i % 2 == 1 ? 6f : 0f)) * Mathf.Deg2Rad;
            To(Sin(t) * r, -Cos(t) * r);
        }
        FillFrom(0f, 0f, star);
        DrawSuit(Suit.Diamond, 0f, 0f, radius * 0.2f, pip);
        Restore();
    }

    /// <summary>약실. 안을 inside로 채우고, 안쪽 벽의 두께를 wall 색의 초승달 모양으로 남김</summary>
    public void Bore(float x, float y, float r, Color32 inside, Color32 wall, Color32 lip)
    {
        Disc(x, y, r, wall);
        // 조금 어긋난 원과 겹치는 곳만 다시 칠함
        const float ox = 13f, oy = 10f;
        float mx = x + ox * 0.5f, my = y + oy * 0.5f;
        Path();
        for (int i = 0; i < 96; i++)
        {
            float a = Tau * i / 96f, dx = Cos(a), dy = Sin(a);
            float d = Mathf.Min(Reach(ox * 0.5f, oy * 0.5f, dx, dy, r), Reach(-ox * 0.5f, -oy * 0.5f, dx, dy, r));
            To(mx + dx * d, my + dy * d);
        }
        FillFrom(mx, my, inside);
        Ring(x, y, r + 4f, 5f, lip);
    }

    /// <summary>원 안의 점 (px, py)에서 (dx, dy) 쪽으로 원 테두리까지의 거리</summary>
    static float Reach(float px, float py, float dx, float dy, float r)
    {
        float b = px * dx + py * dy;
        return -b + Mathf.Sqrt(Mathf.Max(0f, b * b - (px * px + py * py - r * r)));
    }

    // ───────────────────────── 잉크 선 ─────────────────────────
    // 한쪽 끝이 가늘게 시작해 70%쯤에서 가장 굵고 빠르게 뾰족해지는 붓 자국

    static float Nib(float u) => Mathf.Pow(Mathf.Max(0f, Sin(Mathf.PI * Mathf.Pow(u, 1.7f))), 0.8f);

    public void Line(float x0, float y0, float x1, float y1, float width, Color32 color, float seed)
    {
        float dx = x1 - x0, dy = y1 - y0, l = Mathf.Sqrt(dx * dx + dy * dy);
        if (l < 0.5f) return;
        dx /= l;
        dy /= l;
        const int n = 8;
        for (int i = 0; i <= n; i++)
        {
            float u = i / (float)n, q = width * 0.5f * Nib(u) * (0.82f + 0.36f * Rnd(seed + i * 3)), x = Mathf.Lerp(x0, x1, u), y = Mathf.Lerp(y0, y1, u);
            _left[i] = new Vector2(x - dy * q, y + dx * q);
            _right[i] = new Vector2(x + dy * q * 0.8f, y - dx * q * 0.8f);
        }
        FillStrip(n + 1, color);
    }

    public void ArcLine(float cx, float cy, float r, float from, float to, float width, Color32 color, float seed)
    {
        const int n = 18;
        for (int i = 0; i <= n; i++)
        {
            float u = i / (float)n, a = Mathf.Lerp(from, to, u), q = width * 0.5f * Nib(u) * (0.82f + 0.36f * Rnd(seed + i * 3));
            _left[i] = new Vector2(cx + Cos(a) * (r + q), cy + Sin(a) * (r + q));
            _right[i] = new Vector2(cx + Cos(a) * (r - q * 0.8f), cy + Sin(a) * (r - q * 0.8f));
        }
        FillStrip(n + 1, color);
    }

    // ───────────────────────── 이펙트 ─────────────────────────
    // p나 t는 그 이펙트가 시작된 뒤 지난 정도. 범위를 벗어나면 아무것도 안 그림

    /// <summary>한 점에서 사방으로 튀는 짧은 선</summary>
    public void Ticks(float x, float y, float from, float to, int count, float p, float width, Color32[] colors, float seed, float start = 0f, float span = Tau)
    {
        if (p <= 0f || p >= 1f) return;
        float e = OutCubic(p);
        for (int i = 0; i < count; i++)
        {
            float a = start + span * (i + 0.2f + 0.6f * Rnd(seed + i)) / count, k = 0.55f + 0.75f * Rnd(seed + i + 20);
            float b = Mathf.Lerp(from, to, e * k + (1f - k) * 0.2f), l = (to - from) * 0.62f * k * (1f - p), c = Cos(a), s = Sin(a);
            Line(x + c * (b - l * 0.2f), y + s * (b - l * 0.2f), x + c * (b + l), y + s * (b + l), width * k * (1f - p * 0.6f), colors[i % colors.Length], seed + i);
        }
    }

    /// <summary>끊어진 충격 고리</summary>
    public void Shock(float x, float y, float from, float to, float p, float width, Color32[] colors, float seed)
    {
        if (p <= 0f || p >= 1f) return;
        float r = Mathf.Lerp(from, to, OutQuart(p)), w = width * Mathf.Pow(1f - p, 1.2f);
        for (int i = 0; i < 6; i++)
        {
            float a = Tau * (i + Rnd(seed + i) * 0.5f) / 6f, l = (0.45f + 0.5f * Rnd(seed + i + 9)) * (1f - p * 0.45f);
            ArcLine(x, y, r * (1f + 0.05f * Rnd(seed + i + 4)), a, a + l, w * (0.6f + 0.8f * Rnd(seed + i + 14)), colors[i % colors.Length], seed + i);
        }
    }

    /// <summary>(x, y)를 가리키는 집중선</summary>
    public void Focus(float x, float y, float r, int count, float amount, Color32 color, float seed)
    {
        if (amount <= 0f) return;
        for (int i = 0; i < count; i++)
        {
            float a = Tau * (i + Rnd(seed + i) * 0.9f) / count, near = r * (1f + 1.5f * (1f - amount) + Rnd(seed + i + 40) * 0.9f);
            float half = (0.005f + 0.021f * Rnd(seed + i + 70)) * amount;
            Path();
            To(x + Cos(a) * near, y + Sin(a) * near);
            To(x + Cos(a - half) * 1900f, y + Sin(a - half) * 1900f);
            To(x + Cos(a + half) * 1900f, y + Sin(a + half) * 1900f);
            Fill(color);
        }
    }

    /// <summary>들쭉날쭉한 별 모양 섬광</summary>
    public void Burst(float x, float y, float r, int points, float seed, Color32 color, float inner)
    {
        Path();
        for (int i = 0; i < points * 2; i++)
        {
            float a = (i + Rnd(seed + i) * 0.5f) / (points * 2f) * Tau;
            float q = r * (i % 2 == 1 ? inner * (0.8f + 0.4f * Rnd(seed + i + 7)) : 0.75f + 0.5f * Rnd(seed + i + 50));
            To(x + Cos(a) * q, y + Sin(a) * q);
        }
        FillFrom(x, y, color);
    }

    /// <summary>끝이 휘어진 불꽃 혀: 긴 것 몇 개와 짧은 것 여럿</summary>
    public void Tongues(float x, float y, float r, int count, float width, float seed, Color32 color)
    {
        if (width <= 0.01f) return;
        for (int i = 0; i < count; i++)
        {
            float a = Tau * (i + Rnd(seed + i) * 0.7f) / count, l = r * (i % 4 == 0 ? 1.35f : 0.55f + 0.45f * Rnd(seed + i + 11));
            float w = r * (0.2f + 0.12f * Rnd(seed + i + 21)) * width, c = Cos(a), s = Sin(a), hook = (Rnd(seed + i + 31) - 0.5f) * w * 2.2f;
            Vector2 P(float u, float v) => new Vector2(x + c * u - s * v, y + s * u + c * v);
            _left[0] = P(0f, -w * 0.7f);
            _right[0] = P(0f, w * 0.7f);
            _left[1] = P(l * 0.3f, -w);
            _right[1] = P(l * 0.28f, w);
            _left[2] = P(l * 0.62f, -w * 0.62f + hook * 0.3f);
            _right[2] = P(l * 0.55f, w * 0.66f + hook * 0.2f);
            _left[3] = P(l * 0.84f, -w * 0.2f + hook * 0.7f);
            _right[3] = P(l * 0.8f, w * 0.3f + hook * 0.5f);
            _left[4] = _right[4] = P(l, hook);
            FillStrip(5, color);
        }
    }

    /// <summary>오려 낸 연기 덩이</summary>
    public void Puff(float x, float y, float r, float seed, Color32 color)
    {
        if (r <= 1f) return;
        Path();
        for (int i = 0; i < 28; i++)
        {
            float a = Tau * i / 28f, q = r * (0.82f + 0.2f * Mathf.Abs(Sin(a * 2.5f + seed)));
            To(x + Cos(a) * q, y + Sin(a) * q);
        }
        FillFrom(x, y, color);
    }

    /// <summary>날아가며 떨어지는 불티. 시간이 지나면 뒤쪽 색으로 식음</summary>
    public void Sparks(float x, float y, float t, int count, float seed, float speed, float life, Color32[] colors, float gravity)
    {
        for (int i = 0; i < count; i++)
        {
            float p = t / (life * (0.5f + 0.7f * Rnd(seed + i)));
            if (p <= 0f || p >= 1f) continue;
            float a = Tau * (i + Rnd(seed + i + 5)) / count, v = speed * (0.35f + 0.9f * Rnd(seed + i + 15));
            float now = v * (1f - Mathf.Exp(-5f * t)) / 5f, before = v * (1f - Mathf.Exp(-5f * Mathf.Max(0f, t - 0.05f * (1f - p * 0.5f)))) / 5f;
            float drop = gravity * t * t * 0.5f, c = Cos(a), s = Sin(a);
            Line(x + c * before, y + s * before + drop, x + c * now, y + s * now + drop, (5f + 7f * Rnd(seed + i + 25)) * (1f - p * 0.7f),
                colors[Mathf.Min(colors.Length - 1, (int)(p * colors.Length))], seed + i);
        }
    }

    /// <summary>탄이 꽂힐 때 튀는 종이 조각</summary>
    public void Chips(float x, float y, float t, int count, float seed, Color32[] colors, float speed)
    {
        if (t < 0f || t > 0.45f) return;
        float e = OutCubic(Mathf.Clamp01(t / 0.38f)), f = 1f - Mathf.Pow(Mathf.Clamp01(t / 0.45f), 2f);
        for (int i = 0; i < count; i++)
        {
            float a = (i + Rnd(seed + i)) / count * Tau, d = speed * (0.35f + 0.65f * Rnd(seed + i + 30)) * e * 0.42f, l = (16f + 26f * Rnd(seed + i + 60)) * f;
            Save();
            Translate(x + Cos(a) * d, y + Sin(a) * d + t * t * 260f);
            Rotate(a);
            Path();
            To(-l, 0f);
            To(0f, -4.5f * f);
            To(l * 0.6f, 0f);
            To(0f, 3f * f);
            Fill(colors[i % colors.Length]);
            Restore();
        }
    }

    /// <summary>약실에서 뻗어 나가는 금</summary>
    public void Cracks(float x, float y, float from, float length, float p, Color32 color, float seed)
    {
        if (p <= 0f) return;
        for (int i = 0; i < 8; i++)
        {
            float a = Tau * (i + Rnd(seed + i) * 0.6f) / 8f, l = length * (0.45f + 0.75f * Rnd(seed + i + 8)) * p, c = Cos(a), s = Sin(a);
            for (int j = 0; j <= 6; j++)
            {
                float u = j / 6f, d = from + l * u, z = j > 0 ? (j % 2 == 1 ? 1f : -1f) * l * 0.035f * (0.6f + Rnd(seed + i * 7 + j)) : 0f;
                float w = 9f * (1f - u) * (0.7f + 0.5f * Rnd(seed + j + i)) * 0.5f;
                _left[j] = new Vector2(x + c * d - s * (z - w), y + s * d + c * (z - w));
                _right[j] = new Vector2(x + c * d - s * (z + w), y + s * d + c * (z + w));
            }
            FillStrip(7, color);
        }
    }

    /// <summary>약실에서 쏟아져 뒤집히며 날아가는 트럼프 카드</summary>
    public void Cards(float x, float y, float t, int count, float seed, float start = 0f, float hurry = 1f)
    {
        for (int i = 0; i < count; i++)
        {
            float now = t - 0.015f * i, p = now / ((0.75f + 0.5f * Rnd(seed + i)) / hurry);
            if (p <= 0f || p >= 1f) continue;
            float a = Tau * (i + 0.7f * Rnd(seed + i + 3)) / count, v = 1150f + 900f * Rnd(seed + i + 13);
            float d = start + v * hurry * (1f - Mathf.Exp(-3.2f * now)) / 3.2f, size = Mathf.Lerp(0.35f, 1.5f + 0.7f * Rnd(seed + i + 23), OutCubic(p));
            float flip = Cos(now * (7f + 6f * Rnd(seed + i + 43)) + i);
            Save();
            Translate(x + Cos(a) * d, y + Sin(a) * d * 0.85f + 520f * now * now);
            Rotate((Rnd(seed + i + 33) - 0.5f) * 16f * now + Rnd(seed + i) * 6f);
            Scale(size * Mathf.Max(0.06f, Mathf.Abs(flip)), size);
            Round(-33f, -45f, 74f, 100f, 9f, Ink);
            if (flip > 0f)
            {
                var suit = (Suit)(i % 4);
                var color = suit == Suit.Heart || suit == Suit.Diamond ? Red : Ink;
                Round(-37f, -50f, 74f, 100f, 9f, White);
                DrawSuit(suit, 0f, 0f, 42f, color);
                DrawSuit(suit, -24f, -35f, 16f, color);
                DrawSuit(suit, 24f, 35f, 16f, color);
            }
            else
            {
                Round(-37f, -50f, 74f, 100f, 9f, Hot);
                Round(-30f, -43f, 60f, 86f, 5f, White);
                Round(-27f, -40f, 54f, 80f, 4f, Hot);
                DrawSuit(Suit.Diamond, 0f, 0f, 50f, White);
            }
            Restore();
        }
    }

    // ───────────────────────── 총열 ─────────────────────────

    /// <summary>총열 끝(총구)까지의 깊이. 실린더가 깊이 1에 있음</summary>
    public const float BarrelEnd = 2.5f;

    readonly Vector2[] _land = new Vector2[17], _groove = new Vector2[17];

    /// <summary>
    /// 강선이 감긴 총열 속. depth는 카메라가 들어간 깊이이고 끝의 구멍으로 게임 화면이 보임.
    /// clip보다 바깥은 그리지 않음 (약실 구멍 안에서만 보이게).
    /// </summary>
    public void Barrel(float x, float y, float bore, float depth, float clip, float boil)
    {
        clip = Mathf.Min(clip, 2400f);
        float R(float d) => Mathf.Min(clip, bore / Mathf.Max(0.02f, d - depth));
        float near = Mathf.Max(1f, depth + 0.04f);
        const int rings = 9;
        for (int i = 0; i < rings; i++)
        {
            float a = 1f + (BarrelEnd - 1f) * i / rings, b = 1f + (BarrelEnd - 1f) * (i + 1) / rings;
            if (b >= near) Disc(x, y, R(Mathf.Max(a, near)), i % 2 == 0 ? Wine : WineDark);
        }
        for (int k = 0; k < 6; k++)
        {
            for (int pass = 0; pass < 2; pass++)
            {
                for (int j = 0; j <= 16; j++)
                {
                    float d = Mathf.Lerp(near, BarrelEnd, j / 16f), q = R(d), t = k * 60f + d * 115f;
                    float from = (t + (pass == 0 ? -13f : 13f)) * Mathf.Deg2Rad, to = (t + (pass == 0 ? 13f : 17f)) * Mathf.Deg2Rad;
                    _left[j] = new Vector2(x + Cos(from) * q, y + Sin(from) * q);
                    _right[j] = new Vector2(x + Cos(to) * q, y + Sin(to) * q);
                }
                FillStrip(17, pass == 0 ? Crimson : Ink);
            }
        }
        float end = R(BarrelEnd);
        for (int i = 0; i < 9; i++)
        {
            float a = Tau * (i + Rnd(i + boil)) / 9f, l = 2f + 1.6f * Rnd(i + 3);
            float r0 = Mathf.Min(clip, end * 1.15f), r1 = Mathf.Min(clip, end * l);
            Line(x + Cos(a) * r0, y + Sin(a) * r0, x + Cos(a) * r1, y + Sin(a) * r1, end * 0.09f, i % 3 == 0 ? White : Pink, i);
        }
        Disc(x, y, Mathf.Min(clip, end * 1.07f), Pink);
        Hole(x, y, end);
    }
}
