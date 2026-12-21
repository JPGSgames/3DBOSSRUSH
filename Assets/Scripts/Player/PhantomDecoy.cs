using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 환영 분신: 플레이어와 똑같이 생긴 반투명 분신이 제자리에 가만히 서 있습니다.
/// 있는 동안 보스는 플레이어 대신 분신을 노립니다(WormBoss · WormChase가 PhantomDecoy.Current를 따라감).
/// 보스의 몸이 분신에 닿으면 분신이 터져서 보스에게 폭발 피해를 줍니다.
/// 아무도 건드리지 않으면 수명이 다해 폭발 없이 사라집니다. 수치는 모두 임시 값입니다.
/// </summary>
public class PhantomDecoy : MonoBehaviour
{
    /// <summary>지금 서 있는 분신 (없으면 null). 한 번에 하나만 둠</summary>
    public static PhantomDecoy Current { get; private set; }

    /// <summary>보스가 노릴 자리: 분신이 있으면 분신, 없으면 fallback(플레이어)</summary>
    public static Vector3 FocusOr(Vector3 fallback) => Current != null ? Current.transform.position : fallback;

    float _blastRadius, _damage, _touchRadius, _life;
    float _age;
    bool _done;
    readonly List<Material> _materials = new List<Material>();
    static Material _fxMaterial;
    static Texture2D _dot;

    /// <summary>플레이어 자리에 같은 모습의 분신을 세움. 이미 있던 분신은 터뜨리지 않고 지움</summary>
    public static PhantomDecoy Spawn(SimplePlayerMover player, float lifetime, float blastRadius, int damage, float touchRadius)
    {
        if (Current != null) Destroy(Current.gameObject);

        var root = new GameObject("PhantomDecoy");
        root.transform.SetPositionAndRotation(player.transform.position, player.transform.rotation);
        var decoy = root.AddComponent<PhantomDecoy>();
        decoy._life = lifetime;
        decoy._blastRadius = blastRadius;
        decoy._damage = damage;
        decoy._touchRadius = touchRadius;
        decoy.CloneLook(player);
        Current = decoy;
        PuffAt(root.transform.position + Vector3.up * 0.9f, 0.55f);
        Sfx.Play("Decoy_Appear");
        return decoy;
    }

    // ───────────────────────── 모습 ─────────────────────────

    /// <summary>플레이어의 모델을 복사해 스크립트를 떼고 반투명으로 만듦 (복사하는 순간 스크립트가 돌지 않게 꺼 둔 채로 복사)</summary>
    void CloneLook(SimplePlayerMover player)
    {
        var animator = player.GetComponentInChildren<Animator>();
        if (animator == null) return;
        // 모델을 감싼 부모(C_Visual)가 크기와 높이를 정하므로 그 부모째 복사
        Transform source = animator.transform.parent != null && animator.transform.parent != player.transform
            ? animator.transform.parent : animator.transform;

        var holder = new GameObject("DecoyHolder");
        holder.SetActive(false);
        var copy = Instantiate(source.gameObject, holder.transform);

        foreach (var behaviour in copy.GetComponentsInChildren<MonoBehaviour>(true))
            DestroyImmediate(behaviour);
        foreach (var light in copy.GetComponentsInChildren<Light>(true)) DestroyImmediate(light);
        foreach (var particles in copy.GetComponentsInChildren<ParticleSystem>(true)) DestroyImmediate(particles);
        foreach (var audio in copy.GetComponentsInChildren<AudioSource>(true)) DestroyImmediate(audio);
        foreach (var collider in copy.GetComponentsInChildren<Collider>(true)) DestroyImmediate(collider);

        copy.transform.SetParent(transform, false);
        copy.transform.localPosition = source.localPosition;
        copy.transform.localRotation = Quaternion.identity;   // 달리며 기운 자세는 따라 하지 않음
        copy.transform.localScale = source.localScale;
        Destroy(holder);

        if (_dot == null) _dot = MakeDot();
        foreach (var renderer in copy.GetComponentsInChildren<Renderer>(true))
        {
            if (renderer is ParticleSystemRenderer || renderer is TrailRenderer || renderer is LineRenderer)
            {
                renderer.enabled = false;
                continue;
            }
            var originals = renderer.sharedMaterials;
            var ghosts = new Material[originals.Length];
            for (int i = 0; i < ghosts.Length; i++)
            {
                // 파란 홀로그램 셰이더. 없으면 단순한 반투명 파랑
                var hologram = Shader.Find("Test/HologramDecoy");
                var ghost = hologram != null
                    ? new Material(hologram)
                    : new Material(Shader.Find("Sprites/Default")) { color = new Color(0.45f, 0.85f, 1f, 0.55f) };
                Texture texture = null;
                if (originals[i] != null)
                {
                    if (originals[i].HasProperty("_BaseMap")) texture = originals[i].GetTexture("_BaseMap");
                    if (texture == null && originals[i].HasProperty("_MainTex")) texture = originals[i].GetTexture("_MainTex");
                }
                if (texture != null) ghost.mainTexture = texture;
                ghosts[i] = ghost;
                _materials.Add(ghost);
            }
            renderer.sharedMaterials = ghosts;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }
        copy.SetActive(true);
    }

