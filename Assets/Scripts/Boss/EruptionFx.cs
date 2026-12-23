using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 지렁이가 땅을 뚫고 솟을 때 (시안 C 뒤집히는 바닥판): 구멍 둘레의 바닥판이 들려 뒤집히고 먼지가 터집니다.
/// 같은 돌무늬의 깨진 돌 모양과 떨어질 때의 먼지는 BossRock이 같이 씁니다. 보이기만 하고 피해나 충돌은 없음.
/// 세계 시간에 맞춰 움직여 시간 정지 중에는 멈춥니다. 수치는 모두 임시 값입니다.
/// </summary>
[DefaultExecutionOrder(900)] // 이번 프레임에 낸 먼지를 ShockwaveFx(1000)가 바로 그림
public class EruptionFx : MonoBehaviour
{
    const int Slabs = 13, FewSlabs = 8, Shapes = 5;      // 큰 공격 · 등장, 평소 솟을 때
    const float Lesser = 0.75f;                          // 평소 솟을 때 바닥판과 먼지의 크기
    const float Gravity = 22f;
    const float BurstTime = 0.32f, PuffsPerSecond = 80f; // 솟는 동안 구멍 둘레에서 나오는 먼지
    const float Rest = 2.3f, SinkTime = 0.9f;            // 바닥에 누워 있다가 가라앉음 (초)
    const float ClearOfPlayer = 2.5f;                    // 바닥판 가장자리가 C에게서 떨어질 거리 (m)

    struct Slab
    {
        public Mesh mesh;
        public Vector3 at, velocity, axis, scale;
        public Quaternion turn;
        public float spin, thick, floor, lain; // lain: 누운 뒤 지난 시간 (0 = 아직 날아가는 중)
        public int hits;
    }

    static EruptionFx _current;
    static EruptionFx Current => _current ? _current : _current = new GameObject("EruptionFx").AddComponent<EruptionFx>();

    /// <summary>로딩 화면 동안 미리 만들어 둠. 싸우다 처음 쓸 때 만들면 화면이 멈칫함</summary>
    public static void Warm() => _ = Current;

    readonly List<Slab> _slabs = new List<Slab>();
    readonly System.Random _random = new System.Random(5); // 게임의 난수를 건드리지 않음
    readonly Mesh[] _rockShapes = new Mesh[Shapes], _slabShapes = new Mesh[Shapes];
    readonly Material[] _materials = new Material[2];      // 다듬은 윗면, 깨진 옆면과 아랫면. 구멍 입구(HoleMask)보다 먼저 그려 구멍 안으로 빠지는 것이 보임
    Vector3 _hole;
    float _burstLeft, _owed, _size; // _size: 지금 터지는 먼지의 크기 (1 = 큰 공격)

    // ───────────────────────── 부르는 곳 ─────────────────────────

    /// <summary>hole에서 솟기 시작함. scale = 지렁이 몸 크기 배율. great = 큰 공격 · 등장, 아니면 평소에 솟는 것이라 작고 적게</summary>
    public static void Erupt(Vector3 hole, float scale, Transform player, bool great) => Current.Begin(hole, scale / 3f, player, great);

    /// <summary>튀는 돌을 바닥에서 뜯겨 나온 모양으로 바꿈</summary>
    public static void Dress(MeshFilter filter, MeshRenderer renderer, int index)
    {
        filter.sharedMesh = Current._rockShapes[index % Shapes];
        renderer.sharedMaterials = Current._materials;
    }

    /// <summary>날아가는 돌에서 흘러내리는 흙먼지</summary>
    public static void Trail(Vector3 at, Vector3 velocity, float size, float dt)
    {
        var fx = Current;
        if (fx.Rand(0f, 1f) < 7f * dt)
            ShockwaveFx.Puff(at + new Vector3(fx.Rand(-0.3f, 0.3f), -0.6f, fx.Rand(-0.3f, 0.3f)) * size, velocity * 0.15f, size * fx.Rand(0.6f, 1.05f), fx.Rand(0.45f, 0.85f));
        if (fx.Rand(0f, 1f) < 3.5f * dt) ShockwaveFx.Pebble(at, velocity * 0.6f, fx.Rand(0.08f, 0.2f));
    }

