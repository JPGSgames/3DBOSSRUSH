using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 기어가기의 겉모습 (시안 A "끌린 먼지"). 움직임과 판정은 WormChase가 하고 여기서는 그리기만 합니다.
///  - 몸이 바닥에 붙어 지나가는 동안 배가 쓸리는 양옆에서 낮은 먼지가 이어지고, 바닥에는 쓸린 자국이 깔림
///  - 꼬리까지 지나가면 가라앉음. 보스가 멈추거나 기절해도 가라앉음
/// 먼지 덩이와 자갈은 ShockwaveFx가 그립니다. 시간 정지 중에는 같이 멈춥니다. 수치는 모두 임시 값입니다.
/// </summary>
[DefaultExecutionOrder(1000)] // 카메라가 움직인 뒤
public class CrawlFx : MonoBehaviour
{
    // 머리가 지나간 자리
    struct Mark
    {
        public Vector3 at, forward, side;
        public float head;                 // 이 자리를 지날 때의 WormBoss.headAt
        public float along, born;          // 길을 따라 몇 m, 지나간 때
        public float left, right;          // 양옆 SideReach만큼 떨어진 바닥 높이
        public float freed;                // 몸이 다 지나간 때 (아직이면 음수)
    }

    // 한 번 기어간 길. 몸이 길어서(약 85m) 다음 기어가기가 시작될 때도 앞의 길을 아직 지나고 있음
    class Lane
    {
        public readonly List<Mark> marks = new List<Mark>(48);
        public int seed;
    }

    const float Step = 0.75f;              // 자국 사이 (m)
    const float SideReach = 7f;
    const float LowHead = 2.5f, HighHead = 8.5f; // 머리가 바닥에서 이 사이 높이일 때만 기어가는 것으로 침 (m)
    const float Settle = 1.5f;             // 몸이 지나간 뒤 가라앉는 시간 (초)
    const int SweptColumns = 7;

    static readonly float[] Rows = { 0f, 0.75f, 1.6f }, RowAlpha = { 1f, 1f, 0f }; // 먼지 윗부분은 스러지게

    static CrawlFx _current;

    readonly List<Lane> _lanes = new List<Lane>(4);
    readonly Stack<Lane> _spare = new Stack<Lane>(4);
    readonly List<Vector3> _vertices = new List<Vector3>(2048);
    readonly List<Vector4> _shapes = new List<Vector4>(2048), _states = new List<Vector4>(2048);
    readonly List<int> _triangles = new List<int>(8192);
    readonly System.Random _random = new System.Random(5); // 게임의 Random 순서를 건드리지 않음
    Mesh _mesh;
    MeshRenderer _renderer;
    WormBoss _boss;
    float _now, _lastAt, _end;
    float _churn;                          // 먼지가 끓어오른 정도. 몸이 움직일 때만 늘어남
    float _busy;                           // 몸이 움직이고 있는 정도 (0~1)
    int _seed;
    bool _following;

    static CrawlFx Current => _current ? _current : _current = new GameObject("CrawlFx").AddComponent<CrawlFx>();

    /// <summary>로딩 화면 동안 미리 만들어 둠. 싸우다 처음 쓸 때 만들면 화면이 멈칫함</summary>
    public static void Warm() => _ = Current;

    // ───────────────────────── 부르는 곳 ─────────────────────────

    /// <summary>기어갈 길을 만든 뒤에 부름. 그 길이 끝날 때까지 스스로 머리를 따라감</summary>
    public static void Begin(WormBoss boss, Transform player)
    {
        var fx = Current;
        ShockwaveFx.KeepVisible = player;
        if (boss.headAt < fx._lastAt) fx.Release(); // 길을 처음부터 다시 시작했음
        fx._lastAt = boss.headAt;
        fx._boss = boss;
        fx._end = boss.Path.End;
        fx._following = true;
        var lane = fx._spare.Count > 0 ? fx._spare.Pop() : new Lane();
        lane.seed = fx._seed = (fx._seed + 3) % 17;
        fx._lanes.Add(lane);
    }

    public static void Clear()
    {
        if (!_current) return;
        for (int i = _current._lanes.Count - 1; i >= 0; i--) _current.Drop(i);
        _current._following = false;
        _current._busy = 0f;
    }

    void Drop(int i)
    {
        _lanes[i].marks.Clear();
        _spare.Push(_lanes[i]);
        _lanes.RemoveAt(i);
    }

    // ───────────────────────── 먼지가 이는 순간 ─────────────────────────

