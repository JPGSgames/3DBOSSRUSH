using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 카메라 프리뷰 테스트용 간단한 플레이어 이동 (WASD, 카메라 기준 방향).
/// 락온 중에는 보스를 바라본 채로 이동합니다.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class SimplePlayerMover : MonoBehaviour
{
    public PlayerOrbitCamera orbitCamera;
    public float moveSpeed = 5f;
    public float turnSpeed = 720f;
    public float gravity = -20f;

    CharacterController _cc;
    float _verticalVelocity;

    Vector3 _attackDir;
    float _attackFaceUntil;

    void Awake()
    {
        _cc = GetComponent<CharacterController>();
        if (!TryGetComponent(out PlayerWandAttack _)) gameObject.AddComponent<PlayerWandAttack>();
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
        if (GameMenu.IsOpen) return;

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
        Vector3 move = (fwd * input.y + right * input.x) * moveSpeed;

        // 락온 중에는 항상 보스를 바라봄 (스트레이프 이동), 아니면 이동 방향을 바라봄
        Vector3 faceDir = move;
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
}
