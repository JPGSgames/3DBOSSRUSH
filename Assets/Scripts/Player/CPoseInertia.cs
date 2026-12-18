using UnityEngine;

/// <summary>
/// 관성 블렌딩(inertialization): 동작이 바뀌는 곳에서 자세와 속도가 튀지 않게, 최종 몸 자세에 한 겹을 더합니다.
/// 동작을 바꾼 쪽이 Kick을 부르면
/// 1. 새 동작이 섞여 들어오는 동안(크로스페이드 시간, 바로 바꾸면 그 프레임만): 직전까지 화면에 나가던 움직임에서 출발해
///    새 자세를 임계 감쇠 스프링으로 따라가고,
/// 2. 그 뒤: 남은 차이를 같은 스프링으로 0까지 줄입니다.
/// Kick이 없는 동안에는 뼈를 건드리지 않습니다. 섞이는 동안 땅을 디딘 발은 닿은 자리에 붙들었다가 클립이 발을 들 때 놓아 주고,
/// 바닥 아래로 내려간 발은 무릎을 접어 바닥 위에 둡니다.
/// 의상 · 머리카락(CCostumeSprings)과 손가락 · 총 기계 뼈는 다루지 않습니다. (docs/intent/pose-inertia.md)
/// CCharacterAnim이 Start에서 붙이므로 씬을 고칠 필요가 없습니다. 수치는 모두 임시 값입니다.
/// </summary>
[DefaultExecutionOrder(90)] // 자세를 고치는 레이어(50 ~ 75) 뒤, CCostumeSprings(100)가 의상을 몸에 맞추기 전
public class CPoseInertia : MonoBehaviour
{
    [Tooltip("남은 차이가 절반이 되는 시간 (초). 크면 부드럽지만 동작이 늦게 따라옴")]
    public float halfLife = 0.04f;


    [Header("넘치지 않게 (임시 값)")]
    [Tooltip("속도만 남았을 때 새 자세에서 벗어날 수 있는 최대 각도 (도)")]
    public float maxBulge = 6f;
    [Tooltip("다리의 최대 각도 (도). 다리는 빠르게 움직이던 중에 바뀌므로 더 크게 둠")]
    public float maxBulgeLeg = 10f;
    [Tooltip("속도만 남았을 때 골반이 벗어날 수 있는 최대 거리 (m)")]
    public float maxBulgeHips = 0.03f;
    [Tooltip("차이가 더 커지는 쪽의 속도를 남기는 비율")]
    [Range(0f, 1f)] public float awayKeep = 1f;

    const float HalfLifeToRate = 1.67835f;   // (1 + yt) e^-yt = 0.5 가 되는 yt
    const float E = 2.71828f;
    const float TeleportStep = 1.5f;         // m: 한 프레임에 이보다 멀리 가면 이어 붙이지 않음
    const float MaxSpeed = 1200f * Mathf.Deg2Rad;  // 두 프레임에서 잰 속도의 상한 (rad/s)
    const float MaxMove = 4f;                // 골반 위치의 속도 상한 (m/s)

    // 첫 뼈는 골반
    static readonly string[] Names =
    {
        "hips", "spine.001", "spine", "neck", "head",
        "shoulder.L", "upper_arm.L", "fore_arm.L", "hand.L", "shoulder.R", "upper_arm.R", "fore_arm.R", "hand.R",
        "tight.L", "leg.L", "foot.L", "toe.L", "tight.R", "leg.R", "foot.R", "toe.R"
    };

    class Joint
    {
        public Transform t;
        public bool leg, arm;
        public Quaternion last, before;   // 직전 두 프레임의 출력
        public Vector3 x, v;              // 원본과의 차이 (회전 벡터, rad)와 속도. 따라가는 동안에는 v가 출력의 속도
        public Quaternion source;         // 따라가던 마지막 프레임의 원본 자세
    }

    const float PlantSpeed = 1f, PlantHeight = 0.03f;   // m/s, m: 클립의 발이 이보다 느리고 낮으면 디딘 발
    const float HoldMax = 0.25f;             // m: 클립의 발과 이보다 멀어지면 놓아 줌
    const float ReleaseHalfLife = 0.05f, StandHalfLife = 0.2f;   // 초: 놓은 발이 클립의 자리로 가는 빠르기, 서 있을 때

