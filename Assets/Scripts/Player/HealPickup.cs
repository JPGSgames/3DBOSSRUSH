using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 회복 아이템 "하트 카드": 보스 체력이 한 칸 깎일 때마다 보스 몸에서 카드 한 장이 튕겨 나와 플레이어 가까운 땅에 떨어집니다(BossTarget).
/// 플레이어가 가까이 가면 최대 체력의 일정 비율(난이도: 쉬움 25% · 보통 25% · 어려움 15%)을 되찾습니다.
/// 체력이 가득 차 있으면 먹지 않고 그대로 두어, 다친 뒤에 먹을 수 있습니다. 모양과 수치는 모두 임시입니다.
/// </summary>
public class HealPickup : MonoBehaviour
{
    const float Size = 0.95f;          // 카드 높이 (m)
    const float Hover = 0.9f;          // 떠 있을 때 카드 가운데의 높이 (m)
    const float PickRadius = 1.7f;
    const float Near = 4f, Far = 7f, Inner = 28f, Outer = 75f;   // 떨어지는 자리: 플레이어에서의 거리 (m), 보스 쪽에서 비켜난 각도 (도). 정면은 C의 몸에 가려서 비움

    const float TossTime = 1.4f, Gravity = 15f;   // 땅에 닿을 때까지의 시간 (초), 날아오는 포물선의 휨

    static readonly List<HealPickup> All = new List<HealPickup>();

    /// <summary>맵에 남은 회복 아이템을 모두 지움 (새 게임 · 불러오기 · 난이도를 바꿔 다시 시작할 때)</summary>
    public static void ClearAll()
    {
        for (int i = All.Count - 1; i >= 0; i--) if (All[i]) Destroy(All[i].gameObject);
        All.Clear();
        CardScraps.Clear();
    }

    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    Vector3 _from, _out, _rest, _ahead;   // 떨어져 나온 자리, 몸 바깥쪽, 쉬는 자리, 날아가는 수평 방향
    float _time, _landedFor = -1f, _yaw;
    Transform _card;
    CardTrail _trail;
    Light _light;
    PlayerVitals _player;
    static Texture2D _dot;

    /// <summary>처음 나올 때 멈칫하지 않게 카드의 그림과 재질을 미리 만들어 둠 (로딩 화면)</summary>
    public static void Warm()
    {
        _ = HeartCard.Paper;
        CardTrail.Warm();
        if (_dot == null) _dot = MakeDot();
    }

    /// <summary>boss의 몸에서 한 장이 떨어져 나와 플레이어 둘레 4~7 m 바닥으로 옴</summary>
    public static void DropNear(Transform player, BossTarget boss)
    {
        if (player == null || boss == null) return;
        Vector3 toBoss = boss.LockPoint - player.position;
        toBoss.y = 0f;
        Vector3 ahead = toBoss.sqrMagnitude > 0.01f ? toBoss.normalized : player.forward;
        // 벽 · 기둥 · 누운 보스에 막힌 자리면 점점 더 옆으로, 가깝게 다시 고름. 끝내 없으면 플레이어 발밑
        Vector3 spot = player.position;
        for (int i = 0; i < 24; i++)
        {
            float turn = Random.Range(Inner, Mathf.Min(180f, Outer + 7f * i)) * (Random.value < 0.5f ? -1f : 1f);
            if (Reachable(player, Quaternion.Euler(0f, turn, 0f) * ahead, Random.Range(i < 8 ? Near : 2.5f, Far), out spot)) break;
        }
        new GameObject("HealPickup").AddComponent<HealPickup>().Build(boss, player.position, spot);
    }

    /// <summary>플레이어(기준점은 몸 가운데)가 막힘없이 걸어갈 수 있는 바닥인지. 아니면 플레이어 발밑의 바닥을 돌려줌</summary>
    static bool Reachable(Transform player, Vector3 way, float distance, out Vector3 floor)
    {
        // 벽에 붙어 서도 벽이 처음부터 걸리지 않게 몸(0.5 m)보다 가늘게 살핌
        bool open = float.IsInfinity(Nearest(Physics.SphereCastAll(player.position, 0.3f, way, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore), player, true));
        floor = open ? player.position + way * distance : player.position;
        float down = Nearest(Physics.RaycastAll(floor, Vector3.down, 80f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore), player, false);
        floor.y -= float.IsInfinity(down) ? 1f : down;
        return open;
    }

