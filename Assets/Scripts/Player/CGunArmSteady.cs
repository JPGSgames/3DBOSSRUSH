using UnityEngine;

/// <summary>
/// 리볼버를 든 오른팔이 달릴 때 덜렁거리지 않게 붙잡아 줍니다.
/// 애니메이션이 정한 팔 각도를 그대로 쓰지 않고, 천천히 따라가는 "평균 자세"와 섞어 흔들리는 폭만 줄입니다.
/// 자세가 바뀌는 것(대기 → 달리기 등)은 그대로 따라가고, 한 걸음마다 앞뒤로 휘두르는 움직임만 작아집니다.
/// 점프 · 슬라이딩 · 회피 · 급반전 중에는 원래 동작을 그대로 보여 줍니다.
/// 전력질주 중에도 풀어서 클립의 팔 동작을 그대로 보여 줍니다(섞는 정도는 CCharacterAnim.SprintBlend).
/// CCharacterAnim이 Start에서 자동으로 붙이므로 씬을 고칠 필요가 없습니다.
/// </summary>
[DefaultExecutionOrder(75)] // CCharacterAnim(50)이 자세를 고친 뒤, CCostumeSprings(100)가 망토를 팔에 맞추기 전
public class CGunArmSteady : MonoBehaviour
{
    [Tooltip("흔들림을 얼마나 줄일지. 0이면 원래 동작, 1이면 팔이 거의 고정")]
    [Range(0f, 1f)] public float steady = 0.6f;

    [Tooltip("평균 자세가 새 동작을 따라가는 빠르기 (1/초). 크면 자세 변화를 빨리 따라가지만 흔들림이 덜 줄어듦")]
    public float follow = 3f;

    [Tooltip("점프 · 슬라이딩 등에서 원래 동작으로 바뀌는 빠르기 (1/초)")]
    public float fade = 10f;

    [Header("움직일 때 팔이 뒤로 가는 한계 (임시 값)")]
    [Tooltip("걷거나 달릴 때 총 든 팔이 몸 뒤로 넘어갈 수 있는 최대 각도 (도). 아래로 똑바로 내린 팔이 0°. 작을수록 팔이 앞에 머묾")]
    [Range(-30f, 90f)] public float maxBackSwing = 25f;
    [Tooltip("위팔을 앞으로 당길 때 아래팔(팔꿈치~손)은 원래 방향을 얼마나 유지할지. 0이면 위팔과 같이 움직여 팔꿈치가 더 꺾이지 않음, 1이면 아래팔 방향 그대로(팔꿈치가 꺾임)")]
    [Range(0f, 1f)] public float keepForearm = 0f;
    [Tooltip("이 속도(m/s)에서 한계를 다 적용. 그보다 느리면 덜 적용")]
    public float backLimitFullSpeed = 3f;

    // 어깨에서 손까지. 손이 고정되어야 총 끝이 덜 흔들림
    static readonly string[] Bones = { "shoulder.R", "upper_arm.R", "fore_arm.R", "hand.R" };

    Transform[] _bones;
    Quaternion[] _mean;
    SimplePlayerMover _mover;
    GunFirePose _fire;
    BeamPose _beam;
    CCharacterAnim _anim;
    Transform _otherArm;   // 반대쪽 위팔: 몸의 좌우 방향을 잴 때 씀
    float _weight, _limitWeight, _freeAt = -10f, _aimedAt = -10f;
    bool _ready;

    void Start()
    {
        _mover = GetComponentInParent<SimplePlayerMover>();
        TryGetComponent(out _anim);
        var found = new System.Collections.Generic.Dictionary<string, Transform>();
        foreach (var t in GetComponentsInChildren<Transform>()) found[t.name] = t;
        if (!System.Array.TrueForAll(Bones, found.ContainsKey))
        {
            Debug.LogWarning("CGunArmSteady: 오른팔 뼈를 찾지 못해 팔 고정을 끕니다.");
            enabled = false;
            return;
        }
        _bones = System.Array.ConvertAll(Bones, n => found[n]);
        _mean = new Quaternion[_bones.Length];
        found.TryGetValue("upper_arm.L", out _otherArm);
    }

    void OnEnable() => _ready = false;

    /// <summary>평균 자세를 버리고 이번 프레임의 자세에서 다시 시작. 화면이 바뀌며 자세를 한 번에 갈아 끼울 때 부름</summary>
    public void Restart() => _ready = false;

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (_bones == null || dt <= 0f) return;

        if (!_ready)
        {
            for (int i = 0; i < _bones.Length; i++) _mean[i] = _bones[i].localRotation;
            _ready = true;
        }

