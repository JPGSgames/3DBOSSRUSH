using UnityEngine;

/// <summary>
/// 리볼버 재장전 모션. 마녀답게 손으로 탄을 넣지 않고 손짓으로 실린더에 날려 넣습니다.
/// 실린더가 열리면 쏜 탄피와 남은 탄이 모두 쏟아지고, 왼손 옆에 뜬 6발이 한 번의 손짓에 줄지어 빠르게 들어가고,
/// 손바닥으로 쳐서 닫습니다. 남은 탄 수와 상관없이 늘 같은 모션 · 같은 시간입니다.
/// - 자세는 Blender 클립 ReloadOpen · ReloadLoad · ReloadClose (C_reload.fbx, c-unity의 build_reload.py)를
///   Animator의 Reload 레이어(허리 위만)로 재생합니다. 걷거나 달리는 중에도 다리는 그대로입니다.
/// - 재장전 시간과 소리는 PlayerGun 그대로이고, 여기서는 지난 시간으로 클립 위치를 정합니다.
/// - 탄 · 탄피 · 반짝임은 코드로 그리고, 실린더 뼈는 왼쪽으로 열었다 닫습니다.
/// - 회피 · 쓰러짐 · 빔 스킬 중에는 자세를 거두고, 재장전 시간은 계속 흐릅니다.
/// PlayerGun이 Start에서 붙입니다. 수치는 build_reload.py의 미리보기 값과 같습니다.
/// </summary>
[DefaultExecutionOrder(110)] // LateUpdate: GunFirePose(60) · CCostumeSprings(100) · CArmSkirtClear(105)가 자세를 다 고친 뒤 그림
public class ReloadAnim : MonoBehaviour
{
    public const string LayerName = "Reload";
    public const string TimeParameter = "ReloadTime";
    public const string PropMaterial = "ReloadProp";

    [Tooltip("재장전 자세로 섞여 들어가는 시간 (초)")]
    public float fadeIn = 0.12f;
    [Tooltip("끝나고 원래 자세로 돌아가는 시간 (초)")]
    public float fadeOut = 0.15f;
    [Tooltip("회피 · 피격으로 끊길 때 거두는 시간 (초)")]
    public float breakTime = 0.06f;

    // build_reload.py와 같은 값. 시간은 초
    const float SwingAt = 0.17f, SwingTime = 0.06f;    // 시작 소리의 딸깍에 맞춰 실린더가 열림
    const float Launch = 0.07f, Seat = 0.19f;          // 탄마다 제 차례에서: 날아가기 시작 · 들어가는 때 (넣는 소리의 딸깍)
    // ReloadOpen → ReloadLoad는 첫 차례에서 손짓 길이(ReloadGestureTail)의 3/12, ReloadLoad → ReloadClose는 마지막 차례에서 7/12
    const float OpenInto = 3f / 12f, CloseFrom = 7f / 12f;
    const float Hit = 0.06f;                           // 마무리 소리 안에서: 손바닥이 실린더를 치는 첫 딸깍
    const float Rattle = 0.56f;                        // 마무리 소리의 큰 래칫: 실린더가 촤르륵 돎
    const float Eject = 0.195f, EjectEach = 0.024f;    // 탄피가 떨어지기 시작하는 때와 간격
    const float CasingLife = 1f;
    const float Swing = 100f;                          // 실린더가 왼쪽으로 열리는 각도 (도)

    // 권총 모델 안의 자리: Muzzle에서 잰 거리 (m, 총을 든 뼈의 크기 1 기준)
    const float RearBack = 0.1416f;                    // 실린더 뒷면까지 (총열 뒤쪽으로)
    const float AxisDown = 0.0117f;                    // 실린더 축까지 (아래로)
    const float ChamberRadius = 0.0117f;
    const float SlamBack = 0.12f;                      // 손바닥이 닿는 자리
    const float ModelUnit = 0.12987f;                  // 탄 · 탄피 모양의 단위 (모델 1 → m)

