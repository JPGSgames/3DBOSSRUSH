using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 포효의 울림으로 화면이 입에서 바깥으로 번지는 블러 (Resources/RoarBlur.shader). 후처리 앞에 돌아 종이 결(CrayonScreen)은 번지지 않습니다.
/// 쓰는 쪽(BossEntrance)이 필요한 프레임에만 Enqueue로 끼워 넣으므로 렌더러 에셋은 고치지 않습니다. UI(OnGUI)는 이 뒤에 그려집니다.
/// 수치는 모두 임시 값입니다.
/// </summary>
public class RoarBlurScreen : ScriptableRenderPass
{
    public const string ShaderPath = "RoarBlur";

    const float Reach = 0.2f;    // 세기 1일 때 번지는 길이 (입까지 거리의 비율)
    const float Clear = 0.16f;   // 입 둘레의 또렷한 반지름 (화면 높이 = 1)
    const float Full = 0.85f;    // 이만큼 떨어지면 끝까지 번짐
    const int Taps = 8;          // 셰이더의 TAPS와 같음

    static readonly int BlurId = Shader.PropertyToID("_RoarBlur"), RangeId = Shader.PropertyToID("_RoarBlurRange");
    readonly Material _wide, _fill;

    /// <summary>셰이더를 못 찾으면 null</summary>
    public static RoarBlurScreen Create()
    {
        var shader = Resources.Load<Shader>(ShaderPath);
        return shader ? new RoarBlurScreen(shader) : null;
    }

    RoarBlurScreen(Shader shader)
    {
        _wide = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        _fill = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
    }

    /// <summary>center = 번짐의 중심 (화면 비율 0~1), amount = 세기 (0이면 그리지 않음)</summary>
    public void Enqueue(Camera camera, Vector2 center, float amount)
    {
        if (amount < 0.01f) return;
        Set(_wide, center, Reach * amount);
        Set(_fill, center, Reach * amount / Taps);   // 앞 단계의 간격 사이를 메움
        camera.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(this);
    }

    static void Set(Material material, Vector2 center, float reach)
    {
        material.SetVector(BlurId, new Vector4(center.x, center.y, reach, 0f));
        material.SetVector(RangeId, new Vector4(Clear, Full, 0f, 0f));
    }

    public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
    {
        var resources = frame.Get<UniversalResourceData>();
        if (resources.isActiveTargetBackBuffer) return;
        var source = resources.activeColorTexture;
        var desc = graph.GetTextureDesc(source);
        desc.clearBuffer = false;
        desc.msaaSamples = MSAASamples.None;
        desc.name = "RoarBlurWide";
        var wide = graph.CreateTexture(desc);
        desc.name = "RoarBlur";
        var target = graph.CreateTexture(desc);
        graph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(source, wide, _wide, 0), "Roar Blur Wide");
        graph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(wide, target, _fill, 0), "Roar Blur Fill");
        resources.cameraColor = target;
    }

    public void Dispose()
    {
        Object.Destroy(_wide);
        Object.Destroy(_fill);
    }
}
