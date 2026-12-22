using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 지렁이 보스에 올라타기 (거대한 괴수에 매달려 기어올라 약점을 공격하는 방식).
/// - 지렁이가 기절해 누워 있을 때(WormBoss.Stunned)만 몸 가까이에서 E로 매달릴 수 있음 (매달린 뒤 깨어나도 계속 버틸 수 있음).
///   E를 누르면 웅크렸다 옆면으로 뛰어올라 붙잡고(grabTime), 매달려 있는 동안의 동작은 ClimbPose(Blender로 만든 클립)가 맡음. 손에 든 총은 쏠 때만 보임.
/// - 매달린 동안 머리는 늘 중력의 반대쪽(위)을 향함. 몸 위(등)처럼 위가 없는 자리에서는 지렁이 머리 쪽을 향해 엎드림.
/// - 몸에 매달림. 매달린 동안 스태미나가 조금씩 줄고, 다 떨어지면 떨어짐
/// - W/S: 몸을 따라 머리 쪽 / 꼬리 쪽으로 기어감, A/D: 몸 둘레로 돎. Space 또는 E: 뛰어내림
/// - 타고 있으면 지렁이가 가끔 몸부림침: 그동안은 스태미나가 빨리 줄어듦
/// - 머리 위(머리 뼈에서 headZone 안)에서 머리를 쏘면 피해가 들어감. 그 밖의 공격은 지렁이에게 들어가지 않음 (WormBoss.damageGate)
/// - 지렁이가 땅속으로 파고들어 매달린 자리가 땅에 닿으면 튕겨 나옴
/// - 머리 위에서 F: 머리에 총구를 대고 남은 탄을 모두 쏨. 탄이 없으면(재장전 중) 총을 댄 채 장전을 기다렸다가 쏨 (한 발씩 큰 피해, 다 쏘면 재장전하며 반동으로 바로 튕겨 떨어짐). 장전을 기다리거나 쏘는 도중에는 스태미나가 다 떨어져도 놓치지 않음
/// - 몸에서 떨어지면 착지하고 dropSafe초 뒤까지 피해를 받지 않음
/// - 지렁이가 기절해 누워 있으면(WormBoss.Stunned) 몸부림치지 않아 올라타기 쉬움
/// 플레이가 시작되면 플레이어에 자동으로 붙습니다(씬은 고치지 않음). 수치는 모두 임시 값입니다.
/// </summary>
public class WormRider : MonoBehaviour
{
    [Tooltip("매달릴 수 있는 거리: 몸 표면에서 (m)")]
    public float grabReach = 1.5f;
    [Tooltip("몸을 따라 기어가는 속도 (m/s)")]
    public float climbSpeed = 3.2f;
    [Tooltip("몸 둘레로 도는 속도 (m/s)")]
    public float aroundSpeed = 2.6f;
    [Tooltip("벽 타듯 매달렸을 때 몸 가운데와 살갗 사이 (m). 올라타기 클립(ClimbPose)의 벽 거리 0.20(모델 단위)에 맞춘 값")]
    public float clingGap = 0.295f;
    [Tooltip("매달린 몸이 위쪽으로 돌아가는 최대 속도 (도/초)")]
    public float rightingSpeed = 240f;

    [Header("뛰어들기 · 내려오기 (클립 시간에 맞춘 값, 임시 값)")]
    [Tooltip("E를 누른 뒤 땅을 박차기까지 · 두 손이 걸리기까지 · 움직일 수 있기까지 (초). RideGrab 클립의 6 · 19 · 27프레임")]
    public float leapStart = 0.1f, leapCatch = 0.317f, grabTime = 0.45f;
    [Tooltip("붙잡는 자리: 서 있던 높이에서 위로 (m). 몸 밑면이 아니라 옆면을 잡게 함")]
    public float leapUp = 1.4f;
    [Tooltip("뛰어내릴 때 움츠렸다 몸이 떠나기까지 (초). RideJump 클립의 6프레임")]
    public float jumpPush = 0.1f;
    [Tooltip("힘이 빠져 손이 미끄러지다 놓치기까지 (초). RideFall 클립의 14프레임")]
    public float slipTime = 0.233f;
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
    [Tooltip("몸에서 떨어진 뒤 착지할 때까지, 그리고 착지하고 이만큼(초) 더 피해를 받지 않음. 매달린 자리가 몸에 닿는 거리 안이라, 없으면 손을 놓자마자 몸에 스친 것으로 맞음")]
    public float dropSafe = 0.5f;

