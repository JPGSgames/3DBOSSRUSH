using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 마법 빔을 쏠 때만 나오는 C의 전용 동작 "두 손으로 버티기" (BeamSkill이 붙이고 시간을 정함).
/// Blender에서 만든 클립 `Resources/Beam/BeamShot`(60 fps)을 Animator 위에 겹쳐 재생합니다.
/// - 클립은 정면 수평으로 쏘는 동작이라, 위아래로 겨눈 만큼 허리와 두 팔을 나눠 굽힙니다. 좌우는 BeamSkill이 몸을 돌려 맞춥니다.
/// - 모으다가 클릭해 일찍 쏘면 클립을 건너뛰고, 그 사이를 짧게 섞습니다.
/// - 빔이 끝나면 총을 거두는 동작이 이어지고, 그동안 움직이면 다리가, 쏘거나 구르면 몸 전체가 바로 풀립니다.
/// 클립을 만든 방법은 docs/CHARACTER_C.md "빔 쏘기 클립". 시간은 모두 임시 값입니다.
/// </summary>
[DefaultExecutionOrder(58)] // CCharacterAnim(50) · CardFlickPose(57) 뒤, 총을 겨누는 GunFirePose(60) 앞
public class BeamPose : MonoBehaviour
{
    // 클립에서 정해진 시간 (초). Tools/Blender/build_beam.py의 CHARGE · FIRE · STOP
    const float ChargedAt = 72f / 60f, FireAt = 120f / 60f, StopAt = 242f / 60f;
    const float FadeIn = 0.12f, FadeOut = 0.3f, CutOff = 0.16f, LegFade = 0.2f, JumpBlend = 0.09f;

    [Header("빔이 뿜는 바람 (임시 값)")]
    [Tooltip("터져 나오는 순간 망토 · 머리카락을 뒤로 미는 바람 (m/s)")]
    public float blastWind = 9f;
    [Tooltip("빔을 쏘는 동안 이어지는 바람 (m/s)")]
    public float beamWind = 5f;

    BeamSkill _skill;
    SimplePlayerMover _mover;
    GunFirePose _fire;
    CardFlickPose _card;
    CCostumeSprings _springs;
    AnimationClip _clip;
    Transform[] _all, _upper, _lower;
    Quaternion[] _saved, _shown, _from;
    Vector3[] _savedAt;
    Vector3 _hipsShown, _hipsFrom;
    readonly Dictionary<Transform, int> _index = new Dictionary<Transform, int>();
    readonly Dictionary<string, Transform> _bones = new Dictionary<string, Transform>();
    float _weight, _legs, _at, _mix, _pitch;
    bool _playing, _windy;

    /// <summary>빔 동작이 몸에 걸려 있음 (팔 흔들림을 줄이는 CGunArmSteady가 이 동안 쉼)</summary>
    public bool Playing => _weight > 0f;

    void Awake()
    {
        _skill = GetComponentInParent<BeamSkill>();
        _mover = GetComponentInParent<SimplePlayerMover>();
        Load("Beam/BeamShot");
        Transform armature = transform.Find("Armature");
        if (!_clip || !armature || !_mover || !_skill)
        {
            Debug.LogWarning("BeamPose: 클립(Resources/Beam/BeamShot)이나 뼈대를 찾지 못해 빔 동작이 나오지 않습니다.", this);
            enabled = false;
            return;
        }
        // 클립은 모델 뿌리와 Armature도 건드리므로 그것까지 되돌림
        var all = new List<Transform> { transform };
        all.AddRange(armature.GetComponentsInChildren<Transform>(true));
        _all = all.ToArray();
        _saved = new Quaternion[_all.Length];
        _shown = new Quaternion[_all.Length];
        _from = new Quaternion[_all.Length];
        _savedAt = new Vector3[_all.Length];
        var upper = new List<Transform>();
        var lower = new List<Transform>();
        for (int i = 0; i < _all.Length; i++)
        {
            Transform b = _all[i];
            if (i == 0 || b == armature || b.GetComponent<Renderer>()) continue;   // 메시와 이름이 같은 뼈가 있음
            string n = b.name;
            if (IsLower(n)) lower.Add(b);
            else if (n is "spine.001" or "spine" or "neck" or "head" || IsArm(n)) upper.Add(b);
            else continue;
            _index[b] = i;
            _bones[n] = b;
        }
        _upper = upper.ToArray();
        _lower = lower.ToArray();
        foreach (string n in new[] { "hips", "spine.001", "spine", "neck", "head", "upper_arm.L", "fore_arm.L", "hand.L", "upper_arm.R", "hand.R" })
        {
            if (_bones.ContainsKey(n)) continue;
            Debug.LogWarning($"BeamPose: 뼈 {n}을(를) 찾지 못해 빔 동작이 나오지 않습니다.", this);
            enabled = false;
            return;
        }
    }

