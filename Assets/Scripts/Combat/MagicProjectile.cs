using UnityEngine;

/// <summary>직선으로 날아가는 마법탄 (유도 없음). 빠른 속도에도 뚫고 지나가지 않게 SphereCast 사용.</summary>
public class MagicProjectile : MonoBehaviour
{
    const float Radius = 0.2f;

    Transform _owner, _halo;
    Vector3 _direction;
    float _speed, _remaining;
    int _damage;

    public static void Spawn(Transform owner, Vector3 origin, Vector3 direction, float speed, float range, int damage)
    {
        // 밝은 중심 + 반투명 후광 + 꼬리
        var go = MagicEffects.Orb("MagicProjectile", origin, Radius * 1.4f, MagicEffects.Core);
        MagicEffects.AddTrail(go, Radius * 1.8f, 0.18f);

        var halo = MagicEffects.Orb("Halo", origin, 1f,
            new Color(MagicEffects.Magic.r, MagicEffects.Magic.g, MagicEffects.Magic.b, 0.45f));
        halo.transform.SetParent(go.transform, true);
        halo.transform.localPosition = Vector3.zero;
        halo.transform.localScale = Vector3.one * 1.9f;

        var p = go.AddComponent<MagicProjectile>();
        p._owner = owner;
        p._halo = halo.transform;
        p._direction = direction;
        p._speed = speed;
        p._remaining = range;
        p._damage = damage;
    }

    void Update()
    {
        float step = Mathf.Min(_speed * Time.deltaTime, _remaining);

        RaycastHit best = default;
        float nearest = float.MaxValue;
        foreach (var hit in Physics.SphereCastAll(transform.position, Radius, _direction, step,
                     ~0, QueryTriggerInteraction.Ignore))
        {
            if (_owner && hit.transform.IsChildOf(_owner)) continue;
            if (hit.distance < nearest) { nearest = hit.distance; best = hit; }
        }

        if (best.collider != null)
        {
            // 처음부터 겹쳐 있던 경우에는 hit.point가 비어 있으므로 현재 위치를 사용
            Impact(best.collider, best.distance > 0f ? best.point : transform.position,
                best.distance > 0f ? best.normal : -_direction);
            return;
        }

        transform.position += _direction * step;
        _halo.localScale = Vector3.one * (1.9f + Mathf.Sin(Time.time * 40f) * 0.25f);
        _remaining -= step;
        if (_remaining <= 0f)
        {
            MagicEffects.Burst(transform.position, 5, 2f, 0.12f, 0.25f);
            Destroy(gameObject);
        }
    }

    void Impact(Collider target, Vector3 point, Vector3 normal)
    {
        var boss = target.GetComponentInParent<BossTarget>();
        if (boss)
        {
            HitEffect.Spawn(point, normal - _direction * 0.5f);
            boss.TakeHit(_damage, _direction);
            var cam = Camera.main;
            if (cam && cam.TryGetComponent(out PlayerOrbitCamera orbit)) orbit.HitImpact();
        }
        else
        {
            // 벽이나 바닥에 맞으면 작게 터짐
            MagicEffects.Flash(point, 1f, 0.15f);
            MagicEffects.Burst(point, 8, 6f, 0.15f, 0.3f);
        }
        Destroy(gameObject);
    }
}
