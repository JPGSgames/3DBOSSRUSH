using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 저격총 한 발의 효과 (SniperSkill이 부름, docs/intent/sniper-skill.md).
///  - 소닉붐 링: 큰 링 바로 뒤에 작은 링이 붙은 쌍이 총알이 지난 길을 따라 고른 간격으로 놓이고(사용자 그림),
///    뒤로 갈수록 조금씩 작아짐. 지나간 순서대로 터져 퍼지며 사라짐
///  - 총구: 하얀 섬광과 앞으로 뻗는 불꽃, 다이아 소염기 양옆으로 뿜어지는 연기
///  - 궤적: 하얀 심 + 진홍 테두리의 굵은 선
///  - 맞은 곳: 충격 링 · 섬광 · 먼지
///  - 공기 일렁임: 링마다 바깥으로 퍼지는 굴절 띠 (C/SniperWave, 화면 텍스처가 있을 때만)
///  - 바닥 먼지: 총알이 바닥 가까이 지나간 자리에서 지나간 순서대로 먼지가 일어남
/// 모두 게임 시간으로 움직여서, 쏜 직후 느려진 시간 동안은 천천히 퍼짐. 모양은 C/SniperBoom 셰이더 하나로 그림.
/// 크기 · 시간은 모두 임시 값입니다.
/// </summary>
public class SniperShotFx : MonoBehaviour
{
    // 링은 밝은 바닥 · 벽에서도 보이게 회색 띠 + 진한 안쪽 테 (사용자 그림의 회색 C자)
    static readonly Color Ring = new Color(0.86f, 0.85f, 0.88f, 1f);
    static readonly Color RingEdge = new Color(0.17f, 0.15f, 0.19f, 1f);
    static readonly Color Hot = new Color(1f, 0.42f, 0.55f, 1f);       // 리볼버의 분홍 · 진홍 쪽
    static readonly Color Crimson = new Color(0.86f, 0.16f, 0.32f, 1f);
    static readonly Color Smoke = new Color(0.88f, 0.86f, 0.88f, 0.85f);
    static readonly Color SmokeEdge = new Color(0.45f, 0.42f, 0.47f, 1f);
    static readonly Color Dust = new Color(0.80f, 0.73f, 0.62f, 0.85f);      // 신전 바닥의 모래 빛
    static readonly Color DustEdge = new Color(0.47f, 0.41f, 0.34f, 1f);
    const float DustHeight = 3.6f;   // 총알이 바닥에서 이만큼(m) 안쪽으로 지나가면 먼지가 일어남

    static Material _alpha, _add, _wave;
    static bool _waveChecked;
    static Mesh _quad, _ring;
    static readonly int ColorId = Shader.PropertyToID("_Color");
    static readonly int EdgeId = Shader.PropertyToID("_Edge");
    static readonly int ShapeId = Shader.PropertyToID("_Shape");
    static readonly int SeedId = Shader.PropertyToID("_Seed");
    static readonly int ThinId = Shader.PropertyToID("_Thin");

    enum Kind { Ring, Billboard, Beam, Flat, Wave }

    class Piece
    {
        public Kind kind;
        public Transform t;
        public MeshRenderer r;
        public MaterialPropertyBlock block;
        public float delay, life, age;
        public Vector3 at, velocity, axis, end;
        public float size0, size1, drag;
        public Color color, edge;
        public float shape;
        public float thin0, thin1;
        public float hold;   // 처음 이만큼(수명 비율)은 진하게 버팀
    }

    const float LightPeak = 14f;
    readonly List<Piece> _pieces = new List<Piece>();
    Light _light;
    float _lightAge = -1f;
    Camera _cam;

    /// <summary>
    /// muzzle: 총구, end: 총알이 멈춘 곳, side: 총열의 옆 방향(소염기 연기), hit: 무언가에 맞았는지, normal: 맞은 면
    /// </summary>
    public static void Spawn(Vector3 muzzle, Vector3 end, Vector3 side, bool hit, Vector3 normal)
    {
        if (!Setup()) return;
        var go = new GameObject("SniperShotFx");
        go.AddComponent<SniperShotFx>().Build(muzzle, end, side, hit, normal);
    }

