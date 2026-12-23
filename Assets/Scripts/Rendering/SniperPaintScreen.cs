using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 저격 연출(SniperPaintFx)을 화면에 그리는 패스. 불티 · 고리는 메시로, 바닥 먼지와 연기는 화면의 1/4 크기로 계산한 뒤
/// Resources/SniperPaint.shader가 원래 해상도에서 붓자국으로 합칩니다. 종이 결(CrayonScreen) 바로 뒤에 돌고,
/// SniperPaintFx가 필요한 프레임에만 끼워 넣으므로 렌더러 에셋은 고치지 않습니다. UI(OnGUI)는 이 뒤에 그려집니다.
/// </summary>
public class SniperPaintScreen : ScriptableRenderPass
{
    public readonly Material material;
    public Mesh glow, rings, dabs;
    /// <summary>쏜 뒤인지. 조준만 할 때는 고리 · 먼지 · 불티 단계를 건너뜀</summary>
    public bool shot;
    /// <summary>먼지 · 연기가 남아 있는지</summary>
    public bool dust;

    const int DustScale = 4;
    static readonly int GlowTex = Shader.PropertyToID("_SpGlowTex"), RingTex = Shader.PropertyToID("_SpRingTex"), DabTex = Shader.PropertyToID("_SpDabTex");
    static readonly int PuffTex = Shader.PropertyToID("_SpPuffTex"), FloorTex = Shader.PropertyToID("_SpFloorTex");
    static readonly int PuffRaw = Shader.PropertyToID("_SpPuffRaw"), FloorRaw = Shader.PropertyToID("_SpFloorRaw");
    static readonly int Blur1 = Shader.PropertyToID("_SpBlur1"), Blur2 = Shader.PropertyToID("_SpBlur2");
    static readonly int Size = Shader.PropertyToID("_SpSize"), InkId = Shader.PropertyToID("_SpInk");
    static readonly Vector4 Full = new Vector4(1f, 1f, 0f, 0f);

    class MeshData { public Mesh mesh; public Material material; public int pass; }
    class ScreenData { public Material material; public int pass; public float ink; public TextureHandle source; }

    /// <summary>이번 프레임에 고리 · 불꽃 · 불티가 화면을 덮은 정도. 처치 실루엣이 나오는 동안에만 만들고 KillSilhouetteScreen이 읽음</summary>
    public class Ink : ContextItem
    {
        public TextureHandle texture;
        public override void Reset() => texture = TextureHandle.nullHandle;
    }

    public SniperPaintScreen(Shader shader)
    {
        material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing;
        ConfigureInput(ScriptableRenderPassInput.Depth);
    }

    static TextureHandle Target(RenderGraph graph, TextureDesc like, int divide, UnityEngine.Experimental.Rendering.GraphicsFormat format, string name)
    {
        var d = new TextureDesc(Mathf.Max(1, like.width / divide), Mathf.Max(1, like.height / divide))
        {
            colorFormat = format, name = name, clearBuffer = true, clearColor = Color.clear,
            filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp,
        };
        return graph.CreateTexture(d);
    }

    void Draw(RenderGraph graph, UniversalResourceData resources, TextureHandle target, Mesh mesh, int pass, int globalName, string name)
    {
        using var builder = graph.AddRasterRenderPass<MeshData>(name, out var data);
        data.mesh = mesh; data.material = material; data.pass = pass;
        builder.SetRenderAttachment(target, 0);
        builder.UseTexture(resources.cameraDepthTexture);
        builder.SetGlobalTextureAfterPass(target, globalName);
        builder.AllowPassCulling(false);
        builder.SetRenderFunc((MeshData d, RasterGraphContext c) => { if (d.mesh.vertexCount > 0) c.cmd.DrawMesh(d.mesh, Matrix4x4.identity, d.material, 0, d.pass); });
    }

    // 가로 · 세로로 번지게 한 뒤 이름을 붙여 내놓음
    TextureHandle Blur(RenderGraph graph, TextureHandle source, TextureDesc like, int divide, int globalName, string name)
    {
        var format = UnityEngine.Experimental.Rendering.GraphicsFormat.B10G11R11_UFloatPack32;
        var x = Target(graph, like, divide, format, name + "X");
        var y = Target(graph, like, divide, format, name + "Y");
        Screen(graph, source, x, 4, -1, name + " X");
        Screen(graph, x, y, 5, globalName, name + " Y");
        return y;
    }

    void Screen(RenderGraph graph, TextureHandle source, TextureHandle target, int pass, int globalName, string name)
    {
        using var builder = graph.AddRasterRenderPass<ScreenData>(name, out var data);
        data.material = material; data.pass = pass; data.source = source;
        builder.UseTexture(source);
        builder.SetRenderAttachment(target, 0);
        if (globalName >= 0) builder.SetGlobalTextureAfterPass(target, globalName);
        builder.AllowPassCulling(false);
        builder.SetRenderFunc((ScreenData d, RasterGraphContext c) => Blitter.BlitTexture(c.cmd, d.source, Full, d.material, d.pass));
    }