    const float AimArmHalfLife = 0.01f;      // 초: 겨누는 동안의 팔. 총구가 조준점에 늦지 않게
    const float StandGap = 0.08f;            // m: 서 있을 때 클립의 자리와 이만큼은 달라도 그대로 둠

    // 디딘 발이 미끄러지지 않게 붙들어 두는 상태
    class Foot
    {
        public Vector3 toe;        // 지난 프레임에 클립이 둔 발끝
        public Vector3 shown;      // 지난 프레임에 화면에 나간 발목
        public Vector3 at, off;    // 붙든 자리, 섞은 자세와의 수평 차이
        public bool held;
    }

    Joint[] _joints;
    readonly Foot[] _feet = { new Foot(), new Foot() };
    readonly Vector3[] _ankles = new Vector3[2], _toes = new Vector3[2];   // 이번 프레임에 클립이 둔 자리
    Transform[][] _legs;   // 허벅지, 정강이, 발, 발끝 (왼 · 오른)
    float _ankleLow, _toeLow;         // 서 있을 때 발목 · 발끝 뼈의 높이 (m)
    float _floor;                     // 바닥 아래로 내려간 발을 들어 올리는 정도 (0 ~ 1)
    SimplePlayerMover _mover;
    GunFirePose _fire;
    // 골반의 위치 (부모 기준)
    Vector3 _hipsLast, _hipsBefore, _hipsX, _hipsV, _hipsSource;
    Quaternion _parentLast;
    Vector3 _rootLast;
    float _lastDt, _rate;
    float _kickHalfLife, _kickFade;   // 이번 프레임에 요청된 값
    float _followFor;                 // 이번 따라가기의 전체 길이 (초)
    float _follow;                    // 따라가기가 남은 시간 (초)
    bool _kickHandOver, _handOver;    // 뒤쪽 절반에서 속도를 넘겨받을지
    bool _following;                  // 지난 프레임에 따라갔는지
    bool _stood;
    int _history;                     // 저장된 출력의 수 (0 ~ 2)

    void Start()
    {
        _mover = GetComponentInParent<SimplePlayerMover>();
        var bones = new System.Collections.Generic.Dictionary<string, Transform>();
        foreach (var t in GetComponentsInChildren<Transform>(true))
            if (t.GetComponent<Renderer>() == null) bones[t.name] = t; // 메시와 이름이 같은 뼈가 있음
        if (!bones.ContainsKey(Names[0]))
        {
            Debug.LogWarning("CPoseInertia: 골반 뼈를 찾지 못해 끕니다.");
            enabled = false;
            return;
        }
        var list = new System.Collections.Generic.List<Joint>();
        foreach (var name in Names)
            if (bones.TryGetValue(name, out var t)) list.Add(new Joint { t = t, arm = list.Count > 4 && list.Count <= 12, leg = list.Count > 12 });
        _joints = list.ToArray();

        string[] sides = { ".L", ".R" };
        _legs = new Transform[2][];
        for (int i = 0; i < 2; i++)
            if (bones.TryGetValue("tight" + sides[i], out var thigh) && bones.TryGetValue("leg" + sides[i], out var shin)
                && bones.TryGetValue("foot" + sides[i], out var foot) && bones.TryGetValue("toe" + sides[i], out var toe))
                _legs[i] = new[] { thigh, shin, foot, toe };
    }

    void OnEnable() => Reset();

    /// <summary>이번 프레임부터 생기는 불연속을 기본 반감기로 흡수</summary>
    public void Kick() => Kick(halfLife);

    /// <summary>
    /// 이번 프레임부터 생기는 불연속을 흡수. fade는 새 자세가 섞여 들어오는 시간(크로스페이드).
    /// 한 프레임에 여러 번 부르면 가장 긴 값. handOver는 새 자세가 내내 빠르게 움직이는 동작(일어서기)일 때
    /// </summary>
    public void Kick(float seconds, float fade = 0f, bool handOver = false)
    {
        _kickHandOver |= handOver;
        _kickHalfLife = Mathf.Max(_kickHalfLife, seconds);
        _kickFade = Mathf.Max(_kickFade, fade);
    }

