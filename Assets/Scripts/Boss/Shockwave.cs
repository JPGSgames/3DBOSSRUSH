using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 지진 충격파: 중심에서 원으로 퍼져 나가는 투명한 흰 파동. 발바닥 높이로 바닥에 넓게 깔려 퍼지고, 그 앞머리에 다리 높이의 벽이 있어 점프로 넘어야 피함. 눈에 보이고, 점프로 넘어야만 피함
/// (서 있거나 슬라이딩 중이면 맞고, 슬라이딩 시작 무적도 통하지 않음). 수치는 모두 임시 값입니다.
/// </summary>
public class Shockwave : MonoBehaviour
{
    const int Segments = 72;
    const int Stride = 5;
    const float RiseDistance = 14f;   // 이만큼 퍼지는 동안 벽이 바닥에서 서서히 솟아오름 (몸 가까이에서는 거의 평평)
    const float StartRadius = 2f;   // 지렁이 몸 바깥에서 시작 (몸에 하얀 통이 생겨 보이지 않게)
    const float TrailLength = 13f;   // 벽 뒤로 발목 높이로 깔려 따라오는 파동의 길이 (m)
    static readonly List<Shockwave> All = new List<Shockwave>();
    static Material _material;

    Vector3 _center;
    float _speed, _maxRadius, _width, _height, _radius, _previous, _clear;
    int _damage;
    Transform _player;
    PlayerVitals _vitals;
    Mesh _mesh;
    Renderer _renderer;
    MaterialPropertyBlock _block;
    SimplePlayerMover _mover;
    Vector3[] _vertices;
    bool _hitDone;

    /// <param name="width">벽 두께 (m)</param>
    /// <param name="height">벽 높이 (m). 이보다 발이 높이 떠 있어야 피함</param>
    public static void Spawn(Vector3 center, float speed, float maxRadius, float width, float height, int damage, Transform player)
    {
        var go = new GameObject("Shockwave", typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.position = center;
        var wave = go.AddComponent<Shockwave>();
        wave._center = center;
        wave._speed = speed;
        wave._maxRadius = maxRadius;
        wave._width = width;
        wave._height = height;
        wave._clear = height * 0.75f;
        wave._damage = damage;
        wave._player = player;
        if (player && player.TryGetComponent(out SimplePlayerMover mover)) wave._vitals = PlayerVitals.Of(mover);
        wave._radius = StartRadius;
        wave._mover = player ? player.GetComponent<SimplePlayerMover>() : null;
        wave._previous = 0f;
        wave.BuildMesh();
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = SharedMaterial();
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        wave._renderer = r;
        wave._block = new MaterialPropertyBlock();
        All.Add(wave);
        Sfx.At("Boss_Shockwave", center);
    }

    public static void ClearAll()
    {
        for (int i = All.Count - 1; i >= 0; i--) if (All[i]) Destroy(All[i].gameObject);
        All.Clear();
    }

    static Material SharedMaterial()
    {
        if (_material) return _material;
        // 꼭짓점 색(알파)을 그대로 쓰고 양면이 보이는 반투명 셰이더
        var shader = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
        _material = new Material(shader) { color = Color.white };
        if (_material.HasProperty("_Cull")) _material.SetFloat("_Cull", 0f);
        return _material;
    }

    void BuildMesh()
    {
        _mesh = new Mesh { name = "Shockwave" };
        _mesh.MarkDynamic();
        _vertices = new Vector3[(Segments + 1) * Stride];
        var triangles = new List<int>();
        for (int i = 0; i < Segments; i++)
        {
            int a = i * Stride, b = (i + 1) * Stride;
            // 다섯 점: 0 바깥 아래, 1 바깥 위, 2 안쪽 위, 3 안쪽 아래, 4 뒤로 깔린 바닥 파동의 끝. 바깥 벽 · 윗면 · 안쪽 벽 · 깔린 파동
            for (int k = 0; k < 4; k++)
            {
                int p = a + k, q = a + k + 1, pn = b + k, qn = b + k + 1;
                triangles.AddRange(new[] { p, q, pn, q, qn, pn });
            }
        }
        _mesh.vertices = _vertices;
        _mesh.triangles = triangles.ToArray();
        // 반투명: 벽은 옅게, 바닥에 깔린 파동은 앞머리에서 가장 진하고 뒤로 갈수록 사라짐
        var colors = new Color[_vertices.Length];
        for (int i = 0; i <= Segments; i++)
        {
            int v = i * Stride;
            colors[v] = new Color(1f, 1f, 1f, 0.42f);       // 바깥 아래
            colors[v + 1] = new Color(1f, 1f, 1f, 0.16f);   // 바깥 위
            colors[v + 2] = new Color(1f, 1f, 1f, 0.16f);   // 안쪽 위
            colors[v + 3] = new Color(1f, 1f, 1f, 0.42f);   // 안쪽 아래
            colors[v + 4] = new Color(1f, 1f, 1f, 0f);      // 깔린 파동의 끝
        }
        _mesh.colors = colors;
        GetComponent<MeshFilter>().sharedMesh = _mesh;
        Refill();
    }

    float GroundY(Vector3 at)
    {
        if (Physics.Raycast(at + Vector3.up * 25f, Vector3.down, out RaycastHit hit, 60f, ~0, QueryTriggerInteraction.Ignore))
            return hit.point.y;
        return _center.y;
    }

    void Refill()
    {
        // 바닥에서 시작해 퍼지면서 벽이 점점 높아짐 (지렁이 몸을 둘러싼 하얀 기둥처럼 보이지 않게)
        float rise = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(StartRadius, StartRadius + RiseDistance, _radius));
        float height = _height * rise;
        float outer = _radius + _width * 0.5f, inner = Mathf.Max(0.05f, _radius - _width * 0.5f);
        for (int i = 0; i <= Segments; i++)
        {
            float angle = i * Mathf.PI * 2f / Segments;
            Vector3 dir = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            float y = GroundY(_center + dir * _radius) - _center.y + 0.05f;
            int v = i * Stride;
            float trail = Mathf.Max(0.05f, inner - TrailLength);
            _vertices[v] = dir * outer + Vector3.up * y;
            _vertices[v + 1] = dir * outer + Vector3.up * (y + height);
            _vertices[v + 2] = dir * inner + Vector3.up * (y + height);
            _vertices[v + 3] = dir * inner + Vector3.up * y;
            _vertices[v + 4] = dir * trail + Vector3.up * y;
        }
        _mesh.vertices = _vertices;
        _mesh.RecalculateBounds();
    }

