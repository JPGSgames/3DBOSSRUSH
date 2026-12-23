using System;
using System.Collections.Generic;
using UnityEngine;

// 보스 몸에 붙는 이펙트: 속성 탄환의 상태 이상(불 A 불길 · 얼음 B 얼음 결정 · 바람 B 베인 자국 · 땅 B 돌 껍질)과 보스 회복(B 땅에서 빨아올림).
// 보스는 굵고 굽어 있어 가운데에서 피우면 살 속에 묻힘. 그래서 살 표면에서 점을 뽑아 뼈를 따라 움직이게 하고, 눈(약점)은 가리지 않음. 수치는 모두 임시 값
public partial class SkillPaint
{
    // 살 표면의 점 하나. 뼈 네 개까지를 따라감
    class Spot
    {
        public readonly Transform[] bones = new Transform[4];
        public readonly Vector3[] at = new Vector3[4], normal = new Vector3[4];
        public readonly float[] weight = new float[4];

        public void Where(out Vector3 point, out Vector3 away)
        {
            point = away = Vector3.zero;
            for (int j = 0; j < 4; j++)
            {
                if (weight[j] <= 0f || !bones[j]) continue;
                var m = bones[j].localToWorldMatrix;
                point += m.MultiplyPoint3x4(at[j]) * weight[j];
                away += m.MultiplyVector(normal[j]).normalized * weight[j];
            }
            away = away.normalized;
        }
    }

    const int SpotsPerPart = 1400;
    static readonly string[] NotFlesh = { "Horn", "Eye", "Pupil", "Tail" };   // 이 이름이 든 재질의 면에서는 뽑지 않음

    readonly List<Spot> _skin = new List<Spot>();
    readonly List<Mark> _frost = new List<Mark>(), _shell = new List<Mark>();   // 얼어붙은 결정, 덮은 돌. 상태가 풀리면 떨어짐
    WormBoss _worm;
    float _girth = 1f;   // 이펙트의 크기 배율. 보스가 클수록 (난이도) 커짐
    float _flames, _smoke, _embers, _chill, _cuts, _shreds, _drawn, _climb, _rise;

    void ForgetBoss()
    {
        _frost.Clear();
        _shell.Clear();
        _wasSlowed = _wasStone = false;
    }

