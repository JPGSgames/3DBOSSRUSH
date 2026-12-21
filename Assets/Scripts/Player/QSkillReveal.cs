using System.Collections.Generic;
using UnityEngine;
using static PaperCanvas;

/// <summary>
/// Q 스킬 결과가 뽑히는 순간의 연출: 위쪽 반원 룰렛 휠 (docs/intent/q-skill-reveal.md).
/// 화면 위쪽 끝에 가운데가 걸린 큰 룰렛 휠이 아래쪽 절반만 내려와 돌고, 칸 사이 못이 아래 바늘을 지날 때마다 "딸깍",
/// 점점 느려져 결과 칸이 바늘에 멈추면 "철컥" 하고 휠 아래에 이름표가 붙습니다.
/// RandomSkill이 결과를 정하면 Play를 부르고, 스킬 효과는 휠이 멈출 때(land) 냅니다.
/// 위쪽 결과 글자(RandomSkill)가 뜨던 자리를 휠이 덮어서, 그 글자 대신 휠 아래 이름표가 결과를 알립니다.
/// 연출 중에도 시간은 그대로 흐르고(Time.timeScale을 건드리지 않음) 계속 움직이고 쏠 수 있습니다. 시간 · 크기 · 소리 크기는 모두 임시 값입니다.
/// </summary>
[DefaultExecutionOrder(120)]
public class QSkillReveal : MonoBehaviour
{
    public enum Result { Beam, BossHeal, PlayerHeal, Decoy, Elemental, TimeStop, AmmoUp, AmmoDown, Sniper }

    [Header("길이 (초, 임시 값)")]
    [Tooltip("연출 전체 길이. 이 안에 휠이 위로 빠져나감")]
    public float length = 1.6f;
    [Tooltip("휠이 위로 빠져나가기 시작하는 때")]
    public float leaveFrom = 1.3f;
    [Tooltip("휠이 결과에 멈추는 때. 스킬 효과도 이때 나감")]
    public float land = 0.85f;

    [Header("휠 (화면 높이 720 기준, 임시 값)")]
    [Tooltip("휠 반지름. 가운데가 화면 위쪽 끝에 있어 아래쪽 절반만 보임")]
    public float radius = 165f;
    [Tooltip("결과에 멈추기까지 도는 바퀴 수")]
    public float turns = 1.2f;

    [Header("소리 (임시 값)")]
    [Tooltip("칸 사이 못이 바늘을 지날 때 (Skill_Tick)")]
    public float tickVolume = 0.7f;
    [Tooltip("결과에 멈출 때 (Skill_Land)")]
    public float landVolume = 1f;

    // 휠 칸. 늘 같은 차례. 저격총은 지금 Q에서 나오지 않으니 나왔을 때만 칸을 넣음
    static readonly Result[] WheelOrder =
    {
        Result.Beam, Result.AmmoUp, Result.BossHeal, Result.Decoy, Result.AmmoDown, Result.PlayerHeal, Result.Elemental, Result.TimeStop,
    };

    const float SpinFrom = 0.08f;          // 휠이 내려온 뒤 돌기 시작하는 때
    const float Down = Mathf.PI * 0.5f;    // 화면 아래쪽 (바늘이 있는 곳)

