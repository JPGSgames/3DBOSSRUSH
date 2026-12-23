using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

/// <summary>
/// SceneryLook 설정을 게임에 적용합니다. 플레이가 시작되면 스스로 만들어지므로 씬은 고치지 않습니다.
/// 셰이더 전역 값, SSAO · 블룸 켜기/끄기, 모서리 선에 필요한 깊이 · 법선 요청, 빛줄기 · 먼지를 맡습니다.
/// </summary>
public class SceneryDriver : MonoBehaviour
{
    // x: 텍스처 끔, y: 구석 어두움, z: 모서리 선, w: 닳은 모서리 (셰이더 SceneryCommon.hlsl)
    static readonly int Main = Shader.PropertyToID("_SceneryMain");
    // x: 선 두께(px), y: 옅어지기 시작(m), z: 사라짐(m)
    static readonly int Line = Shader.PropertyToID("_SceneryLine");
    // x: 어두워지기 시작하는 월드 x, y: 완전히 검어지는 거리(m), z: 켬 (셰이더 GateDark.hlsl)
    static readonly int GateDark = Shader.PropertyToID("_GateDark");
    // 크레파스 룩: 풍경 결(전역)과 화면 패스(머티리얼)
    static readonly int CrayonMain = Shader.PropertyToID("_CrayonMain");
    static readonly int CrayonLook = Shader.PropertyToID("_CrayonLook");
    static readonly int PaperParams = Shader.PropertyToID("_PaperParams");
    static readonly int GradeA = Shader.PropertyToID("_GradeA");
    static readonly int GradeB = Shader.PropertyToID("_GradeB");

    // 모서리를 찾는 셰이더가 읽을 깊이 · 법선을 만들도록 요청만 하는 패스
    class RequestNormals : ScriptableRenderPass
    {
        public RequestNormals()
        {
            renderPassEvent = RenderPassEvent.BeforeRenderingOpaques;
            ConfigureInput(ScriptableRenderPassInput.Depth | ScriptableRenderPassInput.Normal);
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame) { }
    }

