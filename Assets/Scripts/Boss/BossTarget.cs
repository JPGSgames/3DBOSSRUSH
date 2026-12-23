using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 보스: 락온 대상, 체력, 피격 반응(빨간색 + 뒤로 젖혀짐), 화면 위쪽 체력바.
/// 활성화된 보스는 자동으로 목록에 등록됩니다.
/// </summary>
public class BossTarget : MonoBehaviour
{
    public static readonly List<BossTarget> All = new List<BossTarget>();

    /// <summary>맵의 보스가 모두 쓰러졌는지 (부활하면 다시 false). Q 스킬이 가벼워지는 때</summary>
    public static bool AllDefeated
    {
        get
        {
            bool any = false;
            foreach (var boss in All)
            {
                if (boss == null || !boss.isActiveAndEnabled) continue;
                any = true;
                if (!boss.IsDead) return false;
            }
            return any;
        }
    }

    public string bossName = "Boss";
    [Tooltip("체력바의 이름 오른쪽에 남은 체력을 숫자로 보여 줌 (\"350 / 500\")")]
    public bool showNumbers = true;
    [Tooltip("맞으면 맞은 자리에 \"HIT 8\"처럼 받은 피해를 띄움 (DamagePopup)")]
    public bool showDamage = true;
    [Tooltip("락온 시 바라볼 지점 (오브젝트 위치 기준 월드 오프셋)")]
    public Vector3 lockOffset = new Vector3(0f, 1f, 0f);

    [Header("Health")]
    public int maxHealth = 100;

    [Header("회복 아이템 (임시 값)")]
    [Tooltip("체력바를 이 칸 수로 나눠, 한 칸(=최대 체력의 1/칸수)이 깎일 때마다 플레이어 근처에 회복 아이템이 떨어짐. 마지막 칸(쓰러질 때)은 없음. 0이면 안 떨어짐")]
    public int dropSegments = 4;

    [Header("Head (headTest가 없는 보스만. 임시 값)")]
    [Tooltip("키의 위쪽에서 이 비율만큼이 머리 (0.25 = 위 25%)")]
    [Range(0.05f, 0.5f)] public float headRatio = 0.25f;

    [Header("Hit Reaction")]
    public Color hitColor = new Color(1f, 0.08f, 0.05f, 1f);
    [Tooltip("맞았을 때 hitColor로 물드는 정도 (1 = 완전히)")]
    [Range(0f, 1f)] public float hitTint = 1f;
    public float flashTime = 0.15f;
    [Tooltip("맞았을 때 뒤로 젖혀지는 최대 각도")]
    public float tiltAngle = 14f;
    public float tiltTime = 0.35f;

    /// <summary>끄면 오브젝트를 기울이지 않음 (WormBoss처럼 스스로 움직이는 몸)</summary>
    [System.NonSerialized] public bool useBodyTilt = true;
    /// <summary>헤드샷 판정(맞은 곳, 총알 방향). 있으면 높이 대신 이것으로 판정 (지렁이는 눈)</summary>
    [System.NonSerialized] public System.Func<RaycastHit, Vector3, bool> headTest;
    /// <summary>체력바가 나타난 정도 (등장 연출에서 0 → 1로 차오름)</summary>
    [System.NonSerialized] public float barReveal = 1f;
    /// <summary>맞은 충돌체(모르면 null)에 따른 피해 배율. 0이면 피해가 막힘. 없으면 모든 공격이 그대로 들어감</summary>
    [System.NonSerialized] public System.Func<Collider, float> damageGate;
    /// <summary>true인 동안은 총알 · 속성 탄환(물 제외)이 들어가지 않고 경직 게이지도 안 오름 (충격파 패턴)</summary>
    [System.NonSerialized] public System.Func<bool> bulletImmune;
    /// <summary>헤드샷일 때 체력 피해에 곱하는 배율을 알려 주는 함수 (없으면 1). 기절했는지 같은 상태에 따라 달라지게 함수로 받음</summary>
    [System.NonSerialized] public System.Func<float> headDamageScale;
    /// <summary>헤드샷일 때 기절 게이지가 차는 양에 곱하는 배율 함수 (없으면 1)</summary>
    [System.NonSerialized] public System.Func<float> headStunScale;
    /// <summary>총알이 막히던 몸통에도 피해가 들어가는 배율 (지렁이: 기절해 누워 있을 때만). 총의 헤드샷 피해에 곱함. 없거나 0이면 몸통은 막힘</summary>
    [System.NonSerialized] public System.Func<float> openBody;
    /// <summary>기절 게이지 (0~1, 체력바 아래의 노란 막대). 음수면 그리지 않음</summary>
    [System.NonSerialized] public float stunShare = -1f;
    /// <summary>기절 중 (게이지가 남은 기절 시간을 보여 줌)</summary>
    [System.NonSerialized] public bool stunned;
    /// <summary>기절에서 깨어나기까지 남은 시간 (초, 기절 중에만 씀)</summary>
    [System.NonSerialized] public float stunLeft;
    /// <summary>체력바를 카드 막대 대신 지렁이 몸통 그림(WormBar)으로 그림 (WormBoss가 켬)</summary>
    [System.NonSerialized] public bool wormBar;
    /// <summary>이 보스와 싸우는 동안 나는 곡의 이름 (MusicPlayer). 비어 있으면 음악 없음. 보스 스크립트가 정함</summary>
    [System.NonSerialized] public string music;
    /// <summary>그 곡의 한 마디 길이 (초)</summary>
    [System.NonSerialized] public float musicBar;
    float _blockedAt = -100f;   // 체력 피해 없이 막힌 마지막 시각

