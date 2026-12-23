using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 지렁이 구멍 하나의 모양. 바닥에 실제로 뚫린 것처럼 보이게 네 겹으로 그립니다.
///  - 흙: 둘레에 밀려 올라온 흙더미와, 안으로 내려가며 어두워지는 흙벽 (한 메시)
///  - 입구: 색 없이 깊이만 적어, 뒤에 그리는 바닥이 구멍 자리에서는 안 그려지게 함 (HoleMask)
///  - 깨진 바닥: 바깥쪽을 축으로 들린 바닥판과 부스러기. 윗면은 진짜 바닥 재질이라 무늬가 이어짐
///  - 둘레 바닥: 뻗어 나간 금과 흩어진 흙 (HoleGround)
/// 바닥은 가운데가 0.7 m 꺼진 접시 모양이라 높이를 재서 맞춥니다. 보이기만 하고 충돌은 없음.
/// 모양이 바뀌는 동안(솟을 때 · 무너질 때)만 메시를 다시 만듭니다. 길이는 몸 크기 배율 3일 때의 m, 수치는 모두 임시 값입니다.
/// </summary>
public class WormCrater
{
    const float OpenTime = 0.16f, SettleTime = 0.7f;                     // 뚫리는 시간, 바닥판이 들썩이다 멎을 때까지 (초)
    const float SlumpTime = 0.7f, ScarTime = 3.2f, SinkTime = 1.4f;      // 흙이 무너져 메워짐 → 메워진 자국이 남음 → 바닥으로 돌아감 (초)
    const float CoverTime = 0.5f;                                        // 메워진 자리에 흩어진 흙이 덮이는 시간 (초)
    // 몸길이가 85 m라 몸이 다 지나가는 데 4~5초가 걸림. 그동안 C가 올라설 빈자리가 남지 않게, 솟은 뒤 흙이 밀려 들어와 몸 둘레까지 좁아짐
    const float HugFrom = 0.4f, HugTime = 0.8f, HugTo = 0.73f;           // 좁아지기 시작하는 때, 걸리는 시간 (초), 다 좁아진 입구 (처음의 배수. 몸의 반지름은 구멍의 0.6배)
    const float CalmTime = 0.6f;                                         // 솟으려다 만 자리의 금과 들썩임이 잦아드는 시간 (초)

    // 흙의 단면: 중심에서의 거리(구멍 반지름의 배수)와 높이(m)
    static readonly float[] Out = { 0.42f, 0.63f, 0.69f, 0.74f, 0.79f, 0.85f, 0.90f, 0.96f, 1.03f, 1.12f, 1.22f, 1.34f };
    // 입구 바로 안쪽은 완만한 턱: 몸과 입구 사이에 선 C가 낭떠러지 위에 떠 보이지 않게
    static readonly float[] Up = { -7f, -6.2f, -3.2f, -1.3f, -0.62f, -0.2f, 0.36f, 0.62f, 0.54f, 0.32f, 0.12f, -0.14f };
    static readonly float[] Around = { 0f, 0.31f, 0.62f, 0.95f, 1.35f, 1.9f };  // 바닥 높이를 재는 거리, 둘레 흙의 고리
    const float Mouth = 0.89f;                                           // 입구의 반지름: 흙이 바닥 위로 올라온 자리
    static readonly float[] Lid = { 0.31f, 0.62f, Mouth };                // 입구를 덮는 판의 고리 (바닥의 기울기를 따라감)
    const float LidLift = 0.07f;                                         // 그 판을 바닥보다 띄우는 높이 (m). 잰 자리 사이의 바닥이 0.06 m까지 솟아 있어 그보다 높게
    const float FallTime = 0.9f;                                         // 옆에 새로 뚫린 구멍으로 떨어지는 바닥판 · 부스러기가 안 보이게 될 때까지 (초)
    const int Turns = 72, GroundTurns = 16;
    const int Plates = 15, Rubble = 24, Pieces = Plates + Rubble, Corners = 5, PieceVertices = Corners * 12;

    struct Piece
    {
        public float turn, distance, size, tilt, roll, yaw, lift; // turn: 바퀴(0~1), distance: 배수
        public float fall; // 옆 구멍으로 떨어지기 시작한 뒤 지난 시간 (음수 = 제자리). 떨어진 조각은 돌아오지 않음
        public bool hidden;
    }

    /// <summary>금이 간 정도 (0~1). 솟기 전 땅이 흔들릴 때</summary>
    public float Strain { get; private set; }
    public bool Used { get; private set; }
    public Vector3 Center { get; private set; }
    public float Radius { get; private set; }

