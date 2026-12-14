using System;
using UnityEngine;

/// <summary>
/// 플레이어(PlayerVitals)와 보스(BossTarget)가 같이 쓰는 체력 막대 그림. OnGUI 안에서 부릅니다.
/// 맞으면 하얗게 번쩍이며 흔들리고, 잃은 만큼이 잠깐 남았다가 줄고, 체력에 따라 색이 바뀌고, 위험하면 그림과 테두리가 심장처럼 뜁니다.
/// 그림체는 캐릭터 C · 맵(AnimeSurface)에 맞춘 애니메이션 게임 UI: 둥근 막대, 남보라 틀, 윗부분의 광택 줄,
/// 모자의 보석처럼 생긴 마름모 배지 위에 매끈한 하트 · 해골. 색과 크기는 모두 임시 값입니다.
/// </summary>
public static class HealthBar
{
    public static readonly Color Empty = new Color32(44, 33, 64, 235);     // 빈 칸
    public static readonly Color Border = new Color32(24, 17, 38, 255);
    public static readonly Color Rim = new Color32(196, 178, 255, 255);    // 틀 안쪽의 밝은 선
    public static readonly Color Gold = new Color32(242, 204, 120, 255);   // 배지 테두리
    public static readonly Color Trail = new Color32(255, 238, 205, 255);  // 방금 잃은 만큼
    public static readonly Color Low = new Color32(240, 66, 98, 255);
    static readonly Color Half = new Color32(255, 192, 92, 255);
    static readonly Color Full = new Color32(110, 216, 168, 255);

    static Texture2D _heart, _skull, _badge;
    public static Texture2D Heart => _heart ? _heart : _heart = Picture(HeartColor);
    public static Texture2D Skull => _skull ? _skull : _skull = Picture(SkullColor);
    static Texture2D Badge => _badge ? _badge : _badge = Picture(BadgeColor);

    /// <summary>막대 하나가 지금 보여 줄 값</summary>
    public struct Look
    {
        public float share;       // 실제 체력 비율 (색을 정함)
        public float shown;       // 막대 길이로 보이는 비율
        public float trail;       // 잔상이 남은 비율
        public float flash;       // 맞은 직후 1 → 0
        public float shake;       // 흔들리는 크기 (픽셀)
        public float beat;        // 심장 박동 0~1
        public bool danger, dead;
        public float alpha;
    }

    /// <summary>박동 위상(0~1)을 그림이 커지는 정도로</summary>
    public static float Beat(float phase) => Mathf.Pow(0.5f + 0.5f * Mathf.Cos(phase * 2f * Mathf.PI), 3f);

    /// <summary>1초에 뛰는 횟수. 위험해진 순간 1.2번에서 바닥에 가까우면 2.8번까지</summary>
    public static float BeatRate(float share, float dangerShare) => Mathf.Lerp(2.8f, 1.2f, share / Mathf.Max(0.01f, dangerShare));

    /// <summary>체력 비율에 따른 막대 색</summary>
    public static Color ShareColor(float share) => share > 0.5f
        ? Color.Lerp(Half, Full, (share - 0.5f) / 0.3f)
        : Color.Lerp(Low, Half, (share - 0.25f) / 0.2f);

    public static void DrawHealth(Rect bar, float scale, Texture2D picture, Look look)
    {
        float a = look.alpha;
        float shake = look.shake * look.flash * look.flash * scale;
        bar.x += shake * Mathf.Sin(Time.time * 95f);
        bar.y += shake * 0.6f * Mathf.Sin(Time.time * 71f);

        Color edge = look.danger ? Color.Lerp(Border, Low, 0.35f + 0.65f * look.beat) : Border;
        edge = Color.Lerp(edge, Color.white, look.flash * 0.5f);
        Frame(bar, scale, edge, a);
        Fill(Part(bar, look.trail), Trail, a, bar.height * 0.5f);
        if (!look.dead && look.shown > 0f)
        {
            Rect now = Part(bar, look.shown);
            now.width = Mathf.Max(now.width, 4f * scale); // 살아 있으면 조금이라도 보이게
            Color color = Color.Lerp(ShareColor(look.share), Color.white, Mathf.Max(look.flash * 0.9f, look.beat * 0.25f));
            Liquid(now, color, a);
        }
        Ticks(bar, scale, a);

        // 마름모 배지 + 그림 (막대 왼쪽 끝에 걸침)
        float badge = bar.height * 2.1f;
        var at = new Vector2(bar.x - bar.height * 0.35f, bar.center.y);
        Draw(new Rect(at.x - badge * 0.5f, at.y - badge * 0.5f, badge, badge), Badge,
             look.danger ? Color.Lerp(Color.white, new Color(1f, 0.7f, 0.75f), look.beat) : Color.white, a);
        float size = badge * 0.62f * (1f + 0.22f * look.beat + 0.25f * look.flash);
        Color tint = look.dead ? new Color(0.35f, 0.3f, 0.38f) : Color.Lerp(Color.white, new Color(1f, 0.8f, 0.82f), look.beat);
        Draw(new Rect(at.x - size * 0.5f, at.y - size * 0.5f, size, size), picture, tint, a);
    }