    /// <summary>피해를 받음 (공격이 날아간 수평 방향)</summary>
    public event System.Action<Vector3> Damaged;
    /// <summary>공격을 맞음 (막힌 공격 포함, 막기 전의 피해)</summary>
    public event System.Action<int> Struck;
    /// <summary>경직 게이지를 기절 한도의 비율(0~1)로 채움 (빔 · 분신 폭발)</summary>
    public event System.Action<float> StruckShare;
    /// <summary>저장 불러오기 / 새 게임으로 체력이 바뀜</summary>
    public event System.Action Restored;
    /// <summary>헤드샷을 맞음 (지렁이 2페이즈의 똬리를 푸는 데 씀)</summary>
    public event System.Action HeadShot;

    public Vector3 LockPoint => _scripted ? _lockPoint : transform.position + lockOffset;
    // 카메라가 락온 구도를 잡을 때 쓰는 크기. 맞아서 젖혀져도 흔들리지 않게 원래 자세 기준
    public Vector3 Feet => _scripted ? _feet : (_posed ? _basePosition : transform.position) + Vector3.down * _feetOffset;
    public float Height => _headHeight + _feetOffset;
    public float Radius => _radius;
    public int DamageTaken { get; private set; }
    public int Health => Mathf.Max(0, maxHealth - DamageTaken);
    public bool IsDead => DamageTaken >= maxHealth;
    /// <summary>체력이 얼마 남지 않음 (체력바가 뛰고 전투 곡이 다급해짐)</summary>
    public bool InDanger => !IsDead && Health <= maxHealth * DangerShare;

    const float FallTime = 0.6f;
    const float DangerShare = 0.3f; // 체력이 이 비율 이하이면 막대가 뜀

    Collider _collider;
    float _headHeight, _feetOffset, _radius;
    bool _scripted;        // 크기와 락온 지점을 SetBody로 받는 보스
    Vector3 _lockPoint, _feet;

    readonly List<Material> _materials = new List<Material>();
    readonly List<Color> _baseColors = new List<Color>();
    bool _flashing;
    float _flashUntil;

    // 젖혀지거나 쓰러지기 전의 원래 자세
    bool _posed;
    Vector3 _basePosition;
    Quaternion _baseRotation;
    Vector3 _fallDirection;
    float _reactionTime;
    float _shownHealth;   // 체력바의 줄어드는 잔상
    float _trailWait;     // 잔상이 줄기 시작할 때까지 남은 시간
    float _barFlash;      // 맞은 직후 막대가 번쩍이는 정도
    float _stunFlash, _lastStun;   // 몸을 맞혀 기절 게이지가 찬 순간 번쩍이는 정도
    float _beat;          // 위험할 때 박동의 위상
    float _barFade = 1f;  // 쓰러지면 체력바가 사라짐