    // 캐릭터 기준 자리 (Blender 캐릭터의 m. 게임에서는 뼈 크기를 곱함)
    static readonly Vector3 RingFromChest = new(-0.319f, 0.303f, 0.162f); // 가슴 뼈에서 탄 고리까지 (오른쪽 +, 위, 앞)
    const float RingRadius = 0.072f;

    static readonly int TimeId = Animator.StringToHash(TimeParameter);

    SimplePlayerMover _mover;
    PlayerGun _gun;
    GunFirePose _pose;
    Animator _animator;
    Transform _muzzle, _chest;
    int _layer = -1;
    float _weight;
    bool _wasOn;
    string _state;

    Mesh _round, _case, _spark;
    Material _brass, _lead, _caseMaterial, _sparkMaterial;

    struct Casing
    {
        public Vector3 from, velocity, axis;
        public float born, spin, floor, lands;
        public bool live, unfired;   // unfired: 쏘지 않은 탄째로 쏟아진 것
    }
    readonly Casing[] _casings = new Casing[12];
    int _casingsOut;
    float _lastElapsed = -1f;

    public void Setup(SimplePlayerMover mover, PlayerGun gun, GunFirePose pose, Transform muzzle)
    {
        _mover = mover;
        _gun = gun;
        _pose = pose;
        _muzzle = muzzle;
        _animator = GetComponent<Animator>();
        if (_animator != null) _layer = _animator.GetLayerIndex(LayerName);
        if (_layer < 0) Debug.LogWarning("ReloadAnim: Animator에 " + LayerName + " 레이어가 없어 재장전 모션을 쓰지 않습니다. (Tools ▸ Gun ▸ Set Up Reload Clips)");
        // 메시와 이름이 같은 뼈가 있어서 렌더러가 붙은 것은 건너뜀
        foreach (var t in GetComponentsInChildren<Transform>(true))
            if (t.name == "spine" && t.GetComponent<Renderer>() == null) { _chest = t; break; }
        if (_layer < 0 || _muzzle == null || _chest == null || _mover == null) { enabled = false; return; }
        BuildProps();
    }

    // Animator가 계산하기 전: 클립 위치와 레이어 가중치를 정함
    void Update()
    {
        float dt = Time.deltaTime;
        float elapsed = _gun.ReloadElapsed;
        bool reloading = elapsed >= 0f;
        bool broken = _mover.Dodging || _mover.Rising || _mover.Down || BeamSkill.AnyActive;

        if (reloading)
        {
            var t = Times();
            const float tail = PlayerGun.ReloadGestureTail;
            float closeAt = t.open + (t.rounds - 1) * t.gap + CloseFrom * tail;
            float openEnd = t.open + OpenInto * tail;
            if (elapsed < openEnd) Show("ReloadOpen", elapsed / openEnd);
            else if (elapsed < closeAt) Show("ReloadLoad", (elapsed - t.open) / (closeAt - t.open)); // 한 번의 손짓 (반복 없음)
            else Show("ReloadClose", (elapsed - closeAt) / Mathf.Max(0.01f, t.total - closeAt));
        }

        bool on = reloading && !broken;
        if (on != _wasOn && TryGetComponent(out CPoseInertia inertia)) inertia.Kick(); // 재장전 자세의 시작 · 끝 · 끊김
        _wasOn = on;
        float time = on ? fadeIn : broken ? breakTime : fadeOut;
        _weight = Mathf.MoveTowards(_weight, on ? 1f : 0f, dt / Mathf.Max(0.01f, time));
        float weight = Mathf.SmoothStep(0f, 1f, _weight);
        _animator.SetLayerWeight(_layer, weight);
        if (_pose != null) _pose.suppress = weight;
        if (!reloading && _weight <= 0f) _state = null;
    }

    void Show(string state, float normalized)
    {
        // 끝(1)은 다음 바퀴의 처음으로 읽히므로 바로 앞에서 멈춤
        _animator.SetFloat(TimeId, Mathf.Clamp(normalized, 0f, 0.9999f));
        if (state == _state) return;
        _state = state;
        _animator.Play(state, _layer);
    }

