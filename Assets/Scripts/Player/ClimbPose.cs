using UnityEngine;

/// <summary>
/// 지렁이에 올라타고 내려오는 동안(WormRider)의 동작. Blender에서 만든 제자리 클립(`Resources/Climb/Ride*`)을 이어 재생합니다.
/// - `RideGrab` 뛰어들어 붙잡기 → `RideHold` 매달려 버티기(숨 · 무게 이동)
/// - `RideUp` 기어오르기(내려가면 거꾸로), `RideSide` · `RideSideR` 왼쪽 · 오른쪽으로 건너가기: 시간이 아니라 기어간 거리로 재생해 짚은 손발이 살갗에서 미끄러지지 않음
/// - `RideShake` 몸부림 버티기: 몸부림 정도만큼 섞음
/// - `RideJump` 뛰어내리기, `RideFall` 힘이 빠져 떨어지기: 몸에서 떨어진 뒤에도 이어서 재생하다 점프 클립으로 넘어감
/// 클립의 벽(살갗)은 캐릭터 앞 0.20(모델 단위, 게임에서 약 0.295 m)이라 WormRider.clingGap이 이에 맞춰져 있습니다.
/// 매달린 동안은 손에 든 총을 숨기고, 쏠 때(PlayerGun.ArmRaised)만 총을 꺼내 매달린 자세 그대로 오른팔만 뻗어 겨눕니다.
/// WormRider가 붙입니다. 클립을 만든 방법은 docs/CHARACTER_C.md. 수치는 모두 임시 값입니다.
/// </summary>
[DefaultExecutionOrder(85)] // 총 든 팔을 고치는 코드(GunFirePose 60, CGunArmSteady 75, TempleShotPose 80) 뒤, 의상 흔들림(CCostumeSprings 100) 앞
public class ClimbPose : MonoBehaviour
{
    [Tooltip("이동 클립 한 주기에 몸이 가는 거리 (모델 단위, 위 · 옆). 클립을 만들 때 정해진 값이라 바꾸면 손발이 미끄러짐. 게임에서는 캐릭터 크기를 곱함")]
    public float upStride = 1.36f, sideStride = 1.95f;
    [Tooltip("몸부림 클립을 재생하는 빠르기")]
    public float shakeSpeed = 1.3f;
    [Tooltip("버티기와 이동 사이를 섞는 시간 (초)")]
    public float moveBlend = 0.15f;
    [Tooltip("완전히 엎드렸을 때 망토 뿌리를 등 쪽으로 숙이는 각도 (도)")]
    public float cloakDrop = 26f;

    WormRider _rider;
    SimplePlayerMover _mover;
    PlayerGun _gunner;
    Transform _muzzle, _upperR, _foreR, _handR, _cloak;
    CCostumeSprings _costume;
    float _arm;
    /// <summary>올라타기 클립이 몸을 맡고 있음 (뒤에 도는 팔 보정 CArmSkirtClear는 건드리지 않음)</summary>
    public bool Active { get; private set; }
    GameObject _visual;
    Transform _armature;
    AnimationClip _grab, _hold, _up, _left, _right, _shake, _jump, _fall;
    Transform[] _bones;
    Vector3[] _pos, _clipPos;
    Quaternion[] _rot, _clipRot;
    Limb[] _limbs;
    bool _fitted;
    Renderer[] _gun;
    bool _gunHidden, _wasRiding;
    float _weight, _holdTime, _shakeTime, _shakeWeight, _leaveWeight;
    float _move, _side, _rightward, _cycle, _upTime;   // 이동 정도, 그중 옆 이동의 몫, 오른쪽이면 1, 걸음의 박자(0~1), 위 이동 클립의 자리(0~1)
    bool _gripped;                                     // 박자의 뒤쪽 절반(왼손)을 짚고 있음. 손을 바꿀 때 소리를 냄
    bool _downward;
    Vector2 _lastCrawled;
    Quaternion _offLean = Quaternion.identity;            // 몸에서 떨어지는 순간의 기울기: 잠깐 동안 바로 섬
    float _offFor = 10f;

