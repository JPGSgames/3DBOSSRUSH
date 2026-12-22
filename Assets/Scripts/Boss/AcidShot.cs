using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 지렁이가 뱉는 염산 덩어리. 직선으로 빠르게 날아가 플레이어에 맞으면 피해와 도트(중독)를 주고,
/// 바닥에 맞으면 그 자리에 염산 웅덩이가 남아(AcidPuddle) 밟고 있는 동안 중독됩니다. 겉모습은 AcidFx가 그립니다. 수치는 모두 임시 값입니다.
/// </summary>
public class AcidShot : MonoBehaviour
{
    internal static readonly List<AcidShot> All = new List<AcidShot>();

    // AcidFx가 그릴 때 읽는 값
    public Vector3 Velocity => _velocity;
    public float Age => _age;
    public float Size { get; private set; }
    public int Seed { get; private set; }
    static int _count;

    Vector3 _velocity;
    Transform _player;
    PlayerVitals _vitals;
    int _damage, _poisonDamage;
    float _poisonTime, _age, _hitRadius, _puddleRadius, _puddleTime, _floorY, _shed;

    /// <summary>from에서 target을 향해 직선으로 speed(m/s)로 쏨. size는 지름(m)</summary>
    public static void Fire(Vector3 from, Vector3 target, float speed, Transform player, int damage, int poisonDamage, float poisonTime, float size, float puddleTime)
    {
        var go = new GameObject("AcidShot");
        go.transform.position = from;
        var shot = go.AddComponent<AcidShot>();
        Vector3 aim = target - from;
        shot._velocity = aim.normalized * Mathf.Max(1f, speed);
        shot._player = player;
        if (player && player.TryGetComponent(out SimplePlayerMover mover)) shot._vitals = PlayerVitals.Of(mover);
        shot._damage = damage;
        shot._poisonDamage = poisonDamage;
        shot._poisonTime = poisonTime;
        shot._hitRadius = size * 0.5f + 0.7f;
        shot._puddleRadius = 2.6f * 0.95f;   // 웅덩이는 투사체 크기와 상관없이 그대로 (전에 정한 크기)
        shot._puddleTime = puddleTime;
        shot.Size = size;
        shot.Seed = ++_count % 97;
        shot._floorY = shot.FloorUnder(player ? player.position : from, out Vector3 floor) ? floor.y : from.y - 60f;
        AcidFx.Spit(from, aim.normalized, size, shot._floorY, player, shot._vitals);
        All.Add(shot);
    }

    /// <summary>날아가는 염산과 웅덩이를 모두 지움 (새 게임 · 불러오기)</summary>
    public static void ClearAll()
    {
        for (int i = All.Count - 1; i >= 0; i--) if (All[i]) Destroy(All[i].gameObject);
        All.Clear();
        AcidPuddle.ClearAll();
        AcidFx.Clear();
        Shockwave.ClearAll();
        BossRock.ClearAll();
    }

    void OnDestroy() => All.Remove(this);

    void Update()
    {
        float dt = Time.deltaTime * TimeStop.WorldScale;
        if (dt <= 0f) return;

        _age += dt;
        Vector3 from = transform.position;
        Vector3 to = from + _velocity * dt;

        // 플레이어: 몸 한가운데와의 거리
        if (_player && _vitals)
        {
            Vector3 center = _player.position + Vector3.up * 1f;
            float t = Mathf.Clamp01(Vector3.Dot(center - from, to - from) / Mathf.Max(1e-4f, (to - from).sqrMagnitude));
            if (Vector3.Distance(center, Vector3.Lerp(from, to, t)) < _hitRadius)
            {
                if (_vitals.TakeHit(_damage, flying: _velocity)) Debug.Log($"[보스 피해] 염산에 맞음 / 피해 {_damage} + 중독");
                _vitals.Poison(_poisonTime, _poisonDamage);
                AcidFx.Hit(center, Vector3.up, 0.95f, _floorY);
                // 바닥을 못 찾으면 발 높이
                Vector3 feet = _player.position;
                if (_player.TryGetComponent(out CharacterController body)) feet.y += body.center.y - body.height * 0.5f;
                Puddle(FloorUnder(_player.position, out Vector3 floor) ? floor : feet);
                Destroy(gameObject);
                return;
            }
        }

        // 바닥이면 맞은 자리에, 벽 · 기둥 옆면이나 보스 몸 · 튄 돌이면 그 아래 바닥에 웅덩이 (공중에 뜬 채 남지 않게)
        if (Physics.Linecast(from, to, out RaycastHit hit, ~0, QueryTriggerInteraction.Ignore) && !(_player && hit.collider.transform.IsChildOf(_player)))
        {
            if (hit.normal.y > 0.7f && !Moving(hit.collider)) Puddle(hit.point);
            else
            {
                AcidFx.Hit(hit.point, hit.normal, 2.2f, _floorY);
                if (FloorUnder(hit.point + hit.normal * 0.3f, out Vector3 below)) Puddle(below);
            }
            Destroy(gameObject);
            return;
        }
        AcidFx.Trail(from, to, _velocity, Size, _floorY, dt, ref _shed);
        transform.position = to;
        if (_age > 4f) Destroy(gameObject);
    }