    // 플레이어의 몸이 아닌 것 가운데 가장 가까운 거리. 없으면 무한대
    static float Nearest(RaycastHit[] hits, Transform player, bool withBoss)
    {
        float nearest = float.PositiveInfinity;
        foreach (var hit in hits)
            if (hit.distance < nearest && !hit.transform.IsChildOf(player) && (withBoss || !hit.collider.GetComponentInParent<BossTarget>())) nearest = hit.distance;
        return nearest;
    }

    /// <summary>카드가 나오는 자리: 지렁이의 입 위쪽. 머리가 땅속이면 땅 위로 가장 높이 나온 몸마디의 겉면, 온몸이 땅속이면 머리 위 땅</summary>
    static void BodySurface(BossTarget boss, Vector3 player, out Vector3 at, out Vector3 outward)
    {
        at = boss.LockPoint;
        float radius = boss.Radius;
        if (boss.TryGetComponent(out WormBoss worm))
        {
            Vector3 lip = worm.MouthPoint + worm.HeadFrame * new Vector3(0f, 1.1f, 0.05f) * worm.scale;
            if (lip.y > worm.Ground + 1f)
            {
                at = lip;
                outward = worm.HeadFrame * new Vector3(0f, 0.6f, 0.8f);
                return;
            }
            int top = 0;
            for (int i = 1; i < worm.JointCount; i++) if (worm.JointAt(i).y > worm.JointAt(top).y) top = i;
            at = worm.JointAt(top);
            radius = worm.bodyRadius;
            if (at.y < worm.Ground - 0.5f)
            {
                at = new Vector3(worm.HeadPosition.x, worm.Ground, worm.HeadPosition.z);
                outward = Vector3.up;
                return;
            }
        }
        Vector3 to = player - at;
        to.y = 0f;
        outward = (to.normalized + Vector3.up * 0.55f).normalized;
        at += outward * radius;
    }

    void Build(BossTarget boss, Vector3 player, Vector3 ground)
    {
        BodySurface(boss, player, out _from, out _out);
        _ahead = ground - _from;
        _ahead.y = 0f;
        _ahead = _ahead.sqrMagnitude > 0.01f ? _ahead.normalized : Vector3.forward;
        _rest = ground + Vector3.up * Hover;
        Vector3 seen = ground - player;   // 내려앉을 때 앞면이 플레이어를 봄
        _yaw = Mathf.Atan2(seen.x, seen.z) * Mathf.Rad2Deg;
        transform.position = _from;

        _card = HeartCard.Make();
        _card.SetParent(transform, false);
        _card.localScale = Vector3.one * 0.01f;

        _trail = CardTrail.Make();
        _light = new GameObject("Light").AddComponent<Light>();
        _light.transform.SetParent(transform, false);
        _light.type = LightType.Point;
        _light.color = new Color(1f, 0.62f, 0.7f);
        _light.range = 6f;
        _light.intensity = 2.5f;
        _light.shadows = LightShadows.None;

        // 몸에서 터져 나오는 순간: 금빛 붓 불꽃과 종잇조각 (피처럼 보이는 붉은 것은 쓰지 않음)
        BrushHitFx.Burst(_from, _out, 1.25f, null);
        CardScraps.Burst(_from, _out, 12);
        Sfx.Play("Card_Deal", 0.7f);
        Sfx.Play("Card_Cut", 0.7f);
    }