    // open: 탄 넣기가 시작하는 때, gap: 탄 사이 간격, end: 마무리(손바닥)가 시작하는 때, total: 끝
    (float open, float gap, float end, float total, int rounds) Times()
    {
        float open = _gun.ReloadStartLength;
        float end = open + _gun.ReloadLoadLength;
        return (open, _gun.ReloadRoundGap, end, end + _gun.ReloadEndLength, _gun.ReloadRounds);
    }

    // 자세가 다 정해진 뒤: 실린더를 열고 닫고, 탄 · 탄피 · 반짝임을 그림
    void LateUpdate()
    {
        float elapsed = _gun.ReloadElapsed;
        float weight = Mathf.SmoothStep(0f, 1f, _weight);
        float k = _muzzle.lossyScale.x; // 캐릭터(총을 든 뼈)의 크기

        if (elapsed >= 0f && (_lastElapsed < 0f || elapsed < _lastElapsed)) _casingsOut = 0; // 새 재장전
        _lastElapsed = elapsed;

        float swing = 0f, spin = 0f;
        if (elapsed >= 0f)
        {
            var t = Times();
            float hit = t.end + Hit;
            swing = Swing * (Ease((elapsed - SwingAt) / SwingTime) - Mathf.Clamp01((elapsed - (hit - 0.035f)) / 0.04f));
            for (int i = 0; i < t.rounds; i++) spin += 60f * Ease((elapsed - (t.open + i * t.gap + Seat)) / 0.1f);
            float after = Mathf.Clamp01((elapsed - (t.end + Rattle)) / 0.32f);
            spin += 1440f * (1f - Mathf.Pow(1f - after, 3f));
        }
        swing *= weight;
        _gun.PoseCylinder(swing, spin, _muzzle.position - _muzzle.up * ((AxisDown + 0.02f) * k));

        if (elapsed >= 0f) DropCasings(elapsed, swing, k);
        DrawCasings(k);
        if (elapsed >= 0f && weight > 0.5f) DrawRounds(elapsed, swing, k);
    }

    static float Ease(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t * (3f - 2f * t);
    }

    // 실린더 뒷면의 약실 자리 (열린 만큼 돌아간 곳)
    Vector3 Chamber(int i, int rounds, float swing, float depth, float k)
    {
        Vector3 forward = _muzzle.forward, up = _muzzle.up, right = _muzzle.right;
        float a = 2f * Mathf.PI * i / 6f;
        Vector3 at = _muzzle.position - forward * ((RearBack - depth) * k) - up * (AxisDown * k)
                     + (right * Mathf.Sin(a) + up * Mathf.Cos(a)) * (ChamberRadius * k);
        Vector3 pivot = _muzzle.position - up * ((AxisDown + 0.02f) * k);
        Vector3 flat = at - pivot;
        return pivot + Quaternion.AngleAxis(swing, forward) * flat;
    }

    void DropCasings(float elapsed, float swing, float k)
    {
        int rounds = Mathf.Min(_gun.ReloadRounds, _casings.Length); // 남은 탄까지 모두 쏟음
        int spent = _gun.ReloadSpentRounds;
        Quaternion body = _mover.transform.rotation;
        while (_casingsOut < rounds && elapsed >= Eject + EjectEach * _casingsOut)
        {
            int i = _casingsOut++;
            // 회피 · 피격 중이라 안 보이는 동안 떨어질 탄피는 버림
            if (elapsed > Eject + EjectEach * i + 0.1f || _weight < 0.5f) { _casings[i].live = false; continue; }
            float w = 2f * Mathf.PI * i / Mathf.Max(1, rounds) + 0.4f;
            Vector3 from = Chamber(i, rounds, swing, 0f, k);
            Vector3 velocity = (-_muzzle.forward * 0.45f + body * new Vector3(0.20f - 0.17f * Mathf.Cos(w), 0f, -0.12f * Mathf.Sin(w))) * k;
            var mover = _mover.GetComponent<CharacterController>();
            if (mover != null) velocity += Vector3.ProjectOnPlane(mover.velocity, Vector3.up); // 달리던 빠르기를 이어받음
            float floor = FloorUnder(from) + 0.012f * k;
            float gravity = -Physics.gravity.y;
            float down = -velocity.y;
            float height = Mathf.Max(0f, from.y - floor);
            _casings[i] = new Casing
            {
                from = from,
                velocity = velocity,
                axis = body * new Vector3(Mathf.Cos(w), 0f, Mathf.Sin(w)),
                born = Time.time,
                spin = 0.3f * i,
                floor = floor,
                lands = (-down + Mathf.Sqrt(down * down + 2f * gravity * height)) / gravity,
                live = true,
                unfired = i >= spent,
            };
        }
    }

