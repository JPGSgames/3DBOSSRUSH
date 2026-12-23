using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 지렁이 보스가 드나드는 구멍들과, 드나들 때 튀는 돌 · 먼지. 모두 플레이할 때 코드로 만들고 돌려 씁니다.
/// 구멍 하나의 모양은 WormCrater, 먼지는 다른 공격과 같은 붓결 먼지(ShockwaveFx)를 씁니다. 수치는 모두 임시 값입니다.
/// </summary>
public class WormHole : MonoBehaviour
{
    [Tooltip("구멍의 반지름 (m, 몸 크기 배율 1일 때)")]
    public float radius = 2.5f;
    [Tooltip("구멍 속 흙의 색")]
    public Color soilColor = new Color(0.50f, 0.39f, 0.36f);

    /// <summary>구멍 하나</summary>
    public class Ring { internal WormCrater crater; internal float rubbed; }

    /// <summary>맵 가운데(보스가 처음 솟아오르는 자리)의 구멍</summary>
    public Ring Home { get { Build(); return _home; } }

    /// <summary>깨진 돌 하나의 모양 · 재질 (땅속 흙더미가 같이 씀)</summary>
    public Mesh Rock { get { Build(); return _stones[0]; } }
    public Material RockMaterial { get { Build(); return _stone; } }

    // 그리는 순서: 구멍 속(흙 · 돌) → 보스 몸 → 구멍 입구(깊이만) → 바닥과 나머지. 그래야 입구 안쪽으로 땅속이 보임
    internal const int InsideQueue = 1980; // 튀는 바닥판과 돌덩이(EruptionFx)도 같이 씀
    const int BodyQueue = 1985, MouthQueue = 1999;
    const int MaxStones = 400;
    const float PuffsPerMeter = 0.42f, StonesPerMeter = 0.3f; // 몸이 구멍 둘레를 긁고 지나간 길이마다
    const float SlumpPuffs = 26f;                             // 흙이 무너지는 동안 1초에

    static WormHole _current;
    Transform _root;
    WormBoss _boss;
    readonly List<Ring> _rings = new List<Ring>();
    Ring _home;
    readonly List<WormCrater> _craters = new List<WormCrater>();
    readonly System.Random _random = new System.Random(23); // 게임의 난수를 건드리지 않음
    readonly Mesh[] _stones = new Mesh[4];
    readonly ParticleSystem.Particle[] _flying = new ParticleSystem.Particle[MaxStones];
    ParticleSystem _debris;
    Material _earth, _mouth, _floor, _stone, _ground;

    float Scale => _boss && _boss.scale > 0f ? _boss.scale : 1f;
    float Radius => radius * Scale;

    /// <summary>point에 새 구멍 자리를 마련함 (아직 닫혀 있음)</summary>
    public Ring Take(Vector3 point)
    {
        Build();
        var ring = _rings.Find(r => r != Home && !r.crater.Used) ?? NewRing();
        ring.crater.Place(point, Radius, Scale);
        ring.rubbed = 0f;
        return ring;
    }

    /// <summary>흙이 무너져 메워지고, 자국은 조금 남았다가 사라짐</summary>
    public void Close(Ring ring) => ring.crater.Close();

    /// <summary>가운데에서 새로 솟을 구멍. 전에 뚫린 것이 아직 있으면 그것은 메워지게 두고 다른 것을 씀 (이어서 쓰면 한 프레임 만에 메워졌다가 다시 뚫림)</summary>
    public Ring NextHome()
    {
        Build();
        if (!_home.crater.Opened) return _home;
        _home.crater.Close();
        return _home = _rings.Find(r => !r.crater.Used) ?? NewRing();
    }

    /// <summary>싸우는 중에 보스가 땅속으로 숨을 때: 남은 구멍을 모두 메움. 지우지 않고 평소처럼 무너지게 둠</summary>
    public void CloseAll()
    {
        Ring next = NextHome(); // 솟으려고 흔들리던 가운데 자리는 그대로 이어짐
        foreach (var r in _rings) if (r != next) r.crater.Close();
    }

