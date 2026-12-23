using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Q 스킬 컷인: 빛 구슬을 모으는 동안(BeamSkill의 모으기 단계, 약 1.5초) 애니메이션식 소환 컷인을 보여 줍니다.
/// 1) 얼굴: 분홍 망점 바탕 위 얼굴 클로즈업
/// 2) 어둠: 화면이 검게 끊기고 붉은 잉크 줄기가 번짐
/// 3) 분출: 어두운 바탕에 캐릭터가 왼쪽 아래, 머리에서 오른쪽 위로 보라 잉크 줄기가 터져 나감
/// 4) 깨짐: 화면이 유리처럼 깨져 조각이 흩어지고, 뒤에 커다란 라벤더색 분신이 나타남
/// 그다음 빔이 뻗는 순간부터는 원래 빔 연출(임팩트 프레임 등)입니다.
/// 1 · 3 · 4컷은 맵 대신 Stylized/CutInBack 바탕을 깔고 캐릭터만 그립니다(빛 구슬은 숨김). 그동안 HUD는 숨깁니다.
/// 게임 시간은 멈추지 않고 모으는 시간도 원래와 같습니다. BeamSkill이 플레이어에 붙을 때 같이 붙어 씬은 고치지 않습니다. 수치는 모두 임시 값입니다.
/// </summary>
[DefaultExecutionOrder(125)] // BeamSkill(120)이 카메라를 잡은 뒤에 덮어씀
public class BeamCutscene : MonoBehaviour
{
    [Tooltip("Q를 쓸 때마다 컷인을 보여 줌")]
    public bool play = true;
    [Tooltip("모으는 시간 중 각 컷이 끝나는 지점 (0~1): 얼굴, 어둠, 분출. 나머지는 깨짐 컷")]
    [Range(0f, 1f)] public float faceEnd = 0.42f;
    [Range(0f, 1f)] public float darkEnd = 0.48f;
    [Range(0f, 1f)] public float burstEnd = 0.62f;

    [Header("1) 얼굴 (임시 값)")]
    [Tooltip("눈에서 카메라까지 (m): 시작 → 끝으로 천천히 다가감")]
    public float faceDistanceFrom = 1.7f;
    public float faceDistanceTo = 0.8f;
    [Tooltip("정면에서 옆으로 비스듬한 정도 (거리에 곱함)")]
    public float faceSide = -0.22f;
    [Tooltip("화면 기울기 (도)")]
    public float faceRoll = 6f;
    public float faceFov = 30f;
    public Color faceInner = new Color(1f, 0.5f, 0.68f);
    public Color faceOuter = new Color(0.78f, 0.1f, 0.38f);
    public Color faceDots = new Color(0.55f, 0.03f, 0.22f, 0.45f);

    [Header("2) 어둠 (임시 값)")]
    public Color darkStreak = new Color(0.95f, 0.1f, 0.25f);

    [Header("3 · 4) 분출 · 깨짐 (임시 값)")]
    [Tooltip("캐릭터 몸 가운데 기준 카메라 자리: 오른쪽, 위, 앞 (m). 앞에서 캐릭터를 바라봄")]
    public Vector3 wideOffset = new Vector3(0.5f, 0.15f, 2.6f);
    [Tooltip("카메라가 바라보는 곳: 캐릭터 몸 가운데 기준 오른쪽, 위, 앞 (m). 캐릭터가 화면 왼쪽 아래에 오게")]
    public Vector3 wideLook = new Vector3(-0.75f, 0.8f, -0.8f);
    public float wideFov = 50f;
    [Tooltip("깨짐 컷 동안 다가가는 정도 (m)")]
    public float widePush = 0.3f;
    public Color burstInner = new Color(0.22f, 0.24f, 0.28f);
    public Color burstOuter = new Color(0.13f, 0.14f, 0.19f);
    public Color burstStreak = new Color(0.22f, 0.08f, 0.55f);
    public Color shatterStreak = new Color(0.95f, 0.22f, 0.55f);

