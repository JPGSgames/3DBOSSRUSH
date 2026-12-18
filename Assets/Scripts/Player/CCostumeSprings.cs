using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 캐릭터 C의 의상 흔들림: 모자 끝, 모자의 다이아 장식, 망토, 치마, 머리카락의 뼈를 스프링으로 움직입니다.
/// 애니메이션이 몸을 놓은 뒤(LateUpdate)에 계산하며, 클립에 들어 있는 이 뼈들의 값은 덮어씁니다.
///
/// - 모델에 만들어 둔 모양으로 돌아가려는 힘 + 중력 + 달리고 떨어질 때의 바람 + 출발 · 정지 · 착지의 관성.
/// - 몸에 파고들지 않게 몸통 · 골반 · 다리 · 팔 · 머리 모양의 충돌체로 밀어냅니다.
/// - 급반전에서는 이동 코드의 방향이 한 프레임에 180도 바뀌므로, 방향은 골반 뼈(눈에 보이는 몸)를 기준으로 합니다.
/// - 모자 끝은 서 있어도 살랑이는 가벼운 바람(breeze)을 받습니다. 다이아 장식 열한 개는 흔들림을 계산한 뒤, 모자 둘레의 원을 따라 gemSpin 속도로 돕니다.
///
/// 충돌체의 자리와 크기는 모델의 바인드 자세에서 잰 값입니다(x = 캐릭터의 왼쪽, y = 뒤, z = 위, 모델 단위).
/// 수치는 모두 눈으로 보며 맞춘 임시 값입니다.
/// </summary>
[DefaultExecutionOrder(100)] // CCharacterAnim(50)이 자세를 다 고친 뒤
public class CCostumeSprings : MonoBehaviour
{
    [Serializable]
    public class Style
    {
        [Tooltip("만들어 둔 모양으로 돌아가려는 빠르기 (Hz). 클수록 뻣뻣함")]
        public float spring = 2f;
        [Tooltip("흔들림이 잦아드는 정도. 1이면 출렁이지 않음")]
        public float damping = 0.4f;
        [Tooltip("중력을 받는 비율")]
        public float gravity = 0.3f;
        [Tooltip("달릴 때 뒤로 날리는 정도 (속도 1 m/s당 가속, 1/s)")]
        public float wind = 1f;
        [Tooltip("뛰어오르고 떨어질 때 아래 · 위로 날리는 정도 (1/s)")]
        public float lift = 0.5f;
        [Tooltip("출발 · 정지 · 착지에서 몸보다 늦게 따라오는 정도 (0~1)")]
        public float inertia = 0.4f;
        [Tooltip("달릴 때 펄럭임 (m/s²)")]
        public float flutter;
        [Tooltip("첫 마디가 만들어 둔 방향에서 벌어질 수 있는 최대 각도 (도)")]
        public float maxAngle = 45f;
        [Tooltip("다음 마디들이 앞 마디에서 더 꺾일 수 있는 최대 각도 (도). 작을수록 매끈하게 휨")]
        public float bend = 30f;
        [Tooltip("마디가 수평보다 위로 들릴 수 있는 각도 (도). 음수면 항상 아래를 향함. 90이면 제한 없음")]
        public float maxRise = 90f;
        [Tooltip("이웃한 줄이 비슷하게 휘려는 세기 (1/s)")]
        public float together;
        [Tooltip("이웃한 줄 사이가 만든 폭보다 좁아지고 넓어질 수 있는 비율. 넓을수록 밑단이 퍼지고 오므라듦")]
        public float narrow = 0.82f;
        public float widen = 1.12f;
        [Tooltip("충돌에서 뼈가 차지하는 두께 (모델 단위)")]
        public float thickness = 0.008f;
        [Tooltip("걸음마다 상체가 비틀리는 것을 따라가지 않는 비율 (0~1). 긴 천이 좌우로 크게 휘둘리지 않게")]
        public float steady;
        [Tooltip("좌우로만 더 붙드는 빠르기 (Hz). 앞뒤 · 위아래 펄럭임은 그대로")]
        public float sideSpring;
        [Tooltip("좌우 흔들림만 더 가라앉히는 세기 (1/s)")]
        public float sideDamping;
        [Tooltip("몸의 움직임에 그대로 실려 가는 비율 (0~1). 클수록 걸음의 들썩임에 덜 출렁임")]
        public float follow;
        [Tooltip("몸에 밀릴 때가 아니면 몸 위에서 이보다 빨리 움직이지 않음 (m/s). 0이면 제한 없음")]
        public float maxSpeed;
        [Tooltip("서 있을 때도 천천히 좌우 · 위아래로 흔들리게 하는 가벼운 바람 (m/s²). 0이면 없음")]
        public float breeze;
    }

