using UnityEngine;

// 플레이어 둘레의 이펙트: 환영 분신(A 붓 잔상) · 내 회복(A 감아오르는 붓) · 시간 정지의 멈춘 먼지(A). 수치는 모두 임시 값
public partial class SkillPaint
{
    public const string DecoyShaderPath = "DecoyPaint";

    const float FootDrop = 0.95f;   // 플레이어의 기준점에서 발까지 (m)
    float _decoyCarry, _decoyWrap;

    // 몸을 감아 오르는 붓줄
    void Wrap(System.Func<Vector3> on, Tint tint, float radius, float height, float width, float life, float turns, float delay, float heat, float bottom = 0f, float trail = 0.4f)
    {
        float start = Range(0f, Mathf.PI * 2f), r = radius * Range(0.85f, 1.2f), way = Chance(0.5f) ? -1f : 1f, wobble = Range(0f, 9f);
        Add(new Mark
        {
            kind = Kind.Stroke, tint = tint, on = on, size = width, life = life, delay = delay, heat = heat, trail = trail, fadeIn = 0.05f, dry = Range(0.05f, 0.35f), soft = 6f, quiet = true,
            path = (age, u) =>
            {
                float a = start + way * u * turns, w = r * (1f - 0.35f * u) * (1f + 0.10f * Mathf.Sin(u * 7f + wobble));
                return new Vector3(Mathf.Cos(a) * w, bottom + u * height, Mathf.Sin(a) * w);
            },
        });
    }

    // ───────────────────────── 환영 분신 ─────────────────────────

    /// <summary>플레이어가 at에 서 있을 때 발이 닿는 바닥의 자리</summary>
    public static Vector3 FootOf(Vector3 at) => new Vector3(at.x, GroundUnder(at, at.y - FootDrop), at.z);

    /// <summary>분신의 몸을 그리는 재질: C의 그림을 세로로 쓸어 올린 마른 붓. foot = 발이 닿은 자리</summary>
    public static Material DecoyMaterial(Texture texture, Vector3 foot)
    {
        var shader = Resources.Load<Shader>(DecoyShaderPath);
        if (!shader) return new Material(Shader.Find("Sprites/Default")) { mainTexture = texture, color = new Color(0.66f, 0.71f, 0.85f, 0.55f) };
        var m = new Material(shader);
        if (texture) m.mainTexture = texture;
        m.SetTexture("_Noise", Noise);
        m.SetVector("_Foot", foot);
        return m;
    }

    /// <summary>분신이 발치에서부터 칠해지며 나타남</summary>
    public static void DecoyIn(Vector3 foot)
    {
        if (!Me) return;
        for (int i = 0; i < 6; i++) _instance.Wrap(() => foot, Tint.Ghost, 0.6f, 2.0f, _instance.Range(0.05f, 0.11f), 0.6f, 4.2f, i * 0.04f, 0.28f);
        for (int i = 0; i < 8; i++)
            _instance.Cloud(foot + Vector3.up * _instance.Range(0.1f, 1.5f) + _instance.Direction() * 0.2f, _instance.Direction() * 0.7f, Tint.Ghost, _instance.Range(0.3f, 0.55f), _instance.Range(0.5f, 0.9f), 0.34f).quiet = true;
        _instance.Sweep(foot, 0.3f, 1.8f, 0.8f, 0.6f, quiet: true);
        _instance.DustRing(foot, 7, 0.4f, 0.36f, 2f, 0.8f, true);
    }

