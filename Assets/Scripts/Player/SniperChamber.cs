using UnityEngine;

/// <summary>
/// 저격총(SniperSkill)이 나와 있는 동안 오른쪽 아래의 탄 표시. PlayerGun.DrawAmmo가 평소 실린더 대신 그립니다.
///  - 변신: 실린더가 돌면서 약실들이 가운데로 모여 큰 약실 하나가 되고, 몸통은 진홍으로 물들며, 스페이드가 새겨진 큰 탄 한 발이 들어감. 숫자는 1.
///  - 조준: 실린더가 감기는 소리(Sniper_Notch)마다 한 칸씩 돌고, 준비되면 스페이드가 붉어짐. 그만두면 되감김.
///  - 격발: 살짝 밀리며 탄피가 튀어 나가고 빈 약실만 남음. 숫자는 0.
///  - 복귀: 거꾸로 약실이 갈라져 평소 실린더로 돌아감 (리볼버의 남은 탄은 그대로).
/// 크기는 실린더 반지름을 1로 본 값, 시간은 실제 초이며 모두 임시 값입니다.
/// </summary>
public class SniperChamber
{
    const float Hole = 0.66f, Shell = 0.57f;              // 큰 약실 · 큰 탄의 반지름
    const float Swap = 0.45f;                             // 변신의 이쯤에서 숫자가 바뀜
    const float CasingTime = 0.7f;                        // 쏜 뒤 탄피가 화면 밖으로 떨어지기까지

    float _turn;     // 조준하며 감긴 각도
    float _shade;    // 진홍 그림자의 진하기. 조준경의 검은 바탕에서는 끊긴 선처럼 보여서 숨김

    /// <summary>평소 실린더로 돌아온 뒤: 다음에 꺼낼 때 처음부터</summary>
    public void Reset() => _turn = _shade = 0f;