    // 모자 끝: 서 있어도 살랑이고(breeze), 달리다 멈출 때 크게 휘청입니다 (모두 임시 값)
    public Style hatTip = new() { spring = 1.7f, damping = 0.32f, gravity = 0.3f, wind = 0.9f, lift = 0.6f, inertia = 0.6f, maxAngle = 32f, bend = 24f, follow = 0.5f, breeze = 3.5f };
    public Style diamond = new() { spring = 2.8f, damping = 0.75f, gravity = 0.12f, wind = 0.15f, lift = 0.1f, inertia = 0.12f, maxAngle = 9f, follow = 0.9f };
    [Tooltip("모자의 다이아 장식 열한 개가 모자를 한 바퀴씩 도는 속도 (도/초). 0이면 멈추고, 음수면 반대로 돕니다. 임시 값")]
    public float gemSpin = 60f;
    public Style cloak = new() { spring = 1.2f, damping = 1f, gravity = 1.4f, wind = 3f, lift = 0.3f, inertia = 0.06f, flutter = 0.4f, maxAngle = 72f, bend = 30f, maxRise = -16f, together = 14f, thickness = 0.02f, steady = 0.7f, sideSpring = 1.6f, sideDamping = 14f, follow = 0.8f, maxSpeed = 1.2f };
    // 전력질주 중의 망토: 더 수평으로 날리고 걸음마다 출렁임. 달리기는 위의 cloak 그대로 (임시 값)
    public Style cloakSprint = new() { spring = 1.4f, damping = 0.45f, gravity = 1.1f, wind = 3f, lift = 1.4f, inertia = 0.22f, flutter = 4f, maxAngle = 80f, bend = 34f, maxRise = -3f, together = 14f, thickness = 0.02f, steady = 0.7f, sideSpring = 1.6f, sideDamping = 14f, follow = 0.45f, maxSpeed = 3f };
    // 치마: 밑단이 퍼지고 오므라들며(narrow · widen) 걸음과 멈춤에 출렁임. 너무 들리지 않게 maxRise로 막음 (임시 값)
    public Style skirt = new() { spring = 1.7f, damping = 0.4f, gravity = 0.4f, wind = 0.5f, lift = 0.45f, inertia = 0.25f, flutter = 1.5f, maxAngle = 50f, bend = 26f, maxRise = -18f, together = 4f, narrow = 0.7f, widen = 1.35f, thickness = 0.007f, follow = 0.5f, maxSpeed = 3f, breeze = 0.5f };
    // 머리카락: 덜 출렁이게(단단하게 · 빨리 잦아들게 · 몸에 더 실려 가게) 줄인 값 (임시 값)
    public Style hairFront = new() { spring = 6f, damping = 0.9f, gravity = 0.04f, wind = 0.1f, lift = 0.09f, inertia = 0.06f, maxAngle = 8f, bend = 6f, thickness = 0.005f, follow = 0.7f };
    public Style hairSide = new() { spring = 4.4f, damping = 0.85f, gravity = 0.08f, wind = 0.28f, lift = 0.16f, inertia = 0.08f, maxAngle = 12f, bend = 9f, thickness = 0.006f, follow = 0.7f };
    public Style hairBack = new() { spring = 4.2f, damping = 0.85f, gravity = 0.08f, wind = 0.32f, lift = 0.18f, inertia = 0.08f, flutter = 0.15f, maxAngle = 14f, bend = 9f, thickness = 0.006f, follow = 0.7f };

    [Tooltip("몸이 돌 때 의상이 따라오지 못하는 비율 (0~1)")]
    public float turnInertia = 0.25f;
    [Tooltip("C의 외곽선 두께 (m). ToonLook 기본값(2 cm)이면 눈 · 장갑이 까맣게 뭉치고 얇은 천을 뚫고 나옵니다")]
    public float outlineWidth = 0.0045f;
    public bool simulate = true;
    /// <summary>슬라이딩 중: 의상이 발 높이의 바닥 아래로 내려가지 않고, 앞에서 보이는 속옷은 치마와 같은 어두운 색</summary>
    [NonSerialized] public bool sliding;
    /// <summary>전력질주 중인 정도 (0~1, CCharacterAnim이 정함): 망토를 cloak에서 cloakSprint 쪽으로 바꿈</summary>
    [NonSerialized] public float sprint;
    /// <summary>앞으로 엎드린 정도 (0~1, 지렁이 등에 매달렸을 때 ClimbPose가 정함): 망토 · 치마가 아래로 늘어지는 대신 등을 덮고 누움</summary>
    [NonSerialized] public float prone;
    /// <summary>지렁이에 매달림 (ClimbPose가 정함): 다리를 올려 디디므로 속옷은 치마와 같은 어두운 색</summary>
    [NonSerialized] public bool clinging;
    /// <summary>게임이 멈춰 있어도(timeScale 0) 실제 시간으로 흔들림 (컷신용)</summary>
    [NonSerialized] public bool useUnscaledTime;
    /// <summary>제자리에서도 부는 바람 (월드, m/s). 바람이 부는 방향으로 의상이 날림 (컷신용)</summary>
    [NonSerialized] public Vector3 breeze;
    /// <summary>제자리에서도 달릴 때처럼 펄럭이는 정도 (0~1, 컷신용)</summary>
    [NonSerialized] public float flutterBoost;
    static readonly Color Covered = new(0.2f, 0.17f, 0.17f);

    const float SoleDepth = 0.019f;   // 부츠 바닥이 모델 원점보다 아래인 만큼 (모델 단위)
    const float SubStep = 1f / 90f;
    const float CalmTime = 0.25f;     // s: 상체 방향을 이만큼 늦게 따라가 걸음의 비틀림을 거름
    const float MaxAccel = 45f;       // m/s²: 착지처럼 한 프레임에 멈출 때의 관성 상한
    const float MaxLift = 14f;        // m/s²: 위아래 바람의 상한
    const float TeleportStep = 1.5f;  // m: 한 프레임에 이보다 멀리 가면 흔들림을 새로 시작

    // 충돌체: 두 점을 잇는 굵기가 변하는 막대 (두 점이 같으면 공)
    class Capsule
    {
        public Transform boneA, boneB;
        public Vector3 localA, localB;
        public float radiusA, radiusB;
        public Vector3 a, b;       // 이번 프레임의 위치
    }

    class Joint
    {
        public Transform bone, child;
        public Quaternion restLocal, shown;
        public Vector3 restAt, shownAt;   // 뼈의 자리 (부모 기준)
        public Vector3 axis;           // 만들어 둔 모양에서 자식을 향하는 방향 (뼈 기준)
        public Vector3 pos, vel;       // 끝점: 캐릭터 위치와 골반 방향을 기준으로 한 좌표
        public Vector3 carried;        // 흔들림이 없다면 끝점이 있을 자리 (같은 좌표)
        // 이번 계산에 쓰는 값 (월드)
        public Vector3 pivot, tail, from, velocity;
        public Quaternion rest;
        public float length;
        public bool hit;
        public Vector3 restTail;       // 바인드 자세의 끝점 (모델 루트 기준)
    }

    class Group
    {
        public Style style;
        public readonly List<List<Joint>> chains = new();
        public readonly List<Capsule> capsules = new();
        public readonly List<Vector2Int> pairs = new();   // 이웃한 줄: 면이 꼬이거나 사이로 몸이 빠져나오지 않게
        public bool behindBack;                            // 등 뒤에만 있음 (망토): 몸에 닿으면 뒤 · 위로만 밀어냄
        public bool outward;                               // 몸을 두름 (치마): 몸에 닿으면 바깥쪽으로만 밀어냄
    }