    void Awake()
    {
        if (!TryGetComponent(out ToonLook _)) gameObject.AddComponent<ToonLook>();

        _collider = GetComponent<Collider>();
        _headHeight = 2f;
        if (_collider)
        {
            Bounds b = _collider.bounds;
            _headHeight = b.max.y - transform.position.y;
            _feetOffset = transform.position.y - b.min.y;
            _radius = Mathf.Max(b.extents.x, b.extents.z);
        }
        _shownHealth = maxHealth;
    }

    int _baseMaxHealth;   // 난이도 배율을 곱하기 전의 최대 체력

    void OnEnable()
    {
        if (!All.Contains(this)) All.Add(this);
        Difficulty.Changed += ApplyDifficulty;
        ApplyDifficulty();
    }

    void OnDisable()
    {
        All.Remove(this);
        Difficulty.Changed -= ApplyDifficulty;
    }

    /// <summary>난이도에 맞춰 최대 체력을 정함 (이미 받은 피해는 같은 비율로 유지)</summary>
    void ApplyDifficulty()
    {
        if (_baseMaxHealth <= 0) _baseMaxHealth = maxHealth;
        int next = Mathf.Max(1, Mathf.RoundToInt(_baseMaxHealth * Difficulty.BossHealth));
        if (next == maxHealth) return;
        float ratio = (float)next / Mathf.Max(1, maxHealth);
        maxHealth = next;
        DamageTaken = Mathf.Min(maxHealth, Mathf.RoundToInt(DamageTaken * ratio));
        _dropsGiven = DropsEarned();
        _shownHealth = Health;
    }

    /// <summary>움직이는 몸의 바닥 위치, 크기(바닥부터 높이 · 반지름), 락온 지점을 알려 줌</summary>
    public void SetBody(Vector3 feet, float height, float radius, Vector3 lockPoint)
    {
        _scripted = true;
        _feet = feet;
        _headHeight = height;
        _feetOffset = 0f;
        _radius = radius;
        _lockPoint = lockPoint;
    }

    /// <summary>헤드샷인지. headTest가 없으면 젖혀지기 전의 원래 자세에서 높이로 판정</summary>
    public bool IsHeadHit(RaycastHit hit, Vector3 direction) => headTest != null
        ? headTest(hit, direction)
        : hit.point.y >= Feet.y + Height * (1f - headRatio);

    /// <summary>움직임 배율. 상태 이상(BossStatus)이 둔화 0.5, 경직 0으로 바꿈. 1이 보통</summary>
    [System.NonSerialized] public float SpeedScale = 1f;

    /// <summary>도트 피해(화상 · 출혈): 맞은 반응(번쩍임 · 흔들림) 없이 체력만 깎음. 이걸로 죽으면 죽음 연출을 시작</summary>
    public void TakeDot(int damage)
    {
        if (IsDead || damage <= 0) return;
        if (showDamage) DamagePopup.Boss(this, Mathf.Min(damage, Health), false, true);
        DamageTaken += damage;
        _trailWait = 0.5f;
        _barFlash = Mathf.Max(_barFlash, 0.2f);
        if (IsDead) Damaged?.Invoke(Vector3.zero);
    }


    /// <summary>몸샷: 움찔하고 기절 게이지는 차지만 체력 피해는 없음. 몸이 붉게 물드는 것은 피해가 들어갔을 때만</summary>
    public void Graze(int stunDamage, Vector3 hitDirection)
    {
        if (IsDead) return;
        Struck?.Invoke(Mathf.Max(1, Mathf.RoundToInt(stunDamage * Difficulty.BodyStunScale)));
        _blockedAt = Time.time;
        hitDirection.y = 0f;
        Damaged?.Invoke(hitDirection.normalized);
        if (!useBodyTilt) return;
        BeginPose();
        _fallDirection = hitDirection.sqrMagnitude > 0.001f ? hitDirection.normalized : -transform.forward;
        _reactionTime = 0f;
    }

