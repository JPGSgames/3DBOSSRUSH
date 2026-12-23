using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 시간 정지 화면: C가 선 자리에서부터 세상의 색이 빠지고 C만 색이 남습니다 (Resources/TimeStopPaint.shader). 후처리 앞에 돌고 UI(OnGUI)는 이 뒤에 그려집니다.
/// 쓰는 쪽(TimeStop)이 필요한 프레임에만 Enqueue로 끼워 넣으므로 렌더러 에셋은 고치지 않습니다.
/// </summary>
public class TimeStopScreen : ScriptableRenderPass
{
    public const string ShaderPath = "TimeStopPaint";

    static readonly int LookId = Shader.PropertyToID("_TimeStop"), SelfId = Shader.PropertyToID("_TimeStopSelf");
    readonly Material _material;

    /// <summary>셰이더를 못 찾으면 null</summary>
    public static TimeStopScreen Create()
    {
        var shader = Resources.Load<Shader>(ShaderPath);
        return shader ? new TimeStopScreen(shader) : null;
    }

    TimeStopScreen(Shader shader)
    {
        _material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        _material.SetTexture("_Noise", SkillPaint.Noise);
        renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
        ConfigureInput(ScriptableRenderPassInput.Depth);
    }

    /// <summary>self = 색이 남을 캐릭터의 자리, amount = 색이 빠진 정도 (0이면 그리지 않음)</summary>
    public void Enqueue(Camera camera, Vector3 self, float amount)
    {
        if (amount < 0.01f) return;
        Vector3 at = camera.WorldToViewportPoint(self);
        _material.SetVector(LookId, new Vector4(at.x, at.y, amount, camera.aspect));
        _material.SetVector(SelfId, self);
        camera.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(this);
    }

    public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
    {
        var resources = frame.Get<UniversalResourceData>();
        if (resources.isActiveTargetBackBuffer) return;
        var desc = graph.GetTextureDesc(resources.activeColorTexture);
        desc.clearBuffer = false;
        desc.msaaSamples = MSAASamples.None;
        desc.name = "TimeStopPaint";
        var target = graph.CreateTexture(desc);
        graph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(resources.activeColorTexture, target, _material, 0), "Time Stop Paint");
        resources.cameraColor = target;
    }

    public void Dispose() => Object.Destroy(_material);
}