    /// <summary>처음 자리만 남기고 모두 바로 없앰. 화면이 가려져 있거나 새로 시작할 때만 (싸우는 중에는 CloseAll)</summary>
    public void ResetAll(float homeOpen)
    {
        Build();
        // 등장 장면에서 뚫린 구멍은 그대로 이어 씀 (다시 만들면 바닥판이 한 프레임 만에 바뀜)
        bool keep = homeOpen > 0f && Home.crater.Standing && Mathf.Approximately(Home.crater.Radius, Radius);
        foreach (var r in _rings) if (!keep || r != Home) r.crater.Free();
        if (keep) return;
        _debris.Clear();
        if (homeOpen <= 0f) return;
        PlaceHome();
        Home.crater.Open(true);
        Home.crater.Tick(1e-4f, _craters); // 들썩임이 끝난 모양을 한 번 만듦
    }

    void PlaceHome()
    {
        if (!Home.crater.Used) Home.crater.Place(transform.position, Radius, Scale);
    }

    void Update()
    {
        // 시간 정지 중에는 구멍도 닫히지 않음 (멈춘 지렁이가 구멍 안에 있는 채로 땅이 덮이면 투명해져 맞지 않던 문제)
        float dt = Time.deltaTime * TimeStop.WorldScale;
        foreach (var c in _craters)
        {
            c.Tick(dt, _craters);
            if (c.Slumping && Rand(0f, 1f) < dt * SlumpPuffs) // 무너지는 흙에서 이는 먼지
                Puff(OnFloor(c.Center, Rand(0.1f, 0.95f) * Radius), Spread(1.6f) + Vector3.up * Rand(0.4f, 1.8f), Rand(1.6f, 2.8f) * Scale / 3f, Rand(0.8f, 1.5f));
        }
        if (dt > 0f) DropStones();
    }

    /// <summary>at이 지금 뚫려 있는 구멍 위인지. 떨어진 돌이 구멍 위에 떠 있지 않고 빠지게</summary>
    public static bool Over(Vector3 at)
    {
        if (!_current) return false;
        foreach (var c in _current._craters) if (c.Over(at)) return true;
        return false;
    }

    // 튀어 나간 돌이 옆 구멍 위로 날아가면 그 안으로 떨어뜨림 (바닥의 충돌체에는 구멍이 없음)
    void DropStones()
    {
        int count = _debris ? _debris.particleCount : 0;
        if (count == 0) return;
        count = _debris.GetParticles(_flying);
        bool changed = false;
        for (int i = 0; i < count; i++)
        {
            Vector3 at = _flying[i].position, velocity = _flying[i].velocity;
            if (velocity.y > 0.5f || at.y > transform.position.y + 0.45f || at.y < transform.position.y - 1.2f || !Over(at)) continue;
            _flying[i].position = new Vector3(at.x, transform.position.y - 1.3f, at.z); // 충돌체 밑으로
            _flying[i].velocity = new Vector3(velocity.x * 0.3f, Mathf.Min(velocity.y, -7f), velocity.z * 0.3f);
            changed = true;
        }
        if (changed) _debris.SetParticles(_flying, count);
    }

    /// <summary>카메라 코앞(reach m 안)의 바닥판과 부스러기를 감춤. reach가 0이면 되돌림</summary>
    public void ClearView(Vector3 eye, float reach)
    {
        foreach (var c in _craters) c.ClearView(eye, reach, _craters);
    }

    // ───────────────────────── 드나들 때 ─────────────────────────

    /// <summary>땅이 흔들리며 금이 뻗고, 틈으로 먼지와 작은 돌이 새어 나옴</summary>
    public void Rumble(Ring ring, float strength)
    {
        if (ring == Home) PlaceHome();
        ring.crater.Tremble(Mathf.Max(0.01f, strength), _craters);
        Vector3 at = ring.crater.Center;
        float reach = Radius * Mathf.Lerp(0.3f, 1.2f, strength), dt = Time.deltaTime;
        if (Rand(0f, 1f) < strength * dt * 26f) Puff(OnFloor(at, Rand(0.1f, 1f) * reach), Vector3.up * Rand(0.5f, 2.2f), Rand(0.7f, 1.5f), Rand(0.5f, 0.9f));
        if (Rand(0f, 1f) < strength * dt * 22f) ShockwaveFx.Pebble(OnFloor(at, Rand(0.1f, 1f) * reach), Spread(1.2f) + Vector3.up * Rand(2f, 5f), Rand(0.05f, 0.16f));
    }

