using UnityEngine;

/// <summary>
/// Q 스킬 컷인의 자세: 빛 구슬을 모으기 시작하면 오른손의 리볼버를 오른쪽 관자놀이에 대고(러시안룰렛처럼), 첫 컷이 끝날 때 방아쇠를 당깁니다.
/// 대는 동작: 손이 옆으로 크게 호를 그리며 올라가(총구는 위를 향함) 관자놀이로 들어오고, 팔꿈치는 어깨 높이로 옆으로 벌어지고,
/// 총구가 머리에 닿으며 살짝 밀려 들어갔다 자리를 잡고, 고개는 조금 숙인 채 손이 미세하게 떨립니다.
/// 당기는 순간 총이 튀고 고개가 반대쪽으로 꺾였다가 돌아옵니다(피 · 상처 없음, 그 순간 화면은 검은 컷으로 넘어감).
/// 컷인 동안 총을 댄 채로 있다가 빔이 나가기 직전에 원래 자세로 돌아가 총구에서 빔이 나갑니다.
/// 애니메이션 클립 없이 코드로 팔을 움직입니다(GunFirePose의 두 뼈 IK를 씀). BeamCutscene이 플레이어에 붙을 때 같이 붙습니다. 수치는 모두 임시 값입니다.
/// </summary>
[DefaultExecutionOrder(80)] // 총 든 팔을 고치는 코드(GunFirePose 60, CGunArmSteady 75) 뒤, 의상 흔들림(CCostumeSprings 100) 앞
public class TempleShotPose : MonoBehaviour
{
    [Tooltip("모으는 시간 중 (0~1): 총이 관자놀이에 닿는 지점, 방아쇠를 당기는 지점, 내리기 시작하는 지점")]
    [Range(0f, 1f)] public float raiseEnd = 0.2f;
    [Range(0f, 1f)] public float triggerAt = 0.38f;
    [Range(0f, 1f)] public float lowerFrom = 0.86f;

    [Header("자리 (두 눈 가운데 기준, 캐릭터 방향, m, 임시 값)")]
    [Tooltip("총구가 닿는 관자놀이: 오른쪽, 위, 앞")]
    public Vector3 temple = new Vector3(0.085f, 0.015f, -0.035f);
    [Tooltip("총구가 머리를 겨누는 방향에서 위로 기울인 각도 (도). 올라오는 동안은 이보다 더 위를 향함")]
    public float barrelTilt = 6f;
    [Tooltip("올라오는 도중 총구가 위로 더 들리는 각도 (도)")]
    public float raiseTilt = 55f;
    [Tooltip("손이 지나가는 호의 가운데: 오른쪽 어깨 기준 오른쪽, 위, 앞 (m)")]
    public Vector3 arcPoint = new Vector3(0.3f, 0.02f, 0.16f);
    [Tooltip("팔꿈치가 향하는 쪽: 오른쪽, 위, 앞 (어깨 높이로 옆으로 벌어짐)")]
    public Vector3 elbow = new Vector3(1f, 0.6f, 0.1f);
    [Tooltip("손목을 곧게 하려고 아래팔을 비트는 최대 각도 (도)")]
    public float maxTwist = 80f;
    [Tooltip("총구가 닿을 때 머리 쪽으로 밀려 들어가는 깊이 (m)")]
    public float press = 0.012f;
    [Tooltip("총을 댄 동안 고개를 숙이는 각도 (도)")]
    public float headBow = 9f;
    [Tooltip("총을 댄 동안 손이 떨리는 각도 (도)")]
    public float tremble = 0.8f;

    [Header("방아쇠 (임시 값)")]
    [Tooltip("당기는 순간 총이 튀어 오르는 각도 (도)")]
    public float kickAngle = 22f;
    [Tooltip("당기는 순간 고개가 반대쪽으로 꺾이는 각도 (도)")]
    public float headSnap = 14f;
    [Tooltip("튄 자세가 돌아오는 빠르기 (1/초)")]
    public float recover = 9f;

    BeamSkill _skill;
    BeamCutscene _cutscene;
    Transform _upperArm, _foreArm, _hand, _head, _neck, _muzzle, _eyeL, _eyeR;
    float _kick;
    bool _fired;

    /// <summary>지금 총을 머리에 대고 있는 정도 (0~1)</summary>
    public float Weight { get; private set; }

