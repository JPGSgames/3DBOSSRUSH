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

    float _grantedAt = -100f;   // 받은 직후에만 누를 키를 눈에 띄게 함

    readonly List<Element> _queue = new List<Element>();
    public int Count => _queue.Count;
    public Element? Next => _queue.Count > 0 ? _queue[0] : (Element?)null;

    static readonly Element[] All = (Element[])System.Enum.GetValues(typeof(Element));

    public static ElementalAmmo Of(GameObject player) =>
        player.TryGetComponent(out ElementalAmmo ammo) ? ammo : player.AddComponent<ElementalAmmo>();

    /// <summary>탄환을 받음. 속성은 한 발마다 무작위</summary>
    public void Grant()
    {
        _grantedAt = Time.time;
        for (int i = 0; i < grantCount; i++) _queue.Add(All[Random.Range(0, All.Length)]);
        // 가진 수를 넘치면 가장 오래된 것부터 버리고 최근 것만 남김
        while (_queue.Count > maxCount) _queue.RemoveAt(0);
    }

    /// <summary>정한 속성의 탄환을 받음 (시험 키)</summary>
    public void Grant(Element element)
    {
        _grantedAt = Time.time;
        for (int i = 0; i < grantCount; i++) _queue.Add(element);
        while (_queue.Count > maxCount) _queue.RemoveAt(0);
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

    // 남은 탄환을 화면 오른쪽 아래(탄 실린더 위)에 속성 무늬 카드로 보여 줌. 맨 왼쪽이 다음에 나가는 탄환.
    // T로 켜면 밝아지며 맨 왼쪽 카드가 올라오고, 꺼져 있으면 어두움. 받은 직후 몇 초는 누를 키(T)가 커졌다 작아졌다 함
    void OnGUI()
    {
        if (_queue.Count == 0 || GameMenu.IsOpen || BeamCutscene.Playing || KillSilhouette.Playing || Event.current.type != EventType.Repaint) return;
        float scale = Screen.height / 720f, step = 46f * scale;
        int n = _queue.Count;
        float right = Screen.width - 66f * scale, y = Screen.height - 176f * scale;
        var old = GUI.matrix;
        for (int i = n - 1; i >= 0; i--)   // 다음 탄환이 맨 위에 오게 뒤에서부터
        {
            bool next = i == 0 && Armed;
            var at = new Vector2(right - (n - 1 - i) * step, y - (next ? 10f * scale : 0f));
            Color face = ColorOf(_queue[i]);
            if (!Armed) face = Color.Lerp(face, UiTheme.Ink, 0.5f);
            UiTheme.PlayingCard(at, 60f * scale, (i - (n - 1) * 0.5f) * 10f, 1f, face, Armed ? UiTheme.Text : UiTheme.Muted, UiTheme.Ink, scale);
            UiTheme.DrawElement(_queue[i], at, 32f * scale, Armed ? Color.white : UiTheme.Muted);
            GUI.matrix = old;
        }

        var cap = new Vector2(right - (n - 1) * step - 42f * scale, y);
        float since = Time.time - _grantedAt;
        bool call = !Armed && since < 5f;
        float beat = call ? Mathf.Abs(Mathf.Sin(since * Mathf.PI * 1.4f)) : 0f;
        UiTheme.KeyCap(cap, key.ToString(), Armed || call, scale * (1f + 0.45f * beat));
    }
}