    /// <summary>돌과 먼지가 터지며 구멍이 열림. strength 1 = 솟음, 작으면 파고듦</summary>
    public void Burst(Ring ring, float strength)
    {
        if (ring == Home) PlaceHome();
        ring.crater.Open(false);
        ring.crater.Tick(1e-4f, _craters);
        ring.rubbed = 0f;
        Vector3 at = ring.crater.Center;
        float power = Mathf.Lerp(0.6f, 1f, strength), size = Scale / 3f;
        // 구멍 가장자리에서 바깥으로 튐 (뚫린 자리 위에 떨어져 떠 있지 않게)
        for (int i = Mathf.RoundToInt(58 * strength); i > 0; i--)
        {
            Vector3 outward = Outward(Rand(0f, 1f));
            float small = Rand(0f, 1f);
            Stone(at + outward * (Radius * Rand(0.86f, 1.02f)), outward * (Rand(3f, 9.5f) * power) + Vector3.up * (Rand(5f, 15f) * power), Mathf.Lerp(0.18f, 0.85f, small * small) * size);
        }
        int puffs = Mathf.RoundToInt(34 * strength);
        for (int i = 0; i < puffs; i++)
        {
            Vector3 outward = Outward((i + Rand(0f, 1f)) / puffs);
            Puff(OnFloor(at + outward * (Radius * Rand(0.88f, 1.1f)), 0f), outward * (Rand(2.5f, 8f) * power) + Vector3.up * Rand(0.4f, 3f), Rand(1.7f, 3.1f) * size, Rand(0.8f, 1.6f));
        }
    }

    /// <summary>몸이 구멍 둘레를 긁고 지나감 (meters: 이번 프레임에 지나간 길이). 흙이 부스러지고 옅은 먼지가 남</summary>
    public void Rub(Ring ring, float meters)
    {
        ring.rubbed += Mathf.Abs(meters);
        const float step = 0.5f;
        for (; ring.rubbed > step; ring.rubbed -= step)
        {
            Vector3 outward = Outward(Rand(0f, 1f)), edge = ring.crater.Center + outward * (Radius * ring.crater.Narrow * Rand(0.84f, 1f));
            float size = Scale / 3f;
            if (Rand(0f, 1f) < PuffsPerMeter * step) Puff(OnFloor(edge, 0f), outward * Rand(0.6f, 2.4f) + Vector3.up * Rand(0.3f, 1.2f), Rand(1f, 2f) * size, Rand(0.6f, 1.2f));
            if (Rand(0f, 1f) < StonesPerMeter * step) ShockwaveFx.Pebble(edge + Vector3.up * (0.5f * size), outward * Rand(0.5f, 3.5f) + Vector3.up * Rand(1.5f, 4.5f), Rand(0.06f, 0.2f));
        }
    }

    /// <summary>at 둘레(spread m 안)에서 튀어 오르는 돌</summary>
    public void Pebbles(int count, Vector3 at, float spread = 0.8f)
    {
        Build();
        for (; count > 0; count--)
            Stone(at + Spread(spread), Spread(4f) + Vector3.up * Rand(4f, 10f), Mathf.Lerp(0.14f, 0.5f, Rand(0f, 1f) * Rand(0f, 1f)));
    }

    /// <summary>at 둘레(spread m 안)에서 바깥으로 퍼지는 먼지</summary>
    public void Dust(int count, float speed, float minSize, float maxSize, Vector3 at, float spread = 2.5f)
    {
        for (int i = 0; i < count; i++)
        {
            Vector3 outward = Outward((i + Rand(0f, 1f)) / count);
            Puff(at + outward * Rand(0.2f, spread), (outward + Vector3.up * Rand(0.1f, 0.5f)) * (speed * Rand(0.4f, 1f)), Rand(minSize, maxSize) * 0.7f, Rand(0.7f, 1.4f));
        }
    }