    readonly List<Group> _groups = new();
    readonly List<Capsule> _capsules = new();
    Group _cape;
    readonly Style _capeMixed = new();   // cloak와 cloakSprint를 sprint만큼 섞은 값
    Group _gems;                         // 모자의 다이아 장식 (뼈 열한 개가 모자 둘레에 원으로 놓임)
    Vector3 _ringCenter, _ringAxis;      // 그 원의 중심과 회전축 (모자 뿌리 뼈 기준, 부모 좌표)
    float _spin;                         // 지금까지 돈 각도 (도)
    Transform _root, _hips, _chest;
    Vector3 _hipsForward, _chestForward, _backPoint, _backNormal;   // 뼈 기준
    Vector3 _lastPosition, _velocity, _accel;
    float _yaw, _clock;
    float _calm, _untwist;   // 걸음의 비틀림을 뺀 상체 방향 (도)
    float _floor;            // 바닥 높이 (월드). 바닥 충돌이 꺼져 있으면 -무한대
    Material _inner;         // 속옷 (실행 중의 복사본)과 원래 색
    Color _innerColor;
    bool _ready, _outlined;

    // 바인드 자세 (모델 루트 기준)
    readonly Dictionary<Transform, Matrix4x4> _bind = new();
    readonly Dictionary<string, Transform> _bones = new();
    Vector3 _left, _forward;

    void Awake()
    {
        _root = transform;
        foreach (var t in GetComponentsInChildren<Transform>(true))
            if (!t.TryGetComponent(out Renderer _)) _bones.TryAdd(t.name, t); // 메시(cloak, hat …)와 뼈의 이름이 같음
        foreach (var smr in GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            var toRoot = _root.worldToLocalMatrix * smr.transform.localToWorldMatrix;
            var bones = smr.bones;
            var poses = smr.sharedMesh.bindposes;
            for (int i = 0; i < bones.Length && i < poses.Length; i++)
                if (bones[i]) _bind.TryAdd(bones[i], toRoot * poses[i].inverse);
        }
        _hips = Bone("hips");
        _chest = Bone("spine");
        var footL = Bone("foot.L");
        var footR = Bone("foot.R");
        if (!_hips || !_chest || !footL || !footR || !_bind.ContainsKey(_hips) || !_bind.ContainsKey(_chest))
        {
            Debug.LogWarning("CCostumeSprings: 몸 뼈를 찾지 못해 의상 흔들림을 끕니다.");
            enabled = false;
            return;
        }
        _left = Vector3.ProjectOnPlane(RestPosition(footL) - RestPosition(footR), Vector3.up).normalized;
        _forward = Vector3.Cross(Vector3.up, _left);
        _hipsForward = _bind[_hips].inverse.MultiplyVector(_forward).normalized;
        _chestForward = _bind[_chest].inverse.MultiplyVector(_forward).normalized;
        _backPoint = _bind[_chest].inverse.MultiplyPoint3x4(Model(0f, 0.095f, 0.84f));
        _backNormal = _bind[_chest].inverse.MultiplyVector(-_forward).normalized;
        BuildGroups();
    }

    Transform Bone(string name) => _bones.TryGetValue(name, out var t) ? t : null;

    Vector3 RestPosition(Transform bone) => _bind.TryGetValue(bone, out var m)
        ? m.MultiplyPoint3x4(Vector3.zero)
        : _root.InverseTransformPoint(bone.position);

    // 잰 좌표(x 왼쪽, y 뒤, z 위) → 모델 루트 좌표
    Vector3 Model(float left, float back, float up) => _left * left - _forward * back + Vector3.up * up;

    // ---------------- 만들기 ----------------

    // 몸의 자리(잰 좌표)를 뼈에 붙인 충돌체
    Capsule Solid(string bone, Vector3 a, Vector3 b, float radius)
    {
        var t = Bone(bone);
        if (!t || !_bind.ContainsKey(t)) return null;
        var toBone = _bind[t].inverse;
        var c = new Capsule
        {
            boneA = t, boneB = t, radiusA = radius, radiusB = radius,
            localA = toBone.MultiplyPoint3x4(Model(a.x, a.y, a.z)),
            localB = toBone.MultiplyPoint3x4(Model(b.x, b.y, b.z)),
        };
        _capsules.Add(c);
        return c;
    }

    // 두 관절을 잇는 충돌체 (팔다리)
    Capsule Limb(string from, string to, float radiusFrom, float radiusTo)
    {
        Transform a = Bone(from), b = Bone(to);
        if (!a || !b) return null;
        var c = new Capsule { boneA = a, boneB = b, radiusA = radiusFrom, radiusB = radiusTo };
        _capsules.Add(c);
        return c;
    }

    static void Add(Group group, params Capsule[] capsules)
    {
        foreach (var c in capsules)
            if (c != null) group.capsules.Add(c);
    }

    Group NewGroup(Style style)
    {
        var group = new Group { style = style };
        _groups.Add(group);
        return group;
    }

    // first부터 첫 번째 자식을 따라 내려가는 한 줄
    void Chain(Group group, Transform first)
    {
        var chain = new List<Joint>();
        for (var t = first; t && t.childCount > 0; t = t.GetChild(0))
        {
            var child = t.GetChild(0);
            Quaternion rest = _bind.TryGetValue(t, out var own) && _bind.TryGetValue(t.parent, out var parent)
                ? Quaternion.Inverse(parent.rotation) * own.rotation
                : t.localRotation;
            Vector3 tail = _bind.TryGetValue(t, out var m)
                ? m.MultiplyPoint3x4(child.localPosition)
                : _root.InverseTransformPoint(child.position);
            chain.Add(new Joint { bone = t, child = child, restLocal = rest, shown = rest, restAt = t.localPosition, shownAt = t.localPosition,
                                  axis = child.localPosition.normalized, restTail = tail });
        }
        if (chain.Count > 0) group.chains.Add(chain);
    }

