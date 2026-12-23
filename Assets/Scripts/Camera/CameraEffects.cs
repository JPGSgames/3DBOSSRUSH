using UnityEngine;

/// <summary>
/// 전투 카메라 효과: 발사 반동, 명중 순간 정지, 맞은 방향으로 밀림, 보스의 땅 울림 · 돌진 흔들림 · 처치 슬로모션.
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

    // 보스의 흔들림은 위치(m)와 각도(도)를 함께 흔듦: 위치만 옮기면 먼 풍경이 거의 안 움직임
    [Header("보스: 땅 울림")]
    [Tooltip("지렁이가 근처에서 움직이는 동안 (묵직하게)")]
    public float moveSize = 0.09f;
    public float moveAngle = 0.6f;
    [Tooltip("튀어나오기 직전의 떨림")]
    public float rumbleSize = 0.14f;
    public float rumbleAngle = 1.2f;
    [Tooltip("뚫고 나올 때 · 달려들 때의 큰 흔들림")]
    public float quakeSize = 0.35f;
    public float quakeAngle = 3.5f;
    [Tooltip("쿵 하고 아래로 꺼지는 거리(m)와 각도(도)")]
    public float thudDrop = 0.22f;
    public float thudAngle = 3f;
    [Tooltip("이 거리 안에서는 울림이 가장 크고")]
    public float quakeNear = 5f;
    [Tooltip("이 거리 밖에서는 느껴지지 않음 (m)")]
    public float quakeFar = 40f;

    [Header("보스: 돌진")]
    [Tooltip("노려볼 때부터 점점 커지는 잔떨림")]
    public float rattleSize = 0.05f;
    public float rattleAngle = 1.9f;
    [Tooltip("달려드는 동안 화면이 크게 휘청이는 정도")]
    public float chargeSize = 0.18f;
    public float chargeAngle = 3.5f;
    [Tooltip("우클릭으로 조준하는 동안 보스 흔들림의 배율")]
    [Range(0f, 1f)] public float aimShakeScale = 0.5f;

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

    /// <summary>스킬이 거는 슬로모션의 시간 배율 (저격 조준, SniperSkill이 매 프레임 정함). 1이면 없음.
    /// 맞은 순간의 멈칫 · 처치 슬로모션과 겹치면 더 느린 쪽을 씀. 메뉴가 열리면 메뉴가 시간을 정함</summary>
    [System.NonSerialized] public float skillTimeScale = 1f;

    const float PushIn = 0.05f; // 밀림이 최대가 되기까지 (초)

    Transform _listener;        // 거리를 재는 기준 (플레이어)
    float _recoil, _punch;
    Vector3 _pushDirection;
    float _pushTime = -1f, _pushScale;
    float _rumble, _quake, _move;
    float _rattleWant, _chargeWant, _rattle, _charge;
    float _thudTime = -1f, _thud;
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
        _recoil = _punch = _rumble = _quake = _move = _rattle = _charge = _rattleWant = _chargeWant = 0f;
        _pushTime = _thudTime = _deathTime = -1f;
        _stopUntil = 0f;
        ReleaseTime();
    }

    /// <summary>명중 순간의 짧은 정지 중인지. 명중 이펙트(BrushHitFx)는 이때도 실제 시간으로 움직임</summary>
    public bool HitStopping => Time.unscaledTime < _stopUntil;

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

    /// <summary>땅을 뚫고 나오는 한 번의 충격 (거리에 따라 약해짐)</summary>
    public void Quake(Vector3 at, float amount) => Slam(amount * Near(at));

    /// <summary>한 번의 큰 충격: 쿵 하고 꺼졌다가 흔들림 (amount 0~1)</summary>
    public void Slam(float amount)
    {
        _quake = Mathf.Max(_quake, amount);
        // 지금 남은 충격보다 약하면 다시 시작하지 않음
        if (_thudTime >= 0f && amount < _thud * Mathf.Exp(-8f * _thudTime)) return;
        _thud = amount;
        _thudTime = 0f;
    }

    /// <summary>돌진 예고 중. 매 프레임 부름 (amount 0~1)</summary>
    public void Windup(float amount) => _rattleWant = 0.8f * amount * amount;

    /// <summary>달려드는 중. 매 프레임 부름</summary>
    public void Charge(Vector3 head) => _rattleWant = _chargeWant = Mathf.Lerp(0.7f, 1f, Near(head));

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
        if (_thudTime >= 0f && (_thudTime += dt) > 0.6f) _thudTime = -1f;

        // 커질 때는 바로, 잦아들 때는 조금 천천히
        _rattle = Mathf.Lerp(_rattle, _rattleWant, 1f - Mathf.Exp(-(_rattleWant > _rattle ? 20f : 6f) * dt));
        _charge = Mathf.Lerp(_charge, _chargeWant, 1f - Mathf.Exp(-(_chargeWant > _charge ? 20f : 6f) * dt));
        _rattleWant = _chargeWant = 0f; // 부르는 쪽이 멈추면 저절로 사라짐

        if (_deathTime >= 0f && (_deathTime += dt) >= deathHold + deathRecover) _deathTime = -1f;

        float scale = Mathf.Clamp(skillTimeScale, 0.01f, 1f);
        if (_deathTime >= 0f) scale = Mathf.Min(scale, Mathf.Lerp(1f, deathScale, DeathAmount));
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

    /// <summary>이번 프레임의 화면에 더할 값. position · rotation · fov를 바꿔 돌려줌. aim = 우클릭 조준 정도 (0~1)</summary>
    public void Apply(ref Vector3 position, ref Quaternion rotation, ref float fov, float aim)
    {
        float t = Time.unscaledTime;
        Vector3 local = new Vector3(0f, 0f, -recoilBack * _recoil);
        Vector3 world = Vector3.zero;
        Vector3 angles = new Vector3(-recoilPitch * _recoil, 0f, 0f); // x 위아래, y 좌우, z 기울기

        if (_pushTime >= 0f)
        {
            // 확 밀렸다가 한 번 되튀며 돌아옴 (무작위 떨림 없이 방향이 읽히게)
            float after = _pushTime - PushIn;
            float a = after < 0f ? _pushTime / PushIn : Mathf.Exp(-8f * after) * Mathf.Cos(13f * after);
            a *= _pushScale;
            world += _pushDirection * (damagePush * a);
            float side = Vector3.Dot(_pushDirection, rotation * Vector3.right);
            angles.z -= damageRoll * side * a;
            angles.x += damageRoll * 0.4f * a;
        }

        float boss = Mathf.Lerp(1f, aimShakeScale, aim);
        if (_thudTime >= 0f)
        {
            float a = _thud * Mathf.Exp(-8f * _thudTime) * Mathf.Cos(18f * _thudTime) * boss;
            local.y -= thudDrop * a;
            angles.x += thudAngle * a;
        }
        // 느리고 큰 흔들림(이동 · 돌진)과 빠른 잔떨림(울림 · 예고)을 겹침
        Shake(1f, t * 11f, moveSize * _move * boss, moveAngle * _move * boss, ref local, ref angles);
        Shake(2f, t * 21f, (rumbleSize * _rumble + quakeSize * _quake) * boss,
            (rumbleAngle * _rumble + quakeAngle * _quake) * boss, ref local, ref angles);
        Shake(3f, t * 24f, rattleSize * _rattle * boss, rattleAngle * _rattle * boss, ref local, ref angles);
        Shake(4f, t * 9f, chargeSize * _charge * boss, chargeAngle * _charge * boss, ref local, ref angles);

        float shake = strength * GameSettings.ScreenShake;
        position += (rotation * local + world) * shake;
        rotation *= Quaternion.Euler(angles * shake);
        if (GameSettings.FovMotion) fov -= (_punch + deathZoom * DeathAmount) * strength;
    }

    static void Shake(float seed, float phase, float size, float angle, ref Vector3 local, ref Vector3 angles)
    {
        if (size <= 0f && angle <= 0f) return;
        local += new Vector3(Noise(seed, phase) * 0.5f, Noise(seed + 0.2f, phase), 0f) * size;
        angles += new Vector3(Noise(seed + 0.4f, phase), Noise(seed + 0.6f, phase) * 0.7f, Noise(seed + 0.8f, phase * 0.7f) * 1.4f) * angle;
    }

    // 펄린 노이즈는 가운데에 몰려 있어서 넓혀 씀
    static float Noise(float seed, float t) => Mathf.Clamp((Mathf.PerlinNoise(seed * 17.3f, t) - 0.5f) * 3f, -1f, 1f);
}