    [Header("분신 (임시 값)")]
    [Tooltip("캐릭터 몸 가운데 기준 분신 자리: 오른쪽, 위, 앞 (m)")]
    public Vector3 spiritOffset = new Vector3(-3.1f, 0.9f, -2.6f);
    [Tooltip("캐릭터 대비 분신 크기")]
    public float spiritScale = 4.6f;
    public Color spiritColor = new Color(0.84f, 0.76f, 1f);
    public Color spiritEdge = new Color(0.36f, 0.16f, 0.52f);

    [Header("유리 조각 (임시 값)")]
    public int shardCount = 46;
    public Color[] shardColors =
    {
        new Color(0.14f, 0.13f, 0.18f), new Color(0.14f, 0.13f, 0.18f), new Color(0.2f, 0.19f, 0.25f),
        new Color(0.95f, 0.25f, 0.55f), new Color(0.9f, 0.86f, 1f), new Color(1f, 0.62f, 0.82f),
    };

    [Header("화면 (임시 값)")]
    [Tooltip("컷이 바뀔 때 흰 번쩍임이 사라지는 시간 (초)")]
    public float flashTime = 0.1f;
    [Tooltip("집중선 · 잉크 줄기가 1초에 몇 번 새로 그려지는지 (애니메이션처럼 끊김)")]
    public float boilFps = 12f;

    /// <summary>컷인 중 (HUD를 숨기는 데 씀)</summary>
    public static bool Playing { get; private set; }

    enum Cut { None = -1, Face, Dark, Burst, Shatter }

    BeamSkill _skill;
    Camera _camera;
    Transform _head, _eyeL, _eyeR;
    Cut _cut = Cut.None;
    float _flash;

    // 캐릭터만 비어 있는 레이어로 옮겨 그 레이어만 그림
    int _layer = -1, _savedMask;
    CameraClearFlags _savedClear;
    Color _savedBackground;
    bool _isolated;
    readonly Dictionary<GameObject, int> _savedLayers = new Dictionary<GameObject, int>();
    GameObject _back, _front;
    Material _backMat, _frontMat, _flatMat, _edgeMat;
    MaterialPropertyBlock _props;
    Texture2D _white;

    // 분신: 캐릭터의 지금 자세를 굳힌 메시
    readonly List<Renderer> _bodyRenderers = new List<Renderer>();
    readonly Dictionary<SkinnedMeshRenderer, Mesh> _baked = new Dictionary<SkinnedMeshRenderer, Mesh>();

    // 유리 조각
    Mesh[] _shardMeshes;
    Vector3[] _shardStart, _shardVelocity, _shardSpin;
    float[] _shardSize;
    int[] _shardColor;

    static readonly int InnerId = Shader.PropertyToID("_Inner");
    static readonly int OuterId = Shader.PropertyToID("_Outer");
    static readonly int CenterId = Shader.PropertyToID("_Center");
    static readonly int BlackId = Shader.PropertyToID("_Black");
    static readonly int DotColorId = Shader.PropertyToID("_DotColor");
    static readonly int DotsId = Shader.PropertyToID("_Dots");
    static readonly int LineAmountId = Shader.PropertyToID("_LineAmount");
    static readonly int StreakColorId = Shader.PropertyToID("_StreakColor");
    static readonly int StreakFromId = Shader.PropertyToID("_StreakFrom");
    static readonly int StreakDirId = Shader.PropertyToID("_StreakDir");
    static readonly int StreakLenId = Shader.PropertyToID("_StreakLen");
    static readonly int StreakId = Shader.PropertyToID("_Streak");
    static readonly int StreakWidthId = Shader.PropertyToID("_StreakWidth");
    static readonly int SeedId = Shader.PropertyToID("_Seed");
    static readonly int ColorId = Shader.PropertyToID("_Color");
    static readonly int MainTexId = Shader.PropertyToID("_MainTex");
    static readonly int MainTexStId = Shader.PropertyToID("_MainTex_ST");
    static readonly int CutoffId = Shader.PropertyToID("_Cutoff");

    void Awake()
    {
        _skill = GetComponent<BeamSkill>();
        var orbit = TryGetComponent(out SimplePlayerMover mover) && mover.orbitCamera ? mover.orbitCamera : FindFirstObjectByType<PlayerOrbitCamera>();
        _camera = orbit ? orbit.GetComponent<Camera>() : Camera.main;
        _head = FindDeep(transform, "head");
        _eyeL = FindDeep(transform, "eye.L");
        _eyeR = FindDeep(transform, "eye.R");
        for (int i = 31; i >= 8 && _layer < 0; i--)
            if (string.IsNullOrEmpty(LayerMask.LayerToName(i))) _layer = i;
        Build();
    }