    [Header("머리에 총구 대고 쏘기 (F, 임시 값)")]
    [Tooltip("한 발의 피해 (머리 배율 rideHeadDamage가 곱해짐)")]
    public int blastDamage = 7;
    [Tooltip("총구를 대기까지 (초)")]
    public float blastWindup = 0.45f;
    [Tooltip("발 사이 간격 (초)")]
    public float blastInterval = 0.16f;

    /// <summary>지금 지렁이에 매달려 있음</summary>
    public bool Riding => _worm != null;
    /// <summary>매달리기 직전에 서 있던 자리 · 방향. 매달린 채 저장할 때 씀 (불러오면 지렁이는 처음 자리로 돌아가 매달릴 몸이 없음)</summary>
    public Vector3 GrabbedFrom => _fromPos;
    public Quaternion GrabbedFacing => _fromRot;
    /// <summary>머리 위에 있음 (머리를 쏘면 피해가 들어감)</summary>
    public bool OnHead => Riding && _along <= headZone * Mathf.Max(0.1f, _worm.scale);
    /// <summary>머리에 총구를 대고 쏘는 중</summary>
    public bool Blasting => _blast >= 0f;
    /// <summary>매달린 뒤 지난 시간 (초). 앞부분은 뛰어들기</summary>
    public float GrabTime => _grabFor;
    /// <summary>매달린 뒤 몸 기준으로 기어간 거리 (m, x = 오른쪽, y = 위). 이동 클립을 이 거리에 맞춰 재생</summary>
    public Vector2 Crawled => _crawled;
    /// <summary>내려오는 중: 뛰어내리려 움츠림(Jump) · 힘이 빠져 미끄러짐(Fall). 몸에서 떨어진 뒤에도 다음에 매달릴 때까지 마지막 값이 남음</summary>
    public Leave Leaving { get; private set; }
    /// <summary>내려오기 시작한 뒤 지난 시간 (초)</summary>
    public float LeavingFor { get; private set; }
    /// <summary>몸에서 떨어지는 순간의 몸 방향. 이 방향에서 바로 선 자세로 부드럽게 돌아옴 (ClimbPose)</summary>
    public Quaternion LeaveRotation { get; private set; }
    public enum Leave { None, Jump, Fall }
    /// <summary>지렁이가 몸부림치는 정도</summary>
    public float Thrash => Riding ? _worm.thrash : 0f;

    SimplePlayerMover _mover;
    CharacterController _cc;
    PlayerVitals _vitals;
    PlayerGun _gun;
    float _grabFor;
    Vector2 _crawled;
    Vector3 _fromPos;              // 뛰어들기 전 자리 · 방향
    Quaternion _fromRot;
    Vector3 _upLocal;              // 매달린 몸의 위쪽 (등뼈 방향 기준)
    bool _nearStunned;
    float _blast = -1f;   // 총구를 댄 뒤 지난 시간 (음수면 안 함)
    bool _blastLoading;   // 총구를 댄 채 장전이 끝나기를 기다리는 중
    const float LoadedLead = 0.1f;   // 장전이 끝난 뒤 첫 발까지 (초, 임시 값). 총구는 이미 대고 있음
    int _blastShots;
    WormBoss[] _worms;
    WormBoss _worm, _near;
    float _along, _angle;          // 머리 뼈에서 잰 거리, 등에서 잰 둘레 각도 (라디안)
    float _nearAlong, _nearAngle;
    float _thrashIn, _thrashFor;
    float _fellAt = -10f;
    bool _dropping;                // 몸에서 떨어져 아직 착지하지 않음
    const float DropSafeMax = 3f;  // 공중에 오래 있어도 이보다 길게는 봐주지 않음 (초, 임시 값)
    Quaternion _lastFrame;         // 지난 프레임에 매달린 자리의 등뼈 방향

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

