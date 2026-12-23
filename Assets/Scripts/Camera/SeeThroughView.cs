using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 캐릭터가 벽 · 기둥 · 보스에 가려지거나 그 사이에 끼면, 앞을 막는 기둥과 카메라 쪽 벽을 그 동안만 그리지 않아 주변 배경이 보이게 하고, 그래도 가려진 캐릭터 · 보스 · 공격 범위는 원래 모습 그대로 그 위에 보여 줍니다. 보스에 가려진 것은 캐릭터만 보여 주고, 공격 이펙트는 앞뒤 그대로 보스 뒤에 남습니다
/// (PlayerOrbitCamera.seeThroughWalls와 짝). 벽의 충돌 · 그림자는 그대로라 통과되지 않고, 밑동은 낮게 남아 막힌 곳임을 알 수 있습니다. 비우는 것은 벽 셰이더(SeeThroughCut.hlsl), 다시 그리는 것은 SeeThroughScreen이 합니다.
/// 카메라가 보스 몸속에 있거나 바로 앞까지 붙으면 화면을 가로지르는 그 몸만 잘라 냅니다 (BossCut).
/// 신전 외벽과 기둥은 안쪽 면이 안 그려지므로, 카메라가 벽 밖이나 기둥 속에 있을 때는 따로 할 일 없이 안이 들여다보입니다.
/// 플레이가 시작되면 카메라에 자동으로 붙어 씬은 고치지 않습니다. 수치는 모두 임시 값입니다.
/// </summary>
[DefaultExecutionOrder(130)] // 카메라 위치와 팔 · 의상이 다 정해진 뒤
public class SeeThroughView : MonoBehaviour
{
    [Tooltip("벽에 가려진 보스 · 공격 범위도 보여 줌. 끄면 캐릭터만")]
    public bool showFoes = true;
    [Tooltip("비운 벽 · 기둥의 밑동을 바닥에서 이만큼 남김 (m). 막힌 곳임을 알 수 있게")]
    public float wallFoot = 0.3f;
    [Tooltip("캐릭터보다 이만큼 앞까지의 벽만 비움 (m)")]
    public float wallMargin = 0.4f;
    [Tooltip("카메라가 벽 밖으로 나가 신전 밖 하늘이 보이면 그 자리를 검게 함 (컷신은 빼고)")]
    public bool darkSky = true;
    [Tooltip("나타나고 사라지는 데 걸리는 시간 (초)")]
    public float fadeTime = 0.12f;
    [Tooltip("가려지지 않게 된 뒤에도 이만큼은 이어서 보여 줌 (초). 기둥 사이를 지날 때 깜빡이지 않게")]
    public float holdTime = 0.25f;

    static readonly int CutId = Shader.PropertyToID("_SeeThroughCut"), CutAtId = Shader.PropertyToID("_SeeThroughCutAt"), PillarId = Shader.PropertyToID("_SeeThroughPillar"), DarkSkyId = Shader.PropertyToID("_DarkSky");
    const int BossStep = 4;   // 보스는 마디 몇 개마다 한 번 가려졌는지 봄
    const float AroundCharacter = 6f;   // 캐릭터 둘레 이 거리의 바닥이 가려졌는지 봄 (m)
    const int MaxPillars = 8;   // 한꺼번에 비우는 기둥의 수 (SeeThroughCut.hlsl과 같은 값)

    PlayerOrbitCamera _orbit;
    Camera _camera;
    SeeThroughScreen _screen;
    readonly BossCut _bossCut = new BossCut();
    float _bossOpen;   // 카메라에 붙은 보스 몸을 비운 정도
    float _alpha, _hold;
    float _cut, _cutHold, _ground;   // 벽을 비운 정도, 캐릭터가 선 바닥의 높이
    bool _bossInFront, _wallInFront;
    readonly RaycastHit[] _hits = new RaycastHit[16];
    readonly List<Collider> _walls = new List<Collider>();
    readonly Dictionary<Collider, List<Pillar>> _pillars = new Dictionary<Collider, List<Pillar>>();   // 기둥들이 한 메시로 묶여 있어 하나씩 나눠 둠
    readonly Vector4[] _cutPillars = new Vector4[MaxPillars];
    int _cutCount;

