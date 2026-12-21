using System.Collections.Generic;
using UnityEngine;
using static PaperCanvas;

/// <summary>
/// Q 스킬 결과가 뽑히는 순간의 연출: 조준점 둘레 룰렛 (docs/intent/q-skill-reveal.md).
/// 조준점을 둘러싼 결과 구슬 위로 불빛이 한 칸씩 건너뛰며(칸마다 "딸깍") 점점 느려지다 결과에서 멈추고("철컥"),
/// 멈춘 구슬이 조준점 아래로 내려와 이름표가 붙습니다. RandomSkill이 결과를 정하면 Play를 부르고,
/// 스킬 효과는 불빛이 결과에 멈출 때(land) 냅니다.
/// 연출 중에도 시간은 그대로 흐르고(Time.timeScale을 건드리지 않음) 계속 움직이고 쏠 수 있습니다. 시간 · 크기 · 소리 크기는 모두 임시 값입니다.
/// </summary>
[DefaultExecutionOrder(120)]
public class QSkillReveal : MonoBehaviour
{
    public enum Result { Beam, BossHeal, PlayerHeal, Decoy, Elemental, TimeStop, AmmoUp, AmmoDown, Sniper }

    [Header("길이 (초, 임시 값)")]
    [Tooltip("연출 전체 길이. 이 안에서 사라짐")]
    public float length = 1.6f;
    [Tooltip("사라지기 시작하는 때")]
    public float fadeFrom = 1.3f;
    [Tooltip("불빛이 결과에 멈추는 때. 스킬 효과도 이때 나감")]
    public float land = 0.85f;

    [Header("크기 (화면 높이 720 기준, 임시 값)")]
    [Tooltip("조준점에서 구슬 고리까지")]
    public float radius = 92f;
    [Tooltip("구슬 반지름 (불빛이 없는 구슬)")]
    public float marble = 13f;

    [Header("소리 (임시 값)")]
    [Tooltip("불빛이 한 칸 건너갈 때 (Skill_Tick)")]
    public float tickVolume = 0.7f;
    [Tooltip("불빛이 결과에 멈출 때 (Skill_Land)")]
    public float landVolume = 1f;

    [Header("정하지 않은 것 (임시 값)")]
    [Tooltip("켜면 스킬 효과가 불빛이 결과에 멈춘 뒤에 나감 (끄면 Q를 누르자마자)")]
    public bool effectAfterLand = true;
    [Tooltip("화면 위쪽의 결과 글자 한 줄(RandomSkill)도 띄울지")]
    public bool showBanner = true;

    // 고리에 늘어놓는 결과. 늘 같은 차례. 저격총은 지금 Q에서 나오지 않으니 나왔을 때만 칸을 넣음
    static readonly Result[] RingOrder =
    {
        Result.Beam, Result.AmmoUp, Result.BossHeal, Result.Decoy, Result.AmmoDown, Result.PlayerHeal, Result.Elemental, Result.TimeStop,
    };

    Result _result;
    string _label;
    float _start = -10f;
    bool _active;
    float _seed;
    readonly List<Result> _ring = new List<Result>();
    int _start0, _hops;     // 불빛이 처음 켜지는 칸, 결과까지 건너뛰는 횟수
    int _heard;             // 소리를 낸 마지막 건너뜀 (-1 = 멈춤 소리까지 냄)
    PaperCanvas _canvas;

    const float SpinFrom = 0.08f;   // 고리가 펼쳐진 뒤 불빛이 돌기 시작하는 때

    public static QSkillReveal Of(GameObject player) =>
        player.TryGetComponent(out QSkillReveal reveal) ? reveal : player.AddComponent<QSkillReveal>();

    public bool Playing => _active;

    void OnDisable() => Stop();

    void OnDestroy()
    {
        Stop();
        _canvas?.Dispose();
    }

    /// <summary>결과가 정해진 순간에 연출 시작</summary>
    public void Play(Result result, string label)
    {
        _result = result;
        _label = label;
        _start = Time.unscaledTime;
        _seed = Random.Range(1f, 900f);
        _active = true;
        _ring.Clear();
        _ring.AddRange(RingOrder);
        if (!_ring.Contains(result)) _ring.Add(result);
        // 한 바퀴 남짓 돌다 결과에서 멈춤 (처음 칸은 무작위라 결과를 미리 알 수 없음)
        int n = _ring.Count, win = _ring.IndexOf(result);
        _start0 = Random.Range(0, n);
        _hops = n + ((win - _start0) % n + n) % n;
        _heard = 0;
    }

