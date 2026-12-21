using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Q: 스킬을 무작위로 씁니다.
/// 뽑는 방식(룰렛 기획안 A "6약실 실린더"의 시험판, useCylinder): 약실 6개에 스킬이 하나씩 들어 있고, 나온 약실은 비어서
/// 다 쓸 때까지 다시 나오지 않습니다. 남은 약실과 다음에 꽝(보스 회복)이 나올 확률을 오른쪽 아래에 글자로 보여 줍니다.
/// useCylinder를 끄면 예전처럼 아래 비중대로 매번 새로 뽑습니다. 스킬은 다음과 같습니다.
///  - 빔: 기존 BeamSkill (총구에서 빔을 쏴 보스에게 피해)
///  - 회복: 70%는 보스 회복(보스 몸에서 초록 빛이 피어오르며 체력을 되찾음, 불리한 결과), 30%는 플레이어 체력 소량 회복
///  - 속성 탄환: 속성(불 · 얼음 · 물 · 바람 · 땅)이 무작위로 정해진 탄환 2발을 받음 (ElementalAmmo)
///  - 환영 분신: 제자리에 가만히 선 분신을 세움. 보스는 분신을 먼저 노리고, 분신이 닿으면 터져 보스에게 피해 (PhantomDecoy)
/// 무엇이 나왔는지 화면 위쪽에 잠깐 글자로 알려 줍니다. 플레이가 시작되면 플레이어에 자동으로 붙어 씬은 고치지 않습니다.
/// 확률과 회복량은 모두 임시 값입니다. 룰렛 기획(발동 조건 · 결과 종류)이 정해지면 그에 맞춰 바꿔야 합니다.
/// </summary>
[DefaultExecutionOrder(110)]
public class RandomSkill : MonoBehaviour
{
    [Header("키 · 확률 (임시 값)")]
    public Key key = Key.Q;
    [Tooltip("룰렛 시험판: 켜면 6약실 실린더로 뽑음(한 번 나온 스킬은 6개를 다 쓸 때까지 다시 안 나옴). 끄면 예전처럼 아래 비중대로 뽑음. 플레이 중에 바꿔 비교할 수 있음")]
    public bool useCylinder = true;
    [Tooltip("(useCylinder를 껐을 때만) 확률(%)처럼 쓰는 비중. 지금 합이 100: 빔 10 · 보스 회복 10 · 내 회복 5 · 분신 15 · 속성 탄환 20 · 시간 정지 10 · 탄환 증감 30")]
    public float beamWeight = 10f;
    public float bossHealWeight = 10f;
    public float playerHealWeight = 5f;
    [Tooltip("매우 어려움에서 보스 회복의 확률 (%). 줄어든 만큼 내 체력 회복이 늘어남")]
    public float veryHardBossHealWeight = 1f;
    public float decoyWeight = 15f;
    public float elementalWeight = 20f;
    public float stopWeight = 10f;
    public float ammoWeight = 30f;
    [Tooltip("보스 회복이 끝난 뒤 다시 쓸 수 있을 때까지 (초)")]
    public float healCooldown = 1f;

    [Header("회복 (임시 값)")]
    [Tooltip("보스가 회복하는 양: 보스 최대 체력의 비율")]
    [Range(0f, 1f)] public float healShare = 0.15f;
    [Tooltip("이 시간(초) 동안 조금씩 회복")]
    public float healTime = 1.5f;
    public Color healColor = new Color(0.35f, 1f, 0.5f, 1f);

    [Header("환영 분신 (임시 값)")]
    [Tooltip("분신이 서 있는 시간 (초). 아무도 안 건드리면 폭발 없이 사라짐")]
    public float decoyLifetime = 12f;
    [Tooltip("폭발이 닿는 반지름 (m)")]
    public float decoyBlastRadius = 7f;
    [Tooltip("폭발로 보스가 받는 피해")]
    public int decoyDamage = 32;
    [Tooltip("보스 몸이 이 거리 안으로 닿으면 터짐 (m, 보스 몸 반지름에 더함)")]
    public float decoyTouchRadius = 0.7f;
    [Tooltip("분신을 쓴 뒤 다시 쓸 수 있을 때까지 (초)")]
    public float decoyCooldown = 0.6f;