    void BuildGroups()
    {
        var head = Solid("head", new Vector3(0f, 0.01f, 1.035f), new Vector3(0f, 0.01f, 1.035f), 0.058f);
        var neck = Solid("neck", new Vector3(0f, 0.035f, 0.905f), new Vector3(0f, 0.022f, 0.975f), 0.019f);
        var shoulders = Solid("spine", new Vector3(0.075f, 0.041f, 0.885f), new Vector3(-0.075f, 0.041f, 0.885f), 0.035f);
        var upperBack = Solid("spine", new Vector3(0f, 0.01f, 0.86f), new Vector3(0f, -0.01f, 0.80f), 0.045f);
        var chest = Solid("spine", new Vector3(0.018f, 0.008f, 0.838f), new Vector3(-0.018f, 0.008f, 0.838f), 0.062f);
        var waist = Solid("spine.001", new Vector3(0f, 0.004f, 0.69f), new Vector3(0f, 0.002f, 0.77f), 0.056f);
        var pelvis = Solid("hips", new Vector3(0.028f, 0.024f, 0.615f), new Vector3(-0.028f, 0.024f, 0.615f), 0.07f);
        var thighL = Limb("tight.L", "leg.L", 0.058f, 0.044f);
        var thighR = Limb("tight.R", "leg.R", 0.058f, 0.044f);
        var shinL = Limb("leg.L", "foot.L", 0.05f, 0.032f);
        var shinR = Limb("leg.R", "foot.R", 0.05f, 0.032f);
        var armL = Limb("upper_arm.L", "fore_arm.L", 0.032f, 0.028f);
        var armR = Limb("upper_arm.R", "fore_arm.R", 0.032f, 0.028f);
        var forearmL = Limb("fore_arm.L", "hand.L", 0.038f, 0.03f);
        var forearmR = Limb("fore_arm.R", "hand.R", 0.038f, 0.03f);

        var hatRoot = Bone("hat-root");
        if (hatRoot)
        {
            var tip = NewGroup(hatTip);
            var gems = NewGroup(diamond);
            foreach (Transform t in hatRoot)
                if (t.name == "hat") Chain(tip, t);
                else if (t.name.StartsWith("diamond")) Chain(gems, t);
            PrepareSpin(gems);
        }

        var cape = _cape = NewGroup(cloak);
        cape.behindBack = true;
        var capeRoot = Bone("cloak-root");
        if (capeRoot)
        {
            // 가운데, 왼쪽, 오른쪽 순서: 가운데와 양옆이 이웃
            foreach (var name in new[] { "cloak", "cloak.L", "cloak.R" })
            {
                var t = Bone(name);
                if (t) Chain(cape, t);
            }
            if (cape.chains.Count == 3)
            {
                cape.pairs.Add(new Vector2Int(0, 1));
                cape.pairs.Add(new Vector2Int(0, 2));
            }
        }
        // 망토는 치마 뒤쪽 바깥에 놓임
        var flare = Solid("hips", new Vector3(0.045f, 0.06f, 0.532f), new Vector3(-0.045f, 0.06f, 0.532f), 0.08f);
        Add(cape, chest, waist, pelvis, flare, thighL, thighR, shinL, shinR, armL, armR, forearmL, forearmR);

        var pleats = NewGroup(skirt);
        pleats.outward = true;
        var skirtRoot = Bone("skirt-root");
        if (skirtRoot)
        {
            // 골반 둘레를 따라 순서대로 이웃끼리 묶음
            var around = new List<Transform>();
            foreach (Transform t in skirtRoot)
                if (!t.name.EndsWith("_end") && t.childCount > 0) around.Add(t);
            float Angle(Transform t)
            {
                Vector3 p = RestPosition(t);
                return Mathf.Atan2(Vector3.Dot(p, _left), Vector3.Dot(p, _forward));
            }
            around.Sort((x, y) => Angle(x).CompareTo(Angle(y)));
            foreach (var t in around) Chain(pleats, t);
            for (int i = 0; i < pleats.chains.Count; i++)
                pleats.pairs.Add(new Vector2Int(i, (i + 1) % pleats.chains.Count));
        }
        // 치마는 허리에 붙어 있어 몸보다 조금 가늘게 잡아야 부풀지 않음
        Add(pleats, Solid("hips", new Vector3(0.028f, 0.022f, 0.612f), new Vector3(-0.028f, 0.022f, 0.612f), 0.062f),
            Limb("tight.L", "leg.L", 0.048f, 0.041f), Limb("tight.R", "leg.R", 0.048f, 0.041f));

        var front = NewGroup(hairFront);
        var sides = NewGroup(hairSide);
        var back = NewGroup(hairBack);
        var hair = Bone("hair");
        if (hair)
            foreach (Transform t in hair)
                if (t.name.StartsWith("hair-front")) Chain(front, t);
                else if (t.name.StartsWith("hair-side")) Chain(sides, t);
                else if (t.name.StartsWith("hair-back")) Chain(back, t);
                // hair-babo(바보털)는 모자 안에 있어 움직이지 않음
        Add(front, head);
        Add(sides, head, neck, shoulders);
        Add(back, head, neck, upperBack);
    }

    // 다이아 장식 뼈 이름의 순서: diamond, diamond.001, … (모자 둘레를 한 방향으로 이웃끼리 늘어섬)
    static int GemOrder(Transform bone)
    {
        int dot = bone.name.IndexOf('.');
        return dot < 0 ? 0 : int.TryParse(bone.name.Substring(dot + 1), out int n) ? n : int.MaxValue;
    }

    // 다이아 장식은 모자 둘레의 한 원 위에 같은 각도로 놓여 있음: 그 원의 중심과 축을 찾아 둠
    void PrepareSpin(Group gems)
    {
        var chains = gems.chains;
        if (chains.Count < 3) return;
        chains.Sort((a, b) => GemOrder(a[0].bone).CompareTo(GemOrder(b[0].bone)));
        Vector3 center = Vector3.zero;
        foreach (var chain in chains) center += chain[0].restAt;
        center /= chains.Count;
        Vector3 axis = Vector3.zero;
        for (int i = 0; i < chains.Count; i++)
            axis += Vector3.Cross(chains[i][0].restAt - center, chains[(i + 1) % chains.Count][0].restAt - center);
        if (axis.sqrMagnitude < 1e-12f) return;
        axis.Normalize();
        Transform parent = chains[0][0].bone.parent;
        float up = _bind.TryGetValue(parent, out var m) ? m.MultiplyVector(axis).y : parent.TransformDirection(axis).y;
        if (up < 0f) axis = -axis; // 위를 향하게: gemSpin이 양수면 위에서 볼 때 늘 같은 쪽으로 돕니다
        _gems = gems;
        _ringCenter = center;
        _ringAxis = axis;
    }

