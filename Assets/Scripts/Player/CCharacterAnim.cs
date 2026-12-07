using UnityEngine;

/// <summary>
/// 캐릭터 C의 애니메이션. 플레이어의 지면 속도에 따라 대기(Idle)와 달리기(GunRun)를 바꾸고,
/// 달리기는 실제 속도에 맞춰 재생해 발이 덜 미끄러지게 합니다.
/// 출발 · 정지 · 점프 · 급반전 클립은 아직 연결하지 않았습니다. (docs/CHARACTER_C.md)
/// </summary>
[RequireComponent(typeof(Animator))]
public class CCharacterAnim : MonoBehaviour
{
    [Tooltip("GunRun 클립이 만들어진 속도 (m/s, 키 1.8 m 기준)")]
    public float runClipSpeed = 5.9f;

    static readonly int RunSpeed = Animator.StringToHash("RunSpeed");

    Animator _animator;
    CharacterController _body;
    bool _running;

    void Start()
    {
        _animator = GetComponent<Animator>();
        _body = GetComponentInParent<CharacterController>();
    }

    void Update()
    {
        if (_body == null) return;

        Vector3 velocity = _body.velocity;
        velocity.y = 0f;
        float speed = velocity.magnitude;
        _animator.SetFloat(RunSpeed, Mathf.Clamp(speed / runClipSpeed, 0.5f, 2f));

        // 시작과 멈춤의 기준 속도를 다르게 두어 경계에서 깜빡이지 않게 함
        bool running = speed > (_running ? 0.4f : 0.6f);
        if (running == _running) return;
        _running = running;
        _animator.CrossFadeInFixedTime(running ? "Run" : "Idle", running ? 0.17f : 0.25f, 0);
    }
}
