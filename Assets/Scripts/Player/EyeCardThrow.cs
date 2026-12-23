using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 기절한 지렁이의 얼굴 앞에서 E: 눈에 카드를 던져 꽂고, 그 카드를 총으로 쏴 터뜨림 (시안 C "꽂고 쏜다", 2026-12-22 사용자 선택).
/// - 지렁이가 쓰러져 얼굴이 자리를 잡으면(WormBoss.EyeOpen) 얼굴 앞에 땅을 딛고 섰을 때 눈에 E 표시가 뜸. 한 번 기절할 때 한 번만 쓸 수 있음
/// - 꽂히는 순간(끝이 닿고, 쑥 들어가고, 부르르 떪)과 꽂혀 있는 동안(카드도 눈도 멎고 카메라만 천천히 다가감)이 뚜렷이 달라야 함 (2026-12-22 사용자)
/// - 던지는 동안은 움직이거나 쏘지 못하는 대신 피해를 받지 않고, 카메라가 눈 쪽을 봄. 보스는 던지기가 끝날 때까지 깨어나지 않음
/// - 왼손 동작은 CardFlickPose, 총을 겨누는 오른팔은 GunFirePose(PlayerGun이 GunTarget을 넘김)
/// - 피처럼 보이는 것은 쓰지 않음: 금빛 불꽃과 종잇조각만. 눈알에 금이 가는 것도 어색해서 뺌 (2026-12-22 사용자)
/// 씬을 고칠 필요 없이 플레이를 시작하면 플레이어에 스스로 붙습니다. 수치는 모두 임시 값입니다.
/// </summary>
[DefaultExecutionOrder(120)] // 손의 자세가 다 정해진 뒤(ReloadAnim 110) 손끝에 카드를 놓음
public class EyeCardThrow : MonoBehaviour
{
    [Header("쓸 수 있는 자리")]
    public Key key = Key.E;
    [Tooltip("눈에서 이만큼 안에 서야 함 (m, 수평 거리)")]
    public float reach = 11f;
    [Tooltip("얼굴 정면에서 벗어날 수 있는 각도 (도)")]
    public float frontAngle = 50f;

    [Header("피해 (체력, 난이도와 상관없음)")]
    public int stickDamage = 20;
    public int shotDamage = 80;

    [Header("카드 크기 (높이, m)")]
    [Tooltip("손에 든 카드")]
    public float handCard = 0.17f;
    [Tooltip("눈에 꽂힌 카드")]
    public float stuckCard = 1.45f;

    // E를 누른 뒤의 시간표 (초). 손에서 떠나는 때는 클립이 정함
    const float Release = CardFlickPose.ReleaseTime, StickAt = Release + 0.17f, GunUpAt = 66f / 60f, ShotAt = 99f / 60f, GunDownAt = 1.76f, EndAt = 2.2f;
    const float GunEase = 0.42f;   // 총 든 팔과 고개가 카드 쪽으로 오르내리는 시간. EndAt은 GunDownAt에서 이만큼 지난 뒤여야 함 (먼저 끝나면 팔이 뚝 떨어짐)
    const float DriveIn = 0.06f, Deep = 0.28f, Quiver = 0.45f;   // 끝이 닿은 뒤 밀려 들어가는 시간, 박힌 깊이(카드 높이의 비율), 그 뒤 떠는 시간. 쏘기 전에 다 멎어야 함
    const float LookTime = 0.6f;   // 카메라가 눈 쪽으로 돌아가는 시간
    const float LookAside = 9f;   // 카드를 든 왼손이 모자에 가리지 않게 비켜 보는 각도 (도)

    /// <summary>던지는 중</summary>
    public static bool Active { get; private set; }
    /// <summary>총으로 겨눌 곳 (꽂힌 카드). 겨눌 때가 아니면 null</summary>
    public static Vector3? GunTarget { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Active = false; GunTarget = null; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        foreach (var mover in FindObjectsByType<SimplePlayerMover>(FindObjectsSortMode.None))
            if (!mover.TryGetComponent(out EyeCardThrow _)) mover.gameObject.AddComponent<EyeCardThrow>();
    }