    void Awake()
    {
        _skill = GetComponent<BeamSkill>();
        _cutscene = GetComponent<BeamCutscene>();
        Transform Find(string name)
        {
            foreach (var t in GetComponentsInChildren<Transform>(true))
                if (t.name == name && t.GetComponent<Renderer>() == null) return t; // 뼈와 이름이 같은 메시는 건너뜀
            return null;
        }
        _upperArm = Find("upper_arm.R");
        _foreArm = Find("fore_arm.R");
        _hand = Find("hand.R");
        _head = Find("head");
        _neck = Find("neck");
        _muzzle = Find("Muzzle");
        _eyeL = Find("eye.L");
        _eyeR = Find("eye.R");
        if (!_upperArm || !_foreArm || !_hand || !_head || !_muzzle) enabled = false;
    }

    void LateUpdate()
    {
        bool on = _skill && _cutscene && _cutscene.play && _skill.enabled && _skill.Charging && !GameMenu.IsOpen;
        if (!on)
        {
            Weight = 0f;
            _fired = false;
            _kick = 0f;
            return;
        }
        float p = _skill.ChargeProgress;
        float raise = p / Mathf.Max(0.01f, raiseEnd);
        Weight = Ease(raise * 4f) * (1f - Ease((p - lowerFrom) / Mathf.Max(0.01f, 0.97f - lowerFrom)));
        if (!_fired && p >= triggerAt)
        {
            _fired = true;
            _kick = 1f;
        }
        _kick = Mathf.MoveTowards(_kick, 0f, Time.deltaTime * recover * Mathf.Max(0.1f, _kick));
        if (Weight <= 0f) return;
        // 닿은 뒤 지난 시간 (모으기 진행 기준): 밀려 들어갔다 자리 잡기
        float held = Mathf.Max(0f, p - raiseEnd) * Mathf.Max(0.01f, _skill.ChargeDuration);
        Apply(Weight, Mathf.Clamp01(raise), held, _kick * _kick);
    }

