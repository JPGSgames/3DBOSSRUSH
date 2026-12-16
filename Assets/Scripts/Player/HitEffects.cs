using UnityEngine;

/// <summary>
/// 총알이 맞은 자리의 이펙트 (모두 코드로 만든 임시 이펙트).
/// 보스에 맞으면: 번쩍임 + 퍼지는 충격 고리 + 속성별 파편 (불 · 얼음 · 물 · 바람 · 땅). 일반 탄은 붉은 파편.
/// 바닥에 맞으면: 먼지 고리 + 속성별 효과 (불 · 땅은 흙과 불씨, 얼음은 서리 고리, 물은 물장구, 바람은 휘도는 먼지).
/// 벽에 맞으면 바닥 이펙트를 벽 쪽으로 세운 것과 같음.
/// </summary>
public static class HitEffects
{
    static Material _dotMaterial, _ringMaterial;

    public static void Spawn(Vector3 point, Vector3 normal, bool onBoss, Element? element)
    {
        if (normal.sqrMagnitude < 0.01f) normal = Vector3.up;
        normal.Normalize();
        bool floor = normal.y > 0.7f;
        Vector3 at = point + normal * 0.03f;

        if (onBoss) Boss(at, normal, element);
        else Surface(at, normal, floor, element);
    }

    // ───────────────────────── 보스 ─────────────────────────

    static void Boss(Vector3 at, Vector3 normal, Element? element)
    {
        Color main = element.HasValue ? ElementalAmmo.ColorOf(element.Value) : new Color(1f, 0.2f, 0.12f);
        Color light = Color.Lerp(main, Color.white, 0.65f);

        Flash(at, light, 0.9f);
        Ring(at, normal, main, 1.6f, 0.28f, false);

        switch (element)
        {
            case Element.Fire:
                Burst("FireHit", at, normal, 26, 0.7f, 2f, 6f, 0.18f, 0.45f, new Color(1f, 0.4f, 0.08f), new Color(1f, 0.85f, 0.3f), -0.4f, 50f);
                Burst("Embers", at, normal, 14, 1.0f, 1f, 4f, 0.05f, 0.12f, new Color(1f, 0.7f, 0.2f), new Color(1f, 0.95f, 0.6f), 0.3f, 70f);
                break;
            case Element.Ice:
                Burst("IceShards", at, normal, 24, 0.9f, 3f, 8f, 0.08f, 0.22f, new Color(0.55f, 0.92f, 1f), Color.white, 1.8f, 65f, stretch: true);
                break;
            case Element.Water:
                Burst("WaterSplash", at, normal, 40, 0.8f, 3f, 9f, 0.07f, 0.2f, new Color(0.2f, 0.5f, 1f), new Color(0.7f, 0.9f, 1f), 2.2f, 80f);
                break;
            case Element.Wind:
                // 가로지르는 칼날 자국: 한 방향으로 긴 줄기 두 개
                Burst("WindSlash", at, normal, 18, 0.35f, 12f, 18f, 0.06f, 0.12f, new Color(0.55f, 1f, 0.7f), Color.white, 0f, 85f, stretch: true, length: 7f);
                break;
            case Element.Earth:
                Burst("RockChunks", at, normal, 16, 0.9f, 3f, 7f, 0.12f, 0.3f, new Color(0.55f, 0.4f, 0.22f), new Color(0.8f, 0.62f, 0.38f), 3f, 75f);
                Burst("EarthDust", at, normal, 14, 0.8f, 0.5f, 2f, 0.4f, 0.8f, new Color(0.7f, 0.58f, 0.4f, 0.5f), new Color(0.8f, 0.7f, 0.55f, 0.4f), -0.05f, 90f);
                break;
            default:
                Burst("BossSparks", at, normal, 20, 0.6f, 3f, 8f, 0.06f, 0.16f, new Color(1f, 0.25f, 0.12f), new Color(1f, 0.7f, 0.4f), 1.5f, 60f);
                break;
        }
    }