        // 몸 전체가 크게 움직이는 동작에서는 원래 팔 동작을 보여 줌
        bool free = _mover != null && (_mover.Airborne || _mover.Sliding || _mover.Dodging || _mover.Rising || _mover.Down || BossEntrance.IsPlaying);
        // 우클릭 조준 중에는 팔이 조준점을 바로 따라가야 하므로 늦추지 않음
        if (!_beam) TryGetComponent(out _beam); // BeamSkill이 플레이 중에 붙임
        bool aiming = _fire != null && (_fire.holdAim || _fire.TwoHanded || _fire.suppress > 0f) // 재장전 팔도 그대로
            || _beam && _beam.Playing;                                                          // 빔을 쏘는 팔도 그대로
        if (aiming) _aimedAt = Time.time;
        // 조준을 막 푼 동안에는 평균을 새 자세에 바로 맞춰 둠 (안 그러면 오른팔만 든 자세 쪽에 남아 두 손이 따로 내려옴)
        bool settling = !aiming && Time.time - _aimedAt < 0.4f;
        float sprint = _anim ? _anim.SprintBlend : 0f;
        _weight = Mathf.MoveTowards(_weight, free || aiming || settling ? 0f : steady * (1f - sprint), fade * dt);
        if (free) _freeAt = Time.time;

        float k = 1f - Mathf.Exp(-follow * dt);
        for (int i = 0; i < _bones.Length; i++)
        {
            Quaternion shown = _bones[i].localRotation; // 이번 프레임 애니메이션 자세
            // 슬라이딩 · 점프 자세는 평균에 섞지 않음 (섞으면 끝난 직후 팔이 그 자세 쪽으로 끌려가 벌어짐)
            if (settling) _mean[i] = shown;
            else if (!free && sprint <= 0f) _mean[i] = Quaternion.Slerp(_mean[i], shown, k);
            _bones[i].localRotation = Quaternion.Slerp(shown, _mean[i], _weight);
        }

        // 일어서는 중부터는 이미 달리는 자세이므로 한계를 바로 적용
        LimitBackSwing(free && !_mover.Rising, dt);
    }

    /// <summary>
    /// 걷거나 달릴 때 총 든 팔이 몸 뒤로 너무 넘어가지 않게, 위팔을 몸의 좌우 축으로 돌려 앞으로 당김.
    /// 한계보다 앞쪽 동작은 그대로. 쏘는 동안은 조준 자세가 우선이라 풀어 둠.
    /// 다른 팔 자세 코드(CCharacterAnim 50, GunFirePose 60)보다 뒤에 실행되어 덮이지 않음
    /// </summary>
    void LimitBackSwing(bool free, float dt)
    {
        if (!_fire) TryGetComponent(out _fire); // PlayerGun이 플레이 중에 붙임
        float firing = _fire ? Mathf.Max(_fire.Weight, _fire.ClipActive ? 1f : 0f, _fire.suppress) : 0f;
        float moving = free || _mover == null ? 0f : Mathf.Clamp01(_mover.Speed / Mathf.Max(0.1f, backLimitFullSpeed));
        // 슬라이딩 · 급반전 · 착지 직후에는 속도가 덜 붙었어도 달리는 중이면 한계를 다 적용
        bool justFreed = Time.time - _freeAt < 0.5f;
        if (!free && justFreed && _mover != null && _mover.Pushing) moving = 1f;
        float sprinting = _anim ? _anim.SprintBlend : 0f; // 전력질주의 팔 흔들기는 뒤로 넘어가는 것까지 클립 그대로
        _limitWeight = Mathf.MoveTowards(_limitWeight, moving * (1f - firing) * (1f - sprinting), (justFreed ? 12f : 6f) * dt);
        if (_limitWeight <= 0f || _otherArm == null) return;

        Transform upper = _bones[1], lower = _bones[2];
        // 몸의 좌우 축(두 어깨를 잇는 수평선)과 몸 앞쪽
        Vector3 side = upper.position - _otherArm.position;
        side.y = 0f;
        if (side.sqrMagnitude < 1e-8f) return;
        side.Normalize();
        Vector3 forward = Vector3.Cross(side, Vector3.up);
        if (transform.parent != null && Vector3.Dot(forward, transform.parent.forward) < 0f) forward = -forward;

        Vector3 arm = lower.position - upper.position;
        if (arm.sqrMagnitude < 1e-8f) return;
        arm.Normalize();

        // 팔이 지금 몸 뒤로 넘어간 각도
        float back = Mathf.Asin(Mathf.Clamp(Vector3.Dot(arm, -forward), -1f, 1f)) * Mathf.Rad2Deg;
        float excess = (back - maxBackSwing) * _limitWeight;
        if (excess <= 0f) return;

        // 좌우 축으로 돌릴 때 뒤쪽 성분이 줄어드는 쪽
        float sign = Vector3.Dot(Vector3.Cross(side, arm), -forward) > 0f ? -1f : 1f;
        Quaternion forearmWas = lower.rotation;
        upper.rotation = Quaternion.AngleAxis(sign * excess, side) * upper.rotation;
        // 팔꿈치만 앞으로 오고 아래팔 · 총은 원래 방향을 유지 (같이 돌리면 총이 옆 · 위로 들림)
        lower.rotation = Quaternion.Slerp(lower.rotation, forearmWas, keepForearm);
    }
}
