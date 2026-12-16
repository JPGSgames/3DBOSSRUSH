using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 새 게임에서 총 컷신 다음에 나오는 보스 등장 연출.
/// 땅이 흔들림 → 땅을 뚫고 솟아오름 → 고개를 숙여 플레이어를 노려보며 포효 → 게임 카메라로 돌아옴.
/// 돌 · 먼지가 움직여야 하므로 게임 시간은 흐르지만, GameMenu가 컷신 화면이라 조작은 막혀 있습니다. 수치는 모두 임시 값입니다.
/// </summary>
public class BossEntrance : MonoBehaviour
{
    const float BurstAt = 1.8f;    // 솟아오르는 순간
    const float FaceAt = 3.3f;     // 얼굴을 올려다보는 구도로 바뀜
    const float RoarAt = 4.3f;
    const float RoarEnd = 5.7f;
    const float ReturnAt = 5.9f;   // 게임 카메라로 돌아가기 시작
    const float EndAt = 6.9f;
    const float Letterbox = 0.11f;
    const float SkipFade = 0.3f;

    public static bool IsPlaying { get; private set; }

    /// <summary>지렁이가 둘일 때(매우 어려움) 등장 연출에 나오는 이름</summary>
    const string TwoWormTitle = "인직&민수 지렁 크로스";

    Camera _cam;
    Transform _player;
    WormBoss _boss;
    WormBoss _second;   // 매우 어려움: 첫 지렁이 옆에서 같이 솟는 두 번째 지렁이 (없으면 null)
    Action _onFinished;

    Vector3 _endPosition;
    Quaternion _endRotation;
    float _endFov;
    Vector3 _toBoss, _side;
    Vector3 _look;
    float _time, _shake;
    bool _burst, _faceShot;
    float _skipAt = -1f;
    float _returnFade = -1f;
    GUIStyle _title, _hint;

    /// <summary>등장 연출을 시작합니다. 보스가 없으면 false를 돌려주고 아무것도 하지 않습니다.</summary>
    public static bool Play(Camera cam, Transform player, WormBoss boss, Action onFinished) =>
        Play(cam, player, boss, null, onFinished);

    /// <summary>second가 있으면 두 마리가 나란히 솟고, 카메라는 둘 사이를 넓게 비춥니다.</summary>
    public static bool Play(Camera cam, Transform player, WormBoss boss, WormBoss second, Action onFinished)
    {
        if (cam == null || player == null || boss == null) return false;
        new GameObject("BossEntrance").AddComponent<BossEntrance>().Begin(cam, player, boss, second, onFinished);
        return true;
    }

    void Begin(Camera cam, Transform player, WormBoss boss, WormBoss second, Action onFinished)
    {
        _second = second;
        IsPlaying = true;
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

        boss.Hide();
        boss.Target.barReveal = 0f;
        if (_second)
        {
            _second.Hide();
            _second.Target.barReveal = 0f;
        }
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
            if (_second) _second.Rumble(k);
            _shake = 0.01f + 0.05f * k * k;
            return;
        }
        if (!_burst)
        {
            _burst = true;
            _boss.BurstOut();
            if (_second) _second.BurstOut();
            _shake = 0.45f;
        }

        // 길게 솟구쳤다가 몸을 낮추며 자리를 잡음 (두 마리면 둘 다 똑같이)
        float t = _time - BurstAt;
        for (int n = 0; n < 2; n++)
        {
            var b = n == 0 ? _boss : _second;
            if (b == null) continue;
            float full = b.standLength;
            float peak = Mathf.Min(full * 1.3f, full + 5f); // 큰 지렁이가 천장을 뚫지 않게
            b.extension = t < 0.75f
                ? Mathf.Lerp(b.HiddenLength, peak, 1f - Mathf.Pow(1f - t / 0.75f, 2.5f))
                : Mathf.Lerp(peak, full, Mathf.SmoothStep(0f, 1f, (t - 0.75f) / 1.3f));
            b.spin = 300f * Mathf.Pow(1f - Mathf.Clamp01(t / 1.5f), 2f); // 드릴처럼 돌며 나옴
            b.curl = Mathf.SmoothStep(0f, 1f, (t - 0.8f) / 1.5f);
        }