    void LateUpdate()
    {
        if (GameMenu.IsOpen || Time.deltaTime <= 0f) return;
        float dt = Time.deltaTime;
        _time += dt;
        if (_landedFor < 0f && Toss())
        {
            _landedFor = 0f;
            Glitter(0.6f, 10);
            Sfx.At("Card_Stamp", _rest, 0.5f);
        }
        else if (_landedFor >= 0f)
        {
            _landedFor += dt;
            Float(dt);
        }
        if (_landedFor < 0f) return;

        if (_player == null) _player = FindFirstObjectByType<PlayerVitals>();
        if (_player == null || _player.IsDead || _player.Health >= _player.maxHealth) return;
        Vector3 d = _player.transform.position + Vector3.up - transform.position;
        d.y *= 0.5f;
        if (d.magnitude > PickRadius) return;

        _player.Heal(Mathf.Max(1, Mathf.RoundToInt(_player.maxHealth * Difficulty.PickupHeal)));
        Glitter(1.2f, 30);
        Sfx.Play("Pickup_Heal");
        Destroy(gameObject);
    }

    void Place(Vector3 at, Quaternion turn, float size)
    {
        transform.position = at;
        _card.rotation = turn;
        _card.localScale = Vector3.one * size;
    }

    static float Ease(float k) => Mathf.SmoothStep(0f, 1f, k);

    // 포물선으로 넘어오며 앞뒤로 구르다가, 닿을 때 똑바로 섬
    bool Toss()
    {
        float t = Mathf.Min(_time, TossTime), k = t / TossTime;
        Vector3 g = Vector3.down * Gravity, v = (_rest - _from) / TossTime - g * (0.5f * TossTime);
        float roll = 1440f * (1f - Mathf.Pow(1f - k, 1.7f));
        Quaternion turn = Quaternion.Slerp(Quaternion.LookRotation(_ahead), Quaternion.Euler(0f, _yaw, 0f), Ease(k * 1.2f)) * Quaternion.Euler(roll, 0f, 0f) * Quaternion.Euler(0f, 0f, 24f * (1f - k));
        Place(_from + v * t + g * (0.5f * t * t), turn, Mathf.Lerp(2.1f, Size, Ease(k * 1.15f)) * Mathf.Clamp01(_time / 0.08f));
        _trail.Add(transform.position, 0.3f);
        return _time >= TossTime;
    }

    // 닿으며 눌렸다가 올라와 둥실 떠 돎
    void Float(float dt)
    {
        float bounce = -0.42f * Mathf.Exp(-5f * _landedFor) * Mathf.Sin(13f * _landedFor);
        // 옆면일 때는 빨리, 앞면일 때는 천천히 돌아 하트가 오래 보이게
        var cam = Camera.main;
        Vector3 see = cam ? cam.transform.position - transform.position : Vector3.forward;
        see.y = 0f;
        float front = Mathf.Abs(Vector3.Dot(Quaternion.Euler(0f, _yaw, 0f) * Vector3.forward, see.normalized));
        _yaw += Mathf.Lerp(420f, 60f, front) * Ease(_landedFor / 0.5f) * dt;
        Place(_rest + Vector3.up * (bounce + 0.09f * Ease(_landedFor) * Mathf.Sin(_time * 2.6f)), Quaternion.Euler(0f, _yaw, 0f) * Quaternion.Euler(0f, 0f, 7f * Ease(_landedFor)), Size);
    }

    /// <summary>분홍빛 입자가 퍼졌다 사라짐 (게임 오브젝트가 사라져도 남도록 따로 만듦)</summary>
    void Glitter(float speed, int count)
    {
        if (_dot == null) _dot = MakeDot();
        var go = new GameObject("HealPickupFx");
        go.transform.position = transform.position;
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.duration = 0.2f;
        main.loop = false;
        main.playOnAwake = false;
        main.stopAction = ParticleSystemStopAction.Destroy;
        main.startLifetime = 0.8f;
        main.startSpeed = new ParticleSystem.MinMaxCurve(speed, speed * 2.5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.1f, 0.25f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.55f, 0.68f), new Color(1f, 0.93f, 0.9f));
        main.gravityModifier = -0.15f;
        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.2f;
        var fade = ps.colorOverLifetime;
        fade.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        fade.color = gradient;
        go.GetComponent<ParticleSystemRenderer>().sharedMaterial = new Material(Shader.Find("Sprites/Default")) { mainTexture = _dot };
        ps.Play();
    }

    static Texture2D MakeDot()
    {
        const int Pixels = 32;
        var t = new Texture2D(Pixels, Pixels, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < Pixels; y++)
            for (int x = 0; x < Pixels; x++)
            {
                float dx = (x + 0.5f) / Pixels * 2f - 1f, dy = (y + 0.5f) / Pixels * 2f - 1f;
                t.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01((1f - Mathf.Sqrt(dx * dx + dy * dy)) * 2f)));
            }
        t.Apply();
        return t;
    }
}

