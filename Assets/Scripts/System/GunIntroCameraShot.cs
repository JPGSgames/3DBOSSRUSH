using UnityEngine;

/// <summary>
/// 총 컷신(GunIntroCutscene)의 카메라 연출을 씬에서 직접 정합니다.
/// 1) 총 회전 구간: 자식 카메라 "Start" → "End" 사이를 Move 곡선대로 이동
/// 2) Cut Frame이 되면 "Face" 카메라로 바로 전환(컷)해서 끝까지 유지
/// 카메라를 선택하면 씬 뷰에 미리보기가 뜹니다.
/// 팁: 씬 뷰에서 원하는 각도를 잡고 카메라를 선택한 뒤 GameObject > Align With View (Ctrl+Shift+F)
/// </summary>
public class GunIntroCameraShot : MonoBehaviour
{
    [Header("1. 총 회전 구간")]
    [Tooltip("컷신이 시작될 때의 화면 (위치·방향·FOV)")]
    public Camera startView;

    [Tooltip("총 회전이 끝날 때(컷 직전)의 화면. 비워두면 시작 화면에 고정됩니다")]
    public Camera endView;

    [Tooltip("시작 → 끝 화면으로 옮겨가는 속도 곡선 (가로: 구간 진행 0~1, 세로: 0=Start, 1=End)")]
    public AnimationCurve move = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    [Tooltip("0이면 위 카메라 방향 그대로, 1이면 시선이 캐릭터 얼굴과 총을 따라갑니다 (총 회전 구간에만 적용)")]
    [Range(0f, 1f)] public float followGun = 0f;

    [Header("2. 얼굴 컷")]
    [Tooltip("총 회전이 끝난 뒤 바로 전환할 화면. 비워두면 컷 없이 Start→End가 끝까지 이어집니다")]
    public Camera faceView;

    [Tooltip("얼굴 카메라로 전환하는 프레임 (블렌더 gun-animation 타임라인 기준, 총 회전은 27프레임에 끝남)")]
    public float cutFrame = 27f;

    [Header("타이밍 (초)")]
    [Tooltip("애니메이션 시작 전 첫 포즈에서 멈춰 있는 시간")]
    [Min(0f)] public float preRoll = 0.35f;
    [Tooltip("애니메이션이 끝난 뒤 마지막 포즈를 보여주는 시간")]
    [Min(0f)] public float hold = 0.9f;

    [Header("옷 흔들림")]
    [Tooltip("컷신 중 옷 · 망토 · 치마 · 머리카락이 몸을 늦게 따라오는 정도. 0이면 게임 중과 같고, 클수록 크게 출렁입니다")]
    [Range(0f, 1f)] public float clothSway = 0.4f;
    [Tooltip("망토가 펄럭이는 세기. 0이면 펄럭이지 않음")]
    [Range(0f, 1f)] public float cloakFlutter = 0.7f;
    [Tooltip("캐릭터 앞에서 뒤로 부는 바람 (m/s). 망토 · 머리카락이 뒤로 날립니다")]
    [Range(0f, 8f)] public float breeze = 2.5f;

    [Header("모자 다이아 (컷신에서 모자 둘레를 떠다님)")]
    [Tooltip("다이아를 떠다니게 할지")]
    public bool gemsFloat = true;
    [Tooltip("모자 둘레를 도는 속도 (도/초). 음수면 반대 방향")]
    [Range(-180f, 180f)] public float gemOrbitSpeed = 25f;
    [Tooltip("원래 자리보다 바깥으로 떠 있는 정도 (1 = 원래 둘레)")]
    [Range(0.8f, 2f)] public float gemRadius = 1.15f;
    [Tooltip("위아래로 둥실거리는 높이 (둘레 반지름 대비)")]
    [Range(0f, 0.5f)] public float gemBob = 0.12f;
    [Tooltip("둥실거리는 빠르기 (Hz)")]
    [Range(0f, 3f)] public float gemBobSpeed = 0.7f;

