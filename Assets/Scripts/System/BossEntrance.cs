using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

/// <summary>
/// 새 게임에서 총 컷신 다음에 나오는 보스 등장 연출.
/// 땅이 흔들림(플레이어가 떠밀려 비틀거림) → 높이 솟구쳤다가 머리가 무게로 털썩 떨어짐 → 몸을 젖혔다가 덮치며 포효 → 게임 카메라로 돌아옴.
/// 돌 · 먼지가 움직여야 하므로 게임 시간은 흐르지만, GameMenu가 컷신 화면이라 조작은 막혀 있습니다. 수치는 모두 임시 값입니다.
/// </summary>
public class BossEntrance : MonoBehaviour
{
    public const float BurstAt = 1.8f;    // 솟아오르는 순간
    const float SideAt = 2.2f;     // 솟은 몸을 옆에서 보는 구도로 바뀜
    const float FaceAt = 3.3f;     // 얼굴을 올려다보는 구도로 바뀜
    const float RoarAt = 4.3f;
    public const float RoarEnd = 5.7f;
    const float ReturnAt = 5.9f;   // 게임 카메라로 돌아가기 시작
    const float EndAt = 6.9f;
    const float Letterbox = 0.11f;
    const float SkipFade = 0.3f;

    public static bool IsPlaying { get; private set; }
    /// <summary>등장 연출이 시작된 뒤 지난 시간 (초). 연출 중이 아니면 -1. 플레이어의 휘청이는 클립이 이 시각을 따라감</summary>
    public static float Clock { get; private set; } = -1f;

    // 땅이 한 번씩 튀는 때 (초, 옆, 위). C의 휘청이는 클립이 같은 표(Tools/Blender/quake_sim.py의 JOLTS)로 만들어져 몸과 화면이 함께 덜컥거림
    static readonly Vector3[] Jolts =
    {
        new Vector3(0.34f, 0.16f, -0.80f), new Vector3(0.44f, -0.16f, -0.30f), new Vector3(0.86f, -0.24f, -1.00f), new Vector3(0.97f, 0.10f, 0.35f),
        new Vector3(1.36f, 0.20f, -1.10f), new Vector3(1.48f, -0.12f, 0.30f), new Vector3(1.80f, -0.12f, 1.25f), new Vector3(1.92f, 0.10f, -1.30f),
    };
    const float JoltSize = 0.075f;   // 화면이 튀는 거리 (m)

    Camera _cam;
    Transform _player;
    WormBoss _boss;
    readonly WormEntranceAct _act = new WormEntranceAct();
    Action _onFinished;

    Vector3 _endPosition;
    Quaternion _endRotation;
    float _endFov;
    Vector3 _toBoss, _side;
    Vector3 _look;
    float _time, _shake;
    const float GrowlLead = 1.15f;   // 포효 전에 으르렁거리는 시간 (초, 임시 값)
    const float DropAt = 1.2f;       // 솟은 뒤 머리가 가장 낮게 떨어지는 순간 (WormEntranceAct의 표와 맞춤)
    bool _burst, _dropped, _sideShot, _faceShot, _growled, _roared;
    RoarBlurScreen _blur;            // 포효의 울림으로 번지는 화면
    Vector2 _blurAt;
    float _blurAmount;
    float _skipAt = -1f;
    float _returnFade = -1f;

    /// <summary>등장 연출을 시작합니다. 보스가 없으면 false를 돌려주고 아무것도 하지 않습니다.</summary>
    public static bool Play(Camera cam, Transform player, WormBoss boss, Action onFinished)
    {
        if (cam == null || player == null || boss == null) return false;
        new GameObject("BossEntrance").AddComponent<BossEntrance>().Begin(cam, player, boss, onFinished);
        return true;
    }