    void Spin(float dt)
    {
        if (_gems == null) return;
        _spin = Mathf.Repeat(_spin + gemSpin * dt, 360f);
        Quaternion turn = Quaternion.AngleAxis(_spin, _ringAxis);
        foreach (var chain in _gems.chains)
        {
            Transform bone = chain[0].bone;
            bone.localPosition = _ringCenter + turn * (bone.localPosition - _ringCenter);
            bone.localRotation = turn * bone.localRotation;
        }
    }

    // ---------------- 움직이기 ----------------

    // 뼈가 향한 쪽의 수평 방향. 엎드리면 앞이 땅을 보므로 머리 쪽(뼈의 위)으로 앎
    Vector3 Flat(Transform bone, Vector3 forwardInBone)
    {
        Vector3 f = bone.TransformDirection(forwardInBone);
        if (prone > 0f)
        {
            Vector3 up = bone.TransformDirection(_bind[bone].inverse.MultiplyVector(Vector3.up)).normalized;
            f = Vector3.Slerp(f, f * up.y - up * f.y, prone);
        }
        return Vector3.ProjectOnPlane(f, Vector3.up);
    }

    Quaternion Heading()
    {
        Vector3 f = Flat(_hips, _hipsForward);
        if (f.sqrMagnitude > 0.04f) _yaw = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
        return Quaternion.Euler(0f, _yaw, 0f);
    }

    float ChestYaw()
    {
        Vector3 f = Flat(_chest, _chestForward);
        return f.sqrMagnitude > 0.04f ? Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg : _calm;
    }

    /// <summary>흔들림 없이 지금 자세에서 새로 시작합니다 (순간 이동 · 다시 켜기).</summary>
    public void ResetSprings()
    {
        var heading = Quaternion.Inverse(Heading());
        Vector3 origin = _root.position;
        foreach (var group in _groups)
            foreach (var chain in group.chains)
            {
                foreach (var j in chain)
                {
                    j.bone.localPosition = j.restAt;
                    j.bone.localRotation = j.restLocal;
                }
                foreach (var j in chain)
                {
                    j.shown = j.restLocal;
                    j.shownAt = j.restAt;
                    j.pos = j.carried = heading * (j.child.position - origin);
                    j.vel = Vector3.zero;
                }
            }
        _lastPosition = origin;
        _velocity = _accel = Vector3.zero;
        _calm = ChestYaw();
        _untwist = 0f;
        _ready = true;
    }

    void OnEnable() => _ready = false;

    // 얼굴(C-head 텍스처)에서 외곽선을 뺄 부분: 흰 곳 = 외곽선 없음 (Resources/FaceOutlineMask.png)
    static Texture2D _faceMask;

    // 눈 · 이와 다이아 장식(테두리가 그려져 있음)은 외곽선 없이, 나머지는 얇게. 얼굴은 마스크로 외곽선을 뺌
    void Outline()
    {
        _outlined = true;
        if (!_faceMask) _faceMask = Resources.Load<Texture2D>("FaceOutlineMask");
        foreach (var r in GetComponentsInChildren<Renderer>())
        {
            float width = r.name is "eye" or "eyeline" or "teeth" or "diamond" ? 0f : outlineWidth;
            foreach (var m in r.materials)
            {
                if (m.HasProperty("_OutlineWidth")) m.SetFloat("_OutlineWidth", width);
                if (_faceMask && m.HasProperty("_OutlineMask") && m.HasProperty("_BaseMap")
                    && m.GetTexture("_BaseMap") is { } tex && tex.name == "C-head")
                    m.SetTexture("_OutlineMask", _faceMask);
            }
            if (r.name == "underwear" && r.material.HasProperty("_BaseColor"))
            {
                _inner = r.material;
                _innerColor = _inner.GetColor("_BaseColor");
            }
        }
    }

