using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 처치 실루엣(KillSilhouette)을 화면에 그리는 패스 (Resources/KillSilhouette.shader). 다른 화면 효과가 모두 끝난 뒤에 돌아
/// 먼지 · 기둥 · 종이 결이 섞이지 않고, Keep으로 표시한 공격 이펙트만 다시 그려 먹으로 칠합니다 (저격은 SniperPaintScreen.Ink를 읽음).
/// 필요한 프레임에만 끼워 넣으므로 렌더러 에셋은 고치지 않습니다.
/// </summary>
public class KillSilhouetteScreen : ScriptableRenderPass
{
    public const string ShaderPath = "KillSilhouette";

    const uint EffectLayer = 1u << 7;   // 실루엣 화면에 남길 공격 이펙트를 표시하는 렌더링 레이어
    const int BossPass = 0, CharacterPass = 1, ComposePass = 2, ReliefPass = 3;
    const float NearClip = 1.5f;   // 카메라에 이보다 가까운 보스 몸은 그리지 않음 (m)
    const float Gap = 0.0045f;     // 보스 · 이펙트와 겹친 C 둘레의 흰 틈 (화면 높이 = 1)
    const float Line = 0.0030f;    // 보스 둘레와 가시 · 마디 사이의 흰 윤곽선 (화면 높이 = 1). 크게 떨어진 곳은 셰이더가 1.6배로

    static readonly int VpId = Shader.PropertyToID("_KillVP"), ClipId = Shader.PropertyToID("_KillClip"), EyeId = Shader.PropertyToID("_KillEye");
    static readonly int ShapesId = Shader.PropertyToID("_KillShapes"), EffectsId = Shader.PropertyToID("_KillEffects"), CullId = Shader.PropertyToID("_BossCull"), LookId = Shader.PropertyToID("_KillLook");
    static readonly int ReliefId = Shader.PropertyToID("_KillRelief"), SniperId = Shader.PropertyToID("_KillSniper");
    static readonly int MainTexId = Shader.PropertyToID("_MainTex"), CutoffId = Shader.PropertyToID("_Cutoff");
    static readonly Vector4 Full = new Vector4(1f, 1f, 0f, 0f);
    static readonly List<ShaderTagId> EffectTags = new List<ShaderTagId>
    {
        new ShaderTagId("SRPDefaultUnlit"), new ShaderTagId("UniversalForward"), new ShaderTagId("UniversalForwardOnly"),
    };

    struct Part
    {
        public Renderer renderer;
        public Material material;
        public int submesh, pass;
    }

    class ShapeData { public KillSilhouetteScreen screen; public Matrix4x4 vp; public Vector3 eye; public int layers; public bool relief; }
    class EffectData { public RendererListHandle list; }
    class ComposeData { public Material material; public TextureHandle source, shapes, effects, relief, sniper; public float aspect; }

    readonly Shader _shader;
    readonly Material _plain;
    readonly List<Part> _parts = new List<Part>();
    readonly List<Material> _cutouts = new List<Material>();
    float _floor, _cover;

    /// <summary>공격 이펙트가 만들어질 때 부름: 실루엣 화면에서도 (검게) 보이게 표시</summary>
    public static void Keep(Renderer effect) => effect.renderingLayerMask |= EffectLayer;

    public static void Keep(Transform effects)
    {
        foreach (var r in effects.GetComponentsInChildren<Renderer>(true)) Keep(r);
    }

    /// <summary>셰이더를 못 찾으면 null</summary>
    public static KillSilhouetteScreen Create()
    {
        var shader = Resources.Load<Shader>(ShaderPath);
        return shader ? new KillSilhouetteScreen(shader) : null;
    }

    KillSilhouetteScreen(Shader shader)
    {
        _shader = shader;
        _plain = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing + 10; // CrayonScreen · SniperPaintScreen보다 뒤
    }

    /// <summary>검게 칠할 대상. floor = 보스가 드나드는 바닥의 높이</summary>
    public void SetShapes(Transform boss, float floor, Transform character)
    {
        Clear();
        _floor = floor;
        Add(boss, BossPass);
        Add(character, CharacterPass);
    }

    public void Clear()
    {
        _parts.Clear();
        foreach (var m in _cutouts) Object.Destroy(m);
        _cutouts.Clear();
    }

    public void Dispose()
    {
        Clear();
        Object.Destroy(_plain);
    }