    float FloorUnder(Vector3 from)
    {
        float floor = transform.position.y;
        float best = float.MaxValue;
        foreach (var hit in Physics.RaycastAll(from, Vector3.down, 30f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit.transform.IsChildOf(_mover.transform) || hit.distance >= best) continue;
            best = hit.distance;
            floor = hit.point.y;
        }
        return floor;
    }

    // 떨어진 탄피는 그 자리에 남음 (자세와 상관없이 그림). 한 번 낮게 튐
    void DrawCasings(float k)
    {
        float gravity = -Physics.gravity.y;
        for (int i = 0; i < _casings.Length; i++)
        {
            var c = _casings[i];
            if (!c.live) continue;
            float a = Time.time - c.born;
            if (a >= CasingLife) { _casings[i].live = false; continue; }
            Vector3 at;
            if (a <= c.lands) at = c.from + c.velocity * a + Vector3.down * (0.5f * gravity * a * a);
            else
            {
                float b = a - c.lands;
                float up = 0.28f * (-c.velocity.y + gravity * c.lands);
                Vector3 hit = c.from + c.velocity * c.lands;
                at = new Vector3(hit.x + c.velocity.x * 0.5f * b, c.floor + Mathf.Max(up * b - 0.5f * gravity * b * b, 0f),
                                 hit.z + c.velocity.z * 0.5f * b);
            }
            Vector3 nose = Quaternion.AngleAxis((7f * Mathf.Min(a, c.lands) + c.spin) * Mathf.Rad2Deg, c.axis) * Vector3.up;
            if (c.unfired) DrawShape(_round, at, nose, 2f * k, _brass, _lead);
            else DrawShape(_case, at, nose, 2f * k, _caseMaterial, null);
        }
    }