    void Update()
    {
        if (_done || GameMenu.IsOpen) return;
        _age += Time.deltaTime;
        // 숨 쉬듯 살짝 일렁이다가 수명이 끝나갈 때 깜빡이며 사라짐
        float left = _life - _age;
        float alpha = 0.7f + 0.08f * Mathf.Sin(_age * 4f);
        if (left < 2f) alpha *= Mathf.Clamp01(left / 2f) * (0.6f + 0.4f * Mathf.Sin(_age * 25f));
        foreach (var m in _materials)
        {
            if (!m) continue;
            if (m.HasProperty("_Alpha")) m.SetFloat("_Alpha", alpha);
            else { var c = m.color; c.a = alpha * 0.8f; m.color = c; }
        }
        if (left <= 0f)
        {
            _done = true;
            PuffAt(transform.position + Vector3.up * 0.9f, 0.4f);
            Sfx.At("Decoy_Fade", transform.position);
            Destroy(gameObject);
        }
    }

    void OnDestroy()
    {
        if (Current == this) Current = null;
        foreach (var m in _materials) if (m) Destroy(m);
    }

    // ───────────────────────── 닿음 · 폭발 ─────────────────────────

    /// <summary>보스 몸의 마디(a–b, 반지름 radius)가 분신에 닿았는지 보고 닿았으면 터뜨림</summary>
    public bool TouchedBy(Vector3 a, Vector3 b, float radius, BossTarget boss)
    {
        if (_done) return false;
        Vector3 center = transform.position + Vector3.up * 0.9f;
        Vector3 ab = b - a;
        float k = Mathf.Clamp01(Vector3.Dot(center - a, ab) / Mathf.Max(1e-4f, ab.sqrMagnitude));
        if ((center - (a + ab * k)).magnitude > radius + _touchRadius) return false;
        Explode(boss);
        return true;
    }

    void Explode(BossTarget touched)
    {
        if (_done) return;
        _done = true;
        Vector3 center = transform.position + Vector3.up * 0.9f;

        // 닿은 보스와 폭발 범위 안의 보스에게 피해
        foreach (var boss in new List<BossTarget>(BossTarget.All))
        {
            if (boss == null || !boss.isActiveAndEnabled || boss.IsDead) continue;
            bool near = boss == touched || Vector3.Distance(center, boss.LockPoint) <= _blastRadius + boss.Radius;
            if (!near) continue;
            Vector3 away = boss.LockPoint - center;
            away.y = 0f;
            boss.TakeHit(Mathf.RoundToInt(_damage), away.sqrMagnitude > 0.01f ? away.normalized : Vector3.forward, null, false, Difficulty.DecoyStunShare);
        }

        BlastFx(center, _blastRadius);
        Sfx.At("Decoy_Blast", center);
        CameraEffects.Current?.Slam(0.8f);
        Destroy(gameObject);
    }

    // ───────────────────────── 이펙트 (모두 임시) ─────────────────────────

    static Material FxMaterial()
    {
        if (_dot == null) _dot = MakeDot();
        if (_fxMaterial == null) _fxMaterial = new Material(Shader.Find("Sprites/Default")) { mainTexture = _dot };
        return _fxMaterial;
    }

    static ParticleSystem NewBurst(string name, Vector3 at, int count, float lifetime, Vector2 speed, Vector2 size, Color a, Color b, float gravity)
    {
        var go = new GameObject(name);
        go.transform.position = at;
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.duration = lifetime;
        main.loop = false;
        main.playOnAwake = false;
        main.stopAction = ParticleSystemStopAction.Destroy;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime * 0.6f, lifetime);
        main.startSpeed = new ParticleSystem.MinMaxCurve(speed.x, speed.y);
        main.startSize = new ParticleSystem.MinMaxCurve(size.x, size.y);
        main.startColor = new ParticleSystem.MinMaxGradient(a, b);
        main.gravityModifier = gravity;
        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.15f;
        var fade = ps.colorOverLifetime;
        fade.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        fade.color = gradient;
        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = FxMaterial();
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        ps.Play();
        return ps;
    }

    /// <summary>분신이 나타나거나 사라질 때의 푸른 연기 한 번</summary>
    static void PuffAt(Vector3 at, float strength)
    {
        NewBurst("DecoyPuff", at, 28, 0.6f, new Vector2(0.6f, 2.2f) * strength * 2f, new Vector2(0.2f, 0.6f),
            new Color(0.45f, 0.85f, 1f), new Color(0.85f, 0.95f, 1f), -0.1f);
    }

    /// <summary>폭발: 크게 번쩍임 + 사방으로 튀는 불꽃과 푸른 파편 + 짧은 빛</summary>
    static void BlastFx(Vector3 at, float radius)
    {
        NewBurst("DecoyFlash", at, 1, 0.3f, new Vector2(0f, 0f), new Vector2(radius * 0.9f, radius * 0.9f),
            new Color(1f, 0.95f, 0.8f, 0.9f), new Color(1f, 0.8f, 0.5f, 0.9f), 0f);
        NewBurst("DecoyFire", at, 70, 0.8f, new Vector2(radius * 0.5f, radius * 1.4f), new Vector2(0.3f, 0.8f),
            new Color(1f, 0.55f, 0.15f), new Color(1f, 0.9f, 0.4f), 0.3f);
        NewBurst("DecoyShards", at, 45, 1.0f, new Vector2(radius * 0.4f, radius * 1.1f), new Vector2(0.1f, 0.3f),
            new Color(0.45f, 0.85f, 1f), new Color(0.85f, 0.95f, 1f), 0.8f);

        var lightObject = new GameObject("DecoyBlastLight");
        lightObject.transform.position = at;
        var light = lightObject.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = new Color(1f, 0.75f, 0.45f);
        light.range = radius * 2f;
        light.intensity = 10f;
        light.shadows = LightShadows.None;
        Destroy(lightObject, 0.25f);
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