    /// <summary>t초까지 불빛이 건너뛴 횟수. 처음엔 빠르고 끝으로 갈수록 느려져 land에 마지막 칸에 닿음</summary>
    int HopAt(float t) => Mathf.Min(_hops, Mathf.FloorToInt(_hops * (1f - Sq(1f - Seg(t, SpinFrom, land))) + 0.0001f));

    /// <summary>k번째로 건너뛴 때 (초)</summary>
    float HopTime(int k) => SpinFrom + (land - SpinFrom) * (1f - Mathf.Sqrt(Mathf.Max(0f, 1f - k / (float)_hops)));

    static float Sq(float x) => x * x;

    /// <summary>연출을 바로 끔 (새 게임 · 불러오기)</summary>
    public void Stop() => _active = false;

    // ───────────────────────── 매 프레임 ─────────────────────────

    void LateUpdate()
    {
        if (!_active) return;
        float t = Time.unscaledTime - _start;
        if (t >= length)
        {
            Stop();
            return;
        }

        PlaySounds(t);

        _canvas ??= new PaperCanvas();
        if (!_canvas.Ready) return;
        for (int i = 0; i < 3; i++)
        {
            _canvas.Begin(Screen.width, Screen.height);
            if (!GameMenu.IsOpen) Draw(_canvas, t);
            if (_canvas.End()) break;
        }
    }

    void OnGUI()
    {
        GUI.depth = -5;
        if (Event.current.type != EventType.Repaint || GameMenu.IsOpen) return;
        if (_active && _canvas != null && _canvas.Ready) _canvas.Present();
    }

    /// <summary>칸을 건너갈 때마다 딸깍, 결과에 멈출 때 철컥 (Sfx: Resources/Sounds/Combat)</summary>
    void PlaySounds(float t)
    {
        if (_heard < 0) return;
        if (t >= land)
        {
            _heard = -1;
            Sfx.Play("Skill_Land", landVolume);
            return;
        }
        int hop = HopAt(t);
        if (hop <= _heard) return;
        _heard = hop;
        // 끝으로 갈수록(느려질수록) 한 번씩 또렷하게
        Sfx.Play("Skill_Tick", tickVolume * Mathf.Lerp(0.7f, 1f, hop / (float)_hops));
    }

    void Draw(PaperCanvas g, float t)
    {
        Vector2 c = new Vector2(W * 0.5f, H * 0.5f);   // 조준점 (화면 가운데)
        int n = _ring.Count, win = Mathf.Max(0, _ring.IndexOf(_result));
        float fade = 1f - Seg(t, fadeFrom, length);
        float open = OutBack(Seg(t, 0f, 0.12f), 1.4f), shown = Mathf.Clamp01(open);
        float r = radius * Mathf.Lerp(0.6f, 1f, shown);
        int hop = HopAt(t), lit = (_start0 + hop) % n;
        float pop = hop > 0 ? 1f - Seg(t, HopTime(hop), HopTime(hop) + 0.09f) : 0f;   // 불빛이 막 옮겨 온 구슬이 톡 커짐
        float after = Seg(t, land + 0.1f, land + 0.3f);   // 나머지 구슬이 사라짐
        Color32 glow = C32(GlowOf(_result));

        g.Alpha = fade * shown * 0.35f * (1f - after);
        g.Ring(c.x, c.y, r, 2f, White);
        for (int i = 0; i < n; i++)
        {
            if (t >= land && i == win) continue;
            float shrink = 1f - after;
            if (shrink <= 0.01f) continue;
            float a = -Mathf.PI * 0.5f + i * Mathf.PI * 2f / n;
            float x = c.x + Mathf.Cos(a) * r, y = c.y + Mathf.Sin(a) * r;
            int back = t < land ? ((lit - i) % n + n) % n : n;   // 불빛이 지나간 지 몇 칸
            float grow = back == 0 ? 1.4f + 0.25f * pop : back == 1 ? 1.12f : back == 2 ? 1.04f : 1f;
            float rad = marble * grow * shrink * shown;
            g.Alpha = fade * shown * shrink * (back <= 2 ? 1f : 0.8f);
            if (back == 0)
            {
                g.Alpha *= 0.4f;
                g.Disc(x, y, rad + 10f, White);
                g.Alpha = fade * shown * shrink;
            }
            g.Disc(x, y, rad + 2.5f, Ink);
            g.Disc(x, y, rad, ColorOf(_ring[i]));
            if (back == 0) g.Ring(x, y, rad + 5f, 3f, White);
            DrawIcon(g, _ring[i], x, y, rad * 1.35f, _seed + i, ColorOf(_ring[i]));
        }

        if (t >= land)
        {
            // 멈춘 구슬: 제자리에서 번쩍 커졌다가(0.15초) 조준점 아래로 내려와 이름표가 붙음
            float a = -Mathf.PI * 0.5f + win * Mathf.PI * 2f / n;
            Vector2 from = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
            Vector2 to = c + new Vector2(0f, 64f);
            float m = OutCubic(Seg(t, land + 0.15f, land + 0.35f));
            Vector2 p = Vector2.Lerp(from, to, m);
            float rad = marble * Mathf.Lerp(1.55f, 1.45f, m) * (1f + 0.35f * (1f - Seg(t, land, land + 0.14f)));
            g.Alpha = fade;
            g.Shock(from.x, from.y, rad, rad * 3.2f, Seg(t, land, land + 0.35f), 7f, FlashColors, _seed + 7f);
            g.Alpha = fade * 0.45f * (1f - Seg(t, land, land + 0.3f));
            g.Disc(p.x, p.y, rad + 14f, glow);
            g.Alpha = fade;
            g.Disc(p.x, p.y, rad + 3f, Ink);
            g.Disc(p.x, p.y, rad, ColorOf(_result));
            g.Ring(p.x, p.y, rad + 5f, 3f, glow);
            DrawIcon(g, _result, p.x, p.y, rad * 1.35f, _seed, ColorOf(_result));
            DrawLabel(g, p.x + rad + 11f, p.y, 18f, OutBack(Seg(t, land + 0.25f, land + 0.4f), 1.4f));
        }
        g.Alpha = 1f;
    }

