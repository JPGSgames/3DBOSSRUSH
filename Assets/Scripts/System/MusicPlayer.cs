using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 배경 음악: 한 번에 한 곡을 끊김 없이 되풀이함. 곡 파일은 Resources/Music에 있고 이름으로 부름.
/// 파일이 "이름" 하나면 그대로 틀고, "이름_Rhythm · 이름_Band · 이름_Rush" 셋이면 길이가 같은 세 층을 동시에 틀어
/// 전투 상황에 따라 Band(기타 · 멜로디)와 Rush(다급함)를 넣고 뺌. Rhythm(드럼 · 베이스)은 늘 남음.
/// 지금 화면에 맞는 곡을 Want로 매 프레임 알려 주면, 바뀔 때 알아서 줄이고 새 곡을 처음부터 틂.
/// 메뉴에서 시간이 멈춰도 움직이게 실제 시간을 씀. GameMenu가 만들어서 씁니다.
/// </summary>
public class MusicPlayer : MonoBehaviour
{
    public const string Lobby = "Lobby";
    const string Folder = "Music/";
    static readonly string[] Parts = { "_Rhythm", "_Band", "_Rush" };

    /// <summary>층이 어긋나지 않게 시작을 예약해 두는 시간 (초)</summary>
    public const float Lead = 0.1f;
    // 임시 값 (초)
    const float FadeOut = 0.7f, FadeBack = 0.3f;    // 다른 곡으로 바뀔 때 줄어드는 시간, 줄어들던 곡이 다시 커지는 시간
    const float EndFade = 2f;                       // 싸움이 끝나 음악이 사라지는 시간
    const float LayerIn = 0.06f, LayerOut = 0.4f;   // 층이 들어오는 시간, 빠지는 시간
    // 임시 값 (크기 배율)
    const float DipVolume = 0.63f;                  // 공격 예고음이 나는 동안
    const float TimeStopVolume = 0.35f;             // 시간 정지 동안
    // 크기가 0이면 Unity가 그 소리를 쉬게 해 층끼리 어긋날 수 있으므로, 들리지 않는 만큼만 남김 (-80 dB)
    const float Silent = 0.0001f;

    static MusicPlayer _current;

    readonly Dictionary<string, AudioClip[]> _songs = new Dictionary<string, AudioClip[]>();
    readonly AudioSource[] _sources = new AudioSource[3];
    readonly float[] _mix = new float[3];   // 층마다의 크기 (0~1)
    AudioClip[] _clips;     // 지금 나는 곡의 파일
    string _playing;        // 지금 나는 곡. 없으면 null
    float _level = 1f;      // 1 = 그대로, 0 = 다 줄어듦
    float _dip = 1f, _dipLeft, _still = 1f;

    void Awake()
    {
        _current = this;
        for (int i = 0; i < _sources.Length; i++)
        {
            var s = _sources[i] = gameObject.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.loop = true;
            s.spatialBlend = 0f;
            s.priority = 0; // 효과음이 많아도 음악이 빠지지 않게
        }
        Prepare(Lobby); // 로딩 화면 동안 미리 읽어 둠
    }

    /// <summary>곡을 미리 읽어 둠. 없는 곡이면 한 번만 알리고 조용히 넘어감</summary>
    public void Prepare(string name)
    {
        if (string.IsNullOrEmpty(name) || _songs.ContainsKey(name)) return;
        var whole = Resources.Load<AudioClip>(Folder + name);
        AudioClip[] clips = whole ? new[] { whole } : System.Array.ConvertAll(Parts, part => Resources.Load<AudioClip>(Folder + name + part));
        if (System.Array.Exists(clips, clip => !clip))
        {
            Debug.LogWarning($"[MusicPlayer] Resources/{Folder}{name} 곡이 없거나 층({string.Join(", ", Parts)})이 모자랍니다.", this);
            clips = null;
        }
        _songs[name] = clips;
    }

    /// <summary>미리 읽어 두라고 한 곡 가운데 아직 읽는 중인 것이 있음. 로딩 화면이 끝나기를 기다림</summary>
    public static bool Loading
    {
        get
        {
            if (!_current) return false;
            foreach (var clips in _current._songs.Values)
                if (clips != null && System.Array.Exists(clips, clip => clip.loadState == AudioDataLoadState.Loading)) return true;
            return false;
        }
    }

