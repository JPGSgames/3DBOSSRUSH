using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 맞은 자리에 뜨는 "HIT" 상자와 피해 숫자.
/// 보스가 맞으면 맞은 곳(모르면 보스 몸 위)에 진홍 상자 + 흰 숫자, 헤드샷은 분홍으로 조금 크게.
/// 플레이어가 맞으면 캐릭터 머리 위에 먹색 상자 + 붉은 "-15".
/// 빔 · 도트처럼 잘게 이어지는 피해는 같은 대상의 상자 하나에 모아 숫자가 늘어남.
/// 떠오르며 0.9초 뒤 사라지고, 메뉴 · 빔 컷신 중에는 그리지 않습니다. 크기 · 시간은 모두 임시 값입니다.
/// </summary>
public class DamagePopup : MonoBehaviour
{
    public enum Kind { Boss, Head, Dot, Player }

    class Popup
    {
        public Object owner;
        public Transform follow;   // 위치를 따라갈 대상 (null이면 world에 고정)
        public Vector3 world;      // follow 기준 오프셋, 또는 고정 위치
        public Kind kind;
        public int amount;
        public float born, lastAdd;
        public Vector2 jitter;
    }

    const float Life = 0.9f, MergeWindow = 0.25f, Rise = 46f;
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

    /// <summary>플레이어가 받은 피해 (머리 위에 뜸)</summary>
    public static void Player(Transform player, int amount, bool dot)
    {
        if (player == null || amount <= 0) return;
        Spawn(player, player, Vector3.up * 2.1f, dot ? Kind.Dot : Kind.Player, amount, true);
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
        if (merge || kind == Kind.Dot)
            for (int i = _popups.Count - 1; i >= 0; i--)
            {
                var p = _popups[i];
                if (p.owner == owner && p.kind == kind && now - p.lastAdd < MergeWindow)
                {
                    p.amount += amount;
                    p.lastAdd = now;
                    if (now - p.born > Life * 0.5f) p.born = now - Life * 0.25f;   // 오래 이어지면 사라지지 않게 붙잡아 둠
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
        _popups.RemoveAll(p => now - p.born > Life || (p.follow == null && p.kind == Kind.Player));
        if (GameMenu.IsOpen || BeamCutscene.Playing) return;
        var cam = Camera.main;
        if (cam == null) return;

        float scale = Screen.height / 720f;
        foreach (var p in _popups)
        {
            Vector3 world = p.follow ? p.follow.position + p.world : p.world;
            Vector3 screen = cam.WorldToScreenPoint(world);
            if (screen.z <= 0f) continue;
            float t = (now - p.born) / Life;
            float pop = 1f + 0.35f * Mathf.Clamp01(1f - (now - p.lastAdd) / 0.12f);   // 뜰 때 · 숫자가 늘 때 톡 커짐
            float alpha = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.65f, 1f, t));
            float up = Rise * (1f - (1f - t) * (1f - t)) * scale;
            var centre = new Vector2(screen.x, Screen.height - screen.y) + p.jitter * scale + Vector2.down * up;
            Draw(p, centre, scale * pop, alpha);
        }
        GUI.color = Color.white;
    }

    static void Draw(Popup p, Vector2 centre, float scale, float alpha)
    {
        bool player = p.kind == Kind.Player, head = p.kind == Kind.Head, dot = p.kind == Kind.Dot;
        string number = player ? "-" + p.amount : p.amount.ToString();
        float size = head ? 30f : dot ? 18f : 26f;
        var numberStyle = UiTheme.Style(UiTheme.Face.DisplayItalic, size * scale);
        float numberWidth = UiTheme.Width(number, numberStyle);
        Color numberColor = player ? UiTheme.Danger : head ? UiTheme.Accent : dot ? new Color(1f, 0.78f, 0.45f) : UiTheme.Text;

        if (dot)
        {
            // 도트는 상자 없이 작은 숫자만
            float h = size * scale * 1.5f;
            UiTheme.InkLabel(new Rect(centre.x - numberWidth / 2f, centre.y - h / 2f, numberWidth + 6f, h), number, numberStyle, UiTheme.Fade(numberColor, alpha), 1.4f * scale);
            return;
        }

        // [HIT] 상자 + 숫자. 둘을 합친 폭의 가운데가 centre
        string label = head ? "HEADSHOT" : "HIT";
        var labelStyle = UiTheme.Style(UiTheme.Face.DisplayItalic, (head ? 13f : 15f) * scale, TextAnchor.MiddleCenter);
        float labelWidth = UiTheme.Width(label, labelStyle) + 14f * scale;
        float boxHeight = 22f * scale, gap = 6f * scale;
        float left = centre.x - (labelWidth + gap + numberWidth) / 2f;
        var box = new Rect(left, centre.y - boxHeight / 2f, labelWidth, boxHeight);
        Color fill = player ? UiTheme.Ink : head ? UiTheme.Hot : UiTheme.Crimson;
        Color edge = player ? UiTheme.Danger : UiTheme.Ink;
        UiTheme.Card(UiTheme.Grow(box, 2f * scale), UiTheme.Fade(edge, alpha), 5f * scale);
        UiTheme.Card(box, UiTheme.Fade(fill, alpha), 4f * scale);
        UiTheme.Label(box, label, labelStyle, UiTheme.Fade(player ? UiTheme.Danger : UiTheme.Text, alpha), 0f);

        float height = size * scale * 1.5f;
        UiTheme.InkLabel(new Rect(box.xMax + gap, centre.y - height / 2f, numberWidth + 6f, height), number, numberStyle, UiTheme.Fade(numberColor, alpha), 1.6f * scale);
    }
}
