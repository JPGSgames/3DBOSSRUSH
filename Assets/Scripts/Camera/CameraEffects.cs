using UnityEngine;

/// <summary>
/// 전투 카메라 효과: 발사 반동, 명중 순간 정지, 맞은 방향으로 밀림, 보스의 땅 울림 · 돌진 긴장감 · 처치 슬로모션.
/// PlayerOrbitCamera가 들고 있어 카메라 인스펙터에서 수치를 조정합니다. 수치는 모두 임시 값입니다.
/// 흔들림은 화면을 그리는 순간에만 더하고 바로 되돌리므로 조준점과 카메라 위치 계산에는 영향이 없습니다.
/// </summary>
[System.Serializable]
public class CameraEffects
{
    [Tooltip("모든 화면 흔들림의 세기. 0이면 끔 (순간 정지 · 슬로모션은 따로)")]
    [Range(0f, 2f)] public float strength = 1f;

    [Header("발사 반동")]
    [Tooltip("쏠 때 시야가 위로 튀는 각도 (도)")]
    public float recoilPitch = 1.8f;
    [Tooltip("쏠 때 카메라가 뒤로 밀리는 거리 (m)")]
    public float recoilBack = 0.16f;
    [Tooltip("반동이 돌아오는 빠르기 (클수록 빨리)")]
    public float recoilReturn = 11f;

    [Header("명중 순간 정지")]
    [Tooltip("몸통 명중 때 멈칫하는 시간 (초). 0이면 끔")]
    public float hitStop = 0.07f;
    [Tooltip("헤드샷 때 멈칫하는 시간 (초)")]
    public float headshotStop = 0.14f;
    [Tooltip("멈칫하는 동안의 게임 속도")]
    [Range(0.01f, 1f)] public float hitStopScale = 0.05f;
    [Tooltip("헤드샷 때 순간 당겨지는 시야각 (도)")]
    public float headshotZoom = 5f;
    [Tooltip("몸통 명중 때 순간 당겨지는 시야각 (도)")]
    public float hitZoom = 2f;

    [Header("피격")]
    [Tooltip("맞은 방향으로 밀리는 거리 (m, 피해 15 기준)")]
    public float damagePush = 0.55f;
    [Tooltip("맞은 쪽으로 기우는 각도 (도)")]
    public float damageRoll = 5f;

    [Header("보스: 땅 울림")]
    [Tooltip("튀어나오기 직전의 떨림 크기 (m)")]
    public float rumbleSize = 0.14f;
    [Tooltip("지렁이가 근처에서 움직이는 동안의 흔들림 크기 (m)")]
    public float moveSize = 0.09f;
    [Tooltip("땅을 뚫고 나오는 순간의 흔들림 크기 (m)")]
    public float quakeSize = 0.45f;
    [Tooltip("이 거리 안에서는 울림이 가장 크고")]
    public float quakeNear = 5f;
    [Tooltip("이 거리 밖에서는 느껴지지 않음 (m)")]
    public float quakeFar = 40f;

    [Header("보스: 돌진")]
    [Tooltip("노려보며 움츠릴 때 좁아지는 시야각 (도)")]
    public float windupZoom = 12f;
    [Tooltip("달려들 때 넓어지는 시야각 (도)")]
    public float chargeWiden = 18f;
    [Tooltip("달려들 때 가까울수록 커지는 떨림 (m)")]
    public float chargeTremble = 0.13f;
    [Tooltip("돌진 예고 · 돌진 동안 화면 가장자리가 어두워지는 정도 (0이면 끔)")]
    [Range(0f, 1f)] public float tensionShade = 0.8f;

    [Header("보스: 처치")]
    [Tooltip("느려진 게임 속도")]
    [Range(0.05f, 1f)] public float deathScale = 0.2f;
    [Tooltip("느린 화면을 유지하는 시간 (실제 초). 0이면 끔")]
    public float deathHold = 1.8f;
    [Tooltip("원래 속도로 돌아오는 시간 (실제 초)")]
    public float deathRecover = 0.7f;
    [Tooltip("느린 화면 동안 당겨지는 시야각 (도)")]
    public float deathZoom = 10f;

    /// <summary>게임 카메라의 효과. 보스 쪽에서 부름</summary>
    public static CameraEffects Current { get; private set; }

