using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 카메라 프리뷰 테스트용 간단한 플레이어 이동 (WASD, 카메라 기준 방향).
/// 락온 중에는 보스를 바라본 채로 이동합니다.
/// 출발할 때 가속하고 키를 떼면 감속합니다. 방향 전환은 바로 됩니다.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class SimplePlayerMover : MonoBehaviour
{
    public PlayerOrbitCamera orbitCamera;
    public float moveSpeed = 5f;
    public float turnSpeed = 720f;
    public float gravity = -20f;

    // 캐릭터 C의 출발 · 정지 클립이 아래 세 값에 맞춰 만들어져 있습니다. (docs/CHARACTER_C.md)
    [Tooltip("출발 가속 곡선: 처음엔 세게, 점점 약하게 올라가 accelTime초에 이 속도에 닿는 곡선. moveSpeed에서 멈춤")]
    public float accelCurveSpeed = 7f;
    public float accelTime = 1f;
    [Tooltip("이동 키를 뗐을 때 감속 (m/s²)")]
    public float stopDecel = 14f;

    /// <summary>이동 키를 누르고 있는지</summary>
    public bool Pushing { get; private set; }
    /// <summary>내려는 속도 (m/s). 벽에 막혀 실제로 못 움직여도 값이 있음</summary>
    public float Speed => _speed;
    /// <summary>이동 방향이 아니라 다른 곳(락온 대상, 조준 방향)을 바라보는지</summary>
    public bool Strafing { get; private set; }

    CharacterController _cc;
    float _verticalVelocity;
    float _speed;
    Vector3 _moveDir;

    Vector3 _attackDir;
    float _attackFaceUntil;

    void Awake()
    {
        _cc = GetComponent<CharacterController>();
        if (!TryGetComponent(out SteppedRotationVisual _)) gameObject.AddComponent<SteppedRotationVisual>();
        if (!TryGetComponent(out ToonLook _)) gameObject.AddComponent<ToonLook>();
    }

    /// <summary>공격하는 동안 잠깐 조준 방향을 바라보게 함</summary>
    public void Face(Vector3 direction, float duration)
    {
        _attackDir = direction;
        _attackFaceUntil = Time.time + duration;
        transform.rotation = Quaternion.LookRotation(direction, Vector3.up);
    }

    void Update()
    {
        if (GameMenu.IsOpen)
        {
            _speed = 0f; // 메뉴를 닫거나 저장을 불러온 뒤 미끄러지지 않게
            Pushing = false;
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
        if (Pushing)
        {
            _moveDir = wanted.normalized;
            float target = moveSpeed * Mathf.Min(1f, wanted.magnitude);
            _speed = _speed < target ? Mathf.Min(target, SpeedUp(_speed, Time.deltaTime)) : target;
        }
        else _speed = Mathf.MoveTowards(_speed, 0f, stopDecel * Time.deltaTime);
        Vector3 move = _moveDir * _speed;

        // 락온 중에는 항상 보스를 바라봄 (스트레이프 이동), 아니면 이동 방향을 바라봄
        Vector3 faceDir = move;
        Strafing = (orbitCamera && orbitCamera.LockTarget != null) || Time.time < _attackFaceUntil;
        if (orbitCamera && orbitCamera.LockTarget != null)
        {
            faceDir = orbitCamera.LockTarget.transform.position - transform.position;
            faceDir.y = 0f;
        }
        if (Time.time < _attackFaceUntil) faceDir = _attackDir;
        if (faceDir.sqrMagnitude > 0.001f)
        {
            Quaternion look = Quaternion.LookRotation(faceDir.normalized, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, look, turnSpeed * Time.deltaTime);
        }

        _verticalVelocity = _cc.isGrounded ? -1f : _verticalVelocity + gravity * Time.deltaTime;
        move.y = _verticalVelocity;
        _cc.Move(move * Time.deltaTime);
    }

    /// <summary>가속 곡선 위에서 지금 속도로부터 dt초 뒤의 속도</summary>
    float SpeedUp(float speed, float dt)
    {
        float top = Mathf.Max(accelCurveSpeed, moveSpeed);
        float rest = Mathf.Max(0f, Mathf.Sqrt(Mathf.Max(0f, 1f - speed / top)) - dt / accelTime);
        return top * (1f - rest * rest);
    }
}
