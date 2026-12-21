using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 지렁이 보스가 드나드는 구멍들: 둘레에 솟은 바닥 조각, 튀어 오르는 돌, 먼지. 모두 플레이할 때 코드로 만들고 돌려 씁니다.
/// 수치는 모두 임시 값입니다.
/// </summary>
public class WormHole : MonoBehaviour
{
    public float radius = 2.5f;
    public Color rockColor = new Color(0.58f, 0.49f, 0.45f);
    public Color dustColor = new Color(0.4f, 0.37f, 0.35f, 0.5f);

    const int RockCount = 26;
    const float CloseTime = 1.2f;

    /// <summary>구멍 하나</summary>
    public class Ring
    {
        internal Transform root, disc;
        internal readonly Transform[] rocks = new Transform[RockCount];
        internal float open;
        internal bool closing, used;
    }

    /// <summary>보스가 처음 솟아오르는 자리의 구멍</summary>
    public Ring Home { get { Build(); return _rings[0]; } }

    /// <summary>구멍 둘레 돌과 같은 모양 · 재질 (땅속 흙더미가 같이 씀)</summary>
    public Mesh Rock { get { Build(); return _rockMesh; } }
    public Material RockMaterial { get { Build(); return _rockMaterial; } }

    Transform _root;
    readonly List<Ring> _rings = new List<Ring>();
    readonly Vector3[] _home = new Vector3[RockCount];
    ParticleSystem _debris, _dust;
    Material _rockMaterial, _dustMaterial, _discMaterial;
    Mesh _rockMesh, _discMesh;

    /// <summary>point에 새 구멍 자리를 마련함 (아직 닫혀 있음)</summary>
    public Ring Take(Vector3 point)
    {
        Build();
        var ring = _rings.Find(r => r != Home && !r.used) ?? NewRing();
        ring.used = true;
        ring.closing = false;
        ring.root.SetPositionAndRotation(point, Quaternion.Euler(0f, Random.value * 360f, 0f));
        SetOpen(ring, 0f);
        return ring;
    }

    /// <summary>조각들이 가라앉으며 메워짐</summary>
    public void Close(Ring ring) => ring.closing = true;

    /// <summary>처음 자리만 남기고 모두 없앰</summary>
    public void ResetAll(float homeOpen)
    {
        Build();
        foreach (var r in _rings)
        {
            r.closing = r.used = false;
            SetOpen(r, 0f);
        }
        SetOpen(Home, homeOpen);
    }

    void Update()
    {
        // 시간 정지 중에는 구멍도 닫히지 않음 (멈춘 지렁이가 구멍 안에 있는 채로 땅이 덮이면 투명해져 맞지 않던 문제)
        float dt = Time.deltaTime * TimeStop.WorldScale;
        foreach (var r in _rings)
        {
            if (!r.closing) continue;
            SetOpen(r, Mathf.MoveTowards(r.open, 0f, dt / CloseTime));
            if (r.open <= 0f) r.closing = r.used = false;
        }
    }

    /// <summary>0 = 멀쩡한 바닥, 1 = 완전히 부서져 열린 구멍</summary>
    void SetOpen(Ring ring, float k)
    {
        ring.open = k;
        ring.root.gameObject.SetActive(k > 0f);
        for (int i = 0; i < RockCount; i++)
            ring.rocks[i].localPosition = _home[i] + Vector3.down * (1.1f * (1f - k));
        ring.disc.gameObject.SetActive(k > 0.7f);
        ring.disc.localScale = Vector3.one * Mathf.InverseLerp(0.7f, 1f, k);
    }

    /// <summary>땅이 흔들리며 먼지와 작은 돌이 새어 나옴</summary>
    public void Rumble(Ring ring, float strength)
    {
        SetOpen(ring, Mathf.Max(0.01f, 0.35f * strength));
        Vector3 at = ring.root.position;
        if (Random.value < strength * Time.deltaTime * 30f) Dust(1, 1.2f, 0.8f, 2f, at);
        if (Random.value < strength * Time.deltaTime * 14f) Pebbles(1, at);
    }

    /// <summary>돌과 먼지가 터지며 구멍이 열림</summary>
    public void Burst(Ring ring, float strength)
    {
        SetOpen(ring, 1f);
        Vector3 at = ring.root.position;
        Pebbles(Mathf.RoundToInt(90 * strength), at);
        Dust(Mathf.RoundToInt(70 * strength), 9f * strength, 2.5f, 5f, at);
    }

