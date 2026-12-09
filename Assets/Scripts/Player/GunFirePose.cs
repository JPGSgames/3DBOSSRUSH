using UnityEngine;

/// <summary>
/// 격발 모션 (임시: 코드로 만든 자세). 애니메이션이 자세를 다 정한 뒤, 오른팔을 앞으로 들어 올려 총구가 조준한 곳을 향하게 합니다.
/// - 가만히 서 있을 때(stand 1): 팔에 더해 상체가 반동으로 젖혀지고 몸을 살짝 받쳐 전신 동작이 됨
/// - 걷거나 달리는 중(stand 0): 다리는 기존 클립 그대로, 오른팔과 상체 조금만 겹침
/// - 슬라이딩 · 점프 때는 Cancel로 빠르게 내려 클립으로 돌아감
/// 클립(Blender)으로 만든 격발 동작이 승인되면 이 코드는 Animator 레이어(Avatar Mask)로 대체합니다.
/// 그 클립이 없는 동안 쓰는 임시 방법이라 모든 수치는 임시 값입니다. (docs/CHARACTER_C.md)
/// </summary>
[DefaultExecutionOrder(60)] // CCharacterAnim(50)이 자세를 다 고친 뒤, CCostumeSprings(100)가 의상을 움직이기 전
public class GunFirePose : MonoBehaviour
{
    [Header("올리기 · 내리기 (초, 임시 값)")]
    public float raiseTime = 0.08f;
    public float lowerTime = 0.2f;
    [Tooltip("슬라이딩 · 점프로 끊길 때 내리는 시간")]
    public float cancelTime = 0.06f;

    [Header("팔 (임시 값)")]
    [Tooltip("팔을 뻗는 정도. 1이면 완전히 폄")]
    [Range(0.6f, 1f)] public float reachShare = 0.92f;
    [Tooltip("팔꿈치가 향하는 쪽 (캐릭터 기준: 오른쪽, 아래, 앞)")]
    public Vector3 elbowSide = new Vector3(0.5f, -0.8f, -0.2f);

    [Header("반동 (임시 값)")]
    [Tooltip("총구가 튀어 오르는 각도 (도)")]
    public float kickAngle = 7f;
    [Tooltip("팔이 뒤로 밀리는 거리 (m)")]
    public float kickBack = 0.05f;
    [Tooltip("반동이 사라지는 빠르기. 서 있을 때 발사 간격(0.4초) 안에 끝나게 맞춤")]
    public float kickDecay = 12f;
    [Tooltip("서 있을 때 상체가 뒤로 젖혀지는 각도 (도)")]
    public float standLean = 6f;
    [Tooltip("움직이는 중에 상체가 뒤로 젖혀지는 각도 (도)")]
    public float moveLean = 2f;
    [Tooltip("서서 쏠 때 몸을 받치려고 앞으로 숙이는 각도 (도)")]
    public float standBrace = 3f;
    [Tooltip("이 속도(m/s) 이상이면 움직이며 쏘는 것으로 침")]
    public float moveSpeed = 1.5f;

    /// <summary>총구로 겨눌 곳 (월드). PlayerGun이 매 프레임 넣어 줌</summary>
    [HideInInspector] public Vector3 aimPoint;

    /// <summary>팔을 들고 있어야 하는지 (PlayerGun이 정함)</summary>
    public bool Aiming
    {
        get => _aiming;
        set
        {
            _aiming = value;
            if (value) _cancelled = false;
        }
    }

    /// <summary>팔이 다 올라가 쏠 수 있는지</summary>
    public bool Ready => _weight >= 0.95f;
    /// <summary>자세가 얼마나 적용되는지 (0~1)</summary>
    public float Weight => _weight;
    /// <summary>서 있는 정도 (1 서 있음 ~ 0 움직임)</summary>
    public float Stand => _stand;

    SimplePlayerMover _mover;
    Transform _muzzle;
    Transform _upperArm, _foreArm, _hand, _spine, _chest;
    bool _aiming, _cancelled;
    float _weight, _kick, _stand = 1f;
    float _armLength;

    public void Setup(SimplePlayerMover mover, Transform muzzle)
    {
        _mover = mover;
        _muzzle = muzzle;
        // 메시와 이름이 같은 뼈가 있어서 렌더러가 붙은 것은 건너뜀
        Transform Find(string name)
        {
            foreach (var t in GetComponentsInChildren<Transform>(true))
                if (t.name == name && t.GetComponent<Renderer>() == null) return t;
            return null;
        }
        _upperArm = Find("upper_arm.R");
        _foreArm = Find("fore_arm.R");
        _hand = Find("hand.R");
        _spine = Find("spine.001");   // 허리쪽
        _chest = Find("spine");       // 가슴쪽
        if (_upperArm == null || _foreArm == null || _hand == null || muzzle == null)
        {
            Debug.LogWarning("GunFirePose: 오른팔 뼈나 Muzzle을 찾지 못해 격발 모션을 쓰지 않습니다.");
            enabled = false;
        }
    }

    /// <summary>발사 순간: 총구가 튀어 오르고 팔이 밀림</summary>
    public void Kick() => _kick = 1f;

