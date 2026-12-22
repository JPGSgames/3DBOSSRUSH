using UnityEngine;

/// <summary>
/// 지렁이 보스의 겉모습을 인스펙터에서 고름: 지금 모델(기본) / 이전 모델.
/// 두 모델 모두 프리팹 안에 있고, 고르지 않은 쪽은 꺼져 있습니다. 뼈대가 같아서 판정 · 공격 · 올라타기는 어느 쪽이든 같습니다.
/// 이전 모델에는 가시 뼈가 없어서 가시가 따로 움직이지 않습니다(WormSpikes가 스스로 꺼짐).
/// 플레이가 시작될 때 한 번 정해지므로, 플레이 중에는 바꿀 수 없습니다.
/// </summary>
[RequireComponent(typeof(WormBoss))]
[DefaultExecutionOrder(-20)] // WormBoss(-10)가 뼈를 찾기 전에 모델을 정함
public class WormModel : MonoBehaviour
{
    public enum Look
    {
        [InspectorName("현재 모델 (디테일)")] Detailed,
        [InspectorName("이전 모델")] Original,
    }

    [Tooltip("보스의 겉모습. 플레이를 시작하기 전에 고릅니다")]
    public Look look = Look.Detailed;
    [Tooltip("현재 모델 (WormBossDetail.fbx)")]
    public Transform detailed;
    [Tooltip("이전 모델 (WormBoss.fbx)")]
    public Transform original;

    /// <summary>고른 모델</summary>
    public Transform Chosen => look == Look.Original ? original : detailed;
    /// <summary>고르지 않은 모델</summary>
    public Transform Other => look == Look.Original ? detailed : original;

    void Awake()
    {
        if (!Chosen) return;    // 비어 있으면 WormBoss에 적힌 모델 그대로
        Chosen.gameObject.SetActive(true);
        if (Other) Other.gameObject.SetActive(false);
        GetComponent<WormBoss>().model = Chosen;
    }
}
