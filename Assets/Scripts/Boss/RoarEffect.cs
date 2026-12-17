using UnityEngine;

/// <summary>
/// 소리지를 때 입 주변에 퍼지는 투명한 흰 고함 물결. 입이 향한 쪽으로 동심원이 커지며 옅어집니다 (초록빛 없음).
/// 수치는 모두 임시 값입니다.
/// </summary>
public class RoarEffect : MonoBehaviour
{
    static Texture2D _ring;
    static Material _material;

    float _age, _life, _from, _to, _speed, _alpha;
    Vector3 _forward;
    Renderer _renderer;
    MaterialPropertyBlock _block;

    /// <param name="scale">몸 크기 배율</param>
    public static void Emit(Vector3 mouth, Vector3 forward, float scale)
    {
        if (forward.sqrMagnitude < 1e-4f) return;
        var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
        go.name = "RoarRipple";
        Destroy(go.GetComponent<Collider>());
        forward.Normalize();
        go.transform.SetPositionAndRotation(mouth, Quaternion.LookRotation(forward));
        var e = go.AddComponent<RoarEffect>();
        e._forward = forward;
        e._life = 0.8f;
        e._from = 1.4f * scale;
        e._to = 9f * scale;
        e._speed = 7f * scale;
        e._alpha = 0.55f;
        e._renderer = go.GetComponent<Renderer>();
        e._renderer.sharedMaterial = SharedMaterial();
        e._renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        e._block = new MaterialPropertyBlock();
        go.transform.localScale = Vector3.one * e._from;
    }

    static Material SharedMaterial()
    {
        if (_material) return _material;
        var shader = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
        _material = new Material(shader) { mainTexture = Ring() };
        return _material;
    }

    // 가운데는 비고 가장자리가 부드럽게 빛나는 흰 고리
    static Texture2D Ring()
    {
        if (_ring) return _ring;
        const int size = 128;
        _ring = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "RoarRing" };
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float r = Vector2.Distance(new Vector2(x, y), new Vector2(size * 0.5f, size * 0.5f)) / (size * 0.5f);
                float a = Mathf.Clamp01(1f - Mathf.Abs(r - 0.82f) / 0.16f);   // 고리
                a = a * a * (3f - 2f * a);
                if (r > 1f) a = 0f;
                _ring.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        _ring.Apply();
        return _ring;
    }

    void Update()
    {
        float dt = Time.deltaTime * TimeStop.WorldScale;
        _age += dt;
        float k = Mathf.Clamp01(_age / _life);
        if (k >= 1f) { Destroy(gameObject); return; }
        float s = Mathf.Lerp(_from, _to, 1f - (1f - k) * (1f - k));
        transform.localScale = Vector3.one * s;
        transform.position += _forward * (_speed * dt);
        _renderer.GetPropertyBlock(_block);
        _block.SetColor("_Color", new Color(1f, 1f, 1f, _alpha * (1f - k)));
        _renderer.SetPropertyBlock(_block);
    }
}