    /// <summary>at에서 튀어 오르는 돌</summary>
    public void Pebbles(int count, Vector3 at)
    {
        _debris.transform.position = at;
        _debris.Emit(count);
    }

    /// <summary>at 둘레로 퍼지는 먼지</summary>
    public void Dust(int count, float speed, float minSize, float maxSize, Vector3 at)
    {
        for (int i = 0; i < count; i++)
        {
            float a = Random.value * Mathf.PI * 2f;
            var c = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            _dust.Emit(new ParticleSystem.EmitParams
            {
                position = at + Vector3.up * 0.4f + c * Random.Range(0.5f, radius),
                velocity = (c + Vector3.up * Random.Range(0.15f, 0.9f)) * (speed * Random.Range(0.4f, 1f)),
                startSize = Random.Range(minSize, maxSize),
                rotation = Random.Range(0f, 360f),
            }, 1);
        }
    }

    void OnDestroy()
    {
        if (_root) Destroy(_root.gameObject);
        foreach (var o in new Object[] { _rockMaterial, _dustMaterial, _discMaterial, _rockMesh, _discMesh })
            if (o) Destroy(o);
    }

    // ───────────────────────── 만들기 ─────────────────────────

    void Build()
    {
        if (_root) return;
        if (TryGetComponent(out WormBoss boss) && boss.scale > 0f) radius *= boss.scale; // 큰 지렁이는 구멍도 크게
        // 보스가 맞아 빨개질 때 같이 물들지 않게 보스의 자식으로 두지 않음
        _root = new GameObject("WormHoles").transform;

        _rockMesh = RockMesh();
        // 맵과 같은 그림체 (없으면 캐릭터의 카툰 셰이더)
        _rockMaterial = new Material(Resources.Load<Shader>("AnimeSurface") ?? Resources.Load<Shader>("Toon")) { color = rockColor };
        _rockMaterial.SetFloat("_OutlineWidth", 0f);

        _discMesh = DiscMesh(radius);
        _discMaterial = new Material(_rockMaterial) { color = new Color(0.035f, 0.025f, 0.03f) };

        NewRing().root.position = transform.position;

        _debris = BuildDebris();
        _dust = BuildDust();
    }

    /// <summary>부서진 바닥 조각이 구멍 둘레에 비스듬히 솟아 있음</summary>
    Ring NewRing()
    {
        var ring = new Ring { root = new GameObject("Hole" + _rings.Count).transform };
        ring.root.SetParent(_root, false);
        _rings.Add(ring);

        var random = new System.Random(7); // 구멍마다 같은 모양 (돌려 놓아 다르게 보임)
        float R(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());
        for (int i = 0; i < RockCount; i++)
        {
            bool outer = i % 3 == 0;
            float angle = 360f * i / RockCount + R(-6f, 6f);
            var t = NewPart(ring.root, "Rock", _rockMesh, _rockMaterial);
            t.localRotation = Quaternion.Euler(0f, angle, 0f) * Quaternion.Euler(R(-50f, -20f), R(-25f, 25f), R(-20f, 20f));
            t.localScale = new Vector3(R(0.7f, 1.3f), R(0.35f, 0.7f), R(0.9f, 1.6f)) * (outer ? 0.6f : 1f);
            float distance = radius + (outer ? R(0.7f, 1.6f) : R(-0.35f, 0.25f));
            _home[i] = Quaternion.Euler(0f, angle, 0f) * Vector3.forward * distance + Vector3.up * (outer ? 0.08f : 0.18f);
            ring.rocks[i] = t;
        }
        ring.disc = NewPart(ring.root, "Dark", _discMesh, _discMaterial);
        ring.disc.localPosition = Vector3.up * 0.02f;
        SetOpen(ring, 0f);
        return ring;
    }