    Result _result;
    string _label;
    float _start = -10f;
    bool _active;
    float _seed;
    float _jitter;          // 결과 칸 가운데에서 비껴 멈추는 정도 (칸 너비 비율)
    int _heard;             // 소리를 낸 마지막 못 (-1 = 멈춤 소리까지 냄)
    readonly List<Result> _slots = new List<Result>();
    PaperCanvas _canvas;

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
        _jitter = Random.Range(-0.3f, 0.3f);
        _heard = 0;
        _active = true;
        _slots.Clear();
        _slots.AddRange(WheelOrder);
        if (!_slots.Contains(result)) _slots.Add(result);
    }

    /// <summary>연출을 바로 끔 (새 게임 · 불러오기)</summary>
    public void Stop() => _active = false;

    // ───────────────────────── 휠의 회전 ─────────────────────────

    float Slice => Mathf.PI * 2f / _slots.Count;

    int Win => Mathf.Max(0, _slots.IndexOf(_result));

    /// <summary>t초의 휠 각도. 점점 느려져 land에 결과 칸이 아래 바늘에 멈춤</summary>
    float Rot(float t)
    {
        float rest = Down - (Win + 0.5f + _jitter) * Slice;
        float u = Seg(t, SpinFrom, land), e = 1f - (1f - u) * (1f - u) * (1f - u);
        return rest - turns * Mathf.PI * 2f * (1f - e);
    }

    /// <summary>t초까지 바늘을 지나간 못의 수</summary>
    int PegsAt(float t) => Mathf.FloorToInt((Rot(t) - Down) / Slice) - Mathf.FloorToInt((Rot(0f) - Down) / Slice);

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

    /// <summary>못이 바늘을 지날 때마다 딸깍, 결과에 멈출 때 철컥 (Sfx: Resources/Sounds/Combat)</summary>
    void PlaySounds(float t)
    {
        if (_heard < 0) return;
        if (t >= land)
        {
            _heard = -1;
            Sfx.Play("Skill_Land", landVolume);
            return;
        }
        int peg = PegsAt(t);
        if (peg <= _heard) return;
        _heard = peg;
        // 끝으로 갈수록(느려질수록) 한 번씩 또렷하게
        Sfx.Play("Skill_Tick", tickVolume * Mathf.Lerp(0.7f, 1f, peg / (float)Mathf.Max(1, PegsAt(land))));
    }

    // ───────────────────────── 그리기 ─────────────────────────

    static void Pie(PaperCanvas g, float x, float y, float r, float a0, float a1, Color32 color)
    {
        g.Path();
        g.To(x, y);
        g.Arc(x, y, r, r, a0, a1, 16);
        g.Fill(color);
    }

    static Color32 SlotColor(int i, int n) => n % 2 == 1 && i == n - 1 ? Wine : i % 2 == 0 ? Crimson : Ink;

    void Draw(PaperCanvas g, float t)
    {
        int n = _slots.Count, win = Win;
        float R = radius, seg = Slice, rot = Rot(t);
        float top = H * 0.5f - g.View.y * 0.5f;
        // 위에서 내려와 가운데가 화면 위쪽 끝에 걸리고, 끝나면 다시 위로 빠져나감.
        // 휠은 흐리게 하지 않음 (모양마다 따로 흐려져 겹친 곳이 비쳐 보이므로). 이름표만 흐려짐
        float enter = OutBack(Seg(t, 0f, 0.16f), 1.15f), leave = InCubic(Seg(t, leaveFrom, length));
        float cx = W * 0.5f, cy = top + 4f - (R + 40f) * (1f - enter) - (R + 60f) * leave;
        bool landed = t >= land;
        float hit = landed ? 1f - Seg(t, land, land + 0.35f) : 0f;
        Color32 glow = C32(GlowOf(_result));

        g.Alpha = 0.35f;
        g.Disc(cx + 6f, cy + 9f, R + 14f, Ink);
        g.Alpha = 1f;
        g.Disc(cx, cy, R + 14f, Ink);
        g.Ring(cx, cy, R + 7f, 2.5f, White);
        for (int i = 0; i < n; i++)
        {
            float a0 = rot + i * seg;
            Pie(g, cx, cy, R, a0, a0 + seg, SlotColor(i, n));
        }
        if (landed)
        {
            // 멈춘 칸이 결과 색으로 번쩍였다가 조금 남음
            float a0 = rot + win * seg;
            g.Alpha = 0.55f + 0.45f * hit;
            Pie(g, cx, cy, R * (1f + 0.05f * hit), a0, a0 + seg, glow);
            g.Alpha = 1f;
        }
        for (int i = 0; i < n; i++)
        {
            float b = rot + i * seg;   // 칸 사이의 못
            g.Disc(cx + Mathf.Cos(b) * (R - 4f), cy + Mathf.Sin(b) * (R - 4f), 4.5f, White);
        }
        // 결과 그림: 칸마다 결과 색 구슬 위에 흰 그림. 휠이 돌아도 그림은 똑바로 섬
        float discR = R * 0.16f;
        for (int i = 0; i < n; i++)
        {
            float a = rot + (i + 0.5f) * seg;
            float x = cx + Mathf.Cos(a) * R * 0.66f, y = cy + Mathf.Sin(a) * R * 0.66f;
            bool isWin = landed && i == win;
            float rad = discR * (isWin ? 1.2f + 0.3f * hit : 1f);
            g.Disc(x, y, rad + 3f, Ink);
            g.Disc(x, y, rad, ColorOf(_slots[i]));
            if (isWin) g.Ring(x, y, rad + 6f, 3f, White);
            DrawIcon(g, _slots[i], x, y, rad * 1.35f, _seed + i, ColorOf(_slots[i]));
        }
        g.Disc(cx, cy, R * 0.2f, Ink);
        g.Disc(cx, cy, R * 0.16f, White);
        g.DrawSuit(Suit.Spade, cx, cy + R * 0.05f, R * 0.14f, Ink);

        // 아래 바늘: 칸 사이 못이 지날 때마다 걸려 젖혀졌다 돌아옴 (휠이 도는 쪽인 왼쪽으로)
        float q = (rot - Down) / seg - Mathf.Floor((rot - Down) / seg);
        float deflect = landed ? 0f : 0.5f * Mathf.Pow(q, 8f);
        g.Save();
        g.Translate(cx, cy + R + 30f);
        g.Rotate(-deflect);
        g.Path();
        g.To(-15f, 4f);
        g.To(0f, -50f);
        g.To(15f, 4f);
        g.Fill(Ink);
        g.Path();
        g.To(-9f, 0f);
        g.To(0f, -40f);
        g.To(9f, 0f);
        g.Fill(landed ? glow : Hot);
        g.Disc(0f, 2f, 10f, Ink);
        g.Disc(0f, 2f, 5.5f, White);
        g.Restore();

        if (landed)
        {
            float a = rot + (win + 0.5f) * seg;
            float x = cx + Mathf.Cos(a) * R * 0.66f, y = cy + Mathf.Sin(a) * R * 0.66f;
            g.Shock(x, y, discR * 1.4f, discR * 3.6f, Seg(t, land, land + 0.35f), 8f, FlashColors, _seed + 7f);
            g.Ticks(cx, cy + R + 12f, 10f, 56f, 7, Seg(t, land, land + 0.3f), 6f, FlashColors, _seed + 9f);
            g.Alpha = 1f - Seg(t, leaveFrom, leaveFrom + 0.15f);
            DrawLabel(g, cx, cy + R + 66f, 22f, OutBack(Seg(t, land + 0.06f, land + 0.22f), 1.4f));
        }
        g.Alpha = 1f;
    }

    // ───────────────────────── 결과마다 색 · 그림 ─────────────────────────

    /// <summary>결과 구슬 색</summary>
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

    /// <summary>먹색 판에 흰 글자, 앞쪽에 결과 색 띠. (x, y)를 가운데로 펼침</summary>
    void DrawLabel(PaperCanvas g, float x, float y, float size, float open)
    {
        if (open <= 0f || string.IsNullOrEmpty(_label)) return;
        float tw = g.TextWidth(_label, size, UiTheme.Face.Black), pad = size * 0.6f, w = tw + pad * 2f + size * 0.35f, h = size * 1.7f;
        float left = x - w * 0.5f;
        g.Save();
        g.Translate(x, y);
        g.Scale(open, 1f);
        g.Translate(-x, -y);
        g.Round(left, y - h * 0.5f, w, h, h * 0.22f, Ink);
        g.Box(left + h * 0.12f, y - h * 0.34f, size * 0.28f, h * 0.68f, C32(GlowOf(_result)));
        g.Text(_label, left + pad + size * 0.35f, y, size, White, -1, UiTheme.Face.Black);
        g.Restore();
    }
}