    static void Puff(Vector3 at, Vector3 velocity, float size, float life) => ShockwaveFx.Puff(at, velocity, size, life);

    void Stone(Vector3 at, Vector3 velocity, float size) => _debris.Emit(new ParticleSystem.EmitParams { position = at + Vector3.up * 0.3f, velocity = velocity, startSize = size }, 1);

    Vector3 OnFloor(Vector3 at, float spread)
    {
        at += Outward(Rand(0f, 1f)) * spread;
        at.y = ShockwaveFx.FloorAt(at, at.y);
        return at;
    }

    Vector3 Spread(float reach) => Outward(Rand(0f, 1f)) * (Rand(0f, 1f) * reach);
    static Vector3 Outward(float turn) => new Vector3(Mathf.Sin(turn * Mathf.PI * 2f), 0f, Mathf.Cos(turn * Mathf.PI * 2f));
    float Rand(float min, float max) => min + (float)_random.NextDouble() * (max - min);

    void OnDestroy()
    {
        foreach (var c in _craters) c.Dispose();
        if (_root) Destroy(_root.gameObject);
        foreach (var o in new Object[] { _earth, _mouth, _floor, _stone, _ground }) if (o) Destroy(o);
        foreach (var mesh in _stones) if (mesh) Destroy(mesh);
    }

    // ───────────────────────── 만들기 ─────────────────────────

    void Build()
    {
        if (_root) return;
        _current = this;
        TryGetComponent(out _boss);
        // 보스가 맞아 빨개질 때 같이 물들지 않게 보스의 자식으로 두지 않음
        _root = new GameObject("WormHoles").transform;

        float ground = transform.position.y;
        Material broken = Resources.Load<Material>("Effects/FloorChunkBroken"), tile = FloorMaterial();
        _stone = new Material(broken) { renderQueue = InsideQueue };
        _floor = new Material(tile) { renderQueue = InsideQueue };
        // 흙: 바닥과 같은 크레파스 결에 돌 무늬만 없음. 내려갈수록 어두워짐
        _earth = new Material(tile) { renderQueue = InsideQueue, color = soilColor };
        _earth.SetFloat("_SceneryKind", 3f);
        _earth.SetFloat("_SceneryBrush", 1.4f);
        Darken(_earth, ground, new Color(0.05f, 0.03f, 0.045f));
        _mouth = new Material(Resources.Load<Shader>("HoleMask")) { renderQueue = MouthQueue };
        _ground = new Material(Resources.Load<Shader>("HoleGround"));

        // 보스 몸은 구멍 입구보다 먼저 그려 땅속으로 이어진 것이 보이고, 깊을수록 어둠에 묻힘
        if (_boss && _boss.model)
            foreach (var r in _boss.model.GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.materials)
                {
                    if (!m.HasProperty("_GradLow")) continue;
                    m.renderQueue = BodyQueue;
                    Darken(m, ground, new Color(0.08f, 0.05f, 0.07f));
                }

        for (int i = 0; i < _stones.Length; i++) _stones[i] = StoneMesh(new System.Random(3 + i));
        _home = NewRing();
        _debris = BuildDebris();
    }

    // 바닥(가운데는 0.7 m 낮음)부터 5 m 아래까지 어두워짐
    static void Darken(Material m, float ground, Color deep)
    {
        m.SetFloat("_GradTop", ground - 0.8f);
        m.SetFloat("_GradBottom", ground - 5f);
        m.SetColor("_GradLow", deep);
        m.SetColor("_GradHigh", Color.white);
    }

    // 깨진 바닥판의 무늬가 둘레와 이어지게 발밑의 진짜 바닥 재질을 씀
    Material FloorMaterial()
    {
        foreach (var hit in Physics.RaycastAll(transform.position + Vector3.up * 20f, Vector3.down, 40f, ~0, QueryTriggerInteraction.Ignore))
            if (hit.collider.TryGetComponent(out MeshRenderer r) && r.sharedMaterial && r.sharedMaterial.IsKeywordEnabled("_SCENERY")) return r.sharedMaterial;
        return Resources.Load<Material>("Effects/FloorChunk");
    }

