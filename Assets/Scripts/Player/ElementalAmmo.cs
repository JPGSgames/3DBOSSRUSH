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
        if (kb != null && kb[key].wasPressedThisFrame && _queue.Count > 0) Armed = !Armed;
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

    // 남은 탄환을 화면 오른쪽 아래(탄 수 위)에 칸으로 보여 줌. 맨 왼쪽이 다음에 나가는 탄환
    void OnGUI()
    {
        if (_queue.Count == 0 || GameMenu.IsOpen) return;
        float scale = Screen.height / 720f;
        float w = 54f * scale, h = 28f * scale, gap = 6f * scale;
        float totalWidth = _queue.Count * w + (_queue.Count - 1) * gap;
        float x = Screen.width - 30f * scale - totalWidth;
        float y = Screen.height - 24f * scale - 70f * scale;

        var style = new GUIStyle(GUI.skin.label)
        {
            fontSize = Mathf.RoundToInt(16 * scale),
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        };
        var old = GUI.color;
        for (int i = 0; i < _queue.Count; i++)
        {
            var rect = new Rect(x + i * (w + gap), y, w, h);
            Color c = ColorOf(_queue[i]);
            GUI.color = new Color(0f, 0f, 0f, 0.55f);
            GUI.DrawTexture(new Rect(rect.x - 2f * scale, rect.y - 2f * scale, rect.width + 4f * scale, rect.height + 4f * scale), Texture2D.whiteTexture);
            GUI.color = new Color(c.r, c.g, c.b, Armed ? (i == 0 ? 1f : 0.8f) : 0.45f);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = old;
            style.normal.textColor = Color.black;
            GUI.Label(rect, NameOf(_queue[i]), style);
        }
        GUI.color = old;

        // 아래 안내: 켜져 있으면 "다음 탄: 속성", 꺼져 있으면 T로 켜라는 글자
        var hint = new GUIStyle(style) { fontSize = Mathf.RoundToInt(14 * scale), alignment = TextAnchor.MiddleRight };
        string text = Armed ? "다음 탄: 속성 탄환 (T로 끔)" : "T: 속성 탄환 쓰기";
        var hintRect = new Rect(x - 200f * scale, y + h + 4f * scale, totalWidth + 200f * scale, 22f * scale);
        hint.normal.textColor = Color.black;
        GUI.Label(new Rect(hintRect.x + 1f, hintRect.y + 1f, hintRect.width, hintRect.height), text, hint);
        hint.normal.textColor = Armed ? new Color(1f, 0.95f, 0.5f) : new Color(1f, 1f, 1f, 0.8f);
        GUI.Label(hintRect, text, hint);
    }
}
