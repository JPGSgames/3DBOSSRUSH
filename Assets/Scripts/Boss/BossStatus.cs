using UnityEngine;

/// <summary>속성 탄환의 속성</summary>
public enum Element { Fire, Ice, Water, Wind, Earth }

/// <summary>
/// 보스에게 걸리는 상태 이상. 속성 탄환(ElementalAmmo)이 맞으면 걸립니다.
///  - 얼음: 둔화 (움직임이 느려짐)
///  - 불: 화상 (화염 도트 피해)
///  - 바람: 절단 (출혈 도트 피해)
///  - 땅: 경직 (맞는 순간 잠깐 굳어 움직이지 못함)
///  - 물: 상태 이상 없음 (대신 관통 · 큰 피해, PlayerGun에서 처리)
/// 같은 상태를 또 맞히면 시간이 새로 시작됩니다(겹쳐 쌓이지 않음). 보스 오브젝트에 자동으로 붙습니다. 수치는 모두 임시 값입니다.
/// </summary>
public class BossStatus : MonoBehaviour
{
    [Header("둔화 (얼음)")]
    [Range(0.1f, 1f)] public float slowScale = 0.5f;
    public float slowTime = 4f;
    [Header("화상 (불)")]
    public int burnDamage = 6;
    public float burnTime = 3f;
    [Header("출혈 (바람)")]
    public int bleedDamage = 3;
    public float bleedTime = 5f;
    [Header("경직 (땅)")]
    public float stunTime = 0.8f;
    [Header("도트 피해 간격")]
    public float tickInterval = 0.5f;

    BossTarget _target;
    float _slowUntil, _burnUntil, _bleedUntil, _stunUntil;
    float _burnTick, _bleedTick;
    ParticleSystem _fire, _ice, _bleed, _stun;
    static Material _fxMaterial;

    public bool Slowed => Time.time < _slowUntil;
    public bool Burning => Time.time < _burnUntil;
    public bool Bleeding => Time.time < _bleedUntil;
    public bool Stunned => Time.time < _stunUntil;

    public static BossStatus Of(BossTarget boss)
    {
        if (boss == null) return null;
        return boss.TryGetComponent(out BossStatus status) ? status : boss.gameObject.AddComponent<BossStatus>();
    }

    void Awake()
    {
        _target = GetComponent<BossTarget>();
        if (_target != null) _target.Restored += Clear;   // 새 게임 · 불러오기
    }

    void OnDestroy()
    {
        if (_target != null) { _target.Restored -= Clear; _target.SpeedScale = 1f; }
    }

    public void Apply(Element element)
    {
        if (_target == null || _target.IsDead) return;
        switch (element)
        {
            case Element.Ice: _slowUntil = Time.time + slowTime; break;
            case Element.Fire:
                if (!Burning) _burnTick = tickInterval;
                _burnUntil = Time.time + burnTime;
                break;
            case Element.Wind:
                if (!Bleeding) _bleedTick = tickInterval;
                _bleedUntil = Time.time + bleedTime;
                break;
            case Element.Earth: _stunUntil = Time.time + stunTime; break;
        }
    }

    /// <summary>seconds 동안 경직 (저격 명중). 이미 더 길게 굳어 있으면 그대로</summary>
    public void Stagger(float seconds)
    {
        if (_target == null || _target.IsDead) return;
        _stunUntil = Mathf.Max(_stunUntil, Time.time + seconds);
    }

    void Clear()
    {
        _slowUntil = _burnUntil = _bleedUntil = _stunUntil = 0f;
        if (_target != null) _target.SpeedScale = 1f;
        Show(_fire, false); Show(_ice, false); Show(_bleed, false); Show(_stun, false);
    }

    void Update()
    {
        if (_target == null) return;
        if (_target.IsDead)
        {
            if (_target.SpeedScale != 1f || Burning || Bleeding || Slowed || Stunned) Clear();
            return;
        }
        if (GameMenu.IsOpen || Time.deltaTime <= 0f) return;

        // 움직임: 경직이면 멈추고, 둔화면 느리게
        _target.SpeedScale = Stunned ? 0f : Slowed ? slowScale : 1f;

        if (Burning) Tick(ref _burnTick, burnDamage);
        if (Bleeding) Tick(ref _bleedTick, bleedDamage);

        UpdateFx();
    }

