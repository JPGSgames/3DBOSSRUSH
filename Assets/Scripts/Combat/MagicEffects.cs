using UnityEngine;

/// <summary>외부 에셋 없이 코드로 만드는 마법 이펙트 (섬광, 불꽃 조각, 탄 꼬리)</summary>
public static class MagicEffects
{
    public static readonly Color Core = new Color(0.85f, 0.98f, 1f, 1f);
    public static readonly Color Magic = new Color(0.2f, 0.7f, 1f, 1f);

    static Material _material, _trailMaterial;

    static Material GlowMaterial => _material ? _material : _material = new Material(Resources.Load<Shader>("Glow"));

    static Material TrailMaterial
    {
        get
        {
            if (_trailMaterial) return _trailMaterial;
            _trailMaterial = new Material(GlowMaterial);
            _trailMaterial.SetFloat("_UseVertexColor", 1f);
            return _trailMaterial;
        }
    }

    /// <summary>충돌이 없는 빛나는 구</summary>
    public static GameObject Orb(string name, Vector3 position, float size, Color color)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = name;
        var col = go.GetComponent<Collider>();
        col.enabled = false;
        Object.Destroy(col);
        go.transform.position = position;
        go.transform.localScale = Vector3.one * size;

        var renderer = go.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = GlowMaterial;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        SetColor(renderer, color);
        return go;
    }

    public static void SetColor(Renderer renderer, Color color)
    {
        var block = new MaterialPropertyBlock();
        block.SetColor("_BaseColor", color);
        renderer.SetPropertyBlock(block);
    }

    public static void AddTrail(GameObject go, float width, float time)
    {
        var trail = go.AddComponent<TrailRenderer>();
        trail.sharedMaterial = TrailMaterial;
        trail.time = time;
        trail.startWidth = width;
        trail.endWidth = 0f;
        trail.minVertexDistance = 0.05f;
        trail.startColor = Magic;
        trail.endColor = new Color(Magic.r, Magic.g, Magic.b, 0f);
        trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    /// <summary>순간적으로 커지며 사라지는 섬광</summary>
    public static void Flash(Vector3 position, float size, float life)
    {
        var go = Orb("MagicFlash", position, size * 0.3f, Core);
        go.AddComponent<EffectPiece>().Init(Vector3.zero, size * 0.3f, size, life, Core);
    }

    /// <summary>사방으로 튀는 조각</summary>
    public static void Burst(Vector3 position, int count, float speed, float size, float life)
    {
        for (int i = 0; i < count; i++)
        {
            Color color = i % 3 == 0 ? Core : Magic;
            var go = Orb("MagicSpark", position, size, color);
            Vector3 velocity = Random.onUnitSphere * speed * Random.Range(0.5f, 1f);
            go.AddComponent<EffectPiece>().Init(velocity, size, 0f, life * Random.Range(0.7f, 1f), color);
        }
    }
}

/// <summary>이동하면서 크기가 변하고 흐려진 뒤 사라지는 이펙트 조각</summary>
public class EffectPiece : MonoBehaviour
{
    Vector3 _velocity;
    float _startSize, _endSize, _life, _age;
    Color _color;
    Renderer _renderer;

    public void Init(Vector3 velocity, float startSize, float endSize, float life, Color color)
    {
        _velocity = velocity;
        _startSize = startSize;
        _endSize = endSize;
        _life = life;
        _color = color;
        _renderer = GetComponent<Renderer>();
    }

    void Update()
    {
        _age += Time.deltaTime;
        float k = _age / _life;
        if (k >= 1f)
        {
            Destroy(gameObject);
            return;
        }

        transform.position += _velocity * Time.deltaTime;
        _velocity *= Mathf.Exp(-6f * Time.deltaTime);
        transform.localScale = Vector3.one * Mathf.Lerp(_startSize, _endSize, k);
        MagicEffects.SetColor(_renderer, new Color(_color.r, _color.g, _color.b, 1f - k * k));
    }
}
