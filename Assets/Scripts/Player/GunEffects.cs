using UnityEngine;

/// <summary>
/// 총 이펙트 (최소): 약한 총구 섬광, 총알이 지나간 선, 맞은 곳의 작은 불꽃.
/// 총소리 · 히트스톱 · 화면 흔들림은 넣지 않습니다. 모두 코드로 만들며, 크기 · 시간은 임시 값입니다.
/// 플레이어의 자식이 아니라 따로 둡니다 (플레이어 아래의 렌더러에는 ToonLook이 카툰 셰이더를 씌움).
/// </summary>
public class GunEffects : MonoBehaviour
{
    const float FlashTime = 0.05f, FlashSize = 0.16f;
    const float TracerTime = 0.07f, TracerWidth = 0.025f;
    const int TracerPool = 4, SparkCount = 6;

    static readonly Color FlashColor = new Color(1f, 0.86f, 0.5f, 0.85f);
    static readonly Color TracerColor = new Color(1f, 0.93f, 0.65f, 0.9f);
    static readonly Color SparkColor = new Color(1f, 0.65f, 0.2f, 1f);

    Material _glowMaterial, _plainMaterial;
    Transform _flash;
    float _flashUntil;
    LineRenderer[] _tracers;
    float[] _tracerStart;
    int _nextTracer;
    ParticleSystem _spark;

    void Awake()
    {
        // 스프라이트 셰이더는 기본으로 빌드에 들어가고 URP에서도 그려짐 (조명 없이 색만)
        var shader = Shader.Find("Sprites/Default");
        _glowMaterial = new Material(shader) { mainTexture = MakeGlow() };
        _plainMaterial = new Material(shader);

        // 섬광
        var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Destroy(quad.GetComponent<Collider>());
        quad.name = "MuzzleFlash";
        quad.transform.SetParent(transform, false);
        quad.GetComponent<MeshRenderer>().sharedMaterial = _glowMaterial;
        quad.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        quad.GetComponent<MeshRenderer>().receiveShadows = false;
        _flash = quad.transform;
        _flash.gameObject.SetActive(false);

        // 총알 자국 (여러 발이 겹쳐도 되게 돌려 씀)
        _tracers = new LineRenderer[TracerPool];
        _tracerStart = new float[TracerPool];
        for (int i = 0; i < TracerPool; i++)
        {
            var go = new GameObject("Tracer");
            go.transform.SetParent(transform, false);
            var line = go.AddComponent<LineRenderer>();
            line.sharedMaterial = _plainMaterial;
            line.positionCount = 2;
            line.useWorldSpace = true;
            line.startWidth = TracerWidth;
            line.endWidth = TracerWidth * 0.4f;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.enabled = false;
            _tracers[i] = line;
        }

        _spark = MakeSpark();
    }

    void OnDestroy()
    {
        if (_glowMaterial)
        {
            Destroy(_glowMaterial.mainTexture);
            Destroy(_glowMaterial);
        }
        if (_plainMaterial) Destroy(_plainMaterial);
    }

    /// <summary>한 발: 총구 섬광, 총알이 지나간 선, 맞았으면 맞은 곳의 불꽃</summary>
    public void Fire(Vector3 muzzle, Vector3 direction, Vector3 end, bool hit, Vector3 normal)
    {
        // 섬광: 총구 앞에서 카메라를 향해 잠깐
        _flash.position = muzzle + direction * 0.05f;
        var cam = Camera.main;
        _flash.rotation = cam ? Quaternion.LookRotation(cam.transform.forward, cam.transform.up) * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f))
                              : Quaternion.identity;
        _flash.localScale = Vector3.one * FlashSize * Random.Range(0.8f, 1.2f);
        _glowMaterial.color = FlashColor;
        _flash.gameObject.SetActive(true);
        _flashUntil = Time.time + FlashTime;

        // 총알이 지나간 선
        var line = _tracers[_nextTracer];
        _tracerStart[_nextTracer] = Time.time;
        _nextTracer = (_nextTracer + 1) % TracerPool;
        line.SetPosition(0, muzzle);
        line.SetPosition(1, end);
        SetLineAlpha(line, 1f);
        line.enabled = true;

        // 맞은 곳의 작은 불꽃
        if (hit)
        {
            _spark.transform.SetPositionAndRotation(end + normal * 0.02f, Quaternion.LookRotation(normal));
            _spark.Emit(SparkCount);
        }
    }

    void Update()
    {
        if (_flash.gameObject.activeSelf && Time.time >= _flashUntil) _flash.gameObject.SetActive(false);
        for (int i = 0; i < _tracers.Length; i++)
        {
            if (!_tracers[i].enabled) continue;
            float k = (Time.time - _tracerStart[i]) / TracerTime;
            if (k >= 1f) _tracers[i].enabled = false;
            else SetLineAlpha(_tracers[i], 1f - k);
        }
    }

    static void SetLineAlpha(LineRenderer line, float alpha)
    {
        var c = TracerColor;
        c.a *= alpha;
        line.startColor = c;
        line.endColor = c;
    }

    ParticleSystem MakeSpark()
    {
        var go = new GameObject("HitSpark");
        go.transform.SetParent(transform, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.duration = 0.3f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.12f, 0.25f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 3.5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.05f);
        main.startColor = SparkColor;
        main.gravityModifier = 0.8f;
        main.maxParticles = 64;

        var emission = ps.emission;
        emission.enabled = false;   // Emit()으로만 터뜨림

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 40f;
        shape.radius = 0.01f;

        var fade = ps.colorOverLifetime;
        fade.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(1f, 0.5f, 0.15f), 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        fade.color = gradient;

        var renderer = ps.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = _plainMaterial;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return ps;
    }

    // 가운데가 밝고 가장자리로 흐려지는 둥근 빛
    static Texture2D MakeGlow()
    {
        const int size = 32;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), Vector2.one * (size / 2f)) / (size / 2f);
                float a = Mathf.Clamp01(1f - d);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
            }
        tex.Apply();
        return tex;
    }
}
