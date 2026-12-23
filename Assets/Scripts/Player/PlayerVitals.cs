using UnityEngine;

/// <summary>
/// 플레이어의 체력과 스태미나. 피해를 받고(맞은 뒤 잠깐 무적), 슬라이딩이 스태미나를 쓰고, 화면 왼쪽 아래에 막대로 보여 줍니다.
/// 큰 공격(돌진 · 땅에서 솟아나기)을 맞으면 날아갔다가 일어나며, 그동안과 일어선 직후에는 피해를 받지 않고 조작도 받지 않습니다.
/// 작은 공격은 잠깐 움찔할 뿐입니다. 체력이 0이 되면 쓰러지고, 잠시 뒤 GameMenu가 다시 도전 화면을 띄웁니다.
/// 플레이가 시작되면 플레이어에 자동으로 붙으므로 씬에 배치할 필요가 없습니다. 수치는 모두 임시 값입니다.
/// </summary>
public class PlayerVitals : MonoBehaviour
{
    [Header("체력")]
    public int maxHealth = 100;
    [Tooltip("마법 빔을 쓰는 동안 받는 피해가 줄어드는 비율 (0.75 = 75% 감소, 임시 값)")]
    [Range(0f, 1f)] public float beamDamageReduction = 0.75f;
    [Tooltip("맞은 뒤 다시 피해를 받기까지 (초)")]
    public float hitInvincibleTime = 1f;
    [Tooltip("쓰러진 뒤 다시 도전 화면이 뜰 때까지 (초)")]
    public float downTime = 2.6f; // 쓰러짐(2초) 뒤 엎드린 모습을 잠깐 보여 줌 (임시 값)
    [Tooltip("날아갔다가 일어선 뒤 피해를 받지 않는 시간 (초)")]
    public float knockSafeAfter = 1f;

    [Header("스태미나")]
    public float maxStamina = 90f;
    [Tooltip("슬라이딩 한 번에 쓰는 양. 가득 찼을 때 maxStamina ÷ slideCost번 이어서 쓸 수 있음")]
    public float slideCost = 20f;
    [Tooltip("점프할 때 드는 스태미나 (소량). 모자라도 점프는 됨")]
    public float jumpCost = 8f;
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
    [Tooltip("막대 오른쪽에 체력 · 스태미나 · 마나를 숫자로 보여 줌 (\"72 / 100\")")]
    public bool showNumbers = true;
    [Tooltip("맞으면 캐릭터 옆에 빨간 \"피격 -15\"처럼 받은 피해를 띄움. 보스가 받은 피해는 BossTarget.showDamage")]
    public bool showDamage = true;

    public int Health => maxHealth - _damageTaken;
    public float Stamina => _stamina;
    [Header("마나 (Q 스킬, 임시 값)")]
    public float maxMana = 100f;
    [Tooltip("새 게임 · 불러오기 때 시작하는 마나 (최대 마나의 비율, 0 = 빈 채로)")]
    [Range(0f, 1f)] public float startMana = 0f;
    /// <summary>마나는 저절로 차지 않고 보스를 맞혀야 참</summary>
    public float Mana => _mana;
    /// <summary>Q 스킬을 쓸 수 있을 만큼(절반) 찼는지</summary>
    public bool CanCast => BossTarget.AllDefeated || _mana >= maxMana * Difficulty.SkillManaCost - 0.01f;
    public bool IsDead => Health <= 0;
    // 쓰러짐 동작의 길이 (초). 클립 길이와 같음 (KnockdownClipSetup)
    public const float KnockTime = 1f;     // 날아가서 눕기까지
    public const float GetUpTime = 0.8f;
    public const float DieTime = 2f;       // 서서 맞아 앞으로 엎어짐
    public const float DownDieTime = 0.6f; // 날아간 뒤 그대로 숨짐