    void LateUpdate()
    {
        if (!_outlined) Outline(); // ToonLook이 Start에서 셰이더를 씌운 뒤
        if (_inner) _inner.SetColor("_BaseColor", sliding || clinging ? Covered : _innerColor);
        if (!simulate)
        {
            foreach (var group in _groups)
                foreach (var chain in group.chains)
                    foreach (var j in chain)
                    {
                        j.bone.localPosition = j.restAt;
                        j.bone.localRotation = j.restLocal;
                    }
            Spin(Time.deltaTime); // 다이아 장식은 고정해 둔 모양에서도 계속 돕니다
            _ready = false;
            return;
        }
        float dt = Mathf.Min(useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime, 1f / 20f);
        if (!_ready || (_root.position - _lastPosition).magnitude > TeleportStep) ResetSprings();
        if (dt <= 0f) // 일시정지: Animator가 되돌려 놓은 뼈를 보이던 모양으로
        {
            foreach (var group in _groups)
                foreach (var chain in group.chains)
                    foreach (var j in chain)
                    {
                        j.bone.localPosition = j.shownAt;
                        j.bone.localRotation = j.shown;
                    }
            return;
        }

        // 캐릭터의 속도와 가속
        Vector3 origin = _root.position;
        Vector3 moved = (origin - _lastPosition) / dt;
        _lastPosition = origin;
        Vector3 velocity = Vector3.Lerp(_velocity, moved, 1f - Mathf.Exp(-dt / 0.05f));
        _accel = Vector3.ClampMagnitude((velocity - _velocity) / dt, MaxAccel);
        _velocity = velocity;

        // 몸이 도는 만큼 의상은 조금 늦게 따라옴
        float before = _yaw;
        Quaternion heading = Heading();
        float turned = Mathf.Clamp(Mathf.DeltaAngle(before, _yaw), -20f, 20f);
        Quaternion lag = Quaternion.Euler(0f, -turned * turnInertia, 0f);

        // 걸음마다의 상체 비틀림: 천천히 따라가는 방향과의 차이 (급반전처럼 크게 돌 때는 따라감)
        float chestYaw = ChestYaw();
        _calm = Mathf.LerpAngle(_calm, chestYaw, 1f - Mathf.Exp(-dt / CalmTime));
        _untwist = Mathf.Clamp(Mathf.DeltaAngle(chestYaw, _calm), -35f, 35f);
        _untwist *= 1f - prone; // 엎드린 몸에서는 위쪽 축으로 돌리면 망토가 등에서 옆으로 밀려남
        _calm = chestYaw + _untwist;

        float scale = _root.lossyScale.y;
        _floor = sliding ? origin.y - SoleDepth * scale : float.NegativeInfinity;
        foreach (var c in _capsules)
        {
            c.a = c.boneA == c.boneB ? c.boneA.TransformPoint(c.localA) : c.boneA.position;
            c.b = c.boneA == c.boneB ? c.boneB.TransformPoint(c.localB) : c.boneB.position;
        }
        Vector3 back = _chest.TransformDirection(_backNormal);
        Vector3 backAt = _chest.TransformPoint(_backPoint);

        foreach (var group in _groups)
            foreach (var chain in group.chains)
                foreach (var j in chain)
                {
                    j.bone.localRotation = j.restLocal;
                    if (group == _gems) j.bone.localPosition = j.restAt; // 지난 프레임에 돌려 둔 자리를 되돌림
                    j.pos = lag * j.pos;
                    j.vel = lag * j.vel;
                }

        if (_cape != null) _cape.style = sprint > 0f || prone > 0f ? CapeFor(sprint) : cloak;

        // 걸음의 들썩임 · 몸의 젖힘으로 만든 모양이 옮겨 간 만큼, 끝점도 함께 옮김 (남는 몫만 흔들림이 됨)
        Quaternion intoBody = Quaternion.Inverse(heading);
        foreach (var group in _groups)
            foreach (var chain in group.chains)
            {
                if (group.style.steady > 0f)
                    chain[0].bone.rotation = Quaternion.AngleAxis(_untwist * group.style.steady, Vector3.up) * chain[0].bone.rotation;
                foreach (var j in chain)
                {
                    Vector3 now = intoBody * (j.child.position - origin);
                    j.pos += Vector3.ClampMagnitude(now - j.carried, 0.3f) * group.style.follow;
                    j.carried = now;
                }
            }

        int steps = Mathf.Clamp(Mathf.CeilToInt(dt / SubStep - 0.01f), 1, 5);
        float h = dt / steps;
        for (int step = 0; step < steps; step++)
        {
            _clock += h;
            foreach (var group in _groups)
                Step(group, h, origin, heading, scale, back, backAt);
        }

        Spin(dt); // 흔들림을 계산한 뒤에 돌려야, 일시정지 때 돌아간 모양 그대로 멈춤

        foreach (var group in _groups)
            foreach (var chain in group.chains)
                foreach (var j in chain)
                {
                    j.shown = j.bone.localRotation;
                    j.shownAt = j.bone.localPosition;
                }
    }

    Style CapeFor(float t)
    {
        Style a = cloak, b = cloakSprint, m = _capeMixed;
        float Mix(float x, float y) => Mathf.Lerp(x, y, t);
        m.spring = Mix(a.spring, b.spring); m.damping = Mix(a.damping, b.damping); m.gravity = Mix(a.gravity, b.gravity);
        m.wind = Mix(a.wind, b.wind); m.lift = Mix(a.lift, b.lift); m.inertia = Mix(a.inertia, b.inertia);
        m.flutter = Mix(a.flutter, b.flutter); m.maxAngle = Mix(a.maxAngle, b.maxAngle); m.bend = Mix(a.bend, b.bend);
        m.maxRise = Mix(a.maxRise, b.maxRise); m.together = Mix(a.together, b.together); m.narrow = Mix(a.narrow, b.narrow);
        m.widen = Mix(a.widen, b.widen); m.thickness = Mix(a.thickness, b.thickness); m.steady = Mix(a.steady, b.steady);
        m.sideSpring = Mix(a.sideSpring, b.sideSpring); m.sideDamping = Mix(a.sideDamping, b.sideDamping);
        m.follow = Mix(a.follow, b.follow); m.maxSpeed = Mix(a.maxSpeed, b.maxSpeed); m.breeze = Mix(a.breeze, b.breeze);
        // 엎드리면 망토가 옆으로 흘러내리거나 바람에 뜨지 않고 등에 붙어 있게. 치마가 비치지 않게 조금 더 띄움
        m.spring *= 1f + 1.5f * prone; m.sideSpring *= 1f + 1.5f * prone; m.gravity *= 1f - 0.6f * prone; m.wind *= 1f - 0.8f * prone;
        m.thickness += 0.014f * prone; m.follow = Mathf.Lerp(m.follow, 1f, prone); m.maxSpeed += 3f * prone; m.maxAngle = Mathf.Lerp(m.maxAngle, 35f, prone);
        return m;
    }