    /// <summary>눈에 꽂힌 카드. 쏘지 못한 채 보스가 깨어나면 떨어짐</summary>
    class Mark
    {
        public WormBoss worm;
        public Transform card, shade;
    }

    class Scrap
    {
        public Transform t;
        public Vector3 velocity, spin, size;
        public float age;
    }

    SimplePlayerMover _mover;
    PlayerGun _gun;
    PlayerVitals _vitals;
    PlayerOrbitCamera _orbit;
    CardFlickPose _pose;
    GunFirePose _gunPose;

    readonly HashSet<WormBoss> _used = new HashSet<WormBoss>();
    readonly List<Mark> _marks = new List<Mark>();
    readonly List<Scrap> _scraps = new List<Scrap>();

    WormBoss _near, _worm;          // E를 누르면 던질 지렁이, 지금 던지고 있는 지렁이
    float _time;
    bool _thrown, _stuck, _shot;
    Transform _card;
    Vector3 _from, _slot, _facing;
    Quaternion _fromTurn;
    float _stuckFor;
    Vector3 _entry, _axis, _face, _normal;   // 박히는 자리와 카드가 솟은 쪽 · 앞면 · 눈알 표면의 바깥쪽. 꽂힌 뒤에는 눈알 기준
    Mark _mark;

    void Awake() => _mover = GetComponent<SimplePlayerMover>();

    void Start()
    {
        _gun = GetComponent<PlayerGun>();   // 총도 플레이를 시작할 때 붙으므로 여기서 찾음
        _vitals = PlayerVitals.Of(_mover);
        _orbit = _mover.orbitCamera ? _mover.orbitCamera : FindFirstObjectByType<PlayerOrbitCamera>();
        var anim = GetComponentInChildren<CCharacterAnim>();
        if (anim && !anim.TryGetComponent(out _pose)) _pose = anim.gameObject.AddComponent<CardFlickPose>();
        if (!anim || !_gun || !_pose.enabled) { enabled = false; return; }
        PrepareArt();
    }

    void OnDisable()
    {
        if (Active) Finish();
    }

    void OnDestroy()
    {
        ResetState();
        foreach (var m in new[] { _paper, _edge, _suit, _suitDark, _shade }) if (m) Destroy(m);
        if (_suitArt) Destroy(_suitArt);
        if (_shadeArt) Destroy(_shadeArt);
        if (_round) Destroy(_round);
        if (_quad) Destroy(_quad);
    }

    /// <summary>새 게임 · 다시 하기 · 불러오기: 던지던 것과 남은 카드를 모두 치움</summary>
    public void ResetState()
    {
        if (Active) Finish();
        _used.Clear();
        _near = null;
        foreach (var m in _marks) Clear(m);
        _marks.Clear();
        foreach (var s in _scraps) if (s.t) Destroy(s.t.gameObject);
        _scraps.Clear();
    }

    // ───────────────────────── 입력 · 단계 ─────────────────────────