    /// <summary>날아가거나 일어나는 중. 조작을 받지 않음. 날아가다 체력이 다하면 쓰러진 채로 계속 참</summary>
    public bool Knocked => _knockFor >= 0f;
    /// <summary>큰 공격을 맞은 뒤의 시간 (초). 맞지 않았으면 -1</summary>
    public float KnockClock => _knockFor;
    /// <summary>날아가는 방향 (수평)</summary>
    public Vector3 KnockDirection { get; private set; }
    /// <summary>쓰러진 뒤의 시간 (초)</summary>
    public float DownClock => _downFor;
    /// <summary>움찔할 피해(살아남은 작은 공격)를 받은 횟수. CCharacterAnim이 늘어난 것을 보고 움찔함</summary>
    public int Flinches { get; private set; }
    /// <summary>쓰러진 모습을 다 보여 줘서 다시 도전 화면을 띄울 때인지</summary>
    public bool DownShown => IsDead && _downFor >= downTime;
    /// <summary>저장용: 지금까지 받은 피해</summary>
    public int DamageTaken => _damageTaken;

    const float RedTime = 0.55f;
    const float FlashTime = 0.45f;

    int _damageTaken;
    float _stamina;
    float _mana, _shownMana, _manaFlash;
    float _manaComing;   // 이미 얻었지만 이펙트가 아직 나르는 중인 마나 (막대와 카드에는 닿은 만큼만 보임)
    float _safeFor;       // 맞은 뒤 남은 무적 시간
    float _slideSafeFor;  // 슬라이딩을 시작하고 남은 무적 시간 (충격파는 통하지 않음)
    float _staminaWait;   // 차오르기까지 남은 시간
    float _downFor;
    float _red;           // 쓰러지며 화면이 붉어진 정도 (0~1)
    float _knockFor = -1f;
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

    /// <summary>seconds초 동안 피해를 안 받음 (이미 더 긴 무적이면 그대로)</summary>
    public void GrantSafe(float seconds) => _slideSafeFor = Mathf.Max(_slideSafeFor, seconds);

    /// <summary>seconds초 동안 충격파까지 모든 피해를 안 받음 (이미 더 긴 무적이면 그대로)</summary>
    public void GrantFullSafe(float seconds) => _safeFor = Mathf.Max(_safeFor, seconds);

    /// <summary>피해를 받음. 무적 시간이거나 쓰러졌거나 메뉴 · 연출 중이면 무시하고 false</summary>
    /// <param name="pushed">맞고 밀려나는 쪽. 큰 공격이면 이 방향으로 날아감</param>
    /// <param name="heavy">날아갔다가 일어나는 큰 공격인지</param>
    /// <param name="flying">밀어내지 않는 공격(염산)이 날아온 방향. 화면에 맞은 쪽을 보여 주는 데만 씀</param>
    public bool TakeHit(int damage, Vector3 pushed = default, bool heavy = false, bool ignoreSlideSafe = false, Vector3 flying = default)
    {
        if (damage <= 0 || IsDead || Knocked || _safeFor > 0f || (_slideSafeFor > 0f && !ignoreSlideSafe) || GameMenu.IsOpen) return false;
        // 마법 빔을 쓰는 동안은 무적 (스킬이 끊기지 않게)
        if (BeamSkill.AnyActive) return false;
        RunStats.Damaged(Mathf.Min(damage, Health));
        if (showDamage) DamagePopup.Player(transform, Mathf.Min(damage, Health), false);
        _damageTaken = Mathf.Min(maxHealth, _damageTaken + damage);
        _safeFor = hitInvincibleTime;
        if (heavy)
        {
            pushed.y = 0f;
            KnockDirection = pushed.sqrMagnitude > 1e-6f ? pushed.normalized : -transform.forward;
            _knockFor = 0f;
            _safeFor = KnockTime + GetUpTime + knockSafeAfter;
            EnableBeam(false); // 쏘던 빔을 끊음 (아래에서 살아 있으면 다시 켬)
            EnableBeam(true);
        }
        else if (!IsDead) Flinches++;
        _trailWait = 0.5f;
        _hitFlash = 1f;
        if (_camera) _camera.effects.Damaged(pushed, damage);
        HurtStrokes.Hit(pushed != Vector3.zero ? pushed : flying, heavy || IsDead);
        Sfx.Play(heavy || IsDead ? "Player_Down" : "Player_Hit");
        if (IsDead) EnableBeam(false); // 쏘던 빔을 끊음
        return true;
    }

    /// <summary>슬라이딩 한 번만큼 스태미나를 씀. 모자라면 쓰지 않고 막대를 깜빡임</summary>
    float _poisonLeft, _poisonTick, _poisonInterval = 1f;
    int _poisonDamage;
    /// <summary>염산 등으로 도트(중독) 피해를 받는 중인지</summary>
    public bool Poisoned => _poisonLeft > 0f;