    void Follow()
    {
        if (_boss.headAt > _end)
        {
            _following = false;
            return;
        }
        Vector3 head = _boss.HeadPosition, heading = _boss.Path.Direction(_boss.headAt);
        heading.y = 0f;
        float floor = ShockwaveFx.FloorAt(head, _boss.Ground), over = head.y - floor;
        if (over < LowHead || over > HighHead || heading.magnitude < 0.7f) return; // 솟거나 파고드는 중

        var marks = _lanes[_lanes.Count - 1].marks;
        bool first = marks.Count == 0;
        Vector3 last = first ? head - heading.normalized * Step : marks[marks.Count - 1].at, go = head - last;
        go.y = 0f;
        float far = go.magnitude;
        int steps = Mathf.FloorToInt(far / Step + 0.001f);
        if (steps == 0) return;
        go /= far;
        Vector3 side = Vector3.Cross(Vector3.up, go);
        float along = first ? 0f : marks[marks.Count - 1].along;
        for (int i = 1; i <= steps; i++)
        {
            Vector3 at = last + go * (Step * i);
            at.y = ShockwaveFx.FloorAt(at, floor);
            marks.Add(new Mark
            {
                at = at, forward = go, side = side, head = _boss.headAt, along = along + Step * i, born = _now, freed = -1f,
                left = ShockwaveFx.FloorAt(at - side * SideReach, at.y), right = ShockwaveFx.FloorAt(at + side * SideReach, at.y)
            });
        }
    }

    // 꼬리까지 지나가는 동안 배에 쓸려 계속 일어남. 빠르게 지나갈수록 많이
    void Rub(float dt, float speed)
    {
        float chance = Mathf.Min(speed / 10f, 1.6f) * dt;
        foreach (var lane in _lanes)
            for (int i = 0; i < lane.marks.Count; i++)
            {
                var mark = lane.marks[i];
                if (mark.freed >= 0f) continue;
                if (_boss.headAt - mark.head > _boss.BodyLength)
                {
                    mark.freed = _now;
                    lane.marks[i] = mark;
                    continue;
                }
                float way = Rand(0f, 1f) < 0.5f ? -1f : 1f;
                if (Rand(0f, 1f) < 2.6f * chance)
                    ShockwaveFx.Puff(Beside(mark, way * Rand(3.8f, 5.2f)), mark.side * (way * Rand(1.5f, 5f)) + mark.forward * Rand(1f, 4f), Rand(2f, 3.8f), Rand(0.8f, 1.5f));
                if (Rand(0f, 1f) < 0.5f * chance)
                    ShockwaveFx.Pebble(Beside(mark, way * Rand(3.6f, 5f)), mark.side * (way * Rand(1f, 4f)) + mark.forward * Rand(1f, 4f) + Vector3.up * Rand(1.5f, 4.5f), Rand(0f, 1f) < 0.2f ? Rand(0.2f, 0.34f) : Rand(0.06f, 0.16f));
            }
    }

    // 몸이 길을 버림 (기절 · 쓰러짐 · 서 있는 동작): 남은 먼지는 가라앉음
    void Release()
    {
        _following = false;
        foreach (var lane in _lanes)
            for (int i = 0; i < lane.marks.Count; i++)
            {
                var mark = lane.marks[i];
                if (mark.freed >= 0f) continue;
                mark.freed = _now;
                lane.marks[i] = mark;
            }
    }

    static Vector3 Beside(in Mark mark, float offset)
    {
        Vector3 at = mark.at + mark.side * offset;
        at.y = Mathf.LerpUnclamped(mark.at.y, offset < 0f ? mark.left : mark.right, Mathf.Abs(offset) / SideReach);
        return at;
    }

    float Rand(float min, float max) => min + (float)_random.NextDouble() * (max - min);

    // ───────────────────────── 그리기 ─────────────────────────

    void Awake()
    {
        _mesh = new Mesh { name = "CrawlFx" };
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
        if (dt > 0f && _boss && _lanes.Count > 0) Advance(dt);

        var camera = _lanes.Count > 0 ? Camera.main : null;
        _renderer.enabled = camera;
        if (camera) Build(camera.transform.position);
    }

    void Advance(float dt)
    {
        float moved = _boss.headAt - _lastAt;
        _lastAt = _boss.headAt;
        if (_boss.Stunned || _boss.Path == null || moved < 0f || !_boss.Target || _boss.Target.IsDead) Release();
        else
        {
            if (_following) Follow();
            if (moved > 0f) Rub(dt, moved / dt);
        }
        _churn += Mathf.Clamp(moved, 0f, 16f * dt) * 0.045f;
        _busy = Mathf.MoveTowards(_busy, moved > dt ? 1f : 0f, dt * 2.5f);

        for (int i = _lanes.Count - 1; i >= 0; i--)
        {
            var marks = _lanes[i].marks;
            int gone = 0;
            while (gone < marks.Count && marks[gone].freed >= 0f && _now - marks[gone].freed > Settle) gone++;
            marks.RemoveRange(0, gone);
            if (marks.Count == 0 && !(_following && i == _lanes.Count - 1)) Drop(i);
        }
    }