    void Tick(ref float timer, int damage)
    {
        timer -= Time.deltaTime;
        while (timer <= 0f && !_target.IsDead)
        {
            timer += tickInterval;
            _target.TakeDot(damage);
        }
    }

    // ───────────────────────── 이펙트 (임시) ─────────────────────────

    void UpdateFx()
    {
        Vector3 center = _target.LockPoint;
        float radius = Mathf.Max(0.7f, _target.Radius * 0.9f);

        if (Burning && _fire == null)
            _fire = MakeFx("BurnFx", new Color(1f, 0.45f, 0.1f), new Color(1f, 0.85f, 0.25f), 45f, 0.5f, 3.5f * 0.3f, 0.35f, 0.9f, -0.35f);
        if (Slowed && _ice == null)
            _ice = MakeFx("SlowFx", new Color(0.5f, 0.9f, 1f), new Color(0.9f, 1f, 1f), 22f, 0.2f, 0.4f, 0.2f, 1.2f, 0.05f);
        if (Bleeding && _bleed == null)
            _bleed = MakeFx("BleedFx", new Color(0.85f, 0.05f, 0.08f), new Color(0.55f, 0f, 0.05f), 26f, 0.6f, 0.2f, 0.15f, 1.0f, 1.6f);
        if (Stunned && _stun == null)
            _stun = MakeFx("StunFx", new Color(1f, 0.95f, 0.3f), new Color(1f, 0.8f, 0.2f), 7f, 0f, 0.5f, 0.22f, 0.9f, 0f, stars: true);

        Place(_fire, Burning, center, radius);
        Place(_ice, Slowed, center, radius);
        Place(_bleed, Bleeding, center, radius);
        if (_stun != null)
        {
            // 경직: 머리 위에서 별이 빙글빙글 돎
            Place(_stun, Stunned, center + Vector3.up * (_target.Radius * 1.3f + 0.5f), radius);
            _stun.transform.Rotate(0f, 200f * Time.deltaTime, 0f);
        }
    }

    static void Place(ParticleSystem ps, bool on, Vector3 at, float radius)
    {
        if (ps == null) return;
        ps.transform.position = at;
        var shape = ps.shape;
        shape.radius = radius;
        Show(ps, on);
    }

    static void Show(ParticleSystem ps, bool on)
    {
        if (ps == null) return;
        var emission = ps.emission;
        emission.enabled = on;
    }

    ParticleSystem MakeFx(string name, Color a, Color b, float rate, float speed, float speedRange, float size, float life, float gravity, bool stars = false)
    {
        if (_fxMaterial == null)
            _fxMaterial = new Material(Shader.Find("Sprites/Default")) { mainTexture = MakeDot() };

        var go = new GameObject(name);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.loop = true;
        main.playOnAwake = false;
        main.simulationSpace = stars ? ParticleSystemSimulationSpace.Local : ParticleSystemSimulationSpace.World;
        main.startLifetime = life;
        main.startSpeed = new ParticleSystem.MinMaxCurve(speed, speed + speedRange);
        main.startSize = new ParticleSystem.MinMaxCurve(size, size * 2f);
        main.startColor = new ParticleSystem.MinMaxGradient(a, b);
        main.gravityModifier = gravity;
        main.maxParticles = 300;

        var emission = ps.emission;
        emission.rateOverTime = rate;

        var shape = ps.shape;
        shape.shapeType = stars ? ParticleSystemShapeType.Circle : ParticleSystemShapeType.Sphere;
        shape.radius = 1f;
        if (stars) shape.rotation = new Vector3(90f, 0f, 0f);   // 가로로 누운 고리

        var fade = ps.colorOverLifetime;
        fade.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0f, 1f) });
        fade.color = gradient;

        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = _fxMaterial;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        ps.Play();
        go.transform.SetParent(transform, true);
        return ps;
    }

    static Texture2D MakeDot()
    {
        const int Size = 64;
        var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float dx = (x + 0.5f) / Size * 2f - 1f, dy = (y + 0.5f) / Size * 2f - 1f;
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01((1f - Mathf.Sqrt(dx * dx + dy * dy)) * 2f)));
            }
        texture.Apply();
        return texture;
    }
}