    class Pillar
    {
        public Vector2 min, max;   // 월드 xz
        public float cut, hold;
        public Vector2 Center => (min + max) * 0.5f;
        public float Radius => Mathf.Max(max.x - min.x, max.y - min.y) * 0.5f + 0.1f;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        foreach (var orbit in FindObjectsByType<PlayerOrbitCamera>(FindObjectsSortMode.None))
            if (!orbit.TryGetComponent(out SeeThroughView _)) orbit.gameObject.AddComponent<SeeThroughView>();
    }

    void Awake()
    {
        _orbit = GetComponent<PlayerOrbitCamera>();
        _camera = GetComponent<Camera>();
        _screen = SeeThroughScreen.Create();
    }

    void OnEnable() => RenderPipelineManager.beginCameraRendering += OnCamera;

    void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= OnCamera;
        _screen?.OpenBoss(false);
        Restore();
        _bossCut.Apply(false);
        Shader.SetGlobalVector(CutAtId, Vector4.zero);
        Shader.SetGlobalFloat(DarkSkyId, 0f);
    }

    void OnDestroy()
    {
        _screen?.Dispose();
        _bossCut.Dispose();
    }

    void LateUpdate()
    {
        if (_screen == null || !_orbit || !_orbit.target) return;
        float dt = Time.unscaledDeltaTime;
        // 조준경을 든 동안은 C의 눈으로 보므로 가려질 캐릭터가 없음
        if (!_orbit.seeThroughWalls || SniperSkill.OwnView)
        {
            Restore();
            _screen.OpenBoss(false);
            return;
        }

        _walls.Clear();
        _bossInFront = _orbit.InsideBoss;
        _wallInFront = false;
        bool hidden = IsHidden(_orbit.target) || _bossInFront;
        _hold = hidden ? holdTime : Mathf.Max(0f, _hold - dt);
        bool on = _hold > 0f;
        if (on && _alpha <= 0f) _screen.Find(_orbit.target);
        _alpha = Mathf.MoveTowards(_alpha, on ? 1f : 0f, dt / Mathf.Max(0.01f, fadeTime));
        _cutHold = _wallInFront ? holdTime : Mathf.Max(0f, _cutHold - dt);
        _cut = Mathf.MoveTowards(_cut, _cutHold > 0f ? 1f : 0f, dt / Mathf.Max(0.01f, fadeTime));
        _screen.OpenBoss(_orbit.InsideBoss);
        // 빔을 쏘는 동안은 BeamSkill이 보스를 점무늬로 비쳐 보이게 하므로 자르지 않음
        _bossOpen = Mathf.MoveTowards(_bossOpen, _orbit.InsideBoss && !BeamSkill.AnyActive ? 1f : 0f, dt / Mathf.Max(0.01f, fadeTime));
        _bossCut.Draw(_camera, _bossOpen);
        if (_alpha > 0f)
        {
            FindWallsAround();
            if (showFoes) FindWallsBeforeBosses();
        }
        FadePillars(dt);
        if (_alpha <= 0f) return;
        _screen.ClearWalls();
        foreach (var wall in _walls) _screen.AddWall(wall);
    }

    /// <summary>앞을 막는 벽을 비우고 가려진 것들을 다시 그림. 처치 실루엣(KillSilhouette)은 화면을 통째로 칠하므로 그동안은 쉼</summary>
    void OnCamera(ScriptableRenderContext context, Camera camera)
    {
        bool dark = darkSky && camera == _camera && _screen != null && _orbit && _orbit.seeThroughWalls
            && !GateEntrance.IsPlaying && !BossEntrance.IsPlaying && !GunIntroCutscene.IsPlaying;
        Shader.SetGlobalFloat(DarkSkyId, dark ? 1f : 0f); // 색 보정(CrayonScreen)이 이 검정을 누렇게 띄우지 않게
        if (dark) _screen.EnqueueSky(camera);

        _bossCut.Apply(camera == _camera); // 처치 실루엣 동안에도 그대로 둠: 벗겨질 때 보스 몸이 갑자기 나타났다 사라지지 않게
        bool show = camera == _camera && _screen != null && _orbit && _orbit.target && !KillSilhouette.Playing;
        // 다른 카메라에는 벽이 원래대로 보이게 카메라마다 정함
        Shader.SetGlobalVector(CutAtId, show ? new Vector4(_cut, _ground + wallFoot, _cutCount, 0f) : Vector4.zero);
        Shader.SetGlobalVectorArray(PillarId, _cutPillars);
        if (!show || _alpha <= 0f) return;
        // 카메라의 위아래 기울기는 빼고 앞뒤로만 나눔: 캐릭터 뒤에 있는 기둥의 윗부분까지 비지 않게
        Vector3 ahead = Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up).normalized;
        Shader.SetGlobalVector(CutId, new Vector4(ahead.x, ahead.y, ahead.z, Vector3.Dot(_orbit.target.position, ahead) - wallMargin));
        _screen.Enqueue(camera, _alpha, _bossInFront, showFoes);
    }

    /// <summary>카메라에서 캐릭터의 머리 · 몸 · 다리 · 양옆으로 선을 그어, 하나라도 막히면 가려진 것으로 봄.
    /// 실제로 어느 픽셀이 가려졌는지는 셰이더가 깊이로 가리므로 넉넉하게 잡아도 됨</summary>
    bool IsHidden(Transform target)
    {
        Vector3 body = target.position, side = transform.right * 0.5f;
        Collider ground = null;
        if (Physics.Raycast(body, Vector3.down, out RaycastHit below, 3f, _orbit.obstacleMask, QueryTriggerInteraction.Ignore))
        {
            ground = below.collider;
            _ground = below.point.y;
        }
        // 가리는 벽을 모두 모아야 하므로 하나가 막혀도 끝까지 확인함
        bool hidden = Blocked(body, ground);
        hidden |= Blocked(body + Vector3.up * 1.2f, ground);
        hidden |= Blocked(body + Vector3.down * 0.7f, ground);
        hidden |= Blocked(body + side, ground);
        hidden |= Blocked(body - side, ground);
        return hidden;
    }

    /// <summary>카메라와 point 사이에 벽 · 보스가 있는지. 뒷면만 걸려도(카메라가 벽 밖이나 기둥 속) 끼인 것으로 봄</summary>
    bool Blocked(Vector3 point, Collider ground)
    {
        bool blocked = false;
        int count = Cast(point, true);
        for (int i = 0; i < count; i++)
        {
            var c = _hits[i].collider;
            if (!c || c == ground || c.transform.IsChildOf(_orbit.target)) continue;
            blocked = true;
            if (c.GetComponentInParent<BossTarget>()) _bossInFront = true;
            else if (Mathf.Abs(_hits[i].normal.y) < _orbit.groundNormalY) // 바닥 턱은 벽이 아님
            {
                if (!CutPillar(_hits[i])) _wallInFront = true;
                AddWall(c);
            }
        }
        return blocked;
    }

    /// <summary>끼어 있는 동안에는 캐릭터 둘레의 바닥을 막는 기둥도 비워, 경고 원 · 웅덩이가 잘려 보이지 않게 함</summary>
    void FindWallsAround()
    {
        for (int i = 0; i < 8; i++)
            WallsTo(_orbit.target.position + Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward * AroundCharacter + Vector3.down * 0.7f, true);
    }

    /// <summary>보스와 카메라 사이의 벽도 찾아, 캐릭터를 가린 기둥이 아니어도 그 뒤의 보스가 보이게 함 (기둥은 그대로 두고 보스를 그 위에 그림)</summary>
    void FindWallsBeforeBosses()
    {
        foreach (var boss in BossTarget.All)
        {
            if (!boss) continue;
            if (!boss.TryGetComponent(out WormBoss worm))
            {
                WallsTo(boss.transform.position);
                continue;
            }
            for (int i = 0; i < worm.JointCount; i += BossStep)
                if (worm.JointAt(i).y > worm.Ground) WallsTo(worm.JointAt(i));
        }
    }

    void WallsTo(Vector3 point, bool cut = false)
    {
        int count = Cast(point, false);
        for (int i = 0; i < count; i++)
        {
            var c = _hits[i].collider;
            // 바닥은 벽이 아님: 땅에 가린 몸까지 비치지 않게
            if (!c || _hits[i].normal.y >= _orbit.groundNormalY || c.transform.IsChildOf(_orbit.target) || c.GetComponentInParent<BossTarget>()) continue;
            AddWall(c);
            if (cut) CutPillar(_hits[i]);
        }
    }

    /// <summary>맞은 자리의 기둥을 비움. 기둥이 아니면 false</summary>
    bool CutPillar(RaycastHit hit)
    {
        if (!_pillars.TryGetValue(hit.collider, out var list)) _pillars[hit.collider] = list = Split(hit.collider);
        if (list.Count == 0) return false;
        var at = new Vector2(hit.point.x, hit.point.z);
        Pillar near = null;
        foreach (var p in list)
            if (near == null || (p.Center - at).sqrMagnitude < (near.Center - at).sqrMagnitude) near = p;
        near.hold = holdTime;
        return true;
    }

    void FadePillars(float dt)
    {
        _cutCount = 0;
        foreach (var list in _pillars.Values)
            foreach (var p in list)
            {
                p.cut = Mathf.MoveTowards(p.cut, p.hold > 0f ? 1f : 0f, dt / Mathf.Max(0.01f, fadeTime));
                p.hold = Mathf.Max(0f, p.hold - dt);
                if (p.cut > 0f && _cutCount < MaxPillars) _cutPillars[_cutCount++] = new Vector4(p.Center.x, p.Center.y, p.Radius * p.Radius, p.cut);
            }
    }

    /// <summary>모두 원래대로</summary>
    void Restore()
    {
        _alpha = _hold = _cut = _cutHold = _bossOpen = 0f;
        _bossCut.Off();
        _cutCount = 0;
        foreach (var list in _pillars.Values)
            foreach (var p in list) p.cut = p.hold = 0f;
    }

    /// <summary>기둥 재질을 쓰는 메시를 기둥 하나씩으로 나눔: 이어진 조각을 찾고, 위에서 봐서 겹치는 조각(받침 · 몸 · 머리)을 한 기둥으로 묶음. 처음 맞았을 때 한 번만</summary>
    static List<Pillar> Split(Collider wall)
    {
        var pillars = new List<Pillar>();
        if (!(wall is MeshCollider mc) || !mc.sharedMesh || !wall.TryGetComponent(out MeshRenderer r) || !r.sharedMaterial
            || !r.sharedMaterial.HasProperty("_SceneryKind") || Mathf.Abs(r.sharedMaterial.GetFloat("_SceneryKind") - 2f) > 0.5f) return pillars;
        var mesh = mc.sharedMesh;
        if (!mesh.isReadable)
        {
            Debug.LogWarning($"[SeeThrough] {mesh.name}의 Read/Write가 꺼져 있어 기둥을 비우지 못합니다");
            return pillars;
        }
        var vertices = mesh.vertices;
        var parent = new int[vertices.Length];
        var same = new Dictionary<Vector3, int>();
        for (int i = 0; i < vertices.Length; i++)
        {
            if (!same.TryGetValue(vertices[i], out int first)) same[vertices[i]] = first = i;
            parent[i] = first;
        }
        int Root(int i)
        {
            while (parent[i] != i) i = parent[i] = parent[parent[i]];
            return i;
        }
        var triangles = mesh.triangles;
        for (int i = 0; i < triangles.Length; i += 3)
        {
            parent[Root(triangles[i + 1])] = Root(triangles[i]);
            parent[Root(triangles[i + 2])] = Root(triangles[i]);
        }
        var parts = new Dictionary<int, Pillar>();
        for (int i = 0; i < vertices.Length; i++)
        {
            Vector3 w = wall.transform.TransformPoint(vertices[i]);
            var at = new Vector2(w.x, w.z);
            if (!parts.TryGetValue(Root(i), out var part)) parts[Root(i)] = part = new Pillar { min = at, max = at };
            part.min = Vector2.Min(part.min, at);
            part.max = Vector2.Max(part.max, at);
        }
        foreach (var part in parts.Values)
        {
            var whole = pillars.Find(p => p.min.x < part.max.x && part.min.x < p.max.x && p.min.y < part.max.y && part.min.y < p.max.y);
            if (whole == null) pillars.Add(part);
            else
            {
                whole.min = Vector2.Min(whole.min, part.min);
                whole.max = Vector2.Max(whole.max, part.max);
            }
        }
        return pillars;
    }

    void AddWall(Collider wall)
    {
        if (!_walls.Contains(wall)) _walls.Add(wall);
    }

    /// <summary>카메라에서 point까지 선을 그음 (물체마다 가장 가까운 면 하나씩 _hits에 담김)</summary>
    int Cast(Vector3 point, bool backfaces)
    {
        Vector3 eye = transform.position, to = point - eye;
        bool before = Physics.queriesHitBackfaces;
        Physics.queriesHitBackfaces = backfaces;
        int count = Physics.RaycastNonAlloc(eye, to.normalized, _hits, to.magnitude, _orbit.obstacleMask, QueryTriggerInteraction.Ignore);
        Physics.queriesHitBackfaces = before;
        return count;
    }
}
