using UnityEngine;

/// <summary>
/// 켜진 동안 처음 자리와 travel만큼 떨어진 자리를 오가는 발판. 꺼지면 그 자리에 멈춥니다. 위에 선 플레이어는 같이 움직입니다.
/// 플레이어보다 먼저 움직여야 해서 실행 순서를 앞당깁니다. 수치는 임시 값입니다.
/// </summary>
[DefaultExecutionOrder(-50)]
public class MovingPlatform : GimmickReceiver
{
    public Vector3 travel = new Vector3(12f, 0f, 0f);
    [Tooltip("이동 속도 (m/s)")]
    public float speed = 3f;

    Vector3 _start;
    float _distance; // 오간 거리 누적
    bool _moving;
    Collider _collider;
    CharacterController _player;

    void Start()
    {
        _start = transform.position;
        _collider = GetComponent<Collider>();
        var mover = FindFirstObjectByType<SimplePlayerMover>();
        if (mover != null) _player = mover.GetComponent<CharacterController>();
    }

    public override void SetOn(bool on) => _moving = on;

    void Update()
    {
        float length = travel.magnitude;
        if (!_moving || length < 0.01f || Time.deltaTime <= 0f) return;

        bool riding = PlayerOnTop();
        _distance += speed * Time.deltaTime;
        Vector3 next = _start + travel * (Mathf.PingPong(_distance, length) / length);
        Vector3 delta = next - transform.position;
        transform.position = next;
        if (riding) _player.transform.position += delta;
        Physics.SyncTransforms();
    }

    bool PlayerOnTop()
    {
        if (_player == null || !_player.enabled || _collider == null) return false;
        Bounds b = _collider.bounds;
        Vector3 p = _player.transform.position;
        float feet = _player.bounds.min.y;
        return p.x > b.min.x - 0.3f && p.x < b.max.x + 0.3f && p.z > b.min.z - 0.3f && p.z < b.max.z + 0.3f
               && feet > b.max.y - 0.2f && feet < b.max.y + 0.25f;
    }
}
