using UnityEngine;

/// <summary>
/// 다리 보정. 자세는 Animator가 만들고, 여기서는 그 위에 두 가지만 합니다.
/// - 조준 걸음: 가는 방향이 걸음 클립(앞 · 뒤 · 왼쪽 · 오른쪽)의 방향과 다르면, 그 차이만큼 골반과 다리를 몸의 세로축으로 돌립니다.
///   디딘 발의 궤적까지 함께 돌아 대각선에서도 발이 미끄러지거나 꼬이지 않습니다. 상체와 총은 조준하는 쪽 그대로입니다.
/// - 달리기: 달리기 클립의 두 발을 몸 가운데로 모아 앞에서 봐도 한 줄로 딛는 모양이 되게 합니다(GatherLegs).
/// CCharacterAnim이 Start에서 자동으로 붙이므로 씬을 고칠 필요가 없습니다. 수치는 모두 임시 값입니다.
/// </summary>
[DefaultExecutionOrder(55)] // CCharacterAnim(50) 뒤, GunFirePose(60) 앞
public class AimWalkPose : MonoBehaviour
{
    [Header("조준 걸음 (임시 값)")]
    [Tooltip("골반을 돌린 만큼 되돌릴 때 허리(spine.001)가 남겨 두는 비율. 나머지는 가슴이 되돌림")]
    [Range(0f, 1f)] public float waistKeeps = 0.4f;

    [Header("달릴 때 다리 모으기 (임시 값)")]
    [Tooltip("달릴 때 발을 몸 가운데로 모으는 비율. 1이면 클립 그대로, 0이면 한 줄로 딛음")]
    [Range(0f, 1f)] public float runNarrow = 0.12f;
    [Tooltip("두 다리가 엇갈릴 때, 앞으로 옮기는 발이 바깥으로 비켜 가는 비율")]
    [Range(0f, 1f)] public float runPassOut = 0.7f;
    [Tooltip("이 속도(m/s)부터 모으기 시작해, 다음 속도에서 다 모음")]
    public float gatherFrom = 1f, gatherFull = 3.5f;

    /// <summary>골반과 다리를 돌릴 각도 (도, 오른쪽 +). CCharacterAnim이 정함</summary>
    [System.NonSerialized] public float warp;
    /// <summary>조준 동작을 보여주는 중: 다리를 모으지 않음. CCharacterAnim이 정함</summary>
    [System.NonSerialized] public bool aiming;

    class Leg { public Transform thigh, foot; }

    SimplePlayerMover _mover;
    CharacterController _body;
    Transform _hips, _waist, _chest;
    readonly Leg[] _legs = new Leg[2];
    float _gather;               // 달릴 때 다리를 모은 정도 (0~1)
    Vector3 _modelRight;         // 모델 기준의 오른쪽 (방향을 틀며 기울어도 몸을 따라가게)
    bool _measured;

    void Start()
    {
        _mover = GetComponentInParent<SimplePlayerMover>();
        _body = GetComponentInParent<CharacterController>();
        var bones = new System.Collections.Generic.Dictionary<string, Transform>();
        foreach (var t in GetComponentsInChildren<Transform>(true))
            if (t.GetComponent<Renderer>() == null) bones[t.name] = t; // 메시와 이름이 같은 뼈가 있음
        string[] need = { "hips", "spine.001", "spine", "tight.L", "foot.L", "tight.R", "foot.R" };
        if (_mover == null || _body == null || !System.Array.TrueForAll(need, bones.ContainsKey))
        {
            Debug.LogWarning("AimWalkPose: 골반이나 다리 뼈를 찾지 못해 다리 보정을 쓰지 않습니다.");
            enabled = false;
            return;
        }
        _hips = bones["hips"];
        _waist = bones["spine.001"];
        _chest = bones["spine"];
        _legs[0] = new Leg { thigh = bones["tight.L"], foot = bones["foot.L"] };
        _legs[1] = new Leg { thigh = bones["tight.R"], foot = bones["foot.R"] };
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (_hips == null || dt <= 0f) return;
        if (!_measured)
        {
            _modelRight = Quaternion.Inverse(transform.rotation) * _mover.transform.right;
            _measured = true;
        }

        Vector3 velocity = _body.velocity;
        velocity.y = 0f;
        bool busy = _mover.Airborne || _mover.Dodging || _mover.Rising || _mover.Sliding || _mover.Down;
        float want = busy || aiming ? 0f : Mathf.InverseLerp(gatherFrom, gatherFull, velocity.magnitude);
        _gather = Mathf.MoveTowards(_gather, want, dt / 0.15f);
        if (_gather > 0f) GatherLegs(_gather);
        if (!busy && Mathf.Abs(warp) > 0.01f) TurnLegs(warp);
    }

    // 골반을 몸의 세로축을 중심으로 돌림 (다리와 디딘 발의 궤적이 그대로 따라 돎). 상체는 허리와 가슴이 나눠 되돌림
    void TurnLegs(float degrees)
    {
        Vector3 up = _mover.transform.up;
        Quaternion turn = Quaternion.AngleAxis(degrees, up);
        Quaternion waist = _waist.rotation, chest = _chest.rotation;
        Vector3 axis = transform.position;
        _hips.rotation = turn * _hips.rotation;
        _hips.position = axis + turn * (_hips.position - axis);
        _waist.rotation = Quaternion.AngleAxis(degrees * waistKeeps, up) * waist;
        _chest.rotation = chest;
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
}