/// <summary>날아가는 카드가 남기는 붓줄. 마나 이펙트와 같은 마른 붓질에 분홍 · 크림색 (Resources/ManaPaint.shader)</summary>
[DefaultExecutionOrder(1002)] // 카드와 카메라의 자리가 다 정해진 뒤
public class CardTrail : MonoBehaviour
{
    const float Life = 0.24f, Behind = 0.03f;   // 붓줄이 남는 시간, 카드 앞을 덮지 않게 뒤처지는 시간 (초)
    struct Spot { public Vector3 at; public float width, age; }
    readonly List<Spot> _spots = new List<Spot>();
    readonly List<Vector3> _vertices = new List<Vector3>();
    readonly List<Color> _colors = new List<Color>();
    readonly List<Vector4> _shape = new List<Vector4>();
    readonly List<int> _triangles = new List<int>();
    static Material _material;
    Mesh _mesh;
    float _idle, _seed;

    public static void Warm()
    {
        if (_material) return;
        _material = new Material(Resources.Load<Shader>(ManaGainFx.ShaderPath)) { renderQueue = 3101 };
        _material.SetVector("_Ramp0", new Vector4(0.62f, 0.27f, 0.40f, 1f));
        _material.SetVector("_Ramp1", new Vector4(0.97f, 0.50f, 0.65f, 1f));
        _material.SetVector("_Ramp2", new Vector4(1f, 0.79f, 0.83f, 1f));
        _material.SetVector("_Ramp3", new Vector4(1f, 0.97f, 0.94f, 1f));
    }

    public static CardTrail Make()
    {
        Warm();
        var me = new GameObject("CardTrail").AddComponent<CardTrail>();
        me._mesh = new Mesh { name = "CardTrail" };
        me._mesh.MarkDynamic();
        me._seed = Random.value * 90f;
        me.gameObject.AddComponent<MeshFilter>().sharedMesh = me._mesh;
        var r = me.gameObject.AddComponent<MeshRenderer>();
        r.sharedMaterial = _material;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return me;
    }

    void OnDestroy() => Destroy(_mesh);

    /// <summary>width = 굵기의 절반 (m)</summary>
    public void Add(Vector3 at, float width) { _spots.Add(new Spot { at = at, width = width }); _idle = 0f; }

    void LateUpdate()
    {
        if (GameMenu.IsOpen || Time.deltaTime <= 0f) return;
        _idle += Time.deltaTime;
        for (int i = _spots.Count - 1; i >= 0; i--)
        {
            var s = _spots[i];
            s.age += Time.deltaTime;
            if (s.age > Life) { _spots.RemoveRange(0, i + 1); break; }
            _spots[i] = s;
        }
        if (_idle > 3f) { Destroy(gameObject); return; }
        int count = _spots.Count;
        while (count > 0 && _spots[count - 1].age < Behind) count--;
        _mesh.Clear();
        var cam = Camera.main;
        if (count < 3 || !cam) return;
        _vertices.Clear(); _colors.Clear(); _shape.Clear(); _triangles.Clear();
        float length = 0f;
        for (int i = 1; i < count; i++) length += Vector3.Distance(_spots[i].at, _spots[i - 1].at);
        float half = Mathf.Max(0.05f, _spots[count - 1].width), left = 1f - Mathf.Clamp01(_idle / Life);
        for (int i = 0; i < count; i++)
        {
            Vector3 at = _spots[i].at, along = _spots[Mathf.Min(count - 1, i + 1)].at - _spots[Mathf.Max(0, i - 1)].at;
            Vector3 side = Vector3.Cross(along, at - cam.transform.position).normalized * Mathf.Max(0.02f, _spots[i].width);
            float y = (float)i / (count - 1);
            _vertices.Add(at - side); _vertices.Add(at + side);
            var look = new Color(0.5f, 0.55f + 0.4f * (1f - left), 0f, Mathf.Clamp01(left * 1.6f));
            _colors.Add(look); _colors.Add(look);
            _shape.Add(new Vector4(-1f, y, _seed, length / half)); _shape.Add(new Vector4(1f, y, _seed, length / half));
            if (i == count - 1) break;
            int k = i * 2;
            _triangles.Add(k); _triangles.Add(k + 1); _triangles.Add(k + 3);
            _triangles.Add(k); _triangles.Add(k + 3); _triangles.Add(k + 2);
        }
        _mesh.SetVertices(_vertices);
        _mesh.SetColors(_colors);
        _mesh.SetUVs(0, _shape);
        _mesh.SetTriangles(_triangles, 0, false);
        _mesh.bounds = new Bounds(cam.transform.position, Vector3.one * 1000f);
    }
}