    readonly GameObject _root;
    readonly Mesh _earth, _lid, _broken, _ground;
    readonly MeshRenderer _earthRenderer, _lidRenderer, _groundRenderer;
    readonly MaterialPropertyBlock _look = new MaterialPropertyBlock();
    readonly System.Random _random;
    readonly float[] _wobble = new float[Turns];
    readonly float[] _hug = new float[Turns];   // 방향마다 입구가 좁아진 정도 (1 = 처음 그대로)
    readonly float[] _lumps = new float[Turns * Out.Length], _grains = new float[Turns * Out.Length]; // 흙의 굵은 굴곡, 잔 굴곡
    readonly float[,] _floor = new float[Around.Length, GroundTurns];
    readonly Piece[] _pieces = new Piece[Pieces];
    readonly Vector3[] _shape = new Vector3[Pieces * PieceVertices], _shapeNormals = new Vector3[Pieces * PieceVertices];
    readonly Vector3[] _brokenAt = new Vector3[Pieces * PieceVertices], _brokenNormals = new Vector3[Pieces * PieceVertices];
    readonly Vector3[] _earthAt = new Vector3[Turns * Out.Length + 1], _lidAt = new Vector3[Turns * Lid.Length + 1];
    float _scale, _seed, _age, _from, _shut;    // _age: 뚫린 뒤, _shut: 닫기 시작한 뒤 지난 시간 (음수 = 아직)
    float _calm;                                // 솟으려다 만 자리가 잦아든 정도 (0 = 아직 흔들림, 1 = 다 잦아듦)
    float _cutBy;                               // 마지막으로 모양을 만들 때 옆 구멍들이 뚫려 있던 정도
    bool _eyeSet, _falling;

    static readonly int CrackId = Shader.PropertyToID("_Crack"), SoilId = Shader.PropertyToID("_Soil"), MouthId = Shader.PropertyToID("_Mouth"), FadeId = Shader.PropertyToID("_Fade");

    /// <summary>뚫려 있는 정도 (0~1). 겹친 옆 구멍의 흙을 이만큼 깎아 내고, 메워지는 만큼 옆 구멍의 벽이 되살아남</summary>
    float Depth => !Used || _age < 0f ? 0f : (1f - Square(1f - Mathf.Clamp01(_age / OpenTime))) * (1f - Mathf.SmoothStep(0f, 1f, _shut / SlumpTime));
    /// <summary>한 번이라도 뚫렸는지 (메워지는 중이거나 자국만 남은 것도)</summary>
    public bool Opened => Used && _age >= 0f;
    /// <summary>뚫린 채로 있는지 (아직 메워지기 시작하지 않음)</summary>
    public bool Standing => Opened && _shut < 0f;
    /// <summary>위에 놓인 것이 빠질 만큼 뚫려 있는지</summary>
    bool Hollow => Used && _age >= 0f && _shut < SlumpTime * 0.6f;
    /// <summary>흙이 무너져 내리는 중인지 (몸 둘레로 좁아지거나 메워지는 동안)</summary>
    public bool Slumping => Used && (_shut >= SlumpTime * 0.15f && _shut < SlumpTime || _shut < 0f && _age > HugFrom && _age < HugFrom + HugTime);
    /// <summary>입구가 처음보다 좁아진 정도 (1 = 처음 그대로)</summary>
    public float Narrow => Mathf.Lerp(1f, HugTo, Mathf.SmoothStep(0f, 1f, (_age - HugFrom) / HugTime));

    public WormCrater(Transform parent, int number, Material earth, Material lid, Material[] broken, Material ground)
    {
        _random = new System.Random(17 + number * 31); // 게임의 난수를 건드리지 않음
        _root = new GameObject("Hole" + number);
        _root.transform.SetParent(parent, false);
        _earth = NewLayer("Earth", true, out _earthRenderer, earth);
        _lid = NewLayer("Mouth", false, out _lidRenderer, lid);
        _broken = NewLayer("Broken", true, out _, broken);
        _ground = NewLayer("Ground", false, out _groundRenderer, ground);

        _earth.vertices = _earthAt;
        _earth.triangles = Disc(Out.Length);
        _lid.vertices = _lidAt;
        _lid.triangles = Disc(Lid.Length);
        _broken.vertices = _brokenAt;
        _broken.subMeshCount = 2;
        PieceTriangles(out var top, out var side);
        _broken.SetTriangles(top, 0, false);
        _broken.SetTriangles(side, 1, false);
        _root.SetActive(false);
    }

    Mesh NewLayer(string name, bool shadow, out MeshRenderer renderer, params Material[] materials)
    {
        var go = new GameObject(name);
        go.transform.SetParent(_root.transform, false);
        var mesh = new Mesh { name = "WormHole" + name };
        mesh.MarkDynamic();
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterials = materials;
        renderer.shadowCastingMode = shadow ? ShadowCastingMode.On : ShadowCastingMode.Off;
        return mesh;
    }

