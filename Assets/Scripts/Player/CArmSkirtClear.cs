using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 손이 치마 안에 파묻히지 않게 팔을 바깥으로 살짝 벌립니다.
/// 치마 흔들림(CCostumeSprings)이 끝난 뒤, 손 높이에서 치마가 손 쪽으로 퍼진 거리를 재고
/// 손이 그보다 안쪽이면 그만큼 위팔을 몸의 앞뒤 축으로 돌려 바깥으로 꺼냅니다. 손이 치마 밑단 아래나 허리 위면 그대로입니다.
/// CCharacterAnim이 Start에서 자동으로 붙이므로 씬을 고칠 필요가 없습니다. 수치는 임시 값입니다.
/// </summary>
[DefaultExecutionOrder(105)] // CCostumeSprings(100)가 치마를 움직인 뒤
public class CArmSkirtClear : MonoBehaviour
{
    [Tooltip("손과 치마 사이에 남길 틈 (위팔 길이에 대한 비율)")]
    [Range(0f, 1f)] public float gap = 0.25f;
    [Tooltip("한 번에 벌릴 수 있는 최대 각도 (도)")]
    [Range(0f, 60f)] public float maxAngle = 35f;
    [Tooltip("벌리고 되돌아오는 빠르기 (도/초)")]
    public float speed = 240f;

    static readonly string[] Sides = { "L", "R" };

    Transform _hips, _skirtRoot;
    Transform[] _upper, _lower, _hand;
    readonly List<(Transform from, Transform to)> _segments = new();
    float[] _angle;
    ClimbPose _climb;
    SimplePlayerMover _mover;

    void Start()
    {
        _mover = GetComponentInParent<SimplePlayerMover>();
        var found = new Dictionary<string, Transform>();
        foreach (var t in GetComponentsInChildren<Transform>()) found[t.name] = t;
        found.TryGetValue("hips", out _hips);
        found.TryGetValue("skirt-root", out _skirtRoot);
        _upper = new Transform[2]; _lower = new Transform[2]; _hand = new Transform[2];
        for (int i = 0; i < 2; i++)
        {
            found.TryGetValue("upper_arm." + Sides[i], out _upper[i]);
            found.TryGetValue("fore_arm." + Sides[i], out _lower[i]);
            found.TryGetValue("hand." + Sides[i], out _hand[i]);
        }
        if (!_hips || !_skirtRoot || System.Array.Exists(_upper, t => !t) || System.Array.Exists(_hand, t => !t)
            || System.Array.Exists(_lower, t => !t))
        {
            Debug.LogWarning("CArmSkirtClear: 치마나 팔 뼈를 찾지 못해 끕니다.");
            enabled = false;
            return;
        }
        // 치마 주름 뼈를 잇는 선분들 (허리 → 밑단)
        foreach (var t in _skirtRoot.GetComponentsInChildren<Transform>())
            if (t != _skirtRoot && t.parent != _skirtRoot && t.parent != null) _segments.Add((t.parent, t));
        _angle = new float[2];
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (_segments.Count == 0 || dt <= 0f) return;
        // 지렁이에 매달린 동안은 벽 타기 클립과 조준한 팔(ClimbPose)을 그대로 둠
        if (!_climb) _climb = GetComponentInParent<ClimbPose>();
        if (_climb && _climb.Active)
        {
            for (int i = 0; i < 2; i++) _angle[i] = 0f;
            return;
        }

        Vector3 center = _hips.position;
        Vector3 side = _upper[1].position - _upper[0].position; // 왼 → 오른 어깨
        side.y = 0f;
        if (side.sqrMagnitude < 1e-8f) return;
        Vector3 forward = Vector3.Cross(side.normalized, Vector3.up);

        for (int i = 0; i < 2; i++)
        {
            // 누워 있거나 일어나는 동안의 손 위치는 클립이 정함
            float target = _mover && _mover.Down ? 0f : Mathf.Min(maxAngle, NeededAngle(i, center, forward));
            _angle[i] = Mathf.MoveTowards(_angle[i], target, speed * dt);
            if (_angle[i] <= 0f) continue;

            Transform upper = _upper[i];
            Vector3 reach = _hand[i].position - upper.position;
            Vector3 outward = _hand[i].position - center;
            outward.y = 0f;
            // 앞뒤 축으로 돌릴 때 손이 몸 바깥으로 가는 쪽
            float sign = Vector3.Dot(Vector3.Cross(forward, reach), outward) > 0f ? 1f : -1f;
            upper.rotation = Quaternion.AngleAxis(sign * _angle[i], forward) * upper.rotation;
        }
    }

    /// <summary>이 팔의 손을 치마 밖으로 꺼내는 데 필요한 각도 (도). 파묻히지 않았으면 0</summary>
    float NeededAngle(int i, Vector3 center, Vector3 forward)
    {
        Vector3 hand = _hand[i].position;
        Vector3 flat = hand - center;
        flat.y = 0f;
        float r = flat.magnitude;
        if (r < 1e-4f) return 0f;
        Vector3 dir = flat / r;

        // 손 높이에서, 손 방향(±40°)으로 치마가 퍼진 가장 먼 거리
        float skirt = -1f;
        foreach (var (from, to) in _segments)
        {
            float y0 = from.position.y, y1 = to.position.y;
            if ((hand.y - y0) * (hand.y - y1) > 0f || Mathf.Approximately(y0, y1)) continue;
            Vector3 p = Vector3.Lerp(from.position, to.position, (hand.y - y0) / (y1 - y0)) - center;
            p.y = 0f;
            if (p.sqrMagnitude < 1e-8f || Vector3.Dot(p.normalized, dir) < 0.766f) continue; // cos 40°
            skirt = Mathf.Max(skirt, Vector3.Dot(p, dir));
        }
        if (skirt < 0f) return 0f; // 이 높이에 치마가 없음 (밑단 아래 · 허리 위)

        float upperLength = Vector3.Distance(_upper[i].position, _lower[i].position);
        float push = skirt + gap * upperLength - r;
        if (push <= 0f) return 0f;
        float reach = Vector3.Distance(_upper[i].position, hand);
        return Mathf.Asin(Mathf.Clamp01(push / Mathf.Max(1e-4f, reach))) * Mathf.Rad2Deg;
    }
}
