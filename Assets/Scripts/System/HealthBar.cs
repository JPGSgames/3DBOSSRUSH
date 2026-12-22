using UnityEngine;

/// <summary>
/// 플레이어(PlayerVitals)와 보스(BossTarget)가 같이 쓰는 체력 막대 그림. OnGUI 안에서 부릅니다. 지렁이 보스는 이 막대 대신 WormBar를 씀.
/// 트럼프 카드 스타일(UiTheme): 먹색 판에 얹은 둥근 막대, 잃은 만큼이 잠깐 남았다가 따라 줄어듦.
/// 플레이어는 흰 막대 + 붉은 잔상(위험하면 막대가 붉게 뜀), 보스는 붉은 막대 + 흰 잔상 + 10칸 눈금.
/// 맞으면 하얗게 번쩍이며 흔들립니다. 색과 크기는 모두 임시 값입니다.
/// </summary>
public static class HealthBar
{
    /// <summary>막대 하나가 지금 보여 줄 값</summary>
    public struct Look
    {
        public float share;       // 실제 체력 비율
        public float shown;       // 막대 길이로 보이는 비율
        public float trail;       // 잔상이 남은 비율
        public float flash;       // 맞은 직후 1 → 0
        public float shake;       // 흔들리는 크기 (720p 기준 픽셀)
        public float beat;        // 심장 박동 0~1
        public bool danger, dead;
        public float alpha;
    }

    static readonly Color BossTop = new Color32(255, 97, 120, 255);
    static readonly Color BossBottom = new Color32(232, 35, 63, 255);
    static readonly Color PlayerBottom = new Color32(218, 221, 228, 255);

    /// <summary>박동 위상(0~1)을 그림이 커지는 정도로</summary>
    public static float Beat(float phase) => Mathf.Pow(0.5f + 0.5f * Mathf.Cos(phase * 2f * Mathf.PI), 3f);

    /// <summary>1초에 뛰는 횟수. 위험해진 순간 1.2번에서 바닥에 가까우면 2.8번까지</summary>
    public static float BeatRate(float share, float dangerShare) => Mathf.Lerp(2.8f, 1.2f, share / Mathf.Max(0.01f, dangerShare));

    /// <summary>맞았을 때 흔들린 자리</summary>
    public static Rect Shaken(Rect bar, float scale, Look look)
    {
        float shake = look.shake * look.flash * look.flash * scale;
        bar.x += shake * Mathf.Sin(Time.time * 95f);
        bar.y += shake * 0.6f * Mathf.Sin(Time.time * 71f);
        return bar;
    }

    /// <summary>체력 막대. boss면 붉은 막대 · 눈금, 아니면 흰 막대</summary>
    public static void DrawHealth(Rect bar, float scale, Look look, bool boss)
    {
        bar = Shaken(bar, scale, look);
        Color top, bottom, trail;
        if (boss)
        {
            top = BossTop;
            bottom = BossBottom;
            trail = UiTheme.Text;
        }
        else
        {
            // 위험하면 흰 막대가 박동에 맞춰 붉게 물듦
            float red = look.danger ? 0.55f + 0.45f * look.beat : 0f;
            top = Color.Lerp(UiTheme.Text, BossTop, red);
            bottom = Color.Lerp(PlayerBottom, BossBottom, red);
            trail = look.danger ? UiTheme.Text : UiTheme.Danger;   // 위험하면 막대가 붉어지므로 잔상은 흰색
        }
        float white = look.flash * 0.85f;
        top = Color.Lerp(top, Color.white, white);
        bottom = Color.Lerp(bottom, Color.white, white);

        float shown = look.dead ? 0f : look.shown;
        if (!look.dead && shown > 0f) shown = Mathf.Max(shown, 4f * scale / Mathf.Max(1f, bar.width)); // 살아 있으면 조금이라도 보이게
        UiTheme.Bar(bar, scale, new UiTheme.BarLook
        {
            fill = shown,
            trail = look.trail,
            fillTop = top,
            fillBottom = bottom,
            trailColor = trail,
            ticks = boss ? 10f : 0f,
            slab = boss ? 0f : 8f,
            alpha = look.alpha,
        });

        // 위험할 때 테두리도 붉게 뜀
        if (look.danger && look.beat > 0.01f)
            UiTheme.CardOutline(UiTheme.Grow(bar, (boss ? 3f : 8f) * scale), UiTheme.Fade(UiTheme.Danger, look.alpha * look.beat), Mathf.Max(1f, 1.5f * scale), 4f * scale);
    }
}
