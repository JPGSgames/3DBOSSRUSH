using UnityEngine;

/// <summary>
/// 조준 걸음: 우클릭으로 조준한 채 걸을 때의 걷는 자세를 코드로 만듭니다(달리기 클립을 느리게 틀지 않음).
/// 몸과 다리는 평소처럼 가는 방향을 보고 걷고, 고개와 총 든 팔만 조준점을 향합니다(뒤에 실행되는 GunFirePose가 맞춤).
/// 다리는 보통 걷기의 순서를 따릅니다: 거의 편 앞다리의 뒤꿈치로 딛고 → 다리를 세워 몸을 넘기고 → 발끝으로 밀고 →
/// 무릎을 접어 앞으로 가져옴. 왼팔은 늘어뜨린 채 걸음에 맞춰 아주 조금만 앞뒤로 흔듭니다.
/// - 걸음은 시계가 아니라 실제로 이동한 거리로 진행하므로 디딘 발이 거의 미끄러지지 않습니다(animationSpeed로 조금 늦춤).
/// - 달리기와 조준 걸음 사이를 오갈 때는 발 순서를 이어받고, 바뀌는 순간의 자세 차이를 서서히 없애 부드럽게 잇습니다.
/// - 달릴 때는 달리기 클립을 그대로 두고, 두 발만 몸 가운데로 모아 앞에서 봐도 걸음과 같은 모양이 되게 합니다(GatherLegs).
/// 밑그림은 Idle 클립(CCharacterAnim)입니다.
/// CCharacterAnim이 Start에서 자동으로 붙이므로 씬을 고칠 필요가 없습니다. 수치는 모두 임시 값입니다.
/// </summary>
[DefaultExecutionOrder(55)] // CCharacterAnim(50) 뒤, GunFirePose(60) 앞
public class AimWalkPose : MonoBehaviour
{
    [Header("걸음 (임시 값, 길이는 m)")]
    [Tooltip("느리게 걸을 때와 빠르게 걸을 때의 한 주기(두 걸음) 길이")]
    public float slowStride = 0.7f;
    public float fastStride = 1.52f;
    [Tooltip("fastStride가 되는 속도 (m/s)")]
    public float fastSpeed = 2f;
    [Tooltip("걷는 애니메이션의 빠르기. 1이면 이동 거리에 딱 맞음. 작을수록 느긋하지만 디딘 발이 조금 미끄러짐 (이동 속도는 안 바뀜)")]
    [Range(0.7f, 1.2f)] public float animationSpeed = 0.86f;
    [Tooltip("1초에 도는 걸음 주기의 한계. 달리다 들어와 아직 빠를 때 발을 종종거리지 않게 함")]
    public float maxCadence = 2.1f;
    [Tooltip("한 발이 땅에 붙어 있는 시간의 비율. 0.5보다 크면 두 발이 함께 닿는 순간이 있음")]
    [Range(0.5f, 0.75f)] public float plant = 0.54f;
    [Tooltip("딛는 자리를 몸 뒤쪽으로 옮기는 거리. 클수록 앞발이 몸 가까이에 닿고 뒤로 더 밂")]
    public float footBack = 0.085f;
    [Tooltip("앞으로 옮기는 발을 바닥에서 더 드는 높이")]
    public float lift = 0.065f;
    [Tooltip("발을 디딜 때 몸 가운데로 모으는 비율. 1이면 서 있을 때 너비 그대로, 0이면 한 줄로 딛음")]
    [Range(0f, 1f)] public float narrow = 0.05f;
    [Tooltip("앞으로 옮기는 발이 디딘 다리를 비켜 가느라 바깥으로 도는 비율")]
    [Range(0f, 1f)] public float passOut = 0.6f;

    [Header("자세 (임시 값)")]
    [Tooltip("몸을 낮추는 높이 (m). 크면 무릎을 굽힌 채 걸음")]
    public float crouch = 0.031f;
    [Tooltip("걸음마다 몸이 오르내리는 폭 (m). 두 발이 벌어질 때 낮고, 한 다리로 설 때 높음")]
    public float bob = 0.022f;
    [Tooltip("디딘 발 쪽으로 몸이 쏠리는 폭 (m)")]
    public float sway = 0.034f;
    [Tooltip("디딘 다리 쪽 골반이 올라가고 반대쪽이 내려가는 각도 (도)")]
    public float hipDrop = 3.5f;
    [Tooltip("상체를 앞으로 숙이는 각도 (도)")]
    public float lean = 2f;
    [Tooltip("걸음에 맞춰 왼팔이 앞뒤로 흔들리는 각도 (도)")]
    public float armSwing = 8f;

