using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 카메라와 캐릭터 사이를 가리는 벽 · 기둥을 반투명하게 만듭니다 (PlayerOrbitCamera.seeThroughWalls와 짝).
/// 카메라에서 캐릭터 쪽으로 구를 쏴서 걸린 물체의 MeshRenderer를, 그동안만 투명 재질 복사본으로 바꿔 서서히 옅게 했다가 돌려 놓습니다.
/// URP Lit 계열 재질은 그대로 투명으로 바꾸고, 그 밖의 셰이더는 C/SeeThroughWall(텍스처 + 간단한 빛)로 대신 그립니다.
/// 캐릭터가 서 있는 바닥과 보스는 건드리지 않습니다. 플레이가 시작되면 카메라에 자동으로 붙어 씬은 고치지 않습니다.
/// </summary>
[DefaultExecutionOrder(130)] // 카메라 위치가 다 정해진 뒤 (자유시점 → 빔 연출 카메라 순)
public class CameraOccluderFade : MonoBehaviour
{
    [Tooltip("가리는 물체를 찾는 구의 반지름 (m)")]
    public float probeRadius = 0.35f;
    [Tooltip("옅어지거나 돌아오는 데 걸리는 시간 (초)")]
    public float fadeTime = 0.15f;

    class Faded
    {
        public Material[] original, faded;
        public Color[] baseColors;
        public int[] colorIds;
        public float alpha = 1f;
        public bool wanted;
    }

    PlayerOrbitCamera _orbit;
    Shader _fallback;
    readonly Dictionary<Renderer, Faded> _faded = new Dictionary<Renderer, Faded>();
    readonly List<Renderer> _remove = new List<Renderer>();
    readonly List<Renderer> _found = new List<Renderer>();
    readonly RaycastHit[] _hits = new RaycastHit[32];

    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int ColorId = Shader.PropertyToID("_Color");

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        foreach (var orbit in FindObjectsByType<PlayerOrbitCamera>(FindObjectsSortMode.None))
            if (!orbit.TryGetComponent(out CameraOccluderFade _)) orbit.gameObject.AddComponent<CameraOccluderFade>();
    }

    void Awake()
    {
        _orbit = GetComponent<PlayerOrbitCamera>();
        _fallback = Resources.Load<Shader>("SeeThroughWall");
    }

    void OnDisable()
    {
        foreach (var pair in _faded) Restore(pair.Key, pair.Value);
        _faded.Clear();
    }

    void LateUpdate()
    {
        foreach (var f in _faded.Values) f.wanted = false;
        if (_orbit && _orbit.seeThroughWalls && _orbit.target) FindOccluders();

        float step = Time.unscaledDeltaTime / Mathf.Max(0.01f, fadeTime);
        _remove.Clear();
        foreach (var pair in _faded)
        {
            Renderer r = pair.Key;
            Faded f = pair.Value;
            if (!r) { _remove.Add(r); continue; }
            f.alpha = Mathf.MoveTowards(f.alpha, f.wanted ? _orbit.wallAlpha : 1f, step);
            if (f.alpha >= 1f && !f.wanted) { Restore(r, f); _remove.Add(r); continue; }
            for (int i = 0; i < f.faded.Length; i++)
            {
                if (!f.faded[i] || f.colorIds[i] == 0) continue;
                Color c = f.baseColors[i];
                c.a *= f.alpha;
                f.faded[i].SetColor(f.colorIds[i], c);
            }
        }
        foreach (var r in _remove) _faded.Remove(r);
    }

    /// <summary>카메라에서 캐릭터 가슴 · 허리 쪽으로 구를 쏴서 사이에 있는 물체(카메라가 파묻힌 벽 포함)를 찾음</summary>
    void FindOccluders()
    {
        Transform target = _orbit.target;
        Vector3 eye = transform.position;
        Collider ground = null;
        if (Physics.Raycast(target.position + Vector3.up * 0.5f, Vector3.down, out RaycastHit below, 2f, ~0, QueryTriggerInteraction.Ignore))
            ground = below.collider;

        Probe(eye, _orbit.Pivot, target, ground);
        Probe(eye, target.position + Vector3.up * 0.4f, target, ground);
    }

    void Probe(Vector3 eye, Vector3 point, Transform target, Collider ground)
    {
        Vector3 toPoint = point - eye;
        float length = toPoint.magnitude - probeRadius;
        if (length <= 0.01f) return;
        int count = Physics.SphereCastNonAlloc(eye, probeRadius, toPoint.normalized, _hits, length, _orbit.obstacleMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Collider c = _hits[i].collider;
            if (c == null || c == ground || c.transform.IsChildOf(target) || c.GetComponentInParent<BossTarget>()) continue;
            _found.Clear();
            c.GetComponentsInChildren(_found);
            if (_found.Count == 0)
            {
                var parent = c.GetComponentInParent<MeshRenderer>();
                if (parent) _found.Add(parent);
            }
            foreach (var r in _found) Want(r);
        }
    }

    void Want(Renderer r)
    {
        if (!(r is MeshRenderer) || !r.enabled) return;
        if (_faded.TryGetValue(r, out Faded f)) { f.wanted = true; return; }

        var original = r.sharedMaterials;
        f = new Faded
        {
            original = original,
            faded = new Material[original.Length],
            baseColors = new Color[original.Length],
            colorIds = new int[original.Length],
            wanted = true,
        };
        for (int i = 0; i < original.Length; i++)
            f.faded[i] = MakeTransparent(original[i], out f.baseColors[i], out f.colorIds[i]);
        r.sharedMaterials = f.faded;
        _faded.Add(r, f);
    }

    void Restore(Renderer r, Faded f)
    {
        if (r) r.sharedMaterials = f.original;
        foreach (var m in f.faded) if (m) Destroy(m);
    }

    /// <summary>재질의 투명 복사본. URP Lit 계열은 표면을 Transparent로 바꾸고, 그 밖은 대신 그릴 셰이더로 텍스처 · 색만 옮김</summary>
    Material MakeTransparent(Material source, out Color baseColor, out int colorId)
    {
        baseColor = Color.white;
        colorId = 0;
        if (source == null) return null;

        Material m;
        if (source.HasProperty("_Surface"))
        {
            m = new Material(source) { name = source.name + " (SeeThrough)" };
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            if (m.HasProperty("_SrcBlendAlpha"))
            {
                m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
                m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            }
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            m.DisableKeyword("_ALPHAMODULATE_ON");
            m.renderQueue = (int)RenderQueue.Transparent;
        }
        else if (_fallback != null)
        {
            m = new Material(_fallback) { name = source.name + " (SeeThrough)" };
            string tex = source.HasProperty("_BaseMap") ? "_BaseMap" : source.HasProperty("_MainTex") ? "_MainTex" : null;
            if (tex != null && source.GetTexture(tex))
            {
                m.SetTexture("_BaseMap", source.GetTexture(tex));
                m.SetTextureScale("_BaseMap", source.GetTextureScale(tex));
                m.SetTextureOffset("_BaseMap", source.GetTextureOffset(tex));
            }
            Color c = source.HasProperty(BaseColorId) ? source.GetColor(BaseColorId) : source.HasProperty(ColorId) ? source.GetColor(ColorId) : Color.white;
            m.SetColor(BaseColorId, c);
        }
        else return source;

        colorId = m.HasProperty(BaseColorId) ? BaseColorId : m.HasProperty(ColorId) ? ColorId : 0;
        if (colorId != 0) baseColor = m.GetColor(colorId);
        return m;
    }
}