    /// <summary>돌이 바닥에 부딪힘. first = 처음 떨어진 때 (튕긴 뒤에는 약하게)</summary>
    public static void Land(Vector3 at, float size, bool first)
    {
        var fx = Current;
        int count = first ? 10 : 4;
        float hard = first ? 1f : 0.5f;
        for (int i = 0; i < count; i++)
        {
            Vector3 outward = Around((i + fx.Rand(0f, 1f)) / count);
            ShockwaveFx.Puff(at + outward * (size * 0.35f), outward * (fx.Rand(4f, 10f) * hard) + Vector3.up * fx.Rand(0.2f, 1.6f), fx.Rand(1.3f, 2.5f) * Mathf.Lerp(0.6f, 1f, hard), fx.Rand(0.6f, 1.2f));
            outward = Around(fx.Rand(0f, 1f));
            ShockwaveFx.Pebble(at + outward * (size * 0.3f), outward * fx.Rand(2f, 7f) + Vector3.up * (fx.Rand(3f, 8f) * hard), fx.Rand(0.07f, 0.24f));
        }
    }

    public static void Clear()
    {
        if (!_current) return;
        _current._slabs.Clear();
        _current._burstLeft = 0f;
    }

    // ───────────────────────── 솟는 순간 ─────────────────────────

    void Begin(Vector3 hole, float k, Transform player, bool great)
    {
        if (player) ShockwaveFx.KeepVisible = player;
        _hole = hole;
        _hole.y = ShockwaveFx.FloorAt(hole, hole.y);
        _burstLeft = BurstTime;
        _owed = 0f;
        _size = great ? 1f : Lesser;
        int low = great ? 20 : 12, slabs = great ? Slabs : FewSlabs; // low: 바닥을 따라 둘레로 퍼지는 먼지
        for (int i = 0; i < low; i++)
        {
            Vector3 outward = Around((i + Rand(0f, 1f)) / low);
            ShockwaveFx.Puff(_hole + outward * (Rand(6.5f, 8.5f) * k), outward * (Rand(7f, 19f) * _size) + Vector3.up * Rand(0.2f, 1.5f), Rand(2.4f, 4.4f) * k * _size, Rand(0.8f, 1.5f));
        }
        for (int i = 0; i < slabs; i++)
        {
            bool big = i % 2 == 0;
            Vector3 outward = Around((i + Rand(-0.25f, 0.25f)) / slabs);
            float size = (big ? Rand(3.6f, 5.2f) : Rand(2f, 3f)) * k * _size, from = (big ? Rand(7f, 8f) : Rand(5.5f, 7f)) * k;
            float up = (big ? Rand(9.5f, 13.5f) : Rand(11f, 17f)) * Mathf.Sqrt(_size), away = (big ? Rand(4.5f, 8f) : Rand(6f, 11f)) * _size;
            if (player) away = ShortOf(player.position - _hole, outward, from, size * 0.5f + ClearOfPlayer, 2.4f * up / Gravity, away);
            _slabs.Add(new Slab
            {
                mesh = _slabShapes[i % Shapes],
                at = _hole + outward * from + Vector3.up * 0.3f,
                velocity = outward * away + Vector3.up * up,
                axis = Vector3.Cross(Vector3.up, outward), // 바깥쪽으로 뒤집힘
                spin = Rand(150f, 250f),
                turn = Quaternion.Euler(0f, Rand(0f, 360f), 0f),
                scale = new Vector3(size, size * 0.8f, size),
                thick = size * 0.09f,
                floor = _hole.y,
            });
        }
    }

    // C 위에 떨어져 C를 덮지 않게, 그 앞에서 멈출 만큼만 밀려나게 함
    static float ShortOf(Vector3 toPlayer, Vector3 outward, float from, float gap, float time, float speed)
    {
        toPlayer.y = 0f;
        float along = Vector3.Dot(toPlayer, outward);
        if (along <= 0f || (toPlayer - outward * along).magnitude > gap) return speed;
        return Mathf.Min(speed, Mathf.Max(0.5f, (along - gap - from) / time));
    }

