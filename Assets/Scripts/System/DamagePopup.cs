using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 맞은 자리에 뜨는 상자와 피해 숫자. 누가 맞았는지 한눈에 알 수 있게 자리 · 색 · 글자 · 움직임을 모두 다르게 합니다.
/// 보스가 맞음(내가 준 피해): 맞은 곳(모르면 보스 몸 위)에 흰 "HIT" 상자 + 노란 숫자. 헤드샷은 노란 "HEADSHOT" 상자로 조금 크게. 위로 떠오름.
/// 내가 맞음(내가 받은 피해): 캐릭터 옆에 하트가 붙은 큰 빨간 "피격" 상자 + "-15". 좌우로 떨고 아래로 떨어짐.
/// 빔 · 도트처럼 잘게 이어지는 피해는 같은 대상의 상자 하나에 모아 숫자가 늘어남.
/// 0.9초(내가 맞은 것은 1.2초) 뒤 사라지고, 메뉴 · 빔 컷신 중에는 그리지 않습니다. 크기 · 시간은 모두 임시 값입니다.
/// </summary>
public class DamagePopup : MonoBehaviour
{
    public enum Kind { Boss, Head, Dot, Player, PlayerDot }

    class Popup
    {
        public Object owner;
        public Transform follow;   // 위치를 따라갈 대상 (null이면 world에 고정)
        public Vector3 world;      // follow 기준 오프셋, 또는 고정 위치
        public Kind kind;
        public int amount;
        public float born, lastAdd;
        public Vector2 jitter;
        public bool Mine => kind == Kind.Player || kind == Kind.PlayerDot;   // 내가 받은 피해
        public float Life => kind == Kind.Player ? 1.2f : 0.9f;
    }

    const float MergeWindow = 0.25f, Rise = 46f, Fall = 34f;
    const float PlayerSide = 105f;   // 내가 맞은 표시를 캐릭터 왼쪽으로 띄우는 거리 (720p 픽셀). 조준선 · 보스 쪽 숫자와 겹치지 않게
    const int MaxPopups = 24;

    static DamagePopup _instance;
    static readonly List<Popup> _popups = new List<Popup>();
    static Vector3 _anchor;
    static float _anchorAt = -1f;

    /// <summary>다음 보스 피해가 뜰 자리 (총알이 맞은 곳). 바로 뒤의 피해에만 쓰임</summary>
    public static void Anchor(Vector3 point)
    {
        _anchor = point;
        _anchorAt = Time.unscaledTime;
    }

    /// <summary>보스가 받은 피해</summary>
    public static void Boss(BossTarget boss, int amount, bool head, bool dot)
    {
        if (boss == null || amount <= 0) return;
        bool anchored = Time.unscaledTime - _anchorAt < 0.05f;
        _anchorAt = -1f;
        Vector3 at = anchored ? _anchor : boss.LockPoint;
        Spawn(boss, null, at, dot ? Kind.Dot : head ? Kind.Head : Kind.Boss, amount, !anchored);
    }

    /// <summary>플레이어가 받은 피해 (캐릭터 왼쪽에 뜸)</summary>
    public static void Player(Transform player, int amount, bool dot)
    {
        if (player == null || amount <= 0) return;
        Spawn(player, player, Vector3.up * 1.5f, dot ? Kind.PlayerDot : Kind.Player, amount, true);
    }

