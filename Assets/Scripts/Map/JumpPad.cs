using UnityEngine;

/// <summary>밟으면 height(m)까지 튀어 오르는 발판. 달리던 수평 속도는 그대로입니다. 수치는 임시 값입니다.</summary>
public class JumpPad : MonoBehaviour
{
    [Tooltip("튀어 오르는 높이 (m)")]
    public float height = 6.5f;

    SimplePlayerMover _mover;
    CharacterController _cc;
    Collider _collider;
    float _readyAt;

    void Start()
    {
        _collider = GetComponent<Collider>();
        _mover = FindFirstObjectByType<SimplePlayerMover>();
        if (_mover != null) _cc = _mover.GetComponent<CharacterController>();
    }

    void Update()
    {
        if (_cc == null || _collider == null || !_cc.enabled || Time.time < _readyAt) return;
        Bounds b = _collider.bounds;
        Vector3 p = _mover.transform.position;
        float feet = _cc.bounds.min.y;
        if (p.x < b.min.x || p.x > b.max.x || p.z < b.min.z || p.z > b.max.z) return;
        if (feet < b.min.y - 0.1f || feet > b.max.y + 0.2f) return;

        _readyAt = Time.time + 0.3f;
        Vector3 velocity = _cc.velocity;
        velocity.y = Mathf.Sqrt(2f * _mover.RiseGravity * height);
        _mover.Launch(velocity);
        Sfx.At("Hit_Deflect", p);
    }
}
