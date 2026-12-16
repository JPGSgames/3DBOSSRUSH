using UnityEngine;

/// <summary>
/// 지렁이 몸에 매달렸을 때(WormRider)의 벽 타기 동작. Blender에서 만든 클립 두 개를 재생합니다.
/// - `Resources/Climb/ClimbUp`: 기어오르기 (1.2초 반복). 오른손 · 왼발을 올리고 몸을 끌어올린 뒤 왼손 · 오른발. 제자리 클립이라
///   시간이 아니라 기어간 거리에 맞춰 재생하고, 멈추면 그 자세 그대로 매달려 있습니다(뒤로 가면 거꾸로 재생).
/// - `Resources/Climb/ClimbShake`: 지렁이가 몸부림칠 때 두 손으로 꽉 붙잡고 발은 허공에서 버둥 (1초 반복). 몸부림 정도만큼 섞음.
/// 클립의 벽(살갗)은 캐릭터 앞 0.16(모델 단위, 게임에서 약 0.24 m)이라 WormRider.clingGap이 이에 맞춰져 있습니다.
/// 매달린 동안은 손에 든 총을 숨기고, 쏠 때(PlayerGun.ArmRaised)만 총을 꺼내 매달린 자세 그대로 오른팔만 뻗어 겨눕니다.
/// WormRider가 붙입니다. 클립을 만든 방법은 docs/CHARACTER_C.md. 수치는 모두 임시 값입니다.
/// </summary>
[DefaultExecutionOrder(85)] // 총 든 팔을 고치는 코드(GunFirePose 60, CGunArmSteady 75, TempleShotPose 80) 뒤, 의상 흔들림(CCostumeSprings 100) 앞
public class ClimbPose : MonoBehaviour
{
    [Tooltip("기어오르기 클립 한 주기에 몸이 오르는 거리 (모델 단위). 게임에서는 캐릭터 크기를 곱함")]
    public float cycleHeight = 0.48f;
    [Tooltip("기어오르기 클립을 1초에 최대 몇 번 돌리는지. 기어가는 속도(WormRider.climbSpeed 3.2 m/s)를 거리 그대로 따라가면 4번 넘게 돌아 손발이 버둥거려 보여서 막음 (그만큼 손발이 살갗에서 조금 미끄러짐)")]
    public float maxCycles = 2f;
    [Tooltip("몸부림 클립을 재생하는 빠르기")]
    public float shakeSpeed = 1.3f;

    WormRider _rider;
    PlayerGun _gunner;
    Transform _muzzle, _upperR, _foreR, _handR;
    float _arm;
    /// <summary>벽 타기 클립이 몸을 맡고 있음 (뒤에 도는 팔 보정 CArmSkirtClear는 건드리지 않음)</summary>
    public bool Active { get; private set; }
    GameObject _visual;
    Transform _armature;
    AnimationClip _up, _shake;
    Transform[] _bones;
    Vector3[] _pos, _clipPos;
    Quaternion[] _rot, _clipRot;
    Renderer[] _gun;
    bool _gunHidden;
    float _shakeTime, _shakeWeight, _climbTime, _lastDistance;

    void Awake()
    {
        _rider = GetComponent<WormRider>();
        var animator = GetComponentInChildren<Animator>();
        _up = Load("Climb/ClimbUp");
        _shake = Load("Climb/ClimbShake");
        if (!_up || !_shake) Debug.LogWarning("ClimbPose: 벽 타기 클립(Resources/Climb/ClimbUp · ClimbShake)을 못 불러와 벽 타기 동작이 나오지 않습니다.");
        if (!_rider || !animator || !_up || !_shake) { enabled = false; return; }
        _visual = animator.gameObject;
        _armature = _visual.transform.Find("Armature");
        if (!_armature) { enabled = false; return; }
        _bones = _armature.GetComponentsInChildren<Transform>(true);
        _upperR = Bone("upper_arm.R"); _foreR = Bone("fore_arm.R"); _handR = Bone("hand.R");
        _pos = new Vector3[_bones.Length]; _clipPos = new Vector3[_bones.Length];
        _rot = new Quaternion[_bones.Length]; _clipRot = new Quaternion[_bones.Length];

        // 손에 든 총: 총구(Muzzle)에서 오른손 바로 아래까지 올라간 것
        foreach (var t in _visual.GetComponentsInChildren<Transform>(true))
            if (t.name == "Muzzle")
            {
                Transform gun = t;
                while (gun.parent && gun.parent.name != "hand.R" && gun.parent != _visual.transform) gun = gun.parent;
                if (gun.parent && gun.parent.name == "hand.R") _gun = gun.GetComponentsInChildren<Renderer>(true);
                _muzzle = t;
                break;
            }
    }

    Transform Bone(string name)
    {
        foreach (var b in _bones) if (b.name == name && b.GetComponent<Renderer>() == null) return b;
        return null;
    }