    void Update()
    {
        var kb = Keyboard.current;
        if (!Riding)
        {
            if (Leaving != Leave.None) LeavingFor += Time.deltaTime;
            KeepDropSafe();
            _near = null;
            if (kb == null || Blocked || _mover.Dodging || Time.time - _fellAt < 0.4f) return;
            FindGrab();
            if (_near && _nearStunned && kb.eKey.wasPressedThisFrame) Attach(_near, _nearAlong, _nearAngle);
            return;
        }

        if (GameMenu.IsOpen) return;
        Ride(kb);
        // 몸부림: 글 대신 화면이 흔들리고 스태미나 막대가 깜빡임
        if (Riding && !Frozen && _worm.thrash > 0.3f)
        {
            CameraEffects.Current?.Rumble(transform.position, _worm.thrash);
            _vitals.Strain();
        }
        // 시간 정지 중에는 지렁이가 몸을 놓지 않아(Posed 없음) 기어간 만큼 여기서 직접 옮김
        if (Frozen) Place();
    }

    /// <summary>떨어지는 동안 지렁이 몸에 스쳐도 다치지 않게 함</summary>
    void KeepDropSafe()
    {
        if (!_dropping) return;
        if (_mover.Airborne && Time.time - _fellAt < DropSafeMax) _vitals.GrantSafe(dropSafe);
        else _dropping = false;
    }

    /// <summary>시간 정지로 지렁이가 멈춰 있음</summary>
    static bool Frozen => TimeStop.WorldScale <= 0f;
    /// <summary>매달리는 데 드는 스태미나 (초당). 몸부림치면 더 들지만, 멈춰 있으면 몸부림도 없음</summary>
    float GripCost => _worm.thrash > 0.3f && !Frozen ? thrashCost : gripCost;

    void Ride(Keyboard kb)
    {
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
        if (_grabFor < leapCatch && _grabFor + dt >= leapCatch) Sfx.Play("Climb_Grab");   // 두 손이 걸리는 순간
        _grabFor += dt;
        if (_grabFor < grabTime)   // 뛰어들어 붙잡는 중: 총 · 이동 · 뛰어내리기 없음
        {
            if (_gun) _gun.holstered = true;
            return;
        }
        if (Leaving != Leave.None)   // 움츠리거나 미끄러지는 중: 때가 되면 몸에서 떨어짐
        {
            if (_gun) _gun.holstered = true;
            LeavingFor += dt;
            if (LeavingFor >= (Leaving == Leave.Jump ? jumpPush : slipTime)) Detach(LaunchFrom(radial));
            return;
        }
        if (_gun) { _gun.holstered = false; _gun.clinging = true; }
        if (_blastLoading && kb != null && (kb.spaceKey.wasPressedThisFrame || kb.eKey.wasPressedThisFrame))
        {
            StartLeaving(Leave.Jump);   // 장전을 기다리는 동안에는 그만두고 뛰어내릴 수 있음
            return;
        }
        if (Blasting) { Blast(dt); return; }
        if (kb != null && kb.fKey.wasPressedThisFrame && CanBlast)
        {
            _blast = 0f;
            _blastShots = 0;
            _blastLoading = _gun.IsReloading || _gun.Ammo <= 0;
            if (_blastLoading) _gun.AddAmmo(0);   // 빈 탄창인데 장전 중이 아니면 장전을 시작함
            _gun.pressing = true;
            _gun.pressPoint = PressPoint();
            return;
        }
        if (kb != null && (kb.spaceKey.wasPressedThisFrame || kb.eKey.wasPressedThisFrame))
        {
            StartLeaving(Leave.Jump);
            return;
        }

        // 기어가기: 땅에 닿는 자리로는 가지 않음
        float along = Mathf.Clamp(_along - input.y * climbSpeed * dt, 0.3f, _worm.SpineLength - 0.5f);
        float angle = _angle + input.x * aroundSpeed / (_worm.bodyRadius + 0.5f) * dt;
        Vector3 before = Surface(_along, _angle);
        float clear = Mathf.Min(0.05f, FeetHeight(_along, _angle) - 1e-4f);   // 이미 땅에 가까우면 더 내려가지만 않게
        if (FeetHeight(along, angle) > clear) { _along = along; _angle = angle; }
        else if (FeetHeight(along, _angle) > clear) _along = along;
        else if (FeetHeight(_along, angle) > clear) _angle = angle;
        // 기어간 거리를 몸 기준 오른쪽 · 위로 나눔: 이동 클립을 이만큼 진행
        Vector3 moved = Surface(_along, _angle) - before;
        _crawled += new Vector2(Vector3.Dot(moved, transform.right), Vector3.Dot(moved, transform.up));

        Struggle(dt);

        // 매달리는 힘 = 스태미나
        if (!_vitals.DrainStamina(GripCost * dt))
        {
            StartLeaving(Leave.Fall);
            return;
        }
        _worm.riderOnHead = OnHead;
    }

