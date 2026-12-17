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

    // ---------------- 크레파스 룩 (docs/intent/crayon-look.md) ----------------
    // 기본값은 확정안 D (사용자가 B 결 + C 색 보정 약하게로 고름). 다른 안은 메뉴 Tools > 3D Boss Rush > Crayon Look 에서 눌러 봅니다(Off = PR 43 모습).
    // 효과를 하나씩 끄는 곳: 이 에셋의 6~10번 체크박스 (docs/intent/crayon-look.md).
    // 1~3은 풍경 머티리얼(AnimeSurface _SCENERY)에 붙어 월드 표면을 따라가므로 1번(돌 텍스처)이 켜져 있어야 보입니다.

    [Header("6. 풍경 색 흔들림 (크레파스)")]
    public bool colorVariation = true;
    [Tooltip("한 면 안의 따뜻한 곳 · 차가운 곳 · 바랜 곳을 획 모양으로 덧칠하는 세기")]
    [Range(0f, 1.5f)] public float variationStrength = 1f;
    [Tooltip("덧칠한 획이 시작하는 가장자리 선의 세기")]
    [Range(0f, 1.5f)] public float overpaintEdge = 1.2f;

    [Header("7. 풍경 중간 명암 결 (크레파스)")]
    public bool midTone = true;
    [Range(0f, 1.5f)] public float midToneStrength = 0.9f;
    [Tooltip("명암 경계 아래로 중간 톤이 걸리는 폭 (ndl)")]
    [Range(0.05f, 0.4f)] public float midToneWidth = 0.2f;

    [Header("8. 풍경 크레파스 결 (종이 틈 · 획)")]
    public bool wax = true;
    [Range(0f, 1.5f)] public float waxStrength = 1.1f;
    [Tooltip("칠이 비어 종이가 비치는 곳의 양 (밝은 곳 기준 비율)")]
    [Range(0f, 0.8f)] public float waxGap = 0.4f;
    [Tooltip("결 한 칸의 크기 (m). 클수록 획이 굵음")]
    [Range(0.3f, 3f)] public float waxStrokeScale = 1f;
    [Tooltip("틈에 비치는 종이색의 밝기")]
    [Range(0.4f, 1.3f)] public float paperBrightness = 0.95f;

    [Header("9. 화면 전체 종이 · 크레파스 결 (얇게)")]
    public bool paper = true;
    [Range(0f, 2f)] public float paperStrength = 1.3f;
    [Tooltip("종이 결 한 칸이 화면 몇 px인가 (1080p 기준). 클수록 결이 굵음")]
    [Range(0.5f, 3f)] public float paperScale = 1.3f;

    [Header("10. 색 보정 (따뜻한 종말)")]
    public bool grade = true;
    [Range(0f, 1f)] public float gradeStrength = 1f;
    [Tooltip("그림자는 보랏빛, 밝은 곳은 호박빛으로 나누는 세기")]
    [Range(0f, 1f)] public float gradeWarm = 0.6f;
    [Range(-0.4f, 0.6f)] public float gradeSaturation = 0.1f;
    [Tooltip("검정이 먼지 낀 갈색으로 떠오르는 정도")]
    [Range(0f, 0.15f)] public float gradeFade = 0.01f;
    [Range(-0.3f, 0.5f)] public float gradeContrast = 0.03f;
    [Tooltip("화면 테두리가 따뜻한 갈색으로 어두워지는 세기")]
    [Range(0f, 1f)] public float gradeVignette = 0.25f;
    [Tooltip("위쪽에서 번지는 노을빛")]
    [Range(0f, 1f)] public float gradeGlow = 0.4f;

    /// <summary>안 하나로 크레파스 값(6~10번 효과)을 채움. 1~5번(PR 43 효과)은 건드리지 않음</summary>
    [ContextMenu("Preset: Off")] void PresetOff() => ApplyPreset("Off");
    [ContextMenu("Preset: A")] void PresetA() => ApplyPreset("A");
    [ContextMenu("Preset: B")] void PresetB() => ApplyPreset("B");
    [ContextMenu("Preset: C")] void PresetC() => ApplyPreset("C");
    [ContextMenu("Preset: D")] void PresetD() => ApplyPreset("D");

    public void ApplyPreset(string name)
    {
        var l = this;
        l.colorVariation = l.midTone = l.wax = l.paper = l.grade = false;
        l.variationStrength = l.midToneStrength = l.waxStrength = l.paperStrength = l.gradeStrength = 1f;
        l.overpaintEdge = 1f; l.midToneWidth = 0.18f; l.waxGap = 0.3f; l.waxStrokeScale = 1f; l.paperBrightness = 0.95f;
        l.paperScale = 1f;
        l.gradeWarm = 0.5f; l.gradeSaturation = 0.1f; l.gradeFade = 0.03f; l.gradeContrast = 0f; l.gradeVignette = 0.3f; l.gradeGlow = 0f;
        switch (name)
        {
            case "A": // 결은 얇게, 색 흔들림 위주
                l.colorVariation = l.midTone = l.wax = l.paper = l.grade = true;
                l.variationStrength = 1.0f; l.overpaintEdge = 0.6f;
                l.midToneStrength = 0.6f; l.midToneWidth = 0.14f;
                l.waxStrength = 0.45f; l.waxGap = 0.18f; l.waxStrokeScale = 1f;
                l.paperStrength = 0.6f;
                l.gradeWarm = 0.35f; l.gradeSaturation = 0.08f; l.gradeFade = 0.02f; l.gradeVignette = 0.2f; l.gradeGlow = 0f;
                break;
            case "B": // 크레파스 결과 겹친 획이 뚜렷
                l.colorVariation = l.midTone = l.wax = l.paper = l.grade = true;
                l.variationStrength = 1.1f; l.overpaintEdge = 1.4f;
                l.midToneStrength = 0.95f; l.midToneWidth = 0.20f;
                l.waxStrength = 1.1f; l.waxGap = 0.34f; l.waxStrokeScale = 0.85f;
                l.paperStrength = 1.0f;
                l.gradeWarm = 0.5f; l.gradeSaturation = 0.12f; l.gradeFade = 0.03f; l.gradeVignette = 0.3f; l.gradeGlow = 0f;
                break;
            case "D": // B의 풍경 결(짧고 흩어진 획, 키운 종이 틈) + C 색 보정을 약하게, 어두운 색 · 진한 색은 보정 제외
                l.colorVariation = l.midTone = l.wax = l.paper = l.grade = true;
                l.variationStrength = 1.0f; l.overpaintEdge = 1.2f;
                l.midToneStrength = 0.9f; l.midToneWidth = 0.20f;
                l.waxStrength = 1.1f; l.waxGap = 0.4f; l.waxStrokeScale = 1f;
                l.paperStrength = 1.3f; l.paperScale = 1.3f;
                l.gradeWarm = 0.6f; l.gradeSaturation = 0.1f; l.gradeFade = 0.01f; l.gradeContrast = 0.03f; l.gradeVignette = 0.25f; l.gradeGlow = 0.4f;
                break;
            case "C": // 노을빛 따뜻한 종말 색 보정까지 강하게
                l.colorVariation = l.midTone = l.wax = l.paper = l.grade = true;
                l.variationStrength = 1.1f; l.overpaintEdge = 1.0f;
                l.midToneStrength = 1.0f; l.midToneWidth = 0.20f;
                l.waxStrength = 0.9f; l.waxGap = 0.26f; l.waxStrokeScale = 1f;
                l.paperStrength = 0.9f;
                l.gradeWarm = 0.9f; l.gradeSaturation = 0.2f; l.gradeFade = 0.06f; l.gradeContrast = 0.1f; l.gradeVignette = 0.55f; l.gradeGlow = 0.8f;
                break;
        }
    }
}