    // ───────────────────────── 결과마다 색 · 그림 ─────────────────────────

    /// <summary>구슬 색</summary>
    static Color32 ColorOf(Result r) => r switch
    {
        Result.Beam => new Color32(206, 52, 186, 255),
        Result.BossHeal => new Color32(226, 18, 58, 255),
        Result.PlayerHeal => new Color32(28, 162, 82, 255),
        Result.Decoy => new Color32(22, 140, 204, 255),
        Result.Elemental => new Color32(232, 128, 14, 255),
        Result.TimeStop => new Color32(60, 100, 204, 255),
        Result.AmmoUp => new Color32(206, 144, 0, 255),
        Result.AmmoDown => new Color32(196, 40, 58, 255),
        _ => new Color32(242, 51, 99, 255),
    };

    /// <summary>빛 · 섬광 색 (RandomSkill의 결과 글자와 같은 색)</summary>
    static Color GlowOf(Result r) => r switch
    {
        Result.Beam => new Color(1f, 0.55f, 0.95f),
        Result.BossHeal => new Color(1f, 0.45f, 0.4f),
        Result.PlayerHeal => new Color(0.35f, 1f, 0.5f),
        Result.Decoy => new Color(0.55f, 0.9f, 1f),
        Result.Elemental => new Color(1f, 0.72f, 0.3f),
        Result.TimeStop => new Color(0.7f, 0.85f, 1f),
        Result.AmmoUp => new Color(1f, 0.9f, 0.4f),
        Result.AmmoDown => new Color(1f, 0.45f, 0.4f),
        _ => new Color(1f, 0.42f, 0.55f),
    };

    static Color32 C32(Color c) => (Color32)c;

    Color32[] FlashColors => new[] { C32(GlowOf(_result)), White, ColorOf(_result) };