    void Update()
    {
        if (GameMenu.IsOpen || Time.timeScale <= 0f) return;
        _used.RemoveWhere(w => !w || !w.Stunned);
        UpdateMarks();
        UpdateScraps(Time.deltaTime);

        if (!Active)
        {
            _near = Free ? Nearest() : null;
            var kb = Keyboard.current;
            if (_near && kb != null && kb[key].wasPressedThisFrame) Begin(_near);
            return;
        }

        // 쓰러졌거나 보스가 사라졌으면 바로 놓음 (카드가 이미 꽂혔으면 꽂힌 채로 둠)
        if (_mover.Down || !_worm || !_worm.isActiveAndEnabled) { Finish(); return; }
        _time += Time.deltaTime;
        _pose.time = _time;
        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(_facing), 1f - Mathf.Exp(-14f * Time.deltaTime));
        LookAtEye();
        if (_orbit) _orbit.closeUp = CloseUp(_time);
        // 겨누는 곳은 PlayerGun이 다음 프레임에 읽어 오른팔을 듦
        GunTarget = _stuck && !_worm.Target.IsDead && _time >= GunUpAt && _time < GunDownAt ? (_card ? _card.position : _slot) : (Vector3?)null;
        if (_gunPose || _pose.TryGetComponent(out _gunPose)) { _gunPose.headCalm = 0.6f; _gunPose.ease = GunEase; }
        // 꽂히는 피해로 이미 쓰러졌으면 쏠 것이 없으므로 일찍 끝냄
        if (_time >= EndAt || _worm.Target.IsDead && !_shot && _time >= StickAt + 0.3f) Finish();
    }

    // 카메라 거리: 던질 때까지 다가감 → 꽂히면 조금 물러남 → 꽂혀 있는 동안 천천히 다가감 → 쏘면 제자리로
    static float CloseUp(float t)
    {
        float k = Mathf.Lerp(1f, 0.66f, Mathf.SmoothStep(0f, 1f, t / 0.45f));
        float hold = Mathf.Lerp(0.82f, 0.70f, Mathf.InverseLerp(StickAt, ShotAt, t));
        k = Mathf.Lerp(k, hold, Mathf.SmoothStep(0f, 1f, (t - Release - 0.05f) / 0.22f));
        return Mathf.Lerp(k, 1f, Mathf.SmoothStep(0f, 1f, (t - ShotAt) / 0.4f));
    }

    /// <summary>땅을 딛고 서 있고 다른 것을 하고 있지 않음</summary>
    bool Free => !_mover.Down && !_mover.inputLocked && !_mover.grappling && !_mover.Airborne && !_mover.Dodging && !_mover.Rising && !_mover.Sliding
        && !BeamSkill.AnyActive && !SniperSkill.Busy;

    WormBoss Nearest()
    {
        WormBoss best = null;
        float nearest = reach;
        foreach (var target in BossTarget.All)
        {
            if (!target || !target.TryGetComponent(out WormBoss worm) || !worm.EyeOpen || _used.Contains(worm)) continue;
            Vector3 to = Flat(transform.position - worm.Eyeball);
            if (to.magnitude >= nearest || Vector3.Angle(to, Flat(worm.MouthForward)) > frontAngle) continue;
            nearest = to.magnitude;
            best = worm;
        }
        return best;
    }

    static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

    void Begin(WormBoss worm)
    {
        Active = true;
        _worm = worm;
        _near = null;
        _used.Add(worm);
        _time = 0f;
        _thrown = _stuck = _shot = false;
        worm.holdStun = true;
        _mover.inputLocked = true;
        if (_orbit) _orbit.inputLocked = true;
        _vitals.GrantFullSafe(EndAt + 0.3f);
        _facing = Flat(worm.Eyeball - transform.position).normalized;
        _card = MakeCard();
        _card.localScale = Vector3.zero;
        Sfx.Play("Card_In", 0.6f);
    }

    void Finish()
    {
        Active = false;
        GunTarget = null;
        _mover.inputLocked = false;
        if (_orbit) { _orbit.inputLocked = false; _orbit.closeUp = 1f; }
        if (_pose) _pose.time = -1f;
        if (_gunPose) _gunPose.headCalm = _gunPose.ease = 0f;
        if (_worm) _worm.holdStun = _worm.eyeCalm = false;
        if (_card && !_stuck) Destroy(_card.gameObject);
        _card = null;
        _worm = null;
        _mark = null;
    }

    // 던지기 시작할 때 눈이 화면 위쪽에 들어오게 카메라를 돌림. 그 뒤로는 그대로 둠
    void LookAtEye()
    {
        if (!_orbit || _time > LookTime) return;
        Vector3 to = _worm.Eyeball - _orbit.Pivot;
        float k = 1f - Mathf.Exp(-8f * Time.deltaTime);
        float up = Mathf.Atan2(to.y, Flat(to).magnitude) * Mathf.Rad2Deg;
        _orbit.yaw = Mathf.Repeat(Mathf.LerpAngle(_orbit.yaw, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg + LookAside, k) + 180f, 360f) - 180f;
        _orbit.pitch = Mathf.Lerp(_orbit.pitch, Mathf.Clamp(-up * 0.55f, -20f, 5f), k);
    }

    // ───────────────────────── 카드 ─────────────────────────

    void LateUpdate()
    {
        if (!Active || !_worm || Time.deltaTime <= 0f) return;
        if (!_stuck && _card)
        {
            if (_time < Release)
            {
                float shown = Mathf.SmoothStep(0f, 1f, (_time - CardFlickPose.ShowTime) / 0.1f);
                _pose.Hold(handCard, shown, out _from, out _fromTurn);
                _card.SetPositionAndRotation(_from, _fromTurn);
                _card.localScale = Vector3.one * (handCard * shown);
            }
            else Fly(Mathf.Clamp01((_time - Release) / (StickAt - Release)));
        }
        if (_stuck && !_shot && _card) PoseStuck();
        if (_stuck && !_shot && _time >= ShotAt && !_worm.Target.IsDead) Shoot();
    }

    /// <summary>
    /// 박히는 자리: 눈동자 바로 아래 노란 부분. 뿌리가 눈에 띄고, 카드의 몸통은 검은 눈동자 앞에 섬.
    /// 카드의 폭을 눈알 표면과 나란하게 둬 박힌 선이 곧게 나오게 함 (비스듬하면 뜯긴 것처럼 보임)
    /// </summary>
    void Aim()
    {
        Vector3 forward = _worm.MouthForward, me = Flat(transform.position - _worm.Eyeball).normalized;
        forward = (Vector3.Slerp(Flat(forward).normalized, me, 0.4f) + Vector3.up * forward.y).normalized;   // 옆에서 던져도 앞면이 보이게 던진 사람 쪽으로
        Vector3 up = Vector3.up, left = Vector3.Cross(up, Flat(forward).normalized);   // 던지는 사람이 볼 때 왼쪽
        _normal = (forward - up * 0.7f - left * 0.32f).normalized;
        _axis = (forward * 0.75f + up * 0.65f - left * 0.12f).normalized;
        _face = Vector3.ProjectOnPlane(_normal, _axis).normalized;
        _entry = _worm.EyeSurface(_normal);
    }

    void Fly(float k)
    {
        if (!_thrown)
        {
            _thrown = true;
            _worm.eyeCalm = true;   // 돌던 눈알이 멎음: 닿는 자리가 정해지고, 꽂힌 뒤와 이어짐
            Sfx.Play("Card_Deal", 0.7f);
            Sfx.Play("Card_Cut", 0.7f);
        }
        // 눈의 자리는 머리가 조금씩 움직이므로 날아가는 동안에도 다시 잼. 마지막에는 카드 끝부터 찌르며 들어감
        Aim();
        Vector3 tip = _entry + _axis * (stuckCard * 0.5f), before = tip + _axis * 2.2f + Vector3.Cross(Vector3.up, -_facing) * 0.5f;
        Vector3 was = _card.position, at = (1f - k) * (1f - k) * _from + 2f * k * (1f - k) * before + k * k * tip;
        // 납작하게 누워 팽그르르 돌다가 끝을 눈 쪽으로 세움
        Quaternion spin = Quaternion.LookRotation(Vector3.up * 0.7f - _facing * 0.5f, _facing) * Quaternion.AngleAxis(k * 900f, Vector3.forward);
        Quaternion turn = Quaternion.Slerp(Quaternion.Slerp(_fromTurn, spin, k * 6f), Quaternion.LookRotation(-_face, _axis), Mathf.SmoothStep(0f, 1f, (k - 0.5f) / 0.35f));
        _card.SetPositionAndRotation(at, turn);
        _card.localScale = Vector3.one * Mathf.Lerp(handCard, stuckCard, Mathf.Pow(k, 1.3f));
        if (Time.deltaTime > 0.004f && (at - was).sqrMagnitude > 0.01f) InkShotFx.Tracer(was, at, Trail, 0.7f + 0.9f * k);
        if (k >= 1f) Stick();
    }

    static readonly Color Trail = new Color(1f, 0.95f, 0.82f);

    /// <summary>꽂히는 순간: 끝이 닿은 채 화면이 멈칫함. 밀려 들어가고 떠는 것은 바로 뒤이어 도는 PoseStuck</summary>
    void Stick()
    {
        _stuck = true;
        _stuckFor = 0f;
        Transform eye = _worm.EyeBone;
        _card.SetParent(eye, true);
        // 뿌리의 그늘: 표면에 닿아 있는 것이 보이게
        var shade = Part("CardShade", null, _quad, _shade).transform;
        Vector3 wide = Vector3.Cross(_axis, _face).normalized;
        shade.SetPositionAndRotation(_entry + _normal * 0.05f, Quaternion.LookRotation(-_normal, Vector3.Cross(_normal, wide)));
        shade.localScale = new Vector3(1.05f, 0.42f, 1f) * stuckCard;
        shade.SetParent(eye, true);
        _mark = new Mark { worm = _worm, card = _card, shade = shade };
        _marks.Add(_mark);
        // 불꽃은 카드가 솟은 반대쪽으로 튀어 카드를 가리지 않게
        BrushHitFx.Burst(_entry, _normal - _axis * 0.8f, 0.8f, _worm.EyeSocket);
        _entry = eye.InverseTransformPoint(_entry);
        _axis = eye.InverseTransformDirection(_axis);
        _face = eye.InverseTransformDirection(_face);
        Damage(stickDamage);
        _worm.StrikeEye(6f, 0.5f);
        var fx = CameraEffects.Current;
        if (fx != null) { fx.HitConfirm(false); fx.Slam(0.55f); }
        Sfx.Play("Card_Pierce", 0.75f);
        Sfx.Play("Card_Stamp", 0.5f);
    }

    /// <summary>끝만 닿음 → 쑥 밀려 들어감 → 뿌리를 축으로 부르르 떪 → 완전히 멎음 (꽂혀 있음)</summary>
    void PoseStuck()
    {
        Transform eye = _worm.EyeBone;
        Vector3 entry = eye.TransformPoint(_entry), axis = eye.TransformDirection(_axis), face = eye.TransformDirection(_face);
        float k = Mathf.Clamp01(_stuckFor / DriveIn), after = Mathf.Max(0f, _stuckFor - DriveIn);
        float quiver = Mathf.Exp(-7.5f * after) * Mathf.Clamp01((Quiver - after) * 8f);
        float buried = Mathf.Lerp(0.03f, Deep + 0.07f * quiver, k * (2f - k));
        Quaternion shake = Quaternion.AngleAxis(15f * quiver * Mathf.Sin(52f * after), face) * Quaternion.AngleAxis(9f * quiver * Mathf.Sin(67f * after), Vector3.Cross(axis, face));
        axis = shake * axis;
        _slot = entry + axis * (stuckCard * (0.5f - buried));
        _card.SetPositionAndRotation(_slot, Quaternion.LookRotation(-(shake * face), axis));
        _stuckFor += Time.deltaTime;
    }

    void Shoot()
    {
        _shot = true;
        Vector3 at = _card ? _card.position : _slot;
        Quaternion turn = _card ? _card.rotation : Quaternion.identity;
        _gun.ShowShot(at);
        if (_mark != null) { Clear(_mark); _marks.Remove(_mark); _mark = null; }
        _card = null;
        Tear(at, turn);
        Vector3 root = _worm.EyeBone.TransformPoint(_entry), away = Vector3.up * 0.4f - _facing;
        BrushHitFx.Burst(root, away, 3f, _worm.EyeSocket);
        BrushHitFx.Burst(root + Vector3.up * 0.3f, Vector3.up, 1.6f, _worm.EyeSocket);
        Damage(shotDamage);
        _worm.StrikeEye(11f, 1f);
        var fx = CameraEffects.Current;
        if (fx != null) { fx.HitConfirm(true); fx.Slam(1f); }
        Sfx.Play("Card_Pierce", 0.9f);
        Sfx.Play("Beam_Shatter", 0.55f);
        if (!_worm.Target.IsDead) Sfx.On("Boss_Hurt", _worm.EyeSocket);
    }

    void Damage(int amount)
    {
        var boss = _worm.Target;
        bool tint = boss.tintOnHit;
        boss.tintOnHit = false;   // 온몸이 붉게 물들지 않게 (총알과 같음)
        boss.TakeHit(amount, _facing, null, false, 0f);
        boss.tintOnHit = tint;
    }

    // ───────────────────────── 종잇조각 ─────────────────────────

    void UpdateMarks()
    {
        for (int i = _marks.Count - 1; i >= 0; i--)
        {
            var m = _marks[i];
            if (m.card && m.worm && (m.worm.Stunned || m.worm.Target.IsDead)) continue;   // 쓰러진 보스에는 그대로 남음
            if (m.card) { Drop(m.card); m.card = null; }
            Clear(m);
            _marks.RemoveAt(i);
        }
    }

    static void Clear(Mark m)
    {
        if (m.card) Destroy(m.card.gameObject);
        if (m.shade) Destroy(m.shade.gameObject);
    }

    // 쏘지 못한 채 남은 카드: 깨어날 때 떨어짐
    void Drop(Transform card)
    {
        card.SetParent(null, true);
        _scraps.Add(new Scrap { t = card, size = card.localScale, velocity = Vector3.up * 2f, spin = Random.insideUnitSphere * 300f });
    }

    /// <summary>카드가 찢겨 종잇조각으로 흩어짐</summary>
    void Tear(Vector3 at, Quaternion turn)
    {
        for (int i = 0; i < 22; i++)
        {
            bool suit = i % 4 == 0;
            var part = Part("CardScrap", null, suit ? _quad : _round, suit ? _suitDark : i % 5 == 0 ? _edge : _paper).transform;
            part.position = at + turn * new Vector3(Random.Range(-0.35f, 0.35f), Random.Range(-0.45f, 0.45f), 0f) * stuckCard;
            part.rotation = Random.rotation;
            Vector3 size = suit ? Vector3.one * Random.Range(0.14f, 0.28f) : new Vector3(Random.Range(0.10f, 0.34f), Random.Range(0.08f, 0.24f), 1f);
            _scraps.Add(new Scrap
            {
                t = part, size = size, spin = Random.insideUnitSphere * 700f,
                velocity = -_facing * Random.Range(1f, 6f) + Random.insideUnitSphere * 6f + Vector3.up * 3f,
            });
        }
        UpdateScraps(0f);
    }

    void UpdateScraps(float dt)
    {
        for (int i = _scraps.Count - 1; i >= 0; i--)
        {
            var s = _scraps[i];
            s.age += dt;
            if (!s.t || s.age > 1.5f)
            {
                if (s.t) Destroy(s.t.gameObject);
                _scraps.RemoveAt(i);
                continue;
            }
            s.velocity = (s.velocity + Vector3.down * (9f * dt)) * Mathf.Exp(-1.6f * dt);
            s.t.position += s.velocity * dt;
            s.t.Rotate(s.spin * dt);
            s.t.localScale = s.size * Mathf.Clamp01((1.5f - s.age) * 3f);
        }
    }

    // ───────────────────────── 카드 그림 ─────────────────────────

    Material _paper, _edge, _suit, _suitDark, _shade;
    Texture2D _suitArt, _shadeArt;
    Mesh _round, _quad;

    // 처음 던질 때 끊기지 않게 시작할 때 만들어 둠
    void PrepareArt()
    {
        _paper = Flat(UiTheme.Text);
        _edge = Flat(UiTheme.Ink);
        _suitArt = PaperCanvas.BakeSuit(PaperCanvas.Suit.Heart);
        _suit = Suit(UiTheme.Hot);
        _suitDark = Suit(UiTheme.Ink);
        _shadeArt = Soft();
        _shade = new Material(Shader.Find("Sprites/Default")) { mainTexture = _shadeArt, color = new Color(0.20f, 0.09f, 0.02f, 0.6f), renderQueue = 2980 };
        _round = RoundedCard();
        _quad = new Mesh { name = "CardSuit" };
        _quad.SetVertices(new[] { new Vector3(-0.5f, -0.5f), new Vector3(0.5f, -0.5f), new Vector3(0.5f, 0.5f), new Vector3(-0.5f, 0.5f) });
        _quad.SetUVs(0, new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up });
        _quad.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0);
    }

    static Material Flat(Color color)
    {
        var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
        var m = new Material(shader) { color = color };
        m.SetFloat("_Cull", 0f);   // 양면
        return m;
    }

    /// <summary>가운데가 진하고 둘레로 풀리는 동그라미 (꽂힌 카드 뿌리의 그늘)</summary>
    static Texture2D Soft()
    {
        const int Size = 32;
        var art = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { name = "CardShade", wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float r = new Vector2(x + 0.5f - Size / 2, y + 0.5f - Size / 2).magnitude / (Size / 2);
                art.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.SmoothStep(1f, 0f, r)));
            }
        art.Apply(false, true);
        return art;
    }

    Material Suit(Color color) => new Material(Shader.Find("Sprites/Default")) { mainTexture = _suitArt, color = color, renderQueue = 2990 };

    /// <summary>모서리가 둥근 높이 1의 카드 (가운데가 원점, 앞뒤는 ±Z)</summary>
    static Mesh RoundedCard()
    {
        const float w = 0.36f, h = 0.5f, r = 0.055f;
        const int Steps = 5;
        var vertices = new List<Vector3> { Vector3.zero };
        for (int corner = 0; corner < 4; corner++)
            for (int k = 0; k <= Steps; k++)
            {
                float a = (corner * 90f + k * 90f / Steps) * Mathf.Deg2Rad;
                vertices.Add(new Vector3((corner == 0 || corner == 3 ? w - r : r - w) + Mathf.Cos(a) * r, (corner < 2 ? h - r : r - h) + Mathf.Sin(a) * r, 0f));
            }
        var triangles = new List<int>();
        for (int i = 1; i < vertices.Count; i++) triangles.AddRange(new[] { 0, i, i % (vertices.Count - 1) + 1 });
        var mesh = new Mesh { name = "EyeCard" };
        mesh.SetVertices(vertices);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    static GameObject Part(string name, Transform parent, Mesh mesh, Material material, Vector3 at = default, float size = 1f, float turn = 0f)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = at;
        go.transform.localScale = Vector3.one * size;
        go.transform.localRotation = Quaternion.Euler(0f, 0f, turn);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        KillSilhouetteScreen.Keep(r);
        return go;
    }

    Transform MakeCard()
    {
        var card = new GameObject("EyeCard").transform;
        Part("Edge", card, _round, _edge, default, 1.05f);
        foreach (float side in new[] { -1f, 1f })
        {
            Part("Paper", card, _round, _paper, new Vector3(0f, 0f, side * 0.012f), 0.985f);
            float z = side * 0.02f;
            Part("Suit", card, _quad, _suit, new Vector3(0f, 0f, z), 0.5f);
            Part("Suit", card, _quad, _suit, new Vector3(-0.255f, 0.38f, z), 0.15f);
            Part("Suit", card, _quad, _suit, new Vector3(0.255f, -0.38f, z), 0.15f, 180f);
        }
        return card;
    }

    // ───────────────────────── 누를 키 ─────────────────────────

    void OnGUI()
    {
        if (Event.current.type != EventType.Repaint || !_near || Active || GameMenu.IsOpen || BeamCutscene.Playing || KillSilhouette.Playing) return;
        var view = Camera.main;
        if (!view) return;
        Vector3 at = view.WorldToScreenPoint(_near.EyeSurface(_near.MouthForward));
        if (at.z > 0f) UiTheme.KeyMark(new Vector2(at.x, Screen.height - at.y), key.ToString(), Screen.height / 720f);
    }
}