    public void Dispose()
    {
        foreach (var mesh in new[] { _earth, _lid, _broken, _ground }) Object.Destroy(mesh);
    }

    // ───────────────────────── 상태 ─────────────────────────

    /// <summary>center에 새 구멍 자리를 잡음 (아직 멀쩡한 바닥)</summary>
    public void Place(Vector3 center, float radius, float scale)
    {
        Used = true;
        Center = center;
        Radius = radius;
        _scale = scale;
        Strain = 0f;
        _age = _shut = -1f;
        _from = _calm = 0f;
        _root.transform.position = center;
        _root.SetActive(false);
        _seed = Rand(0f, 500f);
        for (int i = 0; i < Turns; i++)
        {
            Vector2 d = Direction((float)i / Turns);
            _wobble[i] = 1f + 0.22f * (Perlin(d * 1.1f + Vector2.one * _seed) - 0.5f) + 0.13f * (Perlin(d * 3.4f + Vector2.one * (_seed + 40f)) - 0.5f);
        }
        for (int j = 0, n = 0; j < Out.Length; j++)
            for (int i = 0; i < Turns; i++, n++)
            {
                Vector2 d = Direction((float)i / Turns) * Out[j];
                _lumps[n] = Perlin(d * 3.1f + Vector2.one * (_seed + 80f));
                _grains[n] = Perlin(d * 9f + Vector2.one * (_seed + 120f));
            }
        for (int j = 0; j < Around.Length; j++)
            for (int i = 0; i < GroundTurns; i++)
            {
                if (j == 0 && i > 0) { _floor[0, i] = _floor[0, 0]; continue; }
                Vector2 d = Direction((float)i / GroundTurns) * (Around[j] * radius);
                float y = ShockwaveFx.FloorAt(center + new Vector3(d.x, 0f, d.y), center.y) - center.y;
                _floor[j, i] = Mathf.Abs(y) < 1.5f ? y : 0f; // 기둥 · 벽에 걸린 자리는 버림
            }
        MakePieces();
        MakeGround();
    }

    /// <summary>땅이 흔들리며 금이 뻗고 바닥판이 들썩임</summary>
    public void Tremble(float strength, List<WormCrater> all)
    {
        if (_age >= 0f) return;
        Strain = Mathf.Max(Strain, strength); // 이미 뻗은 금이 도로 줄지 않게
        _calm = 0f;
        _root.SetActive(Strain > 0f);
        Rebuild(all);
    }

    public void Open(bool atOnce)
    {
        _from = 0.12f * Strain;
        _age = atOnce ? HugFrom + HugTime * 0.999f : 0f; // 바로 여는 것도 다음 Tick에서 모양을 한 번 만듦
        _shut = -1f;
        Strain = 1f;
        _root.SetActive(true);
    }

    /// <summary>흙이 무너져 내리며 메워지고, 자국이 남았다가 사라짐. 아직 뚫리기 전이면 금과 들썩임이 잦아듦</summary>
    public void Close()
    {
        if (!Used) return;
        if (_age >= 0f) { if (_shut < 0f) _shut = 0f; }
        else if (Strain <= 0f) Free();
        else if (_calm <= 0f) _calm = 1e-4f;
    }

    public void Free()
    {
        Used = false;
        _age = _shut = -1f;
        Strain = _calm = 0f;
        _root.SetActive(false);
    }

    /// <summary>시간을 보냄. 모양이 바뀌었으면 메시를 다시 만듦</summary>
    public void Tick(float dt, List<WormCrater> all)
    {
        if (!Used) return;
        if (_age < 0f)
        {
            if (_calm <= 0f || dt <= 0f) return;
            if ((_calm += dt / CalmTime) >= 1f) Free();
            else Rebuild(all);
            return;
        }
        bool moving = _age < HugFrom + HugTime || _shut >= 0f && (_shut < SlumpTime + CoverTime || _shut > ScarTime);
        _age += dt;
        if (_shut >= 0f && (_shut += dt) > ScarTime + SinkTime) { Free(); return; }
        if (_falling)
            for (int i = 0; i < Pieces; i++) if (_pieces[i].fall >= 0f) _pieces[i].fall += dt;
        // 겹친 옆 구멍이 뚫리거나 메워지면 이쪽 벽도 따라 바뀜. 천천히 메워지는 동안은 조금씩 모아서 다시 만듦
        float cut = CutBy(all, out bool changing);
        moving |= _falling || cut != _cutBy && (!changing || Mathf.Abs(cut - _cutBy) > 0.03f);
        if (moving && dt > 0f) Rebuild(all);
    }