    void Load(string path)
    {
        foreach (var clip in Resources.LoadAll<AnimationClip>(path))
            if (!clip.name.StartsWith("__preview")) _clip = clip;
    }

    static bool IsLower(string n) => n == "hips" || n.StartsWith("tight.") || n.StartsWith("leg.") || n.StartsWith("foot.") || n.StartsWith("toe.");
    static bool IsArm(string n) => n.StartsWith("shoulder.") || n.StartsWith("upper_arm.") || n.StartsWith("fore_arm.") || n.StartsWith("hand.")
        || n.StartsWith("palm.") || n.StartsWith("f_") || n.StartsWith("thumb.");

    void OnDisable()
    {
        _playing = false;
        _weight = _legs = _mix = 0f;
        StopWind();
    }

    /// <summary>빔의 단계를 클립의 자리로 바꿈. 빔 시간을 바꿔도 발사와 끝이 클립과 맞음</summary>
    float ClipTime()
    {
        float fired = _skill.FireTime;
        if (fired < 0f) return _skill.ChargeProgress * ChargedAt + _skill.AimProgress * (FireAt - ChargedAt);
        float beam = Mathf.Max(0.05f, _skill.extendTime + _skill.holdTime);
        return fired < beam ? FireAt + fired / beam * (StopAt - FireAt) : StopAt + fired - beam;
    }

    /// <summary>빔이 끝난 뒤 총을 거두는 동작을 끊을 일이 생김</summary>
    bool Interrupted()
    {
        if (!_fire) TryGetComponent(out _fire);   // 둘 다 플레이 중에 붙음
        if (!_card) TryGetComponent(out _card);
        return _mover.Airborne || _mover.Sliding || _mover.Dodging
            || _fire && (_fire.Weight > 0.05f || _fire.ClipActive || _fire.suppress > 0f)
            || _card && _card.time >= 0f;
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        bool beam = _skill.Active;
        if (beam)
        {
            float at = ClipTime();
            if (!_playing) { _playing = true; _mix = 0f; }
            else if (_weight > 0f && at - _at > dt + 0.04f)   // 클릭해 일찍 쏨: 지금 자세에서 이어 감
            {
                _shown.CopyTo(_from, 0);
                _hipsFrom = _hipsShown;
                _mix = 1f;
            }
            _at = at;
            _pitch = -Mathf.Asin(Mathf.Clamp(_skill.BeamDirection.y, -1f, 1f)) * Mathf.Rad2Deg;
        }
        else if (_playing)
        {
            bool finished = _at >= StopAt - 0.05f;   // 아니면 맞거나 메뉴가 열려 빔이 끊긴 것
            _at += finished ? dt : 0f;
            if (!finished || _at >= _clip.length || Interrupted()) _playing = false;
        }
        if (_mover.Down) _playing = false;

        float goal = _playing ? Mathf.Clamp01((_clip.length - _at) / FadeOut) : 0f;
        _weight = Mathf.MoveTowards(_weight, goal, dt / (goal < _weight ? CutOff : FadeIn));
        _legs = Mathf.MoveTowards(_legs, _playing && !_mover.Airborne && _mover.Speed < 0.5f ? 1f : 0f, dt / LegFade);
        _mix = Mathf.MoveTowards(_mix, 0f, dt / JumpBlend);
        Wind(beam);
        if (_weight <= 0f) return;

        for (int i = 0; i < _all.Length; i++)
        {
            _saved[i] = _all[i].localRotation;
            _savedAt[i] = _all[i].localPosition;
        }
        Vector3 scale = transform.localScale, armatureScale = _all[1].localScale;
        _clip.SampleAnimation(gameObject, Mathf.Min(_at, _clip.length));
        transform.localScale = scale;
        _all[1].localScale = armatureScale;

        float mix = Mathf.SmoothStep(0f, 1f, _mix);
        float w = Mathf.SmoothStep(0f, 1f, _weight), low = w * Mathf.SmoothStep(0f, 1f, _legs);
        Blend(_upper, w, mix);
        Blend(_lower, low, mix);
        Transform hips = _bones["hips"];
        _hipsShown = Vector3.Lerp(hips.localPosition, _hipsFrom, mix);
        _savedAt[_index[hips]] = Vector3.Lerp(_savedAt[_index[hips]], _hipsShown, low);
        for (int i = 0; i < _all.Length; i++)
        {
            _all[i].localRotation = _saved[i];
            _all[i].localPosition = _savedAt[i];
        }
        Tilt(w);
    }

