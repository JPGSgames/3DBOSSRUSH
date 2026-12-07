using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 마법봉 공격 (논타겟팅). 좌클릭하면 거리와 상관없이
/// 조준점 방향으로 직선 마법탄을 발사합니다 (유도 없음).
/// </summary>
public class PlayerWandAttack : MonoBehaviour
{
    [Header("Magic")]
    public int magicDamage = 10;
    public float magicCooldown = 0.35f;
    public float projectileSpeed = 25f;
    public float projectileRange = 40f;

    [Header("Aim")]
    [Tooltip("조준점의 화면 위치 (0~1). 플레이어 머리에 가리지 않게 중앙보다 위")]
    public Vector2 aimViewport = new Vector2(0.5f, 0.65f);

    SimplePlayerMover _mover;
    Transform _wandPivot, _wandTip;
    float _nextAttackTime;
    float _castAge = CastTime;

    static readonly Quaternion RestPose = Quaternion.Euler(35f, 0f, 0f);
    static readonly Quaternion CastPose = Quaternion.Euler(105f, 0f, 0f);   // 앞으로 내지른 자세
    const float CastTime = 0.3f;

    void Awake()
    {
        _mover = GetComponent<SimplePlayerMover>();
        BuildWand();
    }

    void BuildWand()
    {
        _wandPivot = new GameObject("WandPivot").transform;
        _wandPivot.SetParent(transform, false);
        _wandPivot.localPosition = new Vector3(0.62f, 0.1f, 0.15f);
        _wandPivot.localRotation = RestPose;

        CreatePart(PrimitiveType.Cylinder, "Stick", new Vector3(0f, 0.4f, 0f),
            new Vector3(0.08f, 0.45f, 0.08f), new Color(0.4f, 0.25f, 0.1f));
        _wandTip = CreatePart(PrimitiveType.Sphere, "Orb", new Vector3(0f, 0.9f, 0f),
            Vector3.one * 0.2f, new Color(0.3f, 0.8f, 1f));
    }

    Transform CreatePart(PrimitiveType type, string partName, Vector3 pos, Vector3 scale, Color color)
    {
        var part = GameObject.CreatePrimitive(type);
        part.name = partName;
        var col = part.GetComponent<Collider>();
        col.enabled = false;
        Destroy(col);
        part.transform.SetParent(_wandPivot, false);
        part.transform.localPosition = pos;
        part.transform.localScale = scale;
        part.GetComponent<Renderer>().material.color = color;
        return part.transform;
    }

    void Update()
    {
        if (GameMenu.IsOpen) return;
        AnimateWand();

        var mouse = Mouse.current;
        var cam = Camera.main;
        if (mouse == null || cam == null || !mouse.leftButton.wasPressedThisFrame) return;

        // 커서가 풀려 있을 때의 클릭은 커서를 다시 잠그는 용도이므로 공격하지 않음
        var orbit = _mover ? _mover.orbitCamera : null;
        if (orbit && orbit.lockCursor && !orbit.requireRightMouse && Cursor.lockState != CursorLockMode.Locked)
            return;

        if (Time.time < _nextAttackTime) return;

        // 락온 중에는 조준을 보스에게, 아니면 화면 조준점 방향
        BossTarget locked = orbit ? orbit.LockTarget : null;
        Ray aimRay = cam.ViewportPointToRay(aimViewport);
        Vector3 forward = locked ? locked.LockPoint - transform.position : aimRay.direction;
        forward.y = 0f;
        forward.Normalize();
        if (_mover) _mover.Face(forward, 0.3f);
        else transform.rotation = Quaternion.LookRotation(forward);

        _nextAttackTime = Time.time + magicCooldown;
        if (locked) Fire(locked.LockPoint);   // 발사 순간의 위치로 직진 (유도 없음)
        else Shoot(aimRay);
    }

    void Shoot(Ray aimRay)
    {
        // 조준선이 닿는 지점을 찾되, 플레이어 자신과 플레이어 뒤쪽 물체는 무시
        float minDist = Mathf.Max(0f, Vector3.Dot(transform.position - aimRay.origin, aimRay.direction)) + 1f;
        Vector3 aimPoint = aimRay.GetPoint(minDist + projectileRange);
        float nearest = float.MaxValue;
        foreach (var hit in Physics.RaycastAll(aimRay, minDist + projectileRange, ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit.transform.IsChildOf(transform) || hit.distance < minDist || hit.distance >= nearest) continue;
            nearest = hit.distance;
            aimPoint = hit.point;
        }

        Fire(aimPoint);
    }

    void Fire(Vector3 aimPoint)
    {
        // 먼저 봉을 내지른 뒤 그 끝에서 발사
        _castAge = 0f;
        _wandPivot.localRotation = CastPose;

        Vector3 origin = _wandTip.position;
        MagicProjectile.Spawn(transform, origin, (aimPoint - origin).normalized,
            projectileSpeed, projectileRange, magicDamage);
        MagicEffects.Flash(origin, 0.9f, 0.15f);
        MagicEffects.Burst(origin, 8, 4f, 0.12f, 0.25f);
    }

    // 내지른 자세로 잠깐 멈췄다가 원래 자세로 돌아옴
    void AnimateWand()
    {
        if (_castAge >= CastTime) return;
        _castAge += Time.deltaTime;
        float k = Mathf.InverseLerp(CastTime * 0.35f, CastTime, _castAge);
        _wandPivot.localRotation = Quaternion.Slerp(CastPose, RestPose, Mathf.SmoothStep(0f, 1f, k));
    }

    void OnGUI()
    {
        var cam = Camera.main;
        if (cam == null || GameMenu.IsOpen) return;
        var orbit = _mover ? _mover.orbitCamera : null;
        BossTarget locked = orbit ? orbit.LockTarget : null;
        // 시점은 그대로 두고 조준점만 락온한 보스 위치로 이동
        Vector3 p = locked ? cam.WorldToScreenPoint(locked.LockPoint) : cam.ViewportToScreenPoint(aimViewport);
        if (p.z < 0f) return;
        GUI.DrawTexture(new Rect(p.x - 3f, Screen.height - p.y - 3f, 6f, 6f), Texture2D.whiteTexture);
    }
}