    void Awake()
    {
        _rider = GetComponent<WormRider>();
        var animator = GetComponentInChildren<Animator>();
        _mover = GetComponent<SimplePlayerMover>();
        _grab = Load("Climb/RideGrab"); _hold = Load("Climb/RideHold"); _up = Load("Climb/RideUp");
        _left = Load("Climb/RideSide"); _right = Load("Climb/RideSideR"); _shake = Load("Climb/RideShake");
        _jump = Load("Climb/RideJump"); _fall = Load("Climb/RideFall");
        bool loaded = _grab && _hold && _up && _left && _right && _shake && _jump && _fall;
        if (!loaded) Debug.LogWarning("ClimbPose: 올라타기 클립(Resources/Climb/Ride*)을 못 불러와 올라타기 동작이 나오지 않습니다.");
        if (!_rider || !animator || !loaded) { enabled = false; return; }
        _visual = animator.gameObject;
        _armature = _visual.transform.Find("Armature");
        if (!_armature) { enabled = false; return; }
        _bones = _armature.GetComponentsInChildren<Transform>(true);
        _upperR = Bone("upper_arm.R"); _foreR = Bone("fore_arm.R"); _handR = Bone("hand.R"); _cloak = Bone("cloak-root");
        _pos = new Vector3[_bones.Length]; _clipPos = new Vector3[_bones.Length];
        _rot = new Quaternion[_bones.Length]; _clipRot = new Quaternion[_bones.Length];
        _limbs = new[] { NewLimb("upper_arm.L", "fore_arm.L", "hand.L"), NewLimb("upper_arm.R", "fore_arm.R", "hand.R"), NewLimb("tight.L", "leg.L", "foot.L"), NewLimb("tight.R", "leg.R", "foot.R") };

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
        float dt = Time.deltaTime;
        bool riding = _rider.Riding;
        var leaving = _rider.Leaving;
        AnimationClip leave = leaving == WormRider.Leave.Jump ? _jump : leaving == WormRider.Leave.Fall ? _fall : null;
        if (riding && !_wasRiding)
        {
            _holdTime = _shakeWeight = _leaveWeight = _move = _side = 0f;
            _lastCrawled = Vector2.zero;
        }
        if (!riding && _wasRiding)
        {
            _offLean = _rider.LeaveRotation * Quaternion.Inverse(transform.rotation);
            _offFor = 0f;
        }
        _wasRiding = riding;

        // 클립이 몸을 맡는 정도: 매달리면 바로, 떨어진 뒤에는 내려오는 클립이 끝나 갈 때나 땅에 닿으면 놓음
        bool airborne = leave && _mover.Airborne;
        bool keep = riding || airborne && _rider.LeavingFor < leave.length - 0.17f;
        _weight = Mathf.MoveTowards(_weight, keep ? 1f : 0f, dt / (riding ? 0.07f : airborne ? 0.2f : 0.12f));
        float w = Mathf.SmoothStep(0f, 1f, _weight);
        if (!_gunner) _gunner = GetComponent<PlayerGun>();
        _arm = Mathf.MoveTowards(_arm, riding && _gunner && _gunner.ArmRaised && w > 0.5f ? 1f : 0f, dt / 0.1f);
        HideGun(w > 0.5f && _arm < 0.2f);
        Active = w > 0.001f;
        // 지렁이 등에 엎드린 만큼 망토 · 치마가 몸을 덮고 눕게 함
        float prone = riding ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.2f, 0.6f, -transform.forward.y)) : 0f;
        if (!_costume) _costume = GetComponentInChildren<CCostumeSprings>();   // CCharacterAnim이 플레이를 시작한 뒤에 붙임
        if (_costume)
        {
            _costume.prone = Mathf.MoveTowards(_costume.prone, prone, dt * 4f);
            _costume.clinging = Active;
        }
        if (!Active) return;

        // 애니메이터가 만든 자세를 저장 (클립은 모델 뿌리 · Armature도 건드리므로 그것도)
        for (int i = 0; i < _bones.Length; i++) { _rot[i] = _bones[i].localRotation; _pos[i] = _bones[i].localPosition; }
        Transform root = _visual.transform;
        Vector3 rootPos = root.localPosition, rootScale = root.localScale;
        float size = root.lossyScale.y;   // 모델 단위 → m. 크기는 부모(플레이어)에 걸려 있어 localScale은 1
        Quaternion rootRot = root.localRotation;
        Vector3 armScale = _armature.localScale;

        if (!_fitted) FitLimbs();

        // 붙잡기 → 버티기. 붙잡기 클립의 끝 자세가 버티기의 첫 자세
        if (_rider.GrabTime < _grab.length) Mix(_grab, _rider.GrabTime, 1f);
        else
        {
            _holdTime += dt;
            Mix(_hold, Mathf.Repeat(_holdTime, _hold.length), 1f);
        }
        Crawl(size, dt);

        // 몸부림: 버티는 클립을 섞음
        _shakeWeight = Mathf.MoveTowards(_shakeWeight, Mathf.Clamp01(_rider.Thrash * 1.5f), dt * 4f);
        if (_shakeWeight > 0.001f)
        {
            _shakeTime = Mathf.Repeat(_shakeTime + dt * shakeSpeed, _shake.length);
            Mix(_shake, _shakeTime, Mathf.SmoothStep(0f, 1f, _shakeWeight));
        }
        // 내려오기
        _leaveWeight = leave ? Mathf.MoveTowards(_leaveWeight, 1f, dt / 0.067f) : 0f;
        if (leave) Mix(leave, Mathf.Min(_rider.LeavingFor, leave.length), Mathf.SmoothStep(0f, 1f, _leaveWeight));

        // 모델 뿌리 · Armature는 되돌리고, 뼈는 원래 자세와 섞음
        root.localPosition = rootPos; root.localRotation = rootRot; root.localScale = rootScale;
        for (int i = 1; i < _bones.Length; i++) { _bones[i].localRotation = _clipRot[i]; _bones[i].localPosition = _clipPos[i]; }
        _armature.localPosition = _pos[0]; _armature.localRotation = _rot[0]; _armature.localScale = armScale;
        foreach (var limb in _limbs) Place(limb);
        if (w < 0.999f)
            for (int i = 1; i < _bones.Length; i++)
            {
                _bones[i].localRotation = Quaternion.Slerp(_rot[i], _bones[i].localRotation, w);
                _bones[i].localPosition = Vector3.Lerp(_pos[i], _bones[i].localPosition, w);
            }

        if (_cloak && _costume && _costume.prone > 0f)
            _cloak.rotation = Quaternion.AngleAxis(-cloakDrop * _costume.prone * w, transform.right) * _cloak.rotation;
        if (!riding) Upright(dt);

        // 쏠 때: 매달린 채 오른팔만 뻗어 겨눔
        if (_arm > 0.001f && _gunner && _muzzle && _upperR && _foreR && _handR)
            AimArm(_gunner.ArmTarget, Mathf.SmoothStep(0f, 1f, _arm));
    }

    // 기어가기: 기어간 거리로 이동 클립을 진행하고, 멈추면 버티기로 돌아감.
    // 비스듬히 갈 때는 위 · 옆 클립을 한 박자로 섞음: 같은 손발을 같은 때 짚어야 섞은 자세도 살갗에서 안 미끄러짐
    void Crawl(float scale, float dt)
    {
        Vector2 moved = _rider.Crawled - _lastCrawled;
        _lastCrawled = _rider.Crawled;
        float across = Mathf.Abs(moved.x) / (sideStride * scale), along = Mathf.Abs(moved.y) / (upStride * scale), cycles = across + along;
        bool moving = Mathf.Abs(moved.x) + Mathf.Abs(moved.y) > 0.3f * dt;
        float step = dt / Mathf.Max(0.01f, moveBlend);
        if (moving)
        {
            // 거의 한쪽으로만 가면 그 클립만 씀
            float wanted = Mathf.InverseLerp(0.12f, 0.88f, across / cycles);
            if (_move <= 0f) { _cycle = 0f; _gripped = false; _side = wanted; _rightward = moved.x > 0f ? 1f : 0f; _downward = moved.y < 0f; _upTime = UpTime(); }
            _side = Mathf.MoveTowards(_side, wanted, step);
            if (across > 0.1f * cycles) _rightward = Mathf.MoveTowards(_rightward, moved.x > 0f ? 1f : 0f, step);
            if (along > 0.1f * cycles) _downward = moved.y < 0f;
            _cycle = Mathf.Repeat(_cycle + cycles, 1f);
            // 위 ↔ 아래를 바꾸면 클립을 거꾸로 돌림. 박자가 어긋난 만큼은 튀지 않게 따라잡음 (위 이동이 거의 안 보일 때는 바로)
            _upTime = Mathf.Repeat(_upTime + (_downward ? -cycles : cycles), 1f);
            float behind = Mathf.Repeat(UpTime() - _upTime + 0.5f, 1f) - 0.5f;
            float catchUp = _side > 0.98f ? 1f : _side > 0.02f ? 2.5f * dt : 0f;
            _upTime = Mathf.Repeat(_upTime + Mathf.Clamp(behind, -catchUp, catchUp), 1f);
            if (_side <= 0.02f) _cycle = _downward ? Mathf.Repeat(ReverseAt - _upTime, 1f) : _upTime;   // 위로만 갈 때는 위 클립이 박자를 정함
            bool leftHand = _cycle >= 0.5f;   // 한 주기에 오른손 · 왼손을 한 번씩 짚음
            if (leftHand != _gripped) Sfx.Play("Climb_Grip");
            _gripped = leftHand;
        }
        _move = Mathf.MoveTowards(_move, moving ? 1f : 0f, step);
        if (_move <= 0f) return;
        float m = Mathf.SmoothStep(0f, 1f, _move), side = m * _side;
        if (_side < 0.999f) Mix(_up, _upTime * _up.length, m * (1f - _side) / (1f - side));
        if (_side > 0.001f)
        {
            float left = side * (1f - _rightward), right = side * _rightward;
            if (left > 0.001f) Mix(_left, Mathf.Repeat(_cycle + 0.5f, 1f) * _left.length, left / (1f - right));
            if (right > 0.001f) Mix(_right, _cycle * _right.length, right);
        }
    }

    // 지금 박자(_cycle, 0 = 오른손을 짚음)에 맞는 위 이동 클립의 자리. 내려갈 때는 거꾸로 돌아가므로 오른손이 닿아 있는 때의 가운데끼리 맞춤
    const float ReverseAt = 0.335f;
    float UpTime() => Mathf.Repeat(_downward ? ReverseAt - _cycle : _cycle, 1f);

    // 클립의 자세를 지금까지 섞은 자세(_clipRot · _clipPos)에 share만큼 섞음
    void Mix(AnimationClip clip, float time, float share)
    {
        if (share <= 0.001f) return;
        clip.SampleAnimation(_visual, time);
        for (int i = 0; i < _bones.Length; i++)
        {
            _clipRot[i] = share >= 0.999f ? _bones[i].localRotation : Quaternion.Slerp(_clipRot[i], _bones[i].localRotation, share);
            _clipPos[i] = share >= 0.999f ? _bones[i].localPosition : Vector3.Lerp(_clipPos[i], _bones[i].localPosition, share);
        }
        Quaternion body = Quaternion.Inverse(_armature.rotation);
        foreach (var l in _limbs)
        {
            Vector3 at = _armature.InverseTransformPoint(l.end.position), bend = body * (l.upper.rotation * Quaternion.Inverse(l.upperFit) * Vector3.up);
            Quaternion rot = body * l.end.rotation;
            if (share >= 0.999f) { l.at = at; l.bend = bend; l.rot = rot; }
            else { l.at = Vector3.Lerp(l.at, at, share); l.bend = Vector3.Lerp(l.bend, bend, share); l.rot = Quaternion.Slerp(l.rot, rot, share); }
        }
    }

    // 팔다리 하나. 클립을 섞을 때 관절의 회전이 아니라 손목 · 발목의 자리와 굽는 쪽을 섞음:
    // 회전을 섞으면 두 클립의 팔 방향이 반대에 가까울 때 한 프레임 만에 뒤집히고, 짚은 손발도 살갗에서 벗어남
    class Limb
    {
        public Transform upper, lower, end;
        public Quaternion upperFit, lowerFit;   // (뼈가 뻗은 쪽, 굽는 쪽)으로 만든 틀에서 본 뼈의 회전
        public Vector3 at, bend;                // Armature에서 본 손목 · 발목의 자리, 굽는 쪽
        public Quaternion rot;
    }
    Limb NewLimb(string upper, string lower, string end) => new Limb { upper = Bone(upper), lower = Bone(lower), end = Bone(end) };

    // 뼈의 축과 굽는 쪽의 관계를 클립에서 읽음 (클립은 팔다리의 비틀림을 늘 굽는 축에 맞춰 만들었음). 가장 많이 굽힌 때를 씀
    void FitLimbs()
    {
        _fitted = true;
        var most = new float[_limbs.Length];
        for (int k = 0; k < 8; k++)
        {
            _up.SampleAnimation(_visual, _up.length * k / 8f);
            for (int i = 0; i < _limbs.Length; i++)
            {
                var l = _limbs[i];
                Vector3 a = (l.lower.position - l.upper.position).normalized, b = (l.end.position - l.lower.position).normalized, n = Vector3.Cross(b, a);
                if (n.magnitude <= most[i]) continue;
                most[i] = n.magnitude;
                l.upperFit = Quaternion.Inverse(Quaternion.LookRotation(a, Vector3.Cross(n, a))) * l.upper.rotation;
                l.lowerFit = Quaternion.Inverse(Quaternion.LookRotation(b, Vector3.Cross(n, b))) * l.lower.rotation;
            }
        }
    }

    // 섞은 자리에 손목 · 발목을 놓음 (두 뼈 IK)
    void Place(Limb l)
    {
        Vector3 from = l.upper.position, to = _armature.TransformPoint(l.at) - from;
        float a = (l.lower.position - from).magnitude, b = (l.end.position - l.lower.position).magnitude;
        float reach = Mathf.Clamp(to.magnitude, Mathf.Abs(a - b) + 1e-4f, (a + b) * 0.9995f);
        Vector3 d = to.normalized, bend = Vector3.ProjectOnPlane(_armature.rotation * l.bend, d).normalized;
        float along = Mathf.Clamp((a * a + reach * reach - b * b) / (2f * reach), -a, a);
        Vector3 joint = d * along + bend * Mathf.Sqrt(a * a - along * along), rest = d * reach - joint, n = Vector3.Cross(d, bend);
        l.upper.rotation = Quaternion.LookRotation(joint, Vector3.Cross(n, joint)) * l.upperFit;
        l.lower.rotation = Quaternion.LookRotation(rest, Vector3.Cross(n, rest)) * l.lowerFit;
        l.end.rotation = _armature.rotation * l.rot;
    }

    // 몸에서 떨어지면 이동 코드가 몸을 바로 세우므로, 매달렸던 기울기에서 잠깐 동안(0.23초) 풀리게 함
    void Upright(float dt)
    {
        _offFor += dt;
        float left = 1f - Mathf.SmoothStep(0f, 1f, _offFor / 0.23f);
        if (left <= 0f) return;
        Quaternion turn = Quaternion.Slerp(Quaternion.identity, _offLean, left);
        Vector3 pivot = transform.position;
        foreach (Transform bone in _armature)
            bone.SetPositionAndRotation(pivot + turn * (bone.position - pivot), turn * bone.rotation);
    }
}
