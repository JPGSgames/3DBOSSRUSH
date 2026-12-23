using System.Collections.Generic;
using UnityEngine;

// 빔 (B 꼬인 광선): 마른 붓 가닥 여럿이 축을 감으며 뻗음. 발사 순간의 흑백 화면과 집중선, 별 모양 번쩍임은 쓰지 않음 (2026-12-23 사용자). 수치는 모두 임시 값
public partial class SkillPaint
{
    const int BeamTwists = 8;
    const float BeamNear = 0.20f, BeamFar = 0.92f;   // 감는 반지름: 총구, 끝 (m)
    const float BeamTurn = 0.30f, BeamSpin = 8f;     // 1 m마다 감기는 각도, 도는 빠르기 (라디안, 1초)

    readonly List<Mark> _strands = new List<Mark>();
    Vector3 _beamFrom, _beamWay = Vector3.forward, _beamX, _beamY;
    float _beamLength, _beamThick, _beamGather, _beamGlow, _beamDrift, _beamHit, _beamMist;

    Vector3 OnBeam(float u, float radius, float angle) => _beamFrom + _beamWay * (_beamLength * u) + (_beamX * Mathf.Cos(angle) + _beamY * Mathf.Sin(angle)) * radius;

    /// <summary>모으기 · 조준: 총구로 붓결이 감겨 들어감. charged = 모은 정도 0~1</summary>
    public static void BeamCharge(Vector3 muzzle, float charged, float dt)
    {
        if (!Me) return;
        var me = _instance;
        me._beamFrom = muzzle;
        for (int n = Due(ref me._beamGather, 30f, dt); n > 0; n--)
        {
            var d = me.Direction();
            var side = Vector3.Cross(d, Vector3.up).normalized;
            float r = me.Range(0.45f, 1.15f) * (0.5f + charged), start = me.Range(0f, Mathf.PI * 2f);
            me.Add(new Mark
            {
                kind = Kind.Stroke, tint = Tint.Beam, at = muzzle, size = me.Range(0.007f, 0.024f), life = me.Range(0.35f, 0.6f), trail = 0.35f, heat = 0.3f, dry = 0.25f, fadeIn = 0.08f, soft = 0f,
                path = (age, u) => me._beamFrom + (d * Mathf.Cos(start + u * 3.4f) + side * Mathf.Sin(start + u * 3.4f)) * (r * (1f - u * 0.93f)),
            });
        }
        for (int n = Due(ref me._beamGlow, 12f, dt); n > 0; n--)
            me.Add(new Mark { kind = Kind.Glow, tint = Tint.Beam, on = () => me._beamFrom, at = Vector3.zero, size = Mathf.Lerp(0.22f, 0.55f, charged), life = 0.24f, alpha = 0.34f, fadeAt = 0.4f, fadeIn = 0.09f, soft = 0f });
    }

    /// <summary>빔을 쏘는 동안 매 프레임. length = 지금 뻗은 길이, thick = 굵기 0~1, hitting = 끝이 무엇에 닿아 있음</summary>
    public static void BeamFire(Vector3 muzzle, Vector3 way, float length, float thick, bool hitting, float dt)
    {
        if (Me) _instance.UpdateBeam(muzzle, way, length, thick, hitting, dt);
    }

    void UpdateBeam(Vector3 muzzle, Vector3 way, float length, float thick, bool hitting, float dt)
    {
        _beamFrom = muzzle;
        _beamWay = way;
        _beamX = Vector3.Cross(Vector3.up, way).normalized;
        _beamY = Vector3.Cross(way, _beamX);
        _beamLength = Mathf.Max(0.1f, length);
        _beamThick = thick;
        if (_strands.Count == 0) BeginBeam();
        foreach (var s in _strands) s.from = s.to = thick * (1f + 0.07f * Mathf.Sin(Time.time * 23f + s.seed));

        // 빔을 따라 흩날리는 붓결과 안개
        for (int n = Due(ref _beamDrift, 34f * thick, dt); n > 0; n--)
        {
            float u = Range(0f, 0.8f), a = Range(0f, Mathf.PI * 2f), r = Mathf.Lerp(BeamNear, BeamFar, u);
            Vector3 at = OnBeam(u, r, a), away = (at - OnBeam(u, 0f, 0f)).normalized;
            Add(new Mark
            {
                kind = Kind.Stroke, tint = Tint.Beam, at = at, velocity = way * Range(6f, 16f) + away * Range(0.6f, 3f), drag = 1.5f, lift = -1.5f,
                size = Range(0.014f, 0.042f), life = Range(0.25f, 0.55f), trail = 0.05f, heat = 0.2f, dry = 0.2f, fadeAt = 0.3f, soft = 3f,
            });
        }
        for (int n = Due(ref _beamMist, 26f * thick, dt); n > 0; n--)
        {
            float u = Range(0.04f, 1f);
            Vector3 d = Direction();
            Cloud(OnBeam(u, 0f, 0f) + d * 0.3f, way * Range(1.5f, 5f) + d * 0.8f, Tint.Beam, Mathf.Lerp(0.25f, 0.8f, u), Range(0.45f, 0.8f), 0.17f, 0.1f);
        }

        if (!hitting) return;
        Vector3 end = muzzle + way * length;
        for (int n = Due(ref _beamHit, 24f, dt); n > 0; n--)
        {
            var d = Vector3.Slerp(-way, Direction(), 0.75f).normalized;
            Cloud(end - way * 0.4f + d * 0.4f, d * Range(2f, 6f), Chance(0.45f) ? Tint.Dust : Tint.Beam, Range(0.55f, 1.25f), Range(0.5f, 0.95f), 0.66f, 0.34f, 2.6f);
            Sparks(end - way * 0.4f, 2, Tint.Beam, 4f, 13f, 0.018f, 0.05f, 0.6f, -9f, 1.8f, 0f, 0.3f, 0.35f, 0.032f);
            if (Chance(0.4f)) Add(new Mark { kind = Kind.Glow, tint = Tint.Beam, at = end - way * 0.5f, size = Range(1.3f, 2f), life = 0.2f, alpha = 0.32f, fadeAt = 0.3f, fadeIn = 0.06f, soft = 0f });
        }
    }

