using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 컷신 전용: 총을 손가락에 걸고 돌리는 가장 빠른 순간에, 총구가 지나간 자리에 흰 초승달 모양의 호(분홍 테두리)를 그립니다.
/// 총은 그대로 보이고 호만 덧그립니다. 컷신이 애니메이션을 샘플한 뒤 <see cref="Show"/>로 지금 클립 시각을 알려 줍니다.
/// 클립을 미리 샘플해 총구 · 회전축(방아쇠) 자리를 컷신 모델 기준으로 기억해 둡니다 (로딩 화면에서 한 번만).
/// </summary>
public class GunIntroSpinArc : MonoBehaviour
{
    const float ClipFps = 24f;
    const int SubSteps = 8;              // 클립 한 프레임을 나눠 기억하는 수
    const float MinSpeed = 45f;          // 이 속도(도/클립 프레임)부터 보이기 시작
    const float FullSpeed = 60f;         // 이 속도부터 다 보임
    const float Trail = 1.2f;            // 호의 길이: 몇 클립 프레임 전 총구 자리까지
    const int Sections = 14;
    const float BodyWidth = 0.22f;       // 흰 몸통 폭 (회전축 ~ 총구 거리 대비, 가장 두꺼운 곳)
    const float EdgeWidth = 0.06f;       // 바깥 분홍 테두리 폭
    static readonly Color BodyColor = new(1f, 0.95f, 0.97f, 0.75f);
    static readonly Color EdgeColor = new(0.81f, 0.24f, 0.41f, 0.95f);

    struct Sample { public Vector3 pivot, tip; public float speed; }

    Transform _rig;
    const float Step = 1f / (ClipFps * SubSteps);
    // 기억한 구간: _from부터 Step 간격. 클립을 100번 넘게 재생해 봐야 구해져서 한 번만 구해 둠. 모델 기준이라 모델을 어디에 놓아도 같음
    static AnimationClip _sampledClip;
    static float _from;
    static readonly List<Sample> _samples = new();
    Mesh _mesh;
    Material _material;
    MeshRenderer _renderer;
    readonly List<Vector3> _verts = new();
    readonly List<Color> _colors = new();
    readonly List<int> _tris = new();

    /// <summary>총구가 지나가는 자리를 미리 구해 둠 (로딩 화면)</summary>
    public static void Warm(GameObject rig, AnimationClip clip)
    {
        var cog = FindDeep(rig.transform, "COG");
        var trigger = FindDeep(rig.transform, "TRIGGER");
        var revolver = FindDeep(rig.transform, "revolver");
        var smr = revolver ? revolver.GetComponent<SkinnedMeshRenderer>() : null;
        if (cog && trigger && smr && smr.sharedMesh) Measure(rig, clip, cog, trigger, smr);
    }

    /// <summary>컷신 모델과 클립으로 준비합니다. 총(COG · TRIGGER 뼈, revolver 메시)을 못 찾으면 null.</summary>
    public static GunIntroSpinArc Create(GameObject rig, AnimationClip clip)
    {
        var cog = FindDeep(rig.transform, "COG");
        var trigger = FindDeep(rig.transform, "TRIGGER");
        var revolver = FindDeep(rig.transform, "revolver");
        var smr = revolver ? revolver.GetComponent<SkinnedMeshRenderer>() : null;
        if (!cog || !trigger || !smr || !smr.sharedMesh) return null;

        var go = new GameObject("GunIntroSpinArc");
        var arc = go.AddComponent<GunIntroSpinArc>();
        if (!arc.Prepare(rig, clip, cog, trigger, smr)) { Destroy(go); return null; }
        return arc;
    }

    // 빠르게 도는 구간이 없으면 false
    static bool Measure(GameObject rig, AnimationClip clip, Transform cog, Transform trigger, SkinnedMeshRenderer smr)
    {
        if (_sampledClip == clip && _samples.Count > 0) return true;
        _sampledClip = clip;
        _samples.Clear();
        var root = rig.transform;

        // 총구: 메시 상자의 여섯 면 가운데 중 방아쇠(회전축)에서 가장 먼 곳 (총열 끝).
        // 총은 COG에 붙은 단단한 물체라 바인드 포즈로 COG 기준 자리를 바로 구함 (메시 읽기 권한 없이)
        int cogIndex = System.Array.IndexOf(smr.bones, cog);
        var mesh = smr.sharedMesh;
        if (cogIndex < 0 || cogIndex >= mesh.bindposes.Length) return false;
        Matrix4x4 toCog = mesh.bindposes[cogIndex];
        clip.SampleAnimation(rig, 0f);
        Vector3 pivotCog = cog.InverseTransformPoint(trigger.position);
        Vector3 tipCog = pivotCog;
        float best = 0f;
        Bounds box = mesh.bounds;
        for (int axis = 0; axis < 3; axis++)
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 face = box.center;
                face[axis] += side * box.extents[axis];
                Vector3 p = toCog.MultiplyPoint3x4(face);
                float d = (p - pivotCog).sqrMagnitude;
                if (d > best) { best = d; tipCog = p; }
            }
        if (best <= 0f) return false;