    [Header("이어지는 시간 (초, 임시 값)")]
    [Tooltip("조준 걸음으로 들어갈 때")]
    public float enterTime = 0.25f;
    [Tooltip("조준을 풀고 그대로 달려 나갈 때")]
    public float toRunTime = 0.45f;
    [Tooltip("멈춰 설 때")]
    public float stopTime = 0.22f;

    [Header("달릴 때 다리 모으기 (임시 값)")]
    [Tooltip("달릴 때 발을 몸 가운데로 모으는 비율. 1이면 클립 그대로, 0이면 한 줄로 딛음")]
    [Range(0f, 1f)] public float runNarrow = 0.12f;
    [Tooltip("두 다리가 엇갈릴 때, 앞으로 옮기는 발이 바깥으로 비켜 가는 비율")]
    [Range(0f, 1f)] public float runPassOut = 0.7f;
    [Tooltip("이 속도(m/s)부터 모으기 시작해, 다음 속도에서 다 모음")]
    public float gatherFrom = 1f, gatherFull = 3.5f;

    /// <summary>조준 걸음을 걸을지. 카메라의 줌은 프레임 중간에 바뀌므로, 동작을 고르는 CCharacterAnim이 정한 값을 그대로 써야
    /// 자세와 클립이 같은 프레임에 바뀜</summary>
    [System.NonSerialized] public bool aimWalking;

    /// <summary>조준 걸음의 주기 위치. 달리기 클립과 같은 기준 (0 왼발이 닿음, 0.5 오른발이 닿음)</summary>
    public float Phase => _phase;

    /// <summary>달리던 중에 조준 걸음으로 들어감: 달리기 주기의 이 지점에서 걸음을 이어 감 (CCharacterAnim이 부름)</summary>
    public void EnterFrom(float runPhase) => _enterPhase = Mathf.Repeat(runPhase, 1f);

    class Leg
    {
        public Transform thigh, shin, foot, toe;
        public Transform[] toes;
        public Quaternion footRest;      // 바닥을 평평하게 디딘 발의 방향 (몸 기준)
        public float side, ankle, ball;  // 옆으로 벌린 거리, 발목 높이, 발목에서 앞꿈치까지 (m)
    }

    SimplePlayerMover _mover;
    CharacterController _body;
    Transform _hips, _waist, _upperArm, _foreArm;
    readonly Leg[] _legs = new Leg[2];
    Transform[] _bones;
    Quaternion[] _shown, _gap;    // 지난 프레임에 보인 자세, 바뀌는 순간의 자세 차이
    Vector3 _hipsShown, _hipsGap;
    float _blendAge, _blendTime;
    float _phase, _speed, _enterPhase = -1f;
    bool _measured, _walking;
    float _gather;               // 달릴 때 다리를 모은 정도 (0~1)
    Vector3 _modelRight;         // 모델 기준의 오른쪽 (방향을 틀며 기울어도 몸을 따라가게)

    void Start()
    {
        _mover = GetComponentInParent<SimplePlayerMover>();
        _body = GetComponentInParent<CharacterController>();
        var bones = new System.Collections.Generic.Dictionary<string, Transform>();
        foreach (var t in GetComponentsInChildren<Transform>(true))
            if (t.GetComponent<Renderer>() == null) bones[t.name] = t; // 메시와 이름이 같은 뼈가 있음
        string[] need =
        {
            "hips", "spine.001", "upper_arm.L", "fore_arm.L",
            "tight.L", "leg.L", "foot.L", "toe.L", "tight.R", "leg.R", "foot.R", "toe.R"
        };
        if (_mover == null || _body == null || !System.Array.TrueForAll(need, bones.ContainsKey))
        {
            Debug.LogWarning("AimWalkPose: 다리나 왼팔 뼈를 찾지 못해 조준 걸음을 쓰지 않습니다.");
            enabled = false;
            return;
        }
        _hips = bones["hips"];
        _waist = bones["spine.001"];
        _upperArm = bones["upper_arm.L"];
        _foreArm = bones["fore_arm.L"];

        string[] sides = { ".L", ".R" };
        var all = new System.Collections.Generic.List<Transform> { _hips, _waist };
        // 나머지 상체도 달리기 ↔ 조준 사이에서 이어지게 함 (부모가 먼저)
        foreach (var name in new[] { "spine", "neck", "head", "shoulder.L", "upper_arm.L", "fore_arm.L", "hand.L",
                     "shoulder.R", "upper_arm.R", "fore_arm.R", "hand.R" })
            if (bones.TryGetValue(name, out var bone)) all.Add(bone);
        for (int i = 0; i < 2; i++)
        {
            var leg = new Leg { thigh = bones["tight" + sides[i]], shin = bones["leg" + sides[i]], foot = bones["foot" + sides[i]] };
            var toes = new System.Collections.Generic.List<Transform>();
            foreach (Transform t in leg.foot) if (t.name.StartsWith("toe")) toes.Add(t);
            leg.toes = toes.ToArray();
            leg.toe = bones["toe" + sides[i]];
            _legs[i] = leg;
            all.Add(leg.thigh);
            all.Add(leg.shin);
            all.Add(leg.foot);
            all.AddRange(toes);
        }
        _bones = all.ToArray();
        _shown = new Quaternion[_bones.Length];
        _gap = new Quaternion[_bones.Length];
    }

