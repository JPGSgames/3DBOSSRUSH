using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 플레이어를 중심에 두고 공전(orbit)하는 3D 카메라 + 보스 락온.
/// - 마우스 이동: 회전
/// - 마우스 휠: 줌 (락온 중에는 대상 전환: 위 = 오른쪽, 아래 = 왼쪽)
/// - Q: 화면 중앙에서 가장 가까운 보스에 락온 / 해제
/// [ExecuteAlways] 덕분에 플레이하지 않아도 에디터에서 시점이 미리 보입니다.
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(Camera))]
public class PlayerOrbitCamera : MonoBehaviour
{
    [Header("Target")]
    public Transform target;
    [Tooltip("플레이어 발 기준에서 바라볼 지점의 높이 (가슴/머리 정도)")]
    public Vector3 targetOffset = new Vector3(0f, 1.2f, 0f);

    [Header("Orbit")]
    [Range(-180f, 180f)] public float yaw = 0f;
    [Range(-89f, 89f)] public float pitch = 20f;
    public float minPitch = -30f;
    public float maxPitch = 75f;
    public float rotateSpeed = 0.15f;
    [Tooltip("켜면 마우스 오른쪽 버튼을 누른 동안만 회전")]
    public bool requireRightMouse = false;
    [Tooltip("플레이 중 커서를 숨기고 고정 (Esc로 해제, 클릭으로 다시 고정)")]
    public bool lockCursor = true;
    public bool invertY = false;

    [Header("Zoom")]
    public float distance = 6f;
    public float minDistance = 2f;
    public float maxDistance = 15f;
    public float zoomSpeed = 0.01f;

    [Header("Lock-On")]
    public float maxLockDistance = 40f;
    [Tooltip("락온 시 카메라가 플레이어 위로 올라가는 각도 (클수록 높은 곳에서 내려다봄)")]
    public float lockOrbitPitch = 20f;
    [Tooltip("락온 시 피벗을 추가로 올리는 높이 (m)")]
    public float lockPivotLift = 0.8f;
    [Tooltip("락온 시 바라보는 지점을 보스 기준으로 내리는 양. 값이 클수록 보스가 화면 위쪽에 보임")]
    public float lockAimDrop = 0.5f;
    [Tooltip("락온 시 카메라와 플레이어 사이 거리")]
    public float lockDistance = 6.5f;
    public float lockLookSmoothTime = 0.12f;
    [Tooltip("휠 전환 최소 간격(초) - 한 번 굴릴 때 여러 칸 넘어가는 것 방지")]
    public float switchCooldown = 0.15f;
    [Tooltip("그 방향에 더 이상 보스가 없을 때 반대쪽 끝 보스로 넘어갈지")]
    public bool wrapAround = false;
    public Color reticleColor = new Color(1f, 0.25f, 0.2f, 1f);

    [Header("Attack Camera")]
    [Tooltip("명중 시 카메라 연출의 세기. 0이면 끔")]
    public float attackMotion = 1f;

    [Header("Smoothing")]
    public float followSmoothTime = 0.05f;
    public float rotationLerp = 20f;
    public float lockRotationLerp = 8f;

    [Header("Collision")]
    public bool avoidObstacles = true;
    public float collisionRadius = 0.25f;
    public LayerMask obstacleMask = ~0;

    public BossTarget LockTarget { get; private set; }

    Vector3 _pivot;
    Vector3 _pivotVelocity;
    float _currentYaw, _currentPitch, _currentDistance;
    float _lastSwitchTime = -10f;
    bool _initialized;
    Camera _cam;
    float _lockBlend;      // 0 = 일반 오빗, 1 = 락온 시점
    float _currentLift;    // 락온 시 피벗을 올리는 양 (부드럽게 변화)
    Vector3 _lookPoint;    // 락온 시 바라보는 지점 (대상 전환 시 부드럽게 이동)
    Vector3 _lookVelocity;

    void OnEnable()
    {
        _cam = GetComponent<Camera>();
        _baseFov = _cam.fieldOfView;
        SnapToTarget();
    }

    void Start()
    {
        if (Application.isPlaying && lockCursor && !requireRightMouse)
            SetCursorLocked(true);
    }

