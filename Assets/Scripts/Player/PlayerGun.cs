using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 총 발사. 좌클릭을 누르고 있으면 발사 간격마다 한 발씩 나갑니다(탄 무제한, 장전 없음).
/// - 조준: 락온 중이면 보스의 LockPoint, 아니면 카메라 중앙(크로스헤어)이 가리키는 곳
/// - 발사: 리볼버 프리팹의 Muzzle에서 조준한 곳을 향해 광선을 쏘고, 보스(BossTarget)에 맞으면 TakeHit을 부름
/// - 슬라이딩(회피 · 급반전 미끄러짐) 중과 공중에서는 쏘지 못하고, 쏘는 도중 슬라이딩 · 점프가 시작되면 격발이 끊김
/// - 격발 모션은 GunFirePose(서 있을 때는 Blender 클립 FireOne, 움직일 때는 코드 자세), 이펙트는 GunEffects가 맡음
/// 수치는 모두 임시 값입니다. (docs/intent/gun-attack.md)
/// </summary>
[DefaultExecutionOrder(10)] // SimplePlayerMover(0)가 이번 프레임 상태를 정한 뒤
[RequireComponent(typeof(SimplePlayerMover))]
public class PlayerGun : MonoBehaviour
{
    [Header("총 (모두 임시 값)")]
    [Tooltip("한 발의 피해량")]
    public int damage = 10;
    [Tooltip("발사 간격 (초)")]
    public float fireInterval = 0.4f;
    [Tooltip("총알이 닿는 최대 거리 (m)")]
    public float range = 80f;
    [Tooltip("마지막 발사(또는 클릭) 뒤 팔을 든 채로 있는 시간 (초). 이 동안 몸도 조준 방향을 바라봄")]
    public float holdTime = 0.35f;

    const float QueueTime = 0.3f;

    SimplePlayerMover _mover;
    PlayerOrbitCamera _orbit;
    Camera _cam;
    Transform _muzzle;
    GunFirePose _pose;
    GunEffects _effects;

    float _nextShotAt;
    float _holdUntil;
    float _queuedUntil;   // 팔이 올라가기 전에 뗀 짧은 클릭도 한 발은 나가게 기억해 둠
    bool _cursorWasLocked;
    Vector3 _aimPoint;
    readonly RaycastHit[] _hits = new RaycastHit[16];

    /// <summary>지금 조준한 곳 (월드)</summary>
    public Vector3 AimPoint => _aimPoint;

    void Start()
    {
        _mover = GetComponent<SimplePlayerMover>();
        _orbit = _mover.orbitCamera;
        _cam = _orbit ? _orbit.GetComponent<Camera>() : Camera.main;
        foreach (var t in GetComponentsInChildren<Transform>(true))
            if (t.name == "Muzzle") { _muzzle = t; break; }
        if (_muzzle == null) Debug.LogWarning("PlayerGun: 플레이어 아래에서 Muzzle을 찾지 못했습니다. (Revolver 프리팹이 gun.R 아래에 있어야 합니다)");

        var anim = GetComponentInChildren<CCharacterAnim>();
        if (anim != null)
        {
            if (!anim.TryGetComponent(out _pose)) _pose = anim.gameObject.AddComponent<GunFirePose>();
            _pose.Setup(_mover, _muzzle);
            if (!_pose.enabled) _pose = null; // 팔 뼈를 못 찾으면 모션 없이 쏨 (모션을 기다리다 영영 못 쏘지 않게)
        }
        _effects = new GameObject("GunEffects").AddComponent<GunEffects>();
        _aimPoint = transform.position + transform.forward * 10f;
    }

    void OnDestroy()
    {
        if (_effects) Destroy(_effects.gameObject);
    }