    void DrawRounds(float elapsed, float swing, float k)
    {
        var t = Times();
        Quaternion body = _mover.transform.rotation;
        Vector3 barrel = _muzzle.forward;
        Vector3 ringCenter = _chest.position + body * (RingFromChest * k);
        Vector3 RingPoint(int j, float at)
        {
            float a = 2f * Mathf.PI * (j / (float)Mathf.Max(1, t.rounds) + 0.9f * at);
            return ringCenter + body * new Vector3(-Mathf.Cos(a), Mathf.Sin(a), 0f) * (RingRadius * k);
        }

        for (int i = 0; i < t.rounds; i++)
        {
            float slot = t.open + i * t.gap; // 이 탄의 차례
            Vector3 target = Chamber(i, t.rounds, swing, 0.118f * ModelUnit, k);
            if (elapsed >= slot + Seat)
            {
                if (swing > 1f) DrawShape(_round, target, barrel, k, _brass, _lead); // 닫힌 실린더 안은 안 보임
                float a = elapsed - (slot + Seat);
                if (a < 0.12f) // 들어가며 반짝
                {
                    Vector3 mouth = Chamber(i, t.rounds, swing, 0f, k);
                    for (int s = 0; s < 6; s++)
                    {
                        float w = 2f * Mathf.PI * s / 6f;
                        Vector3 d = _muzzle.right * Mathf.Cos(w) + _muzzle.up * Mathf.Sin(w);
                        Sparkle(mouth + d * ((0.2f + 1.9f * a) * 0.13f * k), 0.010f * (1f - a / 0.13f) * k);
                    }
                }
            }
            else if (elapsed >= slot + Launch)
            {
                float u = (elapsed - slot - Launch) / (Seat - Launch);
                Vector3 p0 = RingPoint(i, slot + Launch);
                Vector3 p1 = p0 + body * new Vector3(0.17f, 0.16f, 0.06f) * k;
                Vector3 p2 = target - barrel * (0.20f * k) + body * new Vector3(-0.02f, 0f, 0.05f) * k;
                float v = u * u * (2.2f - 1.2f * u); // 천천히 떠나 착 들어감
                Vector3 way = Cubic(p0, p1, p2, target, Mathf.Min(v + 0.04f, 1f)) - Cubic(p0, p1, p2, target, Mathf.Max(v - 0.04f, 0f));
                DrawShape(_round, Cubic(p0, p1, p2, target, v), way, (1.8f - 0.8f * Ease((u - 0.6f) / 0.4f)) * k, _brass, _lead);
                for (int s = 1; s < 8; s++)
                    Sparkle(Cubic(p0, p1, p2, target, Mathf.Max(v - 0.065f * s, 0f)), 0.0095f * (1f - s / 9f) * k);
            }
            else
            {
                float born = Ease((elapsed - (0.30f + 0.016f * i)) / 0.08f);
                if (born <= 0f) continue;
                DrawShape(_round, RingPoint(i, elapsed), body * new Vector3(0.35f, 1f, 0f), 1.8f * born * k, _brass, _lead);
                for (int s = 1; s < 4; s++)
                    Sparkle(RingPoint(i, elapsed - 0.035f * s), 0.006f * born * (1f - s / 4f) * k);
            }
        }

        // 손바닥으로 쳐서 닫는 순간
        float slam = elapsed - (t.end + Hit);
        if (slam >= 0f && slam < 0.20f)
        {
            Vector3 mid = _muzzle.position - _muzzle.forward * (SlamBack * k) - _muzzle.up * (AxisDown * k);
            var camera = Camera.main;
            if (camera != null) mid += (camera.transform.position - mid).normalized * (0.05f * k);
            Vector3 right = camera != null ? camera.transform.right : body * Vector3.right;
            Vector3 up = camera != null ? camera.transform.up : Vector3.up;
            for (int s = 0; s < 16; s++)
            {
                float w = 2f * Mathf.PI * s / 16f;
                Vector3 d = right * Mathf.Cos(w) + up * Mathf.Sin(w);
                float far = 0.085f + (s % 2 == 1 ? 0.75f : 0.45f) * slam;
                for (int j = 0; j < 3; j++)
                    Sparkle(mid + d * ((far - 0.012f * j) * k), 0.0085f * (1f - slam / 0.21f) * (1f - 0.25f * j) * k);
            }
        }
        // 촤르륵 도는 동안 실린더 둘레
        float whirr = elapsed - (t.end + Rattle);
        if (whirr >= 0f && whirr < 0.30f)
        {
            Vector3 mid = _muzzle.position - _muzzle.forward * (SlamBack * k) - _muzzle.up * (AxisDown * k);
            for (int s = 0; s < 3; s++)
                for (int j = 0; j < 4; j++)
                {
                    float w = 2f * Mathf.PI * s / 3f + 26f * whirr * (1f - whirr) - 0.22f * j;
                    Vector3 d = _muzzle.right * Mathf.Cos(w) + _muzzle.up * Mathf.Sin(w);
                    Sparkle(mid + d * (0.034f * k), 0.0075f * (1f - j / 5f) * (1f - whirr / 0.33f) * k);
                }
        }
    }

    static Vector3 Cubic(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t)
    {
        float s = 1f - t;
        return s * s * s * a + 3f * s * s * t * b + 3f * s * t * t * c + t * t * t * d;
    }

    // ---------------- 그리기 ----------------

    // 탄 · 탄피: +Z가 코. size 1이 약실에 맞는 크기
    void DrawShape(Mesh mesh, Vector3 at, Vector3 nose, float size, Material body, Material tip)
    {
        if (size <= 0f || nose.sqrMagnitude < 1e-10f) return;
        var matrix = Matrix4x4.TRS(at, Quaternion.LookRotation(nose), Vector3.one * (ModelUnit * size));
        Draw(mesh, 0, matrix, body);
        if (tip != null && mesh.subMeshCount > 1) Draw(mesh, 1, matrix, tip);
    }

