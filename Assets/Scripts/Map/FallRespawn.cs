using UnityEngine;

/// <summary>
/// 아래로 떨어지면(killY보다 낮아지면) 플레이어를 spawn 자리로 되돌립니다. 기믹 테스트 맵용입니다.
/// </summary>
public class FallRespawn : MonoBehaviour
{
    [Tooltip("되돌아갈 자리 (발 위치)")]
    public Transform spawn;
    [Tooltip("플레이어가 이 높이보다 낮아지면 되돌림")]
    public float killY = -12f;

    SimplePlayerMover _mover;
    CharacterController _cc;

    void Start()
    {
        _mover = FindFirstObjectByType<SimplePlayerMover>();
        if (_mover != null) _cc = _mover.GetComponent<CharacterController>();
    }

    void LateUpdate()
    {
        if (_mover == null || _cc == null || spawn == null) return;
        if (_mover.transform.position.y > killY) return;

        // CharacterController가 켜져 있으면 위치를 바로 못 옮기므로 잠깐 끔
        _cc.enabled = false;
        _mover.transform.position = spawn.position + Vector3.up * 1.1f;
        _cc.enabled = true;
        Physics.SyncTransforms();
        _mover.Launch(Vector3.zero);
    }
}
