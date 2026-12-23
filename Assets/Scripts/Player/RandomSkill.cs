using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Q: 스킬을 무작위로 씁니다. 지금은 네 가지입니다.
///  - 빔: 기존 BeamSkill (총구에서 빔을 쏴 보스에게 피해)
///  - 회복: 70%는 보스 회복(보스 몸에서 초록 빛이 피어오르며 체력을 되찾음, 불리한 결과), 30%는 플레이어 체력 소량 회복
///  - 속성 탄환: 속성(불 · 얼음 · 물 · 바람 · 땅)이 무작위로 정해진 탄환 2발을 받음 (ElementalAmmo)
///  - 환영 분신: 제자리에 가만히 선 분신을 세움. 보스는 분신을 먼저 노리고, 분신이 닿으면 터져 보스에게 피해 (PhantomDecoy)
///  - 저격총: 리볼버가 저격총으로 변해 한 발을 쏨 (SniperSkill). F6으로도 바로 꺼냄
/// 무엇이 나왔는지는 룰렛 휠(QSkillReveal)이 보여 주고, 쓸 수 없으면 Q 카드가 흔들립니다. 플레이가 시작되면 플레이어에 자동으로 붙어 씬은 고치지 않습니다.
/// 확률과 회복량은 모두 임시 값입니다. 룰렛 기획(발동 조건 · 결과 종류)이 정해지면 그에 맞춰 바꿔야 합니다.
/// </summary>
[DefaultExecutionOrder(110)]
public class RandomSkill : MonoBehaviour
{
    [Header("키 · 확률 (임시 값)")]
    public Key key = Key.Q;
    [Tooltip("확률처럼 쓰는 비중. 지금 합이 110: 빔 10 · 보스 회복 10 · 내 회복 5 · 분신 15 · 속성 탄환 20 · 시간 정지 10 · 저격총 10 · 탄환 증감 30")]
    public float beamWeight = 10f;
    public float bossHealWeight = 10f;
    public float playerHealWeight = 5f;
    [Tooltip("쉬움 · 보통에서 보스 회복의 확률 (%). 줄어든 만큼 다른 결과에 똑같이 나눔")]
    public float easyNormalBossHealPercent = 3f;
    [Tooltip("쉬움 · 보통에서 탄환 증감에서 내 체력 회복으로 옮기는 확률 (%p)")]
    public float easyNormalAmmoToHealPercent = 0.1f;
    [Tooltip("쉬움 · 보통에서 환영 분신에서 내 체력 회복으로 옮기는 확률 (%p)")]
    public float easyNormalDecoyToHealPercent = 0.5f;
    public float decoyWeight = 15f;
    public float elementalWeight = 20f;
    public float stopWeight = 10f;
    public float ammoWeight = 30f;
    [Tooltip("저격총 (SniperSkill). 탄환 값을 치른 뒤 재장전 중이면(탄창이 비면) 이번 뽑기에서는 빠짐")]
    public float sniperWeight = 10f;
    [Tooltip("Q를 돌리지 않고 저격총을 바로 꺼내는 키 (마나 · 쿨타임 · 탄환 없이) (임시)")]
    public Key sniperKey = Key.F6;
    [Tooltip("물 속성 탄환 2발을 바로 받는 시험 키 (임시)")]
    public Key waterKey = Key.F7;
    [Tooltip("Q를 돌리지 않고 빔을 바로 쏘는 시험 키 (마나 · 쿨타임 없이) (임시)")]
    public Key beamKey = Key.F8;
    [Tooltip("보스 회복이 끝난 뒤 다시 쓸 수 있을 때까지 (초)")]
    public float healCooldown = 1f;

    [Header("회복 (임시 값)")]
    [Tooltip("보스가 회복하는 양: 보스 최대 체력의 비율")]
    [Range(0f, 1f)] public float healShare = 0.15f;
    [Tooltip("쓰러진 보스를 되살릴 때 체력 비율 (매우 어려움은 아래 값)")]
    [Range(0f, 1f)] public float reviveShare = 0.5f;
    [Range(0f, 1f)] public float veryHardReviveShare = 0.75f;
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
    public float decoyTouchRadius = 1.4f;
    [Tooltip("분신을 쓴 뒤 다시 쓸 수 있을 때까지 (초)")]
    public float decoyCooldown = 0.6f;

    [Header("속성 탄환 (임시 값)")]
    [Tooltip("속성 탄환을 받은 뒤 다시 쓸 수 있을 때까지 (초)")]
    public float elementalCooldown = 0.6f;
    [Tooltip("속성 탄환 스킬을 뽑았을 때 함께 받는 일반 탄환 수")]
    public int elementalBonusAmmo = 2;