    /// <summary>둥근 막대의 그림자 · 틀 · 빈 칸</summary>
    public static void Frame(Rect bar, float scale, Color edge, float alpha)
    {
        float r = bar.height * 0.5f;
        Fill(Offset(Grow(bar, 3f * scale), 2f * scale, 3f * scale), new Color(0f, 0f, 0.05f, 0.35f), alpha, r + 3f * scale);
        Fill(Grow(bar, 3f * scale), edge, alpha, r + 3f * scale);
        Fill(bar, Empty, alpha, r);
        Line(Grow(bar, 1.5f * scale), new Color(Rim.r, Rim.g, Rim.b, 0.45f), alpha, 1.2f * scale, r + 1.5f * scale);
    }

    /// <summary>차 있는 부분: 아래는 살짝 진하고, 위쪽에 하얀 광택 줄</summary>
    public static void Liquid(Rect now, Color color, float alpha)
    {
        float r = now.height * 0.5f;
        Fill(now, color, alpha, r);
        Fill(new Rect(now.x, now.y + now.height * 0.55f, now.width, now.height * 0.45f), new Color(0.15f, 0f, 0.2f, 0.18f), alpha, r * 0.9f);
        float inset = Mathf.Min(r * 0.8f, now.width * 0.3f);
        var shine = new Rect(now.x + inset, now.y + now.height * 0.16f, now.width - inset * 2f, now.height * 0.2f);
        if (shine.width > 1f) Fill(shine, new Color(1f, 1f, 1f, 0.5f), alpha, shine.height * 0.5f);
    }

    /// <summary>10%마다 비스듬한 눈금</summary>
    static void Ticks(Rect bar, float scale, float alpha)
    {
        float w = Mathf.Max(1f, 1.4f * scale);
        for (int i = 1; i < 10; i++)
        {
            float x = bar.x + bar.width * i / 10f;
            Fill(new Rect(x - w * 0.5f, bar.y + bar.height * 0.2f, w, bar.height * 0.6f), new Color(0.1f, 0.05f, 0.18f, 0.28f), alpha);
        }
    }

    public static Rect Part(Rect bar, float share) => new Rect(bar.x, bar.y, bar.width * Mathf.Clamp01(share), bar.height);

    public static Rect Grow(Rect r, float by) => new Rect(r.x - by, r.y - by, r.width + by * 2f, r.height + by * 2f);

    static Rect Offset(Rect r, float x, float y) => new Rect(r.x + x, r.y + y, r.width, r.height);