    void Sparkle(Vector3 at, float radius)
    {
        if (radius <= 0f) return;
        Draw(_spark, 0, Matrix4x4.TRS(at, Quaternion.identity, Vector3.one * radius), _sparkMaterial);
    }

    void Draw(Mesh mesh, int sub, Matrix4x4 matrix, Material material)
    {
        var parameters = new RenderParams(material)
        {
            shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off,
            receiveShadows = false,
            layer = gameObject.layer,
        };
        Graphics.RenderMesh(parameters, mesh, sub, matrix);
    }

    void BuildProps()
    {
        // 셰이더를 이름으로만 찾으면 빌드에서 빠지므로, URP Unlit 머티리얼을 Resources에 두고 복사해 씀 (ReloadClipSetup이 만듦)
        var template = Resources.Load<Material>(PropMaterial);
        var shader = template != null ? template.shader : Shader.Find("Sprites/Default");
        // build_reload.py의 색은 선형 값
        Material Flat(float r, float g, float b, float glow = 1f) =>
            new(shader) { color = (new Color(r, g, b) * glow).gamma };
        _brass = Flat(0.95f, 0.62f, 0.16f);
        _lead = Flat(1f, 0.86f, 0.55f);
        _caseMaterial = Flat(0.85f, 0.50f, 0.12f);
        _sparkMaterial = Flat(1f, 0.55f, 0.95f, 1.6f);

        // (길이 방향 자리, 반지름, 색 번호): 권총 모델 단위
        _round = Turned(new[] { (-0.13f, 0f, 0), (-0.13f, 0.042f, 0), (0.05f, 0.042f, 1), (0.10f, 0.032f, 1), (0.135f, 0f, 1) });
        _case = Turned(new[] { (-0.13f, 0f, 0), (-0.13f, 0.046f, 0), (0.07f, 0.042f, 0), (0.07f, 0.030f, 0), (0.02f, 0f, 0) });

        _spark = new Mesh { name = "ReloadSpark" };
        _spark.vertices = new[] { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
        _spark.triangles = new[] { 2, 4, 0, 2, 0, 5, 2, 5, 1, 2, 1, 4, 3, 0, 4, 3, 5, 0, 3, 1, 5, 3, 4, 1 };
        _spark.RecalculateBounds();
    }

    // Z축 둘레로 돌린 모양. 색 번호가 다른 띠는 서브메시를 나눔
    static Mesh Turned((float z, float radius, int color)[] profile)
    {
        const int Sides = 10;
        var vertices = new Vector3[profile.Length * Sides];
        int colors = 1;
        for (int k = 0; k < profile.Length; k++)
        {
            colors = Mathf.Max(colors, profile[k].color + 1);
            for (int i = 0; i < Sides; i++)
            {
                float a = 2f * Mathf.PI * i / Sides;
                vertices[k * Sides + i] = new Vector3(profile[k].radius * Mathf.Cos(a), profile[k].radius * Mathf.Sin(a), profile[k].z);
            }
        }
        var mesh = new Mesh { name = "ReloadRound", vertices = vertices, subMeshCount = colors };
        for (int color = 0; color < colors; color++)
        {
            var triangles = new System.Collections.Generic.List<int>();
            for (int k = 0; k < profile.Length - 1; k++)
            {
                if (profile[k].color != color) continue;
                for (int i = 0; i < Sides; i++)
                {
                    int a = k * Sides + i, b = k * Sides + (i + 1) % Sides, c = a + Sides, d = b + Sides;
                    triangles.AddRange(new[] { a, b, d, a, d, c });
                }
            }
            mesh.SetTriangles(triangles, color);
        }
        mesh.RecalculateBounds();
        return mesh;
    }

    void OnDisable()
    {
        if (_pose != null) _pose.suppress = 0f;
        if (_animator != null && _layer >= 0 && _animator.isActiveAndEnabled) _animator.SetLayerWeight(_layer, 0f);
    }
}