    /// <param name="angle">평소 실린더의 각도. 변신의 처음과 끝이 여기에 이어짐</param>
    /// <param name="number">리볼버의 남은 탄 (재장전 중이면 null)</param>
    public void Draw(in SniperSkill.HudLook look, Vector2 center, float r, float scale, float angle, int size, int spins, int loaded,
        Color color, string number, Color numberColor)
    {
        float u = look.open;
        bool spent = look.shot >= 0f;
        // 한 칸마다 툭 돌고 멈춤. 여섯 칸이 한 바퀴라 준비되면 스페이드가 다시 똑바로 섬
        _turn = Mathf.Lerp(_turn, look.notches * 60f, 1f - Mathf.Exp(-13f * Time.unscaledDeltaTime));

        var home = center;   // 반동에 흔들리지 않는 자리 (숫자 · 탄피)
        if (spent) center += new Vector2(7f, 5f) * (scale * Mathf.Exp(-8f * look.shot) * Mathf.Cos(17f * look.shot));

        float gather = PaperCanvas.InCubic(PaperCanvas.Seg(u, 0f, 0.5f));
        float hole = r * Mathf.LerpUnclamped(UiTheme.ChamberRadius, Hole, PaperCanvas.OutBack(PaperCanvas.Seg(u, 0.42f, 0.8f), 1.5f));
        float spin = angle - 360f * Mathf.SmoothStep(0f, 1f, PaperCanvas.Seg(u, 0f, 0.75f)) - 120f * PaperCanvas.Seg(u, 0.75f, 1f) + _turn;
        Color body = Color.Lerp(color, UiTheme.Crimson, PaperCanvas.Seg(u, 0.15f, 0.6f));

        var old = GUI.matrix;
        var texture = UiTheme.CylinderBody(size);
        float edge = 3f * scale;
        _shade = Mathf.MoveTowards(_shade, u > 0.5f && !SniperSkill.Scoped ? 1f : 0f, 8f * Time.unscaledDeltaTime);
        if (_shade > 0f) Turned(center + new Vector2(4f, 5f) * (scale * _shade), spin, r + edge, texture, UiTheme.Hot);   // 쓸 수 있는 Q 카드와 같은 진홍 그림자
        Turned(center, spin, r + edge, texture, UiTheme.Ink);
        Turned(center, spin, r, texture, body);
        if (u < 0.5f)
        {
            // 약실들이 가운데로 말려 듦. 탄은 그 전에 작아져 사라짐
            GUIUtility.RotateAroundPivot(spin + 126f * gather, center);
            PlayerGun.DrawRounds(center, r * UiTheme.ChamberOrbit * (1f - gather), r * UiTheme.ChamberRadius, size, spins, loaded, color,
                1f - PaperCanvas.Seg(u, 0.15f, 0.42f));
            GUI.matrix = old;
        }
        if (u > 0.42f)
        {
            Disc(center, hole + 3.2f * scale, Color.Lerp(body, PaperCanvas.Wine, PaperCanvas.Seg(u, 0.45f, 0.7f)));
            Disc(center, hole, PaperCanvas.Hollow);
            Disc(center + new Vector2(1.6f, 1.4f) * scale, hole - 2.2f * scale, UiTheme.Ink);   // 안쪽 벽이 초승달처럼 남음
        }

        float inserted = PaperCanvas.Seg(u, 0.6f, 1f);
        if (!spent && inserted > 0f)
        {
            float big = Mathf.Lerp(1.5f, 1f, PaperCanvas.OutCubic(inserted));   // 위에서 떨어져 꽂힘
            if (look.ready >= 0f) big *= 1f + 0.1f * Mathf.Exp(-6f * look.ready);
            Color spade = look.ready >= 0f ? Color.Lerp(UiTheme.Ink, UiTheme.Red, look.ready / 0.1f) : UiTheme.Ink;
            GUIUtility.RotateAroundPivot(_turn, center);
            Cartridge(center, r * Shell * big, scale, spade, PaperCanvas.Seg(inserted, 0f, 0.35f));
            GUI.matrix = old;
        }

        float t = look.shot;
        if (spent && t < CasingTime)
        {
            // 오른쪽 위로 튀어 빙글 돌며 떨어지는 탄피
            var at = home + new Vector2(88f * t, -250f * t + 620f * t * t) * scale;
            GUIUtility.ScaleAroundPivot(new Vector2(Mathf.Max(0.06f, Mathf.Abs(Mathf.Cos(13f * t))), 1f), at);
            GUIUtility.RotateAroundPivot(300f * t, at);
            Cartridge(at, r * Shell * Mathf.Lerp(1f, 0.62f, t / 0.5f), scale, UiTheme.Red, 1f);
            GUI.matrix = old;
        }

        if (u < Swap) PlayerGun.DrawAmmoNumber(home, r, scale, number, UiTheme.Fade(numberColor, 1f - u / Swap));
        else PlayerGun.DrawAmmoNumber(home, r, scale, spent ? "0" : "1", UiTheme.Fade(spent ? UiTheme.Danger : UiTheme.Text, PaperCanvas.Seg(u, Swap, 0.75f)));
    }

    // 뒤에서 본 큰 탄: 먹 테두리, 흰 탄피, 얇은 홈 하나, 가운데 스페이드
    static void Cartridge(Vector2 at, float r, float scale, Color spade, float alpha)
    {
        Disc(at, r + 2.2f * scale, UiTheme.Fade(UiTheme.Ink, alpha));
        Disc(at, r, UiTheme.Fade(UiTheme.Text, alpha));
        Disc(at, r * 0.89f, UiTheme.Fade(UiTheme.CardMute, alpha));
        Disc(at, r * 0.84f, UiTheme.Fade(UiTheme.Text, alpha));
        UiTheme.DrawSuit(PaperCanvas.Suit.Spade, at + new Vector2(0f, scale), r * 1.12f, UiTheme.Fade(spade, alpha));
    }

    static void Disc(Vector2 at, float r, Color color)
    {
        if (r > 0f) UiTheme.Draw(new Rect(at.x - r, at.y - r, r * 2f, r * 2f), UiTheme.WideDisc, color);
    }

    static void Turned(Vector2 at, float angle, float r, Texture2D texture, Color color)
    {
        var old = GUI.matrix;
        GUIUtility.RotateAroundPivot(angle, at);
        UiTheme.Draw(new Rect(at.x - r, at.y - r, r * 2f, r * 2f), texture, color);
        GUI.matrix = old;
    }
}