        // 빠르게 도는 구간만 촘촘히 기억: 먼저 프레임마다 재서 구간을 찾음
        int frames = Mathf.FloorToInt(clip.length * ClipFps);
        int first = -1, last = -1;
        Quaternion prev = Quaternion.identity;
        for (int f = 0; f <= frames; f++)
        {
            clip.SampleAnimation(rig, f / ClipFps);
            Quaternion q = Quaternion.Inverse(root.rotation) * cog.rotation;
            if (f > 0 && Quaternion.Angle(prev, q) >= MinSpeed * 0.5f)
            {
                if (first < 0) first = f - 1;
                last = f;
            }
            prev = q;
        }
        if (first < 0) return false;

        _from = Mathf.Max(0f, (first - 2) / ClipFps);
        float to = Mathf.Min(clip.length, (last + 1) / ClipFps);
        Quaternion before = Quaternion.identity;
        for (float t = _from; t <= to + 1e-4f; t += Step)
        {
            clip.SampleAnimation(rig, t);
            Quaternion q = Quaternion.Inverse(root.rotation) * cog.rotation;
            float speed = _samples.Count > 0 ? Quaternion.Angle(before, q) * SubSteps : 0f;
            before = q;
            _samples.Add(new Sample
            {
                pivot = root.InverseTransformPoint(cog.TransformPoint(pivotCog)),
                tip = root.InverseTransformPoint(cog.TransformPoint(tipCog)),
                speed = speed,
            });
        }
        clip.SampleAnimation(rig, 0f);
        return true;
    }

    bool Prepare(GameObject rig, AnimationClip clip, Transform cog, Transform trigger, SkinnedMeshRenderer smr)
    {
        if (!Measure(rig, clip, cog, trigger, smr)) return false;
        _rig = rig.transform;
        _mesh = new Mesh { name = "GunIntroSpinArc" };
        _mesh.MarkDynamic();
        gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
        _renderer = gameObject.AddComponent<MeshRenderer>();
        var shader = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
        _material = new Material(shader) { color = Color.white };
        if (_material.HasProperty("_Cull")) _material.SetFloat("_Cull", 0f);
        _renderer.sharedMaterial = _material;
        _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        _renderer.receiveShadows = false;
        _renderer.enabled = false;
        return true;
    }

    Sample At(float time)
    {
        float x = (time - _from) / Step;
        int i = Mathf.Clamp(Mathf.FloorToInt(x), 0, _samples.Count - 1);
        int j = Mathf.Min(i + 1, _samples.Count - 1);
        float u = Mathf.Clamp01(x - i);
        Sample a = _samples[i], b = _samples[j];
        return new Sample
        {
            pivot = Vector3.Lerp(a.pivot, b.pivot, u),
            tip = Vector3.Lerp(a.tip, b.tip, u),
            speed = Mathf.Lerp(a.speed, b.speed, u),
        };
    }

    /// <summary>지금 클립 시각(초)에 맞춰 호를 다시 그립니다.</summary>
    public void Show(float time)
    {
        if (_samples.Count < 2 || !_rig) { _renderer.enabled = false; return; }
        float end = _from + Step * (_samples.Count - 1);
        float strength = time < _from || time > end ? 0f : Mathf.InverseLerp(MinSpeed, FullSpeed, At(time).speed);
        if (strength <= 0f) { _renderer.enabled = false; return; }

        _verts.Clear(); _colors.Clear(); _tris.Clear();
        float span = Trail / ClipFps;
        Color body = BodyColor, edge = EdgeColor;
        body.a *= strength;
        edge.a *= strength;
        for (int k = 0; k <= Sections; k++)
        {
            float w = k / (float)Sections;            // 0 = 가장 오래된 끝(뾰족), 1 = 지금 총구(가장 두꺼움)
            var s = At(Mathf.Max(_from, time - span * (1f - w)));
            Vector3 radius = s.tip - s.pivot;
            Vector3 inner = _rig.TransformPoint(s.pivot + radius * (1f - BodyWidth * w));
            Vector3 tip = _rig.TransformPoint(s.tip);
            Vector3 outer = _rig.TransformPoint(s.pivot + radius * (1f + EdgeWidth * w));
            _verts.Add(inner); _verts.Add(tip); _verts.Add(tip); _verts.Add(outer);
            _colors.Add(body); _colors.Add(body); _colors.Add(edge); _colors.Add(edge);
            if (k == 0) continue;
            int a = (k - 1) * 4, b = k * 4;
            _tris.AddRange(new[] { a, a + 1, b + 1, a, b + 1, b });              // 흰 몸통
            _tris.AddRange(new[] { a + 2, a + 3, b + 3, a + 2, b + 3, b + 2 });  // 분홍 테두리
        }
        _mesh.Clear();
        _mesh.SetVertices(_verts);
        _mesh.SetColors(_colors);
        _mesh.SetTriangles(_tris, 0);
        _mesh.RecalculateBounds();
        _renderer.enabled = true;
    }

    void OnDestroy()
    {
        if (_mesh) Destroy(_mesh);
        if (_material) Destroy(_material);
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