    void Build(Vector3 eye)
    {
        _vertices.Clear();
        _shapes.Clear();
        _states.Clear();
        _triangles.Clear();

        foreach (var lane in _lanes) Swept(lane);
        foreach (var lane in _lanes)
            for (int layer = 1; layer >= 0; layer--)
                for (int way = -1; way <= 1; way += 2)
                    Dragged(lane, way, layer, eye);

        _mesh.Clear();
        _mesh.SetVertices(_vertices);
        _mesh.SetUVs(0, _shapes);
        _mesh.SetUVs(1, _states);
        _mesh.SetTriangles(_triangles, 0, false);
        _mesh.bounds = new Bounds(eye, Vector3.one * 600f); // 늘 그림
    }

    // 길의 앞뒤 끝은 서서히 사라짐
    static float Ends(Lane lane, int i) => Mathf.SmoothStep(0f, 1f, i / 4f) * Mathf.SmoothStep(0f, 1f, (lane.marks.Count - 1 - i) / 3f);

    float Settled(in Mark mark) => mark.freed < 0f ? 0f : Mathf.Clamp01((_now - mark.freed) / Settle);

    // 바닥에 깔린 쓸린 자국
    void Swept(Lane lane)
    {
        int first = _vertices.Count;
        for (int i = 0; i < lane.marks.Count; i++)
        {
            var mark = lane.marks[i];
            float k = Settled(mark), wide = 9f * (0.7f + 0.3f * Mathf.Clamp01((_now - mark.born) / 0.6f));
            for (int j = 0; j < SweptColumns; j++)
            {
                float across = j * 2f / (SweptColumns - 1) - 1f;
                Point(Beside(mark, across * wide) + Vector3.up * 0.06f, mark.along * 2.6f, across, ShockwaveFx.Kind.Swept, lane.seed + 5, Ends(lane, i) * 0.7f * (1f - k * k), k, 0f);
            }
        }
        Stitch(first, lane.marks.Count, SweptColumns);
    }

    // 몸 양옆 바닥에 붙어 이어지는 낮은 먼지. 몸의 마디가 지날 때마다 부풀었다 꺼짐
    void Dragged(Lane lane, int way, int layer, Vector3 eye)
    {
        int first = _vertices.Count;
        for (int i = 0; i < lane.marks.Count; i++)
        {
            var mark = lane.marks[i];
            float k = Settled(mark), ends = Ends(lane, i);
            float pulse = 0.75f + 0.25f * Mathf.Sin((_boss ? _boss.headAt - mark.head : 0f) * 0.95f + layer);
            float offset = 4.4f + 0.7f * Mathf.Sin(mark.along * 0.5f + _churn * 1.8f + layer * 2f) - layer * 0.9f + k * 2.5f;
            float height = (layer == 0 ? 2.5f : 3.4f) * Mathf.Lerp(0.3f, 1f, ends) * Mathf.SmoothStep(0.15f, 1f, (_now - mark.born) / 0.35f) * pulse * (1f - 0.3f * k);
            Vector3 at = Beside(mark, way * offset), lean = mark.side * (way * height * 0.55f), middle = at + Vector3.up;
            float alpha = ends * 0.82f * (1f - k * k) * (layer == 0 ? 1f : 0.8f) * _busy * Mathf.InverseLerp(2f, 5.5f, Vector3.Distance(eye, middle)) * ShockwaveFx.Unhide(middle, eye);
            for (int j = 0; j < Rows.Length; j++)
                Point(at + (Vector3.up * height + lean / 1.3f) * Rows[j], mark.along * 1.4f + layer * 7f, Rows[j], ShockwaveFx.Kind.Parted, lane.seed + layer * 11 + way + 1, alpha * RowAlpha[j], k, _churn);
        }
        Stitch(first, lane.marks.Count, Rows.Length);
    }

    void Point(Vector3 at, float x, float y, ShockwaveFx.Kind kind, int seed, float alpha, float k, float age)
    {
        _vertices.Add(at);
        _shapes.Add(new Vector4(x, y, (int)kind, seed));
        _states.Add(new Vector4(0f, alpha, k, age));
    }

    void Stitch(int first, int rows, int columns)
    {
        for (int i = 0; i < rows - 1; i++)
            for (int j = 0; j < columns - 1; j++)
            {
                int a = first + i * columns + j, b = a + columns;
                _triangles.Add(a); _triangles.Add(b); _triangles.Add(a + 1);
                _triangles.Add(a + 1); _triangles.Add(b); _triangles.Add(b + 1);
            }
    }
}