    void Apply(float weight, float raise, float held, float kick)
    {
        Transform[] bones = { _neck, _head, _upperArm, _foreArm, _hand };
        var from = new Quaternion[bones.Length];
        for (int i = 0; i < bones.Length; i++) from[i] = bones[i] ? bones[i].localRotation : Quaternion.identity;

        Vector3 fwd = _skill.BeamDirection;
        fwd.y = 0f;
        fwd = fwd.sqrMagnitude > 1e-4f ? fwd.normalized : transform.forward;
        Vector3 right = Vector3.Cross(Vector3.up, fwd);
        float travel = 1f - (1f - raise) * (1f - raise) * (1f - raise); // 빨리 올라와서 닿기 직전에 느려짐
        float onHead = Ease(raise * 1.4f - 0.4f);

        // 고개: 총을 대면 조금 숙이고, 방아쇠를 당기면 왼쪽으로 꺾임 (목 · 머리에 나눠서)
        Quaternion bow = Quaternion.AngleAxis(headBow * onHead * 0.5f, right);
        Quaternion snap = Quaternion.AngleAxis(headSnap * kick * 0.5f, fwd);
        if (_neck) _neck.rotation = snap * bow * _neck.rotation;
        _head.rotation = snap * bow * _head.rotation;

        // 끝 자세: 총구가 관자놀이에 닿아 머리 쪽을 겨눔 (당기면 위로 튐). 닿은 직후 살짝 밀려 들어갔다 돌아옴
        Vector3 eyes = _eyeL && _eyeR ? (_eyeL.position + _eyeR.position) * 0.5f : _head.position + Vector3.up * 0.07f + fwd * 0.06f;
        float push = press * Mathf.Exp(-held * 7f) * Mathf.Sin(Mathf.Min(held * 14f, Mathf.PI));
        Vector3 target = eyes + right * (temple.x - push) + Vector3.up * temple.y + fwd * temple.z;
        target += Vector3.up * (0.03f * kick) + right * (0.02f * kick);
        float tilt = barrelTilt + raiseTilt * (1f - travel) + kickAngle * kick;
        Quaternion gun = Quaternion.LookRotation(Quaternion.AngleAxis(-tilt, fwd) * -right, Vector3.up);
        // 손 떨림 (닿은 뒤에만, 느린 잡음)
        float shake = tremble * onHead * (1f - kick);
        if (shake > 0f)
        {
            float t = Time.time * 9f;
            gun = Quaternion.Euler((Mathf.PerlinNoise(t, 0.3f) - 0.5f) * 2f * shake, (Mathf.PerlinNoise(0.7f, t) - 0.5f) * 2f * shake, 0f) * gun;
        }

        // 손이 지날 길: 지금 애니메이션의 손 자리 → 옆으로 벌린 호 → 관자놀이 (2차 베지어)
        Vector3 start = _hand.position;
        Vector3 shoulder = _upperArm.position;
        Vector3 arc = shoulder + right * arcPoint.x + Vector3.up * arcPoint.y + fwd * arcPoint.z;
        Quaternion startRot = _hand.rotation;
        Vector3 pole = right * elbow.x + Vector3.up * elbow.y + fwd * elbow.z;
        // 손목을 곧게: 애니메이션의 손목 각도(아래팔 대비 손)를 그대로 두면 아래팔이 놓여야 할 방향이 정해짐.
        // 그쪽으로 팔꿈치를 보내고 아래팔을 비틀어서, 손목이 꺾이지 않게 함 (전에는 손목만 돌려서 손이 꺾여 겹쳐 보였음)
        Quaternion wristLocal = Quaternion.Inverse(_foreArm.rotation) * _hand.rotation;
        Vector3 foreLocal = _foreArm.InverseTransformDirection(_hand.position - _foreArm.position);
        float foreLength = foreLocal.magnitude;
        foreLocal = foreLocal.normalized;
        float wristWeight = Ease(raise * 2f);
        for (int i = 0; i < 3; i++)
        {
            // 총구 방향을 맞춘 손 방향, 그때 손 → 총구 거리만큼 손을 비켜 끝 자리를 정함
            Quaternion endRot = gun * Quaternion.Inverse(_muzzle.rotation) * _hand.rotation;
            _hand.rotation = endRot;
            Vector3 end = target - (_muzzle.position - _hand.position);
            float u = travel;
            Vector3 handTarget = (1f - u) * (1f - u) * start + 2f * (1f - u) * u * arc + u * u * end;
            Quaternion handWanted = Quaternion.Slerp(startRot, endRot, wristWeight);
            Quaternion foreWanted = handWanted * Quaternion.Inverse(wristLocal);
            Vector3 idealElbow = handTarget - (foreWanted * foreLocal) * foreLength;
            Vector3 toElbow = idealElbow - shoulder;
            Vector3 bend = toElbow.sqrMagnitude > 1e-4f ? toElbow.normalized + pole.normalized * 0.2f : pole;
            GunFirePose.TwoBone(_upperArm, _foreArm, _hand, handTarget, bend);
            // 아래팔을 제 축으로 비틀어 손등 방향을 맞춤 (너무 많이 비틀면 살이 꼬이니 제한)
            Vector3 axis = (_hand.position - _foreArm.position).normalized;
            Quaternion delta = foreWanted * Quaternion.Inverse(_foreArm.rotation);
            Vector3 v = new Vector3(delta.x, delta.y, delta.z);
            Vector3 along = axis * Vector3.Dot(v, axis);
            Quaternion twist = new Quaternion(along.x, along.y, along.z, delta.w);
            if (twist.x * twist.x + twist.y * twist.y + twist.z * twist.z + twist.w * twist.w > 1e-8f)
            {
                twist.Normalize();
                twist.ToAngleAxis(out float angle, out Vector3 twistAxis);
                if (angle > 180f) angle -= 360f;
                _foreArm.rotation = Quaternion.AngleAxis(Mathf.Clamp(angle, -maxTwist, maxTwist), twistAxis) * _foreArm.rotation;
            }
        }
        Quaternion finalRot = gun * Quaternion.Inverse(_muzzle.rotation) * _hand.rotation;
        _hand.rotation = Quaternion.Slerp(startRot, finalRot, wristWeight);

        // 원래 자세와 weight만큼 섞음 (부모부터 차례로)
        var to = new Quaternion[bones.Length];
        for (int i = 0; i < bones.Length; i++) to[i] = bones[i] ? bones[i].localRotation : Quaternion.identity;
        for (int i = 0; i < bones.Length; i++)
            if (bones[i]) bones[i].localRotation = Quaternion.Slerp(from[i], to[i], weight);
    }

    static float Ease(float x)
    {
        x = Mathf.Clamp01(x);
        return x * x * (3f - 2f * x);
    }
}