    static bool Setup()
    {
        if (_alpha && _add) return true;
        var shader = Resources.Load<Shader>("SniperBoom");
        if (shader == null) { Debug.LogWarning("[SniperShotFx] Resources/SniperBoom.shader가 없어 효과를 건너뜁니다."); return false; }
        _alpha = new Material(shader) { name = "SniperBoom (alpha)", hideFlags = HideFlags.HideAndDontSave };
        _alpha.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        _alpha.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        _add = new Material(shader) { name = "SniperBoom (add)", hideFlags = HideFlags.HideAndDontSave };
        _add.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One);
        _add.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
        _add.renderQueue = 3021;   // 링 · 연기 위에 빛
        _quad = MakeQuad();
        _ring = MakeRing(64, 0.32f);
        if (!_waveChecked)
        {
            _waveChecked = true;
            // 굴절은 불투명 물체를 그린 화면 텍스처를 씀. 그 설정이 꺼진 렌더(모바일 설정 등)에서는 검게 보이므로 뺌
            var urp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
            var waveShader = Resources.Load<Shader>("SniperWave");
            if (waveShader != null && urp != null && urp.supportsCameraOpaqueTexture)
                _wave = new Material(waveShader) { name = "SniperWave", hideFlags = HideFlags.HideAndDontSave };
        }
        return true;
    }

    void Build(Vector3 muzzle, Vector3 end, Vector3 side, bool hit, Vector3 normal)
    {
        _cam = Camera.main;
        Vector3 path = end - muzzle;
        float length = path.magnitude;
        Vector3 dir = length > 1e-4f ? path / length : Vector3.forward;
        side = Vector3.ProjectOnPlane(side, dir).normalized;
        if (side.sqrMagnitude < 0.5f) side = Vector3.Cross(Vector3.up, dir).normalized;

        // 소닉붐 링 (사용자 그림): 큰 링 + 바로 뒤의 작은 링이 한 쌍. 쌍은 길을 따라 고른 간격으로 놓이고,
        // 큰 링은 뒤로 갈수록 조금씩(마지막 쌍에서 절반) 작아지고 작은 링은 큰 링의 0.4배쯤으로 거의 그대로. 총알이 지나가는 순서대로 터짐
        const int Pairs = 4;
        float span = Mathf.Min(length - 0.4f, 34f);   // 고리를 놓는 길이 (너무 먼 곳까지 흩어지지 않게)
        float pairGap = Mathf.Max(1.2f, span / (Pairs - 0.4f));
        for (int i = 0; i < Pairs; i++)
        {
            float k = i / (Pairs - 1f);
            float big = Mathf.Lerp(3.0f, 1.5f, k);
            float small = Mathf.Lerp(1.15f, 0.65f, k);
            float at = 0.4f + pairGap * i;
            if (at >= length) break;
            Pair(at, big, k, i * 2);
            float after = at + pairGap * Mathf.Lerp(0.27f, 0.18f, k);
            if (after < length) Pair(after, small, k, i * 2 + 1);
        }

        void Pair(float at, float radius, float k, int order)
        {
            float delay = order * 0.008f + at / 400f;
            Add(Kind.Ring, muzzle + dir * at, axis: dir, delay: delay, life: Mathf.Lerp(0.95f, 0.6f, k),
                size0: radius * 0.35f, size1: radius * 1.5f, color: Ring, edge: RingEdge, shape: 0f, thin0: 0f, thin1: 0.8f, hold: 0.3f);
            // 링을 따라 공기가 일렁임: 링보다 더 크게 퍼지고 더 오래 남음
            if (_wave)
                Add(Kind.Wave, muzzle + dir * at, axis: dir, delay: delay, life: Mathf.Lerp(1.3f, 0.8f, k),
                    size0: radius * 0.5f, size1: radius * 2.1f, color: Color.white, hold: 0.15f);
        }

        // 총구: 하얀 섬광 + 앞으로 뻗는 불꽃 + 작은 진홍 빛
        Add(Kind.Billboard, muzzle, delay: 0f, life: 0.12f, size0: 2.8f, size1: 0.6f, color: Hot, shape: 1f, additive: true);
        Add(Kind.Billboard, muzzle + dir * 0.15f, delay: 0f, life: 0.22f, size0: 1.4f, size1: 3.2f, color: Crimson * 0.8f, shape: 1f, additive: true);
        Add(Kind.Beam, muzzle, end: muzzle + dir * 4.5f, delay: 0f, life: 0.1f, size0: 1.0f, size1: 0.3f, color: Hot, shape: 3f, additive: true);

        // 다이아 소염기 양옆으로 연기가 확 뿜어졌다가 느려지며 퍼짐
        for (int s = -1; s <= 1; s += 2)
            for (int i = 0; i < 6; i++)
            {
                Vector3 v = (side * s * Mathf.Lerp(13f, 5f, i / 5f) + dir * Random.Range(-0.8f, 2f) + Vector3.up * Random.Range(0.3f, 1.4f));
                Add(Kind.Billboard, muzzle - dir * 0.1f, velocity: v, drag: 6.5f, delay: i * 0.01f, life: Random.Range(1.0f, 1.5f),
                    size0: 0.3f, size1: Random.Range(1.6f, 2.5f), color: Smoke, edge: SmokeEdge, shape: 2f);
            }
        // 앞으로 밀려 나가는 연기 두 덩이
        for (int i = 0; i < 2; i++)
            Add(Kind.Billboard, muzzle + dir * 0.4f, velocity: dir * (8f + i * 5f) + Vector3.up * 0.5f, drag: 5.5f, delay: 0.01f + i * 0.02f, life: 1.3f,
                size0: 0.4f, size1: 2.6f + i * 0.6f, color: Smoke * new Color(1f, 1f, 1f, 0.8f), edge: SmokeEdge, shape: 2f);

        // 바닥 먼지: 총알이 바닥 가까이 지나간 자리마다, 총알이 지나간 순서대로 길 양옆으로 먼지가 확 일어남
        Vector3 flatSide = Vector3.Cross(Vector3.up, dir);
        flatSide = flatSide.sqrMagnitude > 1e-4f ? flatSide.normalized : side;
        for (float at = 1.8f; at < Mathf.Min(length, 70f); at += 1.6f)
        {
            Vector3 over = muzzle + dir * at;
            if (!Physics.Raycast(over, Vector3.down, out RaycastHit floor, DustHeight, ~0, QueryTriggerInteraction.Ignore)) continue;
            if (floor.normal.y < 0.6f) continue;   // 바닥만 (벽 · 경사 위는 뺌)
            float close = 1f - floor.distance / DustHeight;   // 가까이 지날수록 크게
            float delay = 0.01f + at / 260f;
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 v = flatSide * s * Random.Range(2.5f, 5f) * (0.5f + close) + Vector3.up * Random.Range(0.8f, 2.2f) * close + dir * Random.Range(0.5f, 2.5f);
                Add(Kind.Billboard, floor.point + Vector3.up * 0.15f, velocity: v, drag: 3.5f, delay: delay + Random.Range(0f, 0.02f),
                    life: Random.Range(1.1f, 1.7f), size0: 0.25f, size1: Random.Range(1.1f, 1.9f) * (0.5f + close),
                    color: Dust, edge: DustEdge, shape: 2f);
            }
        }

        // 궤적: 진홍 테두리 위에 하얀 심
        Add(Kind.Beam, muzzle, end: end, delay: 0f, life: 0.55f, size0: 0.75f, size1: 0.12f, color: new Color(0.86f, 0.16f, 0.32f, 0.95f), shape: 3f, hold: 0.25f);
        Add(Kind.Beam, muzzle, end: end, delay: 0f, life: 0.35f, size0: 0.3f, size1: 0.04f, color: Color.white, shape: 3f, additive: true, hold: 0.2f);

        if (hit)
        {
            if (normal.sqrMagnitude < 0.5f) normal = -dir;
            Add(Kind.Flat, end + normal * 0.05f, axis: normal, delay: 0f, life: 0.6f, size0: 0.4f, size1: 4.5f,
                color: Ring, edge: RingEdge, shape: 0f, thin0: 0.1f, thin1: 0.9f, hold: 0.2f);
            Add(Kind.Billboard, end + normal * 0.3f, delay: 0f, life: 0.14f, size0: 4f, size1: 1f, color: Hot, shape: 1f, additive: true);
            Add(Kind.Billboard, end + normal * 0.3f, delay: 0f, life: 0.3f, size0: 1.5f, size1: 4.5f, color: Crimson * 0.7f, shape: 1f, additive: true);
            for (int i = 0; i < 8; i++)
            {
                Vector3 v = (normal * Random.Range(2.5f, 7f) + Random.insideUnitSphere * 3.5f);
                Add(Kind.Billboard, end + normal * 0.3f, velocity: v, drag: 4.5f, delay: i * 0.008f, life: Random.Range(0.9f, 1.4f),
                    size0: 0.4f, size1: Random.Range(1.5f, 2.6f), color: Smoke, edge: SmokeEdge, shape: 2f);
            }
        }

        // 총구에서 번쩍하는 빛 (주변을 잠깐 밝힘)
        var lightGo = new GameObject("Flash");
        lightGo.transform.SetParent(transform, false);
        lightGo.transform.position = muzzle + dir * 0.3f;
        _light = lightGo.AddComponent<Light>();
        _light.type = LightType.Point;
        _light.color = new Color(1f, 0.75f, 0.8f);
        _light.range = 12f;
        _light.intensity = LightPeak;
        _light.shadows = LightShadows.None;
        _lightAge = 0f;
    }

    void Add(Kind kind, Vector3 at, Vector3 axis = default, Vector3 end = default, Vector3 velocity = default, float drag = 0f,
        float delay = 0f, float life = 0.5f, float size0 = 1f, float size1 = 1f, Color color = default, Color edge = default,
        float shape = 0f, float thin0 = 0f, float thin1 = 0f, bool additive = false, float hold = 0f)
    {
        var go = new GameObject(kind.ToString());
        go.transform.SetParent(transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = kind == Kind.Ring || kind == Kind.Flat || kind == Kind.Wave ? _ring : _quad;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = kind == Kind.Wave ? _wave : additive ? _add : _alpha;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.enabled = false;
        var p = new Piece
        {
            kind = kind, t = go.transform, r = r, block = new MaterialPropertyBlock(),
            at = at, axis = axis, end = end, velocity = velocity, drag = drag,
            delay = delay, life = Mathf.Max(0.01f, life), size0 = size0, size1 = size1,
            color = color, edge = edge.a > 0f ? edge : color, shape = shape, thin0 = thin0, thin1 = thin1, hold = hold,
        };
        p.block.SetFloat(ShapeId, shape);
        p.block.SetFloat(SeedId, Random.Range(0f, 100f));
        _pieces.Add(p);
        if (kind == Kind.Ring || kind == Kind.Flat || kind == Kind.Wave)
            go.transform.SetPositionAndRotation(at, Quaternion.LookRotation(axis.sqrMagnitude > 0f ? axis : Vector3.forward));
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (!_cam) _cam = Camera.main;
        Vector3 camPos = _cam ? _cam.transform.position : Vector3.zero;
        Quaternion camRot = _cam ? _cam.transform.rotation : Quaternion.identity;
        bool alive = false;

        foreach (var p in _pieces)
        {
            p.age += dt;
            float t = (p.age - p.delay) / p.life;
            if (t >= 1f) { if (p.r.enabled) p.r.enabled = false; continue; }
            alive = true;
            if (t < 0f) continue;
            p.r.enabled = true;
            float grow = 1f - Mathf.Pow(1f - t, 3f);              // 확 퍼졌다가 느려짐
            float size = Mathf.Lerp(p.size0, p.size1, grow);
            float fade = p.kind == Kind.Billboard && p.shape >= 2f
                ? Mathf.Clamp01(t * 8f) * Mathf.Pow(1f - t, 1.6f)    // 연기: 짧게 짙어졌다가 천천히 옅어짐
                : Mathf.Pow(1f - Mathf.Clamp01((t - p.hold) / (1f - p.hold)), 1.5f);

            switch (p.kind)
            {
                case Kind.Ring:
                case Kind.Flat:
                case Kind.Wave:
                    // 링은 얕은 원뿔(옆에서 보면 C자), 맞은 자리의 링은 납작하게
                    p.t.localScale = new Vector3(size, size, size * (p.kind == Kind.Flat ? 0.05f : 0.4f));
                    p.block.SetFloat(ThinId, Mathf.Lerp(p.thin0, p.thin1, grow));
                    break;
                case Kind.Billboard:
                    if (p.velocity != Vector3.zero)
                    {
                        p.at += p.velocity * dt;
                        p.velocity *= Mathf.Exp(-p.drag * dt);
                    }
                    p.t.SetPositionAndRotation(p.at, camRot);
                    p.t.localScale = new Vector3(size, size, 1f);
                    break;
                case Kind.Beam:
                    Vector3 a = p.at, b = p.end;
                    Vector3 d = b - a;
                    float len = d.magnitude;
                    if (len < 1e-4f) break;
                    Vector3 x = d / len;
                    Vector3 toCam = camPos - (a + b) * 0.5f;
                    Vector3 y = Vector3.Cross(toCam, x);
                    if (y.sqrMagnitude < 1e-6f) y = Vector3.up;
                    y.Normalize();
                    Vector3 z = Vector3.Cross(x, y);
                    p.t.SetPositionAndRotation((a + b) * 0.5f, Quaternion.LookRotation(z, y));
                    p.t.localScale = new Vector3(len, size, 1f);
                    break;
            }

            var c = p.color;
            c.a *= fade;
            p.block.SetColor(ColorId, c);
            p.block.SetColor(EdgeId, p.edge);
            p.r.SetPropertyBlock(p.block);
        }

        if (_lightAge >= 0f && _light)
        {
            _lightAge += dt;
            _light.intensity = LightPeak * Mathf.Exp(-_lightAge * 26f);
            if (_lightAge > 0.2f) { _light.enabled = false; _lightAge = -1f; }
        }

        if (!alive) Destroy(gameObject);
    }

    // 가운데가 0인 1×1 판. uv.x는 가로(x), uv.y는 세로(y)
    static Mesh MakeQuad()
    {
        var m = new Mesh { name = "SniperQuad", hideFlags = HideFlags.HideAndDontSave };
        m.vertices = new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f) };
        m.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
        m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
        m.RecalculateBounds();
        return m;
    }

    // 원뿔 링: 안쪽 원(반지름 inner, z 0)에서 바깥 원(반지름 1, z -1)로 뒤로 젖혀짐. 총알 뒤로 끌리는 충격파 모양.
    // uv.x는 둘레(0~1), uv.y는 안(0) → 밖(1)
    static Mesh MakeRing(int segments, float inner)
    {
        var verts = new List<Vector3>();
        var uvs = new List<Vector2>();
        var tris = new List<int>();
        const int Rows = 4;
        for (int s = 0; s <= segments; s++)
        {
            float u = s / (float)segments;
            float ang = u * Mathf.PI * 2f;
            var rad = new Vector3(Mathf.Cos(ang), Mathf.Sin(ang), 0f);
            for (int r = 0; r <= Rows; r++)
            {
                float v = r / (float)Rows;
                float radius = Mathf.Lerp(inner, 1f, v);
                verts.Add(rad * radius + new Vector3(0f, 0f, -v * v));
                uvs.Add(new Vector2(u, v));
            }
        }
        for (int s = 0; s < segments; s++)
            for (int r = 0; r < Rows; r++)
            {
                int a = s * (Rows + 1) + r, b = a + Rows + 1;
                tris.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 });
            }
        var m = new Mesh { name = "SniperRing", hideFlags = HideFlags.HideAndDontSave };
        m.SetVertices(verts);
        m.SetUVs(0, uvs);
        m.SetTriangles(tris, 0);
        m.RecalculateBounds();
        return m;
    }
}