    /// <summary>색칠한 사각형. radius를 주면 모서리가 둥금 (폭 · 높이의 절반을 넘지 않음)</summary>
    public static void Fill(Rect rect, Color color, float alpha = 1f, float radius = 0f)
    {
        if (rect.width <= 0f || rect.height <= 0f) return;
        color.a *= alpha;
        GUI.color = Color.white;
        radius = Mathf.Min(radius, rect.width * 0.5f, rect.height * 0.5f);
        GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, color, 0f, radius);
    }

    /// <summary>테두리 선만</summary>
    static void Line(Rect rect, Color color, float alpha, float width, float radius)
    {
        color.a *= alpha;
        GUI.color = Color.white;
        radius = Mathf.Min(radius, rect.width * 0.5f, rect.height * 0.5f);
        GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, color, width, radius);
    }

    static void Draw(Rect rect, Texture2D texture, Color tint, float alpha)
    {
        tint.a *= alpha;
        GUI.color = tint;
        GUI.DrawTexture(rect, texture);
        GUI.color = Color.white;
    }

    // ───────────────────────── 그림 (코드로 그림) ─────────────────────────
    // p: 그림 가운데가 (0, 0), 가장자리가 ±1, y는 위쪽. 돌려주는 색의 알파 0 = 빈 곳

    static readonly Color Outline = new Color32(30, 18, 40, 255);

    static Color HeartColor(Vector2 p)
    {
        // 하트 거리 함수 (Inigo Quilez). 아래 끝이 y = -0.6, 위가 약 0.5
        float k = 1f;
        var q = new Vector2(Mathf.Abs(p.x) / k, (p.y + 0.6f) / k);
        float d = q.y + q.x > 1f
            ? (q - new Vector2(0.25f, 0.75f)).magnitude - Mathf.Sqrt(2f) / 4f
            : Mathf.Sqrt(Mathf.Min((q - new Vector2(0f, 1f)).sqrMagnitude, (q - Vector2.one * (0.5f * Mathf.Max(q.x + q.y, 0f))).sqrMagnitude)) * Mathf.Sign(q.x - q.y);
        d *= k;
        if (d > 0f) return Color.clear;
        if (d > -0.11f) return Outline;
        // 위는 밝고 아래는 진한 2단 + 왼쪽 위의 하이라이트
        Color body = p.y - p.x * 0.3f > -0.15f ? Low : Color.Lerp(Low, new Color(0.55f, 0.08f, 0.25f), 0.45f);
        if (Ellipse(p, new Vector2(-0.3f, 0.2f), new Vector2(0.15f, 0.1f), 35f)) return new Color(1f, 0.92f, 0.94f);
        if (Ellipse(p, new Vector2(-0.1f, 0.33f), new Vector2(0.055f, 0.045f), 0f)) return new Color(1f, 0.92f, 0.94f);
        return body;
    }

    static Color SkullColor(Vector2 p)
    {
        float head = (p - new Vector2(0f, 0.14f)).magnitude - 0.66f;
        float jaw = RoundBox(p - new Vector2(0f, -0.48f), new Vector2(0.36f, 0.24f), 0.1f);
        float d = Mathf.Min(head, jaw);
        if (d > 0f) return Color.clear;
        if (d > -0.1f) return Outline;
        Color bone = new Color32(244, 234, 216, 255), shade = new Color32(200, 184, 200, 255);
        float eyeL = (p - new Vector2(-0.27f, 0.06f)).magnitude, eyeR = (p - new Vector2(0.27f, 0.06f)).magnitude;
        if (Mathf.Min(eyeL, eyeR) < 0.2f)
            return Mathf.Min(eyeL, eyeR) < 0.08f ? new Color32(255, 92, 120, 255) : Outline; // 눈구멍 속 붉은 빛
        if (Mathf.Abs(p.x) < 0.09f - (p.y + 0.16f) * 0.6f && p.y < -0.16f && p.y > -0.3f) return Outline; // 코
        if (p.y < -0.42f && p.y > -0.66f && Mathf.Abs(Mathf.Repeat(p.x + 0.09f, 0.18f) - 0.09f) < 0.025f) return Outline; // 이
        return p.x + p.y * 0.4f > 0.25f ? shade : bone;
    }

    static Color BadgeColor(Vector2 p)
    {
        float d = Mathf.Abs(p.x) + Mathf.Abs(p.y) - 0.95f;
        if (d > 0f) return Color.clear;
        if (d > -0.07f) return Outline;
        if (d > -0.15f) return Gold;
        if (d > -0.2f) return Outline;
        // 안쪽: 위는 밝은 남보라, 아래는 짙게
        return p.y > -p.x * 0.2f ? new Color32(72, 56, 110, 255) : new Color32(46, 34, 76, 255);
    }

    static bool Ellipse(Vector2 p, Vector2 center, Vector2 size, float angle)
    {
        Vector2 d = Quaternion.Euler(0f, 0f, -angle) * (p - center);
        return (d.x / size.x) * (d.x / size.x) + (d.y / size.y) * (d.y / size.y) < 1f;
    }

    static float RoundBox(Vector2 p, Vector2 half, float radius)
    {
        var q = new Vector2(Mathf.Abs(p.x) - half.x + radius, Mathf.Abs(p.y) - half.y + radius);
        return new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f)).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - radius;
    }

    /// <summary>한 픽셀에 4×4 점을 찍어 평균 (가장자리가 매끈함)</summary>
    static Texture2D Picture(Func<Vector2, Color> shape)
    {
        const int Size = 96, Samples = 4;
        var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, true)
        {
            filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave,
        };
        var pixels = new Color[Size * Size];
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                Color sum = Color.clear;
                for (int sy = 0; sy < Samples; sy++)
                    for (int sx = 0; sx < Samples; sx++)
                    {
                        var p = new Vector2((x + (sx + 0.5f) / Samples) / Size * 2f - 1f, (y + (sy + 0.5f) / Samples) / Size * 2f - 1f);
                        Color c = shape(p);
                        sum += new Color(c.r * c.a, c.g * c.a, c.b * c.a, c.a); // 미리 곱한 알파로 평균
                    }
                sum /= Samples * Samples;
                pixels[y * Size + x] = sum.a > 0f ? new Color(sum.r / sum.a, sum.g / sum.a, sum.b / sum.a, sum.a) : Color.clear;
            }
        tex.SetPixels(pixels);
        tex.Apply(true);
        return tex;
    }
}