    void Step(Group group, float h, Vector3 origin, Quaternion heading, float scale, Vector3 back, Vector3 backAt)
    {
        var s = group.style;
        float stiffness = Mathf.Pow(2f * Mathf.PI * s.spring, 2f);
        float keep = Mathf.Exp(-4f * Mathf.PI * s.spring * s.damping * h);
        Vector3 ground = new Vector3(_velocity.x, 0f, _velocity.z);
        float running = Mathf.Max(Mathf.Clamp01(ground.magnitude / 5f), flutterBoost);
        Vector3 push = Vector3.down * (9.81f * s.gravity)
                       - ground * s.wind
                       + breeze * s.wind
                       + Vector3.up * Mathf.Clamp(-_velocity.y * s.lift, -MaxLift, MaxLift)
                       - _accel * s.inertia;
        Quaternion toLocal = Quaternion.Inverse(heading);
        Vector3 rear = heading * Vector3.back;
        Vector3 side = Quaternion.Euler(0f, _calm, 0f) * Vector3.right;
        float sideStiffness = Mathf.Pow(2f * Mathf.PI * s.sideSpring, 2f);
        float sideKeep = Mathf.Exp(-s.sideDamping * h);
        // 빠르게 떨어질 때는 망토가 위로 부풀 수 있게 상한을 풂
        float rise = Mathf.Min(90f, s.maxRise + Mathf.Clamp01((-_velocity.y - 2f) / 8f) * 40f);
        if (prone > 0f && (group.behindBack || group.outward)) rise = Mathf.Lerp(rise, group.behindBack ? 40f : 5f, prone); // 누운 몸을 덮으려면 수평으로도 놓여야 함

        int levels = 0;
        foreach (var chain in group.chains) levels = Mathf.Max(levels, chain.Count);
        float together = 1f - Mathf.Exp(-s.together * h);
        for (int level = 0; level < levels; level++)
        {
            // 한 마디씩: 힘 → 길이 · 각도 · 충돌
            for (int c = 0; c < group.chains.Count; c++)
            {
                var chain = group.chains[c];
                if (level >= chain.Count) continue;
                var j = chain[level];
                j.bone.localRotation = j.restLocal;      // 앞 마디를 따른 만든 모양에서 시작
                if (level == 0 && s.steady > 0f)
                    j.bone.rotation = Quaternion.AngleAxis(_untwist * s.steady, Vector3.up) * j.bone.rotation;
                if (level == 0 && group.outward) StepAside(group, j, scale, rear);
                j.rest = j.bone.rotation;
                j.pivot = j.bone.position;
                j.length = Vector3.Distance(j.pivot, j.child.position);
                Vector3 aim = j.rest * j.axis;
                j.from = origin + heading * j.pos;

                Vector3 force = push + (j.pivot + aim * j.length - j.from) * stiffness;
                if (s.flutter > 0f)
                {
                    // 끝으로 갈수록 늦게 따라 흔들리는 물결. 서 있을 때는 아주 약한 바람
                    float wave = running * Mathf.Sin(_clock * 13f - level * 1.5f - c * 0.9f)
                                 + 0.06f * Mathf.Sin(_clock * 1.7f - level * 0.8f - c * 0.5f);
                    force += (Vector3.up + heading * Vector3.right * 0.35f) * (wave * s.flutter);
                }
                if (s.breeze > 0f)
                {
                    // 서 있어도 느리게 좌우 · 위아래로 부는 바람. 끝으로 갈수록 늦게 따라 흔들림
                    force += (heading * Vector3.right * Mathf.Sin(_clock * 3.1f - level * 0.9f - c * 0.6f)
                              + Vector3.up * (0.6f * Mathf.Sin(_clock * 2.3f + 0.8f - level * 0.7f))) * s.breeze;
                }
                if (sideStiffness > 0f)
                    force += side * (Vector3.Dot(j.pivot + aim * j.length - j.from, side) * sideStiffness);
                j.velocity = (heading * j.vel + force * h) * keep;
                if (sideKeep < 1f) j.velocity -= side * (Vector3.Dot(j.velocity, side) * (1f - sideKeep));
                if (s.maxSpeed > 0f) j.velocity = Vector3.ClampMagnitude(j.velocity, s.maxSpeed);
                j.tail = j.from + j.velocity * h;
                Vector3 to = Limit(aim, j.tail - j.pivot, level == 0 ? s.maxAngle : s.bend);
                if (s.maxRise < 90f) to = Below(to, rise, rear);
                j.tail = j.pivot + to * j.length;
                j.hit = false;
                Collide(group, j, scale, back, backAt, Side(group, j.pivot, rear));
            }
            foreach (var pair in group.pairs)
            {
                if (level >= group.chains[pair.x].Count || level >= group.chains[pair.y].Count) continue;
                Joint x = group.chains[pair.x][level], y = group.chains[pair.y][level];
                // 이웃한 줄은 비슷하게 휨: 면이 접혀 겹치지 않음
                if (together > 0f)
                {
                    Vector3 bendX = x.tail - (x.pivot + x.rest * x.axis * x.length);
                    Vector3 bendY = y.tail - (y.pivot + y.rest * y.axis * y.length);
                    Vector3 share = (bendY - bendX) * (0.5f * together);
                    x.tail = x.pivot + (x.tail + share - x.pivot).normalized * x.length;
                    y.tail = y.pivot + (y.tail - share - y.pivot).normalized * y.length;
                }
                // 이웃한 줄은 만든 폭에 가깝게: 꼬이거나 벌어지지 않음
                float width = Vector3.Distance(x.restTail, y.restTail) * scale;
                Vector3 across = y.tail - x.tail;
                float now = across.magnitude;
                float want = Mathf.Clamp(now, width * s.narrow, width * s.widen);
                if (now > 1e-5f && !Mathf.Approximately(now, want))
                {
                    Vector3 fix = across * (0.5f * (now - want) / now);
                    x.tail = x.pivot + (x.tail + fix - x.pivot).normalized * x.length;
                    y.tail = y.pivot + (y.tail - fix - y.pivot).normalized * y.length;
                }
                // 두 줄 사이의 면도 몸 밖에: 면 위의 몇 점을 보고, 파고들면 두 줄을 함께 밀어냄
                int across2 = group.behindBack ? 4 : 2;
                Vector3 between = Side(group, (x.pivot + y.pivot) * 0.5f, rear);
                for (int i = 1; i <= across2; i++)
                    for (int k = group.behindBack ? 1 : 2; k <= 4; k++)
                    {
                        float u = i / (across2 + 1f), t = k * 0.25f;
                        Vector3 on = Vector3.Lerp(Vector3.Lerp(x.pivot, x.tail, t), Vector3.Lerp(y.pivot, y.tail, t), u);
                        Vector3 free = (Out(group, on, scale, back, backAt, between) - on) / Mathf.Max(t, 0.5f);
                        if (free.sqrMagnitude < 1e-10f) continue;
                        x.tail = x.pivot + (x.tail + free * Mathf.Min(1f, 2f * (1f - u)) - x.pivot).normalized * x.length;
                        y.tail = y.pivot + (y.tail + free * Mathf.Min(1f, 2f * u) - y.pivot).normalized * y.length;
                        x.hit = y.hit = true;
                    }
            }
            foreach (var chain in group.chains)
            {
                if (level >= chain.Count) continue;
                var j = chain[level];
                if (j.tail.y < _floor + s.thickness * scale) KeepUp(j, _floor + s.thickness * scale, rear);
                Vector3 v = (j.tail - j.from) / h;
                if (j.hit) v *= 0.55f;                   // 부딪친 뒤 튀지 않게
                j.vel = toLocal * v;
                j.pos = toLocal * (j.tail - origin);
                j.bone.rotation = Quaternion.FromToRotation(j.rest * j.axis, j.tail - j.pivot) * j.rest;
            }
        }
    }

