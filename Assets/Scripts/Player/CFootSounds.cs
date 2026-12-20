using UnityEngine;

/// <summary>
/// 캐릭터 C의 발소리. 클립마다 시각을 적어 두지 않고, 화면에 보이는 발이 바닥에 닿는 순간을 보고 냅니다:
/// 발이 raise보다 높이 들렸다가 touch 아래로 내려오면 한 걸음. 그래서 작은 걸음 · 조준 걸음 · 달리기 · 전력질주 ·
/// 출발 · 정지가 모두 같은 코드로 맞고, 클립이나 재생 속도를 바꿔도 따라옵니다. 조금만 든 발은 살살 딛는 소리가 납니다.
/// 점프 · 착지 · 슬라이딩 · 급반전이 시작하는 소리는 이동 코드(SimplePlayerMover)가 내고, 그동안 여기서는 쉽니다.
/// 슬라이딩에서 일어설 때와, 맞아 쓰러져 몸이 바닥에 닿을 때의 소리도 여기서 냅니다.
/// CCharacterAnim이 Start에서 자동으로 붙이므로 씬을 고칠 필요가 없습니다.
/// </summary>
[DefaultExecutionOrder(95)] // 자세가 다 정해진 뒤 (CPoseInertia 90)
public class CFootSounds : MonoBehaviour
{
    [Header("발이 닿는 순간 (임시 값)")]
    [Tooltip("이만큼 들려야 발을 뗀 것으로 침 (m). 톡 누른 작은 걸음은 발이 1.5~3 cm만 들림")]
    public float raise = 0.012f;
    [Tooltip("여기까지 내려오면 디딘 것으로 침 (m). 조금만 든 발은 든 높이의 0.3배까지 내려와야 함")]
    public float touch = 0.02f;
    [Tooltip("이 높이(m)까지 든 발부터 제 크기로 들림. 그보다 조금 들면 작게")]
    public float fullLift = 0.06f;
    [Tooltip("착지 · 슬라이딩이 끝난 뒤 이만큼(초)은 걸음 소리를 내지 않음. 그 소리에 이미 발이 들어 있음")]
    public float restAfter = 0.12f;

    [Header("빠르기 (m/s, 임시 값)")]
    [Tooltip("이보다 느리면 살살 걷는 소리")]
    public float walkBelow = 3f;
    [Tooltip("이 빠르기부터 달리는 소리를 다 냄")]
    public float runFull = 7f;

    const float MinGap = 0.09f;      // 두 발이 거의 같이 닿거나 발이 바닥에서 떨 때 겹치지 않게 (초)
    const float LyingBelow = 0.22f;  // 골반이 선 높이의 이 비율보다 낮아지면 몸이 바닥에 닿은 것 (무릎만 닿은 때는 0.38, 누우면 0.14)

    CCharacterAnim _anim;
    SimplePlayerMover _mover;
    CharacterController _body;
    Transform _hips;
    float _standing;                 // 서 있을 때 골반의 높이 (m)
    readonly float[] _peak = new float[2];   // 발을 떼고 나서 가장 높이 든 높이 (m)
    float _quietUntil, _steppedAt = -1f;
    bool _wasLow, _wasUp, _fell;

    void Start()
    {
        TryGetComponent(out _anim);
        _mover = GetComponentInParent<SimplePlayerMover>();
        _body = GetComponentInParent<CharacterController>();
        foreach (var t in GetComponentsInChildren<Transform>()) if (t.name == "hips") { _hips = t; break; }
        if (!_anim || !_mover || !_body) enabled = false;
    }

    void LateUpdate()
    {
        if (Time.deltaTime <= 0f) return; // 일시정지
        string shown = _anim.Shown;
        Falling(shown);

        bool low = _mover.Dodging, gettingUp = shown == "GetUp";
        if (_wasLow && _mover.Rising || gettingUp && !_wasUp) Sfx.Play("Player_Rise");
        _wasLow = low;
        _wasUp = gettingUp;

        if (low || _mover.Airborne || _mover.Sliding || _mover.riding || _mover.inputLocked || _mover.Down && !gettingUp)
            _quietUntil = Time.time + restAfter;
        for (int side = 0; side < 2; side++)
        {
            float lift = _anim.FootLift(side);
            float peak = _peak[side] = Mathf.Max(_peak[side], lift);
            if (lift > Mathf.Min(touch, peak * 0.3f)) continue;
            _peak[side] = 0f;
            if (peak > raise && Time.time >= _quietUntil && Time.time - _steppedAt >= MinGap)
                Step(shown, Mathf.Lerp(0.5f, 1f, Mathf.InverseLerp(raise, fullLift, peak)));
        }
    }

    void Step(string shown, float volume)
    {
        _steppedAt = Time.time;
        Vector3 velocity = _body.velocity;
        velocity.y = 0f;
        float speed = velocity.magnitude;
        if (shown == "Idle" || shown == "GetUp" || shown == "Land" || shown.EndsWith("Settle")) Sfx.Play("Foot_Scuff", volume); // 발을 모음
        else if (_anim.SprintBlend > 0.5f) Sfx.Play("Step_Sprint", volume);
        else if (speed < walkBelow || shown.StartsWith("Aim")) Sfx.Play("Step_Walk", volume);
        else Sfx.Play("Step_Run", volume * Mathf.Lerp(0.7f, 1f, Mathf.InverseLerp(walkBelow, runFull, speed)));
    }

    // 맞아 쓰러질 때: 골반이 바닥 가까이 내려오는 순간에 한 번
    void Falling(string shown)
    {
        if (!_hips) return;
        float height = _hips.position.y - transform.parent.position.y;
        if (shown == "Idle" && !_mover.Airborne) _standing = Mathf.Max(_standing, height);
        if (!_mover.Down) _fell = false;
        else if (!_fell && shown != "GetUp" && height < _standing * LyingBelow)
        {
            _fell = true;
            Sfx.Play("Player_Fall");
        }
    }
}
