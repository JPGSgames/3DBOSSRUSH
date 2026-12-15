using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 지렁이 머리가 지나온 길과 앞으로 갈 길. 몸통은 이 길을 거리로 되짚어 따라옵니다.
/// 같은 간격의 점으로 저장하고, 위치는 길의 시작부터 잰 거리(m)로 찾습니다.
/// </summary>
public class WormPath
{
    const float Step = 0.25f;

    readonly List<Vector3> _points = new List<Vector3>();
    readonly List<Vector3> _ups = new List<Vector3>(); // 몸이 갑자기 뒤집히지 않게 이어 온 위쪽 방향
    float _start;

    public float End => _start + (_points.Count - 1) * Step;
    public Vector3 EndPoint => _points[_points.Count - 1];
    /// <summary>길 끝에서 나아가는 방향. 다음 길이 매끄럽게 이어지게 함</summary>
    public Vector3 EndDirection { get; private set; }

    public WormPath(Vector3 from, Vector3 direction, Vector3 up)
    {
        EndDirection = direction.normalized;
        _points.Add(from);
        _ups.Add(Vector3.ProjectOnPlane(up, direction).normalized);
    }

    public void LineTo(Vector3 to)
    {
        while (true)
        {
            Vector3 last = EndPoint, d = to - last;
            float length = d.magnitude;
            if (length < Step) return;
            d /= length;
            _ups.Add(Quaternion.FromToRotation(EndDirection, d) * _ups[_ups.Count - 1]);
            _points.Add(last + d * Step);
            EndDirection = d;
        }
    }

    /// <summary>지금 방향으로 매끄럽게 이어 나가 to에 arrive 방향으로 닿는 곡선. handle이 클수록 크게 휨</summary>
    public void CurveTo(Vector3 to, Vector3 arrive, float handle) => CurveTo(to, arrive, handle, handle);

    public void CurveTo(Vector3 to, Vector3 arrive, float leave, float reach)
    {
        Vector3 a = EndPoint, b = a + EndDirection * leave, c = to - arrive.normalized * reach;
        int n = Mathf.CeilToInt((Vector3.Distance(a, b) + Vector3.Distance(b, c) + Vector3.Distance(c, to)) / (Step * 2f));
        for (int i = 1; i <= n; i++)
        {
            float t = (float)i / n, u = 1f - t;
            LineTo(u * u * u * a + 3f * u * u * t * b + 3f * u * t * t * c + t * t * t * to);
        }
    }

    public Vector3 Position(float at)
    {
        int i = Index(at, out float k);
        return Vector3.Lerp(_points[i], _points[i + 1], k);
    }

    public Vector3 Direction(float at) => (Position(at + Step * 2f) - Position(at - Step * 2f)).normalized;

    public Vector3 Up(float at)
    {
        int i = Index(at, out float k);
        return Vector3.Slerp(_ups[i], _ups[i + 1], k);
    }

    int Index(float at, out float k)
    {
        float f = Mathf.Clamp((at - _start) / Step, 0f, _points.Count - 1.001f);
        int i = (int)f;
        k = f - i;
        return i;
    }

    /// <summary>at 뒤로 미리 만들어 둔 길을 버림 (가던 길을 그만두고 새로 이을 때)</summary>
    public void Cut(float at)
    {
        int keep = Mathf.Clamp(Mathf.CeilToInt((at - _start) / Step) + 1, 2, _points.Count);
        if (keep >= _points.Count) return;
        _points.RemoveRange(keep, _points.Count - keep);
        _ups.RemoveRange(keep, _ups.Count - keep);
        EndDirection = (_points[keep - 1] - _points[keep - 2]).normalized;
    }

    /// <summary>꼬리까지 지나가 더 쓰지 않는 앞부분을 버림</summary>
    public void Forget(float before)
    {
        int n = Mathf.Min((int)((before - _start) / Step), _points.Count - 8);
        if (n < 200) return; // 조금씩 자주 지우지 않게 모아서
        _points.RemoveRange(0, n);
        _ups.RemoveRange(0, n);
        _start += n * Step;
    }
}
