using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 지렁이 보스에 올라타기 (거대한 괴수에 매달려 기어올라 약점을 공격하는 방식).
/// - 지렁이가 기절해 누워 있을 때(WormBoss.Stunned)만 몸 가까이에서 E로 매달릴 수 있음 (매달린 뒤 깨어나도 계속 버틸 수 있음).
///   매달려 있는 동안은 몸에 붙어 벽을 타듯 기어오르는 동작(ClimbPose, Blender로 만든 클립)이고 손에 든 총은 숨김. 머리 위에 오르면 일어서서 쏨.
/// - 몸에 매달림. 매달린 동안 스태미나가 조금씩 줄고, 다 떨어지면 떨어짐
/// - W/S: 몸을 따라 머리 쪽 / 꼬리 쪽으로 기어감, A/D: 몸 둘레로 돎. Space 또는 E: 뛰어내림
/// - 타고 있으면 지렁이가 가끔 몸부림침: 그동안은 스태미나가 빨리 줄어듦
/// - 머리 위(머리 뼈에서 headZone 안)에서 머리를 쏘면 피해가 들어감. 그 밖의 공격은 지렁이에게 들어가지 않음 (WormBoss.damageGate)
/// - 지렁이가 땅속으로 파고들어 매달린 자리가 땅에 닿으면 튕겨 나옴
/// - 머리 위에서 F: 머리에 총구를 대고 남은 탄을 모두 쏨 (한 발씩 큰 피해, 다 쏘면 재장전하며 반동으로 바로 튕겨 떨어짐)
/// - 지렁이가 기절해 누워 있으면(WormBoss.Stunned) 몸부림치지 않아 올라타기 쉬움
/// 플레이가 시작되면 플레이어에 자동으로 붙습니다(씬은 고치지 않음). 매달리는 전용 동작 클립은 아직 없어 대기 자세로 붙어 있습니다. 수치는 모두 임시 값입니다.
/// </summary>
public class WormRider : MonoBehaviour
{
    [Tooltip("매달릴 수 있는 거리: 몸 표면에서 (m)")]
    public float grabReach = 1.5f;
    [Tooltip("몸을 따라 기어가는 속도 (m/s)")]
    public float climbSpeed = 3.2f;
    [Tooltip("몸 둘레로 도는 속도 (m/s)")]
    public float aroundSpeed = 2.6f;
    [Tooltip("머리 위에 서 있을 때 A/D를 안 누르면 몸 위쪽으로 돌아 올라가는 속도 (도/초)")]
    public float uprightSpeed = 50f;
    [Tooltip("벽 타듯 매달렸을 때 몸 가운데와 살갗 사이 (m). 벽 타기 클립(ClimbPose)의 벽 거리에 맞춘 값")]
    public float clingGap = 0.24f;
    [Tooltip("매달려 있는 동안 1초에 쓰는 스태미나")]
    public float gripCost = 5f;
    [Tooltip("몸부림칠 때 1초에 쓰는 스태미나")]
    public float thrashCost = 22f;
    [Tooltip("머리 뼈에서 이 거리 안이면 머리 위 (m)")]
    public float headZone = 3.2f;
    [Tooltip("몸부림 사이 간격 (초, 최소~최대)")]
    public Vector2 thrashEvery = new Vector2(3.5f, 6f);
    [Tooltip("몸부림 한 번의 길이 (초)")]
    public float thrashTime = 1.5f;
    [Tooltip("뛰어내릴 때 몸에서 멀어지는 속도 · 위로 뜨는 속도 (m/s)")]
    public float jumpOut = 5f, jumpUp = 6f;

    [Header("머리에 총구 대고 쏘기 (F, 임시 값)")]
    [Tooltip("한 발의 피해 (머리 배율 rideHeadDamage가 곱해짐)")]
    public int blastDamage = 7;
    [Tooltip("총구를 대기까지 (초)")]
    public float blastWindup = 0.45f;
    [Tooltip("발 사이 간격 (초)")]
    public float blastInterval = 0.16f;