    void Update()
    {
        float dt = Time.deltaTime * TimeStop.WorldScale;
        if (dt > 0f && _burstLeft > 0f)
        {
            _burstLeft -= dt;
            for (_owed += dt * PuffsPerSecond * _size; _owed > 1f; _owed--)
            {
                Vector3 outward = Around(Rand(0f, 1f));
                ShockwaveFx.Puff(_hole + outward * Rand(6.4f, 8.4f), outward * Rand(1.5f, 5.5f) + Vector3.up * (Rand(4f, 14f) * _size), Rand(2.6f, 4.4f) * _size, Rand(0.8f, 1.5f));
                if (Rand(0f, 1f) < 0.35f) ShockwaveFx.Pebble(_hole + outward * Rand(5f, 7f), outward * Rand(2f, 9f) + Vector3.up * (Rand(9f, 19f) * _size), Rand(0.1f, 0.32f));
            }
        }
        for (int i = _slabs.Count - 1; i >= 0; i--)
        {
            var slab = _slabs[i];
            if (dt > 0f)
            {
                if (slab.lain > 0f && WormHole.Over(slab.at)) slab.lain = 0f; // 누운 자리가 새로 뚫리면 떨어짐
                if (slab.lain > 0f) slab.lain += dt;
                else Fly(ref slab, dt);
                if (slab.lain > Rest + SinkTime || slab.at.y < slab.floor - 12f)
                {
                    _slabs.RemoveAt(i);
                    continue;
                }
                _slabs[i] = slab;
            }
            Draw(slab);
        }
    }

    void Fly(ref Slab slab, float dt)
    {
        slab.velocity += Vector3.down * (Gravity * dt);
        slab.at += slab.velocity * dt;
        slab.turn = Quaternion.AngleAxis(slab.spin * dt, slab.axis) * slab.turn;
        if (slab.hits == 0 && Rand(0f, 1f) < 8f * dt) ShockwaveFx.Puff(slab.at, slab.velocity * 0.15f, Rand(0.9f, 1.8f), Rand(0.4f, 0.8f));
        if (slab.velocity.y < 0f && slab.at.y > slab.floor - 0.5f && !WormHole.Over(slab.at)) // 뚫린 구멍 위로 떨어지면 그대로 빠짐
        {
            slab.floor = ShockwaveFx.FloorAt(slab.at, slab.floor);
            if (slab.at.y < slab.floor + slab.thick) Hit(ref slab);
        }
        if (slab.hits > 0)
        {
            // 부딪힌 뒤에는 가까운 면으로 납작하게 누움
            Vector3 up = slab.turn * Vector3.up;
            Quaternion flat = Quaternion.FromToRotation(up, up.y >= 0f ? Vector3.up : Vector3.down) * slab.turn;
            slab.turn = Quaternion.Slerp(slab.turn, flat, 1f - Mathf.Exp(-14f * dt));
        }
    }

    void Hit(ref Slab slab)
    {
        slab.at.y = slab.floor + slab.thick;
        float hard = Mathf.InverseLerp(1f, 12f, -slab.velocity.y);
        int puffs = slab.hits == 0 ? 9 : 3;
        for (int i = 0; i < puffs; i++)
        {
            Vector3 outward = Around(Rand(0f, 1f)), at = slab.at - Vector3.up * slab.thick;
            ShockwaveFx.Puff(at + outward * (slab.scale.x * 0.4f), outward * (Rand(3f, 8f) * hard) + Vector3.up * Rand(0.1f, 1f), Rand(1.1f, 2.2f) * Mathf.Lerp(0.6f, 1f, hard), Rand(0.5f, 1f));
            if (i < 3) ShockwaveFx.Pebble(at + outward, outward * Rand(1f, 5f) + Vector3.up * Rand(2f, 6f), Rand(0.07f, 0.2f));
        }
        if (slab.velocity.y > -3.2f || ++slab.hits > 3) slab.lain = 1e-4f;
        slab.velocity = new Vector3(slab.velocity.x * 0.55f, slab.velocity.y * -0.26f, slab.velocity.z * 0.55f);
        slab.spin *= 0.35f;
    }