    static void Spawn(Object owner, Transform follow, Vector3 world, Kind kind, int amount, bool merge)
    {
        if (!Application.isPlaying) return;
        if (_instance == null)
        {
            var go = new GameObject("DamagePopup");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<DamagePopup>();
        }
        float now = Time.unscaledTime;
        // 이어지는 피해(빔 · 도트 · 위치를 모르는 피해)는 방금 뜬 같은 대상 · 같은 종류의 상자에 더함
        if (merge || kind == Kind.Dot || kind == Kind.PlayerDot)
            for (int i = _popups.Count - 1; i >= 0; i--)
            {
                var p = _popups[i];
                if (p.owner == owner && p.kind == kind && now - p.lastAdd < MergeWindow)
                {
                    p.amount += amount;
                    p.lastAdd = now;
                    if (now - p.born > p.Life * 0.5f) p.born = now - p.Life * 0.25f;   // 오래 이어지면 사라지지 않게 붙잡아 둠
                    return;
                }
            }
        if (_popups.Count >= MaxPopups) _popups.RemoveAt(0);
        _popups.Add(new Popup
        {
            owner = owner, follow = follow, world = world, kind = kind, amount = amount,
            born = now, lastAdd = now,
            // 연달아 맞아도 숫자가 겹치지 않게 조금씩 흩뜨림
            jitter = new Vector2(Random.Range(-18f, 18f), Random.Range(-8f, 8f)),
        });
    }

    /// <summary>새 게임 · 다시 도전 때 남은 상자를 지움</summary>
    public static void Clear() => _popups.Clear();

