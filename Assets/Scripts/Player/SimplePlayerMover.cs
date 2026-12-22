using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 카메라 프리뷰 테스트용 간단한 플레이어 이동 (WASD, 카메라 기준 방향).
/// 락온 중에는 이동 기준이 보스 방향이 되지만, 몸은 평소처럼 이동 방향을 따라 돌고 멈추면 마지막 방향을 유지합니다.
/// 쏠 때도 몸은 돌지 않습니다: 몸통과 다리는 이동 방향(서 있으면 서 있던 방향) 그대로이고, 조준은 머리 · 허리 위 · 오른팔(GunFirePose)이 맡습니다.
/// 우클릭으로 조준하는 동안만 다릅니다: 몸은 조준하는 쪽(락온이면 보스)을 보고, 누른 방향으로 옆 · 뒤로도 걷습니다.
/// 출발할 때 가속하고 키를 떼면 감속합니다.
/// 방향을 틀면 몸이 빠르게 따라 돌고, 달리다 반대쪽으로 꺾으면 급반전합니다:
/// 가던 쪽으로 미끄러져 선 뒤, 새 방향으로 돌아 박차고 나갑니다.
/// Space로 점프합니다. 길게 누르면 높이 뛰고, 발판을 벗어난 직후와 착지 직전의 입력도 받아 줍니다.
/// C로 슬라이딩합니다(짧은 회피): 누른 방향으로 돌아 낮게 미끄러진 뒤 일어섭니다. 그동안 충돌 높이가 낮아집니다.
/// Shift를 누르고 움직이면 달립니다(빠르게, 스태미나를 씀). 스태미나가 떨어지면 Shift를 다시 누를 때까지 보통 속도.
/// 총을 쏘면 전력질주가 풀리고, 사격을 마친 뒤에도 Shift를 누르고 있으면 다시 달립니다.
/// 지렁이에 올라타 있는 동안(riding)은 WormRider가 위치를 정하므로 여기서는 움직이지 않습니다.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class SimplePlayerMover : MonoBehaviour
{
    public PlayerOrbitCamera orbitCamera;
    public float moveSpeed = 7f;   // 임시 값. 달리기가 느긋해 보여 5.8에서 올림. 7은 달리기 · 출발 · 정지 클립을 만든 최고 속도 (docs/CHARACTER_C.md)
    /// <summary>이동 속도 배율. 줌 중 걷기처럼 잠깐 느리게 할 때 다른 스크립트가 바꿈 (1 = 보통)</summary>
    [HideInInspector] public float SpeedScale = 1f;

    [Header("달리기 (Shift, 임시 값)")]
    [Tooltip("달리기 속도 (m/s)")]
    public float sprintSpeed = 9.5f;
    [Tooltip("보통 속도에서 달리기 속도까지 붙는 가속 (m/s²)")]
    public float sprintAccel = 12f;
    [Tooltip("달리는 동안 1초에 쓰는 스태미나")]
    public float sprintCost = 15f;
    [Tooltip("매우 어려움에서 달리기가 초당 쓰는 스태미나")]
    public float sprintCostVeryHard = 18f;
    /// <summary>지금 Shift로 달리는 중</summary>
    public bool Sprinting { get; private set; }
    bool _sprintSpent; // 스태미나가 떨어짐: Shift를 뗐다 다시 눌러야 달림
    /// <summary>지렁이에 올라타 있음 (WormRider가 켬). 이동 코드는 쉼</summary>
    [System.NonSerialized] public bool riding;
    /// <summary>그래플링훅에 끌려가는 중 (GrapplingHook이 켜고 끔)</summary>
    [System.NonSerialized] public bool grappling;
    [Tooltip("몸이 도는 최대 속도 (도/초)")]
    public float turnSpeed = 720f;
    [Tooltip("돌기 시작하고 끝낼 때의 부드러움 (초). 클수록 느긋하게 돎")]
    public float turnSmoothTime = 0.05f;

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
    public float accelTime = 0.6f;     // 임시 값 (이동 리듬, 이전 1)
    [Tooltip("이동 키를 뗐을 때 감속 (m/s²)")]
    public float stopDecel = 14f;      // 정지는 이동 리듬 이전 그대로 (2026-12-15 사용자 결정)

    // 급반전. 급반전 클립이 아래 감속 · 가속 값에 맞춰 만들어져 있습니다.
    [Header("급반전")]
    [Tooltip("가던 방향에서 이 각도보다 크게 꺾으면 급반전")]
    public float reverseAngle = 130f;
    [Tooltip("급반전 최소 속도 (m/s). 이보다 느리게 달리고 있었으면 급반전 없이 그냥 돎")]
    public float reverseMinSpeed = 3.5f;
    [Tooltip("급반전 때 미끄러지며 서는 감속 (m/s²)")]
    public float reverseDecel = 30f;   // 임시 값 (이동 리듬, 이전 21)
    [Tooltip("돌아선 뒤 박차고 나가는 가속 (m/s²)")]
    public float launchAccel = 24f;    // 임시 값 (이동 리듬, 이전 15)
    [Tooltip("돌아선 뒤 웅크린 채 멈춰 있다가 박차고 나가기까지 (초)")]
    public float reversePause = 0.07f; // 임시 값 (이동 리듬)

    // 슬라이딩 (모두 임시 값). 슬라이딩 클립은 slideTime · standTime의 진행 비율로 재생하므로 값을 바꿔도 따라옵니다.
    [Header("슬라이딩 (C 키)")]
    [Tooltip("낮게 미끄러지는 시간 (초)")]
    public float slideTime = 0.6f;
    [Tooltip("미끄러짐의 가장 빠른 속도 (m/s)")]
    public float slideSpeed = 14.4f;
    [Tooltip("지금 속도에서 slideSpeed까지 붙는 시간 (초)")]
    public float slideKickTime = 0.1f;
    [Tooltip("미끄러짐이 끝날 때의 속도 (m/s). slideSpeed에서 고르게 줄어듦")]
    public float slideEndSpeed = 7.2f;
    [Tooltip("멈춰 서며 일어서는 시간 (초)")]
    public float standTime = 0.4f;
    [Tooltip("이동 키를 누른 채 일어서며 달려 나가는 시간 (초)")]
    public float standRunTime = 0.35f;
    [Tooltip("다 일어선 뒤(점프로 끊었으면 끊은 뒤) 다시 쓸 수 있을 때까지 (초)")]
    public float slideCooldown = 0.2f;
    [Tooltip("슬라이딩을 시작하고 이만큼(초) 동안은 피해를 안 받음")]
    public float slideInvincible = 0.2f;
    [Tooltip("미끄러지는 동안의 충돌 높이 (m). 반지름의 두 배보다 낮아지지 않음")]
    public float slideHeight = 1f;
    [Tooltip("슬라이딩 방향으로 몸이 도는 속도 (도/초)")]
    public float slideTurnSpeed = 1800f;

    /// <summary>이동 키를 누르고 있는지</summary>
    public bool Pushing { get; private set; }
    /// <summary>우클릭으로 조준하는 중인지</summary>
    public bool Aiming => orbitCamera != null && orbitCamera.IsZooming && !inputLocked && !Down;
    /// <summary>두 손 조준 자세를 쓰는 중인지 (조준 중이고 공중 · 급반전 · 슬라이딩이 아님). 몸은 조준하는 쪽을 봄</summary>
    public bool AimStance => Aiming && !Airborne && !Sliding && _dodgeTime < 0f;
    /// <summary>내려는 속도 (m/s). 벽에 막혀 실제로 못 움직여도 값이 있음</summary>
    public float Speed => _speed;
    /// <summary>이동 방향이 아니라 조준 방향을 바라보는 중인지. 우클릭 조준 중에만 참
    /// (쏘기만 할 때는 몸 방향이 바뀌지 않음. CCharacterAnim이 읽음)</summary>
    public bool Strafing => AimStance;
    /// <summary>스킬 연출(BeamSkill) 중: 이동 · 점프 · 슬라이딩 입력을 받지 않음. 몸 방향도 스킬이 정함</summary>
    [System.NonSerialized] public bool inputLocked;
    /// <summary>체력이 다해 쓰러졌는지 (PlayerVitals). 쓰러지면 조작을 받지 않음</summary>
    public bool Dead => _vitals && _vitals.IsDead;
    /// <summary>큰 공격을 맞고 날아가거나 일어나는 중. 조작을 받지 않음</summary>
    public bool Knocked => _vitals && _vitals.Knocked;
    /// <summary>쓰러졌거나 날아가서 아직 못 일어남</summary>
    public bool Down => Dead || Knocked;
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
    PlayerVitals _vitals;
    PlayerGun _gun; // 플레이를 시작할 때 PlayerGun이 스스로 붙음
    float _verticalVelocity;
    Vector3 _shove;

    /// <summary>지렁이에서 내려올 때: 이 속도로 튀어 나감 (공중에서 시작)</summary>
    public void Launch(Vector3 velocity, float keepFacing = 0f)
    {
        _keepFacing = keepFacing > 0f;
        _keepFacingUntil = Time.time + keepFacing;
        Vector3 flat = new Vector3(velocity.x, 0f, velocity.z);
        _speed = flat.magnitude;
        if (_speed > 0.01f) _moveDir = flat / _speed;
        _airEntrySpeed = _speed;
        _verticalVelocity = velocity.y;
        _jumping = true;
        _jumpCutDone = true;
        Airborne = true;
        _groundedAt = -10f;
    }

    /// <summary>다음 이동에 더해 밀어냄 (m, 수평). 움직이는 보스의 몸이 플레이어를 밀 때 씀</summary>
    public void Shove(Vector3 offset)
    {
        if (BeamSkill.AnyActive) return;   // 마법 빔을 쓰는 동안은 밀리지 않음
        offset.y = 0f;
        _shove += offset;
    }
    bool _keepFacing;        // 보던 쪽을 본 채 뒤로 날아감 (지렁이에서 뛰어내림)
    float _keepFacingUntil;
    float _speed;
    Vector3 _moveDir;
    float _turnVelocity; // 몸이 지금 도는 속도 (도/초)
    bool _launching;     // 급반전 후 박차고 나가는 중
    float _launchHold;   // 박차기 전에 멈춰 있을 남은 시간 (초)
    float _pushedSpeed, _pushedAt = -1f;   // 마지막으로 이동 키를 누르고 달릴 때의 속도와 시각
    bool _jumping, _jumpCutDone;
    float _groundedAt, _jumpPressedAt = -1f;
    float _airEntrySpeed;

    float _dodgeTime = -1f;   // 슬라이딩을 시작한 뒤의 시간 (-1이면 슬라이딩 중이 아님)
    bool _rising;
    float _dodgeFrom;         // 슬라이딩에 들어갈 때 그 방향으로 가고 있던 속도
    float _dodgeReadyAt;
    float _standHeight;
    Vector3 _standCenter;
    readonly Collider[] _overhead = new Collider[32]; // 보스 마디가 여럿 겹쳐도 진짜 천장을 놓치지 않게 넉넉히

    void Awake()
    {
        _cc = GetComponent<CharacterController>();
        _vitals = PlayerVitals.Of(this);
        _standHeight = _cc.height;
        _standCenter = _cc.center;
        if (!TryGetComponent(out ToonLook _)) gameObject.AddComponent<ToonLook>();
    }

    void Update()
    {
        JustTurned = false;
        Sprinting = false;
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
            _shove = Vector3.zero;
            return;
        }
        if (Knocked)
        {
            FlyKnocked();
            return;
        }
        _knockDone = 0f;

        if (riding)
        {
            EndDodge();
            _speed = _verticalVelocity = 0f;
            _turnVelocity = 0f;
            Sliding = _launching = Airborne = _jumping = Sprinting = false;
            Pushing = false;
            _shove = Vector3.zero;
            _jumpPressedAt = -1f;
            return;
        }

        // 그래플링훅에 끌려가는 동안: 일반 이동은 멈추고 GrapplingHook이 직접 움직임
        if (grappling)
        {
            EndDodge();
            _speed = _verticalVelocity = 0f;
            _turnVelocity = 0f;
            Sliding = _launching = _jumping = Sprinting = false;
            Airborne = true;
            Pushing = false;
            _shove = Vector3.zero;
            _jumpPressedAt = -1f;
            return;
        }

        var kb = inputLocked || Dead ? null : Keyboard.current;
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
        // 락온 중에도 몸은 이동 방향을 따라 돌고, 멈추면 마지막 방향을 유지함. 공격(조준)해도 그대로
        // (락온 기준 이동 방향은 PlayerOrbitCamera.PlanarForward가 줌)

        bool grounded = _cc.isGrounded && _verticalVelocity <= 0f;
        if (grounded) _groundedAt = Time.time;
        if (kb != null && kb.spaceKey.wasPressedThisFrame)
        {
            // 스태미나가 다 떨어지면 점프하지 못함
            if (_vitals && !_vitals.CanJump) { _vitals.DenyJump(); _jumpPressedAt = -1f; }
            else _jumpPressedAt = Time.time;
        }
        if (_jumpPressedAt >= 0f && Time.time - _jumpPressedAt <= jumpBuffer && !_jumping && (!_vitals || _vitals.CanJump)
            && Time.time - _groundedAt <= coyoteTime && (!Dodging || HasHeadroom())) Jump();
        // 작은 턱에서 한두 프레임 뜨는 것은 공중으로 치지 않음
        Airborne = _jumping || Time.time - _groundedAt > 0.1f;
        if (Airborne) LeaveDodge(); // 공중에서는 슬라이딩하지 않음 (발판에서 미끄러져 떨어지면 끝남)
        if (Airborne && !JustJumped && _airEntrySpeed < 0f) _airEntrySpeed = _speed;

        if (kb != null && kb.cKey.wasPressedThisFrame && !Airborne && _dodgeTime < 0f && Time.time >= _dodgeReadyAt
            && _vitals.TrySpendSlide()) // 스태미나가 모자라면 나가지 않음
            StartDodge(wanted);

        if (Airborne) Fly(wanted);
        else if (_dodgeTime >= 0f) Dodge(wanted);
        else
        {
            // 달리다 반대쪽으로 꺾음. 키를 바꾸는 짧은 틈에는 속도가 줄어드니, 직전에 달리던 속도로 판단
            float ran = Time.time - _pushedAt < 0.2f ? Mathf.Max(_pushedSpeed, _speed) : _speed;
            if (!Sliding && !Aiming && Pushing && ran >= reverseMinSpeed && _speed > 1f
                && Vector3.Angle(transform.forward, wanted) > reverseAngle)
            {
                Sliding = true;
                Sfx.Play("Player_Skid");
                _launching = false;
                _turnVelocity = 0f;
                _moveDir = transform.forward;
                ReverseTo = wanted.normalized;
            }
            if (Sliding) Slide(wanted);
            else if (Aiming)
            {
                Sprinting = false;
                Strafe(wanted);
            }
            else
            {
                // 달리기: Shift를 누르고 움직이는 동안 스태미나를 쓰며 빠르게. 조준 · 사격 · 느린 걸음 중에는 안 됨
                if (!_gun) TryGetComponent(out _gun);
                bool shift = kb != null && (kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed);
                if (!shift) _sprintSpent = false;
                Sprinting = shift && !_sprintSpent && Pushing && !Aiming && !(_gun && _gun.Shooting)
                    && SpeedScale >= 1f && _vitals != null;
                if (Sprinting && !_vitals.DrainStamina((Difficulty.VeryHard ? sprintCostVeryHard : sprintCost) * Time.deltaTime))
                {
                    Sprinting = false;
                    _sprintSpent = true;
                }
                Run(wanted);
            }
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
        _cc.Move(move * Time.deltaTime + _shove);
        _shove = Vector3.zero;

        // 착지는 같은 프레임에 알림
        if (Airborne && _verticalVelocity <= 0f && _cc.isGrounded)
        {
            Sfx.Play("Player_Land", Mathf.InverseLerp(1.5f, 10f, -_verticalVelocity));   // 세게 떨어질수록 크게
            Airborne = _jumping = _keepFacing = false;
            _airEntrySpeed = -1f;
            _groundedAt = Time.time;
            _verticalVelocity = -1f;
        }
    }

    // ---------------- 날아감 ----------------

    // KnockAway 클립에서 몸이 뒤로 간 거리 (모델 단위, 30분의 1초마다). build_knock.py KNOCK의 첫 열과 같아야 발과 바닥이 맞음
    static readonly float[] KnockPath =
    {
        0f, 0.13f, 0.28f, 0.44f, 0.60f, 0.76f, 0.91f, 1.06f, 1.20f, 1.33f, 1.46f, 1.58f, 1.70f, 1.81f, 1.91f,
        2.00f, 2.07f, 2.13f, 2.18f, 2.22f, 2.25f, 2.27f, 2.28f,
    };
    const float ModelToMetres = 1.8f / 1.22f; // 게임 키 ÷ 모델 키
    const float KnockTurnSpeed = 1440f;       // 맞은 쪽을 보고 도는 속도 (도/초)

    float _knockDone; // 지금까지 날아간 거리 (m)

    static float KnockTravel(float seconds)
    {
        float at = Mathf.Clamp(seconds * 30f, 0f, KnockPath.Length - 1);
        int i = Mathf.Min((int)at, KnockPath.Length - 2);
        return Mathf.Lerp(KnockPath[i], KnockPath[i + 1], at - i) * ModelToMetres;
    }

    // 조작 없이 맞은 쪽을 본 채 클립의 거리만큼 뒤로 밀려남. 벽에는 막히고, 공중이면 떨어짐
    void FlyKnocked()
    {
        EndDodge();
        Sliding = _launching = _jumping = Airborne = Pushing = false;
        _jumpPressedAt = _airEntrySpeed = -1f;
        _speed = _turnVelocity = 0f;

        Vector3 away = _vitals.KnockDirection;
        transform.rotation = Quaternion.RotateTowards(transform.rotation,
            Quaternion.LookRotation(-away, Vector3.up), KnockTurnSpeed * Time.deltaTime);
        _moveDir = transform.forward;

        float travel = KnockTravel(_vitals.KnockClock);
        Vector3 move = away * Mathf.Max(0f, travel - _knockDone);
        _knockDone = travel;

        if (_cc.isGrounded && _verticalVelocity <= 0f)
        {
            _groundedAt = Time.time;
            _verticalVelocity = -1f;
        }
        else _verticalVelocity = Mathf.Max(_verticalVelocity - FallGravity * Time.deltaTime, -maxFallSpeed);
        move.y = _verticalVelocity * Time.deltaTime;
        _cc.Move(move + _shove);
        _shove = Vector3.zero;
    }

    // ---------------- 슬라이딩 ----------------

    void StartDodge(Vector3 wanted)
    {
        _dodgeTime = 0f;
        _rising = false;
        JustDodged = true;
        Sfx.Play("Player_Dodge");
        Sfx.Play("Player_Slide");
        if (_vitals) _vitals.GrantSafe(slideInvincible);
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
        if (!_rising) Sfx.Stop("Player_Slide", 0.08f);   // 점프 등으로 끊기면 끌리는 소리도 끊음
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
    // 보스 몸은 막지 않고 밀어내기만 하므로 머리 위에 있어도 일어섬 (보스 밑으로 미끄러지면 슬라이딩이 끝나지 않던 문제).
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
        {
            Collider c = _overhead[i];
            if (c.transform.IsChildOf(transform)) continue;
            if (Physics.GetIgnoreCollision(c, _cc)) continue; // 보스 몸처럼 플레이어를 막지 않는 것은 천장이 아님
            return false;
        }
        return true;
    }

    void Jump()
    {
        LeaveDodge();
        _jumping = true;
        _jumpCutDone = false;
        JustJumped = true;
        Sfx.Play("Player_Jump");
        Sliding = _launching = false;
        _verticalVelocity = JumpVelocity;
        if (_vitals) _vitals.SpendJump();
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

        if (_keepFacing && (!Pushing || Time.time < _keepFacingUntil)) return;
        _keepFacing = false;
        if (_speed > 0.5f && !inputLocked) Turn(_moveDir);
    }

    void Turn(Vector3 direction)
    {
        Quaternion look = Quaternion.LookRotation(direction, Vector3.up);
        transform.rotation = Quaternion.RotateTowards(transform.rotation, look, turnSpeed * Time.deltaTime);
    }

    /// <summary>평소: 몸을 누른 방향으로 빠르게 돌리고, 몸이 향한 쪽으로 움직임</summary>
    void Run(Vector3 wanted)
    {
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
        ChangeSpeed(Pushing ? (Sprinting ? sprintSpeed : moveSpeed) * SpeedScale * Mathf.Min(1f, wanted.magnitude) : 0f);
    }

    /// <summary>조준 중: 몸은 조준하는 쪽(락온이면 보스, 아니면 카메라가 보는 쪽)으로 돌고, 누른 방향으로 움직임</summary>
    void Strafe(Vector3 wanted)
    {
        Vector3 aim = orbitCamera.PlanarForward;
        if (Time.deltaTime > 0f && aim.sqrMagnitude > 0.001f)
        {
            float aimYaw = Mathf.Atan2(aim.x, aim.z) * Mathf.Rad2Deg;
            float yaw = Mathf.SmoothDampAngle(transform.eulerAngles.y, aimYaw, ref _turnVelocity,
                turnSmoothTime, turnSpeed);
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        }
        _launching = false;
        if (Pushing)
        {
            // 멈춰 있다가는 바로 그쪽으로, 가던 중에는 방향을 돌려 감
            _moveDir = _speed < 0.1f
                ? wanted.normalized
                : Vector3.RotateTowards(_moveDir, wanted.normalized, turnSpeed * Mathf.Deg2Rad * Time.deltaTime, 0f);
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
        _launchHold = _launching ? reversePause : 0f;
    }

    void ChangeSpeed(float target)
    {
        float dt = Time.deltaTime;
        if (_launchHold > 0f) // 급반전 뒤 웅크린 채 잠깐 멈춤
        {
            float held = Mathf.Min(_launchHold, dt);
            _launchHold -= held;
            if (_launching && Pushing) { dt -= held; if (dt <= 0f) { _speed = 0f; return; } }
            else _launchHold = 0f;
        }
        if (Pushing && _speed < target)
            _speed = Mathf.Min(target, _launching ? _speed + launchAccel * dt
                : _speed >= moveSpeed - 0.01f ? _speed + sprintAccel * dt // 보통 속도 위로는 달리기 가속
                : SpeedUp(_speed, dt));
        else _speed = Mathf.MoveTowards(_speed, target, stopDecel * dt);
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