    void Build()
    {
        var shader = Resources.Load<Shader>("CutInBack");
        var flat = Resources.Load<Shader>("FlatSilhouette");
        if (shader == null || flat == null || _camera == null || _layer < 0) return;
        var quad = new Mesh { name = "CutInQuad" };
        quad.vertices = new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f) };
        quad.triangles = new[] { 0, 2, 1, 0, 3, 2 };
        quad.bounds = new Bounds(Vector3.zero, Vector3.one * 1000f); // 화면에 늘 보이는 것으로 침 (정점 위치는 셰이더가 화면에 맞춤)

        _backMat = new Material(shader) { renderQueue = 1000 };   // 맨 먼저: 바탕
        _frontMat = new Material(shader) { renderQueue = 4000 };  // 맨 나중: 화면을 덮는 검은 컷
        _back = Quad("CutInBack", quad, _backMat);
        _front = Quad("CutInFront", quad, _frontMat);

        _edgeMat = new Material(flat) { renderQueue = 1500 };     // 바탕 다음, 캐릭터보다 먼저 (분신은 캐릭터 뒤에): 테두리 먼저
        _flatMat = new Material(flat) { renderQueue = 1501 };     // 그 위에 몸
        _props = new MaterialPropertyBlock();
        BuildShards();
    }

    GameObject Quad(string name, Mesh mesh, Material material)
    {
        var go = new GameObject(name) { layer = _layer };
        go.transform.SetParent(_camera.transform, false);
        go.transform.localPosition = new Vector3(0f, 0f, 1f);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        go.SetActive(false);
        return go;
    }

    /// <summary>모서리가 3~5개인 날카로운 조각들과, 처음 자리 · 날아가는 방향 (카메라 기준)</summary>
    void BuildShards()
    {
        int n = Mathf.Max(0, shardCount);
        _shardMeshes = new Mesh[n];
        _shardStart = new Vector3[n];
        _shardVelocity = new Vector3[n];
        _shardSpin = new Vector3[n];
        _shardSize = new float[n];
        _shardColor = new int[n];
        var random = new System.Random(7);
        float R() => (float)random.NextDouble();
        for (int i = 0; i < n; i++)
        {
            int corners = 3 + random.Next(3);
            var v = new Vector3[corners + 1];
            var tris = new int[corners * 3];
            float a0 = R() * Mathf.PI * 2f;
            for (int c = 0; c < corners; c++)
            {
                float a = a0 + (c + R() * 0.6f) / corners * Mathf.PI * 2f;
                float len = Mathf.Lerp(0.35f, 1f, R()) * (c == 0 ? 1.6f : 1f); // 한 모서리는 길게 뾰족
                v[c + 1] = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * len * 0.5f;
                tris[c * 3] = 0;
                tris[c * 3 + 1] = c + 1;
                tris[c * 3 + 2] = (c + 1) % corners + 1;
            }
            var mesh = new Mesh { name = "Shard" + i, vertices = v, triangles = tris };
            mesh.RecalculateBounds();
            _shardMeshes[i] = mesh;
            // 화면 가운데 띠(잉크 줄기 둘레)에서 시작해 바깥 · 카메라 쪽으로 튐
            float along = Mathf.Lerp(-1.1f, 1.1f, R());
            float across = (R() - 0.5f) * 0.9f;
            _shardStart[i] = new Vector3(along * 0.95f, along * 0.45f + across * 1.1f, 2f);
            Vector3 out2 = new Vector3(_shardStart[i].x * 0.6f - across * 0.4f, _shardStart[i].y + across, 0f).normalized;
            _shardVelocity[i] = out2 * Mathf.Lerp(0.15f, 0.6f, R()) + Vector3.back * Mathf.Lerp(0f, 0.6f, R());
            _shardSpin[i] = new Vector3(R() - 0.5f, R() - 0.5f, R() - 0.5f) * 900f;
            _shardSize[i] = Mathf.Lerp(0.1f, 0.55f, R() * R());
            _shardColor[i] = random.Next(shardColors.Length);
        }
    }

    void OnDisable() => Stop();

    void OnDestroy()
    {
        Stop();
        foreach (var o in new Object[] { _back, _front, _backMat, _frontMat, _flatMat, _edgeMat, _shardMat, _white }) if (o) Destroy(o);
        foreach (var mesh in _baked.Values) if (mesh) Destroy(mesh);
        if (_shardMeshes != null) foreach (var mesh in _shardMeshes) if (mesh) Destroy(mesh);
    }

    void LateUpdate()
    {
        if (GameMenu.IsOpen || _skill == null || _camera == null || _backMat == null) return;
        float dt = Time.unscaledDeltaTime;
        _flash = Mathf.MoveTowards(_flash, 0f, dt / Mathf.Max(0.01f, flashTime));

        bool want = play && _skill.enabled && _skill.Charging;
        if (!want)
        {
            if (Playing) Stop();
            return;
        }
        if (!Playing) Begin();

        float p = _skill.ChargeProgress;
        Cut cut = p < faceEnd ? Cut.Face : p < darkEnd ? Cut.Dark : p < burstEnd ? Cut.Burst : Cut.Shatter;
        if (cut != _cut)
        {
            if (cut != Cut.Dark) _flash = 1f;
            if (cut == Cut.Dark) Sfx.Play("Beam_Dark");
            else if (cut == Cut.Shatter) Sfx.Play("Beam_Shatter");
            _cut = cut;
        }
        float seed = Mathf.Floor(Time.time * Mathf.Max(1f, boilFps));
        _backMat.SetFloat(SeedId, seed);
        _frontMat.SetFloat(SeedId, seed);
        _front.SetActive(cut == Cut.Dark);

        Forward(out Vector3 fwd, out Vector3 right);
        var t = _camera.transform;
        switch (cut)
        {
            case Cut.Face:
            {
                float k = Ease(p / Mathf.Max(0.01f, faceEnd));
                Vector3 eyes = Eyes();
                float dist = Mathf.Lerp(faceDistanceFrom, faceDistanceTo, k);
                Vector3 look = eyes - Vector3.up * (0.16f * (1f - k)); // 처음엔 상반신(팔이 올라오는 모습), 점점 얼굴로
                Vector3 pos = look + fwd * dist + right * (faceSide * dist) - Vector3.up * 0.05f;
                t.SetPositionAndRotation(pos, Quaternion.LookRotation(look - pos, Vector3.up) * Quaternion.Euler(0f, 0f, faceRoll));
                _camera.fieldOfView = faceFov;
                Background(faceInner, faceOuter, View(eyes), 0f);
                _backMat.SetColor(DotColorId, faceDots);
                _backMat.SetFloat(DotsId, 1f);
                _backMat.SetFloat(StreakId, 0f);
                break;
            }
            case Cut.Dark:
            {
                // 화면 전체를 덮는 검은 컷 (카메라는 다음 컷 자리로 미리 옮겨 둠)
                float k = (p - faceEnd) / Mathf.Max(0.01f, darkEnd - faceEnd);
                WideCamera(fwd, right, 0f);
                _frontMat.SetFloat(BlackId, 1f);
                _frontMat.SetFloat(DotsId, 0f);
                _frontMat.SetFloat(LineAmountId, 0f);
                Streak(_frontMat, new Vector2(0.38f, 0.42f), new Vector2(0.62f, 0.62f), Mathf.Lerp(0.4f, 1f, Ease(k)), darkStreak, 0.035f);
                break;
            }
            default:
            {
                float k = cut == Cut.Burst ? 0f : Ease((p - burstEnd) / Mathf.Max(0.01f, 1f - burstEnd));
                WideCamera(fwd, right, k);
                Vector3 head = Eyes();
                // 잉크 줄기는 머리에서 화면 오른쪽 위(분신 쪽)로
                Vector2 from = View(head);
                Vector2 to = from + new Vector2(0.55f, 0.5f);
                Background(burstInner, burstOuter, View(head), 0f);
                _backMat.SetColor(DotColorId, new Color(0f, 0f, 0f, 0.18f));
                _backMat.SetFloat(DotsId, 0.6f);
                if (cut == Cut.Burst)
                {
                    float g = Ease((p - darkEnd) / Mathf.Max(0.01f, burstEnd - darkEnd));
                    Streak(_backMat, from, to, Mathf.Lerp(0.2f, 1f, g), burstStreak, 0.07f);
                }
                else
                {
                    Streak(_backMat, from, to, 1.05f, shatterStreak, 0.06f);
                    DrawSpirit(fwd, right, Ease(k * 3f));
                    DrawShards(k);
                }
                break;
            }
        }
    }

    void Begin()
    {
        Playing = true;
        _cut = Cut.None;
        Isolate(true);
        _bodyRenderers.Clear();
        foreach (var r in GetComponentsInChildren<Renderer>(false))
        {
            if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
            if (r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly) continue;
            if (r is SkinnedMeshRenderer || (r is MeshRenderer && r.TryGetComponent(out MeshFilter mf) && mf.sharedMesh)) _bodyRenderers.Add(r);
        }
    }

    /// <summary>컷신을 끊고 카메라 · 캐릭터를 원래대로 되돌림 (재생 중이 아니면 아무 일도 없음)</summary>
    public void Stop()
    {
        Isolate(false);
        if (_front) _front.SetActive(false);
        _cut = Cut.None;
        Playing = false;
    }

    void WideCamera(Vector3 fwd, Vector3 right, float push)
    {
        Vector3 feet = transform.position;
        Vector3 pos = feet + right * wideOffset.x + Vector3.up * wideOffset.y + fwd * wideOffset.z;
        Vector3 look = feet + right * wideLook.x + Vector3.up * wideLook.y + fwd * wideLook.z;
        pos += (look - pos).normalized * widePush * push;
        _camera.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look - pos, Vector3.up));
        _camera.fieldOfView = wideFov;
    }

    void Background(Color inner, Color outer, Vector2 center, float lines)
    {
        _backMat.SetColor(InnerId, inner);
        _backMat.SetColor(OuterId, outer);
        _backMat.SetVector(CenterId, new Vector4(center.x, center.y, 0f, 0f));
        _backMat.SetFloat(BlackId, 0f);
        _backMat.SetFloat(LineAmountId, lines);
    }

    void Streak(Material m, Vector2 from, Vector2 to, float grow, Color color, float width)
    {
        float aspect = _camera.aspect;
        Vector2 d = to - from;
        d.x *= aspect;
        m.SetVector(StreakFromId, new Vector4(from.x, from.y, 0f, 0f));
        m.SetVector(StreakDirId, new Vector4(d.x, d.y, 0f, 0f));
        m.SetFloat(StreakLenId, Mathf.Max(0.1f, d.magnitude));
        m.SetFloat(StreakId, grow);
        m.SetColor(StreakColorId, color);
        m.SetFloat(StreakWidthId, width);
    }

    Vector2 View(Vector3 world)
    {
        Vector3 v = _camera.WorldToViewportPoint(world);
        return v.z > 0f ? new Vector2(v.x, v.y) : new Vector2(0.5f, 0.5f);
    }

    /// <summary>분신이 놓이는 변환: 캐릭터를 발 기준으로 키워 뒤쪽으로 옮김</summary>
    Matrix4x4 SpiritMatrix(Vector3 fwd, Vector3 right, float grow)
    {
        Vector3 feet = transform.position;
        Vector3 at = feet + right * spiritOffset.x + Vector3.up * spiritOffset.y + fwd * spiritOffset.z;
        at += Vector3.up * (Mathf.Sin(Time.time * 2.2f) * 0.06f);
        float s = spiritScale * Mathf.Lerp(0.82f, 1f, grow);
        return Matrix4x4.TRS(at, Quaternion.identity, Vector3.one * s) * Matrix4x4.Translate(-feet);
    }

    Vector3 SpiritPoint(Vector3 world, Vector3 fwd, Vector3 right) => SpiritMatrix(fwd, right, 1f).MultiplyPoint3x4(world);

    /// <summary>캐릭터의 지금 자세를 굳혀 커다란 라벤더색 분신으로 그림 (어두운 테두리 + 밝은 몸)</summary>
    void DrawSpirit(Vector3 fwd, Vector3 right, float grow)
    {
        Matrix4x4 place = SpiritMatrix(fwd, right, grow);
        Vector3 center = SpiritPoint(Eyes() - Vector3.up * 0.5f, fwd, right);
        Matrix4x4 edge = Matrix4x4.Translate(center) * Matrix4x4.Scale(Vector3.one * 1.035f) * Matrix4x4.Translate(-center) * place;
        Color body = spiritColor;
        body.a = grow * 0.85f; // 살짝 비치는 분신
        Color rim = spiritEdge;
        rim.a = grow;
        foreach (var r in _bodyRenderers)
        {
            if (!r || !r.enabled || !r.gameObject.activeInHierarchy) continue;
            Mesh mesh;
            Matrix4x4 matrix;
            if (r is SkinnedMeshRenderer skinned)
            {
                if (!skinned.sharedMesh) continue;
                if (!_baked.TryGetValue(skinned, out mesh) || !mesh)
                {
                    mesh = new Mesh { name = skinned.name + "_Spirit" };
                    mesh.MarkDynamic();
                    _baked[skinned] = mesh;
                }
                skinned.BakeMesh(mesh, true);
                matrix = Matrix4x4.TRS(skinned.transform.position, skinned.transform.rotation, Vector3.one);
            }
            else
            {
                mesh = r.GetComponent<MeshFilter>().sharedMesh;
                matrix = r.transform.localToWorldMatrix;
            }
            var materials = r.sharedMaterials;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                Material source = materials.Length > 0 ? materials[Mathf.Min(s, materials.Length - 1)] : null;
                AlphaCut(source);
                _props.SetColor(ColorId, rim);
                Graphics.DrawMesh(mesh, edge * matrix, _edgeMat, _layer, _camera, s, _props, false, false);
            }
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                Material source = materials.Length > 0 ? materials[Mathf.Min(s, materials.Length - 1)] : null;
                AlphaCut(source);
                _props.SetColor(ColorId, body);
                Graphics.DrawMesh(mesh, place * matrix, _flatMat, _layer, _camera, s, _props, false, false);
            }
        }
    }

    /// <summary>머리카락처럼 알파로 잘라 내는 재질은 그 텍스처의 알파로 똑같이 잘라 냄</summary>
    void AlphaCut(Material source)
    {
        _props.Clear();
        string texName = source && source.HasProperty("_BaseMap") ? "_BaseMap" : source && source.HasProperty("_MainTex") ? "_MainTex" : null;
        Texture tex = texName != null ? source.GetTexture(texName) : null;
        bool alpha = source && (source.IsKeywordEnabled("_ALPHATEST_ON") || source.renderQueue >= 2450
                                || (source.HasProperty("_AlphaClip") && source.GetFloat("_AlphaClip") > 0.5f));
        if (tex != null && alpha)
        {
            Vector2 scale = source.GetTextureScale(texName), offset = source.GetTextureOffset(texName);
            _props.SetTexture(MainTexId, tex);
            _props.SetVector(MainTexStId, new Vector4(scale.x, scale.y, offset.x, offset.y));
            _props.SetFloat(CutoffId, source.HasProperty("_Cutoff") ? Mathf.Max(0.05f, source.GetFloat("_Cutoff")) : 0.5f);
        }
        else
        {
            _props.SetTexture(MainTexId, Texture2D.whiteTexture);
            _props.SetVector(MainTexStId, new Vector4(1f, 1f, 0f, 0f));
            _props.SetFloat(CutoffId, -1f);
        }
    }

    /// <summary>유리 조각: 잉크 줄기 둘레에서 깨져 바깥 · 카메라 쪽으로 돌며 흩어짐 (화면 맨 앞)</summary>
    void DrawShards(float k)
    {
        if (_shardMeshes == null) return;
        var cam = _camera.transform;
        float fly = 1f - (1f - k) * (1f - k);   // 처음에 빨리 튀고 점점 느려짐
        float halfH = Mathf.Tan(_camera.fieldOfView * 0.5f * Mathf.Deg2Rad) * 2f; // 깊이 2 m에서 화면 절반 높이
        for (int i = 0; i < _shardMeshes.Length; i++)
        {
            Vector3 local = _shardStart[i];
            local.x *= halfH * _camera.aspect;
            local.y *= halfH;
            local += _shardVelocity[i] * fly * 1.3f;
            if (local.z < 0.3f) continue;
            Quaternion spin = Quaternion.Euler(_shardSpin[i] * (0.15f + fly));
            Matrix4x4 m = cam.localToWorldMatrix * Matrix4x4.TRS(local, spin, Vector3.one * _shardSize[i] * Mathf.Lerp(0.6f, 1f, fly));
            _props.Clear();
            _props.SetTexture(MainTexId, Texture2D.whiteTexture);
            _props.SetVector(MainTexStId, new Vector4(1f, 1f, 0f, 0f));
            _props.SetFloat(CutoffId, -1f);
            _props.SetColor(ColorId, shardColors[_shardColor[i] % shardColors.Length]);
            Graphics.DrawMesh(_shardMeshes[i], m, ShardMaterial(), _layer, _camera, 0, _props, false, false);
        }
    }

    Material _shardMat;
    Material ShardMaterial()
    {
        if (_shardMat == null) _shardMat = new Material(_flatMat) { renderQueue = 3990 }; // 캐릭터 · 분신 위
        return _shardMat;
    }

    /// <summary>캐릭터만 그리고 맵 · 하늘 · 빛 구슬은 빼거나(on), 원래대로 돌려놓음</summary>
    void Isolate(bool on)
    {
        if (on == _isolated || _camera == null) return;
        if (on && (_layer < 0 || _back == null)) return;
        _isolated = on;
        if (on)
        {
            _savedLayers.Clear();
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                var go = r.gameObject;
                // 콜라이더가 붙은 오브젝트는 충돌 · 조준이 바뀌지 않게 그대로 둠
                if (_savedLayers.ContainsKey(go) || go.GetComponent<Collider>()) continue;
                _savedLayers.Add(go, go.layer);
            }
            foreach (var go in _savedLayers.Keys) go.layer = _layer;
            _savedMask = _camera.cullingMask;
            _savedClear = _camera.clearFlags;
            _savedBackground = _camera.backgroundColor;
            _camera.cullingMask = 1 << _layer;
            _camera.clearFlags = CameraClearFlags.SolidColor; // 하늘이 바탕을 덮지 않게
            _camera.backgroundColor = Color.black;
            _back.SetActive(true);
        }
        else
        {
            foreach (var pair in _savedLayers) if (pair.Key) pair.Key.layer = pair.Value;
            _savedLayers.Clear();
            _camera.cullingMask = _savedMask;
            _camera.clearFlags = _savedClear;
            _camera.backgroundColor = _savedBackground;
            if (_back) _back.SetActive(false);
        }
    }

    Vector3 Eyes()
    {
        if (_eyeL && _eyeR) return (_eyeL.position + _eyeR.position) * 0.5f;
        Forward(out Vector3 fwd, out _);
        if (_head) return _head.position + Vector3.up * 0.07f + fwd * 0.06f;
        return transform.position + Vector3.up * 1.45f + fwd * 0.08f;
    }

    void Forward(out Vector3 fwd, out Vector3 right)
    {
        fwd = _skill.BeamDirection;
        fwd.y = 0f;
        fwd = fwd.sqrMagnitude > 1e-4f ? fwd.normalized : transform.forward;
        right = Vector3.Cross(Vector3.up, fwd);
    }

    static float Ease(float x)
    {
        x = Mathf.Clamp01(x);
        return x * x * (3f - 2f * x);
    }

    static Transform FindDeep(Transform root, string name)
    {
        if (root.name == name) return root;
        foreach (Transform child in root)
        {
            var found = FindDeep(child, name);
            if (found) return found;
        }
        return null;
    }

    void OnGUI()
    {
        if (Event.current.type != EventType.Repaint || _flash <= 0f || KillSilhouette.Playing) return;
        GUI.depth = -40;
        if (_white == null)
        {
            _white = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            _white.SetPixel(0, 0, Color.white);
            _white.Apply();
        }
        var old = GUI.color;
        GUI.color = new Color(1f, 1f, 1f, _flash * _flash * 0.85f);
        GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), _white);
        GUI.color = old;
    }
}