    const float PushIn = 0.05f; // 밀림이 최대가 되기까지 (초)

    Transform _listener;        // 거리를 재는 기준 (플레이어)
    float _recoil, _punch;
    Vector3 _pushDirection;
    float _pushTime = -1f, _pushScale;
    float _rumble, _quake, _move;
    float _zoomWant, _trembleWant, _shadeWant, _zoom, _tremble, _shade;
    Texture2D _edge;
    float _stopUntil;
    float _deathTime = -1f;
    bool _controlsTime;         // timeScale을 이쪽에서 바꿔 둔 상태

    public void Activate(Transform listener)
    {
        _listener = listener;
        Current = this;
    }

    /// <summary>새 게임 · 불러오기 · 다시 도전: 남은 효과를 모두 지움</summary>
    public void Clear()
    {
        _recoil = _punch = _rumble = _quake = _move = _zoom = _tremble = _shade = _zoomWant = _trembleWant = _shadeWant = 0f;
        _pushTime = _deathTime = -1f;
        _stopUntil = 0f;
        ReleaseTime();
    }

    public void Recoil() => _recoil = 1f;

    public void HitConfirm(bool headshot)
    {
        _stopUntil = Time.unscaledTime + (headshot ? headshotStop : hitStop);
        _punch = headshot ? headshotZoom : hitZoom;
    }

    /// <summary>direction = 플레이어가 밀려나는 월드 방향</summary>
    public void Damaged(Vector3 direction, int damage)
    {
        direction.y = 0f;
        _pushDirection = direction.sqrMagnitude > 1e-6f ? direction.normalized : Vector3.down;
        _pushScale = Mathf.Clamp(damage / 15f, 0.7f, 1.6f);
        _pushTime = 0f;
    }

    /// <summary>튀어나오기 전의 울림. 매 프레임 부름 (amount 0~1)</summary>
    public void Rumble(Vector3 at, float amount) => _rumble = Mathf.Max(_rumble, amount * Near(at));

    /// <summary>보스가 땅을 가르며 움직이는 중. 매 프레임 부름 (amount 0~1)</summary>
    public void Move(Vector3 at, float amount) => _move = Mathf.Max(_move, amount * Near(at));

    public void Quake(Vector3 at, float amount) => _quake = Mathf.Max(_quake, amount * Near(at));

    /// <summary>돌진 예고 중. 매 프레임 부름 (amount 0~1)</summary>
    public void Windup(float amount)
    {
        _zoomWant = -windupZoom * amount;
        _trembleWant = chargeTremble * 0.3f * amount * amount;
        _shadeWant = amount;
    }

    /// <summary>달려드는 중. 매 프레임 부름</summary>
    public void Charge(Vector3 head)
    {
        _zoomWant = chargeWiden;
        _trembleWant = chargeTremble * Mathf.Lerp(0.5f, 1f, Near(head));
        _shadeWant = 1f;
    }

    public void BossDeath()
    {
        if (deathHold + deathRecover > 0f) _deathTime = 0f;
    }

    float Near(Vector3 at) => _listener
        ? Mathf.InverseLerp(quakeFar, quakeNear, Vector3.Distance(at, _listener.position))
        : 1f;

    /// <summary>모든 Update 뒤에 한 번. 멈칫 · 슬로모션 중에도 실제 시간으로 움직이고, 메뉴가 열려 있으면 멈춤</summary>
    public void Tick()
    {
        if (GameMenu.IsOpen)
        {
            _controlsTime = false; // 메뉴가 timeScale을 정함
            return;
        }
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);

        _recoil *= Mathf.Exp(-recoilReturn * dt);
        _punch *= Mathf.Exp(-9f * dt);
        _quake *= Mathf.Exp(-4.5f * dt);
        _rumble = Mathf.MoveTowards(_rumble, 0f, dt * 3f);
        _move = Mathf.MoveTowards(_move, 0f, dt * 2f);
        if (_pushTime >= 0f && (_pushTime += dt) > 0.6f) _pushTime = -1f;

