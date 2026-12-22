using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 벽 · 기둥 · 보스가 캐릭터를 가리면, 가리는 쪽은 새까맣게 칠하고 가려진 캐릭터는 하얀 실루엣으로 비쳐 보이게 합니다
/// (PlayerOrbitCamera.seeThroughWalls와 짝). 벽은 C/OccluderBlack으로 위에 덧칠하고,
/// 캐릭터는 스키닝 메시와 같은 뼈를 쓰는 복사본을 C/OccludedSilhouette 셰이더로 덧그리는 방식이라 원래 모델 · 재질은 건드리지 않고,
/// 가려졌을 때만 그립니다. 신전 외벽은 안쪽 면만 있어 밖에서는 안 그려지므로, 카메라가 벽 밖에 있으면 화면 전체를 검게 덮고 캐릭터만 그립니다.
/// 카메라가 보스 몸속에 들어가거나 바로 앞까지 붙어도(PlayerOrbitCamera.InsideBoss) 기둥 속과 똑같이 처리합니다.
/// 플레이가 시작되면 카메라에 자동으로 붙어 씬은 고치지 않습니다. 수치는 모두 임시 값입니다.
/// </summary>
[DefaultExecutionOrder(130)] // 카메라 위치와 팔 · 의상이 다 정해진 뒤
public class OccludedSilhouette : MonoBehaviour
{
    public Color characterColor = Color.white;
    public Color wallColor = Color.black;
    [Tooltip("가리는 자리에서 이 거리까지 벽을 완전히 칠함 (m, 수평). 기둥 하나가 다 들어가는 크기")]
    public float wallRadius = 4.5f;
    [Tooltip("그 바깥으로 원래 벽 색까지 이어지는 폭 (m)")]
    public float wallFeather = 3f;
    [Tooltip("나타나고 사라지는 데 걸리는 시간 (초)")]
    public float fadeTime = 0.1f;
    [Tooltip("카메라가 보스 몸에 붙었을 때(벽 밖은 아님) 화면을 덮는 진하기. 1이면 벽 밖처럼 새까맣게. 낮을수록 주변이 비쳐 보임 (임시 값)")]
    [Range(0f, 1f)] public float insideBossDim = 0.55f;

    // 그리는 순서: 벽 검정 → 캐릭터 표시 → 캐릭터 흰색. 불투명한 것 다음, 다른 투명 이펙트(총구 빛 · 빔 등)보다 먼저
    const int WallQueue = (int)RenderQueue.Transparent - 10;
    const int Layers = 2;
    // 캐릭터 자신의 외곽선까지 "보이는 곳"으로 치려고 표시를 부풀리는 폭 (m)
    const float MarkExpand = 0.02f;
    const int MaxSpots = 8;

    /// <summary>벽에서 캐릭터를 가리고 있는 자리</summary>
    class Spot
    {
        public Collider wall;
        public BossTarget boss; // 보스 몸이면: 마디마다 충돌체가 달라도 한 자리로 묶고, 보스의 메시를 칠함
        public Vector3 position, wanted;
        public float weight;
        public bool seen;
    }

    class Part
    {
        public Renderer source;
        public SkinnedMeshRenderer skinned;
        public MeshFilter filter;
        public readonly SkinnedMeshRenderer[] copies = new SkinnedMeshRenderer[Layers];
        public readonly Material[][] materials = new Material[Layers][];
    }

    PlayerOrbitCamera _orbit;
    Camera _camera;
    Shader _shader;
    Transform _root;
    float _alpha;
    readonly List<Part> _parts = new List<Part>();
    readonly List<Renderer> _built = new List<Renderer>(), _found = new List<Renderer>();
    readonly List<Material> _made = new List<Material>();
    readonly RaycastHit[] _hits = new RaycastHit[16];
    readonly Dictionary<Collider, float> _fronts = new Dictionary<Collider, float>();
    readonly List<Spot> _spots = new List<Spot>();
    readonly List<Collider> _drawnWalls = new List<Collider>();
    readonly Vector4[] _spotValues = new Vector4[MaxSpots];
    readonly List<BossTarget> _drawnBosses = new List<BossTarget>();
    readonly Dictionary<SkinnedMeshRenderer, Mesh> _baked = new Dictionary<SkinnedMeshRenderer, Mesh>();
    Material _wallMaterial, _screenMaterial;
    Mesh _screenQuad;
    float _outside;          // 화면 전체를 덮는 세기
    bool _outsideMaterials;  // 캐릭터 재질이 "깊이와 상관없이 다 칠하기" 상태인지

