using UnityEngine;

/// <summary>
/// 큰 트럼프 카드: 시작 · 승리 · 패배 장면에서 C가 쏘거나 잘리는 카드 (의도 docs/intent/card-scenes.md).
/// 카드는 모두 (0, 0)이 가운데이고, 잘린 반쪽은 가운데를 지나는 곧은 선으로 나눔.
/// </summary>
public sealed partial class PaperCanvas
{
    /// <summary>카드 한 장의 크기 (테두리 빼고)</summary>
    public const float CardW = 400f, CardH = 556f;
    /// <summary>카드 그림 파일(Resources/Result/Card*)이 놓이는 자리. 둘레에 30씩 여백이 있음</summary>
    static readonly Rect CardMap = new Rect(-CardW * 0.5f - 30f, -CardH * 0.5f - 30f, CardW + 60f, CardH + 60f);

    public static readonly Color32 Paper = new Color32(250, 246, 248, 255);

    readonly Vector2[] _clip = new Vector2[512];

    /// <summary>길을 (0, 0)을 지나는 기울기 angle의 선으로 잘라 위쪽(top)이나 아래쪽만 남김. 볼록한 길에만</summary>
    void ClipHalf(float angle, bool top)
    {
        float nx = -Sin(angle), ny = Cos(angle);
        if (top) { nx = -nx; ny = -ny; }
        int n = 0;
        for (int i = 0; i < _count; i++)
        {
            Vector2 a = _path[i], b = _path[(i + 1) % _count];
            float da = a.x * nx + a.y * ny, db = b.x * nx + b.y * ny;
            if (da >= 0f && n < _clip.Length) _clip[n++] = a;
            if (da >= 0f != db >= 0f && n < _clip.Length) _clip[n++] = Vector2.Lerp(a, b, da / (da - db));
        }
        System.Array.Copy(_clip, _path, n);
        _count = n;
    }

    /// <summary>볼록한 길을 그림으로 채움. map은 그림 전체가 놓이는 자리</summary>
    void FillImage(Texture texture, Rect map)
    {
        if (!texture || _count < 3) return;
        var tint = Faded(White);
        Use(Pass.Image, Picture(texture, 0f, 1f, false));
        int At(Vector2 p) => Vertex(p.x, p.y, tint, new Vector2((p.x - map.x) / map.width, 1f - (p.y - map.y) / map.height));
        int first = At(_path[0]), last = At(_path[1]);
        for (int i = 2; i < _count; i++)
        {
            int next = At(_path[i]);
            Triangle(first, last, next);
            last = next;
        }
    }

    void RectPath(Rect r)
    {
        Path();
        To(r.x, r.y);
        To(r.xMax, r.y);
        To(r.xMax, r.yMax);
        To(r.x, r.yMax);
    }

    void CardShadow(Color32 color, float angle = 0f, int half = 0)
    {
        const float w = CardW + 12f, h = CardH + 12f, r = 36f, q = Mathf.PI * 0.5f;
        Path();
        Arc(w * 0.5f - r, -h * 0.5f + r, r, r, -q, 0f, 6);
        Arc(w * 0.5f - r, h * 0.5f - r, r, r, 0f, q, 6);
        Arc(-w * 0.5f + r, h * 0.5f - r, r, r, q, q * 2f, 6);
        Arc(-w * 0.5f + r, -h * 0.5f + r, r, r, q * 2f, q * 3f, 6);
        if (half != 0) ClipHalf(angle, half < 0);
        if (_count >= 3) Fill(color);
    }

    /// <summary>
    /// 그림 카드 한 장과 어긋난 그림자. over를 주면 그 그림을 y = from 아래쪽에만 덧그림 (하트가 차 있는 만큼)
    /// </summary>
    public void Card(Texture face, float x, float y, float rot, Color32 shadow, Texture over = null, float from = 0f)
    {
        Save();
        Translate(x, y);
        Rotate(rot);
        Save();
        Translate(13f, 15f);
        CardShadow(shadow);
        Restore();
        RectPath(CardMap);
        FillImage(face, CardMap);
        if (over)
        {
            RectPath(new Rect(CardMap.x, from, CardMap.width, CardMap.yMax - from));
            FillImage(over, CardMap);
        }
        Restore();
    }

    /// <summary>
    /// 잘린 카드의 반쪽. cut은 화면에서 본 자른 선의 기울기, (dx, dy, turn)은 제자리에서 벌어진 만큼.
    /// 자른 자리에는 찢어진 흰 종이 결이 남음
    /// </summary>
    public void HalfCard(Texture face, float x, float y, float rot, float cut, bool top, float dx, float dy, float turn, Color32 shadow)
    {
        Save();
        Translate(x + dx + 13f, y + dy + 15f);
        Rotate(turn + rot);
        CardShadow(shadow, cut - rot, top ? -1 : 1);
        Restore();

        Save();
        Translate(x + dx, y + dy);
        Rotate(turn + rot);
        RectPath(CardMap);
        ClipHalf(cut - rot, top);
        FillImage(face, CardMap);
        Rotate(cut - rot);
        const int n = 24;
        float side = top ? -1f : 1f, l = CardW * 0.5f / Cos(cut - rot) + 5f;
        for (int i = 0; i <= n; i++)
        {
            float u = Mathf.Lerp(-l, l, i / (float)n);
            _left[i] = new Vector2(u, 0f);
            _right[i] = new Vector2(u, side * (3f + 5f * Rnd(i + 31f * side + 40f)));
        }
        FillStrip(n + 1, White);
        Restore();
    }

    /// <summary>시작 장면의 큰 A 카드. 무늬는 쏜 탄과 같고, 가운데 무늬는 뚫려서 뒤의 게임 화면(컷신)이 보임. zoom으로 구멍 속으로 들어감</summary>
    public void AceHole(Suit suit, float x, float y, float rot, float zoom)
    {
        const float w = CardW * 1.16f, h = CardH * 1.16f, line = 5f, corner = 46f;
        var print = suit == Suit.Heart || suit == Suit.Diamond ? Red : Ink;
        Save();
        Translate(x, y);
        Rotate(rot);
        Scale(zoom, zoom);
        Round(-w * 0.5f - line + 14f, -h * 0.5f - line + 17f, w + line * 2f, h + line * 2f, 39f, Ink);
        Round(-w * 0.5f - line, -h * 0.5f - line, w + line * 2f, h + line * 2f, 39f, Ink);
        Round(-w * 0.5f, -h * 0.5f, w, h, 34f, Paper);
        for (int i = 0; i < 2; i++)
        {
            Save();
            if (i == 1) Rotate(Mathf.PI);
            Text("A", -w * 0.5f + corner * 0.95f, -h * 0.5f + corner * 1.05f, corner * 1.25f, print, 0, UiTheme.Face.Display);
            DrawSuit(suit, -w * 0.5f + corner * 0.95f, -h * 0.5f + corner * 2.25f, corner, print);
            Restore();
        }
        for (int i = 0; i < 12; i++) // 뚫린 자리의 얇은 테두리 (둘레로 조금씩 밀어 그려 굵기가 고름)
            DrawSuit(suit, Cos(Tau * i / 12f) * 2.6f, Sin(Tau * i / 12f) * 2.6f, 343f, Hot);
        DrawSuit(suit, 0f, 0f, 343f, Ink, true);
        Restore();
    }
}
