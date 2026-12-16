using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 신전 풍경 효과의 설정. 에셋은 Assets/Resources/Scenery/SceneryLook.asset 이고,
/// Project 창에서 고르면 Inspector에서 효과 다섯 가지를 하나씩 끄고 켤 수 있습니다(플레이 중에도 바로 반영).
/// 수치는 모두 눈으로 맞춘 임시 값입니다.
/// </summary>
[CreateAssetMenu(menuName = "3D Boss Rush/Scenery Look")]
public class SceneryLook : ScriptableObject
{
    [Header("1. 돌 텍스처 · 붓 자국 · 닳은 모서리")]
    public bool surface = true;
    [Tooltip("모서리의 튀어나온 쪽을 밝히는 세기")]
    [Range(0f, 1f)] public float edgeWear = 0.45f;

    [Header("2. 구석 어두워짐 (SSAO)")]
    public bool corners = true;
    [Range(0f, 1.5f)] public float cornerStrength = 0.9f;
    [Tooltip("PC_Renderer의 ScreenSpaceAmbientOcclusion. 끄면 계산도 하지 않음")]
    public ScriptableRendererFeature ambientOcclusion;

    [Header("3. 빛줄기 · 먼지")]
    public bool shafts = true;
    [Range(0f, 2f)] public float shaftStrength = 1f;
    [Range(0, 600)] public int dustCount = 220;
    [Tooltip("아치 입구(빛이 들어오는 곳)의 가운데")]
    public Vector3 archPosition = new Vector3(-60f, 6f, 0f);
    [Tooltip("빛이 뻗어 나가는 방향")]
    public Vector3 shaftDirection = new Vector3(1f, -0.34f, 0f);
    [Tooltip("빛줄기 길이 (m)")]
    public float shaftLength = 34f;
    [Tooltip("아치 입구의 폭 (m)")]
    public float archWidth = 8f;
    [Tooltip("통로 끝(하늘이 보이는 곳)의 빛 번짐 위치")]
    public Vector3 glowPosition = new Vector3(-170f, 6f, 0f);

    [Header("4. 풍경 모서리 선")]
    public bool lines = true;
    [Range(0f, 1f)] public float lineStrength = 0.85f;
    [Tooltip("선 두께 (1080p 기준 픽셀)")]
    [Range(0.5f, 3f)] public float lineWidth = 1.5f;
    [Tooltip("이 거리부터 옅어지고")]
    public float lineFadeStart = 40f;
    [Tooltip("이 거리에서 사라짐 (m)")]
    public float lineFadeEnd = 160f;

    [Header("5. 블룸")]
    public bool bloom = true;
    [Range(0f, 2f)] public float bloomIntensity = 0.35f;
    [Range(0.5f, 2f)] public float bloomThreshold = 1.0f;
}