    /// <summary>피해를 받음. part = 맞은 충돌체(모르면 null). damageGate에 막히면 false</summary>
    public bool TakeHit(int damage, Vector3 hitDirection, Collider part = null, bool head = false, float stunShare = -1f)
    {
        if (IsDead) return false;
        if (head) HeadShot?.Invoke();
        // 기절 게이지에는 헤드샷이 더 많이 쌓임 (체력 피해 배율과 따로)
        // 경직 게이지: 헤드샷은 더 많이, 몸샷은 난이도 배율(매우 어려움 0.8배)
        if (stunShare >= 0f) StruckShare?.Invoke(stunShare);
        else Struck?.Invoke(head && headStunScale != null
            ? Mathf.Max(1, Mathf.RoundToInt(damage * headStunScale()))
            : head ? damage : Mathf.Max(1, Mathf.RoundToInt(damage * Difficulty.BodyStunScale)));
        if (head && headDamageScale != null) damage = Mathf.Max(1, Mathf.RoundToInt(damage * headDamageScale()));
        if (damageGate != null)
        {
            float scale = damageGate(part);
            if (scale <= 0f)
            {
                _blockedAt = Time.time;
                return false;
            }
            damage = Mathf.Max(1, Mathf.RoundToInt(damage * scale));
        }
        if (showDamage) DamagePopup.Boss(this, Mathf.Min(damage, Health), head, false);
        DamageTaken += damage;
        Flash();
        _trailWait = 0.5f;
        // 세게 맞을수록 크게: 총 한 발은 절반, 헤드샷은 끝까지, 빔처럼 잘게 이어지는 피해는 약하게
        _barFlash = Mathf.Max(_barFlash, Mathf.Clamp01(damage / 20f));

        hitDirection.y = 0f;
        Damaged?.Invoke(hitDirection.normalized);
        if (!useBodyTilt) return true;

        BeginPose();
        _fallDirection = hitDirection.sqrMagnitude > 0.001f ? hitDirection.normalized : -transform.forward;
        _reactionTime = 0f;

        // 쓰러진 보스는 맞거나 락온되지 않음
        if (IsDead && _collider) _collider.enabled = false;
        return true;
    }

    /// <summary>체력을 되찾음 (회복 스킬). 쓰러진 보스는 되살리지 않음</summary>
    public void Heal(int amount)
    {
        if (IsDead || amount <= 0) return;
        DamageTaken = Mathf.Max(0, DamageTaken - amount);
    }

    /// <summary>쓰러진 보스를 health만큼의 체력으로 되살림 (회복 스킬). 이미 살아 있으면 아무 일도 없음</summary>
    public void Revive(int health)
    {
        if (!IsDead) return;
        SetDamage(maxHealth - Mathf.Clamp(health, 1, maxHealth));
    }

    /// <summary>저장 불러오기 / 새 게임에서 피해량과 자세 복원</summary>
    public void SetDamage(int damage)
    {
        EndFlash();
        EndPose();
        DamageTaken = damage;
        _dropsGiven = DropsEarned();
        _shownHealth = Health;
        _trailWait = _barFlash = 0f;
        _barFade = IsDead ? 0f : 1f;
        if (_collider) _collider.enabled = !IsDead;
        Restored?.Invoke();
        if (IsDead && useBodyTilt)
        {
            BeginPose();
            _fallDirection = -(_baseRotation * Vector3.forward);
            _reactionTime = FallTime;
            ApplyTilt(90f, 1f);
        }
    }

    int _dropsGiven;   // 이미 떨어뜨린 회복 아이템 수 (되찾으면 다시 깎일 때 또 떨어짐)

    /// <summary>지금까지 떨어뜨렸어야 할 회복 아이템 수. 체력바 한 칸이 깎일 때마다 하나</summary>
    int DropsEarned()
    {
        if (dropSegments <= 0 || maxHealth <= 0) return 0;
        int crossed = Mathf.Min(dropSegments - 1, DamageTaken * dropSegments / maxHealth);
        return crossed;
    }

    /// <summary>체력바 한 칸이 깎일 때마다 회복 아이템을 떨어뜨림</summary>
    void UpdateDrops()
    {
        if (dropSegments <= 0 || maxHealth <= 0) return;
        int crossed = DropsEarned();
        if (IsDead) { _dropsGiven = Mathf.Min(_dropsGiven, crossed); return; }
        if (crossed < _dropsGiven) _dropsGiven = crossed;   // 체력을 되찾음
        while (_dropsGiven < crossed)
        {
            _dropsGiven++;
            var mover = FindFirstObjectByType<SimplePlayerMover>();
            if (mover) HealPickup.DropNear(mover.transform, this);
        }
    }

