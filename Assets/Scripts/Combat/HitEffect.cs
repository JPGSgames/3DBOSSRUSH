using UnityEngine;

/// <summary>
/// 보스 명중 이펙트: 흰 섬광 + 푸른 빛 번짐 + 튀며 떨어지는 스파크 + 주변을 밝히는 조명.
/// </summary>
public static class HitEffect
{
    static readonly Color Hot = new Color(0.95f, 0.98f, 1f);
    static readonly Color Warm = new Color(1f, 0.55f, 0.08f);
    static readonly Color Blue = new Color(0.08f, 0.45f, 1f);

    static Material _material;

    /// <param name="point">명중 지점</param>
    /// <param name="outward">스파크가 주로 튀어나갈 방향 (맞은 면의 바깥쪽)</param>
    public static void Spawn(Vector3 point, Vector3 outward)
    {
        outward.Normalize();
        var cam = Camera.main;
        // 빛이 보스 몸에 파묻혀 잘리지 않도록 카메라 쪽으로 당김
        Vector3 toCamera = cam ? (cam.transform.position - point).normalized : outward;
        Vector3 front = point + toCamera * 1.1f;

        Glow(front, 1.1f, 3f, 0.12f, Hot, 4f);
        Glow(front, 2.4f, 4.8f, 0.34f, Blue, 2.2f);

        for (int i = 0; i < 32; i++)
        {
            Vector3 direction = (outward * 0.8f + Random.onUnitSphere).normalized;
            // 대부분은 짧고 빠르게, 일부는 천천히 떨어지는 불씨
            bool ember = i % 4 == 0;
            float speed = ember ? Random.Range(2f, 5f) : Random.Range(7f, 17f);
            float life = ember ? Random.Range(0.5f, 0.8f) : Random.Range(0.2f, 0.45f);
            Color color = i % 3 == 0 ? Warm : i % 3 == 1 ? Hot : Blue;

            var spark = Quad("HitSpark", point + outward * 0.15f);
            spark.AddComponent<SparkPiece>().Init(direction * speed, life,
                Random.Range(0.11f, 0.18f), color, color == Hot ? 3.5f : 2.2f);
        }

        var lightObject = new GameObject("HitLight");
        lightObject.transform.position = point + outward * 0.8f;
        var light = lightObject.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = Blue;
        light.range = 9f;
        light.shadows = LightShadows.None;
        lightObject.AddComponent<LightFade>().Init(light, 12f, 0.25f);
    }

    static void Glow(Vector3 position, float startSize, float endSize, float life, Color color, float intensity) =>
        Quad("HitGlow", position).AddComponent<GlowPiece>().Init(startSize, endSize, life, color, intensity);

    static GameObject Quad(string name, Vector3 position)
    {
        if (!_material) _material = new Material(Resources.Load<Shader>("Spark"));

        var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
        go.name = name;
        var col = go.GetComponent<Collider>();
        col.enabled = false;
        Object.Destroy(col);
        go.transform.position = position;
        go.transform.localScale = Vector3.zero;   // 첫 LateUpdate에서 크기 결정

        var renderer = go.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = _material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return go;
    }

    public static void SetColor(Renderer renderer, MaterialPropertyBlock block, Color color, float intensity, float alpha)
    {
        Color c = color * intensity;   // 1보다 밝은 값은 Bloom으로 번져 보임
        c.a = alpha;
        block.SetColor("_BaseColor", c);
        renderer.SetPropertyBlock(block);
    }
}

/// <summary>카메라를 바라보며 커졌다가 사라지는 빛</summary>
[DefaultExecutionOrder(200)] // 카메라가 움직인 뒤에 방향을 맞춤
public class GlowPiece : MonoBehaviour
{
    float _startSize, _endSize, _life, _age, _intensity;
    Color _color;
    Renderer _renderer;
    MaterialPropertyBlock _block;

    public void Init(float startSize, float endSize, float life, Color color, float intensity)
    {
        _startSize = startSize;
        _endSize = endSize;
        _life = life;
        _color = color;
        _intensity = intensity;
        _renderer = GetComponent<Renderer>();
        _block = new MaterialPropertyBlock();
    }

    void LateUpdate()
    {
        float k = _age / _life;
        _age += Time.deltaTime;
        if (k >= 1f)
        {
            Destroy(gameObject);
            return;
        }

        var cam = Camera.main;
        if (cam) transform.rotation = cam.transform.rotation;
        float grow = 1f - (1f - k) * (1f - k);   // 처음에 빠르게 퍼짐
        transform.localScale = Vector3.one * Mathf.Lerp(_startSize, _endSize, grow);
        HitEffect.SetColor(_renderer, _block, _color, _intensity, 1f - k * k);
    }
}

/// <summary>속도 방향으로 길게 늘어나고, 중력을 받아 떨어지는 스파크</summary>
[DefaultExecutionOrder(200)]
public class SparkPiece : MonoBehaviour
{
    const float Gravity = 14f;
    const float Drag = 3.5f;

    Vector3 _velocity;
    float _life, _age, _width, _intensity;
    Color _color;
    Renderer _renderer;
    MaterialPropertyBlock _block;

    public void Init(Vector3 velocity, float life, float width, Color color, float intensity)
    {
        _velocity = velocity;
        _life = life;
        _width = width;
        _color = color;
        _intensity = intensity;
        _renderer = GetComponent<Renderer>();
        _block = new MaterialPropertyBlock();
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        float k = _age / _life;
        _age += dt;
        if (k >= 1f)
        {
            Destroy(gameObject);
            return;
        }

        _velocity *= Mathf.Exp(-Drag * dt);
        _velocity += Vector3.down * Gravity * dt;
        Vector3 position = transform.position + _velocity * dt;
        // 바닥에 닿으면 약하게 튕김
        if (position.y < 0.03f && _velocity.y < 0f)
        {
            position.y = 0.03f;
            _velocity.y *= -0.4f;
        }
        transform.position = position;

        var cam = Camera.main;
        if (cam && _velocity.sqrMagnitude > 0.01f)
        {
            Vector3 view = position - cam.transform.position;
            Vector3 along = Vector3.ProjectOnPlane(_velocity, view);
            if (along.sqrMagnitude > 0.0001f) transform.rotation = Quaternion.LookRotation(view, along);
        }

        float shrink = 1f - k * 0.6f;
        float length = Mathf.Clamp(_velocity.magnitude * 0.13f, _width * 1.5f, 2f);
        transform.localScale = new Vector3(_width * 2f * shrink, length * shrink, 1f);
        HitEffect.SetColor(_renderer, _block, _color, _intensity, 1f - k * k * k);
    }
}

/// <summary>빠르게 어두워지는 순간 조명</summary>
public class LightFade : MonoBehaviour
{
    Light _light;
    float _intensity, _life, _age;

    public void Init(Light light, float intensity, float life)
    {
        _light = light;
        _intensity = intensity;
        _life = life;
        _light.intensity = intensity;
    }

    void Update()
    {
        _age += Time.deltaTime;
        float remain = 1f - _age / _life;
        if (remain <= 0f)
        {
            Destroy(gameObject);
            return;
        }
        _light.intensity = _intensity * remain * remain;
    }
}
