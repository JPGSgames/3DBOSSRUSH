using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// C가 맞았을 때 맞은 쪽 화면 가장자리를 붓이 쓸고 지나감 (시안 C 화면 붓질).
/// 앞에서 맞으면 위쪽, 뒤에서 맞으면 아래쪽, 옆에서 맞으면 그 옆입니다. PlayerVitals가 부릅니다.
/// 수치는 모두 임시 값입니다.
/// </summary>
[DefaultExecutionOrder(1000)] // 이번 프레임의 카메라 자리가 정해진 뒤에 그림
public class HurtStrokes : MonoBehaviour
{
    public const string ShaderPath = "HurtPaint";

    const float Life = 0.75f;                                    // 다 사라지기까지 (초)
    const float Light = 0.85f, Heavy = 1.35f, Poisoned = 0.7f;   // 붓이 들어오는 깊이
    const float Below = 0.6f;                                    // 뒤에서 맞으면 화면 아래의 C를 덮지 않게 얕게

    static readonly int HitId = Shader.PropertyToID("_Hit"), LookId = Shader.PropertyToID("_Look");

    static HurtStrokes _current;
    static HurtStrokes Current => _current ? _current : _current = new GameObject("HurtStrokes").AddComponent<HurtStrokes>();

    /// <summary>로딩 화면 동안 미리 만들어 둠. 싸우다 처음 쓸 때 만들면 화면이 멈칫함</summary>
    public static void Warm() => _ = Current;

    Mesh _screen;
    Material _material;
    MeshRenderer _renderer;
    Vector2 _from;
    bool _sided;
    float _age = Life, _strength;
    int _count;

    /// <summary>공격에 맞음</summary>
    /// <param name="pushed">맞고 밀려나는 월드 방향. 0이면 둘레 전체에 고르게</param>
    public static void Hit(Vector3 pushed, bool heavy) => Current.Begin(pushed, heavy ? Heavy : Light);

    /// <summary>중독 피해가 한 번 들어옴. 맞은 쪽이 없고, 공격의 붓질이 남아 있으면 덮어쓰지 않음</summary>
    public static void Poison()
    {
        if (Current._age >= Life) Current.Begin(Vector3.zero, Poisoned);
    }

    public static void Clear()
    {
        if (_current) _current._age = Life;
    }

    void Awake()
    {
        _screen = new Mesh
        {
            name = "HurtStrokes",
            vertices = new[] { new Vector3(-1f, -1f), new Vector3(1f, -1f), new Vector3(1f, 1f), new Vector3(-1f, 1f) },
            triangles = new[] { 0, 2, 1, 0, 3, 2 },
        };
        _material = new Material(Resources.Load<Shader>(ShaderPath));
        gameObject.AddComponent<MeshFilter>().sharedMesh = _screen;
        _renderer = gameObject.AddComponent<MeshRenderer>();
        _renderer.sharedMaterial = _material;
        _renderer.shadowCastingMode = ShadowCastingMode.Off;
        _renderer.receiveShadows = false;
        _renderer.enabled = false;
    }

    void OnDestroy()
    {
        Destroy(_screen);
        Destroy(_material);
    }

    void Begin(Vector3 pushed, float strength)
    {
        _age = 0f;
        _strength = strength;
        _count = (_count + 1) % 100; // 맞을 때마다 다른 붓자국
        _from = Side(-pushed, Camera.main);
        _sided = _from != Vector2.zero;
        if (_sided) _strength *= Mathf.Lerp(1f, Below, -_from.y);
        else _from = Vector2.up;
    }

    /// <summary>월드의 수평 방향이 화면의 어느 쪽인지 (앞 = 위, 뒤 = 아래). 방향이 없으면 0</summary>
    static Vector2 Side(Vector3 toward, Camera camera)
    {
        toward.y = 0f;
        if (!camera || toward.sqrMagnitude < 1e-6f) return Vector2.zero;
        Vector3 right = camera.transform.right;
        right.y = 0f;
        right.Normalize();
        return new Vector2(Vector3.Dot(toward, right), Vector3.Dot(toward, Vector3.Cross(right, Vector3.up))).normalized;
    }

    void LateUpdate()
    {
        if (!GameMenu.IsOpen && _age < Life) _age += Time.deltaTime;
        var camera = Camera.main;
        bool shown = _age < Life && camera && !GameMenu.IsOpen;
        _renderer.enabled = shown;
        if (!shown) return;

        // 셰이더가 화면 전체에 펴서 그림. 화면 밖이라고 빠지지 않게 카메라 앞에 둠
        transform.position = camera.transform.position + camera.transform.forward * 2f;
        _material.SetVector(HitId, new Vector4(_from.x, _from.y, _age, _count * 7.3f));
        _material.SetVector(LookId, new Vector4(_sided ? 1f : 0f, _strength, camera.aspect));
    }
}
