using UnityEngine;

/// <summary>
/// 캐릭터 C의 애니메이션. 이동 코드(SimplePlayerMover)가 움직이고, 여기서는 그에 맞는 동작을 고릅니다.
/// - Idle: 대기
/// - Run (GunRun): 달리기. 실제 속도에 맞춰 재생
/// - RunStart: 제자리에서 출발. 시계가 아니라 출발 후 이동한 거리로 재생 위치를 정해 디딘 발이 미끄러지지 않음
/// - RunStop0..7: 달리다 멈추기. 달리기 주기의 어느 지점에서 뗐는지에 맞는 것을 골라, 지금 속도로 재생 위치를 정함
/// - StopSettle: 멈춘 뒤 대기 자세로 돌아오기. 시계대로
/// 락온 중 옆걸음 · 뒷걸음에는 출발 · 정지 클립을 쓰지 않습니다. 점프 · 급반전 클립은 연결하지 않았습니다.
/// 출발 · 정지의 계산은 원본 프로젝트(c-unity)의 PlayerAnimBridge에서 가져왔습니다. (docs/CHARACTER_C.md)
/// </summary>
[RequireComponent(typeof(Animator))]
[DefaultExecutionOrder(50)] // 이동 코드가 움직인 뒤, Animator가 계산하기 전
public class CCharacterAnim : MonoBehaviour
{
    [Tooltip("GunRun 클립이 만들어진 속도 (m/s, 키 1.8 m 기준)")]
    public float runClipSpeed = 5.9f;

    // 출발 · 정지 클립이 만들어진 값. 클립을 다시 만들지 않으면 바꾸지 않습니다.
    const float ClipTopSpeed = 7f, ClipAccelTime = 1f, ClipStopDecel = 14f;
    const float RunLength = 36f / 60f, StartLength = 60f / 60f, StopLength = 40f / 60f, SettleLength = 20f / 60f;
    const int Stops = 8;

    // (RunStart 안의 시각, 그때의 달리기 주기 위치). 마지막 지점에서 Run으로 이어짐
    static readonly Vector2[] StartKeys =
        { new(0f, -0.05f), new(0.35f, 0.5f), new(0.567f, 1f), new(0.783f, 1.5f), new(1f, 2f) };

    // 달리기 / 대기를 가르는 속도 (m/s). 두 값을 다르게 두어 경계에서 깜빡이지 않게 함
    const float RunAbove = 0.6f, IdleBelow = 0.4f;
    const float StartBelow = 2f;     // 이보다 느릴 때만 출발 동작을 시작 (m/s)
    const float StopShare = 0.7f;    // 최고 속도의 이 비율보다 빠를 때 떼면 정지 동작

    static readonly int RunSpeedId = Animator.StringToHash("RunSpeed");
    static readonly int StartTimeId = Animator.StringToHash("StartTime");
    static readonly int StopTimeId = Animator.StringToHash("StopTime");
    static readonly string[] StopStates =
        { "RunStop0", "RunStop1", "RunStop2", "RunStop3", "RunStop4", "RunStop5", "RunStop6", "RunStop7" };

    Animator _animator;
    CharacterController _body;
    SimplePlayerMover _mover;

    string _shown = "Idle";
    float _startDist;             // 출발 후 이동한 거리 (m)
    float _stopTime, _stopPhase;  // 정지 클립 안의 시각, 그 클립이 갈라져 나온 달리기 주기 위치
    float _settleTime;

    /// <summary>지금 보여주는 동작 이름</summary>
    public string Shown => _shown;

    float RunCycle => runClipSpeed * RunLength;   // 달리기 한 주기에 이동하는 거리 (m)
    float StopAbove => StopShare * _mover.moveSpeed;