    void OnDestroy()
    {
        All.Remove(this);
        if (_mesh) Destroy(_mesh);
    }

    void Update()
    {
        float dt = Time.deltaTime * TimeStop.WorldScale;
        if (dt <= 0f) return;
        _previous = _radius;
        _radius += _speed * dt;
        if (_radius > _maxRadius) { Destroy(gameObject); return; }
        Refill();
        // 지렁이 몸 근처에서는 보이지 않다가 퍼지면서 서서히 나타남 (몸에 하얀 통이 서 있는 것처럼 보이지 않게)
        float fade = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(StartRadius, StartRadius + 12f, _radius));
        _renderer.GetPropertyBlock(_block);
        _block.SetColor("_Color", new Color(1f, 1f, 1f, fade));
        _renderer.SetPropertyBlock(_block);
        CheckPlayer();
    }

    void CheckPlayer()
    {
        if (_hitDone || !_player || !_vitals || _vitals.IsDead) return;
        Vector3 d = _player.position - _center;
        d.y = 0f;
        float distance = d.magnitude;
        // 이번 프레임에 벽이 훑고 지나간 띠 안에 있으면
        if (distance > _radius + _width * 0.5f || distance < _previous - _width * 0.5f) return;
        _hitDone = true;
        // 땅에 있으면(서 있거나 슬라이딩 · 달리기) 무조건 맞고, 점프로 벽 높이보다 높이 떠 있어야 피함
        // 플레이어 위치는 발이 아니라 몸 한가운데라, 발 높이는 충돌체 바닥에서 잼
        float feet = 0f, sole = _player.position.y;
        if (_player.TryGetComponent(out CharacterController body)) sole += body.center.y - body.height * 0.5f;
        if (Physics.Raycast(_player.position + Vector3.up * 0.5f, Vector3.down, out RaycastHit hit, 8f, ~0, QueryTriggerInteraction.Ignore))
            feet = Mathf.Max(0f, sole - hit.point.y);
        bool jumped = _mover && _mover.Airborne && feet > _height * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(StartRadius, StartRadius + RiseDistance, _radius)) * 0.75f;
        if (jumped) return;
        Vector3 away = d.sqrMagnitude > 0.01f ? d.normalized : Vector3.forward;
        if (_vitals.TakeHit(_damage, away, false, true))
            Debug.Log($"[보스 피해] 충격파에 맞음 (점프로만 피할 수 있음) / 피해 {_damage}");
        else
            Debug.Log("[충격파] 닿았지만 피해 없음 (맞은 직후 무적이거나 쓰러진 상태)");
    }
}