    // ───────────────────────── 바닥 · 벽 ─────────────────────────

    static void Surface(Vector3 at, Vector3 normal, bool floor, Element? element)
    {
        Color dust = new Color(0.72f, 0.66f, 0.58f, 0.55f);
        switch (element)
        {
            case Element.Fire:
                Ring(at, normal, new Color(1f, 0.5f, 0.1f), 2.2f, 0.4f, floor);
                Burst("GroundEmbers", at, normal, 22, 0.9f, 1.5f, 5f, 0.05f, 0.13f, new Color(1f, 0.6f, 0.15f), new Color(1f, 0.95f, 0.5f), 0.5f, 55f);
                Burst("GroundFlame", at, normal, 0, 1.4f, 0.6f, 1.6f, 0.25f, 0.5f, new Color(1f, 0.4f, 0.08f), new Color(1f, 0.85f, 0.3f), -0.5f, 25f, rate: 24f);   // 잠깐 타오름
                break;
            case Element.Ice:
                Ring(at, normal, new Color(0.6f, 0.95f, 1f), 3.2f, 0.7f, floor);
                Burst("FrostShards", at, normal, 18, 0.8f, 2f, 6f, 0.07f, 0.18f, new Color(0.6f, 0.95f, 1f), Color.white, 1.8f, 60f, stretch: true);
                Burst("FrostMist", at, normal, 12, 1.1f, 0.2f, 1f, 0.35f, 0.7f, new Color(0.75f, 0.95f, 1f, 0.45f), new Color(1f, 1f, 1f, 0.3f), -0.02f, 80f);
                break;
            case Element.Water:
                Ring(at, normal, new Color(0.35f, 0.65f, 1f), 3.6f, 0.65f, floor);   // 물결
                Ring(at, normal, new Color(0.7f, 0.9f, 1f), 2.0f, 0.4f, floor);
                Burst("GroundSplash", at, normal, 40, 0.8f, 3f, 8f, 0.06f, 0.18f, new Color(0.25f, 0.55f, 1f), new Color(0.75f, 0.92f, 1f), 2.4f, 55f);
                break;
            case Element.Wind:
                Ring(at, normal, new Color(0.6f, 1f, 0.75f), 2.6f, 0.5f, floor);
                Burst("DustSwirl", at, normal, 26, 1.0f, 1f, 4f, 0.25f, 0.55f, new Color(0.7f, 0.95f, 0.8f, 0.5f), new Color(0.9f, 1f, 0.95f, 0.35f), -0.03f, 90f, swirl: true);
                break;
            case Element.Earth:
                Ring(at, normal, new Color(0.55f, 0.4f, 0.22f), 2.8f, 0.5f, floor);
                Burst("DirtChunks", at, normal, 18, 0.9f, 2.5f, 7f, 0.1f, 0.28f, new Color(0.45f, 0.32f, 0.18f), new Color(0.75f, 0.6f, 0.4f), 3f, 65f);
                Burst("DirtDust", at, normal, 16, 1.0f, 0.5f, 2.2f, 0.4f, 0.8f, dust, new Color(0.62f, 0.52f, 0.38f, 0.4f), -0.04f, 90f);
                break;
            default:
                Ring(at, normal, new Color(0.85f, 0.8f, 0.7f), 1.5f, 0.3f, floor);
                Burst("GroundDust", at, normal, 12, 0.8f, 0.4f, 2f, 0.3f, 0.6f, dust, new Color(0.8f, 0.75f, 0.68f, 0.35f), -0.03f, 85f);
                break;
        }
    }

    // ───────────────────────── 재료 ─────────────────────────