/// <summary>두께가 있는 카드 한 장의 입체 그림. 눈에 던지는 카드(EyeCardThrow)와 같은 그림이고, 옆에서도 보이게 두께가 있음</summary>
public static class HeartCard
{
    const float Thick = 0.024f;   // 두께 (카드 높이의 비율)
    static Material _paper, _ink, _heart;
    static Mesh _slab, _face, _quad;
    public static Material Paper { get { Prepare(); return _paper; } }
    public static Mesh Face { get { Prepare(); return _face; } }

    static void Prepare()
    {
        if (_paper) return;
        _paper = Flat(UiTheme.Text);
        _ink = Flat(UiTheme.Ink);
        _heart = new Material(Shader.Find("Sprites/Default")) { mainTexture = UiTheme.SuitPicture(PaperCanvas.Suit.Heart), color = UiTheme.Hot, renderQueue = 2990 };
        _face = Rounded(0f);
        _slab = Rounded(Thick);
        _quad = new Mesh { name = "CardSuit" };
        _quad.SetVertices(new[] { new Vector3(-0.5f, -0.5f), new Vector3(0.5f, -0.5f), new Vector3(0.5f, 0.5f), new Vector3(-0.5f, 0.5f) });
        _quad.SetUVs(0, new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up });
        _quad.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0);
    }

    static Material Flat(Color color)
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default")) { color = color };
        m.SetFloat("_Cull", 0f);   // 양면
        return m;
    }

    /// <summary>높이 1의 카드 (가운데가 원점, 앞뒤는 ±Z, 앞뒤 모두 하트)</summary>
    public static Transform Make()
    {
        Prepare();
        var card = new GameObject("HeartCard").transform;
        Part(card, _slab, _ink, Vector3.zero, Vector3.one, 0f);
        foreach (float side in new[] { -1f, 1f })
        {
            float z = side * (Thick * 0.5f + 0.004f);
            Part(card, _face, _paper, new Vector3(0f, 0f, z), Vector3.one * 0.94f, 0f);
            z += side * 0.008f;
            Part(card, _quad, _heart, new Vector3(0f, 0f, z), Vector3.one * 0.5f, 0f);
            Part(card, _quad, _heart, new Vector3(-0.235f, 0.36f, z), Vector3.one * 0.15f, 0f);
            Part(card, _quad, _heart, new Vector3(0.235f, -0.36f, z), Vector3.one * 0.15f, 180f);
        }
        return card;
    }

    static void Part(Transform parent, Mesh mesh, Material material, Vector3 at, Vector3 size, float turn)
    {
        var go = new GameObject("Part");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = at;
        go.transform.localScale = size;
        go.transform.localRotation = Quaternion.Euler(0f, 0f, turn);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
    }

    /// <summary>모서리가 둥근 판. thick이 0이면 종이 한 장</summary>
    static Mesh Rounded(float thick)
    {
        const float w = 0.36f, h = 0.5f, r = 0.055f;
        const int Steps = 5, Ring = 4 * (Steps + 1);
        var vertices = new List<Vector3>();
        var triangles = new List<int>();
        foreach (float z in thick > 0f ? new[] { -thick * 0.5f, thick * 0.5f } : new[] { 0f })
        {
            int centre = vertices.Count;
            vertices.Add(new Vector3(0f, 0f, z));
            for (int corner = 0; corner < 4; corner++)
                for (int k = 0; k <= Steps; k++)
                {
                    float a = (corner * 90f + k * 90f / Steps) * Mathf.Deg2Rad;
                    vertices.Add(new Vector3((corner == 0 || corner == 3 ? w - r : r - w) + Mathf.Cos(a) * r, (corner < 2 ? h - r : r - h) + Mathf.Sin(a) * r, z));
                }
            for (int i = 0; i < Ring; i++) triangles.AddRange(new[] { centre, centre + 1 + i, centre + 1 + (i + 1) % Ring });
        }
        if (thick > 0f)
            for (int i = 0; i < Ring; i++)
            {
                int a = 1 + i, b = 1 + (i + 1) % Ring, c = a + Ring + 1, d = b + Ring + 1;
                triangles.AddRange(new[] { a, b, d, a, d, c });
            }
        var mesh = new Mesh { name = "HeartCard" };
        mesh.SetVertices(vertices);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }
}

