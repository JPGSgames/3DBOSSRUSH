using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

/// <summary>
/// 카메라가 보스 몸속에 들어갔거나 바로 앞까지 붙었을 때(PlayerOrbitCamera.InsideBoss) 화면을 가로지르는 그 몸을 그리지 않게 함 (SeeThroughView가 부름).
/// 시선마다 몸을 다 빠져나오는 거리를 작은 그림 한 장(BossCutMask.shader)으로 그려 두면 보스 셰이더(AnimeSurface, BossCut.hlsl)가 거기까지만 비우고,
/// 밖으로 나왔다가 다시 만나는 몸은 그대로 남깁니다. 충돌 · 그림자는 그대로입니다. 수치는 모두 임시 값입니다.
/// </summary>
public class BossCut
{
    public const string ShaderPath = "BossCutMask";

    const float Touch = 1f;        // 카메라가 몸 겉면에 이만큼 붙으면 속으로 침 (m). PlayerOrbitCamera.InsideBoss가 풀리는 거리보다 넉넉하게
    const float Spikes = 3f;       // 몸을 빠져나온 뒤에도 이만큼 더 비움 (m). 가시까지 들어가는 크기
    const int MaxBody = 40;        // BossCutMask.shader와 같은 값
    const int MaskWidth = 320;

    static readonly int MaskId = Shader.PropertyToID("_BossCutMask"), VpId = Shader.PropertyToID("_BossCutVP"), CutId = Shader.PropertyToID("_BossCut");
    static readonly int AId = Shader.PropertyToID("_BodyA"), BId = Shader.PropertyToID("_BodyB"), InverseId = Shader.PropertyToID("_InvVP");
    static readonly int EyeId = Shader.PropertyToID("_Eye"), SkinId = Shader.PropertyToID("_Skin"), KindId = Shader.PropertyToID("_SceneryKind");

    readonly Vector4[] _a = new Vector4[MaxBody], _b = new Vector4[MaxBody];
    readonly Dictionary<BossTarget, CapsuleCollider[]> _bodies = new Dictionary<BossTarget, CapsuleCollider[]>();
    int _count;
    Vector4 _cut;
    RenderTexture _mask;
    Material _material;

    /// <summary>이번 프레임에 비울 자리를 그림. 카메라 위치가 정해진 뒤에 부름</summary>
    /// <param name="amount">비운 정도 (0이면 끔)</param>
    public void Draw(Camera camera, float amount)
    {
        if (amount <= 0f || !Ready()) { Off(); return; }
        Vector3 eye = camera.transform.position;
        Collect(eye);
        _cut = new Vector4(eye.x, eye.y, eye.z, _count > 0 ? amount : 0f);
        if (_count == 0) return;

        Matrix4x4 vp = camera.projectionMatrix * camera.worldToCameraMatrix;
        _material.SetVectorArray(AId, _a);
        _material.SetVectorArray(BId, _b);
        _material.SetMatrix(InverseId, vp.inverse);
        _material.SetVector(EyeId, new Vector4(eye.x, eye.y, eye.z, _count));
        _material.SetVector(SkinId, new Vector4(Touch, Spikes));
        var before = RenderTexture.active;
        Graphics.Blit(null, _mask, _material);
        RenderTexture.active = before;
        Shader.SetGlobalTexture(MaskId, _mask);
        Shader.SetGlobalMatrix(VpId, vp);
    }

    /// <summary>카메라마다 그리기 직전에 부름: 다른 카메라에는 보스가 원래대로 보이게</summary>
    public void Apply(bool on) => Shader.SetGlobalVector(CutId, on ? _cut : Vector4.zero);

    public void Off()
    {
        _cut = Vector4.zero;
        _bodies.Clear(); // 다음에는 다시 찾음 (난이도 · 모델이 바뀌었을 수 있음)
    }

    public void Dispose()
    {
        Off();
        Apply(false);
        if (_mask) { _mask.Release(); Object.Destroy(_mask); }
        if (_material) Object.Destroy(_material);
    }

    bool Ready()
    {
        if (!_material)
        {
            var shader = Resources.Load<Shader>(ShaderPath);
            if (!shader) return false;
            _material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        }
        if (_mask) return true;
        _mask = new RenderTexture(MaskWidth, MaskWidth * 9 / 16, 0, GraphicsFormat.R16_SFloat) { name = "BossCutMask", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        return _mask.Create();
    }

    /// <summary>카메라가 붙은 보스의 몸 마디를 모음. 떨어져 있는 다른 보스는 자르지 않음</summary>
    void Collect(Vector3 eye)
    {
        _count = 0;
        foreach (var boss in BossTarget.All)
        {
            if (!boss || !boss.isActiveAndEnabled) continue;
            if (!_bodies.TryGetValue(boss, out var body))
            {
                _bodies[boss] = body = boss.GetComponentsInChildren<CapsuleCollider>(true);
                Mark(boss);
            }
            int first = _count;
            bool touched = false;
            foreach (var c in body)
            {
                if (_count >= MaxBody) break;
                if (!c || !c.enabled || !c.gameObject.activeInHierarchy) continue;
                Transform t = c.transform;
                Vector3 scale = t.lossyScale;
                Vector3 axis = (c.direction == 0 ? t.right : c.direction == 1 ? t.up : t.forward) * (Mathf.Max(0f, c.height * 0.5f - c.radius) * scale[c.direction]);
                float r = c.radius * Mathf.Max(scale[(c.direction + 1) % 3], scale[(c.direction + 2) % 3]) + WormBoss.Bulge(c);
                Vector3 middle = t.TransformPoint(c.center), a = middle - axis, b = middle + axis;
                bool near = Distance(eye, a, b) - r < Touch;
                touched |= near;
                _a[_count] = new Vector4(a.x, a.y, a.z, r);
                _b[_count++] = new Vector4(b.x, b.y, b.z, near ? 1f : 0f);
            }
            if (!touched) _count = first;
        }
    }

    /// <summary>잘라도 되는 보스 몸이라고 재질에 표시함. 같은 셰이더를 쓰는 구멍 둘레의 흙더미와 돌까지 잘리지 않게</summary>
    static void Mark(BossTarget boss)
    {
        foreach (var r in boss.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            foreach (var m in r.materials) // 원본 에셋이 아니라 보스가 쓰는 복사본
                if (m && m.HasFloat(KindId)) m.SetFloat(KindId, -1f);
    }

    static float Distance(Vector3 p, Vector3 a, Vector3 b)
    {
        Vector3 ab = b - a;
        return Vector3.Distance(p, a + ab * Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(1e-4f, ab.sqrMagnitude)));
    }
}