    public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
    {
        var resources = frame.Get<UniversalResourceData>();
        if (resources.isActiveTargetBackBuffer) return;
        var source = resources.activeColorTexture;
        var like = graph.GetTextureDesc(source);
        material.SetVector(Size, new Vector4(like.width, like.height, 1f / like.width, 1f / like.height));
        var half = UnityEngine.Experimental.Rendering.GraphicsFormat.R16G16B16A16_SFloat;

        var glowTex = Target(graph, like, 1, UnityEngine.Experimental.Rendering.GraphicsFormat.B10G11R11_UFloatPack32, "SniperGlow");
        Draw(graph, resources, glowTex, glow, 0, GlowTex, "Sniper Glow");
        var near = Blur(graph, glowTex, like, 4, Blur1, "Sniper Blur 4");
        TextureHandle wide = default, ringTex = default, dabTex = default, puffTex = default, floorTex = default;
        if (shot)
        {
            wide = Blur(graph, near, like, 12, Blur2, "Sniper Blur 12");
            ringTex = Target(graph, like, 1, half, "SniperRings");
            Draw(graph, resources, ringTex, rings, 1, RingTex, "Sniper Rings");
            dabTex = Target(graph, like, 1, UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8B8A8_UNorm, "SniperDabs");
            Draw(graph, resources, dabTex, dabs, 2, DabTex, "Sniper Dabs");
            puffTex = Target(graph, like, dust ? DustScale : 64, half, "SniperPuffs");
            floorTex = Target(graph, like, dust ? DustScale : 64, half, "SniperFloorDust");
            var puffRaw = Target(graph, like, dust ? DustScale : 64, half, "SniperPuffsRaw");
            var floorRaw = Target(graph, like, dust ? DustScale : 64, half, "SniperFloorDustRaw");
            using (var builder = graph.AddRasterRenderPass<ScreenData>("Sniper Dust", out var data))
            {
                data.material = material; data.pass = 3; data.source = source;
                builder.UseTexture(source);
                builder.UseTexture(resources.cameraDepthTexture);
                builder.SetRenderAttachment(puffRaw, 0);
                builder.SetRenderAttachment(floorRaw, 1);
                builder.SetGlobalTextureAfterPass(puffRaw, PuffRaw);
                builder.SetGlobalTextureAfterPass(floorRaw, FloorRaw);
                builder.AllowPassCulling(false);
                builder.SetRenderFunc((ScreenData d, RasterGraphContext c) => Blitter.BlitTexture(c.cmd, d.source, Full, d.material, d.pass));
            }
            using (var builder = graph.AddRasterRenderPass<ScreenData>("Sniper Dust Soft", out var data))
            {
                data.material = material; data.pass = 6; data.source = puffRaw;
                builder.UseTexture(puffRaw);
                builder.UseTexture(floorRaw);
                builder.SetRenderAttachment(puffTex, 0);
                builder.SetRenderAttachment(floorTex, 1);
                builder.SetGlobalTextureAfterPass(puffTex, PuffTex);
                builder.SetGlobalTextureAfterPass(floorTex, FloorTex);
                builder.AllowPassCulling(false);
                builder.SetRenderFunc((ScreenData d, RasterGraphContext c) => Blitter.BlitTexture(c.cmd, d.source, Full, d.material, d.pass));
            }
        }

        if (shot && KillSilhouette.Playing)
        {
            var ink = Target(graph, like, 1, UnityEngine.Experimental.Rendering.GraphicsFormat.R8_UNorm, "SniperInk");
            Compose(ink, "Sniper Ink", 1f);
            frame.GetOrCreate<Ink>().texture = ink;
        }

        like.name = "SniperPaint";
        like.clearBuffer = false;
        var target = graph.CreateTexture(like);
        Compose(target, "Sniper Compose", 0f);
        resources.cameraColor = target;

        void Compose(TextureHandle to, string name, float inkOnly)
        {
            using var builder = graph.AddRasterRenderPass<ScreenData>(name, out var data);
            data.ink = inkOnly;
            data.material = material; data.pass = 7; data.source = source;
            builder.UseTexture(source);
            builder.UseTexture(resources.cameraDepthTexture);
            builder.UseTexture(glowTex);
            builder.UseTexture(near);
            if (shot)
            {
                builder.UseTexture(wide);
                builder.UseTexture(ringTex);
                builder.UseTexture(dabTex);
                builder.UseTexture(puffTex);
                builder.UseTexture(floorTex);
            }
            builder.SetRenderAttachment(to, 0);
            builder.AllowGlobalStateModification(true);
            builder.SetRenderFunc((ScreenData d, RasterGraphContext c) =>
            {
                c.cmd.SetGlobalFloat(InkId, d.ink);
                Blitter.BlitTexture(c.cmd, d.source, Full, d.material, d.pass);
            });
        }
    }
}
