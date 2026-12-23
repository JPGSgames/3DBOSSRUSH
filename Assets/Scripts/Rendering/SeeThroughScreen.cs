using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 벽 · 기둥 · 보스에 가려진 캐릭터 · 보스 · 공격 범위를 원래 모습 그대로 그 위에 그리는 화면 패스 (SeeThroughView가 필요한 프레임에만 부름).
///  - 가려진 픽셀에서만 깊이를 비우고(Resources/SeeThrough.shader), 보스 → 캐릭터 차례로 제 재질 · 조명으로 다시 그림.
///    저희끼리의 앞뒤는 그대로이고, 벽은 건드리지 않음 (캐릭터 앞을 막는 부분은 벽 셰이더가 SeeThroughCut.hlsl로 비움)
///  - 공격 범위: MarkAttack으로 표시한 것(경고 원 · 염산 · 충격파)을 반투명한 것들 다음에 벽 너머로 한 번 더 그림
/// 렌더러 에셋은 고치지 않습니다.
/// </summary>
public class SeeThroughScreen
{
    public const string ShaderPath = "SeeThrough";

    // 다시 그릴 것을 표시하는 렌더링 레이어 (7은 KillSilhouetteScreen)
    const uint BossLayer = 1u << 4, CharacterLayer = 1u << 5, AttackLayer = 1u << 6;
    // 스텐실 비트 (Resources/SeeThrough.shader와 같은 값)
    const int HiddenCharacter = 8, Occluder = 32, HiddenBoss = 64;
    const int OccluderPass = 0, BossPass = 1, CharacterPass = 2, OpenBossPass = 3, OpenCharacterPass = 4, WallPass = 5, SkyPassIndex = 6;
    const string OutlineTag = "SRPDefaultUnlit";   // AnimeSurface의 외곽선 패스
    const float Shallow = 0.2f, ShallowInBoss = 0.03f;   // 이보다 얕게 가린 것은 무시 (m). 보스 살에 바짝 붙었을 때는 거의 다 가린 것으로 봄

    static readonly int LookId = Shader.PropertyToID("_SeeThrough"), KindId = Shader.PropertyToID("_SeeThroughKind"), SceneryKindId = Shader.PropertyToID("_SceneryKind");
    static readonly List<ShaderTagId> Tags = new List<ShaderTagId>
    {
        new ShaderTagId("SRPDefaultUnlit"), new ShaderTagId("UniversalForward"), new ShaderTagId("UniversalForwardOnly"),
    };

    struct Part
    {
        public Renderer renderer;
        public int submeshes;
        public float floor;
    }

    struct Wall
    {
        public Mesh mesh;
        public Matrix4x4 matrix;
        public float kind;
    }

    readonly Material _material;
    readonly List<Part> _bosses = new List<Part>(), _character = new List<Part>();
    readonly List<Wall> _walls = new List<Wall>();
    readonly SolidPass _solids;
    readonly AttackPass _attacks;
    readonly SkyPass _sky;
    float _alpha;
    bool _bossInFront, _bossOpen;

    /// <summary>공격 범위를 그리는 것이 만들어질 때 부름: 벽에 가려져도 보이게 표시</summary>
    public static void MarkAttack(Renderer attack) => attack.renderingLayerMask |= AttackLayer;

    /// <summary>셰이더를 못 찾으면 null</summary>
    public static SeeThroughScreen Create()
    {
        var shader = Resources.Load<Shader>(ShaderPath);
        return shader ? new SeeThroughScreen(shader) : null;
    }

    SeeThroughScreen(Shader shader)
    {
        _material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        _solids = new SolidPass { screen = this, renderPassEvent = RenderPassEvent.BeforeRenderingTransparents }; // 총구 빛 · 빔 같은 이펙트는 전처럼 이 위에
        _attacks = new AttackPass { renderPassEvent = RenderPassEvent.AfterRenderingTransparents };
        _sky = new SkyPass { screen = this, renderPassEvent = RenderPassEvent.BeforeRenderingTransparents };
    }

    public void Dispose()
    {
        OpenBoss(false);
        _bosses.Clear();
        _character.Clear();
        _walls.Clear();
        Object.Destroy(_material);
    }

    /// <summary>다시 그릴 캐릭터와 보스를 담아 둠. 가려지기 시작할 때마다 부름 (총 · 난이도 · 모델이 바뀌었을 수 있음)</summary>
    public void Find(Transform character)
    {
        OpenBoss(false);
        _bosses.Clear();
        _character.Clear();
        Add(_character, character, CharacterLayer, -10000f);
        foreach (var boss in BossTarget.All)
        {
            if (!boss) continue;
            if (boss.TryGetComponent(out WormBoss worm) && worm.model) Add(_bosses, worm.model, BossLayer, worm.Ground); // 땅속의 몸은 비치지 않음
            else Add(_bosses, boss.transform, BossLayer, -10000f);
        }
    }

