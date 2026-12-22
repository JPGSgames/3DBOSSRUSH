using UnityEngine;

/// <summary>
/// 작동하면(밧줄이 끊기면) 아래로 dropHeight만큼 떨어져 멈추는 발판. 물리(Rigidbody) 대신 직접 움직여 늘 같은 자리에 놓입니다.
/// 수치는 임시 값입니다.
/// </summary>
public class DropPlatform : GimmickReceiver
{
    [Tooltip("떨어지는 높이 (m)")]
    public float dropHeight = 6f;
    [Tooltip("떨어지는 가속도 (m/s²)")]
    public float gravity = 30f;

    float _speed, _fallen;
    bool _falling;

    public override void SetOn(bool on)
    {
        if (on) _falling = true; // 한 번 끊어진 밧줄은 되돌리지 않음
    }

    void Update()
    {
        if (!_falling) return;
        _speed += gravity * Time.deltaTime;
        float step = Mathf.Min(_speed * Time.deltaTime, dropHeight - _fallen);
        _fallen += step;
        transform.position += Vector3.down * step;
        if (_fallen >= dropHeight) _falling = false;
    }
}
