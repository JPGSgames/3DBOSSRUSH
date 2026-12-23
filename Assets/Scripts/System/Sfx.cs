using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 전투 효과음을 한곳에서 틂. 소리 파일은 Resources/Sounds/Combat과 Cards의 "이름_번호"이고, 부르는 쪽은 이름만 씀.
/// 번호가 여럿이면 바로 앞에 쓴 것을 빼고 고르며, 높이와 크기를 조금씩 바꿔 같은 소리가 되풀이되지 않게 함.
/// "Boss_"로 시작하는 소리는 보스의 것이라 시간 정지 동안 늘어지다 멈추고, 풀리면 이어짐.
/// 저격 조준(SniperSkill)의 슬로모션 동안에는 SlowPitch만큼 모든 소리가 낮아짐("Sniper_" 소리는 그대로).
/// </summary>
[DefaultExecutionOrder(1000)]   // 다른 스크립트가 이번 프레임에 부른 소리를 모두 받은 뒤에 돎
public class Sfx : MonoBehaviour
{
    const string Folder = "Sounds/Combat", CardFolder = "Sounds/Cards";
    const int MaxVoices = 40;
    // 3D 소리 거리 (임시 값): 여기까지는 그대로 들리고, 두 배 멀어질 때마다 절반으로 작아짐
    const float Near = 18f, Far = 220f;
    const float MoveVolume = 0.25f;   // 이동 소리(아래 Moving)의 크기 (임시 값). 총 · 보스 · 스킬보다 뒤에 깔리게 낮춤
    const float FreezeTime = 0.22f;   // 시간 정지로 소리가 늘어지며 멈추는 시간 (초)

    class Voice
    {
        public AudioSource source;
        public string name;
        public Transform follow;
        public float pitch, volume, fade, startedAt;
        public bool world, held;      // world = 보스 쪽 소리 (시간 정지에 멈춤), held = 지금 멈춰 둠
    }

    class LoopVoice
    {
        public AudioSource source;
        public float volume, wanted, score, pitch = 1f;
        public Vector3 at;
        public bool world, held;
    }

    static Sfx _current;
    static bool _quitting;

    readonly Dictionary<string, List<AudioClip>> _clips = new Dictionary<string, List<AudioClip>>();
    readonly Dictionary<string, int> _last = new Dictionary<string, int>();
    readonly Dictionary<string, float> _lastAt = new Dictionary<string, float>();
    readonly Dictionary<string, LoopVoice> _loops = new Dictionary<string, LoopVoice>();
    readonly List<Voice> _voices = new List<Voice>();
    Transform _ear;
    float _world = 1f;   // 보스 쪽 소리의 빠르기 (시간 정지면 0으로)