    // 첫 프레임은 두 발로 선 대기 자세: 바닥을 평평하게 디딘 발의 방향과 높이를 재 둠 (원래 모델 자세는 한 발을 들고 있어 못 씀)
    void Measure()
    {
        Quaternion inverse = Quaternion.Inverse(_mover.transform.rotation);
        float apart = Mathf.Abs(Vector3.Dot(inverse * (_legs[1].foot.position - _legs[0].foot.position), Vector3.right));
        for (int i = 0; i < 2; i++)
        {
            var leg = _legs[i];
            leg.footRest = inverse * leg.foot.rotation;
            leg.side = (i == 0 ? -0.5f : 0.5f) * apart;
            leg.ankle = leg.foot.position.y - transform.position.y;
            Vector3 toToe = leg.toe.position - leg.foot.position;
            toToe.y = 0f;
            leg.ball = toToe.magnitude;
        }
        _modelRight = Quaternion.Inverse(transform.rotation) * _mover.transform.right;
        _measured = true;
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (_bones == null || dt <= 0f) return;
        if (!_measured)
        {
            Measure();
            for (int i = 0; i < _bones.Length; i++) _shown[i] = _bones[i].localRotation;
            _hipsShown = _hips.localPosition;
        }

        Vector3 velocity = _body.velocity;
        velocity.y = 0f;
        bool busy = _mover.Airborne || _mover.Dodging || _mover.Rising || _mover.Sliding;
        bool walking = !busy && (aimWalking || (_mover.Aiming && _walking && velocity.magnitude > 0.3f));
        bool changed = walking != _walking;
        _walking = walking;

        if (walking)
        {
            // 벽에 막혀 제자리이면 발도 멈춤. 걸음은 실제로 간 거리만큼만 나아감
            float speed = velocity.magnitude;
            _speed = changed ? speed : Mathf.Lerp(_speed, speed, 1f - Mathf.Exp(-18f * dt));
            float stride = Mathf.Lerp(slowStride, fastStride, _speed / Mathf.Max(0.1f, fastSpeed));
            if (changed) _phase = _enterPhase >= 0f ? _enterPhase : 0.5f + plant * 0.5f;   // 달리던 발을 이어받음. 서 있었으면 왼발부터
            _phase = Mathf.Repeat(_phase + Mathf.Min(speed / stride * animationSpeed, maxCadence) * dt, 1f);
            Pose(stride, Mathf.Clamp01(_speed / Mathf.Max(0.1f, fastSpeed)));
        }
        else
        {
            float want = busy ? 0f : Mathf.InverseLerp(gatherFrom, gatherFull, velocity.magnitude);
            _gather = changed ? want : Mathf.MoveTowards(_gather, want, dt / 0.15f);
            if (_gather > 0f) GatherLegs(_gather);
        }
        _enterPhase = -1f;

        if (changed)
        {
            // 바뀌는 순간: 직전에 보이던 자세와 새 자세의 차이를 재 두고, 그 차이만 서서히 없앰 (자세가 튀지 않음)
            for (int i = 0; i < _bones.Length; i++)
                _gap[i] = _shown[i] * Quaternion.Inverse(_bones[i].localRotation);
            _hipsGap = _hipsShown - _hips.localPosition;
            _blendAge = 0f;
            _blendTime = busy ? 0.1f : walking ? enterTime : _mover.Pushing ? toRunTime : stopTime;
        }
        if (_blendAge < _blendTime)
        {
            _blendAge += dt;
            float left = 1f - Mathf.SmoothStep(0f, 1f, _blendAge / Mathf.Max(0.01f, _blendTime));
            for (int i = 0; i < _bones.Length; i++)
                _bones[i].localRotation = Quaternion.Slerp(Quaternion.identity, _gap[i], left) * _bones[i].localRotation;
            _hips.localPosition += _hipsGap * left;
        }
        for (int i = 0; i < _bones.Length; i++) _shown[i] = _bones[i].localRotation;
        _hipsShown = _hips.localPosition;
    }