    /// <summary>카메라가 보스 몸속에 있는 동안: 외곽선용 껍데기의 안쪽 면이 화면을 새까맣게 덮지 않게 그 패스만 쉼. 보스의 살과 충돌은 그대로</summary>
    public void OpenBoss(bool open)
    {
        if (_bossOpen == open) return;
        _bossOpen = open;
        foreach (var part in _bosses)
            if (part.renderer)
                foreach (var m in part.renderer.materials) if (m) m.SetShaderPassEnabled(OutlineTag, !open); // 원본 에셋이 아니라 보스가 쓰는 복사본
    }

    static void Add(List<Part> parts, Transform root, uint layer, float floor)
    {
        foreach (var r in root.GetComponentsInChildren<Renderer>(true))
        {
            if (r.shadowCastingMode == ShadowCastingMode.ShadowsOnly) continue;
            Mesh mesh = r is SkinnedMeshRenderer skinned ? skinned.sharedMesh
                : r is MeshRenderer && r.TryGetComponent(out MeshFilter filter) ? filter.sharedMesh : null;
            if (!mesh) continue;
            r.renderingLayerMask |= layer;
            parts.Add(new Part { renderer = r, submeshes = mesh.subMeshCount, floor = floor });
        }
    }

    public void ClearWalls() => _walls.Clear();

    /// <summary>가리고 있는 벽. 투명한 벽(렌더러 없음)은 뺌. 정적 배칭으로 합쳐진 메시 대신 충돌 메시를 씀</summary>
    public void AddWall(Collider wall)
    {
        if (!wall || !wall.TryGetComponent(out MeshRenderer r) || !r.enabled) return;
        Mesh mesh = wall is MeshCollider mc ? mc.sharedMesh
            : !r.isPartOfStaticBatch && wall.TryGetComponent(out MeshFilter filter) ? filter.sharedMesh : null;
        if (mesh) _walls.Add(new Wall { mesh = mesh, matrix = wall.transform.localToWorldMatrix, kind = r.sharedMaterial && r.sharedMaterial.HasProperty(SceneryKindId) ? r.sharedMaterial.GetFloat(SceneryKindId) : 0f });
    }

    /// <param name="alpha">나타난 정도 (0~1)</param>
    /// <param name="bossInFront">보스가 캐릭터를 가리거나 카메라를 덮음: 보스 몸 너머의 공격 범위도 보여 줌</param>
    public void Enqueue(Camera camera, float alpha, bool bossInFront, bool attacks)
    {
        _alpha = alpha;
        _bossInFront = bossInFront;
        var renderer = camera.GetUniversalAdditionalCameraData().scriptableRenderer;
        renderer.EnqueuePass(_solids);
        if (attacks && alpha > 0.5f) renderer.EnqueuePass(_attacks); // 제 셰이더 그대로 그려서 서서히 나타나지 못하므로 반쯤부터
    }

    /// <summary>신전 밖의 하늘을 검게. Enqueue보다 먼저 불러야 함 (Enqueue가 가려진 자리의 깊이를 비우므로)</summary>
    public void EnqueueSky(Camera camera) => camera.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(_sky);

    static RendererListHandle List(RenderGraph graph, ContextContainer frame, uint layer, RenderQueueRange queue, SortingCriteria sorting, RenderStateBlock state)
    {
        var rendering = frame.Get<UniversalRenderingData>();
        var draw = RenderingUtils.CreateDrawingSettings(Tags, rendering, frame.Get<UniversalCameraData>(), frame.Get<UniversalLightData>(), sorting);
        var tags = new NativeArray<ShaderTagId>(1, Allocator.Temp);
        var states = new NativeArray<RenderStateBlock>(1, Allocator.Temp);
        tags[0] = ShaderTagId.none;
        states[0] = state;
        return graph.CreateRendererList(new RendererListParams(rendering.cullResults, draw, new FilteringSettings(queue, -1, layer))
        {
            tagValues = tags,
            stateBlocks = states,
            isPassTagName = false,
        });
    }

    static RenderStateBlock Where(bool write, CompareFunction depth, int bits, int equal) => new RenderStateBlock(RenderStateMask.Depth | RenderStateMask.Stencil)
    {
        depthState = new DepthState(write, depth),
        stencilReference = equal,
        stencilState = new StencilState(true, (byte)bits, 0, CompareFunction.Equal),
    };

    void Shapes(RasterCommandBuffer cmd, List<Part> parts, int pass, int layers)
    {
        foreach (var part in parts)
        {
            var r = part.renderer;
            if (!r || !r.enabled || !r.gameObject.activeInHierarchy || r.forceRenderingOff || (layers & (1 << r.gameObject.layer)) == 0) continue;
            cmd.SetGlobalVector(LookId, new Vector4(_alpha, _bossInFront ? ShallowInBoss : Shallow, part.floor, 0f));
            for (int s = 0; s < part.submeshes; s++) cmd.DrawRenderer(r, _material, s, pass);
        }
    }