    static readonly int AlphaId = Shader.PropertyToID("_OccludedSilhouetteAlpha");
    static readonly int SpotsId = Shader.PropertyToID("_OccluderSpots");

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        foreach (var orbit in FindObjectsByType<PlayerOrbitCamera>(FindObjectsSortMode.None))
            if (!orbit.TryGetComponent(out OccludedSilhouette _)) orbit.gameObject.AddComponent<OccludedSilhouette>();
    }

    void Awake()
    {
        _orbit = GetComponent<PlayerOrbitCamera>();
        _camera = GetComponent<Camera>();
        _shader = Resources.Load<Shader>("OccludedSilhouette");
        var wallShader = Resources.Load<Shader>("OccluderBlack");
        if (wallShader)
        {
            _wallMaterial = new Material(wallShader) { renderQueue = WallQueue };
            _screenMaterial = new Material(wallShader) { renderQueue = WallQueue };
            _screenMaterial.SetFloat("_FullScreen", 1f);
            _screenMaterial.SetFloat("_ZTest", (float)CompareFunction.Always);
        }
        _screenQuad = new Mesh { name = "OccluderScreen" };
        _screenQuad.vertices = new[] { new Vector3(-0.5f, -0.5f), new Vector3(0.5f, -0.5f), new Vector3(0.5f, 0.5f), new Vector3(-0.5f, 0.5f) };
        _screenQuad.triangles = new[] { 0, 2, 1, 0, 3, 2 };
    }

    void OnDisable()
    {
        _alpha = _outside = 0f;
        _spots.Clear();
        Clear();
    }

    void OnDestroy()
    {
        if (_wallMaterial) Destroy(_wallMaterial);
        if (_screenMaterial) Destroy(_screenMaterial);
        if (_screenQuad) Destroy(_screenQuad);
        foreach (var mesh in _baked.Values) if (mesh) Destroy(mesh);
        _baked.Clear();
    }

    void LateUpdate()
    {
        if (_shader == null || !_orbit || !_orbit.target) return;
        foreach (var spot in _spots) spot.seen = false;
        bool outside = false, bossOnly = false;
        // 조준경을 든 동안은 C의 눈으로 보므로 가려질 캐릭터가 없고, 쏜 직후 어깨 옆에서는 맞는 것이 보여야 함
        // (평소 카메라 자리가 보스 몸에 닿아 있으면 렌즈 안과 명중 화면까지 검게 덮이던 문제)
        bool hidden = _orbit.seeThroughWalls && !SniperSkill.OwnView && IsHidden(out outside, out bossOnly);
        if (hidden && _alpha <= 0f) Build();
        float step = Time.unscaledDeltaTime / Mathf.Max(0.01f, fadeTime);
        _alpha = Mathf.MoveTowards(_alpha, hidden ? 1f : 0f, step);
        // 보스 몸에 붙은 것뿐이면 덜 진하게 (지렁이 몸 사이에 끼었을 때 화면이 너무 까매지던 문제)
        _outside = Mathf.MoveTowards(_outside, !outside ? 0f : bossOnly ? insideBossDim : 1f, step);
        Shader.SetGlobalFloat(AlphaId, _alpha);
        DrawWalls();
        DrawScreen();
        Draw(_alpha > 0f);
    }

    /// <summary>카메라에서 캐릭터의 머리 · 몸 · 다리 · 양옆으로 선을 그어, 하나라도 벽에 막히면 가려진 것으로 봄.
    /// 실제로 어느 픽셀이 가려졌는지는 셰이더가 깊이로 가리므로 넉넉하게 잡아도 됨</summary>
    bool IsHidden(out bool outside, out bool bossOnly)
    {
        Transform target = _orbit.target;
        Vector3 body = target.position, side = transform.right * 0.5f;
        Collider ground = null;
        if (Physics.Raycast(body, Vector3.down, out RaycastHit below, 3f, _orbit.obstacleMask, QueryTriggerInteraction.Ignore))
            ground = below.collider;
        // 가리는 자리를 모두 모아야 하므로 하나가 막혀도 끝까지 확인함
        outside = false;
        bool hidden = Blocked(body, target, ground, ref outside);
        hidden |= Blocked(body + Vector3.up * 1.2f, target, ground, ref outside);
        hidden |= Blocked(body + Vector3.down * 0.7f, target, ground, ref outside);
        hidden |= Blocked(body + side, target, ground, ref outside);
        hidden |= Blocked(body - side, target, ground, ref outside);
        // 카메라가 보스 몸속(또는 바로 앞): 기둥 속에 들어간 것과 같음. 벽 때문에 이미 밖이면 그대로 새까맣게
        bossOnly = _orbit.InsideBoss && !outside;
        if (_orbit.InsideBoss) hidden = outside = true;
        return hidden;
    }

    /// <summary>카메라와 point 사이에 벽이 있는지. 어떤 벽이든 뒷면부터 만나면 outside: 카메라가 벽 밖(또는 기둥 속)에 있음.
    /// 외벽에 걸친 기둥이 벽보다 먼저 걸릴 수 있어서 벽마다 따로 판단함</summary>
    bool Blocked(Vector3 point, Transform target, Collider ground, ref bool outside)
    {
        _fronts.Clear();
        int count = Cast(point, false);
        for (int i = 0; i < count; i++)
        {
            if (!IsWall(_hits[i].collider, target, ground)) continue;
            _fronts[_hits[i].collider] = _hits[i].distance;
            AddSpot(_hits[i].collider, _hits[i].point);
        }

        bool blocked = _fronts.Count > 0;
        count = Cast(point, true);
        for (int i = 0; i < count; i++)
        {
            if (!IsWall(_hits[i].collider, target, ground)) continue;
            blocked = true;
            if (!_fronts.TryGetValue(_hits[i].collider, out float front) || _hits[i].distance < front - 0.01f) outside = true;
        }
        return blocked;
    }

    /// <summary>카메라에서 point까지 선을 그음 (물체마다 가장 가까운 면 하나씩 _hits에 담김)</summary>
    int Cast(Vector3 point, bool backfaces)
    {
        Vector3 eye = transform.position, to = point - eye;
        bool before = Physics.queriesHitBackfaces;
        Physics.queriesHitBackfaces = backfaces;
        int count = Physics.RaycastNonAlloc(eye, to.normalized, _hits, to.magnitude, _orbit.obstacleMask, QueryTriggerInteraction.Ignore);
        Physics.queriesHitBackfaces = before;
        return count;
    }

    static bool IsWall(Collider c, Transform target, Collider ground) =>
        c != null && c != ground && !c.transform.IsChildOf(target);

    /// <summary>같은 벽(보스는 같은 보스)의 가까운 자리는 하나로 합침 (먼저 찾은 몸 가운데 쪽이 기준)</summary>
    void AddSpot(Collider wall, Vector3 point)
    {
        var boss = wall.GetComponentInParent<BossTarget>();
        foreach (var spot in _spots)
        {
            Vector3 gap = spot.wanted - point;
            gap.y = 0f;
            bool same = boss ? spot.boss == boss : spot.wall == wall;
            if (!same || gap.magnitude > wallRadius) continue;
            if (!spot.seen) { spot.wanted = point; spot.wall = wall; }
            spot.seen = true;
            return;
        }
        if (_spots.Count < MaxSpots) _spots.Add(new Spot { wall = wall, boss = boss, position = point, wanted = point, seen = true });
    }

    /// <summary>카메라가 벽 밖에 있을 때: 화면 전체를 검게 덮고, 캐릭터는 깊이와 상관없이 모두 칠함.
    /// 깊이는 건드리지 않아 총구 빛 · 빔 같은 이펙트는 그 위에 그대로 보임</summary>
    void DrawScreen()
    {
        bool on = _outside > 0f;
        if (on != _outsideMaterials)
        {
            _outsideMaterials = on;
            foreach (var part in _parts)
                for (int layer = 0; layer < Layers; layer++)
                    foreach (var m in part.materials[layer]) SetTests(m, layer);
        }
        if (!on || _screenMaterial == null) return;
        _screenMaterial.SetColor("_Color", wallColor);
        _screenMaterial.SetFloat("_Amount", _outside);
        Graphics.DrawMesh(_screenQuad, transform.position + transform.forward * 2f, transform.rotation, _screenMaterial, gameObject.layer,
            _camera, 0, null, false, false);
    }

    void SetTests(Material m, int layer)
    {
        bool mark = layer == 0;
        m.SetFloat("_ZTest", (float)(mark ? CompareFunction.LessEqual : _outsideMaterials ? CompareFunction.Always : CompareFunction.Greater));
        m.SetFloat("_StencilComp", (float)(!mark ? CompareFunction.NotEqual : _outsideMaterials ? CompareFunction.Never : CompareFunction.Always));
    }

    /// <summary>가리는 자리 둘레의 벽 · 기둥을 검게 덧칠함</summary>
    void DrawWalls()
    {
        float dt = Time.unscaledDeltaTime;
        _drawnWalls.Clear();
        _drawnBosses.Clear();
        for (int i = _spots.Count - 1; i >= 0; i--)
        {
            var spot = _spots[i];
            spot.weight = Mathf.MoveTowards(spot.weight, spot.seen ? 1f : 0f, dt / Mathf.Max(0.01f, fadeTime));
            spot.position = Vector3.Lerp(spot.position, spot.wanted, 1f - Mathf.Exp(-15f * dt));
            if ((spot.boss ? !spot.boss : !spot.wall) || (spot.weight <= 0f && !spot.seen)) _spots.RemoveAt(i);
        }
        if (_spots.Count == 0 || _wallMaterial == null) return;

        for (int i = 0; i < MaxSpots; i++)
        {
            _spotValues[i] = Vector4.zero;
            if (i >= _spots.Count) continue;
            Vector3 p = _spots[i].position;
            _spotValues[i] = new Vector4(p.x, p.y, p.z, _spots[i].weight);
        }
        Shader.SetGlobalVectorArray(SpotsId, _spotValues);
        _wallMaterial.SetColor("_Color", wallColor);
        _wallMaterial.SetFloat("_Radius", wallRadius);
        _wallMaterial.SetFloat("_Feather", wallFeather);

        foreach (var spot in _spots)
        {
            if (spot.boss)
            {
                if (_drawnBosses.Contains(spot.boss)) continue;
                _drawnBosses.Add(spot.boss);
                DrawBoss(spot.boss);
                continue;
            }
            if (_drawnWalls.Contains(spot.wall)) continue;
            _drawnWalls.Add(spot.wall);
            // 투명한 벽(렌더러 없음)은 칠하지 않음. 정적 배칭으로 합쳐진 메시 대신 충돌 메시를 씀
            if (!spot.wall.TryGetComponent(out MeshRenderer r) || !r.enabled) continue;
            Mesh mesh = spot.wall is MeshCollider mc ? mc.sharedMesh
                : !r.isPartOfStaticBatch && spot.wall.TryGetComponent(out MeshFilter filter) ? filter.sharedMesh : null;
            if (!mesh) continue;
            for (int s = 0; s < mesh.subMeshCount; s++)
                Graphics.DrawMesh(mesh, spot.wall.transform.localToWorldMatrix, _wallMaterial, spot.wall.gameObject.layer, _camera, s, null, false, false);
        }
    }

    /// <summary>보스 몸을 벽처럼 검게 덧칠함. 움직이는 스키닝 메시는 이번 프레임 자세를 구워서 칠함</summary>
    void DrawBoss(BossTarget boss)
    {
        foreach (var r in boss.GetComponentsInChildren<Renderer>())
        {
            if (!r.enabled || !r.gameObject.activeInHierarchy || r.forceRenderingOff) continue;
            Mesh mesh;
            Matrix4x4 matrix;
            if (r is SkinnedMeshRenderer skinned)
            {
                if (!skinned.sharedMesh) continue;
                if (!_baked.TryGetValue(skinned, out mesh) || !mesh)
                    _baked[skinned] = mesh = new Mesh { name = skinned.name + " (OccluderBake)" };
                skinned.BakeMesh(mesh, true); // 크기까지 구웠으니 위치 · 회전만 씀
                matrix = Matrix4x4.TRS(skinned.transform.position, skinned.transform.rotation, Vector3.one);
            }
            else if (r is MeshRenderer && !r.isPartOfStaticBatch && r.TryGetComponent(out MeshFilter filter) && filter.sharedMesh)
            {
                mesh = filter.sharedMesh;
                matrix = r.localToWorldMatrix;
            }
            else continue;
            for (int s = 0; s < mesh.subMeshCount; s++)
                Graphics.DrawMesh(mesh, matrix, _wallMaterial, r.gameObject.layer, _camera, s, null, false, false);
        }
    }

    void Draw(bool on)
    {
        foreach (var part in _parts)
        {
            bool visible = on && part.source && part.source.enabled && part.source.gameObject.activeInHierarchy;
            if (part.skinned)
            {
                foreach (var copy in part.copies)
                {
                    if (!copy) continue;
                    if (copy.enabled != visible) copy.enabled = visible;
                    if (visible) copy.transform.SetPositionAndRotation(part.skinned.transform.position, part.skinned.transform.rotation);
                }
            }
            else if (visible && part.filter && part.filter.sharedMesh)
            {
                Mesh mesh = part.filter.sharedMesh;
                Matrix4x4 matrix = part.source.localToWorldMatrix;
                for (int layer = 0; layer < Layers; layer++)
                {
                    var materials = part.materials[layer];
                    for (int s = 0; s < mesh.subMeshCount; s++)
                        Graphics.DrawMesh(mesh, matrix, materials[Mathf.Min(s, materials.Length - 1)], part.source.gameObject.layer,
                            _camera, s, null, false, false);
                }
            }
        }
    }

    /// <summary>캐릭터의 렌더러 목록이 바뀌었을 때만 복사본을 다시 만듦</summary>
    void Build()
    {
        _found.Clear();
        foreach (var r in _orbit.target.GetComponentsInChildren<Renderer>(true))
            if (r.sharedMaterials.Length > 0 && (r is SkinnedMeshRenderer s ? s.sharedMesh != null : r is MeshRenderer && r.TryGetComponent(out MeshFilter _)))
                _found.Add(r);
        bool same = _root && _found.Count == _built.Count;
        for (int i = 0; same && i < _found.Count; i++) same = _found[i] == _built[i];
        if (same) return;

        Clear();
        _built.AddRange(_found);
        _root = new GameObject("OccludedSilhouette").transform;
        foreach (var r in _found)
        {
            var part = new Part { source = r, skinned = r as SkinnedMeshRenderer };
            if (!part.skinned) part.filter = r.GetComponent<MeshFilter>();
            for (int layer = 0; layer < Layers; layer++)
            {
                var sources = r.sharedMaterials;
                var materials = new Material[sources.Length];
                for (int i = 0; i < sources.Length; i++) materials[i] = MakeMaterial(sources[i], layer);
                part.materials[layer] = materials;
                if (part.skinned) part.copies[layer] = Copy(part.skinned, materials);
            }
            _parts.Add(part);
        }
    }

    SkinnedMeshRenderer Copy(SkinnedMeshRenderer source, Material[] materials)
    {
        var go = new GameObject(source.name) { layer = source.gameObject.layer };
        go.transform.SetParent(_root, false);
        go.transform.localScale = source.transform.lossyScale;
        var copy = go.AddComponent<SkinnedMeshRenderer>();
        copy.enabled = false;
        copy.sharedMesh = source.sharedMesh;
        copy.bones = source.bones;
        copy.rootBone = source.rootBone;
        copy.localBounds = source.localBounds;
        copy.updateWhenOffscreen = source.updateWhenOffscreen;
        copy.quality = source.quality;
        copy.sharedMaterials = materials;
        copy.shadowCastingMode = ShadowCastingMode.Off;
        copy.receiveShadows = false;
        copy.lightProbeUsage = LightProbeUsage.Off;
        copy.reflectionProbeUsage = ReflectionProbeUsage.Off;
        copy.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        return copy;
    }

    Material MakeMaterial(Material source, int layer)
    {
        var m = new Material(_shader) { renderQueue = WallQueue + 1 + layer };
        _made.Add(m);
        bool mark = layer == 0;
        m.SetColor("_Color", characterColor);
        m.SetFloat("_Expand", mark ? MarkExpand : 0f);
        SetTests(m, layer);
        m.SetFloat("_ColorMask", mark ? 0f : 15f);

        // 머리카락처럼 알파로 잘라 내는 재질은 같은 텍스처의 알파로 잘라 냄
        string tex = !source ? null : source.HasProperty("_BaseMap") ? "_BaseMap" : source.HasProperty("_MainTex") ? "_MainTex" : null;
        if (tex != null && source.GetTexture(tex) && UsesAlpha(source))
        {
            m.SetTexture("_MainTex", source.GetTexture(tex));
            m.SetTextureScale("_MainTex", source.GetTextureScale(tex));
            m.SetTextureOffset("_MainTex", source.GetTextureOffset(tex));
            m.SetFloat("_Cutoff", source.HasProperty("_Cutoff") ? Mathf.Max(0.05f, source.GetFloat("_Cutoff")) : 0.5f);
        }
        return m;
    }

    static bool UsesAlpha(Material m) =>
        m.IsKeywordEnabled("_ALPHATEST_ON") || m.renderQueue >= (int)RenderQueue.AlphaTest
        || (m.HasProperty("_AlphaClip") && m.GetFloat("_AlphaClip") > 0.5f);

    void Clear()
    {
        if (_root) Destroy(_root.gameObject);
        _root = null;
        foreach (var m in _made) if (m) Destroy(m);
        _made.Clear();
        _parts.Clear();
        _built.Clear();
    }
}