    /// <summary>결과 그림을 흰색 한 가지로. (x, y) 가운데, size 한 변. 그림 안의 밝은 부분은 구슬 색(bg)으로 뚫음</summary>
    void DrawIcon(PaperCanvas g, Result r, float x, float y, float size, float seed, Color32 bg)
    {
        Color32? white = White;
        g.Save();
        g.Translate(x, y);
        g.Scale(size / 100f, size / 100f);
        switch (r)
        {
            case Result.Beam:
                g.Path();
                g.To(-30f, -10f);
                g.To(48f, -16f);
                g.To(48f, 16f);
                g.To(-30f, 10f);
                g.Fill(White);
                g.Path();
                g.To(-26f, -3f);
                g.To(48f, -6f);
                g.To(48f, 6f);
                g.To(-26f, 3f);
                g.Fill(bg);
                g.Burst(-30f, 0f, 26f, 7, seed, White, 0.45f);
                g.Disc(-30f, 0f, 9f, bg);
                break;

            case Result.BossHeal:
                // 지렁이 입: 이빨이 둘러싼 입 안에 눈, 옆에 회복 + 표시
                g.Disc(-4f, 6f, 40f, White);
                g.Disc(-4f, 6f, 31f, bg);
                for (int i = 0; i < 10; i++)
                {
                    float a = i / 10f * Mathf.PI * 2f;
                    g.Path();
                    g.To(-4f + Mathf.Cos(a - 0.17f) * 31.5f, 6f + Mathf.Sin(a - 0.17f) * 31.5f);
                    g.To(-4f + Mathf.Cos(a + 0.17f) * 31.5f, 6f + Mathf.Sin(a + 0.17f) * 31.5f);
                    g.To(-4f + Mathf.Cos(a) * 19f, 6f + Mathf.Sin(a) * 19f);
                    g.Fill(White);
                }
                g.Disc(-4f, 6f, 10f, White);
                g.Disc(-4f, 6f, 5f, bg);
                g.Disc(30f, -30f, 17f, White);
                g.Disc(30f, -30f, 14f, bg);
                g.Box(26.5f, -40f, 7f, 20f, White);
                g.Box(20f, -33.5f, 20f, 7f, White);
                break;

            case Result.PlayerHeal:
                g.DrawSuit(Suit.Heart, 0f, 2f, 86f, White);
                g.Box(-5.5f, -18f, 11f, 34f, bg);
                g.Box(-17f, -6.5f, 34f, 11f, bg);
                break;

            case Result.Decoy:
                // 뒤의 흐린 분신과 앞의 나
                float keep = g.Alpha;
                g.Alpha = keep * 0.45f;
                Figure(g, 16f, -6f, White);
                g.Alpha = keep;
                Figure(g, -10f, 6f, White);
                break;

            case Result.Elemental:
                g.Bullet(-40f, 14f, 30f, 80f, 0f, 0f, new Shell { name = "", suit = Suit.Diamond, red = true }, false, white);
                Element[] elements = { Element.Fire, Element.Ice, Element.Wind };
                for (int i = 0; i < elements.Length; i++)
                {
                    float ex = -22f + i * 22f, ey = -26f - (i == 1 ? 6f : 0f);
                    g.Disc(ex, ey, 10f, White);
                    g.Disc(ex, ey, 7.5f, C32(ElementalAmmo.ColorOf(elements[i])));
                }
                break;

            case Result.TimeStop:
                g.Box(-8f, -54f, 16f, 10f, White);
                g.Disc(0f, 2f, 44f, White);
                g.Disc(0f, 2f, 36f, bg);
                for (int i = 0; i < 4; i++)
                {
                    float a = i * Mathf.PI * 0.5f;
                    g.Disc(Mathf.Cos(a) * 28f, 2f + Mathf.Sin(a) * 28f, 3.5f, White);
                }
                g.Line(0f, 2f, 0f, -24f, 9f, White, seed + 1f);
                g.Line(0f, 2f, 19f, 12f, 9f, White, seed + 2f);
                g.Disc(0f, 2f, 5.5f, White);
                break;

            case Result.AmmoUp:
            case Result.AmmoDown:
                g.Bullet(-34f, 42f, 28f, 78f, -Mathf.PI * 0.5f, 0f, new Shell { name = "", suit = Suit.Spade, red = false }, false, white);
                string amount = _label != null && r == _result ? _label.Replace("탄환", "").Trim() : (r == Result.AmmoUp ? "+" : "-");
                g.Text(amount, 18f, 2f, 50f, White, 0, UiTheme.Face.Display);
                break;

            default: // 저격총: 조준경 십자선
                g.Ring(0f, 0f, 34f, 8f, White);
                g.Box(-50f, -3f, 32f, 6f, White);
                g.Box(18f, -3f, 32f, 6f, White);
                g.Box(-3f, -50f, 6f, 32f, White);
                g.Box(-3f, 18f, 6f, 32f, White);
                g.Disc(0f, 0f, 7f, White);
                break;
        }
        g.Restore();
    }

    /// <summary>머리와 어깨만 있는 사람 모양</summary>
    static void Figure(PaperCanvas g, float x, float y, Color32 color)
    {
        g.Disc(x, y - 22f, 14f, color);
        g.Round(x - 24f, y - 4f, 48f, 46f, 20f, color);
    }

    /// <summary>먹색 판에 흰 글자, 앞쪽에 결과 색 띠. (x, y)에서 오른쪽으로 펼침</summary>
    void DrawLabel(PaperCanvas g, float x, float y, float size, float open)
    {
        if (open <= 0f || string.IsNullOrEmpty(_label)) return;
        float tw = g.TextWidth(_label, size, UiTheme.Face.Black), pad = size * 0.6f, w = tw + pad * 2f + size * 0.35f, h = size * 1.7f;
        g.Save();
        g.Translate(x, y);
        g.Scale(open, 1f);
        g.Translate(-x, -y);
        g.Round(x, y - h * 0.5f, w, h, h * 0.22f, Ink);
        g.Box(x + h * 0.12f, y - h * 0.34f, size * 0.28f, h * 0.68f, C32(GlowOf(_result)));
        g.Text(_label, x + pad + size * 0.35f, y, size, White, -1, UiTheme.Face.Black);
        g.Restore();
    }
}