    class SkyPass : ScriptableRenderPass
    {
        public SeeThroughScreen screen;

        class Data { public Material material; }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var resources = frame.Get<UniversalResourceData>();
            if (resources.isActiveTargetBackBuffer) return;
            using var builder = graph.AddRasterRenderPass<Data>("Dark Sky", out var data);
            data.material = screen._material;
            builder.SetRenderAttachment(resources.activeColorTexture, 0);
            builder.SetRenderAttachmentDepth(resources.activeDepthTexture, AccessFlags.Read);
            builder.SetRenderFunc((Data d, RasterGraphContext c) => c.cmd.DrawProcedural(Matrix4x4.identity, d.material, SkyPassIndex, MeshTopology.Triangles, 3));
        }
    }

    /// <summary>캐릭터와 보스</summary>
    class SolidPass : ScriptableRenderPass
    {
        public SeeThroughScreen screen;

        class Data { public SeeThroughScreen screen; public RendererListHandle bosses, character; public int layers; }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var resources = frame.Get<UniversalResourceData>();
            if (resources.isActiveTargetBackBuffer) return;
            using var builder = graph.AddRasterRenderPass<Data>("See Through", out var data);
            data.screen = screen;
            data.layers = frame.Get<UniversalCameraData>().camera.cullingMask;
            data.bosses = List(graph, frame, BossLayer, RenderQueueRange.opaque, SortingCriteria.CommonOpaque, Where(true, CompareFunction.LessEqual, HiddenBoss, HiddenBoss));
            data.character = List(graph, frame, CharacterLayer, RenderQueueRange.opaque, SortingCriteria.CommonOpaque, Where(true, CompareFunction.LessEqual, HiddenCharacter, HiddenCharacter));
            builder.UseRendererList(data.bosses);
            builder.UseRendererList(data.character);
            // 원래 재질이 읽는 그림자 · 구석 어둠 · 깊이
            builder.UseAllGlobalTextures(true);
            builder.SetRenderAttachment(resources.activeColorTexture, 0);
            builder.SetRenderAttachmentDepth(resources.activeDepthTexture);
            builder.AllowPassCulling(false);
            builder.AllowGlobalStateModification(true);
            builder.SetRenderFunc((Data d, RasterGraphContext c) => d.screen.Draw(d.bosses, d.character, d.layers, c.cmd));
        }
    }

    void Draw(RendererListHandle bosses, RendererListHandle character, int layers, RasterCommandBuffer cmd)
    {
        // 벽 뒤의 보스
        foreach (var wall in _walls)
        {
            cmd.SetGlobalFloat(KindId, wall.kind);
            for (int s = 0; s < wall.mesh.subMeshCount; s++) cmd.DrawMesh(wall.mesh, wall.matrix, _material, s, WallPass);
        }
        if (_walls.Count > 0)
        {
            Shapes(cmd, _bosses, BossPass, layers);
            cmd.DrawProcedural(Matrix4x4.identity, _material, OpenBossPass, MeshTopology.Triangles, 3);
            cmd.DrawRendererList(bosses);
        }
        // 보스 자신이 가리면 그 몸도 벽처럼 표시 (AttackPass가 씀)
        if (_bossInFront) Shapes(cmd, _bosses, OccluderPass, layers);
        // 벽이나 보스 뒤의 캐릭터: 늘 맨 앞에
        Shapes(cmd, _character, CharacterPass, layers);
        cmd.DrawProcedural(Matrix4x4.identity, _material, OpenCharacterPass, MeshTopology.Triangles, 3);
        cmd.DrawRendererList(character);
    }

    /// <summary>공격 범위: 가리는 것 뒤에 있는 부분만. 캐릭터와 벽 너머로 보이는 보스는 덮지 않음</summary>
    class AttackPass : ScriptableRenderPass
    {
        class Data { public RendererListHandle list; }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var resources = frame.Get<UniversalResourceData>();
            if (resources.isActiveTargetBackBuffer) return;
            using var builder = graph.AddRasterRenderPass<Data>("See Through Attacks", out var data);
            data.list = List(graph, frame, AttackLayer, RenderQueueRange.all, SortingCriteria.CommonTransparent,
                Where(false, CompareFunction.Greater, Occluder | HiddenCharacter | HiddenBoss, Occluder));
            builder.UseRendererList(data.list);
            builder.SetRenderAttachment(resources.activeColorTexture, 0);
            builder.SetRenderAttachmentDepth(resources.activeDepthTexture);
            builder.SetRenderFunc((Data d, RasterGraphContext c) => c.cmd.DrawRendererList(d.list));
        }
    }
}