    void Pose(float stride, float pace)
    {
        Quaternion body = _mover.transform.rotation;
        Vector3 up = Vector3.up, right = body * Vector3.right;

        // 골반: 낮추고, 디딘 발 쪽으로 쏠리고, 앞으로 나가는 다리 쪽이 조금 앞서게 돎
        float mid = 2f * Mathf.PI * (_phase - plant * 0.5f);   // 0이면 왼발로 선 가운데, π면 오른발
        float ahead = Mathf.Sin(mid);                          // +면 왼발이 뒤, 오른발이 앞
        float rise = -Mathf.Cos(4f * Mathf.PI * (_phase - 0.04f));   // 발이 닿은 직후(0.04, 0.54)에 가장 낮음
        Quaternion waistWas = _waist.rotation;
        // 대기 자세는 골반이 비스듬해서 그대로 쓰면 절뚝거림: 두 다리 뿌리가 몸의 좌우와 나란하고 몸 가운데에 오게 바로 세움
        _hips.rotation = Quaternion.FromToRotation(_legs[1].thigh.position - _legs[0].thigh.position, right) * _hips.rotation;
        Vector3 between = (_legs[0].thigh.position + _legs[1].thigh.position) * 0.5f;
        Vector3 at = _hips.position - right * Vector3.Dot(between - _mover.transform.position, right);
        at += up * ((bob * rise - crouch) * pace) - right * (sway * Mathf.Cos(mid) * pace);
        _hips.rotation = Quaternion.AngleAxis(-5f * ahead * pace, up)
            * Quaternion.AngleAxis(-hipDrop * Mathf.Cos(mid) * pace, body * Vector3.forward)
            * Quaternion.AngleAxis(lean * 0.5f, right) * _hips.rotation;
        _hips.position = at;
        _waist.rotation = Quaternion.AngleAxis(lean, right) * waistWas;   // 골반이 돈 만큼 되돌려 상체는 흔들리지 않게

        Vector3 root = new Vector3(_mover.transform.position.x, transform.position.y, _mover.transform.position.z);
        for (int i = 0; i < 2; i++) Step(_legs[i], Mathf.Repeat(_phase + 0.5f * i, 1f), root, body, stride, pace);

        // 왼팔: 대기 자세처럼 늘어뜨린 채, 왼발과 반대로 아주 조금만 앞뒤로. 앞으로 갈 때만 팔꿈치가 살짝 접힘
        float swing = ahead * pace;
        _upperArm.rotation = Quaternion.AngleAxis(-armSwing * swing, right) * _upperArm.rotation;
        _foreArm.rotation = Quaternion.AngleAxis(-armSwing * 0.6f * Mathf.Max(0f, swing), right) * _foreArm.rotation;
    }

    // 달리기 클립의 다리를 골반에서 안쪽으로 돌려 두 발을 몸 가운데로 모음. 무릎 굽힘과 발 방향은 클립 그대로
    void GatherLegs(float weight)
    {
        Vector3 right = transform.rotation * _modelRight, up = transform.parent ? transform.parent.up : Vector3.up;
        Vector3 forward = Vector3.Cross(right, up);
        Vector3 a = _legs[0].foot.position, b = _legs[1].foot.position;
        // 두 발이 앞뒤로 가까울수록(엇갈리는 중) 더 들린 발이 바깥으로 비켜 감
        float apart = Vector3.Dot(a - b, forward) / 0.3f;
        float crossing = Mathf.Exp(-apart * apart);
        float higher = Mathf.Clamp(Vector3.Dot(a - b, up) / 0.15f, -1f, 1f);
        for (int i = 0; i < 2; i++)
        {
            var leg = _legs[i];
            Vector3 foot = leg.foot.position, hip = leg.thigh.position;
            Quaternion turn = leg.foot.rotation;
            float side = Vector3.Dot(foot - transform.position, right);
            float raised = Mathf.Max(0f, i == 0 ? higher : -higher);
            float keep = Mathf.Lerp(1f, Mathf.Min(1f, runNarrow + runPassOut * crossing * raised), weight);
            Vector3 target = foot - right * (side * (1f - keep));
            leg.thigh.rotation = Quaternion.FromToRotation(foot - hip, target - hip) * leg.thigh.rotation;
            leg.foot.rotation = turn;
        }
    }

