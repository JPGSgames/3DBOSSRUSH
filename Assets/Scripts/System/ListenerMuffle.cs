using UnityEngine;

/// <summary>
/// 게임 소리 전체를 먹먹하게(높은 소리를 깎음) 하고 작게 함. AudioListener가 붙은 오브젝트에 붙어 들리는 소리 전체에 걸림.
/// 결과 화면의 총 · 딸깍 소리처럼 또렷해야 하는 소리는 AudioSource.bypassListenerEffects를 켜서 이 효과를 받지 않음.
/// </summary>
public class ListenerMuffle : MonoBehaviour
{
    const float Open = 22000f;

    AudioLowPassFilter _lowPass;
    float _cutoff = Open, _cutoffTo = Open;
    volatile float _gainTo = 1f;  // 오디오 스레드가 읽음
    float _gain = 1f;             // 오디오 스레드에서만 씀

    /// <summary>귀(AudioListener)에 붙은 것. 없으면 붙임</summary>
    public static ListenerMuffle Find()
    {
        var ear = FindFirstObjectByType<AudioListener>();
        if (!ear) return null;
        if (!ear.TryGetComponent(out ListenerMuffle muffle)) muffle = ear.gameObject.AddComponent<ListenerMuffle>();
        return muffle;
    }

    void Awake()
    {
        if (!TryGetComponent(out _lowPass)) _lowPass = gameObject.AddComponent<AudioLowPassFilter>();
        _lowPass.cutoffFrequency = Open;
        _lowPass.lowpassResonanceQ = 1f;
        _lowPass.enabled = false;
    }

    /// <summary>muffle 0 = 그대로 ~ 1 = 아주 먹먹함 (약 300 Hz 위를 깎음), gain = 소리 크기 (1 = 그대로)</summary>
    public void Set(float muffle, float gain)
    {
        // 귀로 듣기에 고르게 줄도록 주파수는 로그 눈금으로
        _cutoffTo = Mathf.Exp(Mathf.Lerp(Mathf.Log(Open), Mathf.Log(300f), Mathf.Clamp01(muffle)));
        _gainTo = Mathf.Clamp01(gain);
    }

    public void Clear() => Set(0f, 1f);

    void Update()
    {
        // 바뀐 값이 한 프레임에 튀지 않게 조금 따라감 (메뉴에서 시간이 멈춰도 움직이게 실제 시간으로)
        _cutoff = Mathf.Exp(Mathf.Lerp(Mathf.Log(_cutoff), Mathf.Log(_cutoffTo), 1f - Mathf.Exp(-12f * Time.unscaledDeltaTime)));
        _lowPass.cutoffFrequency = _cutoff;
        _lowPass.enabled = _cutoff < Open - 50f;
    }

    void OnAudioFilterRead(float[] data, int channels)
    {
        float to = _gainTo, g = _gain;
        if (Mathf.Approximately(g, to) && Mathf.Approximately(g, 1f)) return;
        // 샘플마다 조금씩 따라가 딸깍 소리가 나지 않게
        for (int i = 0; i < data.Length; i += channels)
        {
            g += (to - g) * 0.0006f;
            for (int c = 0; c < channels; c++) data[i + c] *= g;
        }
        _gain = g;
    }
}