    void Begin(Camera cam, Transform player, WormBoss boss, Action onFinished)
    {
        IsPlaying = true;
        // 새 게임 직후에는 아직 시작 높이에 떠 있으므로 바닥에 내려놓음
        if (player.TryGetComponent(out CharacterController body)) body.Move(Vector3.down * 0.5f);
        _cam = cam;
        _player = player;
        _boss = boss;
        _onFinished = onFinished;
        _endPosition = cam.transform.position;
        _endRotation = cam.transform.rotation;
        _endFov = cam.fieldOfView;

        _toBoss = boss.transform.position - player.position;
        _toBoss.y = 0f;
        _toBoss = _toBoss.sqrMagnitude > 0.01f ? _toBoss.normalized : player.forward;
        _side = Vector3.Cross(Vector3.up, _toBoss);

        _blur = RoarBlurScreen.Create();
        boss.Hide();
        boss.Target.barReveal = 0f;
        var anim = player.GetComponentInChildren<CCharacterAnim>();
        if (anim) anim.BeginQuake();
        UpdateCamera(0f);
    }

    void Update()
    {
        if (_returnFade >= 0f)
        {
            _returnFade += Time.unscaledDeltaTime / SkipFade;
            if (_returnFade >= 1f) Destroy(gameObject);
            return;
        }

        float dt = Mathf.Min(Time.deltaTime, 1f / 20f); // 순간적으로 끊겨도 장면을 건너뛰지 않게
        _time += dt;
        if (_skipAt < 0f && _time > 0.2f && WantsSkip()) _skipAt = _time;
        if (_skipAt >= 0f && _time >= _skipAt + SkipFade)
        {
            Finish(true);
            return;
        }
        Clock = _time;
        MoveBoss(dt);
        if (_time >= EndAt) Finish(false);
    }

    static bool WantsSkip()
    {
        var kb = Keyboard.current;
        if (kb != null && (kb.escapeKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame))
            return true;
        var mouse = Mouse.current;
        return mouse != null && mouse.leftButton.wasPressedThisFrame;
    }

    void MoveBoss(float dt)
    {
        _shake = Mathf.MoveTowards(_shake, 0f, dt * 0.45f);
        if (_time < BurstAt)
        {
            float k = _time / BurstAt;
            _boss.Rumble(k);
            _shake = 0.01f + 0.05f * k * k;
            return;
        }
        if (!_burst)
        {
            _burst = true;
            _boss.act = _act;
            _boss.BurstOut();
            _shake = 0.45f;
        }

        // 솟구쳤다 떨어지고, 젖혔다가 덮치며 포효 (WormEntranceAct). 얼굴이 화면에서도 보이게 플레이어보다 카메라 쪽을 더 봄
        float t = _time - BurstAt;
        _act.time = t;
        _act.aimAt = Vector3.Lerp(_player.position + Vector3.up, _cam.transform.position, 0.8f);
        _act.Drive(_boss);
        float r = _act.Roar;
        if (!_dropped && t >= DropAt)   // 떨어지던 머리가 바닥 가까이에서 멈추는 순간의 울림
        {
            _dropped = true;
            _shake = 0.2f;
        }
        // 몸이 솟는 동안 쓸리는 소리 → 낮은 으르렁 → 포효. 포효는 이 장면의 주인공이라 거리와 상관없이 크게
        Sfx.Loop("Boss_Crawl", _boss.HeadPosition, 1f - Mathf.InverseLerp(1.2f, 2.2f, t), 0.9f);
        if (!_growled && _time >= RoarAt - GrowlLead)
        {
            _growled = true;
            _boss.Voice("Boss_Growl");
        }
        if (!_roared && _time >= RoarAt)
        {
            _roared = true;
            Sfx.Stop("Boss_Growl");
            Sfx.Play("Boss_Entrance");
        }
        _shake = Mathf.Max(_shake, 0.2f * r);
        _boss.Target.barReveal = Mathf.SmoothStep(0f, 1f, (_time - ReturnAt) / (EndAt - ReturnAt));
    }

    void LateUpdate()
    {
        if (_returnFade < 0f && _onFinished != null)
        {
            UpdateCamera(Time.deltaTime);
            UpdateBlur();
        }
    }