    // 매달린 자세에서 오른팔만 target 쪽으로 뻗고, 총구가 target을 보게 손목을 돌림 (weight만큼)
    void AimArm(Vector3 target, float weight)
    {
        Quaternion u0 = _upperR.rotation, f0 = _foreR.rotation, h0 = _handR.rotation;
        _upperR.rotation = Quaternion.FromToRotation(_foreR.position - _upperR.position, target - _upperR.position) * _upperR.rotation;
        _foreR.rotation = Quaternion.FromToRotation(_handR.position - _foreR.position, target - _foreR.position) * _foreR.rotation;
        for (int i = 0; i < 5; i++) // 가까운 점은 손목을 돌리면 총구 위치도 움직여서 몇 번 맞춤
            _handR.rotation = Quaternion.FromToRotation(_muzzle.forward, target - _muzzle.position) * _handR.rotation;
        if (weight >= 0.999f) return;
        Quaternion u1 = _upperR.rotation, f1 = _foreR.rotation, h1 = _handR.rotation;
        _upperR.rotation = Quaternion.Slerp(u0, u1, weight);
        _foreR.rotation = Quaternion.Slerp(f0, f1, weight);
        _handR.rotation = Quaternion.Slerp(h0, h1, weight);
    }

    static AnimationClip Load(string path)
    {
        foreach (var clip in Resources.LoadAll<AnimationClip>(path))
            if (!clip.name.StartsWith("__preview")) return clip;
        return null;
    }

    void OnDisable() => HideGun(false);

    void HideGun(bool hide)
    {
        if (_gun == null || hide == _gunHidden) return;
        _gunHidden = hide;
        foreach (var r in _gun) if (r) r.enabled = !hide;
    }

    void LateUpdate()
    {
        float distance = _rider.ClimbDistance;
        float w = Mathf.SmoothStep(0f, 1f, _rider.ClingWeight);
        if (!_gunner) _gunner = GetComponent<PlayerGun>();
        _arm = Mathf.MoveTowards(_arm, _gunner && _gunner.ArmRaised && w > 0.5f ? 1f : 0f, Time.deltaTime / 0.1f);
        HideGun(w > 0.5f && _arm < 0.2f);
        Active = w > 0.001f;
        if (w <= 0.001f) { _shakeWeight = 0f; _lastDistance = distance; return; }

        // 애니메이터가 만든 자세를 저장 (클립은 모델 뿌리 · Armature도 건드리므로 그것도)
        for (int i = 0; i < _bones.Length; i++) { _rot[i] = _bones[i].localRotation; _pos[i] = _bones[i].localPosition; }
        Transform root = _visual.transform;
        Vector3 rootPos = root.localPosition, rootScale = root.localScale;
        Quaternion rootRot = root.localRotation;
        Vector3 armScale = _armature.localScale;

        // 기어오르기: 기어간 거리로 재생 (1초에 maxCycles번까지)
        float cycle = Mathf.Max(0.05f, cycleHeight * rootScale.y);
        float moved = distance - _lastDistance;
        _lastDistance = distance;
        float limit = maxCycles * Time.deltaTime;
        _climbTime = Mathf.Repeat(_climbTime + Mathf.Clamp(moved / cycle, -limit, limit), 1f);
        _up.SampleAnimation(_visual, _climbTime * _up.length);
        for (int i = 0; i < _bones.Length; i++) { _clipRot[i] = _bones[i].localRotation; _clipPos[i] = _bones[i].localPosition; }

        // 몸부림: 버티는 클립을 섞음
        _shakeWeight = Mathf.MoveTowards(_shakeWeight, Mathf.Clamp01(_rider.Thrash * 1.5f), Time.deltaTime * 4f);
        if (_shakeWeight > 0.001f)
        {
            _shakeTime = Mathf.Repeat(_shakeTime + Time.deltaTime * shakeSpeed, _shake.length);
            _shake.SampleAnimation(_visual, _shakeTime);
            float s = Mathf.SmoothStep(0f, 1f, _shakeWeight);
            for (int i = 0; i < _bones.Length; i++)
            {
                _clipRot[i] = Quaternion.Slerp(_clipRot[i], _bones[i].localRotation, s);
                _clipPos[i] = Vector3.Lerp(_clipPos[i], _bones[i].localPosition, s);
            }
        }

        // 모델 뿌리 · Armature는 되돌리고, 뼈는 원래 자세와 섞음
        root.localPosition = rootPos; root.localRotation = rootRot; root.localScale = rootScale;
        for (int i = 0; i < _bones.Length; i++)
        {
            _bones[i].localRotation = Quaternion.Slerp(_rot[i], _clipRot[i], w);
            _bones[i].localPosition = Vector3.Lerp(_pos[i], _clipPos[i], w);
        }
        _armature.localPosition = _pos[0]; _armature.localRotation = _rot[0]; _armature.localScale = armScale;

        // 쏠 때: 매달린 채 오른팔만 뻗어 겨눔
        if (_arm > 0.001f && _gunner && _muzzle && _upperR && _foreR && _handR)
            AimArm(_gunner.ArmTarget, Mathf.SmoothStep(0f, 1f, _arm));
    }
}