    void Start()
    {
        _animator = GetComponent<Animator>();
        _body = GetComponentInParent<CharacterController>();
        _mover = GetComponentInParent<SimplePlayerMover>();
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (_mover == null || dt <= 0f) return; // 일시정지

        Vector3 velocity = _body.velocity;
        velocity.y = 0f;
        float speed = velocity.magnitude;
        // 너무 느리게 재생하면 슬로 모션처럼 보여서 하한을 둠
        _animator.SetFloat(RunSpeedId, Mathf.Clamp(speed / runClipSpeed, 0.5f, 2f));

        bool pushing = _mover.Pushing;
        // 앞으로 가는 중인지. 방향 전환 중에는 몸이 아직 돌고 있으므로, 옆걸음일 때만 따짐
        bool forward = !_mover.Strafing || Vector3.Dot(velocity, _mover.transform.forward) > 0.7f * speed;
        bool blocked = pushing && speed < IdleBelow && _mover.Speed >= StartBelow; // 벽에 막혀 제자리
        bool fromStand = pushing && forward && speed > 0.01f && _mover.Speed < StartBelow;

        if (_shown == "RunStart") Starting(speed, pushing, forward, blocked, dt);
        else if (_shown.StartsWith("RunStop")) Stopping(speed, pushing, forward, dt);
        else if (_shown == "StopSettle") Settling(speed, pushing, fromStand, dt);
        else if (_shown == "Run")
        {
            if (!pushing && forward && speed >= StopAbove) Brake(RunPhase(), speed, dt);
            else if (speed <= IdleBelow)
            {
                if (fromStand) Push(speed, dt, 0.08f);
                else Cross("Idle", 0.25f);
            }
        }
        else // Idle
        {
            if (fromStand) Push(speed, dt, 0.08f);
            else if (speed > RunAbove && (pushing || speed >= StopAbove)) Cross("Run", 0.17f);
        }
    }

    // ---------------- 출발 ----------------

    // 가속 곡선 v = top (1 - (1 - t/T)^2) 을 따라 t초에 이동한 거리
    static float StartDist(float time)
    {
        float s = Mathf.Clamp01(time / ClipAccelTime);
        return ClipTopSpeed * ClipAccelTime * (s * s - s * s * s / 3f);
    }

    // 위의 역함수: dist만큼 이동했을 때의 클립 시각
    static float StartTime(float dist)
    {
        float d = Mathf.Clamp(dist / (ClipTopSpeed * ClipAccelTime), 0f, 2f / 3f);
        float u = 2f * Mathf.Cos(Mathf.Acos(Mathf.Clamp(1.5f * d - 1f, -1f, 1f)) / 3f - 2f * Mathf.PI / 3f);
        return ClipAccelTime * Mathf.Clamp01(1f - u);
    }

    // 출발 클립의 time초 지점이 달리기 주기의 어디에 해당하는지 (StartKeys를 부드럽게 이음)
    float StartPhase(float time)
    {
        var k = StartKeys;
        int n = k.Length, i = 0;
        time = Mathf.Clamp(time, k[0].x, k[n - 1].x);
        while (i < n - 2 && time > k[i + 1].x) i++;
        float Slope(int j) => j == 0 ? (k[1].y - k[0].y) / (k[1].x - k[0].x)
            : j == n - 1 ? ClipTopSpeed / RunCycle
            : (k[j + 1].y - k[j - 1].y) / (k[j + 1].x - k[j - 1].x);
        float h = k[i + 1].x - k[i].x, s = (time - k[i].x) / h, s2 = s * s, s3 = s2 * s;
        return (2f * s3 - 3f * s2 + 1f) * k[i].y + (s3 - 2f * s2 + s) * h * Slope(i)
             + (-2f * s3 + 3f * s2) * k[i + 1].y + (s3 - s2) * h * Slope(i + 1);
    }

    void Push(float speed, float dt, float fade)
    {
        float s = 1f - Mathf.Sqrt(Mathf.Max(0f, 1f - speed / ClipTopSpeed));
        _startDist = StartDist(s * ClipAccelTime) + 0.5f * speed * dt;
        _animator.SetFloat(StartTimeId, Mathf.Clamp01(StartTime(_startDist) / StartLength));
        Cross("RunStart", fade);
    }

