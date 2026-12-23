using UnityEngine;

/// <summary>
/// 처음 하는 사람을 위한 "게임 방법" 카드 여섯 장: 눈 · 기절 · 카드 던지기 · Q 스킬 · 피하기 · 바닥의 고리.
/// 처음 한 번은 보스가 등장한 뒤 싸움이 시작되기 전에(게임은 멈춤) 나오고, 그 뒤에는 일시정지의 "게임 방법"에서 봅니다(GameMenu).
/// 싸우는 동안에는 설명 문장을 띄우지 않습니다 (docs/intent/less-hint-text.md).
/// </summary>
public static class BeginnerGuide
{
    /// <summary>카드 여섯 장이 차지하는 높이 (1280×720 기준)</summary>
    public const float Height = CellHeight * Rows + Gap * (Rows - 1);

    const float CellHeight = 112f, Gap = 12f, IconWidth = 88f;
    const int Rows = 3;
    const string SeenKey = "guideSeen";

    /// <summary>싸움 전에 나오는 안내를 이미 봤는지 (게임을 다시 켜도 유지)</summary>
    public static bool Seen
    {
        get => PlayerPrefs.GetInt(SeenKey, 0) == 1;
        set
        {
            PlayerPrefs.SetInt(SeenKey, value ? 1 : 0);
            PlayerPrefs.Save();
        }
    }

    enum Icon { Eye, Star, Ring, Key }

    struct Tip
    {
        public Icon icon;
        public string key, title, body;
    }

    static readonly Tip[] Tips =
    {
        new Tip { icon = Icon.Eye, title = "입 안의 눈을 쏘세요", body = "총은 눈에 맞아야 체력이 깎입니다.\n데스웜이 나를 마주 볼 때 노리세요." },
        new Tip { icon = Icon.Star, title = "몸을 쏘면 기절합니다", body = "몸에 맞으면 보스 체력 위의 별 게이지가 찹니다.\n가득 차면 쓰러지고, 그동안은 몸을 쏴도 체력이 깎입니다." },
        new Tip { icon = Icon.Key, key = "E", title = "쓰러지면 얼굴 앞에서 E", body = "눈에 카드를 던져 큰 피해를 줍니다.\n한 번 쓰러질 때마다 한 번 쓸 수 있습니다." },
        new Tip { icon = Icon.Key, key = "Q", title = "마나가 절반 모이면 Q", body = "보스를 맞히면 보라색 마나가 찹니다.\n스킬은 무작위라서 보스가 회복하는 결과도 있습니다." },
        new Tip { icon = Icon.Key, key = "C", title = "C로 미끄러져 피하세요", body = "미끄러지기 시작하는 순간에는 대부분의 공격을 피합니다.\n바닥에 퍼지는 충격파는 Space로 뛰어넘으세요." },
        new Tip { icon = Icon.Ring, title = "바닥의 고리에서 벗어나세요", body = "고리가 뜬 자리로 곧 데스웜이 솟아오릅니다.\n고리가 다 차기 전에 밖으로 나가세요." },
    };

    /// <summary>흰 카드 판 안에 두 단으로 그림 (Repaint에서만). s = 화면 배율</summary>
    public static void Draw(Rect area, float s)
    {
        if (Event.current.type != EventType.Repaint) return;
        float width = (area.width - Gap * s) * 0.5f;
        for (int i = 0; i < Tips.Length; i++)
        {
            int column = i % 2, row = i / 2;
            DrawTip(Tips[i], new Rect(area.x + column * (width + Gap * s), area.y + row * (CellHeight + Gap) * s, width, CellHeight * s), s);
        }
    }

    static void DrawTip(in Tip tip, Rect cell, float s)
    {
        UiTheme.Card(cell, UiTheme.CardRow, 10f * s);
        DrawIcon(tip, new Vector2(cell.x + IconWidth * 0.5f * s, cell.center.y), s);
        float x = cell.x + IconWidth * s, width = cell.xMax - 16f * s - x;
        UiTheme.Label(new Rect(x, cell.y + 17f * s, width, 26f * s), tip.title,
            UiTheme.Style(UiTheme.Face.Black, 18f * s), UiTheme.Ink, 0f);
        UiTheme.Label(new Rect(x, cell.y + 46f * s, width, cell.height - 50f * s), tip.body,
            UiTheme.Style(UiTheme.Face.Body, 15f * s, TextAnchor.UpperLeft, true), UiTheme.CardSub, 0f);
    }

    static readonly Color EyeYellow = new Color32(255, 205, 74, 255);

    static void DrawIcon(in Tip tip, Vector2 at, float s)
    {
        switch (tip.icon)
        {
            case Icon.Eye: // 지렁이의 노란 눈
                Picture(at, 56f * s, UiTheme.Disc, UiTheme.Ink);
                Picture(at, 49f * s, UiTheme.Disc, EyeYellow);
                Picture(at, 23f * s, UiTheme.Disc, UiTheme.Ink);
                break;
            case Icon.Star: // 기절 게이지의 별
                Picture(at, 62f * s, UiTheme.Star, UiTheme.Ink);
                Picture(at, 47f * s, UiTheme.Star, UiTheme.Accent);
                break;
            case Icon.Ring: // 바닥의 경고 고리
                Picture(at, 34f * s, UiTheme.Disc, UiTheme.Fade(UiTheme.Danger, 0.35f));
                Picture(at, 58f * s, UiTheme.Ring, UiTheme.Danger);
                break;
            default:
                UiTheme.KeyCap(at, tip.key, true, 2f * s);
                break;
        }
    }

    static void Picture(Vector2 at, float size, Texture2D picture, Color color) =>
        UiTheme.Draw(new Rect(at.x - size * 0.5f, at.y - size * 0.5f, size, size), picture, color);
}