    void Update()
    {
        UpdateDrops();
        if (_flashing && Time.time >= _flashUntil) EndFlash();
        _barFlash = Mathf.MoveTowards(_barFlash, 0f, Time.deltaTime / 0.45f);
        // 체력은 안 깎여도 기절 게이지는 찼다는 걸 보여 줌
        _stunFlash = !stunned && stunShare > _lastStun + 1e-4f && Time.time - _blockedAt < 0.2f ? 1f : Mathf.MoveTowards(_stunFlash, 0f, Time.deltaTime / 0.35f);
        _lastStun = stunShare;
        _beat = Mathf.Repeat(_beat + Time.deltaTime * HealthBar.BeatRate((float)Health / maxHealth, DangerShare), 1f);
        if (_trailWait > 0f) _trailWait -= Time.deltaTime;
        else _shownHealth = Mathf.MoveTowards(_shownHealth, Health, maxHealth * 0.5f * Time.deltaTime);

        if (IsDead && _shownHealth <= 0f) _barFade = Mathf.MoveTowards(_barFade, 0f, Time.deltaTime);

        if (!_posed) return;
        _reactionTime += Time.deltaTime;
        if (IsDead)
        {
            float k = Mathf.Clamp01(_reactionTime / FallTime);
            ApplyTilt(90f * k * k, k);
        }
        else if (_reactionTime >= tiltTime) EndPose();
        else
        {
            // 빠르게 젖혀졌다가 천천히 돌아옴
            float k = _reactionTime / tiltTime;
            float weight = k < 0.25f ? k / 0.25f : 1f - Mathf.SmoothStep(0f, 1f, (k - 0.25f) / 0.75f);
            ApplyTilt(tiltAngle * weight, 0f);
        }
    }

    // ───────────────────────── 자세 ─────────────────────────

    void BeginPose()
    {
        if (_posed) return;
        _basePosition = transform.position;
        _baseRotation = transform.rotation;
        _posed = true;
    }

    void EndPose()
    {
        if (!_posed) return;
        transform.SetPositionAndRotation(_basePosition, _baseRotation);
        _posed = false;
    }

    /// <summary>발밑을 축으로 공격이 날아간 방향으로 기울임. lift는 누웠을 때 바닥에 묻히지 않게 올리는 비율</summary>
    void ApplyTilt(float angle, float lift)
    {
        Vector3 axis = Vector3.Cross(Vector3.up, _fallDirection);
        Quaternion tilt = Quaternion.AngleAxis(angle, axis);
        Vector3 feet = _basePosition + Vector3.down * _feetOffset;
        transform.SetPositionAndRotation(
            feet + tilt * (_basePosition - feet) + Vector3.up * (_radius * lift),
            tilt * _baseRotation);
    }

    // ───────────────────────── 색 ─────────────────────────

    /// <summary>맞은 순간 몸을 한 색으로 물들일지. 총에 맞을 때만 끔 (PlayerGun.GunDamage)</summary>
    [System.NonSerialized] public bool tintOnHit = true;

    void Flash()
    {
        if (!tintOnHit) return;
        if (!_flashing)
        {
            // 캡슐뿐 아니라 자식(나중에 넣을 모델)까지 모두 빨갛게
            _materials.Clear();
            _baseColors.Clear();
            foreach (var r in GetComponentsInChildren<Renderer>())
                foreach (var m in r.materials)
                {
                    if (!m.HasProperty("_BaseColor") && !m.HasProperty("_Color")) continue;
                    _materials.Add(m);
                    _baseColors.Add(m.color);
                    m.color = Color.Lerp(m.color, hitColor, hitTint);
                }
            _flashing = true;
        }
        _flashUntil = Time.time + flashTime;
    }

    void EndFlash()
    {
        if (!_flashing) return;
        for (int i = 0; i < _materials.Count; i++)
            if (_materials[i]) _materials[i].color = _baseColors[i];
        _flashing = false;
    }

    // ───────────────────────── 체력바 ─────────────────────────

