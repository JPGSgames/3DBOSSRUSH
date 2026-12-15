using UnityEngine;

/// <summary>
/// 플레이어의 체력과 스태미나. 피해를 받고(맞은 뒤 잠깐 무적), 슬라이딩이 스태미나를 쓰고, 화면 왼쪽 아래에 막대로 보여 줍니다.
/// 체력이 0이 되면 쓰러지고, 잠시 뒤 GameMenu가 다시 도전 화면을 띄웁니다.
/// 플레이가 시작되면 플레이어에 자동으로 붙으므로 씬에 배치할 필요가 없습니다. 수치는 모두 임시 값입니다.
/// </summary>
public class PlayerVitals : MonoBehaviour
{
    [Header("체력")]
    public int maxHealth = 100;
    [Tooltip("맞은 뒤 다시 피해를 받기까지 (초)")]
    public float hitInvincibleTime = 1f;
    [Tooltip("쓰러진 뒤 다시 도전 화면이 뜰 때까지 (초)")]
    public float downTime = 1.8f;

    [Header("스태미나")]
    public float maxStamina = 90f;
    [Tooltip("슬라이딩 한 번에 쓰는 양. 가득 찼을 때 maxStamina ÷ slideCost번 이어서 쓸 수 있음")]
    public float slideCost = 30f;
    [Tooltip("쓴 뒤 다시 차오르기 시작할 때까지 (초). 슬라이딩을 이어 쓰는 간격(약 1.3초)보다 길어야 횟수가 제한됨")]
    public float staminaDelay = 1.5f;
    [Tooltip("1초에 차오르는 양")]
    public float staminaRegen = 20f;

    [Header("화면 막대")]
    [Tooltip("맞았을 때 막대가 흔들리는 크기 (720p 기준 픽셀). 0이면 안 흔들림")]
    public float barShake = 7f;
    [Tooltip("체력이 이 비율 이하이면 하트와 테두리가 뜀")]
    [Range(0f, 1f)] public float dangerShare = 0.3f;
    [Tooltip("체력이 이 비율보다 적으면 막대가 실제보다 더 적어 보임 (0이면 항상 실제대로)")]
    [Range(0f, 1f)] public float lowShare = 0.4f;

    public int Health => maxHealth - _damageTaken;
    public float Stamina => _stamina;
    public bool IsDead => Health <= 0;
    /// <summary>쓰러진 정도 (0~1). CCharacterAnim이 몸을 눕힘</summary>
    public float Fallen { get; private set; }
    /// <summary>쓰러진 모습을 다 보여 줘서 다시 도전 화면을 띄울 때인지</summary>
    public bool DownShown => IsDead && _downFor >= downTime;
    /// <summary>저장용: 지금까지 받은 피해</summary>
    public int DamageTaken => _damageTaken;

    const float FallTime = 0.55f;
    const float FlashTime = 0.45f;