    BeamSkill _beam;
    PlayerVitals _vitals;
    bool _healPlayer;          // 지금 회복이 플레이어 쪽인지
    float _playerHealCarry;
    SimplePlayerMover _mover;
    float _nextReady;
    float _cooldownUntil;   // Q 공용 쿨타임 (스킬마다 다른 짧은 대기와 별개)
    PlayerGun _gun;
    float _deniedAt = -100f;   // Q가 막힌 시각 (카드가 붉게 깜빡이며 흔들림)

    // 뽑기 연출 (QSkillReveal). 효과를 결과가 멈춘 뒤에 낼 때는 그때까지 기다림
    QSkillReveal _reveal;
    System.Action _pending;
    float _pendingAt;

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
        _reveal = QSkillReveal.Of(gameObject);
    }

    void OnDestroy()
    {
        EndHeal(false);
        if (_beam) _beam.useOwnKey = true;
    }

    void Update()
    {
        if (_healing) UpdateHeal();

        if (GameMenu.IsOpen || Time.timeScale <= 0f) return;
        if (_pending != null)
        {
            // 결과가 멈출 때까지 기다린 효과. 그동안은 Q를 받지 않음. 그사이 쓰러지면 나가지 않음
            if (Time.unscaledTime < _pendingAt || EyeCardThrow.Active) return;
            var waited = _pending;
            _pending = null;
            if (_vitals == null || !_vitals.IsDead) waited();
        }
        if (EyeCardThrow.Active) return;   // 보스의 눈에 카드를 던지는 동안
        var kb = Keyboard.current;
        if (kb != null && kb[beamKey].wasPressedThisFrame)
        {
            if (!SniperSkill.Busy && !_healing && !(_mover && _mover.Down) && !(_vitals && _vitals.IsDead)) StartBeam();
            return;
        }
        // 저격총을 든 채로도 받을 수 있음 (T로 켜서 저격총에 실음)
        if (kb != null && kb[waterKey].wasPressedThisFrame)
        {
            if (!(_vitals && _vitals.IsDead)) ElementalAmmo.Of(gameObject).Grant(Element.Water);
            return;
        }
        if (kb != null && kb[sniperKey].wasPressedThisFrame)
        {
            if (!SniperSkill.Busy && !_healing && !(_mover && _mover.Down) && !BeamSkill.AnyActive) StartSniper();
            return;
        }
        if (kb == null || !kb[key].wasPressedThisFrame) return;
        if (SniperSkill.Busy) return;   // 저격총을 든 동안은 Q를 받지 않음
        if (_healing || Time.time < _nextReady || (_mover && _mover.Down)) return;
        if (_beam != null && !_beam.CanBegin) return;   // 빔을 쓰는 중이거나 식히는 중
        if (Time.time < _cooldownUntil) { Deny(); return; }

        // 마나가 절반 이상 차 있어야 씀 (난이도와 상관없음). 마나는 보스를 맞혀야 참
        if (_vitals == null) _vitals = GetComponent<PlayerVitals>();
        if (_vitals != null && !_vitals.CanCast)
        {
            Deny();
            _vitals.DenyMana();
            return;
        }

        // 탄환을 바쳐야 씀 (재장전 중이거나 모자라면 못 씀)
        if (_gun == null) _gun = GetComponent<PlayerGun>();
        int ammoCost = Difficulty.SkillAmmoCost;   // 난이도: 쉬움 0 · 보통 2 · 어려움 4
        if (_gun != null && ammoCost > 0)
        {
            if (_gun.IsReloading || _gun.Ammo < ammoCost)
            {
                Deny();
                _gun.DenyAmmo();
                return;
            }
            _gun.AddAmmo(-ammoCost);   // 0발이 되면 자동 재장전
        }
        if (_vitals != null) _vitals.TrySpendMana();
        // 보스를 다 잡은 뒤에는 쿨타임이 2초로 줄어듦
        _cooldownUntil = Time.time + (BossTarget.AllDefeated ? Mathf.Min(2f, Difficulty.SkillCooldown) : Difficulty.SkillCooldown);

        float beam = _beam != null ? Mathf.Max(0f, beamWeight) : 0f;
        float bossHeal = Mathf.Max(0f, bossHealWeight);
        float playerHeal = _vitals != null ? Mathf.Max(0f, playerHealWeight) : 0f;
        float decoy = _mover != null ? Mathf.Max(0f, decoyWeight) : 0f;
        float elemental = Mathf.Max(0f, elementalWeight);
        float stop = Mathf.Max(0f, stopWeight);
        float ammo = Mathf.Max(0f, ammoWeight);
        // 저격총은 재장전 중에 꺼낼 수 없어서, 탄환 값을 치르다 탄창이 비어 재장전이 시작됐으면 이번에는 빠짐
        float sniper = _gun != null && _gun.IsReloading ? 0f : Mathf.Max(0f, sniperWeight);
        // 쉬움 · 보통: 보스 회복을 정해진 확률(%)로 줄이고, 줄어든 만큼 나올 수 있는 다른 결과에 똑같이 나눔 (합계는 그대로)
        if (!Difficulty.Hard)
        {
            float total = beam + bossHeal + playerHeal + decoy + elemental + stop + sniper + ammo;
            float cut = bossHeal - total * easyNormalBossHealPercent / 100f;
            int others = (beam > 0f ? 1 : 0) + (playerHeal > 0f ? 1 : 0) + (decoy > 0f ? 1 : 0) + (elemental > 0f ? 1 : 0)
                         + (stop > 0f ? 1 : 0) + (sniper > 0f ? 1 : 0) + (ammo > 0f ? 1 : 0);
            if (cut > 0f && others > 0)
            {
                float add = cut / others;
                bossHeal -= cut;
                if (beam > 0f) beam += add;
                if (playerHeal > 0f) playerHeal += add;
                if (decoy > 0f) decoy += add;
                if (elemental > 0f) elemental += add;
                if (stop > 0f) stop += add;
                if (sniper > 0f) sniper += add;
                if (ammo > 0f) ammo += add;
            }
            // 이어서 탄환 증감 · 환영 분신의 확률 일부를 내 체력 회복으로 옮김
            if (playerHeal > 0f)
            {
                float fromAmmo = Mathf.Min(ammo, total * easyNormalAmmoToHealPercent / 100f);
                float fromDecoy = Mathf.Min(decoy, total * easyNormalDecoyToHealPercent / 100f);
                ammo -= fromAmmo;
                decoy -= fromDecoy;
                playerHeal += fromAmmo + fromDecoy;
            }
        }
        // 어려움 · 매우 어려움: 위의 비중 대신 정해 둔 확률(%)을 씀. 나올 수 없는 결과(0)는 빠진 채로 둠
        if (Difficulty.Hard)
        {
            bool very = Difficulty.VeryHard;
            if (beam > 0f) beam = 10f;
            if (bossHeal > 0f) bossHeal = very ? 1f : 3f;
            if (playerHeal > 0f) playerHeal = very ? 12f : 10f;
            if (decoy > 0f) decoy = 15f;
            if (elemental > 0f) elemental = 20f;
            if (stop > 0f) stop = 10f;
            if (sniper > 0f) sniper = 10f;
            if (ammo > 0f) ammo = 22f;
        }
        float pick = Random.value * (beam + bossHeal + playerHeal + decoy + elemental + stop + sniper + ammo);
        // 무엇이 나오든 실린더를 돌리는 소리로 시작 (탄환 스킬은 그 소리에 실린더가 들어 있음)
        if (pick < beam + bossHeal + playerHeal + decoy + elemental + stop + sniper) Sfx.Play("Skill_Roll");
        QSkillReveal.Result result;
        string label;
        System.Action effect;
        if (pick < beam)
        {
            result = QSkillReveal.Result.Beam;
            label = "빔";
            effect = StartBeam;
        }
        else if (pick < beam + bossHeal) { result = QSkillReveal.Result.BossHeal; label = "보스 회복"; effect = () => StartHeal(false); }
        else if (pick < beam + bossHeal + playerHeal) { result = QSkillReveal.Result.PlayerHeal; label = "체력 회복"; effect = () => StartHeal(true); }
        else if (pick < beam + bossHeal + playerHeal + decoy) { result = QSkillReveal.Result.Decoy; label = "환영 분신"; effect = StartDecoy; }
        else if (pick < beam + bossHeal + playerHeal + decoy + elemental) { result = QSkillReveal.Result.Elemental; label = "속성 탄환"; effect = StartElemental; }
        else if (pick < beam + bossHeal + playerHeal + decoy + elemental + stop) { result = QSkillReveal.Result.TimeStop; label = "시간 정지"; effect = StartTimeStop; }
        else if (pick < beam + bossHeal + playerHeal + decoy + elemental + stop + sniper) { result = QSkillReveal.Result.Sniper; label = "저격총"; effect = StartSniper; }
        else
        {
            int amount = RollAmmo();
            result = amount > 0 ? QSkillReveal.Result.AmmoUp : QSkillReveal.Result.AmmoDown;
            label = amount > 0 ? "탄환 +" + amount : "탄환 " + amount;
            effect = () => StartAmmo(amount);
        }

        // 뽑힌 순간의 연출 (위쪽 반원 룰렛 휠). 효과는 휠이 결과에 멈출 때 나감
        if (_reveal != null)
        {
            _reveal.Play(result, label);
            _pending = effect;
            _pendingAt = Time.unscaledTime + _reveal.land;
        }
        else effect();
    }

    // ───────────────────────── 빔 ─────────────────────────

    void StartBeam()
    {
        if (_beam == null || !_beam.CanBegin) return;   // 기다리는 사이에 빔을 쓸 수 없게 됨
        _beam.StartBeam();
    }

    // ───────────────────────── 저격총 ─────────────────────────

    /// <summary>저격총을 꺼냄: Q 뽑기로 나왔거나(마나 · 탄환은 이미 치름) sniperKey를 누름</summary>
    void StartSniper()
    {
        if (_gun == null) _gun = GetComponent<PlayerGun>();
        // 휠이 도는 사이 R로 재장전을 시작했으면, 탄이 남아 있는 한 재장전을 멈추고 꺼냄 (치른 값이 헛되지 않게)
        if (_gun != null && _gun.IsReloading && _gun.Ammo > 0) _gun.CancelReload();
        if (_gun != null && _gun.IsReloading) { Deny(); _gun.DenyAmmo(); return; }
        if (!SniperSkill.Of(gameObject).Begin()) { Deny(); return; }
        _nextReady = Time.time + 0.6f;
    }

    // ───────────────────────── 탄환 증가 · 감소 ─────────────────────────

    // 모든 난이도에서 줄어들기만 함: 1발 25% · 2발 25% · 3발 20% · 4발 15% · 5발 10% · 6발 5% (임시 값). 연출에 보여 주려고 미리 뽑음
    static int RollAmmo()
    {
        float r = Random.value * 100f;
        return -(r < 25f ? 1 : r < 50f ? 2 : r < 70f ? 3 : r < 85f ? 4 : r < 95f ? 5 : 6);
    }

    void StartAmmo(int amount)
    {
        var gun = GetComponent<PlayerGun>();
        // 탄환 +6이 나오면 재장전을 취소하고 바로 받음
        if (gun != null && amount == 6 && gun.IsReloading) gun.CancelReload();
        if (gun != null) gun.AddAmmo(amount);
        Sfx.Play(amount > 0 ? "Ammo_Up" : "Ammo_Down");
        _nextReady = Time.time + 0.6f;
    }

    // ───────────────────────── 시간 정지 ─────────────────────────

    void StartTimeStop()
    {
        var stop = TimeStop.Of(gameObject);
        stop.Begin();
        _nextReady = Time.time + stop.duration;   // 정지 중에는 다시 못 씀
    }

    // ───────────────────────── 속성 탄환 ─────────────────────────

    void StartElemental()
    {
        ElementalAmmo.Of(gameObject).Grant();
        // 속성 탄환을 뽑으면 일반 탄환도 2발 더 받음 (재장전 중이면 끝난 뒤 적용)
        if (_gun == null) _gun = GetComponent<PlayerGun>();
        if (_gun != null) _gun.AddAmmo(elementalBonusAmmo);
        Sfx.Play("Element_Grant");
        _nextReady = Time.time + elementalCooldown;
    }

    // ───────────────────────── 환영 분신 ─────────────────────────

    void StartDecoy()
    {
        PhantomDecoy.Spawn(_mover, decoyLifetime, decoyBlastRadius, decoyDamage, decoyTouchRadius);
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
                boss.Revive(Mathf.Max(1, Mathf.RoundToInt(boss.maxHealth * (Difficulty.VeryHard ? veryHardReviveShare : reviveShare))));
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
        _pending = null;
        if (_reveal != null) _reveal.Stop();
        _nextReady = 0f;
        _cooldownUntil = 0f;
        _deniedAt = -100f;
        if (PhantomDecoy.Current != null) Destroy(PhantomDecoy.Current.gameObject);
        if (TryGetComponent(out TimeStop stop)) stop.End();
        if (TryGetComponent(out SniperSkill sniper)) sniper.ResetState();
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

    // ───────────────────────── Q 카드 ─────────────────────────

    float _cardUp;   // 0 = 엎어진 검은 카드, 1 = 뒤집혀 올라온 흰 카드

    // 탄 실린더 왼쪽의 스페이드 카드가 Q 상태. 마나가 모이는 만큼 스페이드가 차고, 쓸 수 있으면 흰 앞면으로 뒤집혀 올라옴.
    // 쿨타임이면 엎어진 채 남은 초를 보여 줌
    void DrawSkillCard(float scale)
    {
        bool cooling = Time.time < _cooldownUntil;
        float share = _vitals == null ? 1f : _vitals.CastShare;
        bool ready = !cooling && share >= 1f;
        _cardUp = Mathf.MoveTowards(_cardUp, ready ? 1f : 0f, Time.unscaledDeltaTime / 0.22f);
        float up = PaperCanvas.OutCubic(_cardUp), turn = Mathf.Abs(_cardUp * 2f - 1f);
        bool front = _cardUp >= 0.5f;

        float deny = UiTheme.DenyFlash(_deniedAt);
        // 마나가 들어오는 동안 카드가 살짝 떠오르며 보라로 물듦
        float glow = _vitals == null ? 0f : _vitals.ManaGlow, lift = glow * glow, tall = 92f * scale * (1f + 0.07f * lift), lean = -6f * up - 4f * lift;
        var at = new Vector2(Screen.width - 276f * scale + UiTheme.DenyShake(_deniedAt, scale), Screen.height - (Mathf.Lerp(60f, 94f, up) + 10f * lift) * scale);
        ManaGainFx.CardAt(at);
        var old = GUI.matrix;
        if (front) UiTheme.PlayingCard(at, tall, lean, turn, Color.Lerp(Color.Lerp(UiTheme.Text, ManaPaper, glow * 0.7f), UiTheme.Danger, deny * 0.6f), UiTheme.Ink, UiTheme.Hot, scale);
        else UiTheme.PlayingCard(at, tall, lean, turn, Color.Lerp(UiTheme.Ink, ManaInk, glow * 0.8f), Color.Lerp(Color.Lerp(UiTheme.Muted, ManaPaper, glow), UiTheme.Danger, deny), UiTheme.Fade(UiTheme.Ink, 0.5f), scale);
        var suit = at + new Vector2(0f, 5f * scale);
        float size = 42f * scale;
        UiTheme.DrawSuit(PaperCanvas.Suit.Spade, suit, size, front ? UiTheme.Hot : UiTheme.Trough);
        if (!front)
        {
            // 방금 찬 윗부분은 밝게
            if (glow > 0f) UiTheme.DrawSuitPart(PaperCanvas.Suit.Spade, suit, size, UiTheme.Fade(Color.Lerp(FillingSpade, Color.white, glow), cooling ? 0.7f : 1f), share);
            UiTheme.DrawSuitPart(PaperCanvas.Suit.Spade, suit, size, cooling ? UiTheme.Fade(FillingSpade, 0.55f) : FillingSpade, share - 0.16f * glow);
        }
        var corner = UiTheme.Style(UiTheme.Face.Display, 18f * scale, TextAnchor.MiddleCenter);
        UiTheme.Label(new Rect(at.x - 32f * scale, at.y - 43f * scale, 24f * scale, 22f * scale), key.ToString(), corner, front ? UiTheme.Ink : UiTheme.Muted, 0f);
        if (cooling)
            UiTheme.Label(new Rect(at.x - 33f * scale, suit.y - 20f * scale, 66f * scale, 40f * scale), Mathf.CeilToInt(_cooldownUntil - Time.time).ToString(),
                UiTheme.Style(UiTheme.Face.Display, 30f * scale, TextAnchor.MiddleCenter), Color.Lerp(UiTheme.Text, UiTheme.Danger, deny), 0.8f, 1.5f * scale);
        GUI.matrix = old;
    }

    static readonly Color FillingSpade = new Color32(138, 104, 216, 255);
    static readonly Color ManaInk = new Color32(77, 46, 140, 255), ManaPaper = new Color32(214, 190, 255, 255);   // 마나가 들어올 때의 카드 바탕 (뒷면 · 앞면과 테두리)

    /// <summary>스킬을 쓸 수 없을 때: 빈 총 소리가 나고 카드가 흔들림. 모자란 것(마나 · 탄)은 그쪽 막대와 실린더가 깜빡임</summary>
    void Deny()
    {
        Sfx.Play("Skill_Denied");
        _deniedAt = Time.unscaledTime;
    }

    void OnGUI()
    {
        if (GameMenu.IsOpen || Event.current.type != EventType.Repaint) return;
        if (!BeamCutscene.Playing && !KillSilhouette.Playing) DrawSkillCard(Screen.height / 720f);
    }
}