    void OnGUI()
    {
        if (Event.current.type != EventType.Repaint || _popups.Count == 0) return;
        float now = Time.unscaledTime;
        _popups.RemoveAll(p => now - p.born > p.Life || (p.follow == null && p.Mine));
        if (GameMenu.IsOpen || BeamCutscene.Playing || KillSilhouette.Playing) return;
        var cam = Camera.main;
        if (cam == null) return;

        float scale = Screen.height / 720f;
        foreach (var p in _popups)
        {
            Vector3 world = p.follow ? p.follow.position + p.world : p.world;
            Vector3 screen = cam.WorldToScreenPoint(world);
            if (screen.z <= 0f) continue;
            float t = (now - p.born) / p.Life;
            float pop = 1f + 0.35f * Mathf.Clamp01(1f - (now - p.lastAdd) / 0.12f);   // 뜰 때 · 숫자가 늘 때 톡 커짐
            float alpha = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.65f, 1f, t));
            float ease = 1f - (1f - t) * (1f - t);
            var centre = new Vector2(screen.x, Screen.height - screen.y) + p.jitter * scale;
            if (p.Mine)
            {
                // 내가 맞음: 캐릭터 왼쪽에서 좌우로 떨다가 아래로 떨어짐. 화면 밖으로 나가지 않게
                float shake = 9f * Mathf.Clamp01(1f - (now - p.lastAdd) / 0.3f) * Mathf.Sin(now * 80f);
                centre += new Vector2(shake - PlayerSide, Fall * ease) * scale;
                centre.x = Mathf.Clamp(centre.x, 110f * scale, Screen.width - 110f * scale);
                centre.y = Mathf.Clamp(centre.y, 160f * scale, Screen.height - 130f * scale);
                DrawMine(p, centre, scale * pop, alpha);
            }
            else
            {
                // 위를 올려다볼 때 보스 체력바 · 기절 게이지에 가리지 않게 그 아래까지만 올라감
                centre.y = Mathf.Max(centre.y - Rise * ease * scale, 138f * scale + p.jitter.y * scale);
                DrawBoss(p, centre, scale * pop, alpha);
            }
        }
        GUI.color = Color.white;
    }

    static readonly Color BossDot = new Color(1f, 0.78f, 0.45f);

    // 보스가 맞음: 흰(헤드샷은 노란) 상자에 먹색 글자 + 노란 숫자
    static void DrawBoss(Popup p, Vector2 centre, float scale, float alpha)
    {
        bool head = p.kind == Kind.Head;
        string number = p.amount.ToString();
        if (p.kind == Kind.Dot) { DrawSmall(number, centre, scale, UiTheme.Fade(BossDot, alpha)); return; }

        var numberStyle = UiTheme.Style(UiTheme.Face.DisplayItalic, (head ? 32f : 26f) * scale);
        var labelStyle = UiTheme.Style(UiTheme.Face.DisplayItalic, (head ? 14f : 15f) * scale, TextAnchor.MiddleCenter);
        string label = head ? "HEADSHOT" : "HIT";
        float numberWidth = UiTheme.Width(number, numberStyle), labelWidth = UiTheme.Width(label, labelStyle) + 14f * scale;
        float boxHeight = 22f * scale, gap = 6f * scale;
        // 상자와 숫자를 합친 폭의 가운데가 centre
        var box = new Rect(centre.x - (labelWidth + gap + numberWidth) / 2f, centre.y - boxHeight / 2f, labelWidth, boxHeight);
        UiTheme.Card(UiTheme.Grow(box, 2f * scale), UiTheme.Fade(UiTheme.Ink, alpha), 5f * scale);
        UiTheme.Card(box, UiTheme.Fade(head ? UiTheme.Gold : UiTheme.Text, alpha), 4f * scale);
        UiTheme.Label(box, label, labelStyle, UiTheme.Fade(UiTheme.Ink, alpha), 0f);
        Number(number, box.xMax + gap, centre.y, numberWidth, numberStyle, UiTheme.Fade(UiTheme.GoldText, alpha), 1.6f * scale);
    }

    // 내가 맞음: 하트가 붙은 빨간 상자 하나에 "피격 -15"를 통째로 넣어 크게
    static void DrawMine(Popup p, Vector2 centre, float scale, float alpha)
    {
        string number = "-" + p.amount;
        if (p.kind == Kind.PlayerDot) { DrawSmall(number, centre, scale, UiTheme.Fade(UiTheme.Danger, alpha)); return; }

        const string label = "피격";
        var numberStyle = UiTheme.Style(UiTheme.Face.DisplayItalic, 34f * scale);
        var labelStyle = UiTheme.Style(UiTheme.Face.Black, 17f * scale);
        float numberWidth = UiTheme.Width(number, numberStyle), labelWidth = UiTheme.Width(label, labelStyle);
        float heart = 18f * scale, pad = 11f * scale, gap = 7f * scale, height = 40f * scale;
        float width = pad + heart + gap + labelWidth + gap + numberWidth + pad;
        var box = new Rect(centre.x - width / 2f, centre.y - height / 2f, width, height);
        UiTheme.Card(UiTheme.Grow(box, 5f * scale), UiTheme.Fade(UiTheme.Ink, alpha), 10f * scale);
        UiTheme.Card(UiTheme.Grow(box, 2f * scale), UiTheme.Fade(UiTheme.Text, alpha), 8f * scale);
        UiTheme.Card(box, UiTheme.Fade(MineRed, alpha), 7f * scale);
        float x = box.x + pad;
        UiTheme.DrawSuit(PaperCanvas.Suit.Heart, new Vector2(x + heart / 2f, centre.y), heart, UiTheme.Fade(UiTheme.Text, alpha));
        x += heart + gap;
        UiTheme.Label(new Rect(x, box.y, labelWidth + 4f, height), label, labelStyle, UiTheme.Fade(UiTheme.Text, alpha), 0f);
        x += labelWidth + gap;
        Number(number, x, centre.y, numberWidth, numberStyle, UiTheme.Fade(UiTheme.Text, alpha), 1.4f * scale);
    }

    static readonly Color MineRed = new Color32(214, 16, 44, 255);

    // 도트는 상자 없이 작은 숫자만 (보스는 주황, 나는 빨간 "-2")
    static void DrawSmall(string number, Vector2 centre, float scale, Color color)
    {
        var style = UiTheme.Style(UiTheme.Face.DisplayItalic, 20f * scale);
        float width = UiTheme.Width(number, style);
        Number(number, centre.x - width / 2f, centre.y, width, style, color, 1.4f * scale);
    }

    static void Number(string number, float left, float centreY, float width, GUIStyle style, Color color, float outline)
    {
        float height = style.fontSize * 1.5f;
        UiTheme.InkLabel(new Rect(left, centreY - height / 2f, width + 6f, height), number, style, color, outline);
    }
}