    void Update()
    {
        if (_mover == null || _muzzle == null || Time.deltaTime <= 0f) return;

        UpdateAim();
        bool menu = GameMenu.IsOpen;
        // 슬라이딩(회피 · 급반전 미끄러짐)과 공중에서는 쏘지 못함. 쏘던 중이면 격발을 끊음
        bool busy = _mover.Airborne || _mover.Dodging || _mover.Rising || _mover.Sliding;
        if (busy || menu)
        {
            _holdUntil = _queuedUntil = 0f;
            if (_pose) { _pose.Aiming = false; _pose.Cancel(); }
            _cursorWasLocked = Cursor.lockState == CursorLockMode.Locked;
            return;
        }

        var mouse = Mouse.current;
        // 풀린 커서를 다시 고정하려고 누른 클릭으로는 쏘지 않음 (카메라 쪽 규칙: PlayerOrbitCamera.HandleInput)
        bool cursorOk = _orbit == null || !_orbit.lockCursor || _cursorWasLocked;
        bool held = mouse != null && mouse.leftButton.isPressed && cursorOk;
        if (mouse != null && mouse.leftButton.wasPressedThisFrame && cursorOk) _queuedUntil = Time.time + QueueTime;
        _cursorWasLocked = Cursor.lockState == CursorLockMode.Locked;

        bool wants = held || Time.time < _queuedUntil;
        if (wants)
        {
            _holdUntil = Time.time + holdTime;
            Vector3 flat = _orbit ? _orbit.PlanarForward : transform.forward; // 락온 중에는 보스 방향
            flat.y = 0f;
            if (flat.sqrMagnitude > 0.0001f) _mover.Face(flat.normalized, holdTime + 0.05f);
        }

        bool aiming = Time.time < _holdUntil;
        if (_pose) _pose.Aiming = aiming;
        // 모션이 총 나가는 순간(서 있을 때는 클립의 격발 프레임, 움직일 때는 팔이 다 올라간 뒤)을 알려 주면 쏨. 모션이 없으면 바로
        if (wants)
        {
            bool due = Time.time >= _nextShotAt;
            bool fire = _pose == null ? due : _pose.TryFire(Time.time >= _nextShotAt - _pose.ShotLead, due);
            if (fire)
            {
                Shoot();
                _queuedUntil = 0f;
            }
        }
    }

    // 조준한 곳: 락온 중이면 보스의 LockPoint, 아니면 카메라 중앙에서 쏜 광선이 닿은 곳
    void UpdateAim()
    {
        if (_orbit != null && _orbit.LockTarget != null)
        {
            _aimPoint = _orbit.LockTarget.LockPoint;
        }
        else if (_cam != null)
        {
            Transform c = _cam.transform;
            // 카메라와 플레이어 사이의 것(카메라가 파고든 벽 등)은 건너뛰고, 플레이어보다 앞에서부터 살핌
            float skip = Mathf.Max(0f, Vector3.Dot(transform.position - c.position, c.forward));
            Vector3 origin = c.position + c.forward * skip;
            _aimPoint = Raycast(origin, c.forward, range, out var hit) ? hit.point : origin + c.forward * range;
        }
        else _aimPoint = _muzzle.position + transform.forward * range;

        if (_pose) _pose.aimPoint = _aimPoint;
    }

    void Shoot()
    {
        _nextShotAt = Time.time + fireInterval;

        Vector3 origin = _muzzle.position;
        Vector3 dir = _aimPoint - origin;
        // 조준점이 총구보다 뒤(벽에 바짝 붙었을 때 등)면 카메라 정면으로
        if (dir.sqrMagnitude < 0.01f || (_cam != null && Vector3.Dot(dir, _cam.transform.forward) < 0f))
            dir = _cam != null ? _cam.transform.forward : transform.forward;
        dir.Normalize();

        bool hit = Raycast(origin, dir, range, out var info);
        Vector3 end = hit ? info.point : origin + dir * range;
        if (hit)
        {
            var boss = info.collider.GetComponentInParent<BossTarget>();
            if (boss != null) boss.TakeHit(damage, dir);
        }

        if (_pose) _pose.Kick();
        if (_effects) _effects.Fire(_muzzle.position, dir, end, hit, hit ? info.normal : -dir);
    }

    // 플레이어 자신(몸 · 총)은 건너뛰고 가장 가까운 것에 닿는지. 트리거는 무시
    bool Raycast(Vector3 origin, Vector3 dir, float distance, out RaycastHit best)
    {
        best = default;
        int count = Physics.RaycastNonAlloc(origin, dir, _hits, distance, ~0, QueryTriggerInteraction.Ignore);
        float nearest = float.MaxValue;
        bool found = false;
        for (int i = 0; i < count; i++)
        {
            var h = _hits[i];
            if (h.collider.transform.IsChildOf(transform) || h.distance >= nearest) continue;
            nearest = h.distance;
            best = h;
            found = true;
        }
        return found;
    }
}