    /// <summary>공격 예고음처럼 꼭 들려야 하는 소리가 나는 동안 음악을 조금 줄임</summary>
    public static void Dip(float seconds)
    {
        if (_current) _current._dipLeft = Mathf.Max(_current._dipLeft, seconds);
    }

    /// <summary>
    /// 지금 나야 하는 곡. null이면 음악 없음. 뒤의 값은 층이 나뉜 곡에만 쓰임:
    /// bar = 한 마디의 길이(초. 빠졌던 층이 마디 첫 박에 맞춰 들어옴), band · rush = 그 층이 나야 하는지. volume = 크기 배율
    /// </summary>
    public void Want(string name, float bar = 0f, bool band = true, bool rush = false, float volume = 1f)
    {
        float dt = Time.unscaledDeltaTime;
        if (_playing != null && _playing != name)
        {
            _level = Mathf.MoveTowards(_level, 0f, dt / (name == null && _clips.Length > 1 ? EndFade : FadeOut));
            if (_level <= 0f)
            {
                foreach (var s in _sources) s.Stop();
                _playing = null;
            }
        }
        else if (_playing != null)
        {
            _level = Mathf.MoveTowards(_level, 1f, dt / FadeBack);
            Layer(1, band, bar, dt);
            Layer(2, rush, bar, dt);
            if (!_sources[0].isPlaying) Play(); // 소리 장치가 바뀌면 Unity가 모두 멈추므로 다시 틂
        }

        if (_playing == null && name != null) Begin(name, band, rush);
        SetVolumes(volume, dt);
    }

    void Begin(string name, bool band, bool rush)
    {
        Prepare(name);
        var clips = _songs[name];
        // 다 읽기 전에 틀면 층마다 늦게 시작해 어긋남
        if (clips == null || System.Array.Exists(clips, clip => clip.loadState != AudioDataLoadState.Loaded)) return;
        _playing = name;
        _clips = clips;
        _level = 1f; // 곡의 첫 음이 스스로 커지므로 서서히 키우지 않음
        _mix[0] = 1f;
        _mix[1] = band ? 1f : 0f;
        _mix[2] = rush ? 1f : 0f;
        Play();
    }

    void Play()
    {
        double at = AudioSettings.dspTime + Lead;
        for (int i = 0; i < _clips.Length; i++)
        {
            _sources[i].clip = _clips[i];
            _sources[i].PlayScheduled(at);
        }
    }

    // 빠질 때는 바로 줄고, 들어올 때는 다음 마디의 첫 박에서 다 커져 있게 기다렸다 들어옴
    void Layer(int i, bool on, float bar, float dt)
    {
        if (!on)
        {
            _mix[i] = Mathf.MoveTowards(_mix[i], 0f, dt / LayerOut);
            return;
        }
        float left = bar > 0f ? bar - Mathf.Repeat((float)_sources[0].timeSamples / _clips[0].frequency, bar) : 0f;
        if (_mix[i] > 0f || left <= Mathf.Max(LayerIn, dt)) _mix[i] = Mathf.MoveTowards(_mix[i], 1f, dt / LayerIn);
    }

    void SetVolumes(float volume, float dt)
    {
        _dipLeft -= dt;
        _dip = Mathf.MoveTowards(_dip, _dipLeft > 0f ? DipVolume : 1f, dt / (_dipLeft > 0f ? 0.2f : 1f));
        _still = Mathf.MoveTowards(_still, TimeStop.Active ? TimeStopVolume : 1f, dt / 0.3f);
        if (_playing == null) return;
        // 저격 조준 · 격발에서 다른 소리가 줄고 멈추는 만큼 음악도 따라감
        float all = GameSettings.MusicVolume * volume * _dip * _still * (Sfx.Frozen ? 0f : Sfx.Duck);
        all *= _level * _level; // 제곱: 귀에 고르게 줄어드는 것처럼 들림
        for (int i = 0; i < _clips.Length; i++) _sources[i].volume = Mathf.Max(Silent, all * _mix[i]);
    }
}