    /// <summary>슬라이딩 · 점프가 시작됨: 격발을 끊고 빠르게 내림</summary>
    public void Cancel()
    {
        _cancelled = true;
        _kick = 0f;
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (_mover == null) return;

        if (dt > 0f)
        {
            float target = _aiming && !_cancelled ? 1f : 0f;
            float time = _cancelled ? cancelTime : target > _weight ? raiseTime : lowerTime;
            _weight = Mathf.MoveTowards(_weight, target, dt / Mathf.Max(0.01f, time));
            _kick *= Mathf.Exp(-kickDecay * dt);
            float standTarget = _mover.Speed < moveSpeed && !_mover.Pushing ? 1f : 0f;
            _stand = Mathf.MoveTowards(_stand, standTarget, dt / 0.15f);
        }
        if (_weight <= 0.001f) return;
        Apply(Mathf.SmoothStep(0f, 1f, _weight), _kick, _stand, aimPoint);
    }

    /// <summary>
    /// 자세를 적용함. weight 0이면 애니메이션 그대로, 1이면 격발 자세. kick은 반동(0~1), stand는 서 있는 정도(0~1).
    /// 모든 계산은 애니메이션이 만든 자세에서 시작해, 끝난 뒤 weight만큼만 섞어 남깁니다.
    /// </summary>
    public void Apply(float weight, float kick, float stand, Vector3 aim)
    {
        Transform[] bones = { _spine, _chest, _upperArm, _foreArm, _hand };
        var from = new Quaternion[bones.Length];
        for (int i = 0; i < bones.Length; i++) from[i] = bones[i] ? bones[i].localRotation : Quaternion.identity;

        Vector3 right = _mover.transform.right;
        Vector3 forward = _mover.transform.forward;

        // 상체: 서 있으면 몸을 앞으로 받쳤다가 반동에 뒤로 젖혀짐. 움직이면 조금만
        float lean = Mathf.Lerp(moveLean, standLean, stand) * kick - standBrace * stand;
        if (_spine) _spine.rotation = Quaternion.AngleAxis(-lean * 0.5f, right) * _spine.rotation;
        if (_chest) _chest.rotation = Quaternion.AngleAxis(-lean * 0.5f, right) * _chest.rotation;

        // 오른팔: 어깨에서 조준한 곳을 향해 뻗음. 반동 때는 겨냥을 위로 올리고 팔을 조금 뒤로 당김
        if (_armLength <= 0f)
            _armLength = Vector3.Distance(_upperArm.position, _foreArm.position) + Vector3.Distance(_foreArm.position, _hand.position);
        Vector3 shoulder = _upperArm.position;
        float distance = Mathf.Max(1f, Vector3.Distance(shoulder, aim));
        Vector3 aimLifted = aim + Vector3.up * (distance * Mathf.Tan(kickAngle * kick * Mathf.Deg2Rad));
        Vector3 dir = (aimLifted - shoulder).normalized;
        Vector3 handTarget = shoulder + dir * (_armLength * reachShare - kickBack * kick);
        Vector3 pole = right * elbowSide.x + Vector3.up * elbowSide.y + forward * elbowSide.z;
        TwoBone(_upperArm, _foreArm, _hand, handTarget, pole);

        // 손목: 총구가 겨눈 곳을 정확히 향하게 하고, 총의 윗면(Muzzle의 위)은 위로. 손이 돌면 총구 위치도 움직이니 몇 번 맞춤
        for (int i = 0; i < 3; i++)
        {
            Vector3 toAim = aimLifted - _muzzle.position;
            if (toAim.sqrMagnitude < 0.0001f) break;
            Quaternion want = Quaternion.LookRotation(toAim.normalized, Vector3.up);
            _hand.rotation = want * Quaternion.Inverse(_muzzle.rotation) * _hand.rotation;
        }

        // 애니메이션 자세와 weight만큼 섞음 (부모부터 차례로)
        var to = new Quaternion[bones.Length];
        for (int i = 0; i < bones.Length; i++) to[i] = bones[i] ? bones[i].localRotation : Quaternion.identity;
        for (int i = 0; i < bones.Length; i++)
            if (bones[i]) bones[i].localRotation = Quaternion.Slerp(from[i], to[i], weight);
    }

    // 뼈 두 개(어깨-팔꿈치-손)로 손이 target에 가게 함. pole은 팔꿈치가 향하는 쪽
    static void TwoBone(Transform upper, Transform lower, Transform end, Vector3 target, Vector3 pole)
    {
        Vector3 p0 = upper.position, p1 = lower.position, p2 = end.position;
        float a = Vector3.Distance(p0, p1), b = Vector3.Distance(p1, p2);
        Vector3 toTarget = target - p0;
        float d = Mathf.Clamp(toTarget.magnitude, Mathf.Abs(a - b) + 0.001f, a + b - 0.001f);
        Vector3 u = toTarget.normalized;
        float cosA = Mathf.Clamp((a * a + d * d - b * b) / (2f * a * d), -1f, 1f);
        Vector3 perp = pole - u * Vector3.Dot(pole, u);
        if (perp.sqrMagnitude < 1e-6f) perp = Vector3.Cross(u, Vector3.up);
        Vector3 elbow = p0 + u * (a * cosA) + perp.normalized * (a * Mathf.Sqrt(1f - cosA * cosA));

        upper.rotation = Quaternion.FromToRotation(p1 - p0, elbow - p0) * upper.rotation;
        lower.rotation = Quaternion.FromToRotation(end.position - lower.position, target - lower.position) * lower.rotation;
    }
}
