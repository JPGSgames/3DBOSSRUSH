using UnityEngine;

/// <summary>
/// 켜지면 openOffset만큼 미끄러져 열리고, 꺼지면 닫히는 문. 닫히는 자리에 플레이어가 있으면 비킬 때까지 멈춥니다.
/// 수치는 임시 값입니다.
/// </summary>
public class GimmickDoor : GimmickReceiver
{
    public Vector3 openOffset = new Vector3(0f, 4f, 0f);
    [Tooltip("다 열리거나 닫히는 데 걸리는 시간 (초)")]
    public float openTime = 0.8f;

    Vector3 _closed;
    Bounds _closedBounds;
    float _t; // 0 = 닫힘, 1 = 열림
    bool _open;

    void Awake()
    {
        _closed = transform.position;
        var r = GetComponent<Renderer>();
        _closedBounds = r ? r.bounds : new Bounds(_closed, Vector3.one);
    }

    public override void SetOn(bool on) => _open = on;

    void Update()
    {
        float next = Mathf.MoveTowards(_t, _open ? 1f : 0f, Time.deltaTime / Mathf.Max(0.01f, openTime));
        if (next == _t || (!_open && PlayerIn(next))) return;
        _t = next;
        transform.position = _closed + openOffset * Mathf.SmoothStep(0f, 1f, _t);
    }

    bool PlayerIn(float t)
    {
        Vector3 center = _closedBounds.center + openOffset * Mathf.SmoothStep(0f, 1f, t);
        foreach (var c in Physics.OverlapBox(center, _closedBounds.extents))
            if (c.GetComponentInParent<SimplePlayerMover>() != null) return true;
        return false;
    }
}