    /// <summary>화면 위쪽 가운데의 보스 체력바. 보스는 한 번에 하나라 자리를 나누지 않음</summary>
    void OnGUI()
    {
        if ((GameMenu.IsOpen && !BossEntrance.IsPlaying) || BeamCutscene.Playing || KillSilhouette.Playing) return;
        float alpha = _barFade * Mathf.Clamp01(barReveal * 3f);
        if (alpha <= 0f) return;

        float scale = Screen.height / 720f;
        float width = Mathf.Min(640f * scale, Screen.width * 0.7f);
        // 길이는 늘 실제 체력 그대로 (플레이어 막대와 달리 적게 보이게 하지 않음)
        float share = (float)Health / maxHealth;
        bool danger = share <= DangerShare && !IsDead;
        var look = new HealthBar.Look
        {
            share = share,
            shown = share * barReveal,
            trail = _shownHealth / maxHealth * barReveal,
            flash = _barFlash,
            shake = 5f,
            beat = danger ? HealthBar.Beat(_beat) : 0f,
            danger = danger,
            dead = IsDead,
            alpha = alpha,
        };
        if (wormBar && WormBar.Ready) DrawWorm(width, scale, look);
        else DrawPlate(width, scale, look);
    }

    // 지렁이 몸통이 그대로 막대. 그 위에 이름과 남은 체력, 아래에 기절 게이지
    void DrawWorm(float width, float scale, HealthBar.Look look)
    {
        var worm = new Rect((Screen.width - width) / 2f, 35f * scale, width, WormBar.HeightFor(width));
        WormBar.Draw(worm, scale, look);
        var nameStyle = UiTheme.Style(UiTheme.Face.Black, 18f * scale, TextAnchor.MiddleLeft);
        UiTheme.InkLabel(new Rect(worm.x + 4f * scale, 7f * scale, width, 26f * scale), bossName, nameStyle, UiTheme.Fade(UiTheme.Text, look.alpha), 1.5f * scale);
        DrawHealthNumber(worm.x + 4f * scale + UiTheme.Width(bossName, nameStyle) + 12f * scale, 21f * scale, scale, look);
        DrawStun(worm.yMax + 12f * scale, scale, look.alpha);
    }

    // 이름 오른쪽의 남은 체력 "350 / 500". 등장 연출에서 막대가 차오르는 동안은 숫자도 같이 0부터 올라감
    void DrawHealthNumber(float left, float centreY, float scale, HealthBar.Look look)
    {
        if (!showNumbers) return;
        int shown = Mathf.RoundToInt(Health * Mathf.Clamp01(barReveal));
        Color color = look.dead ? UiTheme.CardMute : look.danger ? Color.Lerp(UiTheme.Text, UiTheme.Danger, 0.6f + 0.4f * look.beat) : UiTheme.Text;
        UiTheme.BarNumber(left, centreY, shown, maxHealth, 22f, scale, UiTheme.Fade(color, look.alpha));
    }

    // 옆으로 긴 검은 스페이드 카드. 윗줄에 이름과 남은 체력, 아랫줄에 체력 막대. 카드 아래에 기절 게이지
    void DrawPlate(float width, float scale, HealthBar.Look look)
    {
        float alpha = look.alpha;
        var plate = new Rect((Screen.width - width) / 2f, 22f * scale, width, 56f * scale);
        UiTheme.Card(new Rect(plate.x + 4f * scale, plate.y + 5f * scale, plate.width, plate.height), UiTheme.Fade(UiTheme.Crimson, alpha), 10f * scale);
        UiTheme.Card(plate, UiTheme.Fade(UiTheme.Ink, alpha), 10f * scale);
        UiTheme.DrawSuit(PaperCanvas.Suit.Spade, new Vector2(plate.x + 26f * scale, plate.y + 20f * scale), 20f * scale, UiTheme.Fade(UiTheme.Text, alpha));
        UiTheme.DrawSuit(PaperCanvas.Suit.Spade, new Vector2(plate.xMax - 22f * scale, plate.y + 38f * scale), 14f * scale, UiTheme.Fade(UiTheme.CardSub, alpha), true);
        var nameStyle = UiTheme.Style(UiTheme.Face.Black, 18f * scale, TextAnchor.MiddleLeft);
        UiTheme.Label(new Rect(plate.x + 44f * scale, plate.y + 6f * scale, plate.width, 28f * scale), bossName, nameStyle, UiTheme.Fade(UiTheme.Text, alpha), 0f);
        DrawHealthNumber(plate.x + 44f * scale + UiTheme.Width(bossName, nameStyle) + 12f * scale, plate.y + 20f * scale, scale, look);
        // 플레이어 막대와 같은 그림(붉은 막대 + 눈금)
        HealthBar.DrawHealth(new Rect(plate.x + 18f * scale, plate.y + 36f * scale, plate.width - 60f * scale, 10f * scale), scale, look, true);
        DrawStun(plate.yMax + 20f * scale, scale, alpha);
    }