    [Header("좌우 반전")]
    [Tooltip("캐릭터와 카메라를 함께 좌우로 뒤집어 보여 줌 (왼손으로 총을 바꾸는 애니메이션이 오른손으로 보이게). 맵은 뒤집지 않음. 씬 뷰 미리보기는 뒤집기 전 모습")]
    public bool mirror = true;

    [Header("화면 효과")]
    [Tooltip("위아래 검은 띠 두께 (화면 높이 비율)")]
    [Range(0f, 0.25f)] public float letterbox = 0.11f;

    /// <summary>블렌더 타임라인의 첫 프레임 (애니메이션 클립의 0초)</summary>
    public const float FirstFrame = 1f;

    public static GunIntroCameraShot Find() => FindFirstObjectByType<GunIntroCameraShot>();

    void Awake()
    {
        // 플레이 중에는 이 카메라들이 화면을 그리지 않음 (컷신은 메인 카메라를 움직여 연출)
        if (!Application.isPlaying) return;
        if (startView) startView.enabled = false;
        if (endView) endView.enabled = false;
        if (faceView) faceView.enabled = false;
    }

    /// <summary>
    /// elapsed: 컷신 시작부터 지난 시간, cutAt: 얼굴 컷 시각, total: 컷신 전체 길이.
    /// 얼굴 카메라 구간이면 true를 돌려줍니다.
    /// </summary>
    public bool Evaluate(float elapsed, float cutAt, float total, out Vector3 position, out Quaternion rotation, out float fov)
    {
        if (faceView && elapsed >= cutAt)
        {
            position = faceView.transform.position;
            rotation = faceView.transform.rotation;
            fov = faceView.fieldOfView;
            return true;
        }

        float span = faceView ? cutAt : total;
        EvaluateMove(span > 0f ? elapsed / span : 1f, out position, out rotation, out fov);
        return false;
    }

    /// <summary>Start→End 구간에서 진행도 t(0~1)의 카메라</summary>
    public void EvaluateMove(float t, out Vector3 position, out Quaternion rotation, out float fov)
    {
        var a = startView.transform;
        var b = endView ? endView.transform : a;
        float k = move != null && move.length > 0 ? move.Evaluate(Mathf.Clamp01(t)) : Mathf.Clamp01(t);
        position = Vector3.LerpUnclamped(a.position, b.position, k);
        rotation = Quaternion.SlerpUnclamped(a.rotation, b.rotation, k);
        fov = Mathf.LerpUnclamped(startView.fieldOfView, endView ? endView.fieldOfView : startView.fieldOfView, k);
    }

    void OnDrawGizmos()
    {
        if (!startView) return;
        Gizmos.color = new Color(1f, 0.55f, 0.1f, 0.9f);
        Gizmos.DrawWireSphere(startView.transform.position, 0.06f);
        if (endView)
        {
            Gizmos.color = new Color(0.3f, 0.8f, 1f, 0.9f);
            Gizmos.DrawWireSphere(endView.transform.position, 0.06f);
            Gizmos.color = Color.white;
            Vector3 prev = startView.transform.position;
            for (int i = 1; i <= 16; i++)
            {
                EvaluateMove(i / 16f, out var p, out _, out _);
                Gizmos.DrawLine(prev, p);
                prev = p;
            }
        }
        if (faceView)
        {
            Gizmos.color = new Color(1f, 0.3f, 0.6f, 0.9f);
            Gizmos.DrawWireSphere(faceView.transform.position, 0.06f);
        }
    }

    [ContextMenu("컷신 다시 보기 (플레이 중)")]
    void Replay()
    {
        if (!Application.isPlaying)
        {
            Debug.Log("플레이 모드에서만 다시 볼 수 있습니다.");
            return;
        }
        var menu = FindFirstObjectByType<GameMenu>();
        if (menu) menu.ReplayIntro();
    }
}
