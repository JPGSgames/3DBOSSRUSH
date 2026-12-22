using UnityEngine;

/// <summary>
/// 신호를 받으면 움직이는 기믹의 공통 부모 (문, 떨어지는 발판 …). 표적(ShootTarget)의 receivers에 넣어 연결합니다.
/// </summary>
public abstract class GimmickReceiver : MonoBehaviour
{
    /// <summary>켜짐(true) · 꺼짐(false) 신호. 한 번만 작동하는 기믹은 꺼짐을 무시하면 됩니다</summary>
    public abstract void SetOn(bool on);
}