    void Draw(in Slab slab)
    {
        float sunk = Mathf.SmoothStep(0f, 1f, (slab.lain - Rest) / SinkTime) * (slab.thick * 2f + 0.3f);
        var place = Matrix4x4.TRS(slab.at + Vector3.down * sunk, slab.turn, slab.scale);
        for (int i = 0; i < _materials.Length; i++)
            Graphics.RenderMesh(new RenderParams(_materials[i])
            {
                shadowCastingMode = ShadowCastingMode.On,
                receiveShadows = true,
                worldBounds = new Bounds(slab.at, Vector3.one * (slab.scale.x * 2f)),
            }, slab.mesh, i, place);
    }

    float Rand(float min, float max) => min + (float)_random.NextDouble() * (max - min);
    static Vector3 Around(float turns) => new Vector3(Mathf.Sin(turns * Mathf.PI * 2f), 0f, Mathf.Cos(turns * Mathf.PI * 2f));

    // ───────────────────────── 돌 만들기 ─────────────────────────

    void Awake()
    {
        _materials[0] = new Material(Resources.Load<Material>("Effects/FloorChunk")) { renderQueue = WormHole.InsideQueue };
        _materials[1] = new Material(Resources.Load<Material>("Effects/FloorChunkBroken")) { renderQueue = WormHole.InsideQueue };
        var random = new System.Random(11);
        for (int i = 0; i < Shapes; i++)
        {
            _rockShapes[i] = Chunk(random, 0.8f, 0.34f, 0.26f);
            _slabShapes[i] = Chunk(random, 0.2f, 0.14f, 0.45f);
        }
    }

    void OnDestroy()
    {
        foreach (var material in _materials) Destroy(material);
        foreach (var mesh in _rockShapes) Destroy(mesh);
        foreach (var mesh in _slabShapes) Destroy(mesh);
    }

    /// <summary>바닥에서 뜯겨 나온 조각 (지름 약 1). 윗면은 다듬은 돌, 옆과 아래는 거칠게 깨진 면. grain = 무늬의 촘촘함</summary>
    static Mesh Chunk(System.Random random, float thick, float rough, float grain)
    {
        float R(float a, float b) => a + (float)random.NextDouble() * (b - a);
        int n = random.Next(5, 8);
        Vector3[] top = new Vector3[n], middle = new Vector3[n], low = new Vector3[n];
        float half = thick * 0.5f, u = R(0f, 1f), v = R(0f, 1f);
        for (int i = 0; i < n; i++)
        {
            Vector3 corner = Around((i + R(-0.28f, 0.28f)) / n) * R(0.4f, 0.56f);
            top[i] = corner + Vector3.up * half;
            middle[i] = corner * R(0.95f, 1.12f) + Vector3.up * (thick * R(-0.05f, 0.22f));
            low[i] = corner * R(0.45f, 0.85f) + Vector3.down * (half + R(-rough, rough) * 0.4f);
        }

        var vertices = new List<Vector3>();
        var uvs = new List<Vector2>();
        List<int> smooth = new List<int>(), broken = new List<int>();
        void Face(Vector3 a, Vector3 b, Vector3 c, bool upper)
        {
            // 바깥(윗면은 위)을 보게 순서를 맞춤
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), upper ? Vector3.up : a + b + c) < 0f) (b, c) = (c, b);
            foreach (var p in new[] { a, b, c })
            {
                (upper ? smooth : broken).Add(vertices.Count);
                vertices.Add(p);
                uvs.Add(new Vector2(u + (upper ? p.x : p.x + p.y * 0.5f) * grain, v + (upper ? p.z : p.z + p.y * 0.8f) * grain));
            }
        }
        Vector3 center = Vector3.up * half, bottom = new Vector3(R(-0.12f, 0.12f), -half - rough * 0.35f, R(-0.12f, 0.12f));
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            Face(center, top[i], top[j], true);
            Face(top[i], middle[i], middle[j], false);
            Face(top[i], middle[j], top[j], false);
            Face(middle[i], low[i], low[j], false);
            Face(middle[i], low[j], middle[j], false);
            Face(bottom, low[i], low[j], false);
        }

        var mesh = new Mesh { name = "FloorChunk", subMeshCount = 2 };
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(smooth, 0);
        mesh.SetTriangles(broken, 1);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }
}
