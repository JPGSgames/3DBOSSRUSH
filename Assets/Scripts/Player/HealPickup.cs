using UnityEngine;

/// <summary>
/// 회복 아이템: 보스 체력이 한 칸 깎일 때마다 플레이어 가까운 땅 위로 떨어집니다(BossTarget).
/// 플레이어가 가까이 가면 최대 체력의 일정 비율(난이도: 쉬움 25% · 보통 25% · 어려움 15%)을 되찾습니다.
/// 체력이 가득 차 있으면 먹지 않고 그대로 두어, 다친 뒤에 먹을 수 있습니다. 모양과 수치는 모두 임시입니다.
/// </summary>
public class HealPickup : MonoBehaviour
{
    const float FallHeight = 12f;
    const float Gravity = 28f;
    const float PickRadius = 1.7f;

    static readonly System.Collections.Generic.List<HealPickup> All = new System.Collections.Generic.List<HealPickup>();

    /// <summary>맵에 남은 회복 아이템을 모두 지움 (새 게임 · 불러오기 · 난이도를 바꿔 다시 시작할 때)</summary>
    public static void ClearAll()
    {
        for (int i = All.Count - 1; i >= 0; i--) if (All[i]) Destroy(All[i].gameObject);
        All.Clear();
    }

    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    float _groundY;
    float _fallSpeed;
    bool _landed;
    float _time;
    Transform _visual;
    PlayerVitals _player;
    static Material _material;
    static Texture2D _dot;

    /// <summary>플레이어 둘레 4~7 m 바닥 위에 하나 떨어뜨림</summary>
    public static void DropNear(Transform player)
    {
        if (player == null) return;
        Vector2 ring = Random.insideUnitCircle.normalized * Random.Range(4f, 7f);
        Vector3 at = player.position + new Vector3(ring.x, 0f, ring.y);

        // 바닥 찾기 (보스 · 플레이어 몸은 건너뜀). 못 찾으면 플레이어 발 높이
        float groundY = player.position.y;
        var hits = Physics.RaycastAll(at + Vector3.up * 30f, Vector3.down, 80f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        foreach (var hit in hits)
        {
            if (hit.transform.IsChildOf(player) || hit.collider.GetComponentInParent<BossTarget>() != null) continue;
            if (hit.distance < best) { best = hit.distance; groundY = hit.point.y; }
        }

        var go = new GameObject("HealPickup");
        go.transform.position = new Vector3(at.x, groundY + FallHeight, at.z);
        var pickup = go.AddComponent<HealPickup>();
        pickup._groundY = groundY + 0.8f;
        pickup.Build();
    }

    void Build()
    {
        if (_material == null)
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            _material = new Material(shader) { color = new Color(0.35f, 1f, 0.5f) };
        }
        _visual = new GameObject("Visual").transform;
        _visual.SetParent(transform, false);

        // 초록 구슬 + 하얀 십자
        var orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        orb.transform.SetParent(_visual, false);
        orb.transform.localScale = Vector3.one * 0.55f;
        Strip(orb, _material);
        var white = new Material(_material) { color = Color.white };
        foreach (var size in new[] { new Vector3(0.62f, 0.16f, 0.16f), new Vector3(0.16f, 0.62f, 0.16f) })
        {
            var bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bar.transform.SetParent(_visual, false);
            bar.transform.localScale = size;
            bar.transform.localPosition = Vector3.back * 0.3f;
            Strip(bar, white);
        }

        var light = new GameObject("Light").AddComponent<Light>();
        light.transform.SetParent(transform, false);
        light.type = LightType.Point;
        light.color = new Color(0.4f, 1f, 0.55f);
        light.range = 6f;
        light.intensity = 2.5f;
        light.shadows = LightShadows.None;
    }

    static void Strip(GameObject go, Material material)
    {
        Destroy(go.GetComponent<Collider>());
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
    }

    void Update()
    {
        if (GameMenu.IsOpen || Time.deltaTime <= 0f) return;
        float dt = Time.deltaTime;
        _time += dt;

        if (!_landed)
        {
            _fallSpeed += Gravity * dt;
            var p = transform.position;
            p.y = Mathf.Max(_groundY, p.y - _fallSpeed * dt);
            transform.position = p;
            if (p.y <= _groundY) { _landed = true; Burst(0.6f, 14); }
        }
        else
        {
            // 땅 위에서 둥실 떠 돎
            var p = transform.position;
            p.y = _groundY + Mathf.Sin(_time * 3f) * 0.12f;
            transform.position = p;
        }
        _visual.Rotate(0f, 120f * dt, 0f, Space.World);

        if (!_landed) return;
        if (_player == null) _player = FindFirstObjectByType<PlayerVitals>();
        if (_player == null || _player.IsDead || _player.Health >= _player.maxHealth) return;
        Vector3 d = _player.transform.position + Vector3.up - transform.position;
        d.y *= 0.5f;
        if (d.magnitude > PickRadius) return;

        _player.Heal(Mathf.Max(1, Mathf.RoundToInt(_player.maxHealth * Difficulty.PickupHeal)));
        Burst(1.2f, 30);
        Sfx.Play("Pickup_Heal");
        Destroy(gameObject);
    }

    /// <summary>초록 빛 입자가 퍼졌다 사라짐 (게임 오브젝트가 사라져도 남도록 따로 만듦)</summary>
    void Burst(float speed, int count)
    {
        if (_dot == null) _dot = MakeDot();
        var go = new GameObject("HealPickupFx");
        go.transform.position = transform.position;
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.duration = 0.2f;
        main.loop = false;
        main.playOnAwake = false;
        main.stopAction = ParticleSystemStopAction.Destroy;
        main.startLifetime = 0.8f;
        main.startSpeed = new ParticleSystem.MinMaxCurve(speed, speed * 2.5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.1f, 0.25f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.3f, 1f, 0.5f), new Color(0.85f, 1f, 0.9f));
        main.gravityModifier = -0.15f;
        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.2f;
        var fade = ps.colorOverLifetime;
        fade.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        fade.color = gradient;
        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = new Material(Shader.Find("Sprites/Default")) { mainTexture = _dot };
        ps.Play();
    }

    static Texture2D MakeDot()
    {
        const int Size = 32;
        var t = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float dx = (x + 0.5f) / Size * 2f - 1f, dy = (y + 0.5f) / Size * 2f - 1f;
                t.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01((1f - Mathf.Sqrt(dx * dx + dy * dy)) * 2f)));
            }
        t.Apply();
        return t;
    }
}