    [Header("속성 탄환 (임시 값)")]
    [Tooltip("속성 탄환을 받은 뒤 다시 쓸 수 있을 때까지 (초)")]
    public float elementalCooldown = 0.6f;

    [Header("결과 글자")]
    public float messageTime = 1.4f;

    BeamSkill _beam;
    PlayerVitals _vitals;
    bool _healPlayer;          // 지금 회복이 플레이어 쪽인지
    float _playerHealCarry;
    SimplePlayerMover _mover;
    float _nextReady;
    float _cooldownUntil;   // Q 공용 쿨타임 (스킬마다 다른 짧은 대기와 별개)
    PlayerGun _gun;
    string _message;
    float _messageUntil;
    Color _messageColor = Color.white;

    // 보스 회복 진행 상태
    float _healElapsed;
    bool _healing;
    readonly List<BossTarget> _healTargets = new List<BossTarget>();
    readonly List<float> _healCarry = new List<float>();
    readonly List<ParticleSystem> _healFx = new List<ParticleSystem>();
    Material _fxMaterial;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        foreach (var mover in FindObjectsByType<SimplePlayerMover>(FindObjectsSortMode.None))
            if (!mover.TryGetComponent(out RandomSkill _)) mover.gameObject.AddComponent<RandomSkill>();
    }

    void Start()
    {
        // BeamSkill은 AfterSceneLoad에 붙으므로 Start에서 찾음. 이제 Q는 이 스크립트가 받음
        _mover = GetComponent<SimplePlayerMover>();
        _vitals = GetComponent<PlayerVitals>();
        _beam = GetComponent<BeamSkill>();
        if (_beam != null && !_beam.enabled) _beam = null;   // 빔을 만들지 못했으면 회복만 나옴
        if (_beam) _beam.useOwnKey = false;
    }

    void OnDestroy()
    {
        EndHeal(false);
        if (_beam) _beam.useOwnKey = true;
    }

    void Update()
    {
        if (_healing) UpdateHeal();
        if (_chambers.Count == 0) FillCylinder();   // 시작할 때, 6개를 다 썼을 때, 새 게임 · 불러오기 뒤

        if (GameMenu.IsOpen || Time.timeScale <= 0f) return;
        var kb = Keyboard.current;
        if (kb == null || !kb[key].wasPressedThisFrame) return;
        if (_healing || Time.time < _nextReady || (_mover && _mover.Down)) return;
        if (_beam != null && !_beam.CanBegin) return;   // 빔을 쓰는 중이거나 식히는 중
        if (Time.time < _cooldownUntil) { Deny("쿨타임 " + Mathf.CeilToInt(_cooldownUntil - Time.time) + "초", new Color(1f, 1f, 1f, 0.8f)); return; }

        // 마나가 절반 이상 차 있어야 씀 (난이도와 상관없음). 마나는 보스를 맞혀야 참
        if (_vitals == null) _vitals = GetComponent<PlayerVitals>();
        if (_vitals != null && !_vitals.CanCast)
        {
            Deny("마나가 부족해요 (절반 필요)", new Color(0.8f, 0.7f, 1f));
            return;
        }

        // 탄환을 바쳐야 씀 (재장전 중이거나 모자라면 못 씀)
        if (_gun == null) _gun = GetComponent<PlayerGun>();
        int ammoCost = Difficulty.SkillAmmoCost;   // 난이도: 쉬움 0 · 보통 2 · 어려움 4
        if (_gun != null && ammoCost > 0)
        {
            if (_gun.IsReloading || _gun.Ammo < ammoCost)
            {
                Deny("탄환 " + ammoCost + "발이 필요해요", new Color(1f, 0.5f, 0.45f));
                return;
            }
            _gun.AddAmmo(-ammoCost);   // 0발이 되면 자동 재장전
        }
        if (_vitals != null) _vitals.TrySpendMana();
        // 보스를 다 잡은 뒤에는 쿨타임이 2초로 줄어듦
        _cooldownUntil = Time.time + (BossTarget.AllDefeated ? Mathf.Min(2f, Difficulty.SkillCooldown) : Difficulty.SkillCooldown);

        if (useCylinder)
        {
            CastFromCylinder();
            return;
        }

        float beam = _beam != null ? Mathf.Max(0f, beamWeight) : 0f;
        // 매우 어려움: 보스 회복은 1%로 줄고, 줄어든 만큼 내 체력 회복이 늘어남 (합계는 그대로)
        float bossHeal = Mathf.Max(0f, bossHealWeight);
        float playerHeal = _vitals != null ? Mathf.Max(0f, playerHealWeight) : 0f;
        if (Difficulty.VeryHard && _vitals != null)
        {
            float cut = Mathf.Max(0f, bossHeal - veryHardBossHealWeight);
            bossHeal -= cut;
            playerHeal += cut;
        }
        float decoy = _mover != null ? Mathf.Max(0f, decoyWeight) : 0f;
        float elemental = Mathf.Max(0f, elementalWeight);
        float stop = Mathf.Max(0f, stopWeight);
        float ammo = Mathf.Max(0f, ammoWeight);
        float pick = Random.value * (beam + bossHeal + playerHeal + decoy + elemental + stop + ammo);
        // 무엇이 나오든 실린더를 돌리는 소리로 시작 (탄환 스킬은 그 소리에 실린더가 들어 있음)
        if (pick < beam + bossHeal + playerHeal + decoy + elemental + stop) Sfx.Play("Skill_Roll");
        if (pick < beam)
        {
            Announce("스킬: 빔", new Color(1f, 0.55f, 0.95f));
            _beam.StartBeam();
        }
        else if (pick < beam + bossHeal) StartHeal(false);
        else if (pick < beam + bossHeal + playerHeal) StartHeal(true);
        else if (pick < beam + bossHeal + playerHeal + decoy) StartDecoy();
        else if (pick < beam + bossHeal + playerHeal + decoy + elemental) StartElemental();
        else if (pick < beam + bossHeal + playerHeal + decoy + elemental + stop) StartTimeStop();
        else StartAmmo();
    }

    // ───────────────────────── 6약실 실린더 (룰렛 시험판) ─────────────────────────

    enum Chamber { Beam, Decoy, Elemental, TimeStop, PlayerHeal, BossHeal }

    readonly List<Chamber> _chambers = new List<Chamber>(6);   // 아직 안 나온 약실

    /// <summary>약실 6개를 스킬 하나씩으로 채움. 쓸 수 없는 스킬(빔을 못 만들었을 때 등)은 넣지 않음</summary>
    void FillCylinder()
    {
        _chambers.Clear();
        if (_beam != null) _chambers.Add(Chamber.Beam);
        if (_mover != null) _chambers.Add(Chamber.Decoy);
        _chambers.Add(Chamber.Elemental);
        _chambers.Add(Chamber.TimeStop);
        if (_vitals != null) _chambers.Add(Chamber.PlayerHeal);
        _chambers.Add(Chamber.BossHeal);
    }

    /// <summary>남은 약실 중 하나를 같은 확률로 골라 쓰고, 그 약실을 비움</summary>
    void CastFromCylinder()
    {
        int at = Random.Range(0, _chambers.Count);
        Chamber chamber = _chambers[at];
        _chambers.RemoveAt(at);
        Sfx.Play("Skill_Roll");
        switch (chamber)
        {
            case Chamber.Beam:
                Announce("스킬: 빔", new Color(1f, 0.55f, 0.95f));
                _beam.StartBeam();
                break;
            case Chamber.Decoy: StartDecoy(); break;
            case Chamber.Elemental: StartElemental(); break;
            case Chamber.TimeStop: StartTimeStop(); break;
            case Chamber.PlayerHeal: StartHeal(true); break;
            default: StartHeal(false); break;
        }
    }

    static string NameOf(Chamber chamber)
    {
        switch (chamber)
        {
            case Chamber.Beam: return "빔";
            case Chamber.Decoy: return "분신";
            case Chamber.Elemental: return "속성탄";
            case Chamber.TimeStop: return "시간 정지";
            case Chamber.PlayerHeal: return "내 회복";
            default: return "꽝(보스 회복)";
        }
    }

    // Q 상태 글자 위에 두 줄: 남은 약실 수와 다음에 꽝일 확률, 남은 스킬 이름
    void DrawChambers(float scale)
    {
        if (!useCylinder || _chambers.Count == 0) return;
        bool blank = _chambers.Contains(Chamber.BossHeal);
        float chance = blank ? 1f / _chambers.Count : 0f;
        string odds = "남은 약실 " + _chambers.Count + "개 · " + (blank ? "다음 꽝 " + Mathf.RoundToInt(chance * 100f) + "%" : "꽝 없음");
        string names = "";
        foreach (var chamber in _chambers) names += (names.Length > 0 ? " · " : "") + NameOf(chamber);

        var rect = new Rect(Screen.width - 544f * scale, Screen.height - 258f * scale, 500f * scale, 24f * scale);
        UiTheme.Label(rect, odds, UiTheme.Style(UiTheme.Face.Bold, 15f * scale, TextAnchor.MiddleRight),
            !blank ? UiTheme.Accent : chance >= 0.5f ? UiTheme.Danger : UiTheme.Text, 0.7f, 1f * scale);
        rect.y += 23f * scale;
        UiTheme.Label(rect, names, UiTheme.Style(UiTheme.Face.Bold, 13f * scale, TextAnchor.MiddleRight), UiTheme.Muted, 0.7f, 1f * scale);
    }

    // ───────────────────────── 탄환 증가 · 감소 ─────────────────────────

    void StartAmmo()
    {
        var gun = GetComponent<PlayerGun>();
        // -6 ~ +6, 0은 나오지 않음 (13개 중 0을 뺀 12가지가 같은 확률)
        int amount = Random.Range(1, 7) * (Random.value < 0.5f ? 1 : -1);
        if (gun != null) gun.AddAmmo(amount);
        Sfx.Play(amount > 0 ? "Ammo_Up" : "Ammo_Down");
        Announce(amount > 0 ? "스킬: 탄환 +" + amount : "스킬: 탄환 " + amount,
            amount > 0 ? new Color(1f, 0.9f, 0.4f) : new Color(1f, 0.45f, 0.4f));
        _nextReady = Time.time + 0.6f;
    }

    // ───────────────────────── 시간 정지 ─────────────────────────

    void StartTimeStop()
    {
        var stop = TimeStop.Of(gameObject);
        stop.Begin();
        Announce("스킬: 시간 정지!", new Color(0.7f, 0.85f, 1f));
        _nextReady = Time.time + stop.duration;   // 정지 중에는 다시 못 씀
    }

    // ───────────────────────── 속성 탄환 ─────────────────────────

    void StartElemental()
    {
        var rolled = ElementalAmmo.Of(gameObject).Grant();
        Sfx.Play("Element_Grant");
        var text = "스킬: 속성 탄환!";
        foreach (var element in rolled) text += "  [" + ElementalAmmo.NameOf(element) + " · " + ElementalAmmo.EffectOf(element) + "]";
        Announce(text, rolled.Count > 0 ? ElementalAmmo.ColorOf(rolled[0]) : Color.white);
        _nextReady = Time.time + elementalCooldown;
    }

    // ───────────────────────── 환영 분신 ─────────────────────────

    void StartDecoy()
    {
        PhantomDecoy.Spawn(_mover, decoyLifetime, decoyBlastRadius, decoyDamage, decoyTouchRadius);
        Announce("스킬: 환영 분신!", new Color(0.55f, 0.9f, 1f));
        _nextReady = Time.time + decoyCooldown;
    }

    // ───────────────────────── 보스 회복 ─────────────────────────

    void StartHeal(bool player)
    {
        _healTargets.Clear();
        _healCarry.Clear();
        _healPlayer = false;

        if (player)
        {
            _vitals = _vitals != null ? _vitals : GetComponent<PlayerVitals>();
            if (_vitals != null)
            {
                _healPlayer = true;
                _playerHealCarry = 0f;
                _healFx.Add(MakeFx());
                Announce("스킬: 체력 회복", healColor);
                Sfx.Play("Heal_Player");
                _healElapsed = 0f;
                _healing = true;
                return;
            }
        }

        int revived = 0;
        foreach (var boss in BossTarget.All.ToArray())
        {
            if (boss == null || !boss.isActiveAndEnabled) continue;
            if (boss.IsDead)
            {
                // 쓰러진 보스: 회복량만큼의 체력으로 되살아남
                boss.Revive(Mathf.Max(1, Mathf.RoundToInt(boss.maxHealth * healShare)));
                revived++;
                continue;
            }
            _healTargets.Add(boss);
            _healCarry.Add(0f);
            _healFx.Add(MakeFx());
        }

        // 보스를 되살렸으면 쿨타임은 원래대로 (마나도 다시 듦)
        if (revived > 0) _cooldownUntil = Time.time + Difficulty.SkillCooldown;
        Sfx.Play("Heal_Boss");
        Announce(revived > 0 ? "스킬: 보스 부활!!" : "스킬: 보스 회복!", new Color(1f, 0.45f, 0.4f));
        if (_healTargets.Count == 0) { _nextReady = Time.time + healCooldown; return; }
        _healElapsed = 0f;
        _healing = true;
    }

    void UpdateHeal()
    {
        float dt = Time.deltaTime;
        if (GameMenu.IsOpen || dt <= 0f) return;
        _healElapsed += dt;

        if (_healPlayer)
        {
            // 플레이어: 정해진 시간 동안 같은 속도로 소량 회복
            if (_vitals != null && !_vitals.IsDead)
            {
                _playerHealCarry += _vitals.maxHealth * Difficulty.SkillHeal * dt / Mathf.Max(0.1f, healTime);
                int whole = Mathf.FloorToInt(_playerHealCarry);
                if (whole > 0) { _vitals.Heal(whole); _playerHealCarry -= whole; }
            }
            if (_healFx.Count > 0 && _healFx[0] != null)
            {
                var fx = _healFx[0];
                var shape = fx.shape;
                shape.radius = 0.7f;
                fx.transform.position = transform.position;
                var main = fx.main;
                main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 2.6f);
            }
            if (_healElapsed >= healTime) EndHeal(true);
            return;
        }

        for (int i = 0; i < _healTargets.Count; i++)
        {
            var boss = _healTargets[i];
            if (boss == null || boss.IsDead) continue;
            // 정해진 시간 동안 같은 속도로 회복. 정수 단위로 적용하고 나머지는 이월
            _healCarry[i] += boss.maxHealth * healShare * dt / Mathf.Max(0.1f, healTime);
            int whole = Mathf.FloorToInt(_healCarry[i]);
            if (whole > 0)
            {
                boss.Heal(whole);
                _healCarry[i] -= whole;
            }

            var fx = _healFx[i];
            if (fx != null)
            {
                var shape = fx.shape;
                shape.radius = Mathf.Max(0.8f, boss.Radius);
                fx.transform.position = boss.Feet;
                var main = fx.main;
                main.startSpeed = new ParticleSystem.MinMaxCurve(Mathf.Max(1.5f, boss.Height * 0.9f), Mathf.Max(2.5f, boss.Height * 1.4f));
            }
        }

        if (_healElapsed >= healTime) EndHeal(true);
    }

    /// <summary>새 게임 · 불러오기에서 Q 스킬 상태를 처음으로: 쿨타임 · 회복 중 · 분신 · 시간 정지 · 글자를 비움</summary>
    public void ResetState()
    {
        if (_healing) EndHeal(false);
        _nextReady = 0f;
        _cooldownUntil = 0f;
        _chambers.Clear();   // 다음 프레임에 새로 채움
        _messageUntil = 0f;
        if (PhantomDecoy.Current != null) Destroy(PhantomDecoy.Current.gameObject);
        if (TryGetComponent(out TimeStop stop)) stop.End();
        Sfx.StopAll();
    }

    void EndHeal(bool cooldown)
    {
        foreach (var fx in _healFx)
            if (fx != null)
            {
                fx.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                Destroy(fx.gameObject, 2f);   // 남은 알갱이가 사라질 때까지
            }
        _healFx.Clear();
        _healTargets.Clear();
        _healCarry.Clear();
        _healing = false;
        _healPlayer = false;
        if (cooldown) _nextReady = Time.time + healCooldown;
    }

    /// <summary>보스 발밑에서 초록 빛 알갱이가 피어올라 사라지는 파티클</summary>
    ParticleSystem MakeFx()
    {
        if (_fxMaterial == null)
            _fxMaterial = new Material(Shader.Find("Sprites/Default")) { mainTexture = MakeDot() };

        var go = new GameObject("BossHealFx");
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.loop = true;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.4f);
        main.startSpeed = 3f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.15f, 0.4f);
        main.startColor = new ParticleSystem.MinMaxGradient(healColor, new Color(0.85f, 1f, 0.9f));
        main.maxParticles = 400;

        var emission = ps.emission;
        emission.rateOverTime = 90f;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 3f;
        shape.radius = 1f;
        shape.radiusThickness = 1f;
        shape.rotation = new Vector3(-90f, 0f, 0f);   // 바닥에 눕힌 원에서 알갱이가 위로 날아감

        var fade = ps.colorOverLifetime;
        fade.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0f, 1f) });
        fade.color = gradient;

        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.3f));

        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = _fxMaterial;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;

        ps.Play();
        return ps;
    }

    static Texture2D MakeDot()
    {
        const int Size = 64;
        var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float dx = (x + 0.5f) / Size * 2f - 1f, dy = (y + 0.5f) / Size * 2f - 1f;
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01((1f - Mathf.Sqrt(dx * dx + dy * dy)) * 2f)));
            }
        texture.Apply();
        return texture;
    }

    // ───────────────────────── 결과 글자 ─────────────────────────

    // 오른쪽 아래(속성 탄환 칸 위)에 Q 상태: 쿨타임이면 남은 초, 아니면 필요한 탄환
    void DrawCooldown(float scale)
    {
        bool cooling = Time.time < _cooldownUntil;
        int cost = Difficulty.SkillAmmoCost;
        bool mana = _vitals == null || _vitals.CanCast;
        string text = cooling ? "Q 스킬  " + Mathf.CeilToInt(_cooldownUntil - Time.time) + "초"
            : !mana ? "Q 스킬: 마나 절반 필요"
            : cost > 0 ? "Q 스킬 준비 (탄환 " + cost + "발)" : "Q 스킬 준비";
        var style = UiTheme.Style(UiTheme.Face.Bold, 15f * scale, TextAnchor.MiddleRight);
        var rect = new Rect(Screen.width - 344f * scale, Screen.height - 212f * scale, 300f * scale, 24f * scale);
        Color color = cooling ? new Color(1f, 1f, 1f, 0.6f) : !mana ? UiTheme.Muted : UiTheme.Accent;
        UiTheme.Label(rect, text, style, color, 0.7f, 1f * scale);
    }

    /// <summary>스킬을 쓸 수 없을 때: 까닭과 빈 총 소리</summary>
    void Deny(string text, Color color)
    {
        Sfx.Play("Skill_Denied");
        Announce(text, color);
    }

    void Announce(string text, Color color)
    {
        _message = text;
        _messageColor = color;
        _messageUntil = Time.time + messageTime;
    }

    void OnGUI()
    {
        if (GameMenu.IsOpen || Event.current.type != EventType.Repaint) return;
        float scale = Screen.height / 720f;
        DrawCooldown(scale);
        DrawChambers(scale);
        if (Time.time >= _messageUntil) return;
        float alpha = Mathf.Clamp01((_messageUntil - Time.time) / 0.3f);
        var rect = new Rect(0f, Screen.height * 0.16f, Screen.width, 50f * scale);
        UiTheme.DrawBanner(rect, _message, UiTheme.Style(UiTheme.Face.Black, 28f * scale, TextAnchor.MiddleCenter),
            new Color(_messageColor.r, _messageColor.g, _messageColor.b, alpha), scale);
    }
}