    /// <summary>도트 피해: seconds 동안 interval초마다 damage씩. 다시 맞으면 시간을 다시 채움 (도트로는 쓰러지지 않고 체력 1이 남음)</summary>
    public void Poison(float seconds, int damage, float interval = 1f)
    {
        if (IsDead || seconds <= 0f || damage <= 0) return;
        _poisonLeft = Mathf.Max(_poisonLeft, seconds);
        _poisonDamage = Mathf.Max(_poisonDamage, damage);
        _poisonInterval = Mathf.Max(0.1f, interval);
        if (_poisonTick <= 0f) _poisonTick = _poisonInterval;
    }

    void UpdatePoison(float dt)
    {
        if (_poisonLeft <= 0f) return;
        if (IsDead) { _poisonLeft = 0f; return; }
        _poisonLeft -= dt;
        _poisonTick -= dt;
        if (_poisonTick > 0f) return;
        _poisonTick += _poisonInterval;
        int damage = Mathf.Min(_poisonDamage, Health - 1);   // 도트로는 쓰러지지 않음
        if (damage > 0)
        {
            RunStats.Damaged(damage);
            if (showDamage) DamagePopup.Player(transform, damage, true);
            _damageTaken += damage;
            _trailWait = 0.5f;
            _hitFlash = Mathf.Max(_hitFlash, 0.5f);
            HurtStrokes.Poison();
        }
        if (_poisonLeft <= 0f) _poisonDamage = 0;
    }

    /// <summary>체력을 되찾음 (회복 스킬). 쓰러진 뒤에는 되살리지 않음</summary>
    public void Heal(int amount)
    {
        if (IsDead || amount <= 0) return;
        _damageTaken = Mathf.Max(0, _damageTaken - amount);
    }

    /// <summary>화면에 보이는 마나: 이펙트가 아직 나르는 중인 몫은 뺌</summary>
    float ArrivedMana => Mathf.Max(0f, _mana - _manaComing);

    /// <summary>Q 카드에 보이는, 필요한 마나가 모인 정도 (1 = 쓸 수 있음). 실제로 쓸 수 있는지는 CanCast</summary>
    public float CastShare => BossTarget.AllDefeated ? 1f : Mathf.Clamp01((ArrivedMana + 0.01f) / Mathf.Max(0.01f, maxMana * Difficulty.SkillManaCost));

    /// <summary>방금 마나가 들어온 정도 (1 → 0). 카드와 막대가 같이 밝아짐</summary>
    public float ManaGlow => _manaFlash;

    /// <summary>보스를 맞혀 마나가 참 (percent = 최대 마나의 %). 마나는 바로 오르고, 막대와 카드는 이펙트가 닿는 대로 차오름</summary>
    /// <param name="from">맞힌 자리</param>
    public void AddMana(float percent, Vector3 from, bool headshot, bool effect = true)
    {
        if (IsDead || percent <= 0f) return;
        float gained = Mathf.Min(maxMana - _mana, maxMana * percent / 100f);
        if (gained <= 0f) return;   // 가득 참: 들어올 마나가 없으니 이펙트도 없음
        _mana += gained;
        if (effect && ManaGainFx.Play(this, from, headshot, gained)) _manaComing += gained;
        else _manaFlash = 1f;
    }

    /// <summary>이펙트가 나르던 마나가 닿음 (ManaGainFx)</summary>
    public void ReceiveMana(float amount)
    {
        _manaComing = Mathf.Max(0f, _manaComing - amount);
        _manaFlash = 1f;
    }

    /// <summary>Q 스킬 비용(최대 마나의 절반)을 씀. 모자라면 쓰지 않고 false</summary>
    public bool TrySpendMana()
    {
        if (!CanCast) return false;
        if (BossTarget.AllDefeated) return true;   // 보스를 다 잡은 뒤에는 마나가 들지 않음 (부활하면 다시 듦)
        _mana = Mathf.Max(0f, _mana - maxMana * Difficulty.SkillManaCost);
        _manaComing = Mathf.Min(_manaComing, _mana);
        return true;
    }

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