    /// <summary>서 있는 동안 몸에서 붓결이 벗겨져 바람에 날림</summary>
    public static void DecoyIdle(Vector3 foot, float dt)
    {
        if (!Me) return;
        var me = _instance;
        for (int n = Due(ref me._decoyCarry, 20f, dt); n > 0; n--)
        {
            float a = me.Range(0f, Mathf.PI * 2f), r = me.Range(0.1f, 0.34f);
            me.Add(new Mark
            {
                kind = Kind.Stroke, tint = Tint.Ghost, at = foot + new Vector3(Mathf.Cos(a) * r, me.Range(0.15f, 1.8f), Mathf.Sin(a) * r),
                velocity = me._right * me.Range(-0.3f, 0.5f) + Vector3.up * me.Range(0.4f, 1.1f), lift = 0.8f, size = me.Range(0.009f, 0.024f), life = me.Range(0.45f, 0.9f),
                trail = 0.16f, heat = me.Range(0.1f, 0.35f), dry = 0.2f, fadeAt = 0.25f, soft = 0f, quiet = true,
            });
        }
        for (int n = Due(ref me._decoyWrap, 2f, dt); n > 0; n--) me.Wrap(() => foot, Tint.Ghost, 0.48f, 1.7f, me.Range(0.03f, 0.06f), 0.9f, 3f, 0f, 0.25f);
    }

    /// <summary>수명이 다한 분신이 위로 쓸려 사라짐</summary>
    public static void DecoyOut(Vector3 foot)
    {
        if (!Me) return;
        var me = _instance;
        for (int i = 0; i < 24; i++)
            me.Add(new Mark
            {
                kind = Kind.Stroke, tint = Tint.Ghost, at = foot + new Vector3(me.Range(-0.25f, 0.25f), me.Range(0.1f, 1.8f), me.Range(-0.25f, 0.25f)),
                velocity = Vector3.up * me.Range(0.7f, 1.8f) + me._right * me.Range(-0.5f, 0.8f), size = me.Range(0.012f, 0.032f), life = me.Range(0.5f, 0.9f), delay = me.Range(0f, 0.25f),
                trail = 0.16f, heat = 0.3f, dry = 0.2f, fadeAt = 0.25f, quiet = true,
            });
        for (int i = 0; i < 6; i++) me.Cloud(foot + Vector3.up * me.Range(0.3f, 1.6f), Vector3.up * 0.5f + me._right * 0.3f, Tint.Ghost, me.Range(0.3f, 0.5f), 0.9f, 0.3f).quiet = true;
    }

    /// <summary>분신이 터짐: 푸른 안개가 확 퍼지고 바닥 먼지가 밀려 나감</summary>
    public static void DecoyBlast(Vector3 center, float radius)
    {
        if (Me) _instance.Blast(center, radius, Tint.Ghost, 0.75f);
    }

    // 분신 · 빔 끝의 폭발: 안에서 빛이 비치는 안개 → 겉의 먼지 → 튀는 불티 → 바닥에 쓸리는 먼지. 별 모양이나 방사형 줄은 쓰지 않음
    void Blast(Vector3 center, float radius, Tint tint, float up)
    {
        float ground = GroundUnder(center, center.y - 1f), scale = radius / 7f;
        var foot = new Vector3(center.x, ground, center.z);
        Add(new Mark { kind = Kind.Glow, tint = tint, at = center, size = radius * 0.8f, life = 0.26f, alpha = 0.6f, fadeAt = 0f, fadeIn = 0.02f, soft = 0f });

        // 가운데의 밝은 안개. 식으면서 어두워짐
        for (int i = 0; i < 26; i++)
        {
            var d = Direction(up);
            float far = Range(0f, 1f);   // 멀리 튀는 덩이일수록 작음
            var hot = Cloud(center + d * (0.4f * scale), d * (Mathf.Lerp(2f, 17f, far) * scale), tint, Mathf.Lerp(2.1f, 0.7f, far) * Range(0.8f, 1.2f) * scale, Range(0.7f, 1.4f), 0.86f, 0.55f, 3.4f);
            hot.delay = Range(0f, 0.03f);
            hot.fadeIn = 0.02f;
            hot.airy = true;
            float cold = Range(-0.26f, 0.06f);   // 식은 뒤의 밝기. 덩이마다 달라 뭉쳐 보이지 않음
            Run(dt => { hot.heat = 0.62f * Mathf.Exp(-Mathf.Max(0f, hot.age) * 4.5f) + cold; return hot.age < hot.life; });
        }
        // 겉의 먼지. 한 박자 늦게, 더 오래
        for (int i = 0; i < 22; i++)
        {
            var d = Direction(up * 0.8f);
            var dust = Cloud(center + d * (0.9f * scale), d * (Range(6f, 14f) * scale), Chance(0.35f) ? tint : Tint.Dust, Range(0.8f, 1.8f) * scale, Range(0.9f, 1.6f), 0.55f, Range(-0.14f, 0.05f), 2.4f, 0.9f);
            dust.delay = Range(0.02f, 0.08f);
            dust.airy = true;
        }
        Sparks(center, 54, tint, 3f * scale, 13f * scale, 0.02f, 0.05f, 1f, -8f, 2.8f, up, 0.4f, 0.35f, 0.028f);   // 줄로 보이지 않게 짧게
        Sweep(foot, 1.2f * scale, radius, 1.1f, 0.85f, 0.5f);
        DustRing(foot, 20, 1.3f * scale, 0.95f * scale, 8.5f * scale, 1.25f);
    }