    float CutBy(List<WormCrater> all, out bool changing)
    {
        float sum = 0f;
        changing = false;
        for (int i = 0; i < all.Count; i++)
        {
            if (all[i] == this || !Near(all[i])) continue;
            float depth = all[i].Depth;
            changing |= depth > 0f && depth < 1f;
            sum += depth * (i + 1); // 하나가 닫히는 만큼 다른 하나가 열려도 달라진 것을 앎
        }
        return sum;
    }

    bool Near(WormCrater other) => other.Used && (other.Center - Center).sqrMagnitude < Square((other.Radius + Radius) * 1.4f);

    /// <summary>카메라 코앞의 바닥판 · 부스러기를 감춤 (저격 뒤 어깨 너머로 볼 때). reach가 0이면 모두 되돌림</summary>
    public void ClearView(Vector3 eye, float reach, List<WormCrater> all)
    {
        if (!Used || _age < 0f || reach <= 0f && !_eyeSet) return;
        bool changed = false;
        _eyeSet = false;
        for (int i = 0; i < Pieces; i++)
        {
            float far = reach + _pieces[i].size * 0.5f;
            bool hide = reach > 0f && (Middle(i) - eye).sqrMagnitude < far * far;
            changed |= hide != _pieces[i].hidden;
            _pieces[i].hidden = hide;
            _eyeSet |= hide;
        }
        if (changed) Rebuild(all);
    }

    /// <summary>at이 뚫린 입구 위인지 (떨어진 돌이 구멍 위에 떠 있지 않고 빠지게)</summary>
    public bool Over(Vector3 at)
    {
        if (!Hollow) return false;
        Vector2 d = new Vector2(at.x - Center.x, at.z - Center.z);
        float reach = Radius * 0.84f * Narrow * Wobble(Mathf.Atan2(d.x, d.y) / (Mathf.PI * 2f));
        return d.sqrMagnitude < reach * reach && Mathf.Abs(at.y - Center.y) < 30f;
    }

    Vector3 Middle(int piece)
    {
        Vector3 sum = Vector3.zero;
        for (int i = 0; i < Corners; i++) sum += _brokenAt[piece * PieceVertices + i * 3 + 1];
        return Center + sum / Corners;
    }

    // ───────────────────────── 모양 ─────────────────────────

    void Rebuild(List<WormCrater> all)
    {
        float open = _age < 0f ? 0f : Mathf.Lerp(_from, 1f, 1f - Square(1f - Mathf.Clamp01(_age / OpenTime)));
        float kick = _age < 0f || _age >= SettleTime ? 0f : Mathf.Sin(_age * 17f) * Mathf.Exp(-_age * 7f) * (1f - _age / SettleTime);
        float slump = Mathf.Max(0f, _shut) / SlumpTime, sink = Mathf.SmoothStep(0f, 1f, (_shut - ScarTime) / SinkTime);

        _cutBy = CutBy(all, out _);
        float hugging = _age < 0f ? 0f : Mathf.Clamp01((_age - HugFrom) / HugTime);
        for (int i = 0; i < Turns; i++) _hug[i] = Mathf.Lerp(1f, HugTo, Mathf.SmoothStep(0f, 1f, hugging * 1.5f - 0.5f * _lumps[i + Turns * 4])); // 방향마다 다르게 밀려 들어옴

        // 흙 (뚫리기 전에는 없음)
        _earthRenderer.enabled = _age >= 0f;
        float unit = _scale / 3f, spread = Mathf.Lerp(0.5f, 1f, open);
        int n = 0;
        for (int j = 0; j < Out.Length; j++)
            for (int i = 0; i < Turns; i++)
            {
                float turn = (float)i / Turns, up = Up[j];
                Vector2 d = Direction(turn);
                float lump = _lumps[n], grain = _grains[n], out0 = RingAt(j, _hug[i]) * _wobble[i] * spread;
                if (up < -0.5f) out0 += (grain - 0.5f) * 0.11f + (lump - 0.5f) * 0.08f;                     // 벽은 울퉁불퉁
                else if (j >= Out.Length - 3) out0 += (grain - 0.5f) * 0.2f + (lump - 0.5f) * 0.14f;         // 흙더미의 끝은 들쭉날쭉
                float height = up > 0f ? up * (0.35f + 0.8f * lump + 0.5f * grain) * (1f + 0.3f * kick) : up * (0.9f + 0.2f * lump);
                float fallen = Mathf.SmoothStep(0f, 1f, slump * 1.45f - 0.45f * lump);                       // 자리마다 다르게 무너짐
                float filled = up < -0.1f && j > Out.Length - 2 ? up : 0.035f + 0.03f * grain;              // 맨 바깥은 늘 바닥 밑
                height = Mathf.Lerp(height * open, filled, fallen) * unit - sink * (0.05f + 0.12f * lump) * unit;
                Vector2 at = d * (out0 * Radius);
                _earthAt[n++] = new Vector3(at.x, Cut(at, FloorAt(turn, out0) + height, all), at.y);
            }
        Vector3 bottom = Vector3.zero;
        for (int i = 0; i < Turns; i++) bottom += _earthAt[i];
        _earthAt[n] = bottom / Turns;
        Upload(_earth, _earthAt);
        _earth.RecalculateNormals();

        // 입구
        bool hollow = _age >= 0f && slump < 1.05f;
        if (_lidRenderer.enabled != hollow) _lidRenderer.enabled = hollow;
        if (hollow)
        {
            // 바닥에 바짝 붙어야 구멍 둘레나 위에 선 C의 발이 가려지지 않음
            for (int j = 0, k = 0; j < Lid.Length; j++)
                for (int i = 0; i < Turns; i++, k++)
                {
                    float r = Lid[j] * _hug[i] * _wobble[i] * spread;
                    Vector2 at = Direction((float)i / Turns) * (r * Radius);
                    _lidAt[k] = new Vector3(at.x, FloorAt((float)i / Turns, r) + LidLift, at.y);
                }
            _lidAt[_lidAt.Length - 1] = Vector3.up * (_floor[0, 0] + LidLift);
            Upload(_lid, _lidAt);
        }

        _falling = false;
        for (int i = 0; i < Pieces; i++) PlacePiece(i, open, kick, Mathf.SmoothStep(0f, 1f, slump), sink, unit, all);
        Upload(_broken, _brokenAt);
        _broken.SetNormals(_brokenNormals);

        _look.SetFloat(CrackId, _age < 0f ? Strain * 1.35f : 2.3f);
        _look.SetFloat(SoilId, _age < 0f ? 0f : Mathf.Clamp01(_age / 0.25f));
        _look.SetFloat(MouthId, _age < 0f ? 0f : 0.95f * Narrow * (1f - Mathf.Clamp01((_shut - SlumpTime * 1.05f) / (CoverTime * 0.8f)))); // 다 메워지면 흙이 가운데까지 덮음
        _look.SetFloat(FadeId, _age < 0f ? _calm : sink);
        _groundRenderer.SetPropertyBlock(_look);
    }