    /// <summary>스태미나를 조금씩 씀 (달리기). 다 떨어졌으면 쓰지 않고 막대를 깜빡이며 false</summary>
    /// <summary>점프: 스태미나를 조금 쓰고, 스태미나가 다시 차기 시작하기까지의 대기 시간을 처음부터 다시 셈 (모자라도 점프는 막지 않음)</summary>
    /// <summary>스태미나가 조금이라도 남아 있어야 점프할 수 있음</summary>
    public bool CanJump => _stamina > 0.01f;

    /// <summary>스태미나가 없어 점프하지 못함: 막대를 깜빡임</summary>
    public void DenyJump() => _emptyFlash = 1f;

    float _manaDeniedAt = -100f;
    /// <summary>마나가 모자라 Q를 못 씀: 마나 막대가 붉게 깜빡이며 흔들림</summary>
    public void DenyMana() => _manaDeniedAt = Time.unscaledTime;

    public void SpendJump()
    {
        _stamina = Mathf.Max(0f, _stamina - jumpCost);
        _staminaWait = staminaDelay;
    }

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
        _mana = _shownMana = maxMana * startMana;   // 새 게임 · 불러오기에서는 시작 마나로
        _manaComing = _manaFlash = 0f;
        ManaGainFx.Clear();
        _shownHealth = Health;
        _shownStamina = _stamina;
        _poisonLeft = _poisonTick = 0f;
        _poisonDamage = 0;
        _slideSafeFor = 0f;
        _safeFor = _staminaWait = _downFor = _trailWait = _hitFlash = _emptyFlash = _red = 0f;
        _knockFor = -1f;
        HurtStrokes.Clear();
        EnableBeam(false); // 쏘던 빔을 끊음 (불러온 뒤에도 이어져 복원된 보스를 맞히지 않게)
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
        UpdatePoison(dt);
        _safeFor = Mathf.Max(0f, _safeFor - dt);
        _slideSafeFor = Mathf.Max(0f, _slideSafeFor - dt);
        _hitFlash = Mathf.MoveTowards(_hitFlash, 0f, dt / FlashTime);
        _emptyFlash = Mathf.MoveTowards(_emptyFlash, 0f, dt / FlashTime);

        if (_trailWait > 0f) _trailWait -= dt;
        else _shownHealth = Mathf.MoveTowards(_shownHealth, Health, maxHealth * 0.6f * dt);

        _shownStamina = Mathf.Max(_stamina, Mathf.MoveTowards(_shownStamina, _stamina, maxStamina * 0.9f * dt));
        _beat = Mathf.Repeat(_beat + dt * HealthBar.BeatRate((float)Health / maxHealth, dangerShare), 1f);