    // 마디의 길이는 지키면서 끝점을 height 높이까지 올림 (바닥에 닿은 천은 바닥을 따라 누움)
    static void KeepUp(Joint j, float height, Vector3 rear)
    {
        float up = Mathf.Clamp(height - j.pivot.y, -j.length, j.length);
        Vector3 flat = new Vector3(j.tail.x - j.pivot.x, 0f, j.tail.z - j.pivot.z);
        flat = flat.sqrMagnitude > 1e-8f ? flat.normalized : rear;
        j.tail = j.pivot + flat * Mathf.Sqrt(j.length * j.length - up * up) + Vector3.up * up;
        j.hit = true;
    }

    // 만든 방향에서 maxAngle 안으로
    static Vector3 Limit(Vector3 aim, Vector3 to, float maxAngle)
    {
        to.Normalize();
        float angle = Vector3.Angle(aim, to);
        return angle <= maxAngle ? to : Vector3.Slerp(aim, to, maxAngle / angle).normalized;
    }

    // 수평보다 rise도 넘게 위로 향하지 않게
    static Vector3 Below(Vector3 to, float rise, Vector3 rear)
    {
        float limit = Mathf.Sin(rise * Mathf.Deg2Rad);
        if (to.y <= limit) return to;
        Vector3 flat = new Vector3(to.x, 0f, to.z);
        flat = flat.sqrMagnitude > 1e-6f ? flat.normalized : rear;
        return flat * Mathf.Cos(rise * Mathf.Deg2Rad) + Vector3.up * limit;
    }

    // 팔다리가 막을 때 비켜설 쪽. 0이면 가장 가까운 바깥
    Vector3 Side(Group group, Vector3 at, Vector3 rear)
    {
        if (group.behindBack) return rear + Vector3.up * 0.8f; // 선 다리는 뒤로, 뒤로 뻗은 팔은 위로 걸침
        if (!group.outward) return Vector3.zero;
        Vector3 away = Vector3.ProjectOnPlane(at - _hips.position, _hips.up);
        return away.sqrMagnitude > 1e-6f ? away.normalized : Vector3.zero;
    }

    // 무릎을 높이 들면 치마 줄의 뿌리가 허벅지 안으로 들어감: 그만큼 뿌리를 바깥 위로 비켜 줌
    void StepAside(Group group, Joint j, float scale, Vector3 rear)
    {
        j.bone.localPosition = j.restAt;
        Vector3 at = j.bone.position, free = at;
        foreach (var c in group.capsules)
        {
            if (c.boneA == c.boneB) continue; // 팔다리만
            Vector3 ab = c.b - c.a;
            float t = Mathf.Clamp01(Vector3.Dot(free - c.a, ab) / Mathf.Max(1e-8f, ab.sqrMagnitude));
            Vector3 d = free - (c.a + ab * t);
            float min = (Mathf.Lerp(c.radiusA, c.radiusB, t) + group.style.thickness) * scale;
            if (d.sqrMagnitude >= min * min) continue;
            Vector3 side = Side(group, at, rear) + Vector3.up * 0.7f;
            side -= ab * (Vector3.Dot(side, ab) / Mathf.Max(1e-8f, ab.sqrMagnitude));
            if (side.sqrMagnitude < 1e-6f) continue;
            side.Normalize();
            float along = Vector3.Dot(d, side);
            free += side * (Mathf.Sqrt(Mathf.Max(0f, along * along - d.sqrMagnitude + min * min)) - along);
        }
        j.bone.position = at + Vector3.ClampMagnitude(free - at, 0.045f * scale);
    }

    // 마디의 끝점과 가운데를 몸 밖으로
    void Collide(Group group, Joint j, float scale, Vector3 back, Vector3 backAt, Vector3 prefer)
    {
        Vector3 mid = (j.pivot + j.tail) * 0.5f;
        Vector3 midOut = Out(group, mid, scale, back, backAt, prefer) - mid;
        if (midOut.sqrMagnitude > 1e-10f)
        {
            j.tail = j.pivot + (j.tail + midOut * 2f - j.pivot).normalized * j.length;
            j.hit = true;
        }
        Vector3 free = Out(group, j.tail, scale, back, backAt, prefer);
        if ((free - j.tail).sqrMagnitude > 1e-10f)
        {
            j.tail = j.pivot + (free - j.pivot).normalized * j.length;
            j.hit = true;
        }
    }

    // 점을 충돌체(와 망토의 등 평면) 밖으로 밀어낸 위치
    static Vector3 Out(Group group, Vector3 p, float scale, Vector3 back, Vector3 backAt, Vector3 prefer)
    {
        float thickness = group.style.thickness * scale;
        if (group.behindBack)
        {
            float depth = Vector3.Dot(p - backAt, back);
            if (depth < 0f) p -= back * depth;
        }
        foreach (var c in group.capsules)
        {
            Vector3 ab = c.b - c.a;
            float length = ab.sqrMagnitude;
            float t = length < 1e-10f ? 0f : Mathf.Clamp01(Vector3.Dot(p - c.a, ab) / length);
            Vector3 q = c.a + ab * t;
            float min = Mathf.Lerp(c.radiusA, c.radiusB, t) * scale + thickness;
            Vector3 d = p - q;
            float distance = d.sqrMagnitude;
            if (distance >= min * min) continue;
            if (prefer != Vector3.zero)
            {
                // 늘 같은 쪽으로 비켜서 팔다리를 감아 돌거나 안으로 말려 들지 않게
                Vector3 side = prefer;
                // 치마: 허벅지가 앞으로 들릴수록 옆으로 갈라지지 않고 위에 걸침
                if (group.outward && c.boneA != c.boneB && length > 1e-10f)
                    side += Vector3.up * (2f * Mathf.Clamp01(1f + ab.y / Mathf.Sqrt(length)));
                if (length > 1e-10f) side -= ab * (Vector3.Dot(side, ab) / length);
                if (side.sqrMagnitude > 1e-6f)
                {
                    side.Normalize();
                    float along = Vector3.Dot(d, side);
                    p += side * (Mathf.Sqrt(Mathf.Max(0f, along * along - distance + min * min)) - along);
                    continue;
                }
            }
            p = q + (distance > 1e-12f ? d / Mathf.Sqrt(distance) : back) * min;
        }
        return p;
    }
}