    /// <summary>차이를 버림. 순간이동 · 부활 · 컷씬처럼 이어지면 안 되는 곳에서 부름</summary>
    public void Reset()
    {
        _history = 0;
        _kickHalfLife = _kickFade = _follow = 0f;
        _following = false;
        _hipsX = _hipsV = Vector3.zero;
        foreach (var foot in _feet) { foot.held = false; foot.off = Vector3.zero; }
        if (_joints == null) return;
        foreach (var j in _joints) j.x = j.v = Vector3.zero;
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (_joints == null || dt <= 0f) return;

        if (!_stood && _legs[0] != null) // 첫 프레임은 대기 자세
        {
            _ankleLow = _legs[0][2].position.y - Ground;
            _toeLow = _legs[0][3].position.y - Ground;
            _stood = true;
        }

        Transform hips = _joints[0].t;
        Vector3 root = transform.position;
        if (_history > 0 && (root - _rootLast).sqrMagnitude > TeleportStep * TeleportStep) Reset();
        _rootLast = root;

        // 급반전 끝: 몸이 돌아선 만큼 클립의 골반이 반대로 돌아 있으므로, 기억해 둔 골반을 새 방향 기준으로 옮김
        Quaternion parent = hips.parent.rotation;
        if (_history > 0 && _mover && _mover.JustTurned) Turn(Quaternion.Inverse(parent) * _parentLast);
        _parentLast = parent;

        bool kick = _kickHalfLife > 0f && _history > 0;
        if (kick)
        {
            _rate = HalfLifeToRate / Mathf.Max(0.005f, _kickHalfLife);
            _follow = _followFor = Mathf.Max(_follow, _kickFade);
            _handOver = _kickHandOver;
        }
        _kickHalfLife = _kickFade = 0f;
        _kickHandOver = false;
        bool follow = kick || _follow > 0f;
        // 계속 빠르게 움직이는 동작은 따라가기의 뒤쪽 절반에서 속도를 서서히 넘겨받음 (끝나는 프레임에 한꺼번에 받으면 거기서 튐)
        float share = kick || !_handOver || _followFor <= 0f ? 0f : Mathf.Clamp01(1f - 2f * _follow / _followFor);
        _follow -= dt;
        bool settle = _following && !follow; // 섞임이 끝난 첫 프레임: 새 자세의 속도를 빼고 남은 차이로 넘김

        float scale = Mathf.Max(1e-4f, hips.parent.lossyScale.x); // 골반 위치의 단위 → m
        float decay = Mathf.Exp(-_rate * dt);
        if (!_fire) TryGetComponent(out _fire); // PlayerGun이 플레이 중에 붙임
        float armRate = _fire && _fire.Aiming ? Mathf.Max(_rate, HalfLifeToRate / AimArmHalfLife) : _rate;
        float armDecay = Mathf.Exp(-armRate * dt);

        bool moved = false;
        for (int i = 0; i < 2; i++)
            if (_legs[i] != null) { _ankles[i] = _legs[i][2].position; _toes[i] = _legs[i][3].position; }

        for (int i = 0; i < _joints.Length; i++)
        {
            Joint j = _joints[i];
            float rate = j.arm ? armRate : _rate, fade = j.arm ? armDecay : decay;
            Quaternion source = j.t.localRotation, output = source;
            if (follow)
            {
                Vector3 speed = !kick ? j.v
                    : _history > 1 ? Vector3.ClampMagnitude(Log(j.last * Quaternion.Inverse(j.before)) / _lastDt, MaxSpeed)
                    : Vector3.zero;
                Vector3 went = share > 0f ? Log(source * Quaternion.Inverse(j.source)) * share : Vector3.zero;
                Vector3 moving = Vector3.ClampMagnitude(went / dt, MaxSpeed);
                j.x = Log(j.last * Quaternion.Inverse(source)) + went;
                j.v = Limit(j.x, speed - moving, (j.leg ? maxBulgeLeg : maxBulge) * Mathf.Deg2Rad);
                j.source = source;
                Step(ref j.x, ref j.v, rate, fade, dt);
                j.v += moving;
                output = Exp(j.x) * source;
            }
            else
            {
                if (settle)
                {
                    Vector3 moving = Vector3.ClampMagnitude(Log(source * Quaternion.Inverse(j.source)) / _lastDt, MaxSpeed);
                    j.v = Limit(j.x, j.v - moving, (j.leg ? maxBulgeLeg : maxBulge) * Mathf.Deg2Rad);
                }
                if (j.x.sqrMagnitude > 2.5e-7f || j.v.sqrMagnitude > 1e-4f)
                {
                    Step(ref j.x, ref j.v, rate, fade, dt);
                    output = Exp(j.x) * source;
                }
                else j.x = j.v = Vector3.zero;
            }
            if (output != source)
            {
                j.t.localRotation = output;
                moved = true;
            }
            j.before = _history > 0 ? j.last : output;
            j.last = output;
        }

        // 골반 위치 (위와 같은 방법)
        Vector3 hipsSource = hips.localPosition, hipsOut = hipsSource;
        if (follow)
        {
            Vector3 speed = !kick ? _hipsV
                : _history > 1 ? Vector3.ClampMagnitude((_hipsLast - _hipsBefore) / _lastDt, MaxMove / scale)
                : Vector3.zero;
            Vector3 went = (hipsSource - _hipsSource) * share;
            Vector3 moving = Vector3.ClampMagnitude(went / dt, MaxMove / scale);
            _hipsX = _hipsLast - hipsSource + went;
            _hipsV = Limit(_hipsX, speed - moving, maxBulgeHips / scale);
            _hipsSource = hipsSource;
            Step(ref _hipsX, ref _hipsV, _rate, decay, dt);
            _hipsV += moving;
            hipsOut = hipsSource + _hipsX;
        }
        else
        {
            if (settle)
            {
                Vector3 moving = Vector3.ClampMagnitude((hipsSource - _hipsSource) / _lastDt, MaxMove / scale);
                _hipsV = Limit(_hipsX, _hipsV - moving, maxBulgeHips / scale);
            }
            if ((_hipsX.sqrMagnitude + _hipsV.sqrMagnitude * 0.01f) * scale * scale > 1e-7f)
            {
                Step(ref _hipsX, ref _hipsV, _rate, decay, dt);
                hipsOut = hipsSource + _hipsX;
            }
            else _hipsX = _hipsV = Vector3.zero;
        }
        if (hipsOut != hipsSource)
        {
            hips.localPosition = hipsOut;
            moved = true;
        }
        _hipsBefore = _history > 0 ? _hipsLast : hipsOut;
        _hipsLast = hipsOut;

        for (int i = 0; i < 2; i++) HoldPlanted(i, moved, kick, dt);

        // 섞이는 동안 바닥 아래로 내려간 발은 무릎을 접어 바닥 위에 둠. 기억해 둔 자세는 그대로라 다음 프레임에 영향이 없음
        _floor = moved && (!_mover || !_mover.Airborne) ? 1f : Mathf.MoveTowards(_floor, 0f, dt / 0.1f);
        if (_floor > 0f && (!_mover || !_mover.Airborne))
            foreach (var leg in _legs) KeepUp(leg);
        for (int i = 0; i < 2; i++)
            if (_legs[i] != null) _feet[i].shown = _legs[i][2].position;

        _following = follow;
        _lastDt = dt;
        if (_history < 2) _history++;
    }

