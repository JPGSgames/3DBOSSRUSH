using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 돌진의 겉모습 (시안 A "흙 물살"). 판정은 WormChase가 하고 여기서는 그리기만 합니다.
///  - 튀어나가는 순간: 몸이 솟은 구멍 둘레에서 먼지가 터짐
///  - 머리가 바닥에 닿는 순간: 나아가는 쪽으로 먼지와 자갈이 퍼짐
///  - 바닥을 쓸고 가는 동안: 배가 물을 가르듯 몸 양옆으로 먼지가 갈라지고, 꼬리까지 지나는 내내 옆으로 밀려남
/// 먼지 덩이와 자갈은 ShockwaveFx가 그립니다. C를 가리는 자리의 먼지는 옅어집니다. 시간 정지 중에는 같이 멈춥니다. 수치는 모두 임시 값입니다.
/// </summary>
[DefaultExecutionOrder(1000)] // 카메라가 움직인 뒤
public class ChargeFx : MonoBehaviour
{
    // 머리가 바닥을 쓸고 지나간 자리
    struct Mark
    {
        public Vector3 at, forward, side;
        public float head;                 // 이 자리를 지날 때의 WormBoss.headAt
        public float along, born;          // 길을 따라 몇 m, 지나간 때
        public float left, right;          // 양옆 SideReach만큼 떨어진 바닥 높이
    }

    const float Step = 0.75f;              // 자국 사이 (m)
    const float SideReach = 6f;
    const float TouchHeight = 8.5f;        // 머리가 바닥에서 이보다 낮으면 쓸고 가는 것으로 침 (m)
    const float FollowTime = 2.5f;         // 돌진이 도중에 끊겨도 이 뒤로는 따라가지 않음 (초)
    const float PartedLife = 1.5f, SweptLife = 1.7f;
    const int SweptColumns = 7;

    static ChargeFx _current;

    readonly List<Mark> _marks = new List<Mark>(64);
    readonly List<Vector3> _vertices = new List<Vector3>(1024);
    readonly List<Vector4> _shapes = new List<Vector4>(1024), _states = new List<Vector4>(1024);
    readonly List<int> _triangles = new List<int>(4096);
    readonly System.Random _random = new System.Random(7); // 게임의 Random 순서를 건드리지 않음
    Mesh _mesh;
    MeshRenderer _renderer;
    WormBoss _boss;
    Transform _player;
    Vector3 _lastHead;
    float _now, _begun, _along, _lastAt;
    int _seed;
    bool _following, _landed;

    static ChargeFx Current => _current ? _current : _current = new GameObject("ChargeFx").AddComponent<ChargeFx>();

    // ───────────────────────── 부르는 곳 ─────────────────────────

    /// <summary>튀어나가는 순간. 그 뒤로는 머리가 땅에 파고들 때까지 스스로 따라감</summary>
    public static void Begin(WormBoss boss, Transform player)
    {
        var fx = Current;
        fx._boss = boss;
        fx._player = player;
        fx._marks.Clear();
        fx._landed = false;
        fx._following = true;
        fx._begun = fx._now;
        fx._along = 0f;
        fx._seed = (fx._seed + 3) % 17;
        fx._lastHead = boss.HeadPosition;
        fx._lastAt = boss.headAt;
        fx.Launch();
    }

    public static void Clear()
    {
        if (!_current) return;
        _current._marks.Clear();
        _current._following = false;
    }

    /// <summary>C가 가려지지 않게: 카메라와 C 사이의 먼지는 옅게 (0~1)</summary>
    internal static float Aside(Vector3 at, Vector3 eye)
    {
        if (!_current || !_current._player) return 1f;
        Vector3 to = _current._player.position - eye;
        float t = Mathf.Clamp01(Vector3.Dot(at - eye, to) / Mathf.Max(0.01f, to.sqrMagnitude));
        if (t >= 0.97f) return 1f; // C보다 뒤
        return Mathf.Lerp(0.3f, 1f, Mathf.InverseLerp(1f, 3f, (at - eye - to * t).magnitude));
    }

    // ───────────────────────── 먼지가 이는 순간 ─────────────────────────

    void Launch()
    {
        Vector3 at = _boss.HeadPosition;
        for (float along = 0f; along < _boss.BodyLength; along += 1f)
        {
            at = _boss.Path.Position(_boss.headAt - along);
            if (at.y < _boss.Ground + 1f) break; // 몸이 땅에서 나온 자리
        }
        at.y = FloorAt(at, _boss.Ground);
        for (int i = 0; i < 26; i++)
        {
            Vector3 outward = Around(Rand(0f, 360f));
            ShockwaveFx.Puff(at + outward * Rand(6f, 8.5f), outward * Rand(5f, 12f) + Vector3.up * 0.4f, Rand(2.2f, 4f), Rand(0.7f, 1.3f));
            if (i < 12) ShockwaveFx.Pebble(at + outward * 6.5f, outward * Rand(2f, 7f) + Vector3.up * Rand(4f, 9f), PebbleSize());
        }
    }