    void BeginBeam()
    {
        // 축의 옅은 안개띠 → 굵고 마른 가닥 → 가늘고 밝은 가닥 → 가운데 심
        Strand(0f, 0f, 0.55f, 2.1f, 0f, -0.06f, 0.55f, 18f, 0.42f);
        for (int i = 0; i < BeamTwists; i++)
        {
            bool broad = i % 2 == 0;
            float start = i * Mathf.PI * 2f / BeamTwists + Range(-0.25f, 0.25f), reach = Range(0.75f, 1.12f);
            if (broad) Strand(BeamNear * reach, BeamFar * reach, Range(0.14f, 0.18f), 2.2f, start, -0.02f, 0.25f, 28f, 0.94f);
            else Strand(BeamNear * reach, BeamFar * reach, Range(0.055f, 0.095f), 2.2f, start, 0.32f, 0.15f, 38f, 0.94f);
        }
        Strand(0f, 0f, 0.11f, 2.2f, 0f, 0.52f, 0.1f, 46f, 0.95f);

        // 쏘는 순간: 총구의 빛 한 번과 밀려나는 안개, 발밑의 먼지
        Add(new Mark { kind = Kind.Glow, tint = Tint.Beam, at = _beamFrom, size = 1.5f, life = 0.24f, alpha = 0.55f, fadeAt = 0f, fadeIn = 0.02f, soft = 0f });
        for (int i = 0; i < 9; i++) Cloud(_beamFrom + _beamWay * 0.3f, Vector3.Slerp(_beamWay, Direction(), 0.5f) * Range(2f, 6f), Tint.Beam, Range(0.2f, 0.42f), Range(0.4f, 0.7f), 0.34f, 0.15f, 4f);
        Sparks(_beamFrom, 18, Tint.Beam, 3f, 9f, 0.007f, 0.02f, 0.5f, 0f, 4f, 0f, 0.2f, 0.4f);
        DustRing(_beamFrom, 12, 0.6f, 0.5f, 5f, 0.9f);
    }

    // 빔을 이루는 가닥 하나. near · far = 축에서 떨어진 거리 (총구, 끝)
    void Strand(float near, float far, float width, float wide, float start, float heat, float dry, float flow, float alpha)
    {
        float wobble = Range(0f, 9f), turn = BeamTurn * Range(0.85f, 1.15f), spin = BeamSpin * Range(0.85f, 1.15f);
        _strands.Add(Add(new Mark
        {
            kind = Kind.Strand, tint = Tint.Beam, at = _beamFrom, size = width, wide = wide, heat = heat, dry = dry, flow = flow, alpha = alpha, life = 60f, fadeAt = 0.99f, fadeIn = 0.03f, soft = 2f,
            path = (age, u) => OnBeam(u, Mathf.Lerp(near, far, u) * Mathf.Min(1f, u * 9f + 0.15f) * _beamThick * (1f + 0.16f * Mathf.Sin(u * 9f + wobble - age * 11f)), start + u * Mathf.Min(9f, _beamLength * turn) + age * spin),
        }));
    }

    /// <summary>빔이 끝남 (끊겼을 때도). 가닥을 바로 지움</summary>
    public static void BeamEnd()
    {
        if (!_instance) return;
        foreach (var s in _instance._strands) s.life = s.age;
        _instance._strands.Clear();
    }

    /// <summary>빔이 가늘어지기 시작하는 순간: 빔이 있던 자리에 먼지가 남아 흩날림</summary>
    public static void BeamResidue()
    {
        if (!Me) return;
        var me = _instance;
        int count = Mathf.Clamp(Mathf.RoundToInt(me._beamLength * 1.6f), 12, 60);
        for (int i = 0; i < count; i++)
        {
            float u = me.Range(0.03f, 1f), a = me.Range(0f, Mathf.PI * 2f);
            Vector3 at = me.OnBeam(u, Mathf.Lerp(0.1f, 0.6f, u), a), away = (at - me.OnBeam(u, 0f, 0f)).normalized;
            me.Cloud(at, away * me.Range(0.8f, 2.6f) + me._beamWay * me.Range(0.3f, 2f), me.Chance(0.4f) ? Tint.Beam : Tint.Dust, Mathf.Lerp(0.3f, 0.95f, u), me.Range(0.9f, 1.8f), 0.32f, 0f, 1.6f, 0.35f);
        }
    }

    /// <summary>빔 끝에서 터지는 폭발</summary>
    public static void BeamBlast(Vector3 center, float radius)
    {
        if (Me) _instance.Blast(center, radius, Tint.Beam, 0f);
    }
}