    static void Upload(Mesh mesh, Vector3[] at)
    {
        mesh.SetVertices(at);
        mesh.RecalculateBounds();
    }

    // 다른 구멍이 이 자리를 뚫고 있으면 그 흙벽까지 깎임 (겹친 흙이 옆 구멍을 덮지 않게)
    float Cut(Vector2 at, float y, List<WormCrater> all)
    {
        foreach (var other in all)
        {
            if (other == this) continue;
            float depth = other.Depth;
            if (depth <= 0f || !Near(other)) continue;
            Vector2 d = at + new Vector2(Center.x - other.Center.x, Center.z - other.Center.z);
            float turn = Mathf.Repeat(Mathf.Atan2(d.x, d.y) / (Mathf.PI * 2f), 1f);
            int i = (int)(turn * Turns) % Turns;
            float r = d.magnitude / (other.Radius * other._wobble[i]);
            if (r > 0.88f * other._hug[i]) continue;
            y = Mathf.Min(y, Mathf.Lerp(y, other.Center.y - Center.y + Profile(r, other._hug[i]) * other._scale / 3f, depth));
        }
        return y;
    }

    // 입구가 hug배로 좁아졌을 때 흙 고리의 거리. 벽과 입구는 같이 밀려 들어오고, 흙더미의 바깥은 제자리라 둘레가 완만하게 넓어짐
    static float RingAt(int j, float hug) => Out[j] * Mathf.Lerp(hug, 1f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.90f, 1.22f, Out[j])));

    static float Profile(float r, float hug)
    {
        float near = RingAt(0, hug);
        if (r <= near) return Up[0];
        for (int i = 1; i < Out.Length; i++)
        {
            float far = RingAt(i, hug);
            if (r < far) return Mathf.Lerp(Up[i - 1], Up[i], Mathf.InverseLerp(near, far, r));
            near = far;
        }
        return 0f;
    }

    // 잰 바닥 높이 (중심 기준). r은 반지름의 배수
    float FloorAt(float turn, float r)
    {
        int j = 1;
        while (j < Around.Length - 1 && r > Around[j]) j++;
        float k = Mathf.Clamp01(Mathf.InverseLerp(Around[j - 1], Around[j], r)), x = Mathf.Repeat(turn, 1f) * GroundTurns;
        int a = (int)x % GroundTurns, b = (a + 1) % GroundTurns;
        x -= (int)x;
        return Mathf.Lerp(Mathf.Lerp(_floor[j - 1, a], _floor[j - 1, b], x), Mathf.Lerp(_floor[j, a], _floor[j, b], x), k);
    }

    // ───────────────────────── 깨진 바닥 ─────────────────────────

    void PlacePiece(int i, float open, float kick, float slump, float sink, float unit, List<WormCrater> all)
    {
        ref var p = ref _pieces[i];
        bool plate = i < Plates;
        Vector2 d = Direction(p.turn);
        float spread = plate ? 1f : Mathf.Lerp(0.8f, 1f, open), y = FloorAt(p.turn, p.distance);
        Vector2 at = d * (p.distance * spread * Radius);
        // 접시처럼 기운 바닥을 따라 누움 (수평으로 두면 안쪽이 떠서 경고 원을 가림)
        float slope = Mathf.Atan2(FloorAt(p.turn, p.distance - p.size / Radius) - y, p.size) * Mathf.Rad2Deg;
        Quaternion turn = Quaternion.LookRotation(new Vector3(d.x, 0f, d.y)) * Quaternion.Euler(slope, 0f, 0f);
        if (plate)
        {
            float shiver = _age < 0f ? Strain * (1f - _calm) * (0.45f + 0.45f * Mathf.Sin(Time.time * 31f + i * 2.3f)) : 0f; // 솟기 전에는 조금만 들썩 (경고 원을 가리지 않게)
            float raised = open * (1f - 0.86f * slump);
            y += (-0.03f + 0.05f * open + p.lift * raised + 0.35f * Mathf.Max(0f, kick) * open - sink * (p.size * 0.12f + 0.25f)) * unit;
            turn *= Quaternion.Euler(p.tilt * raised * (1f + 0.9f * kick) + shiver, p.yaw * raised, p.roll * raised * (1f + kick));
        }
        else
        {
            float on = Mathf.Max(0f, Profile(p.distance, _hug[(int)(Mathf.Repeat(p.turn, 1f) * Turns) % Turns])) * open * (1f - slump);
            y += on * unit + p.size * (0.22f - 0.95f * (1f - open) - 0.2f * slump - 1.1f * sink);
            turn *= Quaternion.Euler(p.tilt, p.yaw, p.roll);
        }
        // 놓인 자리가 옆 구멍에 뚫리면 갑자기 없어지지 않고 그 안으로 기울며 떨어짐
        if (p.fall < 0f && Cut(at, 0f, all) < -0.3f) p.fall = _age < 0f ? FallTime : 0f; // 솟기 전이면 처음부터 없음
        if (p.fall >= 0f && p.fall < FallTime)
        {
            _falling = true;
            y -= 17f * p.fall * p.fall;
            turn *= Quaternion.Euler(p.fall * Mathf.Lerp(-30f, 45f, p.turn), 0f, p.fall * p.roll * 4f);
        }
        bool gone = p.hidden || !plate && _age < 0f || p.fall >= FallTime;
        for (int k = i * PieceVertices, end = k + PieceVertices; k < end; k++)
        {
            _brokenAt[k] = gone ? new Vector3(at.x, y - 1f, at.y) : turn * _shape[k] + new Vector3(at.x, y, at.y);
            _brokenNormals[k] = turn * _shapeNormals[k];
        }
    }

    void MakePieces()
    {
        float unit = _scale / 3f;
        var top = new Vector2[Corners];
        // 바닥판: 둘레를 불규칙하게 나눈 조각. 바깥 변이 축이라 안쪽이 들림
        float turn = Rand(0f, 1f), sum = 0f;
        var shares = new float[Plates];
        for (int i = 0; i < Plates; i++) sum += shares[i] = Rand(0.45f, 1.7f);
        for (int i = 0; i < Plates; i++)
        {
            float share = shares[i] / sum, hinge = Rand(1.08f, 1.38f), inner = Mathf.Min(hinge - 0.14f, Rand(0.88f, 1.06f));
            ref var p = ref _pieces[i];
            p = new Piece { turn = turn + share * 0.5f, distance = hinge, tilt = Rand(5f, 19f), roll = Rand(-13f, 13f), yaw = Rand(-14f, 14f), lift = Rand(-0.08f, 0.16f), fall = -1f };
            if (i % 5 == 2) p.tilt = Rand(22f, 38f);           // 몇 장은 크게 들리고
            if (i % 5 == 4)                                     // 몇 장은 떨어져 나와 바깥에 누움
            {
                p.distance = Rand(1.42f, 1.62f);
                p.tilt = Rand(-5f, 5f);
                p.yaw = Rand(0f, 360f);
                p.lift = 0.12f;
                inner = hinge - Rand(0.13f, 0.2f);
            }
            float outer = Mathf.PI * hinge * Radius * share * 0.93f, near = Mathf.PI * inner * Radius * share * 0.93f, length = p.size = (hinge - inner) * Radius;
            top[0] = new Vector2(-outer * Rand(0.5f, 1f), Rand(-0.25f, 0.1f) * length);
            top[1] = new Vector2(outer * Rand(0.5f, 1f), Rand(-0.25f, 0.1f) * length);
            top[2] = new Vector2(near * Rand(0.6f, 1.1f), -length * Rand(0.55f, 1f));
            top[3] = new Vector2(near * Rand(-0.6f, 0.6f), -length * Rand(0.95f, 1.3f));
            top[4] = new Vector2(-near * Rand(0.6f, 1.1f), -length * Rand(0.55f, 1f));
            MakePiece(i, top, Rand(0.3f, 0.5f) * unit, 0f);
            turn += share;
        }
        // 부스러기: 흙더미 위와 바깥에 드문드문, 작은 것이 많음
        for (int i = Plates; i < Pieces; i++)
        {
            float small = Square(Rand(0f, 1f)), size = Mathf.Lerp(0.22f, 0.95f, small) * unit;
            _pieces[i] = new Piece { turn = Rand(0f, 1f), distance = Mathf.Lerp(0.93f, 1.75f, Square(Rand(0f, 1f)) * (1f - small * 0.5f)), size = size, tilt = Rand(-28f, 28f), roll = Rand(-28f, 28f), yaw = Rand(0f, 360f), fall = -1f };
            for (int k = 0; k < Corners; k++) top[k] = Direction((k + Rand(-0.28f, 0.28f)) / Corners) * (size * Rand(0.4f, 0.62f));
            MakePiece(i, top, size * Rand(0.4f, 0.75f), 0.5f);
        }
        var uv = new Vector2[_shape.Length];
        for (int i = 0; i < uv.Length; i++) uv[i] = new Vector2(_shape[i].x + _shape[i].y * 0.5f, _shape[i].z + _shape[i].y * 0.8f) / 11f + Vector2.one * (i / PieceVertices * 0.137f);
        _broken.uv = uv;
    }

    // top: 위에서 본 다섯 모서리 (시계 방향이든 아니든 면은 바깥을 보게 맞춤). middle: 두께의 어디가 y = 0인지 (0 = 윗면)
    void MakePiece(int piece, Vector2[] top, float thick, float middle)
    {
        int n = piece * PieceVertices;
        Vector3 High(int i) => new Vector3(top[i].x, thick * middle, top[i].y);
        var low = new Vector3[Corners];
        Vector3 center = Vector3.zero;
        for (int i = 0; i < Corners; i++) center += High(i) / Corners;
        for (int i = 0; i < Corners; i++)
            low[i] = Vector3.Lerp(center, High(i), Rand(0.72f, 0.98f)) + Vector3.down * (thick * Rand(0.75f, 1.15f));
        Vector3 heart = center + Vector3.down * (thick * 0.5f), base0 = center + Vector3.down * (thick * 1.1f);
        void Face(Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 normal = Vector3.Cross(b - a, c - a);
            if (Vector3.Dot(normal, a + b + c - heart * 3f) < 0f) { (b, c) = (c, b); normal = -normal; }
            normal.Normalize();
            foreach (var at in new[] { a, b, c }) { _shape[n] = at; _shapeNormals[n++] = normal; }
        }
        for (int i = 0; i < Corners; i++) Face(center, High(i), High((i + 1) % Corners));
        for (int i = 0; i < Corners; i++)
        {
            int j = (i + 1) % Corners;
            Face(High(i), low[i], low[j]);
            Face(High(i), low[j], High(j));
            Face(base0, low[i], low[j]);
        }
    }

    // 조각마다 윗면 15개 · 옆면과 아랫면 45개의 꼭짓점이 이어짐
    static void PieceTriangles(out int[] top, out int[] side)
    {
        const int upper = Corners * 3;
        top = new int[Pieces * upper];
        side = new int[Pieces * (PieceVertices - upper)];
        int a = 0, b = 0;
        for (int p = 0; p < Pieces; p++)
            for (int i = 0; i < PieceVertices; i++)
                if (i < upper) top[a++] = p * PieceVertices + i;
                else side[b++] = p * PieceVertices + i;
    }

    // ───────────────────────── 둘레 바닥 ─────────────────────────

    void MakeGround()
    {
        var at = new List<Vector3>();
        var uv = new List<Vector3>();
        var triangles = new List<int>();
        void Add(float turn, float r, float side, float kind, Vector2 shift)
        {
            Vector2 p = Direction(turn) * (r * Wobble(turn) * Radius) + shift;
            at.Add(new Vector3(p.x, FloorAt(turn, r) + (kind < 0.5f && r < 1.4f ? 0.08f : 0.03f), p.y)); // 흙은 메워진 자리 위를 덮음
            uv.Add(new Vector3(r, side, kind));
        }
        // 흩어진 흙 (메워진 뒤에는 가운데까지)
        float[] rings = { 0f, 0.35f, 0.65f, 0.9f, 1.1f, 1.3f, 1.5f, 1.7f };
        for (int j = 0; j < rings.Length; j++)
            for (int i = 0; i <= Turns; i++) Add((float)i / Turns, rings[j], (float)i / Turns, 0f, Vector2.zero);
        for (int j = 0; j < rings.Length - 1; j++)
            for (int i = 0; i < Turns; i++) Quad(triangles, j * (Turns + 1) + i, (j + 1) * (Turns + 1) + i);
        // 금: 안쪽에서 시작해 꺾이며 뻗고, 한 번 갈라짐
        int cracks = _random.Next(10, 14);
        float first = Rand(0f, 1f);
        for (int c = 0; c < cracks; c++)
        {
            float turn = first + (c + Rand(-0.3f, 0.3f)) / cracks;
            Crack(turn, Rand(0.05f, 0.5f), Rand(1.2f, 1.9f), Rand(0.07f, 0.15f), Rand(-0.05f, 0.05f));
            if (c % 3 != 1) Crack(turn + Rand(-0.02f, 0.02f), Rand(0.35f, 1.2f), Rand(1.3f, 1.7f), 0.07f, Rand(0f, 1f) < 0.5f ? Rand(-0.14f, -0.06f) : Rand(0.06f, 0.14f));
        }
        // 돌이 갈라지듯 길고 짧은 토막이 이리저리 꺾임 (bend: 끝까지 가며 도는 바퀴)
        void Crack(float turn, float from, float to, float wide, float bend)
        {
            int steps = Mathf.CeilToInt((to - from) / 0.17f), start = at.Count;
            float stray = 0f;
            for (int i = 0; i <= steps; i++)
            {
                float k = Mathf.Clamp01((i + (i == 0 || i == steps ? 0f : Rand(-0.4f, 0.4f))) / steps), r = Mathf.Lerp(from, to, k);
                stray = stray * 0.6f + Rand(-0.016f, 0.016f) / Mathf.Max(0.4f, r);
                float t = turn + bend * k + stray;
                Vector2 d = Direction(t), side = new Vector2(-d.y, d.x) * (wide * _scale * Mathf.Lerp(1f, 0.25f, k) * (i == 0 ? 0.2f : Rand(0.5f, 1.4f))); // 금은 띠의 가운데 3분의 1, 양 끝은 가늘게
                Add(t, r, -1f, 1f, side);
                Add(t, r, 1f, 1f, -side);
                if (i > 0) Quad(triangles, start + i * 2 - 2, start + i * 2);
            }
        }
        _ground.Clear();
        _ground.SetVertices(at);
        _ground.SetUVs(0, uv);
        _ground.SetTriangles(triangles, 0);
    }

    // a, a+1과 b, b+1을 잇는 위를 보는 사각형 (어느 쪽이든 보이게 양면)
    static void Quad(List<int> triangles, int a, int b)
    {
        triangles.Add(a); triangles.Add(b); triangles.Add(a + 1);
        triangles.Add(a + 1); triangles.Add(b); triangles.Add(b + 1);
    }

    // 고리 rings개와 가운데 점 하나로 된 원판 (고리는 안쪽부터, 가운데 점은 맨 뒤)
    static int[] Disc(int rings)
    {
        var triangles = new List<int>();
        int middle = rings * Turns;
        for (int i = 0; i < Turns; i++)
        {
            int next = (i + 1) % Turns;
            triangles.Add(middle); triangles.Add(i); triangles.Add(next);
            for (int j = 0; j < rings - 1; j++)
            {
                int a = j * Turns, b = a + Turns;
                triangles.Add(a + i); triangles.Add(b + i); triangles.Add(a + next);
                triangles.Add(a + next); triangles.Add(b + i); triangles.Add(b + next);
            }
        }
        return triangles.ToArray();
    }

    float Wobble(float turn)
    {
        float x = Mathf.Repeat(turn, 1f) * Turns;
        int a = (int)x % Turns;
        return Mathf.Lerp(_wobble[a], _wobble[(a + 1) % Turns], x - (int)x);
    }

    float Rand(float min, float max) => min + (float)_random.NextDouble() * (max - min);
    static float Perlin(Vector2 p) => Mathf.Clamp01(Mathf.PerlinNoise(p.x + 10f, p.y + 10f));
    static float Square(float x) => x * x;
    static Vector2 Direction(float turn) => new Vector2(Mathf.Sin(turn * Mathf.PI * 2f), Mathf.Cos(turn * Mathf.PI * 2f)); // 위에서 보아 시계 방향
}