    // 보스의 살 표면에서 점을 뽑아 둠. 메시를 읽을 수 없으면(가져오기 설정의 Read/Write) 이펙트 없이 넘어감
    bool Skin(WormBoss worm)
    {
        _girth = worm.bodyRadius * 0.37f;
        if (_worm == worm && (_skin.Count == 0 || _skin[0].bones[0])) return _skin.Count > 0;
        _worm = worm;
        _skin.Clear();
        foreach (var r in worm.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            var mesh = r.sharedMesh;
            if (!mesh) continue;
            if (!mesh.isReadable) { Debug.LogWarning($"[SkillPaint] {mesh.name}의 Read/Write가 꺼져 있어 보스 몸의 이펙트를 건너뜁니다."); continue; }
            var materials = r.sharedMaterials;
            var triangles = new List<int>();
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                string name = s < materials.Length && materials[s] ? materials[s].name : "";
                if (!Array.Exists(NotFlesh, name.Contains)) triangles.AddRange(mesh.GetTriangles(s));
            }
            var weights = mesh.boneWeights;
            if (triangles.Count > 0 && weights.Length > 0) PickSpots(mesh, triangles, weights, r.bones);
        }
        return _skin.Count > 0;
    }

    void PickSpots(Mesh mesh, List<int> triangles, BoneWeight[] weights, Transform[] bones)
    {
        Vector3[] vertices = mesh.vertices, normals = mesh.normals;
        var poses = mesh.bindposes;
        // 넓은 면에서 더 많이 뽑히게 넓이를 쌓아 둠
        var sums = new float[triangles.Count / 3];
        float area = 0f;
        for (int i = 0; i < sums.Length; i++)
        {
            Vector3 a = vertices[triangles[i * 3]];
            area += Vector3.Cross(vertices[triangles[i * 3 + 1]] - a, vertices[triangles[i * 3 + 2]] - a).magnitude;
            sums[i] = area;
        }
        for (int i = 0; i < SpotsPerPart; i++)
        {
            int k = Array.BinarySearch(sums, Range(0f, area));
            int id = triangles[Mathf.Min(k < 0 ? ~k : k, sums.Length - 1) * 3];
            var spot = new Spot();
            Follow(0, weights[id].boneIndex0, weights[id].weight0);
            Follow(1, weights[id].boneIndex1, weights[id].weight1);
            Follow(2, weights[id].boneIndex2, weights[id].weight2);
            Follow(3, weights[id].boneIndex3, weights[id].weight3);
            _skin.Add(spot);

            void Follow(int slot, int bone, float weight)
            {
                spot.weight[slot] = weight;
                if (weight <= 0f) return;
                spot.bones[slot] = bones[bone];
                spot.at[slot] = poses[bone].MultiplyPoint3x4(vertices[id]);
                spot.normal[slot] = poses[bone].MultiplyVector(normals[id]);
            }
        }
    }

    // 화면에서 눈과 겹치는 자리인지
    bool OverEye(Vector3 at, float wide = 1.4f)
    {
        Vector3 way = (at - _eye).normalized, to = _worm.EyeCenter - _eye;
        return Vector3.Dot(to, _ahead) > 0f && (to - way * Vector3.Dot(to, way)).magnitude < _worm.eyeRadius * wide;
    }

    // 카메라에 보이는 살 한 점 (땅속과 눈 위는 빼고). facing: 카메라를 향한 정도
    Spot Find(float facing, out Vector3 at, out Vector3 away)
    {
        for (int i = 0; i < 40; i++)
        {
            var spot = _skin[_random.Next(_skin.Count)];
            spot.Where(out at, out away);
            if (at.y > _worm.Ground + 0.3f && Vector3.Dot(away, (_eye - at).normalized) > facing && !OverEye(at)) return spot;
        }
        at = away = Vector3.zero;
        return null;
    }

    static Func<Vector3> Hold(Spot spot, float lift) => () =>
    {
        spot.Where(out Vector3 at, out Vector3 away);
        return at + away * lift;
    };

    // ───────────────────────── 속성 탄환의 상태 이상 ─────────────────────────

    bool _wasSlowed, _wasStone;

    /// <summary>매 프레임 (모두 풀린 뒤에도 한 번은 불러야 얼음과 돌이 떨어짐). stone = 땅 속성의 경직</summary>
    public static void Status(BossTarget boss, bool burning, bool slowed, bool bleeding, bool stone)
    {
        if (!(burning || slowed || bleeding || stone) && !(_instance && (_instance._wasSlowed || _instance._wasStone))) return;
        if (!Me || !boss.TryGetComponent(out WormBoss worm) || !_instance.Skin(worm)) return;
        float dt = Time.deltaTime * TimeStop.WorldScale;
        if (burning) _instance.Burn(dt);
        if (slowed != _instance._wasSlowed) { if (slowed) _instance.Freeze(); else _instance.Shatter(); }
        if (slowed) _instance.Chill(dt);
        if (bleeding) _instance.Cut(dt);
        if (stone != _instance._wasStone) { if (stone) _instance.Encase(); else _instance.Crumble(); }
        _instance._wasSlowed = slowed;
        _instance._wasStone = stone;
    }

    // 불: 살 표면에서 혀 모양 불길이 핥고 올라가며 그을음과 불티가 남
    void Burn(float dt)
    {
        for (int n = Due(ref _flames, 150f, dt); n > 0; n--)
        {
            var spot = Find(-0.1f, out _, out Vector3 away);
            if (spot == null) break;
            float size = Mathf.Lerp(0.6f, 1.5f, Mathf.Pow(Range(0f, 1f), 1.6f));   // 작은 불길이 더 많게
            Add(new Mark
            {
                kind = Kind.Flame, tint = Tint.Fire, on = Hold(spot, 0.05f * _girth), at = Vector3.zero, axis = away, size = Range(0.44f, 0.66f) * size * _girth, tall = Range(1.35f, 1.95f) * size * _girth,
                life = Range(0.45f, 0.85f), from = 0.5f, to = 1.1f, fadeAt = 0.55f, fadeIn = 0.10f, heat = Range(-0.10f, 0.06f), soft = 1.6f, near = 0.6f * _girth, world = true,
            });
        }
        for (int n = Due(ref _smoke, 22f, dt); n > 0; n--)
        {
            if (Find(-0.1f, out Vector3 at, out Vector3 away) == null) break;
            var puff = Cloud(at + away * 0.4f + Vector3.up * Range(0.5f, 2f), Vector3.up * Range(1.6f, 3f), Tint.Smoke, Range(0.45f, 1f) * _girth, Range(1f, 1.7f), 0.34f, -0.12f, 0.8f, 0.4f);
            puff.near = 0.3f * _girth;
            puff.fadeIn = 0.22f;
            puff.world = true;
        }
        for (int n = Due(ref _embers, 36f, dt); n > 0; n--)
        {
            if (Find(-0.1f, out Vector3 at, out Vector3 away) == null) break;
            Add(new Mark
            {
                kind = Kind.Stroke, tint = Tint.Fire, at = at + away * 0.4f, velocity = Vector3.up * Range(2f, 6f) + away * Range(0.5f, 2.5f) + _right * Range(-1.5f, 1.5f), drag = 1.2f,
                size = Range(0.016f, 0.042f), life = Range(0.5f, 1.1f), trail = 0.045f, heat = 0.42f, fadeAt = 0.35f, near = 0.5f * _girth, world = true,
            });
        }
    }

    // 얼음: 살에서 결정이 돋고 둘레에 서리가 낌. 둔화가 풀릴 때까지 붙어 있음
    void Freeze()
    {
        for (int i = 0; i < 105; i++)
        {
            var spot = Find(-0.15f, out Vector3 at, out Vector3 away);
            if (spot == null) break;
            float size = Mathf.Lerp(0.28f, 1.15f, Mathf.Pow(Range(0f, 1f), 1.7f)) * _girth;
            Vector3 lean = Direction() * 0.45f;
            if (OverEye(at + (away + lean).normalized * (size * 1.6f), 1.15f)) continue;
            var crystal = Add(new Mark
            {
                kind = Kind.Ice, tint = Tint.Frost, on = Hold(spot, -0.12f * _girth), at = Vector3.zero, size = size * Range(0.26f, 0.40f), tall = size, life = 60f, delay = Range(0f, 0.35f),
                alpha = 0.95f, heat = Range(-0.12f, 0.10f), fadeAt = 0.99f, fadeIn = 0.05f, near = 0.2f * _girth, world = true, from = 0f, to = 0f,
            });
            _frost.Add(crystal);
            Run(dt =>
            {
                spot.Where(out _, out Vector3 now);
                crystal.axis = (now + lean).normalized;
                crystal.from = crystal.to = EaseOut(crystal.age / 0.28f);
                return crystal.age < crystal.life;
            });
        }
        for (int i = 0; i < 42; i++)
        {
            var spot = Find(0.05f, out _, out _);
            if (spot == null) break;
            _frost.Add(Add(new Mark
            {
                kind = Kind.Mist, tint = Tint.Frost, on = Hold(spot, 0.1f * _girth), at = Vector3.zero, size = Range(0.6f, 1.3f) * _girth, life = 60f, delay = Range(0f, 0.3f), alpha = Range(0.20f, 0.38f),
                heat = 0.12f, fadeIn = 0.5f, fadeAt = 0.99f, turn = Range(0f, 6f), soft = 1.2f, near = 0.15f * _girth, world = true, dry = 1f,
            }));
        }
    }

    void Chill(float dt)
    {
        for (int n = Due(ref _chill, 20f, dt); n > 0; n--)
        {
            if (Find(-0.2f, out Vector3 at, out Vector3 away) == null) break;
            if (Chance(0.6f))
            {
                var breath = Cloud(at + away * 0.3f, Vector3.down * Range(0.5f, 1.4f) + away * 0.6f, Tint.Frost, Range(0.4f, 0.85f) * _girth, Range(0.9f, 1.6f), 0.22f, 0.12f, 0.6f, -0.3f);
                breath.near = 0.5f * _girth;
                breath.fadeIn = 0.25f;
                breath.world = true;
            }
            else
                Add(new Mark
                {
                    kind = Kind.Stroke, tint = Tint.Frost, at = at + away * Range(0.2f, 0.6f), velocity = Vector3.down * Range(0.8f, 2.2f) + _right * Range(-0.8f, 0.8f), size = Range(0.014f, 0.034f),
                    life = Range(0.6f, 1.1f), trail = 0.05f, heat = 0.42f, fadeAt = 0.35f, near = 0.5f * _girth, world = true,
                });
        }
    }

    void Shatter()
    {
        foreach (var m in _frost)
        {
            if (m.kind == Kind.Ice && m.age > 0f)
            {
                for (int i = 0; i < 2; i++)
                    Add(new Mark
                    {
                        kind = Kind.Stone, tint = Tint.Frost, at = m.anchor + m.axis * (m.tall * Range(0.2f, 0.9f)), velocity = m.axis * Range(0.8f, 3.5f) + Vector3.up * Range(0f, 1.5f), lift = -12f,
                        floor = _worm.Ground + 0.04f, size = m.tall * Range(0.07f, 0.18f), life = Range(0.7f, 1.3f), spin = Range(-8f, 8f), heat = 0.2f, fadeIn = 0.01f, near = 0.4f * _girth, world = true, alpha = 0.85f,
                    });
                if (Chance(0.3f))
                {
                    var frost = Cloud(m.anchor, m.axis * 1.2f, Tint.Frost, Range(0.4f, 0.9f) * _girth, Range(0.6f, 1f), 0.3f, 0.1f);
                    frost.near = 0.5f * _girth;
                    frost.world = true;
                }
            }
            m.life = m.age;
        }
        _frost.Clear();
    }

    // 바람: 살을 스치고 지나간 가늘고 옅은 자국 두세 줄. 피처럼 보이지 않게 창백한 풀빛
    void Cut(float dt)
    {
        for (int n = Due(ref _cuts, 6.5f, dt); n > 0; n--)
        {
            // 카메라를 향한 살 위의 두 점을 이음: 양 끝이 살에 묶여 몸 밖으로 나가지 않음. 눈을 가로지르는 짝은 버림
            Spot from = null, to = null;
            Vector3 at = default, away = default, way = default;
            for (int tries = 0; tries < 24 && to == null; tries++)
            {
                from = Find(0.3f, out at, out away);
                to = Find(0.3f, out Vector3 end, out _);
                if (from == null || to == null) return;
                way = Vector3.ProjectOnPlane(end - at, (_eye - at).normalized);
                float length = way.magnitude / _girth, flat = Vector3.Dot(way, _right);
                bool fits = length > 1.9f && length < 4.2f && flat > 0f && Mathf.Abs(way.y) < 1.9f * flat && Mathf.Abs(Vector3.Dot(end - at, (_eye - at).normalized)) < 2.5f * _girth;
                for (int i = 0; i < 5 && fits; i++) fits = !OverEye(at + way * (i / 4f), 1.2f);
                if (!fits) to = null;
            }
            if (to == null) return;
            at += way * 0.5f;
            way.Normalize();
            float gap = Range(0.36f, 0.62f);
            int lines = Chance(0.4f) ? 2 : 3;
            for (int i = 0; i < lines; i++)
                Slash(from, to, Range(-0.10f, 0.10f), Range(0.75f, 1.1f), Range(0.07f, 0.14f), Range(0.42f, 0.62f), i * 0.04f, (i - (lines - 1) * 0.5f) * gap, Range(-0.12f, 0.12f));
            for (int i = 0; i < 9; i++)
                Add(new Mark
                {
                    kind = Kind.Stroke, tint = Tint.Wind, at = at + away * 0.5f + way * Range(-1f, 1f), velocity = (away * Range(0.3f, 1f) + way * Range(0.4f, 1.5f)) * Range(2f, 6f), lift = -3f, drag = 2.2f,
                    size = Range(0.022f, 0.055f), life = Range(0.3f, 0.6f), trail = 0.055f, heat = 0.28f, dry = 0.2f, fadeAt = 0.3f, near = 0.8f * _girth, world = true,
                });
            for (int i = 0; i < 2; i++)
            {
                var dust = Cloud(at + away * 0.4f + way * Range(-1.2f, 1.2f), way * Range(1f, 3f) + away * 0.8f, Tint.Wind, Range(0.35f, 0.7f) * _girth, Range(0.4f, 0.75f), 0.2f, 0.05f);
                dust.near = 0.6f * _girth;
                dust.world = true;
            }
        }
        for (int n = Due(ref _shreds, 24f, dt); n > 0; n--)
        {
            if (Find(0.12f, out Vector3 at, out Vector3 away) == null) break;
            Add(new Mark
            {
                kind = Kind.Stroke, tint = Tint.Wind, at = at + away * (0.5f * _girth), velocity = _right * Range(5f, 10f) + Vector3.up * Range(-2f, 1f), size = Range(0.022f, 0.050f), life = Range(0.25f, 0.5f),
                trail = 0.08f, heat = 0.28f, dry = 0.25f, fadeAt = 0.3f, near = 0.6f * _girth, world = true,
            });
        }
    }

    // 살 위의 베인 줄 하나. offset = 묶음 안에서 옆으로 떨어진 거리, slip = 길이 방향으로 어긋난 거리
    void Slash(Spot from, Spot to, float turn, float reach, float width, float life, float delay, float offset, float slip)
    {
        offset *= _girth;
        float lift = 0.25f * _girth, bow = Range(0.05f, 0.15f);
        int frame = -1;
        Vector3 middle = default, along = default, across = default;
        Add(new Mark
        {
            kind = Kind.Stroke, tint = Tint.Wind, at = Vector3.zero, size = width * _girth, life = life, delay = delay, heat = 0.30f, dry = Range(0.15f, 0.45f), trail = 0.62f, fadeIn = 0.02f, soft = 2f, near = 0.9f * _girth, world = true,
            path = (age, u) =>
            {
                if (frame != Time.frameCount)
                {
                    frame = Time.frameCount;
                    from.Where(out Vector3 a, out _);
                    to.Where(out Vector3 b, out _);
                    middle = (a + b) * 0.5f;
                    Vector3 view = (_eye - middle).normalized;
                    along = Quaternion.AngleAxis(turn * Mathf.Rad2Deg, view) * Vector3.ProjectOnPlane(b - a, view) * reach;
                    across = Vector3.Cross(view, along.normalized);
                    middle += view * lift;
                }
                return middle + along * (u - 0.5f + slip) + across * (offset - bow * along.magnitude * 4f * u * (1f - u));
            },
        });
    }

    // 땅: 맞는 순간 돌 조각이 살을 덮고, 경직이 풀리면 떨어짐
    void Encase()
    {
        for (int i = 0; i < 210; i++)
        {
            var spot = Find(-0.1f, out Vector3 at, out Vector3 away);
            if (spot == null) break;
            _shell.Add(Add(new Mark
            {
                kind = Kind.Stone, tint = Tint.Rock, on = Hold(spot, 0.12f * _girth), at = Vector3.zero, size = Mathf.Lerp(0.16f, 0.72f, Mathf.Pow(Range(0f, 1f), 1.5f)) * _girth, life = 60f, delay = Range(0f, 0.10f),
                fadeIn = 0.03f, fadeAt = 0.99f, turn = Range(0f, 6f), near = 0.35f * _girth, heat = Range(-0.16f, 0.08f), world = true,
            }));
            if (i % 9 != 0) continue;
            var dust = Cloud(at + away * 0.3f, away * Range(1f, 3f) + Vector3.down * 0.6f, Tint.Dust, Range(0.5f, 1.1f) * _girth, Range(0.7f, 1.3f), 0.5f, 0f, 2f, 0f);
            dust.near = 0.4f * _girth;
            dust.world = true;
        }
        var foot = new Vector3(_worm.HeadPosition.x, _worm.Ground, _worm.HeadPosition.z);
        Sweep(foot, 5f, 12f, 1f, 0.7f);
        DustRing(foot, 14, 5.5f, 1.1f, 6f, 1.2f);
    }

    void Crumble()
    {
        foreach (var m in _shell)
        {
            if (m.age > 0f)
            {
                Vector3 away = (m.anchor - _worm.HeadPosition).normalized;
                Add(new Mark
                {
                    kind = Kind.Stone, tint = Tint.Rock, at = m.anchor, seed = m.seed, turn = m.turn, heat = m.heat, size = m.size, velocity = away * Range(0.5f, 2.5f), lift = -14f, floor = _worm.Ground + 0.05f,
                    life = Range(0.7f, 1.5f), spin = Range(-6f, 6f), fadeIn = 0f, near = 0.35f * _girth, world = true,
                });
                if (Chance(0.12f))
                {
                    var dust = Cloud(m.anchor, Vector3.down * 1.5f + away, Tint.Dust, Range(0.4f, 0.9f) * _girth, Range(0.7f, 1.2f), 0.42f, 0f, 1.5f, 0f);
                    dust.near = 0.4f * _girth;
                    dust.world = true;
                }
            }
            m.life = m.age;
        }
        _shell.Clear();
    }

    // ───────────────────────── 보스 회복 ─────────────────────────

    /// <summary>time초 동안 보스가 둘레의 땅에서 기운을 빨아올림</summary>
    public static void HealBoss(BossTarget boss, float time)
    {
        if (Me && boss.TryGetComponent(out WormBoss worm) && _instance.Skin(worm)) _instance.BeginHealBoss(boss, time);
    }

    void BeginHealBoss(BossTarget boss, float time)
    {
        Vector3 Foot() => new Vector3(boss.Feet.x, _worm.Ground, boss.Feet.z);
        float left = time;
        Sweep(Foot(), 14f, 14f, time + 0.6f, 0.45f, 0.2f, Tint.BossHeal);
        Run(dt =>
        {
            left -= dt;
            if (left <= 0f || !boss || !_worm) return false;
            dt *= TimeStop.WorldScale;
            for (int n = Due(ref _drawn, 46f, dt); n > 0; n--)
            {
                // 땅을 따라 흘러와 몸을 타고 오르는 길
                float a = Range(0f, Mathf.PI * 2f), r = Range(8f, 19f);
                Vector3 from = Foot() + new Vector3(Mathf.Cos(a) * r, 0.15f, Mathf.Sin(a) * r);
                Vector3 root = Foot() + new Vector3(Mathf.Cos(a + 0.5f), 0f, Mathf.Sin(a + 0.5f)) * (_worm.bodyRadius * 1.7f) + Vector3.up * 0.3f, top = root + Vector3.up * Range(3f, 10f);
                Add(new Mark
                {
                    kind = Kind.Stroke, tint = Chance(0.45f) ? Tint.Dust : Tint.BossHeal, at = from, path = (age, u) => Vector3.Lerp(Vector3.Lerp(from, root, u), Vector3.Lerp(root, top, u), u * u),
                    size = Range(0.10f, 0.26f) * _girth, life = Range(0.75f, 1.15f), heat = Range(0.06f, 0.26f), trail = 0.36f, dry = Range(0.15f, 0.45f), fadeIn = 0.06f, soft = 2f, near = 0.6f * _girth, world = true,
                });
            }
            for (int n = Due(ref _climb, 36f, dt); n > 0; n--) Climb();
            for (int n = Due(ref _rise, 34f, dt); n > 0; n--)
            {
                if (Find(-0.1f, out Vector3 at, out Vector3 away) == null) break;
                Add(new Mark
                {
                    kind = Kind.Stroke, tint = Tint.BossHeal, at = at + away * (0.4f * _girth), velocity = Vector3.up * Range(1.5f, 3.6f), size = Range(0.022f, 0.052f), life = Range(0.5f, 0.9f), trail = 0.07f,
                    heat = 0.4f, fadeAt = 0.25f, near = 0.5f * _girth, world = true,
                });
            }
            return true;
        });
    }

    // 살을 타고 위로 오르는 붓줄: 살 위의 두 점을 잇되 바깥으로 살짝 부풀림
    void Climb()
    {
        var a = Find(0.12f, out Vector3 from, out _);
        if (a == null) return;
        Vector3 way = (Vector3.up + _right * Range(-0.6f, 0.6f)).normalized;
        float length = Range(2.6f, 5f) * _girth, cost = 1.1f, lift = 0.15f * _girth;
        Spot b = null;
        for (int i = 0; i < 90; i++)
        {
            var spot = _skin[_random.Next(_skin.Count)];
            spot.Where(out Vector3 at, out Vector3 away);
            Vector3 d = at - from;
            float l = d.magnitude;
            if (l < length * 0.5f || l > length * 1.6f || at.y < _worm.Ground + 0.2f || Vector3.Dot(away, _eye - at) < 0f) continue;
            float c = Mathf.Abs(l - length) / length + (1f - Vector3.Dot(d / l, way)) * 1.5f;
            if (c < cost && !OverEye(at) && !OverEye((at + from) * 0.5f)) { cost = c; b = spot; }
        }
        if (b == null) return;
        int frame = -1;
        Vector3 start = default, end = default, out0 = default, out1 = default;
        Add(new Mark
        {
            kind = Kind.Stroke, tint = Tint.BossHeal, at = from, size = Range(0.08f, 0.18f) * _girth, life = Range(0.6f, 0.95f), heat = Range(0.08f, 0.28f), dry = Range(0.15f, 0.45f), fadeIn = 0.05f, trail = 0.4f, soft = 2f,
            near = 0.7f * _girth, world = true,
            path = (age, u) =>
            {
                if (frame != Time.frameCount)
                {
                    frame = Time.frameCount;
                    a.Where(out start, out out0);
                    b.Where(out end, out out1);
                }
                return Vector3.Lerp(start, end, u) + (out0 + out1).normalized * (lift + 0.5f * length * u * (1f - u));
            },
        });
    }
}