    Ring NewRing()
    {
        var ring = new Ring { crater = new WormCrater(_root, _rings.Count, _earth, _mouth, new[] { _floor, _stone }, _ground) };
        _rings.Add(ring);
        _craters.Add(ring.crater);
        return ring;
    }

    ParticleSystem BuildDebris()
    {
        var go = new GameObject("Debris");
        go.transform.SetParent(_root, false);
        var ps = go.AddComponent<ParticleSystem>();
        var emission = ps.emission;
        emission.enabled = false; // Emit으로만 냄
        var shape = ps.shape;
        shape.enabled = false;

        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = _stone;
        renderer.renderMode = ParticleSystemRenderMode.Mesh;
        renderer.SetMeshes(_stones);
        renderer.enableGPUInstancing = false;
        renderer.alignment = ParticleSystemRenderSpace.World;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;

        var main = ps.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = MaxStones;
        main.startLifetime = new ParticleSystem.MinMaxCurve(2f, 3.6f);
        main.gravityModifier = 2.1f;
        main.startRotation3D = true;
        main.startRotationX = main.startRotationY = main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);

        var spinning = ps.rotationBySpeed; // 날아갈 때는 빨리 돌고 바닥에 멎으면 같이 멎음
        spinning.enabled = true;
        spinning.separateAxes = true;
        spinning.range = new Vector2(0.4f, 12f);
        spinning.x = spinning.y = spinning.z = new ParticleSystem.MinMaxCurve(6f, new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(1f, 1f)), new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(1f, -1f)));

        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 1f, 0f, 0f), new Keyframe(0.8f, 1f, 0f, 0f), new Keyframe(1f, 0f)));

        // 바닥 높이에서 튕기고 금방 멎음
        var collision = ps.collision;
        collision.enabled = true;
        collision.type = ParticleSystemCollisionType.World;
        collision.mode = ParticleSystemCollisionMode.Collision3D;
        collision.quality = ParticleSystemCollisionQuality.Medium;
        collision.collidesWith = ~0;
        collision.enableDynamicColliders = false;
        collision.bounce = 0.24f;
        collision.dampen = 0.45f;
        collision.radiusScale = 0.6f;
        return ps;
    }

    /// <summary>모서리를 비튼 각진 돌 (지름 약 1)</summary>
    static Mesh StoneMesh(System.Random random)
    {
        float R(float a, float b) => a + (float)random.NextDouble() * (b - a);
        const int n = 6;
        Vector3[] high = new Vector3[n], low = new Vector3[n];
        for (int i = 0; i < n; i++)
        {
            Vector3 d = Outward((i + R(-0.3f, 0.3f)) / n);
            high[i] = d * R(0.26f, 0.46f) + Vector3.up * R(0.12f, 0.3f);
            low[i] = d * R(0.34f, 0.54f) + Vector3.down * R(0.1f, 0.28f);
        }
        Vector3 top = Vector3.up * R(0.28f, 0.4f) + Outward(R(0f, 1f)) * 0.1f, bottom = Vector3.down * 0.34f;
        var at = new List<Vector3>();
        void Face(Vector3 a, Vector3 b, Vector3 c)
        {
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), a + b + c) < 0f) (b, c) = (c, b);
            at.Add(a); at.Add(b); at.Add(c);
        }
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            Face(top, high[i], high[j]);
            Face(high[i], low[i], low[j]);
            Face(high[i], low[j], high[j]);
            Face(bottom, low[i], low[j]);
        }
        var uv = new Vector2[at.Count];
        var triangles = new int[at.Count];
        for (int i = 0; i < uv.Length; i++)
        {
            uv[i] = new Vector2(at[i].x + at[i].y * 0.5f, at[i].z + at[i].y * 0.8f) * 0.12f;
            triangles[i] = i;
        }
        var mesh = new Mesh { name = "WormStone" };
        mesh.SetVertices(at);
        mesh.uv = uv;
        mesh.triangles = triangles;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }
}
