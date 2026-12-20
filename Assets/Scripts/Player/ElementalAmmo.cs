using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 속성 탄환: 스킬로 2발을 받고, 받는 순간 한 발마다 속성이 무작위로 정해집니다(불 · 얼음 · 물 · 바람 · 땅).
/// T를 눌러 켜면 다음에 쏘는 총알부터 이 탄환이 나갑니다(최대 2개 보유, 넘치면 가장 오래된 것이 최근 것으로 교체). 쏠 때마다 일반 탄(6발)도 한 발씩 줄고, 장전 중에는 쏠 수 없습니다. 남은 속성 탄환은 재장전해도 그대로 남습니다.
/// 속성별 효과는 PlayerGun(물: 관통 · 큰 피해)과 BossStatus(얼음 둔화 · 불 화상 · 바람 출혈 · 땅 경직)가 만듭니다.
/// PlayerGun이 자동으로 붙입니다. 수치는 모두 임시 값입니다.
/// </summary>
public class ElementalAmmo : MonoBehaviour
{
    [Tooltip("스킬 한 번에 받는 탄환 수")]
    public int grantCount = 2;
    [Tooltip("한 번에 가질 수 있는 최대 수. 넘치면 가장 오래된 것부터 새 것으로 교체됨")]
    public int maxCount = 2;
    [Tooltip("이 키를 누르면 다음 탄환부터 속성 탄환을 씀 (다시 누르면 일반 탄)")]
    public UnityEngine.InputSystem.Key key = UnityEngine.InputSystem.Key.T;

    /// <summary>다음에 쏘는 탄환이 속성 탄환인지 (T로 켬)</summary>
    public bool Armed { get; private set; }

    readonly List<Element> _queue = new List<Element>();
    public int Count => _queue.Count;
    public Element? Next => _queue.Count > 0 ? _queue[0] : (Element?)null;

    static readonly Element[] All = (Element[])System.Enum.GetValues(typeof(Element));

    public static ElementalAmmo Of(GameObject player) =>
        player.TryGetComponent(out ElementalAmmo ammo) ? ammo : player.AddComponent<ElementalAmmo>();

    /// <summary>탄환을 받음. 한 발마다 속성을 무작위로 정해 받은 속성들을 돌려줌</summary>
    public List<Element> Grant()
    {
        var rolled = new List<Element>();
        for (int i = 0; i < grantCount; i++)
        {
            var element = All[Random.Range(0, All.Length)];
            _queue.Add(element);
            rolled.Add(element);
        }
        // 가진 수를 넘치면 가장 오래된 것부터 버리고 최근 것만 남김
        while (_queue.Count > maxCount) _queue.RemoveAt(0);
        while (rolled.Count > maxCount) rolled.RemoveAt(0);
        return rolled;
    }

    /// <summary>다음 탄환을 꺼냄 (없으면 false)</summary>
    public bool TryTake(out Element element)
    {
        element = default;
        if (_queue.Count == 0) return false;
        element = _queue[0];
        _queue.RemoveAt(0);
        if (_queue.Count == 0) Armed = false;   // 다 쓰면 일반 탄으로 돌아감
        return true;
    }

    public void Clear() { _queue.Clear(); Armed = false; }

    void Update()
    {
        if (GameMenu.IsOpen || Time.timeScale <= 0f) return;
        var kb = UnityEngine.InputSystem.Keyboard.current;
        if (kb != null && kb[key].wasPressedThisFrame && _queue.Count > 0)
        {
            Armed = !Armed;
            Sfx.Play(Armed ? "Element_Arm" : "Element_Disarm");
        }
    }

    public static Color ColorOf(Element element)
    {
        switch (element)
        {
            case Element.Fire: return new Color(1f, 0.45f, 0.1f);
            case Element.Ice: return new Color(0.55f, 0.92f, 1f);
            case Element.Water: return new Color(0.2f, 0.5f, 1f);
            case Element.Wind: return new Color(0.55f, 1f, 0.7f);
            default: return new Color(0.78f, 0.58f, 0.32f);   // 땅
        }
    }

    public static string NameOf(Element element)
    {
        switch (element)
        {
            case Element.Fire: return "불";
            case Element.Ice: return "얼음";
            case Element.Water: return "물";
            case Element.Wind: return "바람";
            default: return "땅";
        }
    }

    /// <summary>탄환 효과를 한 줄로 (화면 글자용)</summary>
    public static string EffectOf(Element element)
    {
        switch (element)
        {
            case Element.Fire: return "화염";
            case Element.Ice: return "둔화";
            case Element.Water: return "관통";
            case Element.Wind: return "출혈";
            default: return "경직";
        }
    }

    // 남은 탄환을 화면 오른쪽 아래(탄 실린더 위)에 작은 카드로 보여 줌. 맨 왼쪽이 다음에 나가는 탄환
    void OnGUI()
    {
        if (_queue.Count == 0 || GameMenu.IsOpen || Event.current.type != EventType.Repaint) return;
        float scale = Screen.height / 720f;
        float w = 54f * scale, h = 24f * scale, gap = 8f * scale;
        float totalWidth = _queue.Count * w + (_queue.Count - 1) * gap;
        float x = Screen.width - 44f * scale - totalWidth;
        float y = Screen.height - 160f * scale;

        var style = UiTheme.Style(UiTheme.Face.Black, 14f * scale, TextAnchor.MiddleCenter);
        for (int i = 0; i < _queue.Count; i++)
        {
            var rect = new Rect(x + i * (w + gap), y, w, h);
            Color c = ColorOf(_queue[i]);
            float a = Armed ? (i == 0 ? 1f : 0.8f) : 0.45f;
            UiTheme.Card(UiTheme.Grow(rect, 1.5f * scale), UiTheme.Fade(UiTheme.Ink, 0.6f), 6f * scale);
            UiTheme.Card(rect, new Color(c.r, c.g, c.b, a), 5f * scale);
            if (i == 0 && Armed) UiTheme.CardOutline(UiTheme.Grow(rect, 3f * scale), UiTheme.Accent, Mathf.Max(1f, 1.5f * scale), 7f * scale);
            UiTheme.Label(rect, NameOf(_queue[i]), style, UiTheme.Ink, 0f);
        }

        // 위 안내: 켜져 있으면 "다음 탄: 속성", 꺼져 있으면 T로 켜라는 글자
        var hint = UiTheme.Style(UiTheme.Face.Bold, 13f * scale, TextAnchor.MiddleRight);
        string text = Armed ? "다음 탄: 속성 탄환 (T로 끔)" : "T: 속성 탄환 쓰기";
        var hintRect = new Rect(x - 200f * scale, y - 24f * scale, totalWidth + 200f * scale, 20f * scale);
        UiTheme.Label(hintRect, text, hint, Armed ? UiTheme.Accent : new Color(1f, 1f, 1f, 0.8f), 0.7f, 1f * scale);
    }
}
