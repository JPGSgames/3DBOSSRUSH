using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 지진 충격파: 중심에서 원으로 퍼져 나가는 다리 높이의 흙먼지 벽. 겉모습은 ShockwaveFx가 그립니다. 점프로 넘어야만 피함
/// (서 있거나 슬라이딩 중이면 맞고, 슬라이딩 시작 무적도 통하지 않음). 수치는 모두 임시 값입니다.
/// </summary>
public class Shockwave : MonoBehaviour
{
    const float RiseDistance = 14f;   // 이만큼 퍼지는 동안 벽이 바닥에서 서서히 솟아오름 (몸 가까이에서는 거의 평평)
    const float StartRadius = 2f;   // 지렁이 몸 바깥에서 시작
    internal static readonly List<Shockwave> All = new List<Shockwave>();

    // ShockwaveFx가 그릴 때 읽는 값
    public Vector3 Center => _center;
    public float Radius => _radius;
    public float MaxRadius => _maxRadius;
    public float Width => _width;
    public float Height => _height;
    public int Seed { get; private set; }
    internal float dusted = StartRadius;   // 먼지를 일으킨 데까지의 반지름
    static int _count;

    Vector3 _center;
    float _speed, _maxRadius, _width, _height, _radius, _previous;
    int _damage;
    Transform _player;
    PlayerVitals _vitals;
    SimplePlayerMover _mover;
    bool _hitDone;

    /// <param name="width">벽 두께 (m)</param>
    /// <param name="height">벽 높이 (m). 이보다 발이 높이 떠 있어야 피함</param>
    public static void Spawn(Vector3 center, float speed, float maxRadius, float width, float height, int damage, Transform player)
    {
        var go = new GameObject("Shockwave");
        go.transform.position = center;
        var wave = go.AddComponent<Shockwave>();
        wave._center = center;
        wave._speed = speed;
        wave._maxRadius = maxRadius;
        wave._width = width;
        wave._height = height;
        wave._damage = damage;
        wave._player = player;
        if (player && player.TryGetComponent(out SimplePlayerMover mover)) wave._vitals = PlayerVitals.Of(mover);
        wave._radius = StartRadius;
        wave._mover = player ? player.GetComponent<SimplePlayerMover>() : null;
        wave._previous = 0f;
        wave.Seed = ++_count % 17;
        ShockwaveFx.Begin(center);
        All.Add(wave);
        Sfx.At("Boss_Shockwave", center);
    }

    public static void ClearAll()
    {
        for (int i = All.Count - 1; i >= 0; i--) if (All[i]) Destroy(All[i].gameObject);
        All.Clear();
        ShockwaveFx.Clear();
        ChargeFx.Clear();
        CrawlFx.Clear();
    }

    /// <summary>반지름 radius에서 벽이 솟은 정도 (0~1). 판정과 그림이 같이 씀</summary>
    public static float Rise(float radius) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(StartRadius, StartRadius + RiseDistance, radius));

    void OnDestroy() => All.Remove(this);

    void Update()
    {
        float dt = Time.deltaTime * TimeStop.WorldScale;
        if (dt <= 0f) return;
        _previous = _radius;
        _radius += _speed * dt;
        if (_radius > _maxRadius) { Destroy(gameObject); return; }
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
        bool jumped = _mover && _mover.Airborne && feet > _height * Rise(_radius) * 0.75f;
        if (jumped) return;
        Vector3 away = d.sqrMagnitude > 0.01f ? d.normalized : Vector3.forward;
        if (_vitals.TakeHit(_damage, away, false, true))
            Debug.Log($"[보스 피해] 충격파에 맞음 (점프로만 피할 수 있음) / 피해 {_damage}");
        else
            Debug.Log("[충격파] 닿았지만 피해 없음 (맞은 직후 무적이거나 쓰러진 상태)");
    }
}
