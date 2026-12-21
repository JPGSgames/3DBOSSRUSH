using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 그래플링훅을 걸 수 있는 정해진 지점 (페르소나 5의 갈고리 지점처럼).
/// 이 오브젝트의 위치가 갈고리가 걸리는 자리이고, landing(없으면 이 오브젝트 자리)이 플레이어가 도착해 서는 자리(발 위치)입니다.
/// 맵에는 이 컴포넌트가 달린 빈 오브젝트(또는 고리 모양)만 놓으면 되고, 플레이어가 그쪽을 보고 G를 누르면 날아갑니다 (GrapplingHook).
/// </summary>
public class GrapplePoint : MonoBehaviour
{
    [Tooltip("도착해 설 자리(발 위치). 비워 두면 이 오브젝트의 위치")]
    public Transform landing;
    [Tooltip("이 지점만 따로 거리 제한을 두고 싶을 때 (m). 0이면 GrapplingHook의 range")]
    public float range = 0f;

    public static readonly List<GrapplePoint> All = new List<GrapplePoint>();

    public Vector3 Anchor => transform.position;
    public Vector3 LandingFeet => landing ? landing.position : transform.position;

    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    void OnDrawGizmos()
    {
        Gizmos.color = new Color(0.2f, 0.9f, 1f, 0.9f);
        Gizmos.DrawWireSphere(transform.position, 0.5f);
        Gizmos.DrawLine(transform.position, LandingFeet);
        Gizmos.DrawWireCube(LandingFeet + Vector3.up, new Vector3(0.6f, 2f, 0.6f));
    }
}