    // 소리가 터지는 순간 확 번졌다가, 포효하는 동안 목의 울컥임에 맞춰 일렁이고 함께 잦아듦 (임시 값)
    void UpdateBlur()
    {
        float roar = _roared ? _act.Roar : 0f;
        float since = _time - RoarAt;
        _blurAmount = roar * (0.55f + 0.12f * Mathf.Sin(since * 16.4f) + 0.6f * Mathf.Exp(-5f * since));
        Vector3 mouth = _cam.WorldToViewportPoint(_boss.MouthPoint);
        _blurAt = mouth.z > 0f ? new Vector2(Mathf.Clamp01(mouth.x), Mathf.Clamp01(mouth.y)) : new Vector2(0.5f, 0.5f);
    }

    void OnEnable() => RenderPipelineManager.beginCameraRendering += OnCamera;
    void OnDisable() => RenderPipelineManager.beginCameraRendering -= OnCamera;

    void OnCamera(ScriptableRenderContext context, Camera camera)
    {
        if (camera == _cam) _blur?.Enqueue(camera, _blurAt, _blurAmount);
    }

    void UpdateCamera(float dt)
    {
        Vector3 ground = _boss.transform.position;
        Vector3 feet = new Vector3(_player.position.x, ground.y, _player.position.z);
        Vector3 head = _boss.HeadPosition;
        Vector3 position, look;
        float fov;
        bool cut = false;
        float shake = _shake;

        if (_time < SideAt)
        {
            // 플레이어 뒤쪽에서 휘청이는 온몸과 그 너머의 땅을 봄. 보스가 솟는 순간까지 이어짐
            float k = Mathf.SmoothStep(0f, 1f, _time / BurstAt);
            position = feet - _toBoss * Mathf.Lerp(5.8f, 5.2f, k) + _side * 2.3f + Vector3.up * 0.8f;
            Vector3 mid = Vector3.Slerp((feet - position).normalized, (ground - position).normalized, 0.45f);
            look = position + new Vector3(mid.x, -0.025f, mid.z) * 10f;
            fov = Mathf.Lerp(44f, 42f, k);
            shake *= 0.45f;   // 가까운 몸이 흔들림에 묻히지 않게
            cut = true;
        }
        else if (_time < FaceAt)
        {
            // 옆쪽 바닥 가까이에서 솟구쳤다 떨어지는 몸 전체를 봄
            float k = Mathf.InverseLerp(SideAt, FaceAt, _time);
            position = ground - _toBoss * Mathf.Lerp(11f, 12f, k) + _side * 17f + Vector3.up * 1.2f;
            look = Vector3.Lerp(ground - _toBoss * 3f + Vector3.up * 4f, head, 0.55f);
            fov = 68f;
            cut = !_sideShot;
            _sideShot = true;
        }
        else
        {
            // 정면 아래에서 내려다보는 얼굴로 다가감
            float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(FaceAt, RoarEnd, _time));
            position = ground - _toBoss * Mathf.Lerp(26f, 24.5f, k) - _side * Mathf.Lerp(4.2f, 3f, k) + Vector3.up * Mathf.Lerp(1.8f, 2.2f, k);
            look = Vector3.Lerp(ground + Vector3.up * 9f, head, 0.9f);
            fov = Mathf.Lerp(62f, 54f, k);
            cut = !_faceShot;
            _faceShot = true;
        }
        _look = cut ? look : Vector3.Lerp(_look, look, 1f - Mathf.Exp(-8f * dt));
        Quaternion rotation = Quaternion.LookRotation(_look - position, Vector3.up);