    // 지금 꺼져 있는 것도 담아 두고, 그릴 때마다 켜져 있는지 봄 (총이 바뀌거나 조준경을 내리는 순간이 겹칠 수 있음)
    void Add(Transform root, int pass)
    {
        foreach (var r in root.GetComponentsInChildren<Renderer>(true))
        {
            if (r.shadowCastingMode == ShadowCastingMode.ShadowsOnly) continue;
            Mesh mesh = r is SkinnedMeshRenderer skinned ? skinned.sharedMesh
                : r is MeshRenderer && r.TryGetComponent(out MeshFilter filter) ? filter.sharedMesh : null;
            if (!mesh) continue;
            var sources = r.sharedMaterials;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var source = sources.Length > 0 ? sources[Mathf.Min(s, sources.Length - 1)] : null;
                _parts.Add(new Part { renderer = r, submesh = s, pass = pass, material = pass == CharacterPass ? Cutout(source) : _plain });
            }
        }
    }

    static bool UsesAlpha(Material m) =>
        m.IsKeywordEnabled("_ALPHATEST_ON") || m.renderQueue >= (int)RenderQueue.AlphaTest
        || (m.HasProperty("_AlphaClip") && m.GetFloat("_AlphaClip") > 0.5f);

    // 머리카락처럼 알파로 잘라 내는 재질은 같은 텍스처의 알파로 잘라 냄
    Material Cutout(Material source)
    {
        if (!source || !UsesAlpha(source)) return _plain;
        string tex = source.HasProperty("_BaseMap") ? "_BaseMap" : source.HasProperty("_MainTex") ? "_MainTex" : null;
        if (tex == null || !source.GetTexture(tex)) return _plain;
        var m = new Material(_shader) { hideFlags = HideFlags.HideAndDontSave };
        m.SetTexture(MainTexId, source.GetTexture(tex));
        m.SetTextureScale(MainTexId, source.GetTextureScale(tex));
        m.SetTextureOffset(MainTexId, source.GetTextureOffset(tex));
        m.SetFloat(CutoffId, source.HasProperty(CutoffId) ? Mathf.Max(0.05f, source.GetFloat(CutoffId)) : 0.5f);
        _cutouts.Add(m);
        return m;
    }

    /// <summary>cover = 실루엣이 화면을 덮은 정도 (1 = 다 덮음, 0에 가까울수록 붓자국으로 벗겨짐).
    /// inside = 카메라가 보스 몸속에 있음: 몸 안쪽 면이 화면을 다 덮지 않게 바깥 면만 그림</summary>
    public void Enqueue(Camera camera, float cover, bool inside)
    {
        _cover = cover;
        _plain.SetFloat(CullId, (float)(inside ? CullMode.Back : CullMode.Off));
        camera.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(this);
    }

    public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
    {
        var resources = frame.Get<UniversalResourceData>();
        if (resources.isActiveTargetBackBuffer) return;
        var view = frame.Get<UniversalCameraData>();
        var source = resources.activeColorTexture;
        var desc = graph.GetTextureDesc(source);

        // 흑백은 계단이 잘 보여서 모양은 4배로 촘촘하게 그림
        var shapes = graph.CreateTexture(new TextureDesc(desc.width, desc.height)
        {
            name = "KillShapes", colorFormat = GraphicsFormat.R8G8_UNorm, msaaSamples = MSAASamples.MSAA4x,
            clearBuffer = true, clearColor = Color.clear, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp,
        });
        // 윤곽선을 찾을 보스의 앞뒤 거리 (앞에 있는 면만 남게 깊이를 봄)
        var relief = graph.CreateTexture(new TextureDesc(desc.width, desc.height)
        {
            name = "KillRelief", colorFormat = GraphicsFormat.R16_SFloat, msaaSamples = MSAASamples.MSAA4x,
            clearBuffer = true, clearColor = Color.clear, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp,
        });
        var depth = graph.CreateTexture(new TextureDesc(desc.width, desc.height)
        {
            name = "KillReliefDepth", format = GraphicsFormat.D32_SFloat, msaaSamples = MSAASamples.MSAA4x, clearBuffer = true,
        });
        Draw("Kill Shapes", false);
        Draw("Kill Relief", true);

        void Draw(string name, bool front)
        {
            using var builder = graph.AddRasterRenderPass<ShapeData>(name, out var data);
            data.screen = this;
            data.vp = GL.GetGPUProjectionMatrix(view.GetProjectionMatrix(), true) * view.GetViewMatrix();
            data.eye = view.worldSpaceCameraPos;
            data.layers = view.camera.cullingMask;
            data.relief = front;
            builder.SetRenderAttachment(front ? relief : shapes, 0);
            if (front) builder.SetRenderAttachmentDepth(depth);
            builder.AllowPassCulling(false);
            builder.AllowGlobalStateModification(true);
            builder.SetRenderFunc((ShapeData d, RasterGraphContext c) =>
            {
                if (d.relief) c.cmd.ClearRenderTarget(true, true, Color.clear);   // 깊이가 지난 프레임 것으로 남아 있어 직접 지움
                d.screen.DrawShapes(d, c.cmd);
            });
        }

        // 공격 이펙트만 빈 화면에 다시 그림. 합칠 때 덮은 만큼 먹으로 칠해 보스 뒤에 둠
        var effects = graph.CreateTexture(new TextureDesc(desc.width, desc.height)
        {
            name = "KillEffects", colorFormat = GraphicsFormat.R16G16B16A16_SFloat,
            clearBuffer = true, clearColor = Color.clear, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp,
        });
        using (var builder = graph.AddRasterRenderPass<EffectData>("Kill Effects", out var data))
        {
            var rendering = frame.Get<UniversalRenderingData>();
            var draw = RenderingUtils.CreateDrawingSettings(EffectTags, rendering, view, frame.Get<UniversalLightData>(), SortingCriteria.CommonTransparent);
            data.list = graph.CreateRendererList(new RendererListParams(rendering.cullResults, draw, new FilteringSettings(RenderQueueRange.all, -1, EffectLayer)));
            builder.UseRendererList(data.list);
            if (resources.cameraDepthTexture.IsValid()) builder.UseTexture(resources.cameraDepthTexture);
            builder.SetRenderAttachment(effects, 0);
            builder.AllowPassCulling(false);
            builder.SetRenderFunc((EffectData d, RasterGraphContext c) => c.cmd.DrawRendererList(d.list));
        }

        desc.name = "KillSilhouette";
        desc.clearBuffer = false;
        var target = graph.CreateTexture(desc);
        using (var builder = graph.AddRasterRenderPass<ComposeData>("Kill Silhouette", out var data))
        {
            data.material = _plain;
            data.source = source;
            data.shapes = shapes;
            data.effects = effects;
            data.relief = relief;
            data.sniper = frame.Contains<SniperPaintScreen.Ink>() ? frame.Get<SniperPaintScreen.Ink>().texture : TextureHandle.nullHandle;
            if (!data.sniper.IsValid()) data.sniper = graph.defaultResources.blackTexture;
            data.aspect = (float)desc.width / desc.height;
            _plain.SetVector(LookId, new Vector4(_cover, Gap, data.aspect, Line));
            builder.UseTexture(source);
            builder.UseTexture(shapes);
            builder.UseTexture(effects);
            builder.UseTexture(relief);
            builder.UseTexture(data.sniper);
            builder.SetRenderAttachment(target, 0);
            builder.AllowGlobalStateModification(true);
            builder.SetRenderFunc((ComposeData d, RasterGraphContext c) =>
            {
                c.cmd.SetGlobalTexture(ShapesId, d.shapes);
                c.cmd.SetGlobalTexture(EffectsId, d.effects);
                c.cmd.SetGlobalTexture(ReliefId, d.relief);
                c.cmd.SetGlobalTexture(SniperId, d.sniper);
                Blitter.BlitTexture(c.cmd, d.source, Full, d.material, ComposePass);
            });
        }
        resources.cameraColor = target;
    }

    void DrawShapes(ShapeData data, RasterCommandBuffer cmd)
    {
        cmd.SetGlobalMatrix(VpId, data.vp);
        cmd.SetGlobalVector(EyeId, data.eye);
        cmd.SetGlobalVector(ClipId, new Vector4(_floor, NearClip, 0f, 0f));
        foreach (var part in _parts)
        {
            if (data.relief && part.pass != BossPass) continue;
            var r = part.renderer;
            if (!r || !r.enabled || !r.gameObject.activeInHierarchy || r.forceRenderingOff || (data.layers & (1 << r.gameObject.layer)) == 0) continue;
            cmd.DrawRenderer(r, part.material, part.submesh, data.relief ? ReliefPass : part.pass);
        }
    }
}
