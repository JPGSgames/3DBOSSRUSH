using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 컷신 전용: 모자의 다이아 장식(hat-root 아래 diamond 뼈들)이 모자 둘레를 천천히 돌며 둥실 떠다니게 합니다.
/// 애니메이션 · 옷 흔들림(CCostumeSprings, 100)이 끝난 뒤에 뼈를 덮어씁니다.
/// 게임이 멈춰 있어도(timeScale 0) 실제 시간으로 움직입니다.
/// </summary>
[DefaultExecutionOrder(110)]
public class GunIntroHatGems : MonoBehaviour
{
    [Tooltip("모자 둘레를 도는 속도 (도/초)")]
    public float orbitSpeed = 25f;
    [Tooltip("원래 자리보다 바깥으로 떠 있는 정도 (1 = 원래 둘레)")]
    public float radiusScale = 1.15f;
    [Tooltip("위아래로 둥실거리는 높이 (둘레 반지름 대비)")]
    public float bobHeight = 0.12f;
    [Tooltip("둥실거리는 빠르기 (Hz)")]
    public float bobSpeed = 0.7f;
    [Tooltip("움직임이 0에서 다 빨라질 때까지 걸리는 시간 (초)")]
    public float easeIn = 0.8f;

    class Gem
    {
        public Transform bone;
        public Vector3 restPos;      // hat-root 기준
        public Quaternion restRot;
        public float phase;
    }

    readonly List<Gem> _gems = new();
    Transform _hatRoot;
    Vector3 _center, _axis;          // hat-root 기준: 다이아 둘레의 가운데와 회전축
    float _radius;
    float _angle, _time;

    void Start()
    {
        _hatRoot = FindDeep(transform, "hat-root");
        if (!_hatRoot) { enabled = false; return; }

        foreach (Transform t in _hatRoot)
            if (t.name.StartsWith("diamond") && !t.name.EndsWith("_end"))
                _gems.Add(new Gem { bone = t, restPos = t.localPosition, restRot = t.localRotation });
        if (_gems.Count < 2) { enabled = false; return; }

        // 둘레의 가운데
        _center = Vector3.zero;
        foreach (var g in _gems) _center += g.restPos;
        _center /= _gems.Count;

        // 회전축: 세상 위쪽을 기준으로 다이아들을 둘레 순서로 놓고, 그 둘레가 이루는 면의 법선
        Vector3 up = _hatRoot.InverseTransformDirection(Vector3.up).normalized;
        Vector3 refDir = Vector3.ProjectOnPlane(_gems[0].restPos - _center, up).normalized;
        if (refDir.sqrMagnitude < 1e-6f) refDir = Vector3.Cross(up, Vector3.right).normalized;
        float AngleOf(Vector3 p) => Vector3.SignedAngle(refDir, Vector3.ProjectOnPlane(p - _center, up), up);
        _gems.Sort((a, b) => AngleOf(a.restPos).CompareTo(AngleOf(b.restPos)));

        Vector3 normal = Vector3.zero;
        for (int i = 0; i < _gems.Count; i++)
            normal += Vector3.Cross(_gems[i].restPos - _center, _gems[(i + 1) % _gems.Count].restPos - _center);
        _axis = normal.sqrMagnitude > 1e-10f ? normal.normalized : up;
        if (Vector3.Dot(_axis, up) < 0f) _axis = -_axis;

        _radius = 0f;
        foreach (var g in _gems) _radius += Vector3.ProjectOnPlane(g.restPos - _center, _axis).magnitude;
        _radius /= _gems.Count;

        // 둘레를 따라 물결치듯 차례로 오르내림
        for (int i = 0; i < _gems.Count; i++)
            _gems[i].phase = i * Mathf.PI * 2f * 2f / _gems.Count;
    }

    void LateUpdate()
    {
        float dt = Time.unscaledDeltaTime;
        _time += dt;
        float ramp = easeIn > 0f ? Mathf.SmoothStep(0f, 1f, _time / easeIn) : 1f;
        _angle += orbitSpeed * ramp * dt;

        Quaternion orbit = Quaternion.AngleAxis(_angle, _axis);
        float bobTime = _time * bobSpeed * Mathf.PI * 2f;
        foreach (var g in _gems)
        {
            Vector3 offset = g.restPos - _center;
            Vector3 along = Vector3.Project(offset, _axis);
            Vector3 flat = offset - along;
            flat *= Mathf.Lerp(1f, radiusScale, ramp);
            float bob = Mathf.Sin(bobTime + g.phase) * bobHeight * _radius * ramp;

            g.bone.localPosition = _center + orbit * (flat + along) + _axis * bob;
            // 모자에 붙어 있던 방향을 그대로 유지한 채 둘레를 따라서만 돎 (제자리 회전 없음)
            g.bone.localRotation = orbit * g.restRot;
        }
    }

    static Transform FindDeep(Transform root, string name)
    {
        if (root.name == name) return root;
        foreach (Transform child in root)
        {
            var found = FindDeep(child, name);
            if (found) return found;
        }
        return null;
    }
}