    float Ground => _mover ? _mover.transform.position.y : transform.position.y;

    // 클립의 발이 땅을 디디고 있으면 섞은 발도 닿은 자리에 그대로 두고, 클립이 발을 들면 놓아 줌
    void HoldPlanted(int i, bool moved, bool kick, float dt)
    {
        var leg = _legs[i];
        if (leg == null) return;
        Foot foot = _feet[i];
        Vector3 step = _toes[i] - foot.toe;
        step.y = 0f;
        foot.toe = _toes[i];
        if (!moved && !foot.held && foot.off == Vector3.zero) return;

        Vector3 ankle = leg[2].position;
        bool still = step.magnitude < PlantSpeed * dt && _toes[i].y - Ground < _toeLow + PlantHeight && (!_mover || !_mover.Airborne);
        if (foot.held)
        {
            Vector3 gap = foot.at - _ankles[i];
            gap.y = 0f;
            // 동작이 바뀌는 프레임에는 클립의 발이 옮겨 가므로 다음 프레임에 판단
            if ((!still && !kick) || gap.magnitude > HoldMax) foot.held = false;
            else if (_mover && _mover.Speed < 0.5f && gap.magnitude > StandGap) // 서 있을 때는 조금 벌어진 채로 둠
                foot.at -= gap * ((1f - StandGap / gap.magnitude) * (1f - Mathf.Exp(-0.6931f / StandHalfLife * dt)));
        }
        else if (still && ankle.y - _ankles[i].y < PlantHeight)
        {
            foot.held = true;
            foot.at = kick ? foot.shown : ankle + foot.off;
        }

        if (foot.held) foot.off = foot.at - ankle;
        else foot.off *= Mathf.Exp(-0.6931f / ReleaseHalfLife * dt);
        foot.off.y = 0f;
        if (foot.off.sqrMagnitude < 1e-6f)
        {
            foot.off = Vector3.zero;
            if (!moved) foot.held = false;
            return;
        }
        Place(leg, ankle + foot.off);
    }

