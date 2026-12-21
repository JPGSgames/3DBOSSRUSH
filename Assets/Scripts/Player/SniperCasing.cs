using UnityEngine;

/// <summary>
/// 저격총에서 튀어나오는 빈 탄피 하나 (SniperSkill이 쏜 뒤 부름).
/// 총 옆으로 튀어 돌며 날아가 바닥에 떨어지고, 두 번 낮게 튀었다가 잠시 누워 있다 작아지며 사라짐.
/// 바닥에 닿을 때마다 쇳소리(Sniper_Casing)가 점점 작게 남. 게임 시간으로 움직여 쏜 뒤의 슬로모션에 맞춰 느려짐.
/// 모양 · 색은 재장전 탄피(ReloadAnim)와 같은 방식(Resources/ReloadProp 머티리얼 복사)이고, 크기 · 시간은 임시 값.
/// </summary>
public class SniperCasing : MonoBehaviour
{
    const float Length = 0.18f;      // 탄피 길이 (m). 실제(약 8cm)보다 크게 해서 3인칭에서도 보이게. 소총탄이라 목이 좁음
    const float Lie = 1.6f;          // 바닥에 누워 있는 시간 (초)
    const float Shrink = 0.35f;      // 작아지며 사라지는 시간 (초)
    static readonly float[] Bounce = { 0.15f, 0.09f };   // 튀어 오른 뒤 다시 닿기까지 (초). 소리의 간격과 맞춤
    static readonly float[] Volume = { 1f, 0.45f, 0.2f };

    static Mesh _mesh;
    static Material _brass;

    Vector3 _velocity, _spinAxis;
    float _spin, _floor, _restAt = -1f, _age;
    int _contacts;
    Transform _ignore;

    public static void Eject(Vector3 at, Vector3 velocity, Transform ignore)
    {
        if (!Setup()) return;
        var go = new GameObject("SniperCasing");
        go.transform.position = at;
        go.transform.rotation = Random.rotation;
        go.transform.localScale = Vector3.one * Length;
        go.AddComponent<MeshFilter>().sharedMesh = _mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = _brass;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var c = go.AddComponent<SniperCasing>();
        c._velocity = velocity;
        c._ignore = ignore;
        c._spinAxis = Random.onUnitSphere;
        c._spin = Random.Range(900f, 1400f);   // 도/초
        c._floor = c.FloorUnder(at);
    }

    static bool Setup()
    {
        if (_mesh && _brass) return true;
        var template = Resources.Load<Material>(ReloadAnim.PropMaterial);
        var shader = template != null ? template.shader : Shader.Find("Sprites/Default");
        if (!shader) return false;
        _brass = new Material(shader) { name = "SniperCasing", hideFlags = HideFlags.HideAndDontSave, color = new Color(0.95f, 0.66f, 0.22f).gamma };
        // (길이 방향 자리, 반지름): 길이 1 기준. 바닥 → 몸통 → 어깨 → 좁은 목
        _mesh = Turned(new[] { (-0.5f, 0f), (-0.5f, 0.11f), (0.22f, 0.1f), (0.32f, 0.065f), (0.5f, 0.06f), (0.5f, 0f) });
        return true;
    }

    float FloorUnder(Vector3 from)
    {
        float floor = from.y - 30f, best = float.MaxValue;
        foreach (var hit in Physics.RaycastAll(from + Vector3.up * 0.2f, Vector3.down, 30f, ~0, QueryTriggerInteraction.Ignore))
        {
            if ((_ignore && hit.transform.IsChildOf(_ignore)) || hit.distance >= best) continue;
            best = hit.distance;
            floor = hit.point.y;
        }
        return floor;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        _age += dt;
        var t = transform;
        if (_restAt < 0f)
        {
            _velocity += Physics.gravity * dt;
            Vector3 at = t.position + _velocity * dt;
            float ground = _floor + Length * 0.12f;
            if (at.y <= ground && _velocity.y < 0f)
            {
                at.y = ground;
                Sfx.At("Sniper_Casing", at, Volume[Mathf.Min(_contacts, Volume.Length - 1)], Random.Range(0.95f, 1.08f));
                if (_contacts < Bounce.Length)
                {
                    // 다음에 닿기까지 Bounce초가 되게 위로 튀김. 옆으로는 미끄러지며 느려짐
                    _velocity = new Vector3(_velocity.x * 0.45f, -Physics.gravity.y * Bounce[_contacts] * 0.5f, _velocity.z * 0.45f);
                    _spin *= 0.5f;
                }
                else
                {
                    _restAt = _age;
                    // 옆으로 누움
                    t.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(t.forward, Vector3.up).normalized + Vector3.down * 0.02f, Vector3.up)
                                 * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
                }
                _contacts++;
            }
            t.position = at;
            if (_restAt < 0f) t.rotation = Quaternion.AngleAxis(_spin * dt, _spinAxis) * t.rotation;
            if (_age > 6f) Destroy(gameObject);   // 바닥을 못 찾음
            return;
        }
        float lying = _age - _restAt;
        if (lying > Lie) t.localScale = Vector3.one * Length * Mathf.Clamp01(1f - (lying - Lie) / Shrink);
        if (lying > Lie + Shrink) Destroy(gameObject);
    }

    // Z축(길이) 둘레로 돌린 모양
    static Mesh Turned((float z, float radius)[] profile)
    {
        const int Sides = 12;
        var vertices = new Vector3[profile.Length * Sides];
        for (int k = 0; k < profile.Length; k++)
            for (int i = 0; i < Sides; i++)
            {
                float a = 2f * Mathf.PI * i / Sides;
                vertices[k * Sides + i] = new Vector3(profile[k].radius * Mathf.Cos(a), profile[k].radius * Mathf.Sin(a), profile[k].z);
            }
        var triangles = new System.Collections.Generic.List<int>();
        for (int k = 0; k < profile.Length - 1; k++)
            for (int i = 0; i < Sides; i++)
            {
                int a = k * Sides + i, b = k * Sides + (i + 1) % Sides, c = a + Sides, d = b + Sides;
                triangles.AddRange(new[] { a, b, d, a, d, c });
            }
        var mesh = new Mesh { name = "SniperCasing", vertices = vertices, hideFlags = HideFlags.HideAndDontSave };
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }
}
