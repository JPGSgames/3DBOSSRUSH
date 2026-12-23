using UnityEngine;

/// <summary>
/// 컷신 전용 스미어: 총이 손가락에 걸려 빨리 도는 동안 총열이 휘어 총구 쪽이 늦게 끌려오고, 살짝 늘어납니다.
/// 손잡이는 손에 붙어 있고, 멈추는 순간 늦던 총구가 따라붙어 제 모양으로 돌아옵니다. 수치는 모두 임시 값입니다.
/// </summary>
public class GunIntroSmear : MonoBehaviour
{
    const float ClipFps = 24f;
    const int SubSteps = 8;
    public const float Delay = 0.62f / ClipFps;  // 총구가 늦는 시간 (초)
    const float MaxBend = 78f;                   // 가장 많이 휘는 각도 (도)
    const float Stretch = 0.16f;                 // 가장 빠를 때 총열이 늘어나는 비율
    const float FullSpeed = 150f;                // 이 속도(도/클립 프레임)에서 다 늘어남

    float[] _angle;           // 클립 시각마다 회전축 둘레로 돈 각도 (도, 누적)
    Vector3 _pivot, _axis, _barrel;
    float _length;
    Vector3[] _rest, _restNormal, _verts, _normals;
    float[] _weight;
    Matrix4x4 _toCog, _fromCog;
    Mesh _mesh;
    bool _bent;

    // 클립을 처음부터 끝까지 재생해 봐야 구해져서(약 0.1초) 한 번만 구해 둠. 모델 기준이라 모델을 어디에 놓아도 같음
    static AnimationClip _turnsOf;
    static Quaternion[] _turns;

    /// <summary>클립 시각마다 총이 돌아간 방향을 미리 구해 둠 (로딩 화면)</summary>
    public static void Warm(GameObject rig, AnimationClip clip)
    {
        var cog = Find(rig.transform, "COG");
        if (cog) Turns(rig, clip, cog);
    }

    static Quaternion[] Turns(GameObject rig, AnimationClip clip, Transform cog)
    {
        if (_turns != null && _turnsOf == clip) return _turns;
        var q = new Quaternion[Mathf.CeilToInt(clip.length * ClipFps * SubSteps) + 1];
        for (int i = 0; i < q.Length; i++) { clip.SampleAnimation(rig, i / (ClipFps * SubSteps)); q[i] = (rig.transform.worldToLocalMatrix * cog.localToWorldMatrix).rotation; }   // 행렬로 재야 좌우로 뒤집힌 모델에서도 휘는 방향이 맞음
        clip.SampleAnimation(rig, 0f);
        _turnsOf = clip;
        return _turns = q;
    }

    public static GunIntroSmear Create(GameObject rig, AnimationClip clip)
    {
        var cog = Find(rig.transform, "COG"); var trigger = Find(rig.transform, "TRIGGER"); var gun = Find(rig.transform, "revolver");
        var smr = gun ? gun.GetComponent<SkinnedMeshRenderer>() : null;
        if (!cog || !trigger || !smr || !smr.sharedMesh || !smr.sharedMesh.isReadable) return null;
        var s = rig.AddComponent<GunIntroSmear>();
        s.Prepare(rig, clip, cog, trigger, smr);
        return s;
    }

