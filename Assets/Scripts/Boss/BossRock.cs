using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 지렁이가 땅에서 솟아오를 때 사방으로 튀어 올랐다가 떨어지는 큼지막한 돌덩이. 누구를 겨냥하지 않고 피해도 없음.
/// 총으로 맞히면 부서지고, 바닥에 떨어져 두어 번 튕긴 뒤 3초가 지나면 가라앉음. 모양과 먼지는 EruptionFx. 수치는 모두 임시 값입니다.
/// </summary>
public class BossRock : MonoBehaviour
{
    const float Gravity = 20f;
    const float Rest = 3f;       // 바닥에 닿은 뒤 남아 있는 시간 (초)
    const float SinkTime = 0.9f; // 사라지기 전에 바닥으로 가라앉는 시간
    const float Beside = 3.2f;   // 플레이어 쪽으로 가는 돌이 비켜 떨어지는 거리 (바로 위에 떨어지면 플레이어를 가림)
    static readonly List<BossRock> All = new List<BossRock>();
    static readonly RaycastHit[] Hits = new RaycastHit[8];

    Vector3 _velocity, _spin;
    float _landedFor, _size;
    bool _landed;
    int _hits;
    WormHole _hole;
    Vector3 _restAt;
    float _pit = -1000f; // 빠진 구멍의 바닥 높이 (빠지지 않았으면 아주 낮음)

    /// <summary>center(솟아오르는 구멍)에서 count개를 사방으로 쏘아 올림. scale = 지렁이 몸 크기 배율</summary>
    public static void Burst(Vector3 center, int count, float scale, WormHole hole)
    {
        if (!hole) return;
        CharacterController player = null;
        var mover = Object.FindFirstObjectByType<SimplePlayerMover>();
        if (mover) player = mover.GetComponent<CharacterController>();
        EruptionFx.Erupt(center, scale, mover ? mover.transform : null, true);
        // 플레이어 방향과 가장 가까운 각도로 나가는 돌덩이 하나는 플레이어 바로 옆으로 날아감
        float toPlayer = 0f;
        int aimed = -1;
        if (mover)
        {
            Vector3 d = mover.transform.position - center;
            toPlayer = Mathf.Atan2(d.z, d.x);
            if (toPlayer < 0f) toPlayer += Mathf.PI * 2f;
            aimed = Mathf.Clamp(Mathf.RoundToInt(toPlayer / (Mathf.PI * 2f) * count), 0, count - 1);
        }
        for (int i = 0; i < count; i++)
        {
            var go = new GameObject("BossRock", typeof(MeshFilter), typeof(MeshRenderer));
            EruptionFx.Dress(go.GetComponent<MeshFilter>(), go.GetComponent<MeshRenderer>(), i);
            var rock = go.AddComponent<BossRock>();
            rock._hole = hole;
            rock._size = Random.Range(0.5f, 0.85f) * scale;
            go.transform.localScale = Vector3.one * rock._size;
            go.transform.rotation = Random.rotation;
            // 사방으로 (360도 고르게) 솟았다가 떨어짐
            float angle = (i + Random.value * 0.8f) / count * Mathf.PI * 2f;
            float horizontal = Random.Range(5f, 12f);
            float up = Random.Range(20f, 27f);   // 높이 솟았다가 떨어짐
            Vector3 start = center + Vector3.up * (0.6f * scale) + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * (0.5f * scale);
            rock._velocity = new Vector3(Mathf.Cos(angle) * horizontal, up, Mathf.Sin(angle) * horizontal);
            if (i == aimed)
            {
                // 플레이어가 서 있는 자리의 옆에 떨어지도록 속도를 맞춤
                Vector3 target = mover.transform.position, side = Vector3.Cross(Vector3.up, target - center).normalized;
                target += side * (Random.value < 0.5f ? -Beside : Beside);
                float t = (up + Mathf.Sqrt(up * up + 2f * Gravity * Mathf.Max(0f, start.y - target.y))) / Gravity;
                Vector3 flat = new Vector3(target.x - start.x, 0f, target.z - start.z) / Mathf.Max(0.1f, t);
                rock._velocity = new Vector3(flat.x, up, flat.z);
            }
            rock._spin = Random.insideUnitSphere * 280f;
            go.transform.position = start;
            // 총알이 맞게 충돌체는 두되 플레이어는 막지 않음
            var col = go.AddComponent<SphereCollider>();
            col.radius = 0.5f;
            if (player) Physics.IgnoreCollision(col, player, true);
            All.Add(rock);
        }
    }

    public static void ClearAll()
    {
        for (int i = All.Count - 1; i >= 0; i--) if (All[i]) Destroy(All[i].gameObject);
        All.Clear();
        EruptionFx.Clear();
    }

    /// <summary>총에 맞아 부서짐</summary>
    public void Shatter()
    {
        Sfx.At("Hit_Rock", transform.position);
        if (_hole)
        {
            _hole.Pebbles(10, transform.position);
            _hole.Dust(4, 4f, 0.8f, 1.8f, transform.position);
        }
        Destroy(gameObject);
    }

    void OnDestroy() => All.Remove(this);

    void Update()
    {
        float dt = Time.deltaTime * TimeStop.WorldScale;
        if (dt <= 0f) return;

        if (_landed && WormHole.Over(_restAt)) { _landed = false; _velocity = Vector3.zero; } // 놓인 자리가 새로 뚫리면 떨어짐
        if (_landed)
        {
            _landedFor += dt;
            float left = Rest - _landedFor;
            if (left <= 0f) { Destroy(gameObject); return; }
            transform.position = _restAt + Vector3.down * (_size * Mathf.SmoothStep(1f, 0f, left / SinkTime));
            return;
        }

        Vector3 from = transform.position;
        _velocity += Vector3.down * (Gravity * dt);
        Vector3 to = from + _velocity * dt;
        EruptionFx.Trail(from, _velocity, _size, _hits > 0 ? dt * 0.3f : dt);
        transform.rotation = Quaternion.Euler(_spin * dt) * transform.rotation;

        // 떨어지는 중에만 바닥을 찾음 (올라가는 동안은 통과)
        if (_velocity.y < 0f)
        {
            Vector3 step = to - from;
            float distance = step.magnitude;
            int count = Physics.RaycastNonAlloc(from, step / Mathf.Max(1e-4f, distance), Hits, distance + _size * 0.3f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            RaycastHit ground = default;
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                var c = Hits[i].collider;
                if (c.transform.IsChildOf(transform) || c.GetComponentInParent<BossRock>() || c.GetComponentInParent<BossTarget>()) continue;
                if (c.GetComponentInParent<SimplePlayerMover>()) continue;
                if (Hits[i].distance < best) { best = Hits[i].distance; ground = Hits[i]; found = true; }
            }
            if (found && WormHole.Over(ground.point)) { _pit = ground.point.y; found = false; } // 뚫린 구멍 위로 떨어지면 그대로 빠짐
            if (found && to.y > _pit - 0.5f)
            {
                transform.position = _restAt = ground.point + Vector3.up * (_size * 0.3f);
                if (_hits == 0) Sfx.At("Boss_RockLand", ground.point);
                EruptionFx.Land(ground.point, _size, _hits == 0);
                _landed = _velocity.y > -4f || ++_hits > 3;
                // 튕김
                _velocity = new Vector3(_velocity.x * 0.5f, _velocity.y * -0.24f, _velocity.z * 0.5f);
                _spin *= 0.4f;
                return;
            }
        }
        transform.position = to;
        if (to.y < _pit - 12f || to.y < from.y - 200f) Destroy(gameObject);
    }
}