    void Land(Vector3 at, Vector3 forward)
    {
        const int puffs = 34;
        float facing = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
        for (int i = 0; i < puffs; i++)
        {
            Vector3 outward = Around(facing + Mathf.Lerp(-115f, 115f, (i + Rand(0f, 1f)) / puffs));
            ShockwaveFx.Puff(at + outward * Rand(4f, 6f), outward * Rand(9f, 24f) + Vector3.up * Rand(0.2f, 1.6f), Rand(2.2f, 4.3f), Rand(0.7f, 1.4f));
        }
        for (int i = 0; i < 26; i++)
        {
            Vector3 outward = Around(facing + Rand(-110f, 110f));
            ShockwaveFx.Pebble(at + outward * 4.5f, outward * Rand(5f, 16f) + Vector3.up * Rand(5f, 14f), PebbleSize());
        }
    }

    void Follow()
    {
        Vector3 head = _boss.HeadPosition, before = _lastHead;
        _lastHead = head;
        float floor = FloorAt(head, _boss.Ground), over = head.y - floor;
        if (_landed && over < -1.5f || _boss.Stunned || _now - _begun > FollowTime || !_boss.Target || _boss.Target.IsDead)
        {
            _following = false; // 파고들었거나 돌진이 끊김
            return;
        }
        if (over > TouchHeight) return;

        bool first = _marks.Count == 0;
        Vector3 last = first ? before : _marks[_marks.Count - 1].at, go = head - last;
        go.y = 0f;
        float far = go.magnitude;
        int steps = Mathf.FloorToInt(far / Step); // 거의 수직으로 내려오는 동안에는 자국이 한곳에 겹치지 않음
        if (steps == 0 || !first && Vector3.Dot(go, _marks[_marks.Count - 1].forward) <= 0f) return;
        go /= far;
        if (!_landed)
        {
            _landed = true;
            Land(new Vector3(head.x, floor, head.z) + go * 2f, go);
        }
        Vector3 side = Vector3.Cross(Vector3.up, go);
        for (int i = 1; i <= steps; i++)
        {
            Vector3 at = last + go * (Step * i);
            at.y = FloorAt(at, floor);
            _along += Step;
            var mark = new Mark { at = at, forward = go, side = side, head = _boss.headAt, along = _along, born = _now, left = FloorAt(at - side * SideReach, at.y), right = FloorAt(at + side * SideReach, at.y) };
            _marks.Add(mark);
            for (int way = -1; way <= 1; way += 2)
            {
                for (int n = 0; n < 2; n++)
                    ShockwaveFx.Puff(Beside(mark, way * Rand(4f, 5.5f)), side * (way * Rand(7f, 16f)) + go * Rand(5f, 14f), Rand(2f, 3.8f), Rand(0.6f, 1.2f));
                if (Rand(0f, 1f) < 0.7f)
                    ShockwaveFx.Pebble(Beside(mark, way * 4.2f), side * (way * Rand(3f, 9f)) + go * Rand(2f, 9f) + Vector3.up * Rand(3f, 9f), PebbleSize());
            }
        }
    }

    // 꼬리까지 지나가는 동안 몸에 밀려 옆으로 계속 일어남
    void Rub(float dt)
    {
        for (int i = 0; i < _marks.Count; i++)
        {
            var mark = _marks[i];
            float passed = _boss.headAt - mark.head;
            if (passed <= 0f || passed > _boss.BodyLength) continue;
            float way = Rand(0f, 1f) < 0.5f ? -1f : 1f;
            if (Rand(0f, 1f) < 5f * dt)
                ShockwaveFx.Puff(Beside(mark, way * Rand(3.5f, 5f)), mark.side * (way * Rand(4f, 10f)) + mark.forward * Rand(1f, 6f), Rand(2f, 3.6f), Rand(0.6f, 1.2f));
            if (Rand(0f, 1f) < dt)
                ShockwaveFx.Pebble(Beside(mark, way * 3f), mark.side * (way * Rand(2f, 6f)) + mark.forward * Rand(1f, 5f) + Vector3.up * Rand(2f, 6f), PebbleSize());
        }
    }

    static float FloorAt(Vector3 at, float otherwise) => ShockwaveFx.LowestFloor(new Vector3(at.x, otherwise + 25f, at.z), out float y) ? y : otherwise;

    static Vector3 Around(float degrees) => Quaternion.Euler(0f, degrees, 0f) * Vector3.forward;

    static Vector3 Beside(in Mark mark, float offset)
    {
        Vector3 at = mark.at + mark.side * offset;
        at.y = Mathf.Lerp(mark.at.y, offset < 0f ? mark.left : mark.right, Mathf.Abs(offset) / SideReach);
        return at;
    }

    float PebbleSize() => Rand(0f, 1f) < 0.2f ? Rand(0.2f, 0.34f) : Rand(0.06f, 0.16f);
    float Rand(float min, float max) => min + (float)_random.NextDouble() * (max - min);