    void Prepare(GameObject rig, AnimationClip clip, Transform cog, Transform trigger, SkinnedMeshRenderer smr)
    {
        _mesh = Instantiate(smr.sharedMesh); _mesh.MarkDynamic(); smr.sharedMesh = _mesh;
        _toCog = _mesh.bindposes[System.Array.IndexOf(smr.bones, cog)]; _fromCog = _toCog.inverse;
        _rest = _mesh.vertices; _restNormal = _mesh.normals; _verts = (Vector3[])_rest.Clone(); _normals = (Vector3[])_restNormal.Clone();
        clip.SampleAnimation(rig, 0f);
        _pivot = cog.InverseTransformPoint(trigger.position);

        // 회전축: 가장 빨리 돈 순간의 축 (COG 기준). 각도는 그 축으로 돈 만큼만 셈
        var q = Turns(rig, clip, cog);
        int n = q.Length;
        float best = 0f;
        for (int i = 1; i < n; i++)
        {
            (Quaternion.Inverse(q[i - 1]) * q[i]).ToAngleAxis(out float a, out Vector3 x);
            if (a > 180f) { a = 360f - a; x = -x; }
            if (a > best) { best = a; _axis = x; }
        }
        _angle = new float[n];
        for (int i = 1; i < n; i++)
        {
            (Quaternion.Inverse(q[i - 1]) * q[i]).ToAngleAxis(out float a, out Vector3 x);
            if (a > 180f) a -= 360f;
            _angle[i] = _angle[i - 1] + a * Vector3.Dot(x, _axis);
        }

        // 총열 방향: 축에 수직인 면에서 방아쇠로부터 가장 먼 꼭짓점 쪽
        _length = 0f;
        foreach (var v in _rest)
        {
            Vector3 d = Vector3.ProjectOnPlane(_toCog.MultiplyPoint3x4(v) - _pivot, _axis);
            if (d.magnitude > _length) { _length = d.magnitude; _barrel = d.normalized; }
        }
        _weight = new float[_rest.Length];
        for (int i = 0; i < _rest.Length; i++)
        {
            float s = Mathf.Clamp01(Vector3.Dot(_toCog.MultiplyPoint3x4(_rest[i]) - _pivot, _barrel) / _length);
            _weight[i] = Mathf.Pow(s, 1.35f);
        }
    }

    float AngleAt(float time)
    {
        float x = Mathf.Clamp(time * ClipFps * SubSteps, 0f, _angle.Length - 1.001f);
        int i = (int)x;
        return Mathf.Lerp(_angle[i], _angle[i + 1], x - i);
    }

    /// <summary>휜 총구가 실제로 있는 자리의 클립 시각 (호 궤적의 끝을 총구에 붙이는 데 씀)</summary>
    public float TipTime(float time)
    {
        float raw = AngleAt(time) - AngleAt(time - Delay);
        if (Mathf.Abs(raw) < 0.5f) return time;
        return time - Delay * Mathf.Clamp01(MaxBend * (float)System.Math.Tanh(raw / MaxBend) / raw);
    }

    /// <summary>지금 클립 시각(초)에 맞춰 총을 휩니다.</summary>
    public void Show(float time)
    {
        float now = AngleAt(time);
        float speed = Mathf.Abs(now - AngleAt(time - 0.5f / ClipFps)) * 2f;
        float tip = now - AngleAt(time - Delay);
        if (Mathf.Abs(tip) < 0.5f)
        {
            if (_bent) { _mesh.vertices = _rest; _mesh.normals = _restNormal; _bent = false; }
            return;
        }
        _bent = true;
        float grow = Stretch * Mathf.Clamp01(speed / FullSpeed);
        for (int i = 0; i < _rest.Length; i++)
        {
            float w = _weight[i];
            if (w <= 0f) { _verts[i] = _rest[i]; _normals[i] = _restNormal[i]; continue; }
            float bend = now - AngleAt(time - Delay * w);
            bend = MaxBend * (float)System.Math.Tanh(bend / MaxBend);
            Quaternion turn = Quaternion.AngleAxis(-bend, _axis);
            Vector3 d = _toCog.MultiplyPoint3x4(_rest[i]) - _pivot;
            d += _barrel * (Vector3.Dot(d, _barrel) * grow * w);
            _verts[i] = _fromCog.MultiplyPoint3x4(_pivot + turn * d);
            _normals[i] = _fromCog.MultiplyVector(turn * _toCog.MultiplyVector(_restNormal[i])).normalized;
        }
        _mesh.vertices = _verts;
        _mesh.normals = _normals;
        _mesh.RecalculateBounds();
    }

    void OnDestroy() { if (_mesh) Destroy(_mesh); }

    static Transform Find(Transform root, string name)
    {
        if (root.name == name) return root;
        foreach (Transform c in root) { var f = Find(c, name); if (f) return f; }
        return null;
    }
}