    // ───────────────────────── 내 회복 ─────────────────────────

    /// <summary>time초 동안 옅은 초록 붓줄이 발치에서 몸을 감아 오름</summary>
    public static void HealMe(Transform me, float time)
    {
        if (Me) _instance.BeginHealMe(me, time);
    }

    void BeginHealMe(Transform me, float time)
    {
        float left = time, wraps = 0.99f, motes = 0f;
        Vector3 Foot() => me.position + Vector3.down * FootDrop;
        Sweep(Foot(), 0.3f, 1.7f, time + 0.5f, 0.42f, 0.3f, Tint.Heal, true);
        Run(dt =>
        {
            left -= dt;
            if (left <= 0f || !me) return false;
            for (int n = Due(ref wraps, 15f, dt); n > 0; n--)
                Wrap(Foot, Tint.Heal, Range(0.55f, 0.95f), Range(1.2f, 1.9f), Range(0.032f, 0.085f), Range(0.6f, 0.9f), Range(2.2f, 3.6f), 0f, 0.24f, Range(-0.1f, 0.35f), 0.36f);
            for (int n = Due(ref motes, 26f, dt); n > 0; n--)
            {
                float a = Range(0f, Mathf.PI * 2f), r = Range(0.4f, 1f);
                Add(new Mark
                {
                    kind = Kind.Stroke, tint = Tint.Heal, at = Foot() + new Vector3(Mathf.Cos(a) * r, Range(0f, 1.6f), Mathf.Sin(a) * r), velocity = Vector3.up * Range(0.6f, 1.8f),
                    lift = 0.8f, size = Range(0.014f, 0.032f), life = Range(0.5f, 0.9f), trail = 0.08f, heat = 0.42f, fadeAt = 0.25f, quiet = true,
                });
            }
            return true;
        });
    }

    // ───────────────────────── 시간 정지 ─────────────────────────

    /// <summary>시간이 멈춘 동안 허공에 걸려 있는 먼지. 색이 빠지는 화면은 TimeStop이 TimeStopScreen으로 그림</summary>
    public static void HangDust(Vector3 around, float time)
    {
        if (!Me) return;
        var me = _instance;
        for (int i = 0; i < 240; i++)
            me.Add(new Mark
            {
                kind = Kind.Stroke, tint = Tint.Cold, at = around + me._ahead * me.Range(2f, 20f) + me._right * me.Range(-13f, 13f) + Vector3.up * me.Range(-0.8f, 8f),
                velocity = me.Direction() * 0.01f, size = me.Range(0.008f, 0.024f), trail = 0f, life = time + me.Range(0.1f, 0.5f), delay = me.Range(0.05f, 0.3f),
                heat = me.Range(0.1f, 0.4f), fadeAt = 0.9f, fadeIn = 0.15f, quiet = true,
            });
    }
}
