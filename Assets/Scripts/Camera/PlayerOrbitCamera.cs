using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

/// <summary>
/// 플레이어를 중심에 두고 공전(orbit)하는 3D 카메라 + 보스 락온.
/// - 마우스 이동: 회전
/// - 마우스 휠: 줌 (락온 중에는 대상 전환: 위 = 오른쪽, 아래 = 왼쪽)
/// - Tab: 화면 중앙에서 가장 가까운 보스에 락온 / 해제
/// 락온 중에는 플레이어를 화면 아래쪽에, 보스를 전신이 보이게 두고, 보스 크기와 거리에 따라
/// 카메라 거리 · 높이를 스스로 맞춥니다. (구도 계산: LockOnFraming)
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

    [Header("Lock-On")]
    public float maxLockDistance = 40f;
    [Tooltip("락온을 풀었을 때 이어지는 자유시점의 상하 각도")]
    public float lockOrbitPitch = 20f;
    [Tooltip("휠 전환 최소 간격(초) - 한 번 굴릴 때 여러 칸 넘어가는 것 방지")]
    public float switchCooldown = 0.15f;
    [Tooltip("그 방향에 더 이상 보스가 없을 때 반대쪽 끝 보스로 넘어갈지")]
    public bool wrapAround = false;
    public Color reticleColor = new Color(1f, 0.25f, 0.2f, 1f);

    // 아래 값은 모두 임시 값
    [Header("Lock-On 구도 (임시 값)")]
    [Tooltip("카메라가 플레이어 뒤로 물러나는 기본 거리 (m)")]
    public float lockBackDistance = 3.7f;
    [Tooltip("보스 키 1 m마다 더 물러나는 거리 (m)")]
    public float lockBackPerBossHeight = 0.45f;
    [Tooltip("보스가 화면에 안 들어와 물러날 때의 최대 거리 (m)")]
    public float lockMaxBackDistance = 9f;
    [Tooltip("바닥에서 카메라까지의 기본 높이 (m)")]
    public float lockHeight = 2.5f;
    [Tooltip("보스 키 1 m마다 더 올라가는 높이 (m)")]
    public float lockHeightPerBossHeight = 0.1f;
    [Tooltip("플레이어 발이 놓이는 화면 높이 (0 = 아래 끝, 1 = 위 끝)")]
    [Range(0f, 0.4f)] public float lockPlayerFeetLine = 0.12f;
    [Tooltip("보스 머리 위(체력바)가 넘지 않는 화면 높이")]
    [Range(0.6f, 1f)] public float lockBossTopLine = 0.92f;
    [Tooltip("벽에 밀려 물러날 수 없을 때 넓히는 시야각의 최대치 (도)")]
    public float lockMaxExtraFov = 15f;
    [Tooltip("보스를 따라 카메라가 도는 부드러움 (초). 클수록 느긋함")]
    public float lockTurnSmoothTime = 0.25f;
    [Tooltip("보스 옆을 돌 때 카메라가 도는 최대 속도 (도/초)")]
    public float lockMaxTurnSpeed = 120f;
    [Tooltip("락온을 걸거나 대상을 바꿀 때의 최대 회전 속도 (도/초)")]
    public float lockSwitchTurnSpeed = 540f;
    [Tooltip("점프할 때 카메라가 높이를 따라가는 부드러움 (초)")]
    public float lockJumpSmoothTime = 0.3f;

    [Header("Attack Camera")]
    [Tooltip("빔 스킬의 순간 흔들림 · 당김 세기. 0이면 끔")]
    public float attackMotion = 1f;

    [Tooltip("발사 반동 · 명중 정지 · 피격 · 보스 연출")]
    public CameraEffects effects = new CameraEffects();

    [Header("Smoothing")]
    public float followSmoothTime = 0.05f;
    public float rotationLerp = 20f;
    public float lockRotationLerp = 8f;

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
    /// <summary>오른쪽 클릭 줌 정도 (0 = 기본, 1 = 완전히 당겨짐)</summary>
    public float ZoomAmount => Mathf.SmoothStep(0f, 1f, _zoom);

    [Header("Collision")]
    public bool avoidObstacles = true;
    public float collisionRadius = 0.25f;
    public LayerMask obstacleMask = ~0;
    [Tooltip("벽에 닿아도 카메라를 당기지 않고 벽 밖에 그대로 둠. 가리는 벽은 검게, 가려진 캐릭터는 하얗게 보임 (끄면 예전처럼 벽 앞으로 당겨짐)")]
    public bool seeThroughWalls = true;
    [Tooltip("이보다 위를 향한 면(바닥)에는 여전히 막힘 (법선 y)")]
    [Range(0f, 1f)] public float groundNormalY = 0.6f;
    [Tooltip("보스 몸이 카메라에서 이 거리 안으로 들어오면 기둥 속에 들어갔을 때처럼 화면을 검게 덮고 캐릭터만 실루엣으로 그림 (OccludedSilhouette) (임시 값)")]
    public float bossClearance = 0.5f;
    [Tooltip("자유 시점에서 카메라와 플레이어 사이에 보스 몸이 들어오면 몸 앞으로 당겨짐 (끄면 예전처럼 몸을 뚫고 지나가 화면이 검게 덮임)")]
    public bool stopBeforeBoss = true;
    [Tooltip("보스 몸 앞에서 멈출 때 더 떨어지는 거리 (m). bossClearance 안으로 붙어 화면이 덮이지 않을 만큼 (임시 값)")]
    public float bossStandOff = 0.4f;

    public BossTarget LockTarget { get; private set; }
    /// <summary>카메라가 보스 몸속에 들어갔거나 bossClearance 안으로 붙음 (OccludedSilhouette가 화면을 검게 덮고 캐릭터만 그림)</summary>
    public bool InsideBoss { get; private set; }
    /// <summary>카메라가 바라보며 도는 중심 (캐릭터 상체 근처)</summary>
    public Vector3 Pivot => _pivot;

    Vector3 _pivot;
    Vector3 _pivotVelocity;
    float _pivotYVelocity;
    float _collisionDistance, _collisionVelocity; // 벽에 막혀 줄어든 거리 (당길 때는 바로, 물러날 때는 천천히)
    float _lastLookInput = -10f;                  // 마지막으로 마우스로 시점을 돌린 시각
    float _currentYaw, _currentPitch, _currentDistance;
    float _lastSwitchTime = -10f;
    bool _initialized;
    Camera _cam;
    float _lockBlend;      // 0 = 일반 오빗, 1 = 락온 시점
    float _zoom;           // 0 = 기본, 1 = 오른쪽 클릭 줌

    // 락온 시점의 상태. 락온을 풀면 마지막 값에서 자유시점으로 섞여 돌아감
    BossTarget _framed;    // 지금 구도를 맞추고 있는 대상
    bool _catchingUp;      // 락온을 걸었거나 대상을 바꿔 빠르게 돌아가는 중
    float _lockYaw, _lockYawVelocity;
    float _lockPitch, _lockPitchVelocity;
    float _lockFov, _lockFovVelocity;
    float _back, _backVelocity;
    float _eyeHeight, _eyeHeightVelocity;
    float _groundY, _groundTargetY, _groundVelocity;
    float _wall = 1f, _wallVelocity; // 벽에 막혀 줄어든 거리의 비율
    Vector3 _bossFeet, _bossFeetVelocity;
    float _bossHeight, _bossRadius;
    Vector3 _lockOffset;   // 플레이어(바닥)에서 본 카메라 위치
    float _lockAimYaw;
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
        _lockBlend = 0f;
        _framed = null;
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
            ValidateLockTarget();
            if (!inputLocked) HandleInput(); // 스킬 연출 중에는 마우스로 돌리지 않음
            var m = Mouse.current;
            bool zoomHeld = m != null && m.rightButton.isPressed && Cursor.lockState == CursorLockMode.Locked;
            _zoom = Mathf.MoveTowards(_zoom, zoomHeld ? 1f : 0f, zoomSpeed2 * Time.deltaTime);
        }

        bool locked = LockTarget != null;
        Vector3 basePivot = target.position + targetOffset;

        if (playing && !locked && !inputLocked) AutoFollow(Time.deltaTime);
        pitch = Mathf.Clamp(pitch, lowestPitch, highestPitch);
        distance = Mathf.Clamp(distance, minDistance, maxDistance);

        if (playing)
        {
            float speed = locked ? lockRotationLerp : rotationLerp;
            float t = 1f - Mathf.Exp(-speed * Time.deltaTime);

            // 걸 때와 풀 때 같은 속도로 섞음 (풀 때 화면이 홱 넘어가지 않게)
            _lockBlend = Mathf.Lerp(_lockBlend, locked ? 1f : 0f, 1f - Mathf.Exp(-lockRotationLerp * Time.deltaTime));
            // 좌우는 바로 따라가고, 높이는 조금 늦게 (점프할 때 화면이 덜 출렁임)
            Vector3 flat = Vector3.SmoothDamp(new Vector3(_pivot.x, 0f, _pivot.z), new Vector3(basePivot.x, 0f, basePivot.z),
                ref _pivotVelocity, followSmoothTime);
            float height = Mathf.SmoothDamp(_pivot.y, basePivot.y, ref _pivotYVelocity, verticalSmoothTime);
            _pivot = new Vector3(flat.x, height, flat.z);
            if (locked) UpdateLockView();
            else
            {
                _framed = null;
            }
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
            _lockBlend = 0f;
        }

        float zoomK = Mathf.SmoothStep(0f, 1f, _zoom);
        float baseDistance = _currentDistance * Mathf.Lerp(1f, zoomDistanceScale, zoomK);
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
            if (hit.transform.IsChildOf(target) || hit.collider.GetComponentInParent<BossTarget>()) continue;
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
        if (!autoFollow || _body == null || dt <= 0f) return;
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
    Vector3 _lockOnScreen;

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
        if (LockTarget != null) _lockOnScreen = _cam.WorldToScreenPoint(LockTarget.LockPoint);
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
        Vector2 jitter = Random.insideUnitCircle * _shake;
        transform.position += transform.rotation * new Vector3(jitter.x, jitter.y, 0f);
        _cam.fieldOfView = Mathf.Lerp(_baseFov, _lockFov, _lockBlend) * Mathf.Lerp(1f, zoomFovScale, Mathf.SmoothStep(0f, 1f, _zoom)) + _fovKick + _speedFov;
    }

    // ───────────────────────── Input ─────────────────────────

    void HandleInput()
    {
        var mouse = Mouse.current;
        var kb = Keyboard.current;

        if (kb != null && kb.tabKey.wasPressedThisFrame) // Q는 빔(BeamSkill)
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
            if (delta.sqrMagnitude > 1f) _lastLookInput = Time.unscaledTime;
            yaw =Mathf.Repeat(yaw + delta.x * rotateSpeed + 180f, 360f) - 180f;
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

    // ───────────────────────── Lock-On view ─────────────────────────

    float FeetY => _body
        ? target.position.y + _body.center.y - 0.5f * _body.height - _body.skinWidth
        : target.position.y - 1f;

    /// <summary>
    /// 락온 중 카메라 자리: 보스 반대편으로 플레이어 뒤에 서서, 플레이어 발을 화면 아래쪽에 두고
    /// 보스 전신이 들어오는 거리 · 각도를 고름. 보스 옆을 빠르게 지나도 천천히 따라 돎
    /// </summary>
    void UpdateLockView()
    {
        float dt = Time.deltaTime;
        bool starting = _framed == null;
        if (starting)
        {
            _lockYaw = _currentYaw;
            _lockPitch = Mathf.DeltaAngle(0f, -transform.eulerAngles.x);
            _lockFov = _baseFov;
            _groundY = _groundTargetY = FeetY;
            _bossFeet = LockTarget.Feet;
            _bossHeight = LockTarget.Height;
            _bossRadius = LockTarget.Radius;
            _lockYawVelocity = _lockPitchVelocity = _lockFovVelocity = 0f;
            _backVelocity = _eyeHeightVelocity = _groundVelocity = _wallVelocity = 0f;
            _bossFeetVelocity = Vector3.zero;
        }
        if (_framed != LockTarget) _catchingUp = true;
        _framed = LockTarget;

        // 점프로는 카메라가 따라 올라가지 않음. 바닥에 서면 그 높이를 따라감
        if (_body == null || _body.isGrounded) _groundTargetY = FeetY;
        else _groundTargetY = Mathf.Min(_groundTargetY, FeetY);
        _groundY = Mathf.SmoothDamp(_groundY, _groundTargetY, ref _groundVelocity, lockJumpSmoothTime);

        _bossFeet = Vector3.SmoothDamp(_bossFeet, LockTarget.Feet, ref _bossFeetVelocity, 0.12f);
        float k = 1f - Mathf.Exp(-lockRotationLerp * dt);
        _bossHeight = Mathf.Lerp(_bossHeight, LockTarget.Height, k);
        _bossRadius = Mathf.Lerp(_bossRadius, LockTarget.Radius, k);

        Vector3 player = new Vector3(_pivot.x, _groundY, _pivot.z);

        Vector3 toBoss = Flat(LockTarget.Feet - target.position);
        float wantedYaw = Mathf.Atan2(toBoss.x, toBoss.z) * Mathf.Rad2Deg;
        _lockYaw = Mathf.SmoothDampAngle(_lockYaw, wantedYaw, ref _lockYawVelocity,
            _catchingUp ? 0.12f : lockTurnSmoothTime, _catchingUp ? lockSwitchTurnSpeed : lockMaxTurnSpeed);
        if (Mathf.Abs(Mathf.DeltaAngle(_lockYaw, wantedYaw)) < 3f) _catchingUp = false;
        Vector3 forward = Quaternion.Euler(0f, _lockYaw, 0f) * Vector3.forward;

        // 보스가 클수록 뒤 · 위로. 그래도 머리가 넘치면 더 물러남
        float wantedHeight = lockHeight + lockHeightPerBossHeight * _bossHeight;
        float wantedBack = Mathf.Min(lockBackDistance + lockBackPerBossHeight * _bossHeight, lockMaxBackDistance);
        while (wantedBack < lockMaxBackDistance)
        {
            Vector3 candidate = player - forward * wantedBack + Vector3.up * wantedHeight;
            Measure(candidate, player, out float lo, out float hi, out _);
            if (LockOnFraming.Fits(lo, hi, _baseFov, lockPlayerFeetLine, lockBossTopLine)) break;
            wantedBack = Mathf.Min(wantedBack + 0.25f, lockMaxBackDistance);
        }
        if (starting) { _back = wantedBack; _eyeHeight = wantedHeight; }
        _back = Mathf.SmoothDamp(_back, wantedBack, ref _backVelocity, 0.25f);
        _eyeHeight = Mathf.SmoothDamp(_eyeHeight, wantedHeight, ref _eyeHeightVelocity, 0.25f);

        // 벽: 빠르게 당기고 천천히 돌아감
        Vector3 anchor = player + Vector3.up * 2f;
        Vector3 arm = player - forward * _back + Vector3.up * _eyeHeight - anchor;
        float free = ClearFraction(anchor, arm);
        if (starting) _wall = free;
        _wall = Mathf.SmoothDamp(_wall, free, ref _wallVelocity, free < _wall ? 0.1f : 0.35f);
        Vector3 eye = anchor + arm * _wall;

        Measure(eye, player, out float low, out float high, out float aimYaw);
        float wantedPitch = LockOnFraming.Aim(low, high, _baseFov, lockMaxExtraFov,
            lockPlayerFeetLine, lockBossTopLine, out float wantedFov);
        _lockPitch = Mathf.SmoothDamp(_lockPitch, wantedPitch, ref _lockPitchVelocity, 0.12f);
        _lockFov = Mathf.SmoothDamp(_lockFov, wantedFov, ref _lockFovVelocity, 0.2f);
        // 벽에 급히 밀려도 플레이어 발은 화면에 남김
        _lockPitch = LockOnFraming.KeepAbove(_lockPitch, low, _lockFov, 0.4f * lockPlayerFeetLine);
        _lockAimYaw = aimYaw;
        _lockOffset = eye - player;

        // 락온을 풀면 지금 방향의 자유시점으로 이어짐
        yaw = Mathf.DeltaAngle(0f, _lockYaw);
        pitch = lockOrbitPitch;
    }

    /// <summary>eye에서 볼 때의 가장 낮은 각도와 높은 각도, 그리고 좌우 방향</summary>
    void Measure(Vector3 eye, Vector3 player, out float low, out float high, out float aimYaw)
    {
        // 좌우는 보스를 향하되, 카메라가 선 방향에서 30°를 넘지 않음 (플레이어가 화면에 남게)
        Vector3 to = Flat(_bossFeet - eye);
        aimYaw = _lockYaw + Mathf.Clamp(
            Mathf.DeltaAngle(_lockYaw, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg), -30f, 30f);
        Vector3 aim = Quaternion.Euler(0f, aimYaw, 0f) * Vector3.forward;

        low = Mathf.Min(LockOnFraming.Elevation(eye, aim, player),
            LockOnFraming.Elevation(eye, aim, _bossFeet - aim * _bossRadius));
        // 머리 위 체력바 자리까지
        Vector3 top = _bossFeet + Vector3.up * (_bossHeight + 0.5f) - aim * (0.5f * _bossRadius);
        high = LockOnFraming.Elevation(eye, aim, top);
    }

    /// <summary>from에서 arm만큼 갈 때 벽에 막히지 않는 비율. 플레이어와 보스는 벽으로 치지 않음</summary>
    float ClearFraction(Vector3 from, Vector3 arm)
    {
        float length = arm.magnitude;
        if (!avoidObstacles || length < 0.01f) return 1f;
        int count = Physics.SphereCastNonAlloc(from, collisionRadius, arm / length, _hits, length,
            obstacleMask, QueryTriggerInteraction.Ignore);
        float nearest = length;
        for (int i = 0; i < count; i++)
        {
            var hit = _hits[i];
            if (hit.distance <= 0f || hit.transform.IsChildOf(target)
                || hit.collider.GetComponentInParent<BossTarget>()) continue;
            nearest = Mathf.Min(nearest, hit.distance);
        }
        return nearest / length;
    }

    /// <summary>
    /// 카메라 최종 위치가 보스 몸속이거나 바로 앞까지 붙었는지 (락온 대상 포함, 지렁이처럼 마디마다 충돌체가 있어도).
    /// 다른 스크립트가 카메라를 옮겼으면(SniperSkill) 그 자리에서 다시 부름. 붙을 때보다 조금 더 떨어져야 풀려서 깜빡이지 않음. 보스를 숨기지 않고, OccludedSilhouette가 기둥 속처럼 처리함
    /// </summary>
    public void UpdateInsideBoss()
    {
        Vector3 eye = transform.position;
        float keep = bossClearance + 0.4f, limit = InsideBoss ? keep : bossClearance;
        bool inside = false;
        int count = Physics.OverlapSphereNonAlloc(eye, keep, _near, obstacleMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count && !inside; i++)
        {
            var c = _near[i];
            if (!c.GetComponentInParent<BossTarget>()) continue;
            bool convex = !(c is MeshCollider mc) || mc.convex; // ClosestPoint는 볼록한 충돌체만
            float gap = Vector3.Distance(eye, convex ? c.ClosestPoint(eye) : c.bounds.ClosestPoint(eye)); // 몸속이면 0
            inside = gap < limit;
        }
        InsideBoss = inside;
    }

    static Vector3 Flat(Vector3 v) { v.y = 0f; return v.sqrMagnitude > 0.0001f ? v.normalized : Vector3.forward; }

    // ───────────────────────── Camera placement ─────────────────────────

    float GetCollisionDistance(float desired)
    {
        if (!avoidObstacles) return desired;
        Vector3 dir = Rotation * Vector3.back;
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

        // 기둥처럼 카메라가 완전히 뚫고 지나가는 벽은 그대로 두고(가려진 캐릭터는 OccludedSilhouette가 실루엣으로),
        // 바닥과, 카메라가 그 뒤로 빠져나가 버리는 벽(안쪽 면만 있는 신전 외벽, 카메라가 벽 속에 묻힘)에는 막혀 앞으로 당겨짐.
        // 전에는 외벽 밖까지 나가 화면 전체가 검게 덮여, 벽 쪽에서는 주변이 안 보였음
        int count = Physics.SphereCastNonAlloc(_pivot, collisionRadius, dir, _hits, desired, obstacleMask, QueryTriggerInteraction.Ignore);
        float nearest = desired;
        Vector3 end = _pivot + dir * desired;
        for (int i = 0; i < count; i++)
        {
            var h = _hits[i];
            if (h.distance <= 0f || h.transform.IsChildOf(target)) continue;
            float stop;
            if (h.collider.GetComponentInParent<BossTarget>())
            {
                // 보스의 등은 바닥이 아님. 대신 몸 앞에서 멈춰 몸속으로 들어가지 않게 (몸 사이에 끼면 화면이 검게 덮이던 문제)
                if (!stopBeforeBoss) continue;
                stop = h.distance - bossStandOff;
            }
            else if (h.normal.y >= groundNormalY || !PassesThrough(h.collider, end, desired)) stop = h.distance;
            else continue;
            nearest = Mathf.Min(nearest, Mathf.Max(stop, 0.1f));
        }
        return nearest;
    }

    readonly RaycastHit[] _backHits = new RaycastHit[16];

    /// <summary>카메라 자리(end)에서 회전 중심 쪽으로 되짚어 봤을 때 그 벽의 겉면이 보이는지 = 카메라가 벽을 다 지나 반대편에 있음.
    /// 안쪽 면만 있는 외벽(밖에서는 뒷면)이나, 카메라가 벽 · 기둥 속에 묻힌 경우는 아님</summary>
    bool PassesThrough(Collider wall, Vector3 end, float length)
    {
        Vector3 back = _pivot - end;
        if (back.sqrMagnitude < 0.0001f) return false;
        int count = Physics.RaycastNonAlloc(end, back.normalized, _backHits, length, obstacleMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
            if (_backHits[i].collider == wall) return true;
        return false;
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

        // 락온 시점과 섞음
        if (_lockBlend > 0.001f)
        {
            pos = Vector3.Lerp(pos, new Vector3(_pivot.x, _groundY, _pivot.z) + _lockOffset, _lockBlend);
            rot = Quaternion.Slerp(orbitRot, Quaternion.Euler(-_lockPitch, _lockAimYaw, 0f), _lockBlend);
        }
        transform.SetPositionAndRotation(pos, rot);
    }

    /// <summary>
    /// 플레이어 이동 기준이 되는 수평 방향. 평소에는 카메라 방향,
    /// 락온 중에는 대상 방향 (카메라가 늦게 따라 돌아도 옆걸음이 대상 둘레를 돎)
    /// </summary>
    public Vector3 PlanarForward => LockTarget != null && target != null
        ? Flat(LockTarget.Feet - target.position)
        : Quaternion.Euler(0f, _currentYaw, 0f) * Vector3.forward;
    public Vector3 PlanarRight => Vector3.Cross(Vector3.up, PlanarForward);

    // ───────────────────────── Debug / UI ─────────────────────────

    void OnGUI()
    {
        if (Event.current.type != EventType.Repaint || !Application.isPlaying || GameMenu.IsOpen || BeamCutscene.Playing || LockTarget == null || _cam == null) return;
        Vector3 sp = _lockOnScreen; // 흔들린 화면에서의 자리
        if (sp.z <= 0f) return;

        // 가운데를 겨누는 흰 쐐기 네 개와 붉은 마름모. 이름은 위쪽 체력 막대에 있으므로 쓰지 않음
        float scale = Screen.height / 720f, half = 30f * scale;
        var at = new Vector2(sp.x, Screen.height - sp.y);
        var rect = new Rect(at.x - half, at.y - half, half * 2f, half * 2f);
        UiTheme.Draw(rect, UiTheme.LockEdge, UiTheme.Ink);
        UiTheme.Draw(rect, UiTheme.LockMark, UiTheme.Text);
        UiTheme.Diamond(at, 9f * scale, UiTheme.Ink);
        UiTheme.Diamond(at, 6f * scale, reticleColor);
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