    void OnDisable()
    {
        if (!Application.isPlaying) return;
        SetCursorLocked(false);
        _cam.fieldOfView = _baseFov;
    }

    static void SetCursorLocked(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }

    public void SnapToTarget()
    {
        if (target == null) return;
        _pivot = target.position + targetOffset;
        _currentYaw = yaw;
        _currentPitch = pitch;
        _currentDistance = distance;
        _initialized = true;
        _pivotVelocity = _lookVelocity = Vector3.zero;
        _currentLift = _lockBlend = 0f;
        _fovKick = _shake = 0f;
        if (Application.isPlaying && _cam) _cam.fieldOfView = _baseFov;
        ApplyTransform(_currentDistance);
    }

    void LateUpdate()
    {
        if (target == null) return;
        if (!_initialized) SnapToTarget();

        bool playing = Application.isPlaying;
        // 메뉴로 일시정지된 동안에는 카메라를 갱신하지 않음
        if (playing && (GameMenu.IsOpen || Time.deltaTime <= 0f)) return;
        if (playing)
        {
            ValidateLockTarget();
            HandleInput();
        }

        bool locked = LockTarget != null;
        Vector3 basePivot = target.position + targetOffset;

        if (locked)
            AimAtLockTarget(basePivot);

        pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
        distance = Mathf.Clamp(distance, minDistance, maxDistance);

        if (playing)
        {
            float speed = locked ? lockRotationLerp : rotationLerp;
            float t = 1f - Mathf.Exp(-speed * Time.deltaTime);
            float targetDist = locked ? lockDistance : distance;

            _currentLift = Mathf.Lerp(_currentLift, locked ? lockPivotLift : 0f, t);
            _lockBlend = Mathf.Lerp(_lockBlend, locked ? 1f : 0f, t);
            _pivot = Vector3.SmoothDamp(_pivot, basePivot + Vector3.up * _currentLift,
                ref _pivotVelocity, followSmoothTime);
            _currentYaw = Mathf.LerpAngle(_currentYaw, yaw, t);
            _currentPitch = Mathf.Lerp(_currentPitch, pitch, t);
            _currentDistance = Mathf.Lerp(_currentDistance, targetDist, t);

            if (locked)
            {
                Vector3 aim = LockTarget.LockPoint + Vector3.down * lockAimDrop;
                _lookPoint = _lockBlend < 0.01f
                    ? aim
                    : Vector3.SmoothDamp(_lookPoint, aim, ref _lookVelocity, lockLookSmoothTime);
            }
        }
        else
        {
            // 에디터 프리뷰: 인스펙터 값을 즉시 반영
            _pivot = basePivot;
            _currentYaw = yaw;
            _currentPitch = pitch;
            _currentDistance = distance;
            _currentLift = 0f;
            _lockBlend = 0f;
        }

        ApplyTransform(GetCollisionDistance(_currentDistance));
        if (playing) ApplyAttackMotion();
    }

    // ───────────────────────── Attack motion ─────────────────────────

    float _baseFov, _fovKick, _shake;

    /// <summary>명중 순간: 화면이 흔들리며 순간적으로 당겨짐</summary>
    public void HitImpact()
    {
        _fovKick = -5f * attackMotion;
        _shake = 0.18f * attackMotion;
    }

    // 매 프레임 위치를 새로 계산한 뒤 덧붙이므로 흔들림이 누적되지 않음
    void ApplyAttackMotion()
    {
        float decay = Mathf.Exp(-11f * Time.deltaTime);
        _fovKick *= decay;
        _shake *= decay;

        Vector2 jitter = Random.insideUnitCircle * _shake;
        transform.position += transform.rotation * new Vector3(jitter.x, jitter.y, 0f);
        _cam.fieldOfView = _baseFov + _fovKick;
    }

    // ───────────────────────── Input ─────────────────────────

