using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 환영 분신: 플레이어와 똑같이 생긴 분신(푸른 마른 붓의 잔상)이 제자리에 가만히 서 있습니다.
/// 있는 동안 보스는 플레이어 대신 분신을 노립니다(WormBoss · WormChase가 PhantomDecoy.Current를 따라감).
/// 보스의 몸이 분신에 닿으면 분신이 터져서 보스에게 폭발 피해를 줍니다.
/// 아무도 건드리지 않으면 수명이 다해 폭발 없이 사라집니다. 이펙트는 SkillPaint가 그립니다. 수치는 모두 임시 값입니다.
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
    Vector3 _foot;   // 발이 닿은 바닥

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
        decoy._foot = SkillPaint.FootOf(root.transform.position);
        decoy.CloneLook(player);
        Current = decoy;
        SkillPaint.DecoyIn(decoy._foot);
        Sfx.Play("Decoy_Appear");
        return decoy;
    }

    // ───────────────────────── 모습 ─────────────────────────

    /// <summary>플레이어의 모델을 복사해 스크립트를 떼고 붓 잔상으로 칠함 (복사하는 순간 스크립트가 돌지 않게 꺼 둔 채로 복사)</summary>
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
                Texture texture = null;
                if (originals[i] != null)
                {
                    if (originals[i].HasProperty("_BaseMap")) texture = originals[i].GetTexture("_BaseMap");
                    if (texture == null && originals[i].HasProperty("_MainTex")) texture = originals[i].GetTexture("_MainTex");
                }
                var ghost = SkillPaint.DecoyMaterial(texture, _foot);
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
        SkillPaint.DecoyIdle(_foot, Time.deltaTime);
        // 발치에서부터 칠해지며 나타나고, 수명이 끝나갈 때 깜빡이며 사라짐
        float left = _life - _age;
        float alpha = 1f, show = Mathf.Lerp(-0.3f, 1.25f, Mathf.Clamp01((_age - 0.08f) / 0.5f));
        if (left < 2f) alpha *= Mathf.Clamp01(left / 2f) * (GameSettings.ReduceFlash ? 1f : 0.6f + 0.4f * Mathf.Sin(_age * 25f));
        foreach (var m in _materials)
        {
            if (!m) continue;
            m.SetFloat(AlphaId, alpha);
            m.SetFloat(AgeId, _age);
            m.SetFloat(ShowId, show);
        }
        if (left <= 0f)
        {
            _done = true;
            SkillPaint.DecoyOut(_foot);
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

        SkillPaint.DecoyBlast(center, _blastRadius);
        BlastLight(center, _blastRadius);
        Sfx.At("Decoy_Blast", center);
        CameraEffects.Current?.Slam(0.8f);
        Destroy(gameObject);
    }

    static readonly int AlphaId = Shader.PropertyToID("_Alpha"), AgeId = Shader.PropertyToID("_Age"), ShowId = Shader.PropertyToID("_Show");

    // 폭발이 둘레를 잠깐 비추는 빛
    static void BlastLight(Vector3 at, float radius)
    {
        var lightObject = new GameObject("DecoyBlastLight");
        lightObject.transform.position = at;
        var light = lightObject.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = new Color(0.62f, 0.70f, 1f);
        light.range = radius * 2f;
        light.intensity = 10f * GameSettings.FlashScale;
        light.shadows = LightShadows.None;
        Destroy(lightObject, 0.25f);
    }
}