        if (_knockFor >= 0f)
        {
            _knockFor += dt;
            if (!IsDead && _knockFor >= KnockTime + GetUpTime) _knockFor = -1f;
        }
        if (IsDead)
        {
            _downFor += dt;
            _red = Mathf.Clamp01(_downFor / RedTime);
            return;
        }
        if (_staminaWait > 0f) _staminaWait -= dt;
        else _stamina = Mathf.MoveTowards(_stamina, maxStamina, staminaRegen * dt);
    }

    // ───────────────────────── 화면 표시 ─────────────────────────

    void OnGUI()
    {
        if (GameMenu.IsOpen || BeamCutscene.Playing || KillSilhouette.Playing || Event.current.type != EventType.Repaint) return;
        float scale = Screen.height / 720f;

        // 쓰러지면 화면 가장자리가 붉은 채로 남음 (맞을 때의 붓질은 HurtStrokes)
        float red = _red * 0.6f;
        if (red > 0f)
        {
            if (!_edge) _edge = MakeEdge();
            GUI.color = new Color(0.78f, 0.05f, 0.12f, red);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), _edge);
        }

        DrawHealth(scale);
        DrawStamina(scale);
        DrawMana(scale);
        DrawHeartCard(scale);
        GUI.color = Color.white;
    }

    static readonly Color Tired = new Color32(64, 118, 140, 255);
    static readonly Color ManaFilling = new Color32(112, 84, 184, 255);
    static readonly Color ManaFresh = new Color32(236, 224, 255, 255);   // 방금 들어온 마나

    // 왼쪽 아래: 하트 카드가 체력만큼 차 있고, 그 오른쪽에 체력(굵은 막대) · 스태미나(♣) · 마나(♦)를 차례로
    const float Left = 118f;

    void DrawHealth(float scale)
    {
        float share = (float)Health / maxHealth;
        bool danger = share <= dangerShare && !IsDead;
        float beat = danger ? HealthBar.Beat(_beat) : 0f;
        _look = new HealthBar.Look
        {
            share = share,
            shown = Shown(share),
            trail = Shown(_shownHealth / maxHealth),
            flash = _hitFlash,
            shake = barShake,
            beat = beat,
            danger = danger,
            dead = IsDead,
            alpha = 1f,
        };
        _bar = new Rect(Left * scale, Screen.height - 90f * scale, 314f * scale, 14f * scale);
        HealthBar.DrawHealth(_bar, scale, _look, false);
        if (showNumbers)
        {
            // 막대가 흔들리면 숫자도 같이 흔들림. 위험할 때는 붉게
            Rect shaken = HealthBar.Shaken(_bar, scale, _look);
            Color color = IsDead ? UiTheme.CardMute : danger ? Color.Lerp(UiTheme.Text, UiTheme.Danger, 0.6f + 0.4f * beat) : UiTheme.Text;
            UiTheme.BarNumber(shaken.xMax + 10f * scale, shaken.center.y, Mathf.Max(0, Health), maxHealth, 22f, scale, color);
        }
    }

    HealthBar.Look _look;
    Rect _bar;

    /// <summary>하트 카드 (막대와 같이 흔들리고, 위험하면 하트가 뜀). 막대의 왼쪽 끝을 덮도록 맨 나중에 그림</summary>
    void DrawHeartCard(float scale)
    {
        Rect shaken = HealthBar.Shaken(_bar, scale, _look);
        var at = new Vector2(shaken.x - 42f * scale, shaken.center.y + 3f * scale);
        var old = GUI.matrix;
        UiTheme.PlayingCard(at, 116f * scale, -7f - 4f * _hitFlash, 1f, Color.Lerp(UiTheme.Text, UiTheme.Accent, _hitFlash * 0.7f), UiTheme.Ink, UiTheme.Hot, scale);
        Color red = IsDead ? UiTheme.CardMute : UiTheme.Red;
        var corner = new Vector2(29f, 43f) * scale;
        UiTheme.DrawSuit(PaperCanvas.Suit.Heart, at - corner, 14f * scale, red);
        UiTheme.DrawSuit(PaperCanvas.Suit.Heart, at + corner, 14f * scale, red, true);
        float size = 60f * scale * (1f + 0.14f * _look.beat);
        var heart = at + new Vector2(0f, 2f * scale);
        UiTheme.DrawSuit(PaperCanvas.Suit.Heart, heart, size, UiTheme.CardMute);
        if (!IsDead) UiTheme.DrawSuitPart(PaperCanvas.Suit.Heart, heart, size, red, Mathf.Lerp(0.2f, 1f, _look.shown));
        GUI.matrix = old;
    }

    /// <summary>나눠지지 않은 막대 하나. 한 번 쓸 만큼이 안 남으면 어두워지고, 모자란데 쓰려고 하면 붉게 번쩍이며 흔들림</summary>
    void DrawStamina(float scale)
    {
        float shake = barShake * 0.6f * _emptyFlash * _emptyFlash * scale;
        var bar = new Rect((Left + 28f) * scale + shake * Mathf.Sin(Time.time * 95f), Screen.height - 59f * scale, 206f * scale, 7f * scale);
        IconSlab(bar, scale);
        Color color = _stamina >= slideCost - 0.01f ? UiTheme.Stamina : Tired;
        color = Color.Lerp(color, UiTheme.Danger, _emptyFlash);
        UiTheme.Bar(bar, scale, new UiTheme.BarLook
        {
            fill = _stamina / maxStamina,
            trail = _shownStamina / maxStamina,
            fillTop = color,
            fillBottom = color,
            trailColor = new Color(1f, 1f, 1f, 0.45f),
            alpha = 1f,
        });
        if (_emptyFlash > 0f) UiTheme.Card(bar, UiTheme.Fade(UiTheme.Danger, 0.5f * _emptyFlash), 2f * scale);
        UiTheme.DrawSuit(PaperCanvas.Suit.Club, new Vector2(bar.x - 11f * scale, bar.center.y), 11f * scale, color);
        // 소수점은 버림: 슬라이딩에 20이 필요할 때 19.6이 "20"으로 보이지 않게
        if (showNumbers) UiTheme.BarNumber(bar.xMax + 15f * scale, bar.center.y, Mathf.FloorToInt(_stamina + 0.01f), Mathf.RoundToInt(maxStamina), 17f, scale, color);
    }

    /// <summary>무늬 하나와 막대를 같이 감싸는 먹색 판</summary>
    static void IconSlab(Rect bar, float scale) =>
        UiTheme.Card(new Rect(bar.x - 36f * scale, bar.y - 5f * scale, bar.width + 44f * scale, bar.height + 10f * scale), UiTheme.Ink, 5f * scale);

    // 스태미나 아래의 마나. 정확히 절반에 눈금이 있고, 절반이 차면 막대가 밝아지고 눈금이 분홍으로 바뀌어 Q를 쓸 수 있다는 걸 바로 알 수 있음
    void DrawMana(float scale)
    {
        float mana = ArrivedMana;
        // 쓸 때는 잔상이 빠르게 줄고, 얻을 때는 새로 찬 부분이 잠깐 밝게 남음
        _shownMana = Mathf.MoveTowards(_shownMana, mana, maxMana * (mana > _shownMana ? 0.22f : 1.2f) * Time.unscaledDeltaTime);
        _manaFlash = Mathf.MoveTowards(_manaFlash, 0f, Time.unscaledDeltaTime * 3f);
        float deny = UiTheme.DenyFlash(_manaDeniedAt);
        var bar = new Rect((Left + 28f) * scale + UiTheme.DenyShake(_manaDeniedAt, scale), Screen.height - 38f * scale, 166f * scale, 7f * scale);
        IconSlab(bar, scale);
        bool ready = CastShare >= 1f;
        Color color = Color.Lerp(Color.Lerp(ready ? UiTheme.Mana : ManaFilling, ManaFresh, _manaFlash * 0.35f), UiTheme.Danger, deny);
        UiTheme.Bar(bar, scale, new UiTheme.BarLook
        {
            fill = mana / maxMana,
            trail = _shownMana / maxMana,
            fillTop = color,
            fillBottom = color,
            trailColor = new Color(1f, 1f, 1f, 0.35f),
            alpha = 1f,
        });
        if (mana > _shownMana)
        {
            Rect fresh = UiTheme.Part(bar, mana / maxMana);
            fresh.xMin = bar.x + bar.width * _shownMana / maxMana;
            UiTheme.Card(UiTheme.Grow(fresh, 1.5f * scale * _manaFlash), ManaFresh, 2f * scale);
        }
        // 막대로 들어온 마나가 오른쪽 끝에서 찬 곳까지 흘러 들어감
        float tip = bar.x + bar.width * mana / maxMana;
        for (int i = 0; i < ManaGainFx.Flowing.Count; i++)
        {
            float flow = ManaGainFx.Flowing[i];
            float head = Mathf.Lerp(bar.xMax, tip, flow), tail = Mathf.Lerp(bar.xMax, tip, Mathf.Max(0f, flow - 0.4f));
            UiTheme.Card(new Rect(head, bar.y + 1f * scale, tail - head, bar.height - 2f * scale), UiTheme.Fade(ManaFresh, 0.45f + 0.55f * flow), 2f * scale);
        }
        if (deny > 0f) UiTheme.Card(bar, UiTheme.Fade(UiTheme.Danger, 0.6f * deny), 2f * scale);   // 비어 있어도 보이게 막대 전체를

        // 절반 표시 (막대보다 살짝 위아래로 튀어나오게)
        float x = bar.x + bar.width * Difficulty.SkillManaCost;
        float over = 3f * scale;
        UiTheme.Fill(new Rect(x - 1f * scale, bar.y - over, 2f * scale, bar.height + over * 2f),
            ready || deny > 0f ? UiTheme.Text : new Color(1f, 1f, 1f, 0.6f));
        UiTheme.DrawSuit(PaperCanvas.Suit.Diamond, new Vector2(bar.x - 11f * scale, bar.center.y), 12f * scale * (1f + 0.45f * _manaFlash * _manaFlash), Color.Lerp(color, ManaFresh, _manaFlash * 0.6f));
        ManaGainFx.BarAt(new Vector2(bar.xMax, bar.center.y));
        if (showNumbers) UiTheme.BarNumber(bar.xMax + 15f * scale, bar.center.y, Mathf.FloorToInt(mana + 0.01f), Mathf.RoundToInt(maxMana), 17f, scale, color);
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