    void HandleInput()
    {
        var mouse = Mouse.current;
        var kb = Keyboard.current;

        if (kb != null && kb.qKey.wasPressedThisFrame)
        {
            if (LockTarget != null) Unlock();
            else LockTarget = FindCenterMostTarget();
        }

        if (mouse == null) return;

        if (lockCursor && !requireRightMouse)
        {
            // ESC는 GameMenu가 처리. 창 전환 등으로 풀린 커서는 클릭하면 다시 고정
            if (mouse.leftButton.wasPressedThisFrame)
                SetCursorLocked(true);
        }

        float scroll = mouse.scroll.ReadValue().y;

        if (LockTarget != null)
        {
            // 락온 중: 휠 = 대상 전환
            if (Mathf.Abs(scroll) > 0.01f && Time.unscaledTime - _lastSwitchTime >= switchCooldown)
            {
                SwitchTarget(scroll > 0f ? 1 : -1);
                _lastSwitchTime = Time.unscaledTime;
            }
            return; // 락온 중에는 마우스 회전 무시
        }

        bool canRotate = requireRightMouse
            ? mouse.rightButton.isPressed
            : (!lockCursor || Cursor.lockState == CursorLockMode.Locked);

        if (canRotate)
        {
            Vector2 delta = mouse.delta.ReadValue();
            yaw = Mathf.Repeat(yaw + delta.x * rotateSpeed + 180f, 360f) - 180f;
            pitch += (invertY ? delta.y : -delta.y) * rotateSpeed;
        }

        if (Mathf.Abs(scroll) > 0.01f)
            distance -= scroll * zoomSpeed * distance;
    }

    // ───────────────────────── Lock-On ─────────────────────────

    bool IsValidTarget(BossTarget b) =>
        b != null && b.isActiveAndEnabled && !b.IsDead &&
        (b.LockPoint - target.position).sqrMagnitude <= maxLockDistance * maxLockDistance;

    void ValidateLockTarget()
    {
        if (LockTarget != null && !IsValidTarget(LockTarget))
            Unlock();
    }

    public void Unlock()
    {
        LockTarget = null;
    }

    /// <summary>화면 중앙에 가장 가까운 보스 (화면 밖이면 카메라 정면 각도 기준)</summary>
    BossTarget FindCenterMostTarget()
    {
        BossTarget best = null;
        float bestScore = float.MaxValue;
        var center = new Vector2(0.5f, 0.5f);

        foreach (var b in BossTarget.All)
        {
            if (!IsValidTarget(b)) continue;
            Vector3 vp = _cam.WorldToViewportPoint(b.LockPoint);
            float score;
            if (vp.z > 0f && vp.x >= 0f && vp.x <= 1f && vp.y >= 0f && vp.y <= 1f)
                score = Vector2.Distance(new Vector2(vp.x, vp.y), center);
            else // 화면 밖: 각도로 점수 (화면 안 대상보다 항상 뒤로)
                score = 10f + Vector3.Angle(transform.forward, b.LockPoint - transform.position);

            if (score < bestScore) { bestScore = score; best = b; }
        }
        return best;
    }

    /// <summary>
    /// dir = +1: 현재 락온 대상 기준 화면 오른쪽에서 가장 가까운 보스
    /// dir = -1: 화면 왼쪽에서 가장 가까운 보스
    /// 카메라 위치에서 본 수평 각도로 판단하므로 화면상의 좌우와 일치합니다.
    /// </summary>
    void SwitchTarget(int dir)
    {
        Vector3 origin = transform.position;
        Vector3 refDir = Flat(LockTarget.LockPoint - origin);

        BossTarget best = null;
        float bestAngle = float.MaxValue;     // 해당 방향에서 가장 작은 각도
        BossTarget wrap = null;
        float wrapAngle = float.MinValue;     // 순환용: 반대쪽 가장 먼 대상

        foreach (var b in BossTarget.All)
        {
            if (b == LockTarget || !IsValidTarget(b)) continue;
            // 오른쪽 = +, 왼쪽 = -  →  dir을 곱하면 원하는 쪽이 항상 +
            float a = Vector3.SignedAngle(refDir, Flat(b.LockPoint - origin), Vector3.up) * dir;
            if (a > 0.01f)
            {
                if (a < bestAngle) { bestAngle = a; best = b; }
            }
            else if (-a > wrapAngle) { wrapAngle = -a; wrap = b; }
        }

        if (best != null) LockTarget = best;
        else if (wrapAround && wrap != null) LockTarget = wrap;
        // 그 방향에 보스가 없으면 현재 대상 유지
    }