    /// <summary>저격 조준 슬로모션(SniperSkill)의 소리 높이 배율. 1이면 그대로. "Sniper_"로 시작하는 소리는 바뀌지 않음</summary>
    public static float SlowPitch = 1f;
    static float Slow(string name) => name != null && name.StartsWith("Sniper_") ? 1f : SlowPitch;
    /// <summary>저격 조준(SniperSkill 시안 3) 동안 다른 소리의 크기 배율. "Sniper_" 소리는 그대로</summary>
    public static float Duck = 1f;
    /// <summary>true인 동안 모든 소리를 멈춰 둠 (저격 시안 1: 쏜 순간 화면이 멈추는 동안). 풀리면 이어짐</summary>
    public static bool Frozen;
    static bool Own(string name) => name != null && name.StartsWith("Sniper_");
    static float Ducked(string name) => Own(name) ? 1f : Duck;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        _quitting = false;
        Application.quitting += () => _quitting = true;
        Get();   // 첫 전투에서 끊기지 않게 미리 불러 둠
    }

    static Sfx Get()
    {
        if (_quitting) return null;
        if (_current) return _current;
        var go = new GameObject("Sfx");
        DontDestroyOnLoad(go);
        return _current = go.AddComponent<Sfx>();
    }

    void Awake()
    {
        _current = this;
        foreach (string folder in new[] { Folder, CardFolder })
        foreach (var clip in Resources.LoadAll<AudioClip>(folder))
        {
            int cut = clip.name.LastIndexOf('_');
            string key = cut > 0 ? clip.name.Substring(0, cut) : clip.name;
            if (!_clips.TryGetValue(key, out var takes)) _clips[key] = takes = new List<AudioClip>();
            takes.Add(clip);
        }
        if (_clips.Count == 0) Debug.LogWarning("[Sfx] Resources/" + Folder + "에 효과음이 없습니다.", this);
    }

    /// <summary>소리 자료를 푼 만큼 (0~1). 로딩 화면이 1이 될 때까지 기다림</summary>
    public static float LoadedShare => _current ? _current._loaded : 1f;
    float _loaded;

    // 소리 자료를 로딩 화면 동안 조금씩 풀어 둠. 안 그러면 처음 나는 순간에 풀어서 전투 중에 끊길 수 있음
    IEnumerator Start()
    {
        int n = 0, all = 0;
        foreach (var takes in _clips.Values) all += takes.Count;
        foreach (var takes in _clips.Values)
            foreach (var clip in takes)
            {
                clip.LoadAudioData();
                _loaded = ++n / (float)all;
                if (n % 3 == 0) yield return null;
            }
        _loaded = 1f;
    }

    // ───────────────────────── 부르는 쪽 ─────────────────────────

    /// <summary>플레이어 귀에 바로 들리는 소리 (총 · 스킬)</summary>
    public static void Play(string name, float volume = 1f, float pitch = 1f) => Get()?.Begin(name, null, default, false, volume, pitch);

    /// <summary>그 자리에서 나는 소리</summary>
    public static void At(string name, Vector3 at, float volume = 1f, float pitch = 1f) => Get()?.Begin(name, null, at, true, volume, pitch);

    /// <summary>target을 따라다니며 나는 소리 (보스의 목소리)</summary>
    public static void On(string name, Transform target, float volume = 1f, float pitch = 1f)
    {
        if (target) Get()?.Begin(name, target, target.position, true, volume, pitch);
    }

    /// <summary>이어지는 소리. 들려야 하는 동안 매 프레임 부르고, 부르지 않으면 저절로 잦아듦. 여러 곳에서 부르면 가장 크게 들리는 곳만 남음</summary>
    public static void Loop(string name, Vector3 at, float volume = 1f, float pitch = 1f) => Get()?.KeepLoop(name, at, volume, pitch);

    /// <summary>나고 있는 소리를 짧게 줄여 끊음</summary>
    public static void Stop(string name, float fade = 0.12f)
    {
        if (!_current) return;
        foreach (var v in _current._voices) if (v.name == name) v.fade = 1f / Mathf.Max(0.01f, fade);
    }

    /// <summary>모든 소리를 바로 끊음 (새 게임 · 불러오기)</summary>
    public static void StopAll()
    {
        if (!_current) return;
        foreach (var v in _current._voices) _current.End(v);
        foreach (var l in _current._loops.Values) { l.source.Stop(); l.volume = l.wanted = 0f; l.held = false; }
    }

    // ───────────────────────── 한 번 나는 소리 ─────────────────────────

    // 같은 소리가 다시 나기까지의 최소 간격 (초, 임시 값). 한꺼번에 떨어지는 돌 · 마디가 한 소리로 뭉쳐 커지지 않게
    static float Gap(string name) => name switch
    {
        "Boss_Hurt" => 1.1f,        // 헤드샷마다 울부짖으면 시끄러움
        "Boss_BodyFall" => 0.09f,
        "Boss_RockLand" => 0.07f,
        "Hit_Flesh" => 0.06f,
        _ => 0.03f,
    };

    // 걷고 뛰는 소리. 맞아서 쓰러지는 소리(Player_Down · Player_Fall · Player_Hit)는 전투 소리라 넣지 않음
    static bool Moving(string name) => name is "Step_Walk" or "Step_Run" or "Step_Sprint" or "Foot_Scuff"
        or "Player_Skid" or "Player_Slide" or "Player_Dodge" or "Player_Rise" or "Player_Jump" or "Player_Land";

    void Begin(string name, Transform follow, Vector3 at, bool placed, float volume, float pitch)
    {
        if (volume <= 0f || Time.timeScale <= 0f) return;
        if (!_clips.TryGetValue(name, out var takes)) { Debug.LogWarning("[Sfx] 없는 효과음: " + name, this); return; }
        float now = Time.unscaledTime;
        if (_lastAt.TryGetValue(name, out float last) && now - last < Gap(name)) return;
        _lastAt[name] = now;

        int pick = Random.Range(0, takes.Count);
        if (takes.Count > 1 && _last.TryGetValue(name, out int before) && pick == before) pick = (pick + Random.Range(1, takes.Count)) % takes.Count;
        _last[name] = pick;

        var v = Free();
        v.name = name;
        v.follow = follow;
        v.world = name.StartsWith("Boss_");
        v.held = false;
        v.fade = 0f;
        v.startedAt = now;
        v.pitch = pitch * Random.Range(0.96f, 1.04f);
        v.volume = volume * Random.Range(0.88f, 1f) * (Moving(name) ? MoveVolume : 1f);
        var s = v.source;
        s.transform.position = at;
        s.clip = takes[pick];
        s.spatialBlend = placed ? 1f : 0f;
        s.volume = Mathf.Clamp01(v.volume) * Ducked(name);
        s.bypassListenerEffects = Own(name);   // 저격 소리는 조준 중 먹먹함(ListenerMuffle)을 받지 않음
        s.pitch = v.pitch * (v.world ? Mathf.Max(0.05f, _world) : 1f) * Slow(name);
        s.Play();
        if (v.world && _world <= 0f) Hold(v);   // 시간 정지 중에 맞은 보스는 풀린 뒤에 소리를 냄
    }

    Voice Free()
    {
        Voice oldest = null;
        foreach (var v in _voices)
        {
            if (!v.held && !v.source.isPlaying) return v;
            if (oldest == null || v.startedAt < oldest.startedAt) oldest = v;
        }
        if (_voices.Count >= MaxVoices) { End(oldest); return oldest; }
        var made = new Voice { source = NewSource("Voice") };
        _voices.Add(made);
        return made;
    }

    AudioSource NewSource(string label)
    {
        var go = new GameObject(label);
        go.transform.SetParent(transform, false);
        var s = go.AddComponent<AudioSource>();
        s.playOnAwake = false;
        s.dopplerLevel = 0f;
        s.rolloffMode = AudioRolloffMode.Logarithmic;
        s.minDistance = Near;
        s.maxDistance = Far;
        s.spread = 50f;   // 보스가 커서 한 점이 아니라 넓게 들림
        return s;
    }

    void End(Voice v)
    {
        v.source.Stop();
        v.held = false;
        v.fade = 0f;
        v.follow = null;
    }

    static void Hold(Voice v) { v.held = true; v.source.Pause(); }

    // ───────────────────────── 이어지는 소리 ─────────────────────────

    void KeepLoop(string name, Vector3 at, float volume, float pitch)
    {
        if (!_clips.TryGetValue(name, out var takes)) { Debug.LogWarning("[Sfx] 없는 효과음: " + name, this); return; }
        if (!_loops.TryGetValue(name, out var l))
        {
            _loops[name] = l = new LoopVoice { source = NewSource(name), world = name.StartsWith("Boss_") };
            l.source.clip = takes[0];
            l.source.loop = true;
            l.source.spatialBlend = 1f;
            l.source.volume = 0f;
        }
        float score = volume / Mathf.Max(Near, _ear ? Vector3.Distance(_ear.position, at) : Near);
        if (score <= l.score) return;
        l.score = score;
        l.wanted = volume;
        l.pitch = pitch;
        l.at = at;
    }

    // ───────────────────────── 매 프레임 ─────────────────────────

    void LateUpdate()
    {
        if (!_ear)
        {
            var listener = FindFirstObjectByType<AudioListener>();
            if (listener) _ear = listener.transform;
        }
        float dt = Time.unscaledDeltaTime;
        bool paused = Time.timeScale <= 0f || Frozen;   // 메뉴 · 저격 멈춤. 맞은 순간의 느려짐(0.05)은 멈춤이 아님
        if (!paused) _world = Mathf.MoveTowards(_world, TimeStop.Active ? 0f : 1f, dt / FreezeTime);

        foreach (var v in _voices)
        {
            if (!v.held && !v.source.isPlaying) continue;
            bool hold = paused || (v.world && _world <= 0f);
            if (hold != v.held)
            {
                v.held = hold;
                if (hold) v.source.Pause(); else v.source.UnPause();
            }
            if (hold) continue;
            if (v.follow) v.source.transform.position = v.follow.position;
            v.source.pitch = v.pitch * (v.world ? Mathf.Max(0.05f, _world) : 1f) * Slow(v.name);
            if (v.fade > 0f) v.volume -= v.fade * dt;
            v.source.volume = Mathf.Clamp01(v.volume) * Ducked(v.name);
            if (v.fade <= 0f) continue;
            if (v.volume <= 0f) End(v);
        }

        foreach (var l in _loops.Values)
        {
            bool hold = paused || (l.world && _world <= 0f);
            if (hold != l.held)
            {
                l.held = hold;
                if (hold) l.source.Pause(); else l.source.UnPause();
            }
            if (hold) continue;
            if (l.wanted > 0f && l.volume <= 0f)
            {
                l.source.transform.position = l.at;
                l.source.time = Random.value * l.source.clip.length * 0.9f;
                l.source.Play();
            }
            // 켜질 때는 빠르게, 꺼질 때는 천천히. 시간 정지로 늘어지는 동안에는 부르는 쪽도 멈추므로 크기를 그대로 둠
            if (l.wanted > 0f || !(l.world && TimeStop.Active))
                l.volume = Mathf.MoveTowards(l.volume, l.wanted, dt * (l.wanted > l.volume ? 5f : 2.5f));
            if (l.volume <= 0f) { if (l.source.isPlaying) l.source.Stop(); }
            else
            {
                if (l.wanted > 0f) l.source.transform.position = Vector3.Lerp(l.source.transform.position, l.at, 1f - Mathf.Exp(-12f * dt));
                l.source.volume = Mathf.Clamp01(l.volume) * Duck;
                l.source.pitch = Mathf.Lerp(l.source.pitch, l.pitch * (l.world ? Mathf.Max(0.05f, _world) : 1f) * SlowPitch, 1f - Mathf.Exp(-12f * dt));
            }
            l.wanted = l.score = 0f;
        }
    }
}