    // 체력바 바로 아래 가운데의 노란 기절 게이지: ★ 기절 [막대] 45%. 몸을 맞혀 게이지가 차면 번쩍임.
    // 기절하면 이름이 "기절!"로, 수치가 깨어나기까지 남은 시간(초)으로 바뀌고 별이 커져서 돎. 크기는 임시 값
    void DrawStun(float centreY, float scale, float alpha)
    {
        if (stunShare < 0f || IsDead) return;
        float pulse = stunned ? 0.5f + 0.5f * Mathf.Sin(Time.time * 12f) : _stunFlash;
        Color color = Color.Lerp(UiTheme.Gold, Color.white, pulse * 0.7f), text = Color.Lerp(UiTheme.GoldText, Color.white, pulse * 0.7f);
        float width = 260f * scale, height = 11f * scale;
        var rect = new Rect((Screen.width - width) / 2f, centreY - height / 2f, width, height);
        if (pulse > 0f) UiTheme.Card(UiTheme.Grow(rect, (3f + 3f * pulse) * scale), UiTheme.Fade(UiTheme.Gold, alpha * pulse), 7f * scale);
        UiTheme.Bar(rect, scale, new UiTheme.BarLook
        {
            fill = Mathf.Clamp01(stunShare),
            fillTop = color,
            fillBottom = color,
            slab = 3f,
            alpha = alpha,
        });

        // 왼쪽: 별과 이름
        var nameStyle = UiTheme.Style(UiTheme.Face.Black, 16f * scale, TextAnchor.MiddleRight);
        string label = stunned ? "기절!" : "기절";
        float labelWidth = UiTheme.Width(label, nameStyle), line = 26f * scale;
        var name = new Rect(rect.x - 12f * scale - labelWidth, centreY - line / 2f, labelWidth, line);
        UiTheme.InkLabel(name, label, nameStyle, UiTheme.Fade(text, alpha), 1.4f * scale);
        float size = (stunned ? 24f : 17f + 5f * _stunFlash) * scale, edge = size + 7f * scale;
        var star = new Vector2(name.x - 15f * scale, centreY);
        var old = GUI.matrix;
        if (stunned) GUIUtility.RotateAroundPivot(Time.time * 140f % 360f, star);
        UiTheme.Draw(new Rect(star.x - edge * 0.5f, star.y - edge * 0.5f, edge, edge), UiTheme.Star, UiTheme.Fade(UiTheme.Ink, alpha));
        UiTheme.Draw(new Rect(star.x - size * 0.5f, star.y - size * 0.5f, size, size), UiTheme.Star, UiTheme.Fade(color, alpha));
        GUI.matrix = old;

        // 오른쪽: 찬 정도(내림. 100%는 정말 가득 찼을 때만) 또는 남은 시간
        if (!showNumbers) return;
        var numberStyle = UiTheme.Style(UiTheme.Face.Display, 18f * scale);
        string number = stunned ? Mathf.Max(0f, stunLeft).ToString("0.0") : Mathf.FloorToInt(Mathf.Clamp01(stunShare) * 100f + 0.01f) + "%";
        var at = new Rect(rect.xMax + 12f * scale, centreY - line / 2f, 80f * scale, line);
        UiTheme.InkLabel(at, number, numberStyle, UiTheme.Fade(text, alpha), 1.4f * scale);
        if (!stunned) return;
        // 숫자 글꼴에는 한글이 없어 "초"만 한글 글꼴로
        at.x += UiTheme.Width(number, numberStyle) + 3f * scale;
        UiTheme.InkLabel(at, "초", UiTheme.Style(UiTheme.Face.Black, 14f * scale), UiTheme.Fade(text, alpha), 1.4f * scale);
    }

    void OnDrawGizmos()
    {
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(LockPoint, 0.3f);

        // 머리 판정이 시작되는 높이
        if (TryGetComponent(out Collider body))
        {
            Bounds b = body.bounds;
            float line = b.max.y - b.size.y * headRatio;
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireCube(new Vector3(b.center.x, (line + b.max.y) * 0.5f, b.center.z),
                new Vector3(b.size.x, b.max.y - line, b.size.z));
        }
    }
}
