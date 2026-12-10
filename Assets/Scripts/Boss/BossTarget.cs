using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 보스: 락온 대상, 체력, 피격 반응(빨간색 + 뒤로 젖혀짐), 머리 위 체력바.
/// 활성화된 보스는 자동으로 목록에 등록됩니다.
/// </summary>
public class BossTarget : MonoBehaviour
{
    public static readonly List<BossTarget> All = new List<BossTarget>();

    public string bossName = "Boss";
    [Tooltip("락온 시 바라볼 지점 (오브젝트 위치 기준 월드 오프셋)")]
    public Vector3 lockOffset = new Vector3(0f, 1f, 0f);

    [Header("Health")]
    public int maxHealth = 100;

    [Header("Head (임시 값: 보스 모델이 생기면 머리 위치에 맞춰 바꿔야 함)")]
    [Tooltip("키의 위쪽에서 이 비율만큼이 머리 (0.25 = 위 25%)")]
    [Range(0.05f, 0.5f)] public float headRatio = 0.25f;

    [Header("Hit Reaction")]
    public Color hitColor = new Color(1f, 0.08f, 0.05f, 1f);
    public float flashTime = 0.15f;
    [Tooltip("맞았을 때 뒤로 젖혀지는 최대 각도")]
    public float tiltAngle = 14f;
    public float tiltTime = 0.35f;

    public Vector3 LockPoint => transform.position + lockOffset;
    // 카메라가 락온 구도를 잡을 때 쓰는 크기. 맞아서 젖혀져도 흔들리지 않게 원래 자세 기준
    public Vector3 Feet => (_posed ? _basePosition : transform.position) + Vector3.down * _feetOffset;
    public float Height => _headHeight + _feetOffset;
    public float Radius => _radius;
    public int DamageTaken { get; private set; }
    public int Health => Mathf.Max(0, maxHealth - DamageTaken);
    public bool IsDead => DamageTaken >= maxHealth;

    const float FallTime = 0.6f;

    Collider _collider;
    float _headHeight, _feetOffset, _radius;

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

    void OnEnable() { if (!All.Contains(this)) All.Add(this); }
    void OnDisable() => All.Remove(this);

    /// <summary>맞은 점이 머리 높이인지. 젖혀지기 전의 원래 자세 기준</summary>
    public bool IsHeadHit(Vector3 point) => point.y >= Feet.y + Height * (1f - headRatio);

    public void TakeHit(int damage, Vector3 hitDirection)
    {
        if (IsDead) return;
        DamageTaken += damage;
        Flash();

        BeginPose();
        hitDirection.y = 0f;
        _fallDirection = hitDirection.sqrMagnitude > 0.001f ? hitDirection.normalized : -transform.forward;
        _reactionTime = 0f;

        // 쓰러진 보스는 맞거나 락온되지 않음
        if (IsDead && _collider) _collider.enabled = false;
    }

    /// <summary>저장 불러오기 / 새 게임에서 피해량과 자세 복원</summary>
    public void SetDamage(int damage)
    {
        EndFlash();
        EndPose();
        DamageTaken = damage;
        _shownHealth = Health;
        if (_collider) _collider.enabled = !IsDead;
        if (IsDead)
        {
            BeginPose();
            _fallDirection = -(_baseRotation * Vector3.forward);
            _reactionTime = FallTime;
            ApplyTilt(90f, 1f);
        }
    }

    void Update()
    {
        if (_flashing && Time.time >= _flashUntil) EndFlash();
        _shownHealth = Mathf.MoveTowards(_shownHealth, Health, maxHealth * 0.5f * Time.deltaTime);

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

    void Flash()
    {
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
                    m.color = hitColor;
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

    void OnGUI()
    {
        var cam = Camera.main;
        if (cam == null || GameMenu.IsOpen || IsDead) return;

        Vector3 basePos = _posed ? _basePosition : transform.position;
        Vector3 sp = cam.WorldToScreenPoint(basePos + Vector3.up * (_headHeight + 0.4f));
        if (sp.z <= 0f) return;

        float scale = Screen.height / 720f;
        float width = 120f * scale, height = 10f * scale, border = 2f * scale;
        var bar = new Rect(sp.x - width / 2f, Screen.height - sp.y - height, width, height);

        var old = GUI.color;
        Draw(new Rect(bar.x - border, bar.y - border, bar.width + border * 2, bar.height + border * 2),
            new Color(0.05f, 0.05f, 0.07f, 0.9f));
        Draw(new Rect(bar.x, bar.y, bar.width * (_shownHealth / maxHealth), bar.height), new Color(1f, 0.85f, 0.4f));
        Draw(new Rect(bar.x, bar.y, bar.width * ((float)Health / maxHealth), bar.height), new Color(0.88f, 0.2f, 0.2f));
        GUI.color = old;
    }

    static void Draw(Rect rect, Color color)
    {
        GUI.color = color;
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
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
