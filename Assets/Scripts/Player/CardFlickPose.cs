using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 왼손 검지와 중지에 카드를 끼워 얼굴 옆에 세웠다가, 몸이 먼저 풀리고 손목이 마지막에 넘어가며 날리는 동작 (EyeCardThrow가 씀).
/// Blender에서 만든 클립 `Resources/EyeCard/CardFlick`(60 fps, 140프레임)을 Animator 위에 겹쳐 재생합니다.
/// - 오른팔(총)과 의상 · 머리카락 뼈는 건드리지 않습니다. 오른팔은 그 뒤에 도는 GunFirePose가 카드를 겨누게 합니다.
/// - 움직이다가 던지면 다리는 멈춘 뒤에 클립을 따라갑니다.
/// 클립을 만든 방법은 docs/CHARACTER_C.md "카드 던지기 클립". 시간은 모두 임시 값입니다.
/// </summary>
[DefaultExecutionOrder(57)] // CCharacterAnim(50) · AimWalkPose(55) 뒤, 오른팔을 겨누는 GunFirePose(60) 앞
public class CardFlickPose : MonoBehaviour
{
    // 클립에서 정해진 시간 (초). Tools/Blender/build_card.py의 SHOW · RELEASE
    public const float ShowTime = 15f / 60f, ReleaseTime = 42f / 60f;
    const float FadeIn = 0.14f, FadeOut = 0.3f, LegFade = 0.2f;

    /// <summary>클립의 자리 (초). 0보다 작으면 재생하지 않음 (도중에 멈추면 지금 자세에서 풀림)</summary>
    [System.NonSerialized] public float time = -1f;

    SimplePlayerMover _mover;
    AnimationClip _clip;
    Transform[] _all, _upper, _lower;
    Quaternion[] _saved;
    Vector3[] _savedAt;
    readonly Dictionary<Transform, int> _index = new Dictionary<Transform, int>();
    Transform _hand, _index1, _index2, _index3, _middle1, _middle2, _middle3, _pinky1, _hips;
    float _weight, _legs, _at;

    public float Length => _clip ? _clip.length : 0f;

    void Awake()
    {
        _mover = GetComponentInParent<SimplePlayerMover>();
        foreach (var clip in Resources.LoadAll<AnimationClip>("EyeCard/CardFlick"))
            if (!clip.name.StartsWith("__preview")) _clip = clip;
        Transform armature = transform.Find("Armature");
        if (!_clip || !armature || !_mover)
        {
            Debug.LogWarning("CardFlickPose: 클립(Resources/EyeCard/CardFlick)이나 뼈대를 찾지 못해 카드 던지기 동작이 나오지 않습니다.", this);
            enabled = false;
            return;
        }
        // 클립은 모델 뿌리와 Armature도 건드리므로 그것까지 되돌림
        var all = new List<Transform> { transform };
        all.AddRange(armature.GetComponentsInChildren<Transform>(true));
        _all = all.ToArray();
        _saved = new Quaternion[_all.Length];
        _savedAt = new Vector3[_all.Length];
        var upper = new List<Transform>();
        var lower = new List<Transform>();
        for (int i = 0; i < _all.Length; i++)
        {
            Transform b = _all[i];
            if (i == 0 || b == armature || b.GetComponent<Renderer>()) continue;   // 메시와 이름이 같은 뼈가 있음
            string n = b.name;
            if (IsLower(n)) lower.Add(b);
            else if (n is "spine.001" or "spine" or "neck" or "head" || n.EndsWith(".L") && IsLeftArm(n)) upper.Add(b);
            else continue;
            _index[b] = i;
            switch (n)
            {
                case "hips": _hips = b; break;
                case "hand.L": _hand = b; break;
                case "f_index.01.L": _index1 = b; break;
                case "f_index.02.L": _index2 = b; break;
                case "f_index.03.L": _index3 = b; break;
                case "f_middle.01.L": _middle1 = b; break;
                case "f_middle.02.L": _middle2 = b; break;
                case "f_middle.03.L": _middle3 = b; break;
                case "f_pinky.01.L": _pinky1 = b; break;
            }
        }
        _upper = upper.ToArray();
        _lower = lower.ToArray();
        if (_hips && _hand && _index1 && _index2 && _index3 && _middle1 && _middle2 && _middle3 && _pinky1) return;
        Debug.LogWarning("CardFlickPose: 왼손 손가락 뼈를 찾지 못해 카드 던지기 동작이 나오지 않습니다.", this);
        enabled = false;
    }

    static bool IsLower(string n) => n == "hips" || n.StartsWith("tight.") || n.StartsWith("leg.") || n.StartsWith("foot.") || n.StartsWith("toe.");
    static bool IsLeftArm(string n) => n.StartsWith("shoulder.") || n.StartsWith("upper_arm.") || n.StartsWith("fore_arm.") || n.StartsWith("hand.")
        || n.StartsWith("palm.") || n.StartsWith("f_") || n.StartsWith("thumb.");

    /// <summary>검지와 중지 사이에 끼운 카드의 자리. height = 카드의 높이 (m), pulled = 카드를 뽑아 올린 정도 (0~1)</summary>
    public void Hold(float height, float pulled, out Vector3 at, out Quaternion rotation)
    {
        Vector3 up = ((_index3.position - _index2.position).normalized + (_middle3.position - _middle2.position).normalized).normalized;
        Vector3 along = (_middle1.position - _hand.position).normalized;
        Vector3 face = Vector3.ProjectOnPlane(Vector3.ProjectOnPlane(_index1.position - _pinky1.position, along), up).normalized;
        up = Quaternion.AngleAxis(14f, face) * up;   // 바깥으로 조금 기욺
        at = (_index3.position + _middle3.position) * 0.5f + up * (height * (0.5f * pulled - 0.1f));
        rotation = Quaternion.LookRotation(face, up);
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        bool playing = time >= 0f && time < _clip.length;
        float goal = playing ? Mathf.Clamp01((_clip.length - time) / FadeOut) : 0f;
        _weight = goal < _weight ? Mathf.MoveTowards(_weight, goal, dt / 0.1f) : Mathf.MoveTowards(_weight, goal, dt / FadeIn);
        _legs = Mathf.MoveTowards(_legs, playing && _mover.Speed < 0.5f ? 1f : 0f, dt / LegFade);
        if (_weight <= 0f) return;
        _at = Mathf.Min(playing ? time : _at + dt, _clip.length);

        for (int i = 0; i < _all.Length; i++)
        {
            _saved[i] = _all[i].localRotation;
            _savedAt[i] = _all[i].localPosition;
        }
        Vector3 scale = transform.localScale, armatureScale = _all[1].localScale;
        _clip.SampleAnimation(gameObject, _at);
        transform.localScale = scale;
        _all[1].localScale = armatureScale;

        float w = Mathf.SmoothStep(0f, 1f, _weight), low = w * Mathf.SmoothStep(0f, 1f, _legs);
        foreach (var b in _upper) _saved[_index[b]] = Quaternion.Slerp(_saved[_index[b]], b.localRotation, w);
        foreach (var b in _lower) _saved[_index[b]] = Quaternion.Slerp(_saved[_index[b]], b.localRotation, low);
        int hips = _index[_hips];
        _savedAt[hips] = Vector3.Lerp(_savedAt[hips], _hips.localPosition, low);
        for (int i = 0; i < _all.Length; i++)
        {
            _all[i].localRotation = _saved[i];
            _all[i].localPosition = _savedAt[i];
        }
    }
}
