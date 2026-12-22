using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 그래픽 부담 줄이기. 플레이가 시작되면 스스로 만들어지므로 씬은 고치지 않습니다.
/// 1) 화면이 아주 촘촘하면(예: 2880×1800) 3D 장면만 낮은 해상도로 그린 뒤 FSR로 키웁니다. HUD · 메뉴(OnGUI)는 늘 원래 해상도입니다.
/// 2) 메인메뉴의 그림이 화면을 다 덮는 동안에는 뒤의 신전을 그리지 않습니다 (GameMenu가 HideWorld를 부름).
/// </summary>
public class RenderBudget : MonoBehaviour
{
    // 3D 장면을 그리는 세로 줄 수의 상한 (임시 값). 1080p · 1200p 화면은 그대로
    const float MaxLines = 1200f;
    const float MinScale = 0.5f;

    /// <summary>메뉴가 덮고 있어 신전을 그리지 않는 중</summary>
    public static bool WorldHidden { get; private set; }

    static Camera _blank;   // 신전 대신 도는 빈 카메라 (켜진 카메라가 하나도 없으면 화면이 지워지지 않음)

    UniversalRenderPipelineAsset _asset;
    float _oldScale;
    UpscalingFilterSelection _oldFilter;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        WorldHidden = false;
        var go = new GameObject("RenderBudget");
        DontDestroyOnLoad(go);
        go.AddComponent<RenderBudget>();
    }

    void OnEnable()
    {
        _asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (!_asset) return;
        _oldScale = _asset.renderScale;
        _oldFilter = _asset.upscalingFilter;
    }

    // 에디터에서는 에셋이 그대로 바뀌므로 플레이가 끝나면 원래 값으로
    void OnDisable()
    {
        if (!_asset) return;
        _asset.renderScale = _oldScale;
        _asset.upscalingFilter = _oldFilter;
    }

    void Update()
    {
        if (!_asset) return;
        // 에셋에 원래 더 낮은 배율이 적혀 있으면(모바일) 그 값을 넘지 않음
        float scale = GameSettings.AutoResolution ? Mathf.Min(_oldScale, ScaleFor(Screen.height)) : _oldScale;
        if (Mathf.Approximately(_asset.renderScale, scale)) return;
        _asset.renderScale = scale;
        _asset.upscalingFilter = scale < _oldScale ? UpscalingFilterSelection.FSR : _oldFilter;
    }

    /// <summary>세로 lines줄 화면에서 3D 장면을 그릴 배율. 조금만 줄어들 때는 키우는 비용이 더 드니 그대로 둠</summary>
    static float ScaleFor(float lines)
    {
        float scale = Mathf.Clamp(MaxLines / Mathf.Max(1f, lines), MinScale, 1f);
        return scale > 0.9f ? 1f : scale;
    }

    public static void HideWorld(Camera main, bool hide)
    {
        if (!main || WorldHidden == hide) return;
        WorldHidden = hide;
        if (hide && !_blank)
        {
            _blank = new GameObject("BlankCamera").AddComponent<Camera>();
            _blank.clearFlags = CameraClearFlags.SolidColor;
            _blank.backgroundColor = Color.black;
            _blank.cullingMask = 0;
            _blank.allowHDR = _blank.allowMSAA = false;
            var data = _blank.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = data.renderShadows = false;
            data.requiresColorOption = data.requiresDepthOption = CameraOverrideOption.Off;
        }
        if (_blank) _blank.enabled = hide;
        main.enabled = !hide;
    }
}