    /// <summary>지금 지렁이에 매달려 있음</summary>
    public bool Riding => _worm != null;
    /// <summary>머리 위에 있음 (머리를 쏘면 피해가 들어감)</summary>
    public bool OnHead => Riding && _along <= headZone * Mathf.Max(0.1f, _worm.scale);
    /// <summary>머리에 총구를 대고 쏘는 중</summary>
    public bool Blasting => _blast >= 0f;
    /// <summary>벽 타듯 몸에 붙은 정도 (0 = 머리 위에 서 있음, 1 = 매달림)</summary>
    public float ClingWeight => Riding ? _cling : 0f;
    /// <summary>매달린 뒤 기어간 거리 (m, 머리 쪽 · 옆으로 가면 늚, 꼬리 쪽으로 가면 줆). 벽 타기 클립을 이 거리에 맞춰 재생</summary>
    public float ClimbDistance => _climbDistance;
    /// <summary>지렁이가 몸부림치는 정도</summary>
    public float Thrash => Riding ? _worm.thrash : 0f;

    SimplePlayerMover _mover;
    CharacterController _cc;
    PlayerVitals _vitals;
    PlayerGun _gun;
    float _cling, _climbDistance;
    bool _nearStunned;
    float _blast = -1f;   // 총구를 댄 뒤 지난 시간 (음수면 안 함)
    int _blastShots;
    WormBoss[] _worms;
    WormBoss _worm, _near;
    float _along, _angle;          // 머리 뼈에서 잰 거리, 등에서 잰 둘레 각도 (라디안)
    float _nearAlong, _nearAngle;
    float _thrashIn, _thrashFor;
    float _fellAt = -10f;
    GUIStyle _style;