    void Starting(float speed, bool pushing, bool forward, bool blocked, float dt)
    {
        float before = _startDist;
        _startDist += speed * dt;
        if (!pushing)
        {
            if (forward && speed >= StopAbove) Brake(StartPhase(StartTime(before)), speed, dt);
            else Cross("Idle", 0.2f);
            return;
        }
        if (blocked) { Cross("Idle", 0.2f); return; }
        if (!forward) { Cross("Run", 0.15f); return; }

        float end = StartDist(StartLength);
        if (_startDist < end) _animator.SetFloat(StartTimeId, StartTime(_startDist) / StartLength);
        else Cut("Run", Mathf.Repeat(StartKeys[StartKeys.Length - 1].y + (_startDist - end) / RunCycle, 1f));
    }

    // ---------------- 정지 ----------------

    // 줄어든 속도에 해당하는 정지 클립 시각. 반 프레임을 더해 이동 코드와 거리를 맞춤
    static float BrakeTime(float speed, float dt) =>
        (ClipTopSpeed - Mathf.Min(speed, ClipTopSpeed)) / ClipStopDecel + 0.5f * dt;

    // 정지 클립이 time초까지 이동한 거리
    static float Braked(float time)
    {
        float s = Mathf.Min(time, ClipTopSpeed / ClipStopDecel);
        return ClipTopSpeed * s - 0.5f * ClipStopDecel * s * s;
    }

    // 달리다 키를 뗌: 지금 달리기 자세와 가장 가까운 정지 클립을 고름
    void Brake(float phase, float speed, float dt)
    {
        _stopTime = BrakeTime(speed, dt);
        float leaves = Mathf.Repeat(phase + (speed * dt - Braked(_stopTime)) / RunCycle, 1f);
        int k = Mathf.RoundToInt(leaves * Stops) % Stops;
        _stopPhase = k / (float)Stops;
        _animator.SetFloat(StopTimeId, _stopTime / StopLength);
        Cross(StopStates[k], 0.06f);
    }

    void Stopping(float speed, bool pushing, bool forward, float dt)
    {
        if (pushing) // 다 멈추기 전에 다시 누름
        {
            if (forward && speed < StartBelow && _mover.Speed < StartBelow) Push(speed, dt, 0.18f);
            else
            {
                float phase = _stopPhase + Braked(_stopTime) / RunCycle;
                Cross("Run", 0.12f, Mathf.Repeat(phase, 1f) * RunLength);
            }
            return;
        }
        _stopTime = speed > 0.05f ? BrakeTime(speed, dt) : _stopTime + dt;
        if (_stopTime < StopLength) _animator.SetFloat(StopTimeId, _stopTime / StopLength);
        else
        {
            _settleTime = 0f;
            Cut("StopSettle", 0f); // 정지 클립 마지막 자세에서 이어짐
        }
    }

    void Settling(float speed, bool pushing, bool fromStand, float dt)
    {
        _settleTime += dt;
        if (pushing) // 누르면 바로 끝냄
        {
            if (fromStand) Push(speed, dt, 0.2f);
            else if (speed > RunAbove) Cross("Run", 0.2f);
            return;
        }
        if (_settleTime >= SettleLength) Cut("Idle", 0f); // 클립 끝이 대기의 첫 자세
    }

    // ---------------- 공통 ----------------

    // 섞으면서 넘어감. at = 새 동작의 시작 시각 (초)
    void Cross(string state, float fade, float at = 0f)
    {
        if (state == _shown) return;
        _animator.CrossFadeInFixedTime(state, fade, 0, at);
        _shown = state;
    }

    // 자세가 같은 지점에서 바로 바꿈
    void Cut(string state, float normalizedTime)
    {
        _animator.Play(state, 0, normalizedTime);
        _shown = state;
    }

    float RunPhase()
    {
        var info = _animator.IsInTransition(0)
            ? _animator.GetNextAnimatorStateInfo(0)
            : _animator.GetCurrentAnimatorStateInfo(0);
        return Mathf.Repeat(info.normalizedTime, 1f);
    }
}