    void Blend(Transform[] bones, float weight, float mix)
    {
        foreach (var b in bones)
        {
            int i = _index[b];
            _shown[i] = mix > 0f ? Quaternion.Slerp(b.localRotation, _from[i], mix) : b.localRotation;
            _saved[i] = Quaternion.Slerp(_saved[i], _shown[i], weight);
        }
    }

    static float Ramp(float from, float to, float x) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, x));

    /// <summary>위아래로 겨눈 만큼 허리 · 가슴 · 두 팔을 나눠 굽힘. 왼손은 총에서 떨어지지 않게 다시 맞춤</summary>
    void Tilt(float weight)
    {
        float angle = _pitch * weight * Ramp(32f / 60f, 46f / 60f, _at) * (1f - Ramp(StopAt, StopAt + 14f / 60f, _at));
        if (Mathf.Abs(angle) < 0.05f) return;
        Transform hand = _bones["hand.L"], upper = _bones["upper_arm.L"], lower = _bones["fore_arm.L"];
        Transform held = _bones["hand.R"];
        Quaternion back = Quaternion.Inverse(held.rotation), turned = back * hand.rotation;
        Vector3 at = back * (hand.position - held.position);

        Vector3 axis = _mover.transform.right;
        Turn("spine.001", axis, angle * 0.28f);
        Turn("spine", axis, angle * 0.27f);
        Turn("neck", axis, angle * 0.08f);
        Turn("head", axis, angle * 0.10f);
        Turn("upper_arm.R", axis, angle * 0.45f);
        Turn("upper_arm.L", axis, angle * 0.45f);

        float grip = Ramp(20f / 60f, 32f / 60f, _at) * (1f - Ramp(StopAt + 8f / 60f, StopAt + 26f / 60f, _at));   // 클립에서 왼손이 총을 감싸는 동안
        if (grip <= 0f) return;
        Vector3 pole = lower.position - (upper.position + hand.position) * 0.5f;
        Quaternion wanted = Quaternion.Slerp(hand.rotation, held.rotation * turned, grip);
        GunFirePose.TwoBone(upper, lower, hand, Vector3.Lerp(hand.position, held.position + held.rotation * at, grip), pole);
        hand.rotation = wanted;
    }

    void Turn(string bone, Vector3 axis, float degrees)
    {
        Transform b = _bones[bone];
        b.rotation = Quaternion.AngleAxis(degrees, axis) * b.rotation;
    }

    /// <summary>빔이 나가는 동안 망토와 머리카락이 뒤로 날림</summary>
    void Wind(bool beam)
    {
        float fired = beam ? _skill.FireTime : -1f;
        if (fired < 0f || _at > StopAt) { StopWind(); return; }
        if (!_springs && !TryGetComponent(out _springs)) return;   // CCharacterAnim이 플레이 중에 붙임
        Vector3 back = -_skill.BeamDirection;
        back.y = 0f;
        float gust = 1f + 0.25f * Mathf.Sin(fired * 9f) * Mathf.Sin(fired * 5.3f + 1f);
        _springs.breeze = back.normalized * (Mathf.Lerp(beamWind, blastWind, Mathf.Exp(-fired * 7f)) * gust);
        _springs.flutterBoost = 0.8f;
        _windy = true;
    }

    void StopWind()
    {
        if (_windy && _springs) { _springs.breeze = Vector3.zero; _springs.flutterBoost = 0f; }
        _windy = false;
    }
}