        float back = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(ReturnAt, EndAt, _time));
        position = Vector3.Lerp(position, _endPosition, back);
        rotation = Quaternion.Slerp(rotation, _endRotation, back);

        Vector2 jitter = (UnityEngine.Random.insideUnitCircle * (shake * (1f - back)) + (_time < SideAt ? Jolt(_time) : Vector2.zero)) * GameSettings.ScreenShake;
        _cam.transform.SetPositionAndRotation(position + rotation * new Vector3(jitter.x, jitter.y, 0f),
            rotation * Quaternion.Euler(0f, 0f, jitter.x * 4f));
        _cam.fieldOfView = Mathf.Lerp(fov, _endFov, back);
    }

    /// <summary>땅이 튄 순간 화면이 홱 밀렸다가 짧게 되돌아옴</summary>
    static Vector2 Jolt(float time)
    {
        Vector2 sum = Vector2.zero;
        foreach (Vector3 jolt in Jolts)
        {
            float t = time - jolt.x;
            if (t > 0f && t < 0.5f) sum += new Vector2(jolt.y, jolt.z) * (Mathf.Exp(-13f * t) * Mathf.Sin(34f * t));
        }
        return sum * JoltSize;
    }

    void Finish(bool skipped)
    {
        IsPlaying = false;
        Clock = -1f;
        _blurAmount = 0f;
        if (skipped) Sfx.StopAll();
        _boss.act = null;
        _boss.Stand();
        _cam.transform.SetPositionAndRotation(_endPosition, _endRotation);
        _cam.fieldOfView = _endFov;
        if (skipped) _returnFade = 0f;
        else Destroy(gameObject);
        var callback = _onFinished;
        _onFinished = null;
        callback?.Invoke();
    }

    void OnDestroy()
    {
        _blur?.Dispose();
        IsPlaying = false;
        Clock = -1f;
        if (_boss) _boss.act = null;
    }

    void OnGUI()
    {
        GUI.depth = -50;
        float w = Screen.width, h = Screen.height;
        if (_returnFade >= 0f)
        {
            Fill(new Rect(0, 0, w, h), 1f - _returnFade);
            return;
        }

        float back = Mathf.InverseLerp(ReturnAt, EndAt, _time);
        float bar = h * Letterbox * (1f - Mathf.SmoothStep(0f, 1f, back * 2f));
        Fill(new Rect(0, 0, w, bar), 1f);
        Fill(new Rect(0, h - bar, w, bar), 1f);

        // 포효할 때 보스 이름
        float show = Mathf.InverseLerp(RoarAt + 0.1f, RoarAt + 0.35f, _time) * (1f - Mathf.InverseLerp(ReturnAt - 0.2f, ReturnAt + 0.1f, _time));
        if (show > 0f) DrawTitle(w, h, show);

        if (_skipAt >= 0f) Fill(new Rect(0, 0, w, h), (_time - _skipAt) / SkipFade);
        else if (back <= 0f)
        {
            UiTheme.SkipHint(new Rect(0, h - bar, w - h * 0.04f, bar), h / 720f);
        }
    }

    /// <summary>
    /// 포효할 때 보스 이름: 왼쪽에서 밀려 들어오는 굵은 글자, 아래에 분홍 줄과 붉은 마름모
    /// </summary>
    void DrawTitle(float w, float h, float show)
    {
        if (Event.current.type != EventType.Repaint) return;
        float scale = h / 720f;
        float slide = (1f - Mathf.SmoothStep(0f, 1f, show)) * 40f * scale;
        var style = UiTheme.Style(UiTheme.Face.Black, 60f * scale, TextAnchor.MiddleCenter);
        string name = _boss.Target.bossName;
        var rect = new Rect(-slide, h * 0.72f, w, h * 0.13f);
        UiTheme.Label(rect, name, style, UiTheme.Fade(UiTheme.Text, show), 0.85f, 3f * scale);

        float textWidth = UiTheme.Width(name, style);
        float lineWidth = textWidth * 0.6f * Mathf.SmoothStep(0f, 1f, show);
        var line = new Rect(w * 0.5f - textWidth * 0.5f - slide, rect.yMax - 6f * scale, lineWidth, 5f * scale);
        UiTheme.Card(line, UiTheme.Fade(UiTheme.Accent, show), line.height * 0.5f);
        UiTheme.Diamond(new Vector2(w * 0.5f - textWidth * 0.5f - 26f * scale - slide, rect.center.y), 14f * scale, UiTheme.Fade(UiTheme.Danger, show));
    }

    static void Fill(Rect rect, float alpha)
    {
        if (alpha <= 0f) return;
        var old = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, Mathf.Clamp01(alpha));
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = old;
    }
}