    float FeetOffset => -_cc.center.y + 0.5f * _cc.height;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        foreach (var mover in FindObjectsByType<SimplePlayerMover>(FindObjectsSortMode.None))
            if (!mover.TryGetComponent(out WormRider _)) mover.gameObject.AddComponent<WormRider>();
    }

    void Awake()
    {
        _mover = GetComponent<SimplePlayerMover>();
        _cc = GetComponent<CharacterController>();
        _vitals = PlayerVitals.Of(_mover);
        _worms = FindObjectsByType<WormBoss>(FindObjectsSortMode.None);
        if (!TryGetComponent(out ClimbPose _)) gameObject.AddComponent<ClimbPose>();
    }

    void OnDisable()
    {
        if (Riding) Detach(Vector3.zero);
    }

    bool Blocked => GameMenu.IsOpen || _mover.inputLocked || _mover.Dead || BossEntrance.IsPlaying || BeamCutscene.Playing;

    float _nextWormScan;

    void Update()
    {
        // 두 번째 지렁이가 켜지고 꺼지는 것을 따라가도록 가끔 다시 찾음
        if (Time.time >= _nextWormScan)
        {
            _nextWormScan = Time.time + 1f;
            _worms = FindObjectsByType<WormBoss>(FindObjectsSortMode.None);
        }
        var kb = Keyboard.current;
        if (!Riding)
        {
            _near = null;
            if (kb == null || Blocked || _mover.Dodging || Time.time - _fellAt < 0.4f) return;
            FindGrab();
            if (_near && _nearStunned && kb.eKey.wasPressedThisFrame) Attach(_near, _nearAlong, _nearAngle);
            return;
        }

        if (GameMenu.IsOpen) return;
        if (!_worm.Rideable || _mover.Dead || _mover.inputLocked)
        {
            Detach(Vector3.up * 2f);
            return;
        }
        float dt = Time.deltaTime;
        Vector3 radial = Radial(_worm.SpineFrame(_along), _angle);
        if (!_gun) _gun = GetComponent<PlayerGun>();
        // 기어가기 입력: W는 머리 쪽, D는 오른쪽으로 돎
        Vector2 input = Vector2.zero;
        if (kb != null && !Blasting)
        {
            if (kb.wKey.isPressed) input.y += 1f;
            if (kb.sKey.isPressed) input.y -= 1f;
            if (kb.dKey.isPressed) input.x += 1f;
            if (kb.aKey.isPressed) input.x -= 1f;
        }
        // 타고 있는 동안은 늘 벽 타듯 몸에 붙음 (머리 위에서도). 쏠 때는 매달린 채 오른팔만 뻗음 (ClimbPose)
        // (전에는 머리 위에서 일어섰는데, 서 있는 대기 자세가 몸 위에서 어색하고 그대로 미끄러지듯 움직였음)
        _cling = Mathf.MoveTowards(_cling, 1f, dt / 0.3f);
        if (_gun) { _gun.holstered = false; _gun.clinging = true; }
        if (Blasting) { Blast(dt); return; }
        if (kb != null && kb.fKey.wasPressedThisFrame && OnHead && _gun && !_gun.IsReloading && _gun.Ammo > 0 && !BeamSkill.AnyActive)
        {
            _blast = 0f;
            _blastShots = 0;
            _gun.pressing = true;
            _gun.pressPoint = PressPoint();
            return;
        }
        if (kb != null && (kb.spaceKey.wasPressedThisFrame || kb.eKey.wasPressedThisFrame))
        {
            Detach(radial * jumpOut + Vector3.up * jumpUp);
            return;
        }

        // 기어가기: 땅에 닿는 자리로는 가지 않음
        float along = Mathf.Clamp(_along - input.y * climbSpeed * dt, 0.3f, _worm.SpineLength - 0.5f);
        float angle = _angle + input.x * aroundSpeed / (_worm.bodyRadius + 0.5f) * dt;
        if (input.x == 0f && _cling < 0.5f)
        {
            // 머리 위에 서 있을 때 A/D를 안 누르면 몸 위쪽(등)으로 천천히 돌아 올라감: 옆에 가로로 서 있지 않게 (매달린 동안은 옆면을 벽처럼 탐)
            Vector3 up = Quaternion.Inverse(_worm.SpineFrame(along)) * Vector3.up;
            if (new Vector2(up.x, up.y).magnitude > 0.4f)
                angle = Mathf.MoveTowardsAngle(angle * Mathf.Rad2Deg, Mathf.Atan2(up.x, up.y) * Mathf.Rad2Deg, uprightSpeed * dt) * Mathf.Deg2Rad;
        }
        float beforeAlong = _along, beforeAngle = _angle;
        if (Surface(along, angle).y > _worm.Ground + 0.3f) { _along = along; _angle = angle; }
        else if (Surface(along, _angle).y > _worm.Ground + 0.3f) _along = along;
        // 기어간 거리: 벽 타기 클립을 이만큼 진행 (꼬리 쪽으로 가면 거꾸로)
        _climbDistance += (beforeAlong - _along) + Mathf.Abs(Mathf.DeltaAngle(beforeAngle * Mathf.Rad2Deg, _angle * Mathf.Rad2Deg)) * Mathf.Deg2Rad * _worm.bodyRadius;

        // 몸부림: 가끔 크게 흔들어 떨어뜨리려 함 (기절해 있으면 안 함)
        if (_worm.Stunned)
        {
            _thrashFor = 0f;
            _worm.thrash = Mathf.MoveTowards(_worm.thrash, 0f, 3f * dt);
        }
        else if (_thrashFor > 0f)
        {
            _thrashFor -= dt;
            _worm.thrash = Mathf.MoveTowards(_worm.thrash, 1f, 4f * dt);
        }
        else
        {
            _worm.thrash = Mathf.MoveTowards(_worm.thrash, 0f, 3f * dt);
            _thrashIn -= dt;
            if (_thrashIn <= 0f)
            {
                _thrashFor = thrashTime;
                _thrashIn = Random.Range(thrashEvery.x, thrashEvery.y);
            }
        }

        // 매달리는 힘 = 스태미나
        float cost = (_worm.thrash > 0.3f ? thrashCost : gripCost) * dt;
        if (!_vitals.DrainStamina(cost))
        {
            Detach(radial * 2f);
            return;
        }
        _worm.riderOnHead = OnHead;
    }

    /// <summary>머리에 총구를 대고 남은 탄을 쏨. 그동안은 기어가지 않음. 몸부림 · 스태미나는 그대로</summary>
    void Blast(float dt)
    {
        _blast += dt;
        _gun.pressPoint = PressPoint();
        bool spent = _gun.Ammo <= 0 || _gun.IsReloading;
        if (!spent && _blast >= blastWindup + _blastShots * blastInterval)
        {
            _blastShots++;
            _gun.PointBlank(_worm.Target, _worm.HeadCollider, blastDamage);
            spent = _gun.Ammo <= 0 || _gun.IsReloading;
        }
        // 다 쏘면 그 반동으로 바로 튕겨 떨어짐
        if (spent && _blast >= blastWindup + _blastShots * blastInterval + 0.1f)
        {
            Vector3 radial = Radial(_worm.SpineFrame(_along), _angle);
            Detach(radial * jumpOut + Vector3.up * jumpUp);
            return;
        }
        if (!OnHead) EndBlast();
        else
        {
            float cost = (_worm.thrash > 0.3f ? thrashCost : gripCost) * dt;
            if (!_vitals.DrainStamina(cost)) Detach(Radial(_worm.SpineFrame(_along), _angle) * 2f);
        }
        if (Riding) _worm.riderOnHead = OnHead;
    }

    void EndBlast()
    {
        _blast = -1f;
        if (_gun) _gun.pressing = false;
    }

    /// <summary>총구를 댈 곳: 발 앞쪽 머리 살갗</summary>
    Vector3 PressPoint()
    {
        float along = Mathf.Max(0f, _along - 2f * _worm.scale);
        return _worm.SpinePoint(along) + Radial(_worm.SpineFrame(along), _angle) * (_worm.bodyRadius * 0.8f);
    }

    /// <summary>등뼈 방향(frame)에서 둘레 각도의 바깥 방향 (각도 0 = 등)</summary>
    static Vector3 Radial(Quaternion frame, float angle) => frame * new Vector3(Mathf.Sin(angle), Mathf.Cos(angle), 0f);

    Vector3 Surface(float along, float angle) =>
        _worm.SpinePoint(along) + Radial(_worm.SpineFrame(along), angle) * _worm.bodyRadius;

    void FindGrab()
    {
        Vector3 body = transform.position;
        float best = grabReach;
        _nearStunned = false;
        foreach (var worm in _worms)
        {
            if (!worm || !worm.isActiveAndEnabled || !worm.Rideable) continue;
            float along = worm.NearestAlong(body, out Vector3 point);
            float gap = Vector3.Distance(body, point) - worm.bodyRadius;
            if (gap > best) continue;
            // 구멍 가까이(땅에 묻힌 쪽)면 머리 쪽으로 조금 올라간 자리를 잡음
            for (int k = 0; k < 8 && along > 0.3f && worm.SpinePoint(along).y < worm.Ground + 1f; k++) along -= 0.5f;
            Vector3 spine = worm.SpinePoint(along);
            if (spine.y < worm.Ground + 0.4f) continue;
            Quaternion frame = worm.SpineFrame(along);
            Vector3 local = Quaternion.Inverse(frame) * (body - spine);
            float angle = Mathf.Atan2(local.x, local.y);
            if ((spine + Radial(frame, angle) * worm.bodyRadius).y < worm.Ground + 0.3f)
            {
                Vector3 up = Quaternion.Inverse(frame) * Vector3.up; // 땅에 닿은 밑면이면 등 쪽으로
                angle = Mathf.Atan2(up.x, up.y);
            }
            best = gap;
            _near = worm;
            _nearStunned = worm.Stunned;
            _nearAlong = Mathf.Clamp(along, 0.3f, worm.SpineLength - 0.5f);
            _nearAngle = angle;
        }
    }

    void Attach(WormBoss worm, float along, float angle)
    {
        _worm = worm;
        _along = along;
        _angle = angle;
        _thrashFor = 0f;
        _thrashIn = Random.Range(thrashEvery.x, thrashEvery.y);
        _cling = 0f;
        worm.ridden = true;
        worm.Posed += Place;
        _mover.riding = true;
        _cc.enabled = false;
        Place();
    }

    /// <summary>내려옴: 몸 밖으로 비켜 서고, velocity로 튀어 나감</summary>
    void Detach(Vector3 velocity)
    {
        EndBlast();
        if (_gun) _gun.holstered = _gun.clinging = false;
        _cling = 0f;
        var worm = _worm;
        _worm = null;
        _fellAt = Time.time;
        if (worm)
        {
            worm.Posed -= Place;
            worm.ridden = worm.riderOnHead = false;
            worm.thrash = 0f;
        }
        Vector3 forward = transform.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 1e-4f) forward = Vector3.ProjectOnPlane(transform.up, Vector3.up);
        if (forward.sqrMagnitude < 1e-4f) forward = Vector3.forward;
        Vector3 at = transform.position;
        if (worm) at.y = Mathf.Max(at.y, worm.Ground + FeetOffset + 0.05f);
        transform.SetPositionAndRotation(at, Quaternion.LookRotation(forward, Vector3.up));
        _cc.enabled = true;
        _mover.riding = false;
        _mover.Launch(velocity);
    }

    // 지렁이가 몸을 다 놓은 직후: 매달린 자리에 서게 함 (몸의 바깥이 발밑)
    void Place()
    {
        if (!Riding) return;
        Vector3 spine = _worm.SpinePoint(_along);
        Quaternion frame = _worm.SpineFrame(_along);
        Vector3 radial = Radial(frame, _angle);
        // 매달린 자리가 땅에 닿음 (파고듦): 튕겨 나옴
        if ((spine + radial * _worm.bodyRadius).y < _worm.Ground + 0.1f)
        {
            Detach(Vector3.ProjectOnPlane(radial, Vector3.up).normalized * jumpOut + Vector3.up * (jumpUp + 2f));
            return;
        }
        Vector3 forward = Vector3.ProjectOnPlane(frame * Vector3.forward, radial);
        if (forward.sqrMagnitude < 1e-4f) forward = Vector3.ProjectOnPlane(Vector3.up, radial);
        forward.Normalize();
        // 서 있기: 살갗이 발밑. 매달리기: 살갗을 마주 보고 머리 쪽이 위
        Vector3 standAt = spine + radial * (_worm.bodyRadius + FeetOffset);
        Vector3 clingAt = spine + radial * (_worm.bodyRadius + clingGap);
        float w = Mathf.SmoothStep(0f, 1f, _cling);
        transform.SetPositionAndRotation(Vector3.Lerp(standAt, clingAt, w),
            Quaternion.Slerp(Quaternion.LookRotation(forward, radial), Quaternion.LookRotation(-radial, forward), w));
    }

    void OnGUI()
    {
        if (GameMenu.IsOpen || BeamCutscene.Playing || _mover.Dead) return;
        string text = null;
        Color color = Color.white;
        if (Riding)
        {
            if (_worm.thrash > 0.3f) { text = "몸부림친다! 버티세요"; color = new Color(1f, 0.55f, 0.4f); }
            else if (Blasting) text = null;
            else if (OnHead) { text = "머리 위! 쏘거나 F: 총구 대고 연사"; color = new Color(1f, 0.85f, 0.3f); }
            else if (_worm.Stunned) { text = "기절했다! W로 머리까지 기어오르세요"; color = new Color(1f, 0.85f, 0.3f); }
            else text = "W/S 기어오르기 · A/D 돌기 · Space 뛰어내리기";
        }
        else if (_near && _nearStunned) text = "E 매달리기";
        else if (_near) { text = "기절시켜야 매달릴 수 있어요"; color = new Color(1f, 0.8f, 0.7f); }
        else
        {
            foreach (var worm in _worms)
                if (worm && Time.time - worm.Target.BlockedAt < 2.5f)
                {
                    text = "몸에는 피해가 안 들어가요. 머리(눈)를 쏘거나 계속 맞혀 기절시킨 뒤 E로 매달리세요";
                    break;
                }
        }
        if (text == null) return;
        if (_style == null) _style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
        _style.fontSize = Mathf.RoundToInt(Screen.height * 0.028f);
        var rect = new Rect(0f, Screen.height * 0.72f, Screen.width, Screen.height * 0.06f);
        _style.normal.textColor = new Color(0f, 0f, 0f, 0.7f);
        GUI.Label(new Rect(rect.x + 2f, rect.y + 2f, rect.width, rect.height), text, _style);
        _style.normal.textColor = color;
        GUI.Label(rect, text, _style);
    }
}