    /// <summary>지렁이의 몸부림을 진행함. F로 쏘는 동안에도 불러야 몸부림이 제때 끝남</summary>
    void Struggle(float dt)
    {
        // 몸부림: 가끔 크게 흔들어 떨어뜨리려 함 (기절해 있으면 안 함)
        if (Frozen) { } // 멈춘 동안은 몸부림도 그대로 멈춤
        else if (_worm.Stunned)
        {
            _thrashFor = 0f;
            _worm.thrash = Mathf.MoveTowards(_worm.thrash, 0f, 3f * dt);
        }
        else if (_thrashFor > 0f)
        {
            bool half = _thrashFor > thrashTime * 0.5f;
            _thrashFor -= dt;
            if (half && _thrashFor <= thrashTime * 0.5f) _worm.Voice("Boss_Thrash");
            _worm.thrash = Mathf.MoveTowards(_worm.thrash, 1f, 4f * dt);
        }
        else
        {
            _worm.thrash = Mathf.MoveTowards(_worm.thrash, 0f, 3f * dt);
            _thrashIn -= dt;
            if (_thrashIn <= 0f)
            {
                _thrashFor = thrashTime;
                _worm.Voice("Boss_Thrash");
                _thrashIn = Random.Range(thrashEvery.x, thrashEvery.y);
            }
        }
    }

    /// <summary>머리 위에서 F를 쓸 수 있음</summary>
    bool CanBlast => OnHead && _gun && !BeamSkill.AnyActive;