    SceneryLook _look;
    RequestNormals _request;
    CrayonScreen _screen;
    Bloom _bloom;
    Transform _air;       // 빛줄기 · 번짐 · 먼지
    Material _shaftMaterial, _dustMaterial, _glowMaterial;
    Mesh _shafts, _dust, _glow;
    (Vector3, Vector3, float, float, int, Vector3) _built;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        var look = Resources.Load<SceneryLook>("Scenery/SceneryLook");
        if (!look) return;
        var go = new GameObject("SceneryDriver");
        DontDestroyOnLoad(go);
        go.AddComponent<SceneryDriver>()._look = look;
    }

    void OnEnable() => RenderPipelineManager.beginCameraRendering += OnCamera;

    void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= OnCamera;
        Shader.SetGlobalVector(Main, Vector4.zero);
        Shader.SetGlobalVector(CrayonMain, Vector4.zero);
        Shader.SetGlobalVector(GateDark, Vector4.zero);
        // 메뉴에서 플레이를 끝내면 꺼진 채 에셋에 남지 않게
        if (_look && _look.ambientOcclusion) _look.ambientOcclusion.SetActive(_look.corners);
    }

    void Start()
    {
        var volume = FindFirstObjectByType<Volume>();
        // profile은 실행 중에만 쓰는 복사본이라 원본 에셋은 바뀌지 않음
        if (volume && volume.profile.TryGet(out Bloom bloom)) _bloom = bloom;
        Apply();
    }

    void LateUpdate() => Apply();

    void OnCamera(ScriptableRenderContext context, Camera camera)
    {
        if (camera.cameraType != CameraType.Game || !_look || RenderBudget.WorldHidden) return;
        var renderer = camera.GetUniversalAdditionalCameraData().scriptableRenderer;
        if (renderer == null) return;
        if (_look.lines || _look.surface) renderer.EnqueuePass(_request ??= new RequestNormals());
        if (_look.paper || _look.grade)
        {
            if (_screen == null)
            {
                var shader = Resources.Load<Shader>("CrayonScreen");
                var tex = Resources.Load<Texture>("Crayon/Paper");
                if (shader && tex) _screen = new CrayonScreen(shader, tex);
            }
            if (_screen != null) renderer.EnqueuePass(_screen);
        }
    }

    /// <summary>설정을 지금 바로 반영 (LateUpdate에서 매 프레임, 캡처 도구에서는 직접)</summary>
    public void Apply()
    {
        if (!_look) return;
        Shader.SetGlobalVector(Main, new Vector4(
            _look.surface ? 0f : 1f,
            _look.corners ? _look.cornerStrength : 0f,
            _look.lines ? _look.lineStrength : 0f,
            _look.surface ? _look.edgeWear : 0f));
        Shader.SetGlobalVector(Line, new Vector4(_look.lineWidth, _look.lineFadeStart, _look.lineFadeEnd, 0f));
        Shader.SetGlobalVector(GateDark, new Vector4(_look.gateX, _look.gateDarkLength, _look.gateDark ? 1f : 0f, 0f));
        Shader.SetGlobalVector(CrayonMain, new Vector4(
            _look.colorVariation ? _look.variationStrength : 0f,
            _look.midTone ? _look.midToneStrength : 0f,
            _look.wax ? _look.waxStrength : 0f,
            _look.waxGap));
        Shader.SetGlobalVector(CrayonLook, new Vector4(_look.overpaintEdge, _look.paperBrightness, _look.midToneWidth, _look.waxStrokeScale));
        if (_screen != null)
        {
            var m = _screen.material;
            m.SetVector(PaperParams, new Vector4(_look.paper ? _look.paperStrength : 0f, _look.paperScale, 0f, 0f));
            m.SetVector(GradeA, new Vector4(_look.grade ? _look.gradeStrength : 0f, _look.gradeWarm, _look.gradeSaturation, _look.gradeFade));
            m.SetVector(GradeB, new Vector4(_look.gradeVignette, _look.gradeGlow, _look.gradeContrast, 0f));
        }

        bool occlusion = _look.corners && !RenderBudget.WorldHidden;
        if (_look.ambientOcclusion && _look.ambientOcclusion.isActive != occlusion)
            _look.ambientOcclusion.SetActive(occlusion);

        if (_bloom)
        {
            _bloom.active = _look.bloom;
            _bloom.intensity.Override(_look.bloomIntensity);
            _bloom.threshold.Override(_look.bloomThreshold);
        }

        var key = (_look.archPosition, _look.shaftDirection, _look.shaftLength, _look.archWidth, _look.dustCount, _look.glowPosition);
        if (!_air || !key.Equals(_built)) { Build(); _built = key; }
        if (_air.gameObject.activeSelf != _look.shafts) _air.gameObject.SetActive(_look.shafts);
        // 문 뒤가 어두우면 통로 끝의 빛 번짐도 끔
        var glow = _air.Find("Glow");
        if (glow && glow.gameObject.activeSelf == _look.gateDark) glow.gameObject.SetActive(!_look.gateDark);
        // 빛줄기만 따로 끔 (먼지는 그대로)
        var beams = _air.Find("Shafts");
        if (beams && beams.gameObject.activeSelf != _look.shaftBeams) beams.gameObject.SetActive(_look.shaftBeams);
        if (_shaftMaterial) _shaftMaterial.SetFloat("_Intensity", 0.36f * _look.shaftStrength);
    }

    // ---------------- 빛줄기 · 먼지 ----------------

    void Build()
    {
        if (_air) Destroy(_air.gameObject);
        _air = new GameObject("SceneryAir").transform;
        _air.SetParent(transform, false);

        var shaftShader = Resources.Load<Shader>("LightShaft");
        var dustShader = Resources.Load<Shader>("DustMotes");
        if (!shaftShader || !dustShader) return;
        if (!_shaftMaterial) _shaftMaterial = new Material(shaftShader);
        if (!_dustMaterial) _dustMaterial = new Material(dustShader);
        if (!_glowMaterial)
        {
            _glowMaterial = new Material(dustShader);
            _glowMaterial.SetFloat("_Fixed", 1f);
            _glowMaterial.SetFloat("_Intensity", 0.7f);
            _glowMaterial.SetColor("_Color", new Color(1.2f, 0.95f, 0.68f));
        }

        _shafts = Shafts(_shafts);
        // 통로 끝의 번짐 하나 + 아치 앞의 옅은 아지랑이 (아치 안쪽 모양이 하얗게 묻히지 않게 약하게)
        _glow = Quads(_glow, new[] { _look.glowPosition }, new[] { new Vector2(_look.archWidth * 1.6f, 0f) });
        var random = new System.Random(5);
        float R() => (float)random.NextDouble();
        var position = new Vector3[_look.dustCount];
        var shape = new Vector2[_look.dustCount];
        for (int i = 0; i < position.Length; i++)
        {
            position[i] = new Vector3(R(), R(), R());
            shape[i] = new Vector2(Mathf.Lerp(0.05f, 0.14f, R() * R()), R());
        }
        _dust = Quads(_dust, position, shape);
        Add("Shafts", _shafts, _shaftMaterial);
        Add("Glow", _glow, _glowMaterial);
        Add("Dust", _dust, _dustMaterial);
    }

    void Add(string name, Mesh mesh, Material material)
    {
        var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(_air, false);
        go.GetComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
    }

    // 셰이더가 정점을 옮기므로 화면 밖 판정이 되지 않게 큰 범위를 줌
    static readonly Bounds Huge = new(Vector3.zero, Vector3.one * 2000f);

    Mesh Shafts(Mesh mesh)
    {
        if (!mesh) mesh = new Mesh { name = "Shafts" };
        mesh.Clear();
        var v = new System.Collections.Generic.List<Vector3>();
        var n = new System.Collections.Generic.List<Vector3>();
        var uv = new System.Collections.Generic.List<Vector2>();
        var shape = new System.Collections.Generic.List<Vector2>();
        var t = new System.Collections.Generic.List<int>();
        Vector3 forward = _look.shaftDirection.normalized;
        Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
        // 가로 위치(입구 폭 기준), 높이, 폭, 길이, 벌어짐
        var beams = new (float x, float y, float w, float len, float spread)[]
        {
            (-0.34f, 0.20f, 0.26f, 0.82f, -0.42f), (-0.14f, 0.42f, 0.34f, 1.00f, -0.16f),
            (0.10f, 0.34f, 0.20f, 0.92f, 0.07f), (0.32f, 0.22f, 0.30f, 0.86f, 0.34f),
            (0.00f, 0.12f, 0.50f, 0.68f, 0.00f),
        };
        for (int i = 0; i < beams.Length; i++)
        {
            var b = beams[i];
            Vector3 start = _look.archPosition + right * (b.x * _look.archWidth) + Vector3.up * (b.y * _look.archWidth);
            Vector3 axis = (forward + right * b.spread).normalized;
            const int Steps = 8;
            int first = v.Count;
            for (int s = 0; s <= Steps; s++)
            {
                float a = (float)s / Steps;
                Vector3 p = start + axis * (a * _look.shaftLength * b.len);
                for (int side = -1; side <= 1; side += 2)
                {
                    v.Add(p); n.Add(axis);
                    uv.Add(new Vector2(side, a));
                    shape.Add(new Vector2(b.w * _look.archWidth, i * 1.7f));
                }
            }
            for (int s = 0; s < Steps; s++)
            {
                int k = first + s * 2;
                t.AddRange(new[] { k, k + 1, k + 2, k + 1, k + 3, k + 2 });
            }
        }
        mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv); mesh.SetUVs(1, shape);
        mesh.SetTriangles(t, 0);
        mesh.bounds = Huge;
        return mesh;
    }

    static Mesh Quads(Mesh mesh, Vector3[] position, Vector2[] shape)
    {
        if (!mesh) mesh = new Mesh { name = "Motes" };
        mesh.Clear();
        var v = new Vector3[position.Length * 4];
        var uv = new Vector2[v.Length];
        var s = new Vector2[v.Length];
        var t = new int[position.Length * 6];
        for (int i = 0; i < position.Length; i++)
        {
            for (int c = 0; c < 4; c++)
            {
                v[i * 4 + c] = position[i];
                uv[i * 4 + c] = new Vector2(c % 2 * 2 - 1, c / 2 * 2 - 1);
                s[i * 4 + c] = shape[i];
            }
            int k = i * 4;
            new[] { k, k + 2, k + 1, k + 1, k + 2, k + 3 }.CopyTo(t, i * 6);
        }
        mesh.vertices = v; mesh.uv = uv; mesh.uv2 = s;
        mesh.triangles = t;
        mesh.bounds = Huge;
        return mesh;
    }
}