    // 발목을 target에. 무릎이 향하는 쪽과 발의 각도는 그대로
    void Place(Transform[] leg, Vector3 target)
    {
        Vector3 knee = leg[1].position - (leg[0].position + leg[2].position) * 0.5f;
        Quaternion turn = leg[2].rotation;
        // 다리가 다 펴져 있으면 무릎 방향이 없으니 앞을 기준으로
        GunFirePose.TwoBone(leg[0], leg[1], leg[2], target, knee + transform.forward * 0.001f);
        leg[2].rotation = turn;
    }

    void KeepUp(Transform[] leg)
    {
        if (leg == null) return;
        float ground = Ground;
        float need = Mathf.Max(_ankleLow - (leg[2].position.y - ground), _toeLow - (leg[3].position.y - ground)) * _floor;
        if (need < 0.003f) return;
        Place(leg, leg[2].position + Vector3.up * need);
    }

    void Turn(Quaternion turn)
    {
        Joint h = _joints[0];
        h.last = turn * h.last;
        h.before = turn * h.before;
        h.source = turn * h.source;
        h.x = turn * h.x;
        h.v = turn * h.v;
        _hipsLast = turn * _hipsLast;
        _hipsBefore = turn * _hipsBefore;
        _hipsSource = turn * _hipsSource;
        _hipsX = turn * _hipsX;
        _hipsV = turn * _hipsV;
    }

    // 넘치거나 출렁이지 않게 속도를 자름
    Vector3 Limit(Vector3 x, Vector3 v, float bulge)
    {
        v = Vector3.ClampMagnitude(v, bulge * _rate * E);   // 차이 없이 속도만 있으면 최대 bulge만큼 벗어남
        float size = x.magnitude;
        if (size < 1e-5f) return v;
        Vector3 n = x / size;
        float along = Vector3.Dot(v, n);
        if (along > 0f) return v - n * (along * (1f - awayKeep));
        float fastest = -_rate * Mathf.Max(size, bulge);    // 0으로 가는 속도: 이보다 빠르면 지나쳐 감
        return along < fastest ? v - n * (along - fastest) : v;
    }

    // 임계 감쇠 스프링 (목표 0)
    static void Step(ref Vector3 x, ref Vector3 v, float rate, float decay, float dt)
    {
        Vector3 j = v + x * rate;
        x = (x + j * dt) * decay;
        v = (v - j * (rate * dt)) * decay;
    }

    // 회전 ↔ 회전 벡터 (축 × 각, rad)
    static Vector3 Log(Quaternion q)
    {
        if (q.w < 0f) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
        var axis = new Vector3(q.x, q.y, q.z);
        float sin = axis.magnitude;
        return sin < 1e-6f ? axis * 2f : axis * (2f * Mathf.Atan2(sin, q.w) / sin);
    }

    static Quaternion Exp(Vector3 r)
    {
        float angle = r.magnitude;
        return angle < 1e-6f ? Quaternion.identity : Quaternion.AngleAxis(angle * Mathf.Rad2Deg, r / angle);
    }
}