    static readonly RaycastHit[] _floorHits = new RaycastHit[32];

    void Puddle(Vector3 floor) =>
        AcidPuddle.Create(floor + Vector3.up * 0.05f, _puddleRadius, _puddleTime, _player, _vitals, _poisonDamage);

    /// <summary>곧 자리를 떠나는 것: 보스 몸 · 튄 돌</summary>
    static bool Moving(Collider c) => c.GetComponentInParent<BossTarget>() || c.GetComponentInParent<BossRock>();

    /// <summary>from 바로 아래의 바닥 (플레이어 · 보스 몸 · 튄 돌은 건너뜀)</summary>
    bool FloorUnder(Vector3 from, out Vector3 floor)
    {
        floor = from;
        int count = Physics.RaycastNonAlloc(from, Vector3.down, _floorHits, 60f, ~0, QueryTriggerInteraction.Ignore);
        float nearest = float.MaxValue;
        for (int i = 0; i < count; i++)
        {
            var hit = _floorHits[i];
            if (hit.distance >= nearest || (_player && hit.transform.IsChildOf(_player)) || Moving(hit.collider)) continue;
            nearest = hit.distance;
            floor = hit.point;
        }
        return nearest < float.MaxValue;
    }
}

/// <summary>염산이 맞은 자리에 남는 웅덩이. 정해진 시간 동안 남고, 밟고 있는 동안 중독(도트)시킴</summary>
public class AcidPuddle : MonoBehaviour
{
    internal static readonly List<AcidPuddle> All = new List<AcidPuddle>();

    // AcidFx가 그릴 때 읽는 값
    public float Radius { get; private set; }   // 지금 밟히는 반지름 (사라질 때 줄어듦)
    public float Age => _age;
    public float Left => _life - _age;
    public int Seed { get; private set; }
    internal float bubbleIn, hazeIn;            // 다음 거품 · 김까지 남은 시간 (AcidFx가 셈)
    static int _count;

    float _radius, _life, _age;
    Transform _player;
    PlayerVitals _vitals;
    int _poisonDamage;
    bool _wasIn;

    public static void Create(Vector3 at, float radius, float life, Transform player, PlayerVitals vitals, int poisonDamage)
    {
        var go = new GameObject("AcidPuddle");
        go.transform.position = at;
        var puddle = go.AddComponent<AcidPuddle>();
        Sfx.At("Boss_AcidSplash", at);
        puddle._radius = puddle.Radius = radius;
        puddle.Seed = ++_count % 97;
        puddle._life = life;
        puddle._player = player;
        puddle._vitals = vitals;
        puddle._poisonDamage = poisonDamage;
        AcidFx.Splash(at, radius);
        All.Add(puddle);
    }

    public static void ClearAll()
    {
        for (int i = All.Count - 1; i >= 0; i--) if (All[i]) Destroy(All[i].gameObject);
        All.Clear();
    }

    void OnDestroy() => All.Remove(this);

    void Update()
    {
        float dt = Time.deltaTime * TimeStop.WorldScale;
        if (dt <= 0f) return;
        _age += dt;
        if (_age >= _life) { Destroy(gameObject); return; }

        // 사라지기 직전 1.5초는 쪼그라듦 (위험이 끝나 간다는 표시)
        float left = _life - _age;
        float shrink = Mathf.Clamp01(left / 1.5f);
        float radius = _radius * Mathf.Lerp(0.5f, 1f, shrink);
        Radius = radius;

        if (!_player || !_vitals) return;
        Vector3 d = _player.position - transform.position;
        Sfx.Loop("Boss_AcidSizzle", transform.position, shrink * Mathf.InverseLerp(22f, 4f, d.magnitude));   // 작은 소리라 가까이에서만
        float high = d.y;
        d.y = 0f;
        bool inside = d.magnitude < radius && high < 1.2f && high > -1.5f;   // 점프로 넘으면 밟지 않음
        if (inside)
        {
            _vitals.Poison(3f, _poisonDamage);
            if (!_wasIn) Debug.Log("[보스 피해] 염산 웅덩이를 밟음 (중독)");
        }
        _wasIn = inside;
    }
}
