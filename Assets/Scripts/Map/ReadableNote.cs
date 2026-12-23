using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>가까이에서 E를 누르면 글을 읽는 책. 다시 E를 누르거나 멀어지면 닫힙니다.</summary>
public class ReadableNote : MonoBehaviour
{
    public string title = "낡은 일기";
    [TextArea(3, 10)] public string body;
    public float range = 2.5f;

    Transform _player;
    bool _near, _open;
    GUIStyle _titleStyle, _bodyStyle;

    void Start()
    {
        var mover = FindFirstObjectByType<SimplePlayerMover>();
        if (mover != null) _player = mover.transform;
    }

    void Update()
    {
        if (_player == null) return;
        Vector3 d = _player.position - transform.position;
        d.y = 0f;
        _near = d.magnitude <= range;
        if (!_near) _open = false;
        var kb = Keyboard.current;
        if (_near && !GameMenu.IsOpen && kb != null && kb.eKey.wasPressedThisFrame) _open = !_open;
    }

    void OnGUI()
    {
        if (!_near || GameMenu.IsOpen || KillSilhouette.Playing) return;
        float k = Screen.height / 1080f;
        if (_titleStyle == null)
        {
            _titleStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            _bodyStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperLeft, wordWrap = true };
        }
        _titleStyle.fontSize = Mathf.RoundToInt(34 * k);
        _bodyStyle.fontSize = Mathf.RoundToInt(28 * k);
        _titleStyle.normal.textColor = _bodyStyle.normal.textColor = new Color(0.2f, 0.13f, 0.08f);

        if (!_open)
        {
            var hint = new Rect(Screen.width / 2f - 150f * k, Screen.height * 0.72f, 300f * k, 56f * k);
            Paper(hint);
            GUI.Label(hint, "E  책 읽기", _titleStyle);
            return;
        }

        var page = new Rect(Screen.width / 2f - 500f * k, Screen.height / 2f - 340f * k, 1000f * k, 680f * k);
        Paper(page);
        GUI.Label(new Rect(page.x, page.y + 24f * k, page.width, 60f * k), title, _titleStyle);
        GUI.Label(new Rect(page.x + 50f * k, page.y + 120f * k, page.width - 100f * k, page.height - 180f * k), body, _bodyStyle);
        GUI.Label(new Rect(page.x, page.yMax - 60f * k, page.width, 44f * k), "E  닫기", _titleStyle);
    }

    static void Paper(Rect rect)
    {
        var old = GUI.color;
        GUI.color = new Color(0.93f, 0.87f, 0.72f, 0.97f);
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = old;
    }
}