        float k = 1f - Mathf.Exp(-6f * dt);
        // 달려드는 순간 시야가 확 벌어지게, 넓어질 때는 더 빠르게
        _zoom = Mathf.Lerp(_zoom, _zoomWant, _zoomWant > 0f ? 1f - Mathf.Exp(-16f * dt) : k);
        _shade = Mathf.Lerp(_shade, _shadeWant, k);
        _tremble = Mathf.Lerp(_tremble, _trembleWant, k);
        _zoomWant = _trembleWant = _shadeWant = 0f; // 부르는 쪽이 멈추면 저절로 사라짐

        if (_deathTime >= 0f && (_deathTime += dt) >= deathHold + deathRecover) _deathTime = -1f;

        float scale = 1f;
        if (_deathTime >= 0f) scale = Mathf.Lerp(1f, deathScale, DeathAmount);
        if (Time.unscaledTime < _stopUntil) scale = Mathf.Min(scale, hitStopScale);
        if (scale < 1f)
        {
            Time.timeScale = scale;
            _controlsTime = true;
        }
        else ReleaseTime();
    }

    void ReleaseTime()
    {
        if (!_controlsTime) return;
        _controlsTime = false;
        if (!GameMenu.IsOpen) Time.timeScale = 1f;
    }

    float DeathAmount => _deathTime < 0f ? 0f
        : 1f - Mathf.SmoothStep(0f, 1f, (_deathTime - deathHold) / Mathf.Max(0.01f, deathRecover));

    /// <summary>이번 프레임의 화면에 더할 값. position · rotation · fov를 바꿔 돌려줌</summary>
    public void Apply(ref Vector3 position, ref Quaternion rotation, ref float fov)
    {
        float t = Time.unscaledTime;
        Vector3 local = new Vector3(0f, 0f, -recoilBack * _recoil);
        Vector3 world = Vector3.zero;
        float pitch = -recoilPitch * _recoil;
        float roll = 0f;

        if (_pushTime >= 0f)
        {
            // 확 밀렸다가 한 번 되튀며 돌아옴 (무작위 떨림 없이 방향이 읽히게)
            float after = _pushTime - PushIn;
            float a = after < 0f ? _pushTime / PushIn : Mathf.Exp(-8f * after) * Mathf.Cos(13f * after);
            a *= _pushScale;
            world += _pushDirection * (damagePush * a);
            float side = Vector3.Dot(_pushDirection, rotation * Vector3.right);
            roll -= damageRoll * side * a;
            pitch += damageRoll * 0.4f * a;
        }

        // 땅 울림은 위아래가 크고, 돌진의 떨림은 잘게
        float ground = rumbleSize * _rumble + quakeSize * _quake;
        local += new Vector3(Noise(1f, t * 22f) * 0.35f, Noise(2f, t * 22f), 0f) * ground;
        roll += Noise(3f, t * 14f) * ground * 6f;
        local += new Vector3(Noise(4f, t * 35f), Noise(5f, t * 35f), 0f) * _tremble;

        // 지렁이가 움직일 때는 느리고 묵직하게
        local += new Vector3(Noise(6f, t * 11f) * 0.5f, Noise(7f, t * 14f), 0f) * (moveSize * _move);
        roll += Noise(8f, t * 9f) * moveSize * _move * 9f;

        position += (rotation * local + world) * strength;
        rotation *= Quaternion.Euler(pitch * strength, 0f, roll * strength);
        fov += (_zoom - _punch - deathZoom * DeathAmount) * strength;
    }

    /// <summary>돌진 긴장감: 화면 가장자리를 어둡게. OnGUI에서 부름</summary>
    public void DrawShade()
    {
        float alpha = tensionShade * _shade;
        if (alpha < 0.01f || Event.current.type != EventType.Repaint) return;
        if (!_edge) _edge = MakeEdge();
        Color old = GUI.color;
        GUI.color = new Color(0.04f, 0f, 0.06f, alpha);
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), _edge);
        GUI.color = old;
    }

    static Texture2D MakeEdge()
    {
        const int size = 64;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var p = new Vector2(x + 0.5f, y + 0.5f) / size * 2f - Vector2.one;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 1.25f, p.magnitude))));
            }
        tex.Apply();
        return tex;
    }

    static float Noise(float seed, float t) => Mathf.PerlinNoise(seed * 17.3f, t) * 2f - 1f;
}