    int _damageTaken;
    float _stamina;
    float _safeFor;       // 맞은 뒤 남은 무적 시간
    float _staminaWait;   // 차오르기까지 남은 시간
    float _downFor;
    float _shownHealth;   // 뒤늦게 따라 줄어드는 막대
    float _shownStamina;
    float _beat;          // 심장 박동의 위상
    float _trailWait;
    float _hitFlash, _emptyFlash;
    PlayerOrbitCamera _camera;
    BeamSkill _beam;
    Texture2D _edge;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        foreach (var mover in FindObjectsByType<SimplePlayerMover>(FindObjectsSortMode.None)) Of(mover);
    }

    /// <summary>이 플레이어의 체력 · 스태미나. 없으면 붙임</summary>
    public static PlayerVitals Of(SimplePlayerMover mover) =>
        mover.TryGetComponent(out PlayerVitals vitals) ? vitals : mover.gameObject.AddComponent<PlayerVitals>();

    void Awake()
    {
        _camera = FindFirstObjectByType<PlayerOrbitCamera>();
        SetDamage(0);
    }

    void OnDestroy()
    {
        if (_edge) Destroy(_edge);
    }

    /// <summary>피해를 받음. 무적 시간이거나 쓰러졌거나 메뉴 · 연출 중이면 무시하고 false</summary>
    public bool TakeHit(int damage)
    {
        if (damage <= 0 || IsDead || _safeFor > 0f || GameMenu.IsOpen) return false;
        _damageTaken = Mathf.Min(maxHealth, _damageTaken + damage);
        _safeFor = hitInvincibleTime;
        _trailWait = 0.5f;
        _hitFlash = 1f;
        if (_camera) _camera.HitImpact();
        if (IsDead) EnableBeam(false); // 쏘던 빔을 끊음
        return true;
    }

    /// <summary>슬라이딩 한 번만큼 스태미나를 씀. 모자라면 쓰지 않고 막대를 깜빡임</summary>
    public bool TrySpendSlide()
    {
        if (_stamina < slideCost - 0.01f)
        {
            _emptyFlash = 1f;
            return false;
        }
        _stamina -= slideCost;
        _staminaWait = staminaDelay;
        return true;
    }

    /// <summary>스태미나를 조금씩 씀 (달리기 · 지렁이에 매달리기). 다 떨어졌으면 쓰지 않고 막대를 깜빡이며 false</summary>
    public bool DrainStamina(float amount)
    {
        if (_stamina <= 0.01f)
        {
            _emptyFlash = 1f;
            return false;
        }
        _stamina = Mathf.Max(0f, _stamina - amount);
        _staminaWait = staminaDelay;
        return true;
    }

    /// <summary>받은 피해를 정함 (새 게임 · 불러오기 · 다시 도전). 스태미나는 가득 채움</summary>
    public void SetDamage(int taken)
    {
        _damageTaken = Mathf.Clamp(taken, 0, maxHealth);
        _stamina = maxStamina;
        _shownHealth = Health;
        _shownStamina = _stamina;
        _safeFor = _staminaWait = _downFor = _trailWait = _hitFlash = _emptyFlash = 0f;
        Fallen = 0f;
        EnableBeam(!IsDead);
    }

    void EnableBeam(bool on)
    {
        if (!_beam) TryGetComponent(out _beam);
        if (_beam) _beam.enabled = on;
    }

    void Update()
    {
        if (GameMenu.IsOpen) return;
        float dt = Time.deltaTime;
        _safeFor = Mathf.Max(0f, _safeFor - dt);
        _hitFlash = Mathf.MoveTowards(_hitFlash, 0f, dt / FlashTime);
        _emptyFlash = Mathf.MoveTowards(_emptyFlash, 0f, dt / FlashTime);

        if (_trailWait > 0f) _trailWait -= dt;
        else _shownHealth = Mathf.MoveTowards(_shownHealth, Health, maxHealth * 0.6f * dt);

        _shownStamina = Mathf.Max(_stamina, Mathf.MoveTowards(_shownStamina, _stamina, maxStamina * 0.9f * dt));
        _beat = Mathf.Repeat(_beat + dt * HealthBar.BeatRate((float)Health / maxHealth, dangerShare), 1f);

        if (IsDead)
        {
            _downFor += dt;
            Fallen = Mathf.Clamp01(_downFor / FallTime);
            return;
        }
        if (_staminaWait > 0f) _staminaWait -= dt;
        else _stamina = Mathf.MoveTowards(_stamina, maxStamina, staminaRegen * dt);
    }

    // ───────────────────────── 화면 표시 ─────────────────────────

    void OnGUI()
    {
        if (GameMenu.IsOpen || BeamCutscene.Playing || Event.current.type != EventType.Repaint) return;
        float scale = Screen.height / 720f;

        // 맞으면 화면 가장자리가 붉게 번쩍이고, 쓰러지면 붉은 채로 남음
        float red = Mathf.Max(_hitFlash * 0.5f, Fallen * 0.6f);
        if (red > 0f)
        {
            if (!_edge) _edge = MakeEdge();
            GUI.color = new Color(0.75f, 0.04f, 0.06f, red);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), _edge);
        }

        DrawHealth(scale);
        DrawStamina(scale);
        GUI.color = Color.white;
    }

    static readonly Color Ready = new Color32(122, 176, 255, 255);
    static readonly Color Tired = new Color32(84, 92, 150, 255);

    void DrawHealth(float scale)
    {
        float share = (float)Health / maxHealth;
        bool danger = share <= dangerShare && !IsDead;
        HealthBar.DrawHealth(new Rect(84f * scale, Screen.height - 78f * scale, 340f * scale, 26f * scale), scale, HealthBar.Heart, new HealthBar.Look
        {
            share = share,
            shown = Shown(share),
            trail = Shown(_shownHealth / maxHealth),
            flash = _hitFlash,
            shake = barShake,
            beat = danger ? HealthBar.Beat(_beat) : 0f,
            danger = danger,
            dead = IsDead,
            alpha = 1f,
        });
    }

    /// <summary>나눠지지 않은 막대 하나. 한 번 쓸 만큼이 안 남으면 어두워지고, 모자란데 쓰려고 하면 붉게 번쩍임</summary>
    void DrawStamina(float scale)
    {
        float shake = barShake * 0.6f * _emptyFlash * _emptyFlash * scale;
        var bar = new Rect(84f * scale + shake * Mathf.Sin(Time.time * 95f), Screen.height - 36f * scale, 250f * scale, 11f * scale);
        HealthBar.Frame(bar, scale, Color.Lerp(HealthBar.Border, HealthBar.Low, _emptyFlash), 1f);
        if (_emptyFlash > 0f) HealthBar.Fill(bar, new Color(HealthBar.Low.r, HealthBar.Low.g, HealthBar.Low.b, 0.5f * _emptyFlash), 1f, bar.height * 0.5f);
        HealthBar.Fill(HealthBar.Part(bar, _shownStamina / maxStamina), HealthBar.Trail, 1f, bar.height * 0.5f);
        Rect now = HealthBar.Part(bar, _stamina / maxStamina);
        if (now.width > 0f) HealthBar.Liquid(now, _stamina >= slideCost - 0.01f ? Ready : Tired, 1f);
    }

    /// <summary>막대에 보이는 비율. 체력이 적을 때는 실제보다 더 적게 보여 아슬아슬하게 (순서는 바뀌지 않음)</summary>
    float Shown(float share) =>
        share >= lowShare ? share : share * Mathf.Lerp(0.3f, 1f, Mathf.SmoothStep(0f, 1f, share / Mathf.Max(0.01f, lowShare)));

    /// <summary>가운데는 투명하고 가장자리로 갈수록 진해지는 그림</summary>
    static Texture2D MakeEdge()
    {
        const int size = 64;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var p = new Vector2(x + 0.5f, y + 0.5f) / size * 2f - Vector2.one;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.65f, 1.35f, p.magnitude))));
            }
        tex.Apply();
        return tex;
    }
}