    // ───────────────────────── 그리기 ─────────────────────────

    void Awake()
    {
        _mesh = new Mesh { name = "ChargeFx" };
        _mesh.MarkDynamic();
        gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
        _renderer = gameObject.AddComponent<MeshRenderer>();
        _renderer.sharedMaterial = ShockwaveFx.Paint;
        _renderer.shadowCastingMode = ShadowCastingMode.Off;
        _renderer.receiveShadows = false;
        _renderer.sortingOrder = -1; // 먼지 덩이보다 먼저
        _renderer.enabled = false;
    }

    void OnDestroy() => Destroy(_mesh);

    void LateUpdate()
    {
        float dt = Time.deltaTime * TimeStop.WorldScale;
        _now += dt;
        int gone = 0;
        while (gone < _marks.Count && _now - _marks[gone].born > SweptLife) gone++;
        _marks.RemoveRange(0, gone);

        if (dt > 0f && _boss)
        {
            if (_following) Follow();
            if (_boss.headAt > _lastAt) Rub(dt); // 기절하거나 멈추면 먼지도 더 일지 않음
            _lastAt = _boss.headAt;
        }
        var camera = _marks.Count > 1 ? Camera.main : null;
        _renderer.enabled = camera;
        if (camera) Build(camera.transform.position);
    }

    void Build(Vector3 eye)
    {
        _vertices.Clear();
        _shapes.Clear();
        _states.Clear();
        _triangles.Clear();

        Swept();
        for (int layer = 1; layer >= 0; layer--)
            for (int way = -1; way <= 1; way += 2)
                Parted(way, layer, eye);

        _mesh.Clear();
        _mesh.SetVertices(_vertices);
        _mesh.SetUVs(0, _shapes);
        _mesh.SetUVs(1, _states);
        _mesh.SetTriangles(_triangles, 0, false);
        _mesh.bounds = new Bounds(eye, Vector3.one * 600f); // 늘 그림
    }

    // 길의 앞뒤 끝은 서서히 사라짐
    float Ends(int i) => Mathf.SmoothStep(0f, 1f, i / 4f) * Mathf.SmoothStep(0f, 1f, (_marks.Count - 1 - i) / 3f);

    void Swept()
    {
        int first = _vertices.Count;
        for (int i = 0; i < _marks.Count; i++)
        {
            var mark = _marks[i];
            float age = _now - mark.born, k = Mathf.Clamp01(age / SweptLife), wide = 9f * (0.6f + 0.5f * (1f - Mathf.Exp(-3f * age)));
            for (int j = 0; j < SweptColumns; j++)
            {
                float across = j * 2f / (SweptColumns - 1) - 1f;
                Point(Beside(mark, across * wide) + Vector3.up * 0.06f, mark.along, across, ShockwaveFx.Kind.Swept, _seed + 5, Ends(i) * (1f - k * k), k, age);
            }
        }
        Stitch(first, SweptColumns);
    }

    void Parted(int way, int layer, Vector3 eye)
    {
        const float top = 1.3f; // 솟은 먼지가 잘리지 않을 여유
        int first = _vertices.Count;
        for (int i = 0; i < _marks.Count; i++)
        {
            var mark = _marks[i];
            float age = _now - mark.born, k = Mathf.Clamp01(age / PartedLife), ends = Ends(i);
            float offset = 3.8f + 8.5f * (1f - Mathf.Exp(-2.4f * age)) - layer * 1.3f;
            float height = (layer == 0 ? 3f : 4f) * Mathf.Lerp(0.25f, 1f, ends) * Mathf.SmoothStep(0.15f, 1f, age / 0.16f) * (1f - 0.25f * k);
            Vector3 at = Beside(mark, way * offset), lean = mark.side * (way * height * 0.45f), middle = at + Vector3.up;
            float alpha = ends * (1f - k * k) * (layer == 0 ? 1f : 0.8f) * Mathf.InverseLerp(2f, 5.5f, Vector3.Distance(eye, middle)) * Aside(middle, eye);
            for (int j = 0; j < 2; j++)
                Point(at + (Vector3.up * (height * top) + lean) * j, mark.along + layer * 7f, j * top, ShockwaveFx.Kind.Parted, _seed + layer * 11 + way + 1, alpha, k, age);
        }
        Stitch(first, 2);
    }

    void Point(Vector3 at, float x, float y, ShockwaveFx.Kind kind, int seed, float alpha, float k, float age)
    {
        _vertices.Add(at);
        _shapes.Add(new Vector4(x, y, (int)kind, seed));
        _states.Add(new Vector4(0f, alpha, k, age));
    }

    void Stitch(int first, int columns)
    {
        for (int i = 0; i < _marks.Count - 1; i++)
            for (int j = 0; j < columns - 1; j++)
            {
                int a = first + i * columns + j, b = a + columns;
                _triangles.Add(a); _triangles.Add(b); _triangles.Add(a + 1);
                _triangles.Add(a + 1); _triangles.Add(b); _triangles.Add(b + 1);
            }
    }
}
