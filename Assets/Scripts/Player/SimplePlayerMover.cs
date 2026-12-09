using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 카메라 프리뷰 테스트용 간단한 플레이어 이동 (WASD, 카메라 기준 방향).
/// 락온 중에는 이동 기준이 보스 방향이 되지만, 몸은 평소처럼 이동 방향을 따라 돌고 멈추면 마지막 방향을 유지합니다.
/// 쏠 때도 몸은 홱 돌지 않습니다: 달리면 달리는 방향, 서 있으면 서 있던 방향 그대로이고, 머리와 오른팔(GunFirePose)만 조준 쪽을 향합니다.
/// 서 있을 때는 조준점이 어디든 몸을 돌리지 않습니다. 달리는 중에만, 조준점이 달리는 방향에서 aimBodyAngle(60°)보다 크게 벌어질 때 몸이 천천히 따라 돕니다.
/// 출발할 때 가속하고 키를 떼면 감속합니다.
/// 방향을 틀면 몸이 빠르게 따라 돌고, 달리다 반대쪽으로 꺾으면 급반전합니다:
/// 가던 쪽으로 미끄러져 선 뒤, 새 방향으로 돌아 박차고 나갑니다.
/// Space로 점프합니다. 길게 누르면 높이 뛰고, 발판을 벗어난 직후와 착지 직전의 입력도 받아 줍니다.
/// C로 슬라이딩합니다(짧은 회피): 누른 방향으로 돌아 낮게 미끄러진 뒤 일어섭니다. 그동안 충돌 높이가 낮아집니다.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class SimplePlayerMover : MonoBehaviour
{
    public PlayerOrbitCamera orbitCamera;
    public float moveSpeed = 5f;
    /// <summary>이동 속도 배율. 줌 중 걷기처럼 잠깐 느리게 할 때 다른 스크립트가 바꿈 (1 = 보통)</summary>
    [HideInInspector] public float SpeedScale = 1f;
    [Tooltip("몸이 도는 최대 속도 (도/초)")]
    public float turnSpeed = 720f;
    [Tooltip("돌기 시작하고 끝낼 때의 부드러움 (초). 클수록 느긋하게 돎")]
    public float turnSmoothTime = 0.05f;

    // 공격(조준) 중 몸 방향 (모두 임시 값). 쏴도 몸은 홱 돌지 않고, 머리와 오른팔(GunFirePose)만 조준 쪽을 향합니다.
    [Header("공격 중 몸 방향 (임시 값)")]
    [Tooltip("달리는 중에 조준점이 달리는 방향에서 이 각도(도)보다 크게 벌어질 때만 몸이 조준 쪽으로 따라 돎. 그 안쪽은 머리와 오른팔만으로 겨눔. 가만히 서 있을 때는 몸을 돌리지 않음")]
    public float aimBodyAngle = 60f;
    [Tooltip("몸이 조준 쪽으로 따라 도는 최대 속도 (도/초). 일부러 느리게")]
    public float aimBodyTurnSpeed = 150f;
    [Tooltip("몸이 따라 돌기 시작하고 끝낼 때의 부드러움 (초)")]
    public float aimBodySmoothTime = 0.18f;

    // 점프 (모두 임시 값). 점프 클립은 이동 코드의 수직 속도를 읽어 재생하므로 값을 바꿔도 따라옵니다.
    [Header("점프")]
    [Tooltip("길게 눌렀을 때 높이 (m)")]
    public float jumpHeight = 1.5f;
    [Tooltip("꼭대기까지 걸리는 시간 (초)")]
    public float jumpApexTime = 0.35f;
    [Tooltip("올라가는 중에 Space를 떼면 남는 위쪽 속도의 비율")]
    public float jumpCut = 0.5f;
    [Tooltip("내려올 때의 중력 배수")]
    public float fallGravityScale = 1.6f;
    public float maxFallSpeed = 30f;
    [Tooltip("공중에서 방향을 바꾸는 가속 (m/s²)")]
    public float airAccel = 10f;
    [Tooltip("발판을 벗어난 뒤에도 점프를 받아 주는 시간 (초)")]
    public float coyoteTime = 0.12f;
    [Tooltip("착지 전에 누른 점프를 기억하는 시간 (초)")]
    public float jumpBuffer = 0.15f;

    // 캐릭터 C의 출발 · 정지 클립이 아래 세 값에 맞춰 만들어져 있습니다. (docs/CHARACTER_C.md)
    [Tooltip("출발 가속 곡선: 처음엔 세게, 점점 약하게 올라가 accelTime초에 이 속도에 닿는 곡선. moveSpeed에서 멈춤")]
    public float accelCurveSpeed = 7f;
    public float accelTime = 1f;
    [Tooltip("이동 키를 뗐을 때 감속 (m/s²)")]
    public float stopDecel = 14f;

    // 급반전. 급반전 클립이 아래 감속 · 가속 값에 맞춰 만들어져 있습니다.
    [Header("급반전")]
    [Tooltip("가던 방향에서 이 각도보다 크게 꺾으면 급반전")]
    public float reverseAngle = 130f;
    [Tooltip("급반전 최소 속도 (m/s). 이보다 느리게 달리고 있었으면 급반전 없이 그냥 돎")]
    public float reverseMinSpeed = 3.5f;
    [Tooltip("급반전 때 미끄러지며 서는 감속 (m/s²)")]
    public float reverseDecel = 21f;
    [Tooltip("돌아선 뒤 박차고 나가는 가속 (m/s²)")]
    public float launchAccel = 15f;

    // 슬라이딩 (모두 임시 값). 슬라이딩 클립은 slideTime · standTime의 진행 비율로 재생하므로 값을 바꿔도 따라옵니다.
    [Header("슬라이딩 (C 키)")]
    [Tooltip("낮게 미끄러지는 시간 (초)")]
    public float slideTime = 0.6f;
    [Tooltip("미끄러짐의 가장 빠른 속도 (m/s)")]
    public float slideSpeed = 9f;
    [Tooltip("지금 속도에서 slideSpeed까지 붙는 시간 (초)")]
    public float slideKickTime = 0.1f;
    [Tooltip("미끄러짐이 끝날 때의 속도 (m/s). slideSpeed에서 고르게 줄어듦")]
    public float slideEndSpeed = 4.4f;
    [Tooltip("멈춰 서며 일어서는 시간 (초)")]
    public float standTime = 0.4f;
    [Tooltip("이동 키를 누른 채 일어서며 달려 나가는 시간 (초)")]
    public float standRunTime = 0.35f;
    [Tooltip("다 일어선 뒤(점프로 끊었으면 끊은 뒤) 다시 쓸 수 있을 때까지 (초)")]
    public float slideCooldown = 0.3f;
    [Tooltip("미끄러지는 동안의 충돌 높이 (m). 반지름의 두 배보다 낮아지지 않음")]
    public float slideHeight = 1f;
    [Tooltip("슬라이딩 방향으로 몸이 도는 속도 (도/초)")]
    public float slideTurnSpeed = 1800f;

    /// <summary>이동 키를 누르고 있는지</summary>
    public bool Pushing { get; private set; }
    /// <summary>내려는 속도 (m/s). 벽에 막혀 실제로 못 움직여도 값이 있음</summary>
    public float Speed => _speed;
    /// <summary>달리면서 공격하는 동안 조준점이 달리는 방향에서 너무 벌어져, 몸이 이동 방향이 아니라 조준 쪽으로 따라 도는 중인지.
    /// 머리와 오른팔만으로 닿는 동안과 서 있을 때는 꺼져 있음 (락온만으로도 켜지지 않음)</summary>
    public bool Strafing => _following;
    /// <summary>급반전으로 미끄러지는 중. 몸은 아직 가던 방향을 봄</summary>
    public bool Sliding { get; private set; }
    /// <summary>급반전 후 나갈 방향</summary>
    public Vector3 ReverseTo { get; private set; }
    /// <summary>이번 프레임에 미끄러짐이 끝나 몸을 새 방향으로 돌렸는지</summary>
    public bool JustTurned { get; private set; }
    /// <summary>점프했거나 발판에서 벗어나 공중에 있는지</summary>
    public bool Airborne { get; private set; }
    /// <summary>이번 프레임에 점프했는지</summary>
    public bool JustJumped { get; private set; }
    /// <summary>회피 슬라이딩으로 낮게 미끄러지는 중 (급반전의 Sliding과 다름)</summary>
    public bool Dodging => _dodgeTime >= 0f && !_rising;
    /// <summary>슬라이딩을 마치고 일어서는 중</summary>
    public bool Rising => _dodgeTime >= 0f && _rising;
    /// <summary>이번 프레임에 슬라이딩을 시작했는지</summary>
    public bool JustDodged { get; private set; }
    /// <summary>슬라이딩의 진행 (0~1)</summary>
    public float SlideProgress => Mathf.Clamp01(_dodgeTime / slideTime);
    /// <summary>일어서기의 진행 (0~1)</summary>
    public float StandProgress => Mathf.Clamp01((_dodgeTime - slideTime) / StandDuration);
    float StandDuration => Pushing ? standRunTime : standTime;
    public float VerticalSpeed => _verticalVelocity;
    public float RiseGravity => 2f * jumpHeight / (jumpApexTime * jumpApexTime);
    public float FallGravity => RiseGravity * fallGravityScale;
    public float JumpVelocity => 2f * jumpHeight / jumpApexTime;

    CharacterController _cc;
    float _verticalVelocity;
    float _speed;
    Vector3 _moveDir;
    float _turnVelocity; // 몸이 지금 도는 속도 (도/초)
    bool _launching;     // 급반전 후 박차고 나가는 중
    float _pushedSpeed, _pushedAt = -1f;   // 마지막으로 이동 키를 누르고 달릴 때의 속도와 시각
    bool _jumping, _jumpCutDone;
    float _groundedAt, _jumpPressedAt = -1f;
    float _airEntrySpeed;

    Vector3 _attackDir;       // 조준 방향 (수평). AimAt이 넣어 줌
    float _attackFaceUntil;   // 이 시각까지 조준 중으로 침
    int _attackFrame = -10;   // AimAt을 마지막으로 부른 프레임 (프레임이 길어도 조준이 끊겨 보이지 않게)
    bool _following;          // 조준점이 너무 벌어져 몸이 조준 쪽으로 따라 도는 중
    float _followVelocity;    // 따라 도는 부드러움 계산용 (도/초)
    bool _easeBack;           // 조준이 끝나, 따라 돌던 몸이 달리는 방향으로 천천히 돌아오는 중
    float _easeWanted;        // 그때 누르던 이동 방향 (도). 방향을 크게 바꾸면 천천히 돌아오기를 그만둠

    float _dodgeTime = -1f;   // 슬라이딩을 시작한 뒤의 시간 (-1이면 슬라이딩 중이 아님)
    bool _rising;
    float _dodgeFrom;         // 슬라이딩에 들어갈 때 그 방향으로 가고 있던 속도
    float _dodgeReadyAt;
    float _standHeight;
    Vector3 _standCenter;
    readonly Collider[] _overhead = new Collider[8];

    void Awake()
    {
        _cc = GetComponent<CharacterController>();
        _standHeight = _cc.height;
        _standCenter = _cc.center;
        if (!TryGetComponent(out ToonLook _)) gameObject.AddComponent<ToonLook>();
    }

    /// <summary>
    /// 지금 조준하는 방향을 알림 (공격하는 동안 매 프레임). 몸은 쏘는 순간 홱 돌지 않고, 달리는 중이면 달리는 방향을,
    /// 서 있으면 서 있던 방향을 그대로 둠(서 있을 때는 조준점이 어디든 안 돎). 달리는 중에만, 조준점이 달리는 방향에서
    /// aimBodyAngle보다 크게 벌어질 때 몸이 천천히 따라 돎.
    /// duration 동안 부르지 않으면 조준이 끝난 것으로 침
    /// </summary>
    public void AimAt(Vector3 direction, float duration)
    {
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.01f) return;   // 몸 바로 위 · 아래를 겨눔: 방향이 불안정함
        _attackDir = direction.normalized;
        _attackFaceUntil = Time.time + duration;
        _attackFrame = Time.frameCount;
    }

    bool AimingNow => Time.time < _attackFaceUntil || Time.frameCount - _attackFrame <= 1;

    static float Yaw(Vector3 direction) => Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;

    void Update()
    {
        JustTurned = false;
        JustJumped = false;
        JustDodged = false;
        if (GameMenu.IsOpen)
        {
            EndDodge();
            _jumpPressedAt = -1f; // 메뉴에서 누른 Space로 뛰지 않게
            _speed = 0f; // 메뉴를 닫거나 저장을 불러온 뒤 미끄러지지 않게
            _turnVelocity = 0f;
            Sliding = _launching = false;
            Pushing = false;
            _following = _easeBack = false;
            return;
        }

        var kb = Keyboard.current;
        Vector2 input = Vector2.zero;
        if (kb != null)
        {
            if (kb.wKey.isPressed) input.y += 1;
            if (kb.sKey.isPressed) input.y -= 1;
            if (kb.dKey.isPressed) input.x += 1;
            if (kb.aKey.isPressed) input.x -= 1;
        }
        input = Vector2.ClampMagnitude(input, 1f);

        Vector3 fwd = orbitCamera ? orbitCamera.PlanarForward : Vector3.forward;
        Vector3 right = orbitCamera ? orbitCamera.PlanarRight : Vector3.right;
        Vector3 wanted = fwd * input.y + right * input.x;

        Pushing = wanted.sqrMagnitude > 0.001f;
        // 락온 중에도 몸은 이동 방향을 따라 돌고, 멈추면 마지막 방향을 유지함. 공격(조준)해도 그대로이고,
        // 조준점이 정면에서 크게 벌어질 때만 Run 안에서 몸이 천천히 따라 돎
        // (락온 기준 이동 방향은 PlayerOrbitCamera.PlanarForward가 줌)

        bool grounded = _cc.isGrounded && _verticalVelocity <= 0f;
        if (grounded) _groundedAt = Time.time;
        if (kb != null && kb.spaceKey.wasPressedThisFrame) _jumpPressedAt = Time.time;
        if (_jumpPressedAt >= 0f && Time.time - _jumpPressedAt <= jumpBuffer && !_jumping
            && Time.time - _groundedAt <= coyoteTime && (!Dodging || HasHeadroom())) Jump();
        // 작은 턱에서 한두 프레임 뜨는 것은 공중으로 치지 않음
        Airborne = _jumping || Time.time - _groundedAt > 0.1f;
        if (Airborne) LeaveDodge(); // 공중에서는 슬라이딩하지 않음 (발판에서 미끄러져 떨어지면 끝남)
        if (Airborne && !JustJumped && _airEntrySpeed < 0f) _airEntrySpeed = _speed;

        if (kb != null && kb.cKey.wasPressedThisFrame && !Airborne && _dodgeTime < 0f && Time.time >= _dodgeReadyAt)
            StartDodge(wanted);

        if (Airborne) { _following = _easeBack = false; Fly(wanted); }
        else if (_dodgeTime >= 0f) { _following = _easeBack = false; Dodge(wanted); }
        else
        {
            // 달리다 반대쪽으로 꺾음. 키를 바꾸는 짧은 틈에는 속도가 줄어드니, 직전에 달리던 속도로 판단
            float ran = Time.time - _pushedAt < 0.2f ? Mathf.Max(_pushedSpeed, _speed) : _speed;
            if (!Sliding && !_following && Pushing && ran >= reverseMinSpeed && _speed > 1f
                && Vector3.Angle(transform.forward, wanted) > reverseAngle)
            {
                Sliding = true;
                _launching = false;
                _turnVelocity = 0f;
                _moveDir = transform.forward;
                ReverseTo = wanted.normalized;
            }
            if (Sliding) Slide(wanted);
            else Run(wanted);
        }

        if (Pushing && !Sliding && _dodgeTime < 0f) { _pushedSpeed = _speed; _pushedAt = Time.time; }

        Vector3 move = _moveDir * _speed;
        if (grounded && !_jumping)
        {
            _verticalVelocity = -1f;
            move.y = _verticalVelocity;
        }
        else
        {
            if (_jumping && !_jumpCutDone && _verticalVelocity > 0f && (kb == null || !kb.spaceKey.isPressed))
            {
                _verticalVelocity *= jumpCut;
                _jumpCutDone = true;
            }
            float g = _verticalVelocity > 0f ? RiseGravity : FallGravity;
            float next = Mathf.Max(_verticalVelocity - g * Time.deltaTime, -maxFallSpeed);
            move.y = 0.5f * (_verticalVelocity + next); // 프레임률이 달라도 높이가 같게
            _verticalVelocity = next;
        }
        _cc.Move(move * Time.deltaTime);

        // 착지는 같은 프레임에 알림
        if (Airborne && _verticalVelocity <= 0f && _cc.isGrounded)
        {
            Airborne = _jumping = false;
            _airEntrySpeed = -1f;
            _groundedAt = Time.time;
            _verticalVelocity = -1f;
        }
    }

    // ---------------- 슬라이딩 ----------------

    void StartDodge(Vector3 wanted)
    {
        _dodgeTime = 0f;
        _rising = false;
        JustDodged = true;
        Sliding = _launching = false;
        _turnVelocity = 0f;
        Vector3 dir = Pushing ? wanted.normalized : transform.forward; // 안 누르면 몸이 보는 쪽 (락온 중에도)
        _dodgeFrom = Mathf.Clamp(Vector3.Dot(_moveDir, dir) * _speed, 0f, slideSpeed);
        _moveDir = dir;
        _speed = _dodgeFrom;
        SetHeight(Mathf.Max(slideHeight, 2f * _cc.radius));
    }

    /// <summary>낮게 미끄러지다가 일어섬. 머리 위가 막혀 있으면 비워질 때까지 낮은 채로 나아감</summary>
    void Dodge(Vector3 wanted)
    {
        float before = _dodgeTime;
        _dodgeTime += Time.deltaTime;
        if (!_rising && _dodgeTime >= slideTime)
        {
            if (HasHeadroom())
            {
                _rising = true;
                SetHeight(_standHeight);
            }
            else _dodgeTime = slideTime;
        }

        if (!_rising)
        {
            // 머리 위가 막혀 낮은 채로 기다리는 중: 누른 쪽으로 틀 수 있어야, 막다른 곳에 눌려 붙어도 빠져나옴
            if (_dodgeTime >= slideTime && Pushing) _moveDir = wanted.normalized;
            Quaternion look = Quaternion.LookRotation(_moveDir, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, look, slideTurnSpeed * Time.deltaTime);
            // 앞뒤 시각의 가운데 속도: 프레임률이 달라도 거리가 같게
            float time = 0.5f * (before + _dodgeTime);
            float kick = Mathf.Clamp(slideKickTime, 0f, 0.9f * slideTime);
            if (time < kick) // 몸을 던지는 처음: 가던 속도에서 빠르게 붙음
            {
                float left = 1f - time / kick;
                _speed = Mathf.Lerp(slideSpeed, _dodgeFrom, left * left);
            }
            else _speed = Mathf.Lerp(slideSpeed, slideEndSpeed, (time - kick) / (slideTime - kick));
            return;
        }

        if (Pushing)
        {
            Turn(wanted.normalized);
            _moveDir = transform.forward;
        }
        // 누르고 있으면 그대로 달려 나가고, 아니면 일어서며 멈춤
        _speed = Pushing
            ? Mathf.MoveTowards(_speed, moveSpeed, launchAccel * Time.deltaTime)
            : Mathf.MoveTowards(_speed, 0f, slideEndSpeed / standTime * Time.deltaTime);
        if (_dodgeTime >= slideTime + StandDuration) EndDodge();
    }

    void EndDodge()
    {
        if (_dodgeTime < 0f) return;
        _dodgeTime = -1f;
        _dodgeReadyAt = Time.time + slideCooldown;
        SetHeight(_standHeight);
    }

    // 점프나 낙하로 끊김: 슬라이딩 속도를 실어 더 멀리 날아가지 않게
    void LeaveDodge()
    {
        if (_dodgeTime < 0f) return;
        EndDodge();
        _speed = Mathf.Min(_speed, moveSpeed);
    }

    // 발 쪽은 그대로 두고 위만 낮춤
    void SetHeight(float height)
    {
        _cc.height = height;
        _cc.center = _standCenter + Vector3.down * (0.5f * (_standHeight - height));
    }

    // 서 있는 높이로 돌아갈 자리가 비어 있는지.
    // 지금 몸이 차지한 부분은 빼고, 그 위로 늘어나는 머리 위 부분만 살핌. 몸 옆의 벽 · 보스 · 바닥은 막힌 것으로 치지 않음
    // (전에는 몸 전체 높이를 살펴서, 벽에 눌려 붙어 있기만 해도 영영 못 일어서고 슬라이딩이 끝나지 않았음).
    bool HasHeadroom()
    {
        Vector3 up = transform.up;
        Vector3 from = transform.TransformPoint(_cc.center) + up * (0.5f * _cc.height);          // 지금 머리 꼭대기
        Vector3 to = transform.TransformPoint(_standCenter) + up * (0.5f * _standHeight);        // 서면 머리 꼭대기
        float room = Vector3.Dot(to - from, up);
        if (room <= 0.01f) return true;

        // 몸보다 skin의 두 배만큼 가늘게: 옆 벽에 skin만큼 파고들어 있어도 걸리지 않음
        float radius = Mathf.Max(0.05f, _cc.radius - 2f * _cc.skinWidth);
        Vector3 low, high;
        if (room >= 2f * radius)
        {
            low = from + up * radius;
            high = to - up * radius;
        }
        else // 늘어나는 높이가 둥근 끝보다 낮으면 그만큼의 구로 살핌
        {
            radius = 0.5f * room;
            low = high = from + up * radius;
        }

        int count = Physics.OverlapCapsuleNonAlloc(low, high, radius, _overhead, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
            if (!_overhead[i].transform.IsChildOf(transform)) return false;
        return true;
    }

    void Jump()
    {
        LeaveDodge();
        _jumping = true;
        _jumpCutDone = false;
        JustJumped = true;
        Sliding = _launching = false;
        _verticalVelocity = JumpVelocity;
        _airEntrySpeed = _speed;
        _jumpPressedAt = -1f;
        _groundedAt = -10f; // 공중에서 한 번 더 뛰지 못하게
    }

    /// <summary>공중: 속도를 지닌 채 누른 쪽으로 조금씩 틂</summary>
    void Fly(Vector3 wanted)
    {
        Sliding = _launching = false;
        _turnVelocity = 0f;
        Vector3 flat = _moveDir * _speed;
        if (Pushing)
        {
            float limit = Mathf.Max(_airEntrySpeed, moveSpeed, flat.magnitude);
            flat = Vector3.ClampMagnitude(flat + wanted * (airAccel * Time.deltaTime), limit);
        }
        _speed = flat.magnitude;
        if (_speed > 0.01f) _moveDir = flat / _speed;

        if (_speed > 0.5f) Turn(_moveDir);
    }

    void Turn(Vector3 direction)
    {
        Quaternion look = Quaternion.LookRotation(direction, Vector3.up);
        transform.rotation = Quaternion.RotateTowards(transform.rotation, look, turnSpeed * Time.deltaTime);
    }

    /// <summary>
    /// 평소: 몸을 누른 방향으로 빠르게 돌리고, 몸이 향한 쪽으로 움직임.
    /// 공격(조준) 중에도 똑같음. 가만히 서 있을 때는 조준점이 어디든 몸을 돌리지 않음(머리와 오른팔만 조준 쪽을 향함).
    /// 달리는 중에만, 몸이 향할 방향이 조준점에서 aimBodyAngle보다 벌어지면 그 한계 쪽으로 천천히 돌고(이동은 누른 방향 그대로),
    /// 조준이 끝나면 달리는 방향으로 천천히 돌아옴
    /// </summary>
    void Run(Vector3 wanted)
    {
        bool limited = false;
        float target = 0f;
        bool aiming = AimingNow;
        if (aiming && Pushing)
        {
            float aimYaw = Yaw(_attackDir);
            float off = Mathf.DeltaAngle(aimYaw, Yaw(wanted));   // 몸이 가려는 방향이 조준점에서 얼마나 벌어졌나
            if (Mathf.Abs(off) > aimBodyAngle + 0.5f)
            {
                limited = true;
                target = aimYaw + Mathf.Sign(off) * aimBodyAngle;
            }
        }
        // 조준이 끝나 몸이 달리는 방향으로 돌아올 때도 홱 돌지 않고 천천히 (방향키를 크게 바꾸면 보통대로)
        if (_following && !limited && !aiming && Pushing) { _easeBack = true; _easeWanted = Yaw(wanted); }
        if (_easeBack && (!Pushing || Mathf.Abs(Mathf.DeltaAngle(Yaw(wanted), _easeWanted)) > 25f)) _easeBack = false;
        _following = limited;

        if (!Pushing && Mathf.Abs(_followVelocity) > 0.5f && Time.deltaTime > 0f)
        {
            // 따라 돌던 중에 키를 놓음: 돌던 속도가 부드럽게 줄어들며 멈춤 (갑자기 서지 않음)
            float yaw = transform.eulerAngles.y;
            yaw = Mathf.SmoothDampAngle(yaw, yaw, ref _followVelocity, aimBodySmoothTime, aimBodyTurnSpeed);
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        }
        else if (!Pushing) _followVelocity = 0f;

        if (_easeBack)
        {
            float wantedYaw = Yaw(wanted);
            if (Time.deltaTime > 0f)
            {
                float yaw = Mathf.SmoothDampAngle(transform.eulerAngles.y, wantedYaw, ref _followVelocity,
                    aimBodySmoothTime, aimBodyTurnSpeed);
                transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            }
            _turnVelocity = 0f;
            _moveDir = wanted.normalized;
            ChangeSpeed(moveSpeed * SpeedScale * Mathf.Min(1f, wanted.magnitude));
            if (Mathf.Abs(Mathf.DeltaAngle(transform.eulerAngles.y, wantedYaw)) < 1.5f) _easeBack = false;
            return;
        }

        if (limited)
        {
            if (Time.deltaTime > 0f)
            {
                float yaw = Mathf.SmoothDampAngle(transform.eulerAngles.y, target, ref _followVelocity,
                    aimBodySmoothTime, aimBodyTurnSpeed);
                transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            }
            _turnVelocity = 0f;
            _moveDir = wanted.normalized;
            ChangeSpeed(moveSpeed * SpeedScale * Mathf.Min(1f, wanted.magnitude));
            return;
        }
        if (Pushing) _followVelocity = 0f;

        if (Pushing && Time.deltaTime > 0f)
        {
            float wantedYaw = Mathf.Atan2(wanted.x, wanted.z) * Mathf.Rad2Deg;
            float yaw = Mathf.SmoothDampAngle(transform.eulerAngles.y, wantedYaw, ref _turnVelocity,
                turnSmoothTime, turnSpeed);
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            _moveDir = transform.forward;
        }
        else
        {
            _turnVelocity = 0f;
            _launching = false;
        }
        ChangeSpeed(Pushing ? moveSpeed * SpeedScale * Mathf.Min(1f, wanted.magnitude) : 0f);
    }

    /// <summary>급반전의 앞부분: 가던 쪽으로 미끄러져 서고, 서는 순간 새 방향으로 돌아섬</summary>
    void Slide(Vector3 wanted)
    {
        // 키를 떼도 급반전은 끝까지 함. 미끄러지는 동안 뒤쪽의 다른 방향을 누르면 그쪽으로 나감
        if (Pushing && Vector3.Angle(_moveDir, wanted) > 90f) ReverseTo = wanted.normalized;
        _speed = Mathf.MoveTowards(_speed, 0f, reverseDecel * Time.deltaTime);
        if (_speed > 0f) return;

        Sliding = false;
        JustTurned = true;
        transform.rotation = Quaternion.LookRotation(ReverseTo, Vector3.up);
        _moveDir = ReverseTo;
        _launching = Pushing && Vector3.Angle(ReverseTo, wanted) < 90f;
    }

    void ChangeSpeed(float target)
    {
        if (Pushing && _speed < target)
            _speed = Mathf.Min(target, _launching ? _speed + launchAccel * Time.deltaTime : SpeedUp(_speed, Time.deltaTime));
        else _speed = Mathf.MoveTowards(_speed, target, stopDecel * Time.deltaTime);
        if (_speed >= target) _launching = false;
    }

    /// <summary>가속 곡선 위에서 지금 속도로부터 dt초 뒤의 속도</summary>
    float SpeedUp(float speed, float dt)
    {
        float top = Mathf.Max(accelCurveSpeed, moveSpeed);
        float rest = Mathf.Max(0f, Mathf.Sqrt(Mathf.Max(0f, 1f - speed / top)) - dt / accelTime);
        return top * (1f - rest * rest);
    }
}