    /// <summary>
    /// 락온 시: 카메라를 플레이어 뒤쪽 위로 올리고(오빗 yaw/pitch),
    /// 실제 시선은 LateUpdate에서 보스를 향하게 함 → 보스가 플레이어 머리 위로 보임.
    /// </summary>
    void AimAtLockTarget(Vector3 pivot)
    {
        Vector3 flat = Flat(LockTarget.LockPoint - pivot);
        yaw = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
        pitch = lockOrbitPitch;
    }

    static Vector3 Flat(Vector3 v) { v.y = 0f; return v.sqrMagnitude > 0.0001f ? v.normalized : Vector3.forward; }

    // ───────────────────────── Camera placement ─────────────────────────

    float GetCollisionDistance(float desired)
    {
        if (!avoidObstacles) return desired;
        Vector3 dir = Rotation * Vector3.back;
        if (Physics.SphereCast(_pivot, collisionRadius, dir, out RaycastHit hit, desired,
                obstacleMask, QueryTriggerInteraction.Ignore)
            && !hit.transform.IsChildOf(target))
        {
            return Mathf.Max(hit.distance, 0.1f);
        }
        return desired;
    }

    Quaternion Rotation => Quaternion.Euler(_currentPitch, _currentYaw, 0f);

    void ApplyTransform(float dist)
    {
        Quaternion orbitRot = Rotation;
        Vector3 pos = _pivot + orbitRot * new Vector3(0f, 0f, -dist);
        Quaternion rot = orbitRot;

        // 락온 중: 높아진 카메라 위치에서 보스를 직접 바라봄
        // (카메라가 플레이어 머리보다 높으므로 시선이 머리 위를 지나 보스에 닿음)
        if (_lockBlend > 0.001f)
        {
            Vector3 look = _lookPoint - pos;
            if (look.sqrMagnitude > 0.0001f)
                rot = Quaternion.Slerp(orbitRot, Quaternion.LookRotation(look, Vector3.up), _lockBlend);
        }
        transform.SetPositionAndRotation(pos, rot);
    }

    /// <summary>카메라가 바라보는 수평 방향 (플레이어 이동 기준용)</summary>
    public Vector3 PlanarForward => Quaternion.Euler(0f, _currentYaw, 0f) * Vector3.forward;
    public Vector3 PlanarRight => Quaternion.Euler(0f, _currentYaw, 0f) * Vector3.right;

    // ───────────────────────── Debug / UI ─────────────────────────

    void OnGUI()
    {
        if (!Application.isPlaying || GameMenu.IsOpen || LockTarget == null || _cam == null) return;
        Vector3 sp = _cam.WorldToScreenPoint(LockTarget.LockPoint);
        if (sp.z <= 0f) return;

        float x = sp.x, y = Screen.height - sp.y;
        const float size = 18f, len = 8f, th = 3f;
        var old = GUI.color;
        GUI.color = reticleColor;
        // 네 모서리 꺾쇠 모양 조준점
        for (int sx = -1; sx <= 1; sx += 2)
        for (int sy = -1; sy <= 1; sy += 2)
        {
            float cx = x + sx * size, cy = y + sy * size;
            GUI.DrawTexture(new Rect(sx < 0 ? cx : cx - len, cy - th * 0.5f, len, th), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(cx - th * 0.5f, sy < 0 ? cy : cy - len, th, len), Texture2D.whiteTexture);
        }
        GUI.Label(new Rect(x - 60f, y + size + 4f, 120f, 20f), LockTarget.bossName,
            new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold });
        GUI.color = old;
    }

    void OnDrawGizmosSelected()
    {
        if (target == null) return;
        Vector3 pivot = target.position + targetOffset;
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(pivot, 0.15f);
        Gizmos.DrawLine(pivot, transform.position);
        Gizmos.color = new Color(1f, 1f, 0f, 0.25f);
        Gizmos.DrawWireSphere(pivot, minDistance);
        Gizmos.DrawWireSphere(pivot, maxDistance);
        if (LockTarget != null)
        {
            Gizmos.color = Color.red;
            Gizmos.DrawLine(pivot, LockTarget.LockPoint);
        }
    }
}