/// <summary>카드와 같이 보스 몸에서 튀어나와 흩날리다 사라지는 종잇조각</summary>
public class CardScraps : MonoBehaviour
{
    class Piece
    {
        public Transform t;
        public Vector3 velocity, spin, size;
        public float age, life;
    }

    static CardScraps _instance;
    readonly List<Piece> _pieces = new List<Piece>();
    readonly System.Random _random = new System.Random(11);   // 게임의 난수를 건드리지 않음

    float Rand(float from, float to) => from + (float)_random.NextDouble() * (to - from);
    Vector3 Any() => new Vector3(Rand(-1f, 1f), Rand(-1f, 1f), Rand(-1f, 1f));

    public static void Clear()
    {
        if (!_instance) return;
        foreach (var p in _instance._pieces) if (p.t) Destroy(p.t.gameObject);
        _instance._pieces.Clear();
    }

    public static void Burst(Vector3 at, Vector3 outward, int count)
    {
        if (!_instance) _instance = new GameObject("CardScraps").AddComponent<CardScraps>();
        var me = _instance;
        for (int i = 0; i < count; i++)
        {
            var go = new GameObject("CardScrap");
            go.transform.SetParent(me.transform, false);
            go.transform.SetPositionAndRotation(at + me.Any() * 0.4f, Quaternion.Euler(me.Any() * 180f));
            go.AddComponent<MeshFilter>().sharedMesh = HeartCard.Face;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = HeartCard.Paper;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            me._pieces.Add(new Piece
            {
                t = go.transform, velocity = outward * me.Rand(3f, 9f) + me.Any() * 4f + Vector3.up * 2f, spin = me.Any() * 600f,
                size = new Vector3(me.Rand(0.2f, 0.5f), me.Rand(0.16f, 0.36f), 1f), life = me.Rand(0.8f, 1.5f),
            });
        }
    }

    void LateUpdate()
    {
        if (GameMenu.IsOpen || Time.deltaTime <= 0f) return;
        float dt = Time.deltaTime;
        for (int i = _pieces.Count - 1; i >= 0; i--)
        {
            var p = _pieces[i];
            p.age += dt;
            if (!p.t || p.age > p.life)
            {
                if (p.t) Destroy(p.t.gameObject);
                _pieces.RemoveAt(i);
                continue;
            }
            p.velocity = (p.velocity + Vector3.down * (9f * dt)) * Mathf.Exp(-1.6f * dt);
            p.t.localScale = p.size * (Mathf.Clamp01(p.age / 0.1f) * Mathf.Clamp01((p.life - p.age) * 3f));
            p.t.position += p.velocity * dt;
            p.t.Rotate(p.spin * dt);
        }
    }
}