    static Transform NewPart(Transform parent, string name, Mesh mesh, Material material)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = material;
        return go.transform;
    }

    ParticleSystem NewParticles(string name, Material material, out ParticleSystemRenderer renderer)
    {
        var go = new GameObject(name);
        go.transform.SetParent(_root, false);
        var ps = go.AddComponent<ParticleSystem>();
        var emission = ps.emission;
        emission.enabled = false; // Emit으로만 냄
        var shape = ps.shape;
        shape.enabled = false;
        var main = ps.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 800;
        renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = material;
        return ps;
    }

    ParticleSystem BuildDebris()
    {
        var ps = NewParticles("Debris", _rockMaterial, out var renderer);
        renderer.renderMode = ParticleSystemRenderMode.Mesh;
        renderer.mesh = _rockMesh;
        renderer.enableGPUInstancing = false;
        renderer.alignment = ParticleSystemRenderSpace.World;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;

        ps.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 38f;
        shape.radius = radius * 0.6f;

        var main = ps.main;
        main.startSpeed = new ParticleSystem.MinMaxCurve(5f, 17f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.25f, 1.1f);
        main.startLifetime = new ParticleSystem.MinMaxCurve(2f, 3.2f);
        main.gravityModifier = 1.9f;
        main.startRotation3D = true;
        main.startRotationX = main.startRotationY = main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);

        var spinning = ps.rotationOverLifetime;
        spinning.enabled = true;
        spinning.separateAxes = true;
        spinning.x = spinning.y = spinning.z = new ParticleSystem.MinMaxCurve(-5f, 5f);

        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 1f, 0f, 0f), new Keyframe(0.75f, 1f, 0f, 0f), new Keyframe(1f, 0f)));

        // 바닥 높이에서 튕김
        var floor = new GameObject("Floor").transform;
        floor.SetParent(_root, false);
        floor.position = transform.position;
        var collision = ps.collision;
        collision.enabled = true;
        collision.type = ParticleSystemCollisionType.Planes;
        collision.AddPlane(floor);
        collision.bounce = 0.28f;
        collision.dampen = 0.35f;
        return ps;
    }

    ParticleSystem BuildDust()
    {
        _dustMaterial = new Material(Resources.Load<Shader>("SoftDust"));
        var ps = NewParticles("Dust", _dustMaterial, out var renderer);
        renderer.maxParticleSize = 3f;
        var main = ps.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.6f);
        main.startColor = dustColor;
        main.gravityModifier = -0.02f;

        var limit = ps.limitVelocityOverLifetime;
        limit.enabled = true;
        limit.limit = 0.6f;
        limit.dampen = 0.09f;

        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1.5f, AnimationCurve.EaseInOut(0f, 0.3f, 1f, 1f));

        var fade = new Gradient();
        fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.08f), new GradientAlphaKey(0.7f, 0.4f), new GradientAlphaKey(0f, 1f) });
        var color = ps.colorOverLifetime;
        color.enabled = true;
        color.color = fade;
        return ps;
    }

    /// <summary>모서리를 비튼 각진 돌</summary>
    static Mesh RockMesh()
    {
        var random = new System.Random(3);
        var corner = new Vector3[8];
        for (int i = 0; i < 8; i++)
        {
            var c = new Vector3((i & 1) - 0.5f, ((i >> 1) & 1) - 0.5f, ((i >> 2) & 1) - 0.5f);
            for (int a = 0; a < 3; a++) c[a] *= 0.65f + 0.5f * (float)random.NextDouble();
            corner[i] = c;
        }
        int[] faces = { 0, 2, 3, 1, 4, 5, 7, 6, 0, 1, 5, 4, 2, 6, 7, 3, 0, 4, 6, 2, 1, 3, 7, 5 };
        var vertices = new Vector3[24];
        for (int i = 0; i < 24; i++) vertices[i] = corner[faces[i]];
        var triangles = new int[36];
        int[] order = { 0, 1, 2, 0, 2, 3 };
        for (int i = 0; i < 36; i++) triangles[i] = i / 6 * 4 + order[i % 6];
        var mesh = new Mesh { name = "WormRock", vertices = vertices, triangles = triangles };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    /// <summary>가장자리가 울퉁불퉁한 납작한 원</summary>
    static Mesh DiscMesh(float radius)
    {
        const int n = 32;
        var vertices = new Vector3[n + 1];
        var triangles = new int[n * 3];
        for (int i = 0; i < n; i++)
        {
            float a = Mathf.PI * 2f * i / n;
            float r = radius * (0.95f + 0.12f * Mathf.PerlinNoise(i * 0.9f, 0.5f));
            vertices[i + 1] = new Vector3(Mathf.Sin(a) * r, 0f, Mathf.Cos(a) * r);
            triangles[i * 3 + 1] = i + 1;
            triangles[i * 3 + 2] = (i + 1) % n + 1;
        }
        var mesh = new Mesh { name = "WormHoleDisc", vertices = vertices, triangles = triangles };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }
}