        float r = Mathf.InverseLerp(RoarAt, RoarAt + 0.18f, _time) * (1f - Mathf.InverseLerp(RoarEnd - 0.35f, RoarEnd, _time));
        _shake = Mathf.Max(_shake, 0.12f * r);
        float reveal = Mathf.SmoothStep(0f, 1f, (_time - ReturnAt) / (EndAt - ReturnAt));
        _boss.roar = r;
        _boss.Target.barReveal = reveal;
        if (_second)
        {
            _second.roar = r;
            _second.Target.barReveal = reveal;
        }
    }

    void LateUpdate()
    {
        if (_returnFade < 0f && _onFinished != null) UpdateCamera(Time.deltaTime);
    }

    void UpdateCamera(float dt)
    {
        // 두 마리면 둘의 가운데를 비추고, 둘이 다 보이게 카메라를 더 멀리 뺌
        Vector3 ground = _boss.transform.position;
        Vector3 head = _boss.HeadPosition;
        float wide = 1f;
        if (_second)
        {
            ground = (ground + _second.transform.position) * 0.5f;
            head = (head + _second.HeadPosition) * 0.5f;
            wide = 1.9f;
        }
        Vector3 feet = new Vector3(_player.position.x, ground.y, _player.position.z);
        Vector3 position, look;
        float fov;
        bool cut = false;

        if (_time < BurstAt + 0.05f)
        {
            // 플레이어 등 뒤 낮은 곳에서 흔들리는 땅을 봄
            float k = Mathf.SmoothStep(0f, 1f, _time / BurstAt);
            position = feet - _toBoss * Mathf.Lerp(3.6f, 2.9f, k) + _side * 1.5f + Vector3.up * 1.15f;
            look = ground + Vector3.up * 1.6f;
            fov = Mathf.Lerp(48f, 42f, k);
            cut = true;
        }
        else if (_time < FaceAt)
        {
            // 바닥 가까이에서 솟아오르는 몸을 따라 올려다봄
            float k = Mathf.InverseLerp(BurstAt, FaceAt, _time);
            position = ground - _toBoss * Mathf.Lerp(12f, 13f, k) * wide + _side * 8f * wide + Vector3.up * 0.9f;
            look = Vector3.Lerp(ground + Vector3.up * 2f, head, 0.62f);
            fov = 64f;
        }
        else
        {
            // 정면 아래에서 내려다보는 얼굴로 다가감
            float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(FaceAt, RoarEnd, _time));
            position = ground - _toBoss * Mathf.Lerp(16f, 13.5f, k) * wide - _side * Mathf.Lerp(3f, 1.8f, k) + Vector3.up * Mathf.Lerp(2f, 4f, k);
            look = head + Vector3.down * 0.8f;
            fov = Mathf.Lerp(48f, 36f, k);
            cut = !_faceShot;
            _faceShot = true;
        }
        _look = cut ? look : Vector3.Lerp(_look, look, 1f - Mathf.Exp(-8f * dt));
        Quaternion rotation = Quaternion.LookRotation(_look - position, Vector3.up);

        float back = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(ReturnAt, EndAt, _time));
        position = Vector3.Lerp(position, _endPosition, back);
        rotation = Quaternion.Slerp(rotation, _endRotation, back);

        Vector2 jitter = UnityEngine.Random.insideUnitCircle * (_shake * (1f - back));
        _cam.transform.SetPositionAndRotation(position + rotation * new Vector3(jitter.x, jitter.y, 0f),
            rotation * Quaternion.Euler(0f, 0f, jitter.x * 4f));
        _cam.fieldOfView = Mathf.Lerp(fov, _endFov, back);
    }

    void Finish(bool skipped)
    {
        IsPlaying = false;
        _boss.Stand();
        if (_second) _second.Stand();
        _cam.transform.SetPositionAndRotation(_endPosition, _endRotation);
        _cam.fieldOfView = _endFov;
        if (skipped) _returnFade = 0f;
        else Destroy(gameObject);
        var callback = _onFinished;
        _onFinished = null;
        callback?.Invoke();
    }

    void OnDestroy() => IsPlaying = false;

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
        if (show > 0f)
        {
            _title ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, wordWrap = false };
            _title.fontSize = Mathf.RoundToInt(h * 0.085f);
            var rect = new Rect(0f, h * 0.72f, w, h * 0.13f);
            float o = h * 0.004f;
            _title.normal.textColor = _title.hover.textColor = new Color(0f, 0f, 0f, 0.85f * show);
            string title = _second ? TwoWormTitle : _boss.Target.bossName;
            GUI.Label(new Rect(rect.x + o, rect.y + o, rect.width, rect.height), title, _title);
            _title.normal.textColor = _title.hover.textColor = new Color(0.97f, 0.93f, 0.86f, show);
            GUI.Label(rect, title, _title);
        }

        if (_skipAt >= 0f) Fill(new Rect(0, 0, w, h), (_time - _skipAt) / SkipFade);
        else if (back <= 0f)
        {
            _hint ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleRight };
            _hint.fontSize = Mathf.RoundToInt(h * 0.022f);
            _hint.normal.textColor = _hint.hover.textColor = new Color(1f, 1f, 1f, 0.6f);
            GUI.Label(new Rect(0, h - bar, w - h * 0.04f, bar), "Space / ESC  건너뛰기", _hint);
        }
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
