using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

/// <summary>
/// 플레이어를 중심에 두고 공전(orbit)하는 3D 카메라.
/// - 마우스 이동: 회전
/// - 마우스 휠: 줌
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
    [Tooltip("가장 아래에서 올려다보는 각도 (음수). 0보다 내려가면 카메라가 바닥을 따라 플레이어 쪽으로 다가가며 하늘을 올려다봄")]
    [Range(-89f, 0f)] public float lowestPitch = -70f;
    [Tooltip("가장 위에서 내려다보는 각도")]
    [Range(0f, 89f)] public float highestPitch = 80f;
    public float rotateSpeed = 0.15f;
    [Tooltip("켜면 마우스 오른쪽 버튼을 누른 동안만 회전")]
    public bool requireRightMouse = false;
    [Tooltip("플레이 중 커서를 숨기고 고정 (Esc로 해제, 클릭으로 다시 고정)")]
    public bool lockCursor = true;
    public bool invertY = false;

    [Header("Zoom")]
    public float distance = 4.3f;
    public float minDistance = 2f;
    public float maxDistance = 15f;
    public float zoomSpeed = 0.01f;

    [Header("자유 시점 (야숨 느낌)")]
    [Tooltip("가장 낮은 각도에서 거리가 줄어드는 비율 (1 = 안 줄어듦)")]
    [Range(0.1f, 1f)] public float lowAngleDistance = 0.35f;
    [Tooltip("가장 높은 각도에서 거리가 늘어나는 비율")]
    [Range(1f, 1.6f)] public float highAngleDistance = 1.15f;
    [Tooltip("올려다볼 때 카메라가 바닥에서 띄우는 높이 (m)")]
    public float groundClearance = 0.3f;
    [Tooltip("카메라가 플레이어에게 다가갈 수 있는 가장 가까운 거리 (m)")]
    public float closestDistance = 0.9f;
    [Tooltip("카메라가 캐릭터 몸(충돌 캡슐) 겉면에서 떨어져 있는 최소 거리 (m). 더 다가가면 뒤로 밀려나 캐릭터가 잘리지 않음 (임시 값)")]
    public float bodyClearance = 0.6f;
    [Tooltip("올려다볼 때 캐릭터 가슴(키의 70%)이 놓이는 가장 낮은 화면 높이 (0 = 아래 끝). 더 올려다보면 고개를 그만큼만 듦 (임시 값)")]
    [Range(0f, 0.5f)] public float lowAnglePivotLine = 0.25f;
    [Tooltip("가장 낮은 각도에서 카메라가 캐릭터와 두는 수평 거리 (m). 올려다볼수록 이 거리까지 바닥을 따라 뒤로 물러남 (임시 값)")]
    public float lowAngleBackDistance = 2f;
    [Tooltip("점프 · 낙하 때 카메라 높이가 늦게 따라오는 정도 (초)")]
    public float verticalSmoothTime = 0.15f;
    [Tooltip("벽에 막혀 당겨졌다가 다시 물러나는 데 걸리는 시간 (초). 당겨질 때는 바로")]
    public float collisionReturnTime = 0.35f;
    [Tooltip("마우스를 안 만지고 옆으로 달리면 카메라가 천천히 뒤로 돌아감")]
    public bool autoFollow = true;
    [Tooltip("마우스를 놓은 뒤 자동으로 따라가기 시작할 때까지 (초)")]
    public float autoFollowDelay = 0.6f;
    [Tooltip("옆으로 전력 질주할 때 카메라가 도는 속도 (도/초)")]
    public float autoFollowSpeed = 40f;
    [Tooltip("달릴 때 위아래 각도가 천천히 돌아가는 기본 각도")]
    public float restPitch = 15f;
    [Tooltip("위아래 각도가 기본 각도로 돌아가는 속도 (도/초). 0이면 안 돌아감")]
    public float autoPitchSpeed = 8f;

    [Header("빔을 쏘는 동안 (임시 값)")]
    [Tooltip("카메라 거리 배율")]
    public float beamDistanceScale = 1.6f;
    [Tooltip("카메라가 더 올라가는 높이 (m)")]
    public float beamHeight = 0.7f;
    [Tooltip("카메라가 오른쪽으로 비켜서는 거리 (m). C가 화면 왼쪽에 서서 빔을 쏘는 동작과 보스가 함께 보임")]
    public float beamSide = 1.15f;
    [Tooltip("빠지고 돌아오는 데 걸리는 시간 (초)")]
    public float beamViewTime = 0.35f;
    /// <summary>빔을 쏘는 중 (BeamSkill이 켬): 카메라를 위 · 뒤로 뺌</summary>
    [System.NonSerialized] public bool beamView;
    float _beam; // 0 = 평소, 1 = 다 빠짐

    [Header("Attack Camera")]
    [Tooltip("빔 스킬의 순간 흔들림 · 당김 세기. 0이면 끔")]
    public float attackMotion = 1f;

    [Tooltip("발사 반동 · 명중 정지 · 피격 · 보스 연출")]
    public CameraEffects effects = new CameraEffects();

    [Header("Smoothing")]
    public float followSmoothTime = 0.05f;
    public float rotationLerp = 20f;

    // 마우스 오른쪽을 누르는 동안 살짝 당겨서 앞쪽을 더 잘 보게 함 (임시 값)
    [Header("Zoom (오른쪽 클릭)")]
    [Tooltip("누르는 동안 카메라 거리 배율")]
    [Range(0.4f, 1f)] public float zoomDistanceScale = 0.8f;
    [Tooltip("누르는 동안 시야각 배율 (작을수록 확대)")]
    [Range(0.4f, 1f)] public float zoomFovScale = 0.85f;
    [Tooltip("당겨지고 돌아오는 속도")]
    public float zoomSpeed2 = 10f;
    public bool IsZooming => _zoom > 0.5f;
    /// <summary>스킬 연출(BeamSkill) 중: 마우스 · 휠 입력과 자동으로 따라 돌기를 멈춤</summary>
    [System.NonSerialized] public bool inputLocked;
    /// <summary>카메라 거리에 곱함 (1 = 그대로). 카드를 던지는 순간 손이 보이게 조금 다가감 (EyeCardThrow)</summary>
    [System.NonSerialized] public float closeUp = 1f;
    /// <summary>오른쪽 클릭 줌 정도 (0 = 기본, 1 = 완전히 당겨짐)</summary>
    public float ZoomAmount => Mathf.SmoothStep(0f, 1f, _zoom);

    [Header("Collision")]
    public bool avoidObstacles = true;
    public float collisionRadius = 0.25f;
    public LayerMask obstacleMask = ~0;
    [Tooltip("벽에 닿아도 카메라를 당기지 않고 벽 밖에 그대로 둠. 앞을 막는 벽은 SeeThroughView가 비워 주변 배경이 보임 (끄면 예전처럼 벽 앞으로 당겨짐)")]
    public bool seeThroughWalls = true;
    [Tooltip("이보다 위를 향한 면(바닥)에는 여전히 막힘 (법선 y)")]
    [Range(0f, 1f)] public float groundNormalY = 0.6f;
    [Tooltip("보스 몸이 카메라에서 이 거리 안으로 들어오면 낀 것으로 보고 앞을 막은 그 몸을 잘라 냄 (SeeThroughView, BossCut) (임시 값)")]
    public float bossClearance = 0.5f;

    /// <summary>카메라가 보스 몸속에 들어갔거나 bossClearance 안으로 붙음 (SeeThroughView가 앞을 막은 몸을 잘라 내고, 그래도 가려진 캐릭터는 그 위에 보여 줌)</summary>
    public bool InsideBoss { get; private set; }
    /// <summary>카메라가 바라보며 도는 중심 (캐릭터 상체 근처)</summary>
    public Vector3 Pivot => _pivot;

    Vector3 _pivot;
    Vector3 _pivotVelocity;
    float _pivotYVelocity;
    float _collisionDistance, _collisionVelocity; // 벽에 막혀 줄어든 거리 (당길 때는 바로, 물러날 때는 천천히)
    float _lastLookInput = -10f;                  // 마지막으로 마우스로 시점을 돌린 시각
    float _currentYaw, _currentPitch, _currentDistance;
    bool _initialized;
    Camera _cam;
    float _zoom;           // 0 = 기본, 1 = 오른쪽 클릭 줌

    CharacterController _body;
    readonly RaycastHit[] _hits = new RaycastHit[16];
    readonly Collider[] _near = new Collider[32];

    void OnEnable()
    {
        _cam = GetComponent<Camera>();
        _baseFov = _cam.fieldOfView;
        if (Application.isPlaying)
        {
            effects.Activate(target);
            RenderPipelineManager.beginCameraRendering += AddEffects;
            RenderPipelineManager.endCameraRendering += RemoveEffects;
        }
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
        RenderPipelineManager.beginCameraRendering -= AddEffects;
        RenderPipelineManager.endCameraRendering -= RemoveEffects;
        effects.Clear();
        InsideBoss = false;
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
        _pivotVelocity = Vector3.zero;
        _pivotYVelocity = 0f;
        _collisionDistance = float.PositiveInfinity;
        _collisionVelocity = 0f;
        _body = target.GetComponent<CharacterController>();
        InsideBoss = false;
        _fovKick = _shake = 0f;
        if (Application.isPlaying) effects.Clear();
        if (Application.isPlaying && _cam) _cam.fieldOfView = _baseFov;
        // 첫 프레임부터 바닥 · 낮은 각도 처리를 거친 거리로 (순간이동 직후 카메라가 땅속에 놓이지 않게)
        _collisionDistance = GetCollisionDistance(FreeDistance(_currentDistance, _currentPitch));
        ApplyTransform(_collisionDistance);
    }

    void LateUpdate()
    {
        if (target == null) return;
        if (!_initialized) SnapToTarget();

        bool playing = Application.isPlaying;
        if (playing) effects.Tick();
        // 메뉴로 일시정지된 동안에는 카메라를 갱신하지 않음
        if (playing && (GameMenu.IsOpen || Time.deltaTime <= 0f)) return;
        if (playing)
        {
            if (!inputLocked) HandleInput(); // 스킬 연출 중에는 마우스로 돌리지 않음
            var m = Mouse.current;
            bool zoomHeld = m != null && m.rightButton.isPressed && Cursor.lockState == CursorLockMode.Locked;
            _zoom = Mathf.MoveTowards(_zoom, zoomHeld ? 1f : 0f, zoomSpeed2 * Time.deltaTime);
        }

        _beam = playing ? Mathf.MoveTowards(_beam, beamView ? 1f : 0f, Time.deltaTime / Mathf.Max(0.01f, beamViewTime)) : 0f;
        float beamK = Mathf.SmoothStep(0f, 1f, _beam);
        Vector3 basePivot = target.position + targetOffset + Vector3.up * (beamHeight * beamK) + BeamSide(beamK);

        if (playing && !inputLocked) AutoFollow(Time.deltaTime);
        pitch = Mathf.Clamp(pitch, lowestPitch, highestPitch);
        distance = Mathf.Clamp(distance, minDistance, maxDistance);

        if (playing)
        {
            float t = 1f - Mathf.Exp(-rotationLerp * Time.deltaTime);
            // 좌우는 바로 따라가고, 높이는 조금 늦게 (점프할 때 화면이 덜 출렁임)
            Vector3 flat = Vector3.SmoothDamp(new Vector3(_pivot.x, 0f, _pivot.z), new Vector3(basePivot.x, 0f, basePivot.z),
                ref _pivotVelocity, followSmoothTime);
            float height = Mathf.SmoothDamp(_pivot.y, basePivot.y, ref _pivotYVelocity, verticalSmoothTime);
            _pivot = new Vector3(flat.x, height, flat.z);
            _currentYaw = Mathf.LerpAngle(_currentYaw, yaw, t);
            _currentPitch = Mathf.Lerp(_currentPitch, pitch, t);
            _currentDistance = Mathf.Lerp(_currentDistance, distance, t);
        }
        else
        {
            // 에디터 프리뷰: 인스펙터 값을 즉시 반영
            _pivot = basePivot;
            _currentYaw = yaw;
            _currentPitch = pitch;
            _currentDistance = distance;
        }

        float zoomK = Mathf.SmoothStep(0f, 1f, _zoom);
        float baseDistance = _currentDistance * Mathf.Lerp(1f, zoomDistanceScale, zoomK) * Mathf.Lerp(1f, beamDistanceScale, beamK) * closeUp;
        if (playing)
        {
            // 각도에 따라 거리를 바꾸고(올려다보면 바닥을 따라 다가옴), 벽은 빠르게 당기고 천천히 물러남
            float wanted = GetCollisionDistance(FreeDistance(baseDistance, _currentPitch));
            if (wanted <= _collisionDistance) { _collisionDistance = wanted; _collisionVelocity = 0f; }
            else _collisionDistance = Mathf.SmoothDamp(_collisionDistance, wanted, ref _collisionVelocity, collisionReturnTime);
            ApplyTransform(_collisionDistance);
            ApplyAttackMotion();
            UpdateInsideBoss();
        }
        else ApplyTransform(GetCollisionDistance(FreeDistance(baseDistance, _currentPitch)));
    }

    /// <summary>빔을 쏘는 동안 카메라의 중심을 오른쪽으로 옮김. 벽이 있으면 그 앞까지만 (보스는 벽으로 치지 않음)</summary>
    Vector3 BeamSide(float amount)
    {
        if (amount <= 0f || beamSide == 0f) return Vector3.zero;
        Vector3 right = Quaternion.Euler(0f, _currentYaw, 0f) * Vector3.right * Mathf.Sign(beamSide);
        float room = Mathf.Abs(beamSide) * amount;
        int count = Physics.SphereCastNonAlloc(target.position + targetOffset, collisionRadius, right, _hits, room, obstacleMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            var h = _hits[i];
            if (h.transform.IsChildOf(target) || h.collider.GetComponentInParent<BossTarget>()) continue;
            room = Mathf.Min(room, h.distance);
        }
        return right * room;
    }

    // ───────────────────────── Free camera (야숨 느낌) ─────────────────────────

    /// <summary>
    /// 각도에 따른 거리: 내려다볼수록 조금 멀리, 올려다볼수록 가까이.
    /// 카메라가 바닥 아래로 내려갈 각도면 바닥 위에 머문 채 플레이어 쪽으로 미끄러져 다가감
    /// </summary>
    float FreeDistance(float baseDistance, float atPitch)
    {
        float d = baseDistance;
        if (atPitch >= 0f)
            return d * Mathf.Lerp(1f, highAngleDistance, highestPitch > 0f ? atPitch / highestPitch : 0f);

        float low = Mathf.SmoothStep(0f, 1f, -atPitch / Mathf.Max(1f, -lowestPitch));
        d *= Mathf.Lerp(1f, lowAngleDistance, low);

        float sin = Mathf.Sin(-atPitch * Mathf.Deg2Rad);
        float room = _pivot.y - GroundBelowPivot() - groundClearance;
        if (sin > 0.01f) d = Mathf.Min(d, room / sin);
        return Mathf.Max(d, closestDistance);
    }

    /// <summary>플레이어 아래 바닥 높이 (플레이어 자신의 충돌체는 무시)</summary>
    float GroundBelowPivot()
    {
        float fallback = FeetY;
        int count = Physics.RaycastNonAlloc(_pivot, Vector3.down, _hits, 30f, obstacleMask, QueryTriggerInteraction.Ignore);
        float best = float.NegativeInfinity;
        for (int i = 0; i < count; i++)
        {
            var hit = _hits[i];
            if (hit.transform.IsChildOf(target) || hit.collider.GetComponentInParent<BossTarget>() || hit.collider.GetComponentInParent<BossRock>()) continue;
            if (hit.point.y > best && hit.point.y <= _pivot.y) best = hit.point.y;
        }
        return best > float.NegativeInfinity ? best : fallback;
    }

    /// <summary>
    /// 마우스를 잠시 놓고 달리면: 옆으로 달리는 만큼 카메라가 천천히 뒤로 돌고, 위아래 각도도 기본으로 돌아감
    /// (계속 옆으로 달리면 큰 원을 그리며 돎)
    /// </summary>
    void AutoFollow(float dt)
    {
        if (!autoFollow || !GameSettings.AutoCamera || _body == null || dt <= 0f) return;
        if (Time.unscaledTime - _lastLookInput < autoFollowDelay) return;

        Vector3 v = _body.velocity;
        v.y = 0f;
        float speed = v.magnitude;
        if (speed < 0.5f) return;

        float run = Mathf.Clamp01(speed / 6f);
        Vector3 right = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
        float side = Vector3.Dot(v / speed, right);
        yaw = Mathf.Repeat(yaw + side * autoFollowSpeed * run * dt + 180f, 360f) - 180f;
        if (autoPitchSpeed > 0f) pitch = Mathf.MoveTowards(pitch, restPitch, autoPitchSpeed * run * dt);
    }

    // ───────────────────────── Attack motion ─────────────────────────

    float _baseFov, _fovKick, _shake;

    [Header("속도감 (임시 값)")]
    [Tooltip("평소 걸음(moveSpeed)보다 1 m/s 빠를 때마다 넓어지는 시야각 (도). 달리기(Shift)의 속도감")]
    public float speedFovPerMs = 1.6f;
    public float maxSpeedFov = 9f;
    float _speedFov;
    SimplePlayerMover _mover;

    // 빠르게 움직일수록 시야가 넓어짐
    void SpeedFeel(float dt)
    {
        if (!_mover && target) _mover = target.GetComponent<SimplePlayerMover>();
        float fov = 0f;
        if (_mover && _body)
        {
            Vector3 v = _body.velocity;
            v.y = 0f;
            fov = Mathf.Clamp((v.magnitude - _mover.moveSpeed) * speedFovPerMs, 0f, maxSpeedFov);
        }
        _speedFov = Mathf.Lerp(_speedFov, fov, 1f - Mathf.Exp(-(fov > _speedFov ? 8f : 3f) * dt));
    }

    Vector3 _cleanPosition;
    Quaternion _cleanRotation;
    float _cleanFov;
    bool _effectsAdded;

    // 그리는 동안에만 효과를 더함: 조준(PlayerGun)과 다른 카메라 계산은 흔들리지 않은 값을 씀
    void AddEffects(ScriptableRenderContext context, Camera camera)
    {
        if (camera != _cam || GameMenu.IsOpen) return;
        _cleanPosition = transform.position;
        _cleanRotation = transform.rotation;
        _cleanFov = _cam.fieldOfView;
        Vector3 position = _cleanPosition;
        Quaternion rotation = _cleanRotation;
        float fov = _cleanFov;
        effects.Apply(ref position, ref rotation, ref fov, ZoomAmount);
        transform.SetPositionAndRotation(position, rotation);
        _cam.fieldOfView = fov;
        _effectsAdded = true;
    }

    void RemoveEffects(ScriptableRenderContext context, Camera camera)
    {
        if (camera != _cam || !_effectsAdded) return;
        _effectsAdded = false;
        transform.SetPositionAndRotation(_cleanPosition, _cleanRotation);
        _cam.fieldOfView = _cleanFov;
    }

    /// <summary>빔 스킬의 발사 · 폭발 순간: 화면이 흔들리며 순간적으로 당겨짐</summary>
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

        SpeedFeel(Time.deltaTime);
        Vector2 jitter = Random.insideUnitCircle * (_shake * GameSettings.ScreenShake);
        transform.position += transform.rotation * new Vector3(jitter.x, jitter.y, 0f);
        _cam.fieldOfView = _baseFov * Mathf.Lerp(1f, zoomFovScale, Mathf.SmoothStep(0f, 1f, _zoom))
            + (GameSettings.FovMotion ? _fovKick + _speedFov : 0f);
    }

    // ───────────────────────── Input ─────────────────────────

    void HandleInput()
    {
        var mouse = Mouse.current;
        if (mouse == null) return;

        if (lockCursor && !requireRightMouse)
        {
            // ESC는 GameMenu가 처리. 창 전환 등으로 풀린 커서는 클릭하면 다시 고정
            if (mouse.leftButton.wasPressedThisFrame)
                SetCursorLocked(true);
        }

        float scroll = mouse.scroll.ReadValue().y;

        bool canRotate = requireRightMouse
            ? mouse.rightButton.isPressed
            : (!lockCursor || Cursor.lockState == CursorLockMode.Locked);

        if (canRotate)
        {
            Vector2 delta = mouse.delta.ReadValue();
            if (delta.sqrMagnitude > 1f) _lastLookInput = Time.unscaledTime;
            yaw =Mathf.Repeat(yaw + delta.x * rotateSpeed + 180f, 360f) - 180f;
            pitch += (invertY ? delta.y : -delta.y) * rotateSpeed;
        }

        if (Mathf.Abs(scroll) > 0.01f)
            distance -= scroll * zoomSpeed * distance;
    }

    // ───────────────────────── Geometry ─────────────────────────

    float FeetY => _body
        ? target.position.y + _body.center.y - 0.5f * _body.height - _body.skinWidth
        : target.position.y - 1f;

    /// <summary>
    /// 카메라 최종 위치가 보스 몸속이거나 바로 앞까지 붙었는지 (지렁이처럼 마디마다 충돌체가 있어도).
    /// 다른 스크립트가 카메라를 옮겼으면(SniperSkill) 그 자리에서 다시 부름. 붙을 때보다 조금 더 떨어져야 풀려서 깜빡이지 않음. 보스를 숨기지 않고, 가려진 것은 SeeThroughView가 보여 줌
    /// </summary>
    public void UpdateInsideBoss()
    {
        Vector3 eye = transform.position;
        float keep = bossClearance + 0.4f, limit = InsideBoss ? keep : bossClearance;
        bool inside = false;
        int count = Physics.OverlapSphereNonAlloc(eye, keep + WormBoss.HeadBulge, _near, obstacleMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count && !inside; i++)
        {
            var c = _near[i];
            if (!c.GetComponentInParent<BossTarget>()) continue;
            bool convex = !(c is MeshCollider mc) || mc.convex; // ClosestPoint는 볼록한 충돌체만
            float gap = Vector3.Distance(eye, convex ? c.ClosestPoint(eye) : c.bounds.ClosestPoint(eye)); // 몸속이면 0
            inside = gap - WormBoss.Bulge(c) < limit;
        }
        InsideBoss = inside;
    }

    static Vector3 Flat(Vector3 v) { v.y = 0f; return v.sqrMagnitude > 0.0001f ? v.normalized : Vector3.forward; }

    // ───────────────────────── Camera placement ─────────────────────────

    /// <summary>이 원(수평) 밖으로 카메라가 나가지 않음. 0이면 끔. 지렁이 똬리 동안 몸속에 파묻히지 않게 씀</summary>
    [System.NonSerialized] public Vector3 ringCenter;
    [System.NonSerialized] public float ringRadius;

    float InsideRing(float desired)
    {
        if (ringRadius <= 0f) return desired;
        Vector3 dir = Rotation * Vector3.back;
        Vector2 d = new Vector2(dir.x, dir.z), p = new Vector2(_pivot.x - ringCenter.x, _pivot.z - ringCenter.z);
        float a = d.sqrMagnitude, b = Vector2.Dot(p, d), c = p.sqrMagnitude - ringRadius * ringRadius;
        if (a < 1e-4f || c >= 0f) return desired;   // 이미 원 밖이면 건드리지 않음
        return Mathf.Min(desired, Mathf.Max((-b + Mathf.Sqrt(b * b - a * c)) / a, 0.5f));
    }

    float GetCollisionDistance(float desired)
    {
        desired = InsideRing(desired);
        if (!avoidObstacles) return desired;
        Vector3 dir = Rotation * Vector3.back;
        // 빔으로 카메라를 뒤로 뺀 동안은 벽 밖으로 나가지 않게 벽 앞에서 멈춤 (보스는 벽으로 치지 않음)
        if (_beam > 0f)
        {
            int walls = Physics.SphereCastNonAlloc(_pivot, collisionRadius, dir, _hits, desired, obstacleMask, QueryTriggerInteraction.Ignore);
            float stop = desired;
            for (int i = 0; i < walls; i++)
            {
                var h = _hits[i];
                if (h.distance <= 0f || h.transform.IsChildOf(target) || h.collider.GetComponentInParent<BossTarget>()) continue;
                stop = Mathf.Min(stop, Mathf.Max(h.distance, 0.1f));
            }
            return stop;
        }
        if (!seeThroughWalls)
        {
            if (Physics.SphereCast(_pivot, collisionRadius, dir, out RaycastHit hit, desired,
                    obstacleMask, QueryTriggerInteraction.Ignore)
                && !hit.transform.IsChildOf(target))
            {
                return Mathf.Max(hit.distance, 0.1f);
            }
            return desired;
        }

        // 벽은 뚫고 나가 그대로 두고(가려진 캐릭터는 SeeThroughView가 보이게 함), 바닥에만 막혀 땅속으로 들어가지 않게 함
        int count = Physics.SphereCastNonAlloc(_pivot, collisionRadius, dir, _hits, desired, obstacleMask, QueryTriggerInteraction.Ignore);
        float nearest = desired;
        for (int i = 0; i < count; i++)
        {
            var h = _hits[i];
            if (h.distance <= 0f || h.normal.y < groundNormalY || h.transform.IsChildOf(target)
                || h.collider.GetComponentInParent<BossTarget>() || h.collider.GetComponentInParent<BossRock>()) continue; // 보스의 등과 튀는 돌은 바닥이 아님
            nearest = Mathf.Min(nearest, Mathf.Max(h.distance, 0.1f));
        }
        return nearest;
    }

    Quaternion Rotation => Quaternion.Euler(_currentPitch, _currentYaw, 0f);

    /// <summary>
    /// 자유 시점에서 카메라가 캐릭터 몸(충돌 캡슐)에 붙지 않게 하고, 올려다볼수록 바닥 가까이 내려가며 뒤로 물러나게 함.
    /// 시선은 기본적으로 회전 중심을 보되, 더 올려다볼 때는 캐릭터 가슴이 화면 아래 lowAnglePivotLine 위에 남는 만큼만 고개를 듦
    /// </summary>
    void KeepOutOfBody(ref Vector3 pos, ref Quaternion rot)
    {
        if (target == null) return;
        float scale = Mathf.Max(target.lossyScale.x, target.lossyScale.z);
        float radius = _body ? _body.radius * scale : 0.35f;
        float height = _body ? _body.height * target.lossyScale.y : 1.8f;
        float feet = FeetY;
        float low = _currentPitch < 0f ? Mathf.SmoothStep(0f, 1f, -_currentPitch / Mathf.Max(1f, -lowestPitch)) : 0f;
        Vector3 before = pos;

        // 올려다볼수록 바닥(+groundClearance) 쪽으로 내려감
        if (low > 0f)
        {
            float floor = GroundBelowPivot() + groundClearance;
            pos.y = Mathf.Max(floor, Mathf.Lerp(pos.y, floor, low));
        }

        // 몸 겉면에서 bodyClearance, 그리고 낮은 각도에서는 lowAngleBackDistance까지 수평으로 물러남 (높이는 유지)
        float bottom = feet + radius, top = Mathf.Max(bottom, feet + height - radius);
        float dy = pos.y - Mathf.Clamp(pos.y, bottom, top);
        float need = radius + bodyClearance;
        float flat = Mathf.Abs(dy) < need ? Mathf.Sqrt(need * need - dy * dy) : 0f;
        flat = Mathf.Max(flat, lowAngleBackDistance * low);
        Vector3 side = new Vector3(pos.x - _pivot.x, 0f, pos.z - _pivot.z);
        Vector3 back = Flat(_currentYaw) * -1f;
        if (side.sqrMagnitude > 0.0001f && Vector3.Dot(side, back) > 0f) back = side.normalized;
        if (side.magnitude < flat) pos = new Vector3(_pivot.x, pos.y, _pivot.z) + back * flat;

        if ((pos - before).sqrMagnitude < 0.000001f) return; // 원래 궤도 그대로: 회전 중심을 정면으로 봄

        Vector3 aim = -back;
        float pivotUp = LockOnFraming.Elevation(pos, aim, _pivot);
        Vector3 chest = new Vector3(_pivot.x, feet + 0.7f * height, _pivot.z);
        float chestUp = LockOnFraming.Elevation(pos, aim, chest);
        float fov = _cam ? _cam.fieldOfView : 60f;
        float maxUp = LockOnFraming.KeepAbove(float.MaxValue, chestUp, fov, lowAnglePivotLine);
        // 회전 중심을 보되 사용자가 더 올려다본 만큼은 따라감 (가슴이 화면 아래로 빠지지 않는 데까지)
        float up = Mathf.Min(Mathf.Max(pivotUp, -_currentPitch), Mathf.Max(maxUp, pivotUp));
        rot = Quaternion.Euler(-up, Mathf.Atan2(aim.x, aim.z) * Mathf.Rad2Deg, 0f);
    }

    static Vector3 Flat(float yawDegrees) => Quaternion.Euler(0f, yawDegrees, 0f) * Vector3.forward;

    void ApplyTransform(float dist)
    {
        Quaternion orbitRot = Rotation;
        Vector3 pos = _pivot + orbitRot * new Vector3(0f, 0f, -dist);
        Quaternion rot = orbitRot;
        if (Application.isPlaying) KeepOutOfBody(ref pos, ref rot);
        transform.SetPositionAndRotation(pos, rot);
    }

    /// <summary>플레이어 이동 기준이 되는 수평 방향 (카메라가 보는 쪽)</summary>
    public Vector3 PlanarForward => Quaternion.Euler(0f, _currentYaw, 0f) * Vector3.forward;
    public Vector3 PlanarRight => Vector3.Cross(Vector3.up, PlanarForward);

    // ───────────────────────── Debug ─────────────────────────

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
    }
}
