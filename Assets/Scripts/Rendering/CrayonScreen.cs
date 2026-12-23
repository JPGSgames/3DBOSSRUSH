using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 화면 전체에 얇게 덮는 종이 · 크레파스 결과 색 보정. 후처리가 끝난 화면을 한 번 읽어 다시 씁니다.
/// SceneryDriver가 카메라마다 끼워 넣으므로 렌더러 에셋은 고치지 않습니다. UI(OnGUI)는 이 뒤에 그려집니다.
/// </summary>
public class CrayonScreen : ScriptableRenderPass
{
    public readonly Material material;

    static readonly Vector4 Full = new(1f, 1f, 0f, 0f);
    class ScreenData { public Material material; public TextureHandle source; }

    public CrayonScreen(Shader shader, Texture paper)
    {
        material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        material.SetTexture("_PaperTex", paper);
        renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing;
        ConfigureInput(ScriptableRenderPassInput.Depth); // 창살 문 뒤의 어둠이 어디인지 알아야 함
    }

    public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
    {
        var resources = frame.Get<UniversalResourceData>();
        if (resources.isActiveTargetBackBuffer) return;
        var source = resources.activeColorTexture;
        var desc = graph.GetTextureDesc(source);
        desc.name = "CrayonScreen";
        desc.clearBuffer = false;
        var target = graph.CreateTexture(desc);
        using (var builder = graph.AddRasterRenderPass<ScreenData>("Crayon Screen", out var data))
        {
            data.material = material; data.source = source;
            builder.UseTexture(source);
            builder.UseTexture(resources.cameraDepthTexture);
            builder.SetRenderAttachment(target, 0);
            builder.SetRenderFunc((ScreenData d, RasterGraphContext c) => Blitter.BlitTexture(c.cmd, d.source, Full, d.material, 0));
        }
        resources.cameraColor = target;
    }
}