    // 발목 각도 (주기 위치, 도). +면 뒤꿈치를 들고 -면 발끝을 듦. 0에 뒤꿈치가 닿고 0.6에 발끝이 떨어짐
    static readonly Vector2[] FootPitch =
    {
        new(0f, -20f), new(0.09f, 0f), new(0.34f, 0f), new(0.5f, 27f), new(0.6f, 50f),
        new(0.7f, 52f), new(0.82f, 24f), new(0.93f, -12f), new(1f, -20f),
    };

    // 표의 점들을 부드럽게 이음 (끝과 처음이 이어지는 한 바퀴)
    static float Cycle(Vector2[] keys, float x)
    {
        int last = keys.Length - 1, i = 0;
        while (i < last - 1 && x > keys[i + 1].x) i++;
        Vector2 a = keys[i], b = keys[i + 1];
        Vector2 before = i > 0 ? keys[i - 1] : keys[last - 1] - Vector2.right;
        Vector2 after = i + 1 < last ? keys[i + 2] : keys[1] + Vector2.right;
        // 평평한 구간(발바닥을 붙인 동안)에서는 넘치지 않게 기울기를 0으로 둠
        float slope(Vector2 p, Vector2 q, Vector2 n) => (q.y - p.y) * (n.y - q.y) <= 0f ? 0f : (n.y - p.y) / (n.x - p.x);
        float h = b.x - a.x, s = (x - a.x) / h, s2 = s * s, s3 = s2 * s;
        return (2f * s3 - 3f * s2 + 1f) * a.y + (s3 - 2f * s2 + s) * h * slope(before, a, b)
             + (3f * s2 - 2f * s3) * b.y + (s3 - s2) * h * slope(a, b, after);
    }

    // 한쪽 다리. phase: 0 → plant는 땅에 붙어 몸 뒤로 지나가고, plant → 1은 들어서 앞으로 옮김
    void Step(Leg leg, float phase, Vector3 root, Quaternion body, float stride, float pace)
    {
        Vector3 right = body * Vector3.right, forward = body * Vector3.forward;
        float along, raised = 0f, key;   // 앞으로 얼마나 나가 있는지 (1 앞 ~ -1 뒤), 든 정도, 표에서의 위치
        if (phase < plant)
        {
            along = 1f - 2f * phase / plant;
            key = 0.6f * phase / plant;
        }
        else
        {
            // 떼고 놓을 때의 속도가 디딘 발과 이어지게 (3차 곡선)
            float u = (phase - plant) / (1f - plant), u2 = u * u, u3 = u2 * u;
            float m = -2f * (1f - plant) / plant;
            along = -(2f * u3 - 3f * u2 + 1f) + (u3 - 2f * u2 + u) * m + (3f * u2 - 2f * u3) + (u3 - u2) * m;
            raised = Mathf.Sin(Mathf.PI * u);
            key = 0.6f + 0.4f * u;
        }
        float reach = along * stride * plant * 0.5f;
        float pitch = Cycle(FootPitch, key) * Mathf.Lerp(0.4f, 1f, pace);

        // 앞꿈치(뒤꿈치를 들 때)나 뒤꿈치(발끝을 들 때)를 바닥에 둔 채 발목이 들리는 만큼 올림
        float angle = Mathf.Abs(pitch) * Mathf.Deg2Rad;
        float pivot = pitch > 0f ? leg.ball : leg.ball * 0.4f;
        float height = leg.ankle * Mathf.Cos(angle) + pivot * Mathf.Sin(angle);
        float shift = (pivot * (1f - Mathf.Cos(angle)) + leg.ankle * Mathf.Sin(angle)) * Mathf.Sign(pitch);

        Vector3 target = root + right * (leg.side * Mathf.Lerp(1f, narrow + passOut * raised, pace)) + forward * (reach - footBack * pace + shift)
            + Vector3.up * (height + lift * raised);
        GunFirePose.TwoBone(leg.thigh, leg.shin, leg.foot, target, forward);   // 무릎은 벌어지지 않고 앞을 봄

        leg.foot.rotation = Quaternion.AngleAxis(pitch, right) * body * leg.footRest;
        // 뒤꿈치를 든 채 딛고 있으면 발가락은 바닥에 평평하게
        if (pitch > 0f)
            foreach (var t in leg.toes) t.rotation = Quaternion.AngleAxis(-pitch * (1f - raised), right) * t.rotation;
    }
}