    /// <summary>한 번 터지고 사라지는 파티클. rate가 0보다 크면 duration 동안 계속 나옴</summary>
    static ParticleSystem Burst(string name, Vector3 at, Vector3 normal, int count, float life, float speedMin, float speedMax,
        float sizeMin, float sizeMax, Color a, Color b, float gravity, float coneAngle,
        bool stretch = false, float length = 4f, bool swirl = false, float rate = 0f)
    {
        var go = new GameObject(name);
        go.transform.SetPositionAndRotation(at, Quaternion.LookRotation(normal));
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.duration = Mathf.Max(0.1f, rate > 0f ? life : 0.1f);
        main.loop = false;
        main.playOnAwake = false;
        main.stopAction = ParticleSystemStopAction.Destroy;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.6f, life);
        main.startSpeed = new ParticleSystem.MinMaxCurve(speedMin, speedMax);
        main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
        main.startColor = new ParticleSystem.MinMaxGradient(a, b);
        main.gravityModifier = gravity;

        var emission = ps.emission;
        emission.rateOverTime = rate;
        if (count > 0) emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = coneAngle;
        shape.radius = 0.04f;

        var fade = ps.colorOverLifetime;
        fade.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        fade.color = gradient;

        var shrink = ps.sizeOverLifetime;
        shrink.enabled = true;
        shrink.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, stretch ? 0.4f : 0.2f));

        if (swirl)
        {
            var velocity = ps.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.orbitalY = new ParticleSystem.MinMaxCurve(4f);
            velocity.x = new ParticleSystem.MinMaxCurve(0f);
            velocity.y = new ParticleSystem.MinMaxCurve(0f);
            velocity.z = new ParticleSystem.MinMaxCurve(0f);
        }

        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = Dot();
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        if (stretch)
        {
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.lengthScale = length;
        }
        ps.Play();
        return ps;
    }

    /// <summary>맞은 순간 한 번 번쩍이는 둥근 빛</summary>
    static void Flash(Vector3 at, Color color, float size)
    {
        var ps = Burst("HitFlash", at, Vector3.up, 1, 0.12f, 0f, 0f, size, size, color, color, 0f, 0f);
        var grow = ps.sizeOverLifetime;
        grow.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.4f, 1f, 1f));
    }

    /// <summary>맞은 면에 퍼져 나가는 얇은 고리. 바닥이면 바닥에 눕고, 아니면 보는 쪽을 향함</summary>
    static void Ring(Vector3 at, Vector3 normal, Color color, float radius, float time, bool floor)
    {
        var go = new GameObject("HitRing");
        go.transform.position = at;
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.duration = time;
        main.loop = false;
        main.playOnAwake = false;
        main.stopAction = ParticleSystemStopAction.Destroy;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = time;
        main.startSpeed = 0f;
        main.startSize = radius * 2f;
        main.startColor = color;

        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });

        var shape = ps.shape;
        shape.enabled = false;

        var grow = ps.sizeOverLifetime;
        grow.enabled = true;
        grow.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.15f, 1f, 1f));

        var fade = ps.colorOverLifetime;
        fade.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0f, 1f) });
        fade.color = gradient;

        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = RingMaterial();
        renderer.renderMode = floor ? ParticleSystemRenderMode.HorizontalBillboard : ParticleSystemRenderMode.Billboard;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        ps.Play();
    }

    static Material Dot()
    {
        if (_dotMaterial == null)
            _dotMaterial = new Material(Shader.Find("Sprites/Default")) { mainTexture = MakeTexture(false) };
        return _dotMaterial;
    }

    static Material RingMaterial()
    {
        if (_ringMaterial == null)
            _ringMaterial = new Material(Shader.Find("Sprites/Default")) { mainTexture = MakeTexture(true) };
        return _ringMaterial;
    }

    static Texture2D MakeTexture(bool ring)
    {
        const int Size = 128;
        var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float dx = (x + 0.5f) / Size * 2f - 1f, dy = (y + 0.5f) / Size * 2f - 1f;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float alpha = ring
                    ? Mathf.Clamp01(1f - Mathf.Abs(d - 0.82f) / 0.14f) * Mathf.Clamp01((1f - d) * 12f + 0.6f)   // 얇은 고리
                    : Mathf.Clamp01((1f - d) * 2f);                                                             // 부드러운 점
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        texture.Apply();
        return texture;
    }
}