    /// <summary>머리에 총구를 대고 남은 탄을 쏨. 그동안은 기어가지 않음.
    /// 장전 중이면 끝날 때까지 기다렸다가 쏨. 스태미나는 줄지만, 다 떨어져도 다 쏠 때까지는 놓치지 않음</summary>
    void Blast(float dt)
    {
        Struggle(dt);
        _gun.pressPoint = PressPoint();
        if (_blastLoading && !_gun.IsReloading)
        {
            _blastLoading = false;
            _blast = Mathf.Max(0f, blastWindup - LoadedLead);
        }
        if (_blastLoading)
        {
            if (!OnHead) EndBlast();
            else _vitals.DrainStamina(GripCost * dt);
            _worm.riderOnHead = OnHead;
            return;
        }
        _blast += dt;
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
            Recoil(radial * jumpOut + Vector3.up * jumpUp);
            return;
        }
        if (!OnHead) EndBlast();
        else _vitals.DrainStamina(GripCost * dt);
        _worm.riderOnHead = OnHead;
    }

    void StartLeaving(Leave how)
    {
        EndBlast();
        Leaving = how;
        LeavingFor = 0f;
    }

    Vector3 LaunchFrom(Vector3 radial) =>
        Leaving == Leave.Jump ? radial * jumpOut + Vector3.up * jumpUp : radial * 2f;

    /// <summary>움츠릴 틈 없이 바로 튕겨 나감 (F 연사의 반동, 몸이 땅에 닿음): 뛰어내리기 클립을 몸이 떠나는 데부터 재생</summary>
    void Recoil(Vector3 velocity)
    {
        Leaving = Leave.Jump;
        LeavingFor = jumpPush;
        Detach(velocity);
    }

    void EndBlast()
    {
        _blast = -1f;
        _blastLoading = false;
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

    /// <summary>그 자리에 매달렸을 때 발끝이 땅에서 떨어진 높이 (m). 발은 몸 가운데에서 아래로 FeetOffset</summary>
    float FeetHeight(float along, float angle)
    {
        float lean = Radial(_worm.SpineFrame(along), angle).y;
        return Surface(along, angle).y + lean * clingGap - FeetOffset * Mathf.Sqrt(Mathf.Max(0f, 1f - lean * lean)) - _worm.Ground;
    }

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
            // 누워 있는 몸의 밑면은 잡지 않고, 뛰어올라 닿을 높이의 옆면을 잡음
            for (int k = 0; k < 60; k++)
            {
                Vector3 radial = Radial(frame, angle);
                if (radial.y > -0.02f || spine.y + radial.y * (worm.bodyRadius + clingGap) >= body.y + leapUp) break;
                Vector3 up = Quaternion.Inverse(frame) * Vector3.up;
                angle = Mathf.MoveTowardsAngle(angle * Mathf.Rad2Deg, Mathf.Atan2(up.x, up.y) * Mathf.Rad2Deg, 2f) * Mathf.Deg2Rad;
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
        _grabFor = 0f;
        _crawled = Vector2.zero;
        Leaving = Leave.None;
        _fromPos = transform.position;
        _fromRot = transform.rotation;
        _upLocal = Vector3.zero;
        _lastFrame = worm.SpineFrame(along);
        _dropping = false;
        worm.ridden = true;
        worm.Posed += Place;
        _mover.riding = true;
        _cc.enabled = false;
        Place();
    }

    /// <summary>새 게임 · 불러오기: 튀어 나가는 동작 없이 바로 놓음. 놓지 않으면 되돌린 자리에서 다시 지렁이 몸으로 끌려감</summary>
    /// <param name="facing">되돌릴 몸의 방향 (기울었던 자세에서 천천히 바로 서지 않게)</param>
    public void LetGo(Quaternion facing)
    {
        Leaving = Leave.None;
        _dropping = false;
        if (!Riding) return;
        Detach(Vector3.zero, false);
        LeaveRotation = facing;
    }

    /// <summary>내려옴: 몸 밖으로 비켜 서고, velocity로 튀어 나감 (launch가 false면 그 자리에 놓기만 함)</summary>
    void Detach(Vector3 velocity, bool launch = true)
    {
        EndBlast();
        if (_gun) _gun.holstered = _gun.clinging = false;
        LeaveRotation = transform.rotation;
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
        if (!launch) return;
        _dropping = true;
        _vitals.GrantSafe(dropSafe);
        if (Leaving == Leave.Jump) Sfx.Play("Player_Jump");
        _mover.Launch(velocity, Leaving != Leave.None ? 0.3f : 0f);   // 지렁이를 본 채 뒤로 날아감. 이동 키를 누르면 잠시 뒤 그쪽으로 돎
    }

    // 지렁이가 몸을 다 놓은 직후: 매달린 자리에 서게 함 (몸의 바깥이 발밑)
    void Place()
    {
        if (!Riding) return;
        Vector3 spine = _worm.SpinePoint(_along);
        Quaternion frame = _worm.SpineFrame(_along);
        if (_worm.Rolling) StayUpright(frame);
        _lastFrame = frame;
        Vector3 radial = Radial(frame, _angle);
        // 매달린 자리가 땅에 닿음 (파고듦): 튕겨 나옴
        if ((spine + radial * _worm.bodyRadius).y < _worm.Ground + 0.1f)
        {
            Recoil(Vector3.ProjectOnPlane(radial, Vector3.up).normalized * jumpOut + Vector3.up * (jumpUp + 2f));
            return;
        }
        // 살갗을 마주 보고 매달림. 위쪽은 중력의 반대쪽, 몸 위(등)에 가까우면 지렁이 머리 쪽
        Vector3 climbUp = Vector3.ProjectOnPlane(Vector3.up, radial);
        Vector3 headward = Vector3.ProjectOnPlane(frame * Vector3.forward, radial).normalized;
        Vector3 want = climbUp + headward * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.25f, 0.6f, climbUp.magnitude)));
        if (want.sqrMagnitude < 0.01f) want = headward;
        Vector3 upward = want;
        if (_upLocal != Vector3.zero)
        {
            // 지렁이가 움직여도 몸에 붙은 채 천천히 바로 섬
            Vector3 now = Vector3.ProjectOnPlane(frame * _upLocal, radial);
            upward = Quaternion.AngleAxis(Mathf.Clamp(Vector3.SignedAngle(now, want, radial), -rightingSpeed * Time.deltaTime, rightingSpeed * Time.deltaTime), radial) * now;
        }
        upward.Normalize();
        _upLocal = Quaternion.Inverse(frame) * upward;
        Vector3 at = spine + radial * (_worm.bodyRadius + clingGap);
        Quaternion facing = Quaternion.LookRotation(-radial, upward);
        if (_grabFor < leapCatch) Leap(ref at, ref facing, radial);
        transform.SetPositionAndRotation(at, facing);
    }

    // 기절에서 깨어날 때 등뼈의 위쪽이 누운 방향에서 길의 방향으로 돌아감. 그대로 따라 돌면 몸 밑으로 끌려가
    // 땅에 닿은 것으로 쳐서 튕겨 나가므로, 구른 만큼 되돌려 잡고 있던 쪽에 그대로 있게 함
    void StayUpright(Quaternion frame)
    {
        Quaternion bend = Quaternion.FromToRotation(_lastFrame * Vector3.forward, frame * Vector3.forward);
        Quaternion back = Quaternion.Inverse(frame) * bend * _lastFrame;
        Vector3 local = back * new Vector3(Mathf.Sin(_angle), Mathf.Cos(_angle), 0f);
        _angle = Mathf.Atan2(local.x, local.y);
        _upLocal = back * _upLocal;
    }

    // 뛰어들기: 그 자리에서 몸을 지렁이 쪽으로 돌리며 웅크리고, 박찬 뒤 먼저 솟고 나중에 살갗으로 다가감
    void Leap(ref Vector3 at, ref Quaternion facing, Vector3 radial)
    {
        Vector3 toward = Vector3.ProjectOnPlane(-radial, Vector3.up);
        Quaternion ground = toward.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(toward, Vector3.up) : _fromRot;
        ground = Quaternion.Slerp(_fromRot, ground, Mathf.SmoothStep(0f, 1f, _grabFor / Mathf.Max(0.01f, leapStart)));
        float k = Mathf.InverseLerp(leapStart, leapCatch, _grabFor);
        float rise = 1f - Mathf.Pow(1f - k, 1.7f), near = Mathf.SmoothStep(0f, 1f, k);
        at = new Vector3(Mathf.Lerp(_fromPos.x, at.x, near), Mathf.Lerp(_fromPos.y, at.y, rise), Mathf.Lerp(_fromPos.z, at.z, near));
        facing = Quaternion.Slerp(ground, facing, Mathf.SmoothStep(0f, 1f, (k - 0.3f) / 0.7f));
    }

    // ───────────────────────── 화면: 누를 키 ─────────────────────────

    const float KeysTime = 4f, KeysFade = 0.4f;   // 매달린 뒤 조작 키를 보여 주는 시간 (초, 임시 값)

    // 글 없이 누를 키만 그 자리에 띄움. 매달릴 수 있으면 몸에 E, 머리 위에서는 F, 기절해 누워 있으면 머리 쪽으로 W
    void OnGUI()
    {
        if (Event.current.type != EventType.Repaint || GameMenu.IsOpen || BeamCutscene.Playing || _mover.Dead) return;
        var view = Camera.main;
        if (!view) return;
        float scale = Screen.height / 720f;
        if (!Riding)
        {
            if (_near && _nearStunned) UiTheme.KeyMark(OnScreen(view, Skin(_near, _nearAlong, _nearAngle, 0.3f), scale), "E", scale);
            return;
        }
        if (_grabFor < grabTime || Leaving != Leave.None || Blasting) return;
        DrawKeys(scale);
        if (OnHead)
        {
            if (CanBlast) UiTheme.KeyMark(OnScreen(view, PressPoint(), scale), "F", scale);
        }
        else if (_worm.Stunned)
        {
            Vector2 from = OnScreen(view, Skin(_worm, _along, _angle, 0.3f), scale);
            Vector2 to = OnScreen(view, Skin(_worm, Mathf.Max(0f, _along - 3f), _angle, 0.3f), scale);
            UiTheme.KeyMark(to, "W", scale);
            UiTheme.KeyMarkArrow(to, to - from, scale);
        }
    }

    /// <summary>매달린 직후 몇 초: 아래쪽 가운데에 W A S D와 Space</summary>
    void DrawKeys(float scale)
    {
        float alpha = Mathf.Clamp01((grabTime + KeysTime - _grabFor) / KeysFade);
        if (alpha <= 0f) return;
        float big = scale * 1.4f, step = 27f * big;
        var s = new Vector2(Screen.width * 0.5f - step * 1.6f, Screen.height * 0.84f);
        UiTheme.KeyCap(s + Vector2.down * step, "W", true, big, 22f, alpha);
        UiTheme.KeyCap(s + Vector2.left * step, "A", true, big, 22f, alpha);
        UiTheme.KeyCap(s, "S", true, big, 22f, alpha);
        UiTheme.KeyCap(s + Vector2.right * step, "D", true, big, 22f, alpha);
        UiTheme.KeyCap(s + Vector2.right * step * 3.7f, "Space", true, big, 70f, alpha);
    }

    /// <summary>몸 살갗에서 out(m)만큼 떨어진 자리</summary>
    static Vector3 Skin(WormBoss worm, float along, float angle, float outward) =>
        worm.SpinePoint(along) + Radial(worm.SpineFrame(along), angle) * (worm.bodyRadius + outward);

    /// <summary>월드 자리의 화면 좌표 (y는 아래). 화면 밖이면 가장자리 안쪽(아래는 체력 · 탄환 표시 위), 카메라 뒤면 아래쪽 가운데</summary>
    static Vector2 OnScreen(Camera view, Vector3 at, float scale)
    {
        Vector3 p = view.WorldToScreenPoint(at);
        if (p.z <= 0f) return new Vector2(Screen.width * 0.5f, Screen.height * 0.7f);
        float edge = 80f * scale;
        return new Vector2(Mathf.Clamp(p.x, edge, Screen.width - edge), Mathf.Clamp(Screen.height - p.y, edge * 1.4f, Screen.height - edge * 3.2f));
    }
}
