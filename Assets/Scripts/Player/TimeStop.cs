using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 시간 정지 스킬: 정해진 시간 동안 보스의 시간이 완전히 멈춥니다. 플레이어 · 총 · 카메라는 평소처럼 움직입니다.
/// 보스 쪽은 TimeStop.WorldScale(멈추면 0)을 곱한 시간으로 움직입니다(WormChase · WormBoss · WormBurrow).
/// Time.timeScale은 건드리지 않습니다(건드리면 총 발사 간격 등 플레이어도 같이 멈춤).
/// 멈춘 동안은 C가 선 자리에서부터 세상의 색이 빠지고 C만 색이 남습니다(TimeStopScreen, 시안 A). 시간은 임시 값입니다.
/// </summary>
public class TimeStop : MonoBehaviour
{
    [Tooltip("멈추는 시간 (초)")]
    public float duration = 2f;

    /// <summary>보스 · 세상 쪽 시간 배율. 평소 1, 정지 중 0</summary>
    public static float WorldScale { get; private set; } = 1f;

    float _until;

    static TimeStop _current;
    /// <summary>지금 시간이 멈춰 있는지 (플레이어 총이 탄환을 멈춰 둘지 정하는 데 씀)</summary>
    public static bool Active => _current != null && Time.time < _current._until;

    public float Remaining => Mathf.Max(0f, _until - Time.time);

    public static TimeStop Of(GameObject player) =>
        player.TryGetComponent(out TimeStop t) ? t : player.AddComponent<TimeStop>();

    void Awake() => _current = this;

    public void Begin()
    {
        _current = this;
        _until = Time.time + duration;
        WorldScale = 0f;
        CameraEffects.Current?.Slam(0.5f);
        SkillPaint.HangDust(transform.position, duration);
        _screen ??= TimeStopScreen.Create();
        _shown = 0f;
        _resumed = false;
        Sfx.Play("Time_Stop");
        Sfx.Play("Time_Tick");
    }

    const float ResumeLead = 0.3f;   // Time_Resume의 소리가 터지기까지 (초). 그만큼 앞서 틀어 풀리는 순간에 맞춤
    bool _resumed = true;

    /// <summary>시간 정지를 바로 끝냄 (새 게임 · 불러오기)</summary>
    public void End()
    {
        _until = 0f;
        WorldScale = 1f;
        _resumed = true;
        _shown = -1f;
    }

    void Update()
    {
        // 메뉴가 열려 있는 동안은 시간이 흐르지 않으므로 그대로 둠
        if (!GameMenu.IsOpen) WorldScale = Active ? 0f : 1f;
        if (_shown >= 0f && (_shown += Time.deltaTime) > duration + ColorBack) _shown = -1f;
        if (!_resumed && Remaining <= ResumeLead)
        {
            _resumed = true;
            Sfx.Stop("Time_Tick", ResumeLead);
            Sfx.Play("Time_Resume");
        }
    }

    // ───────────────────────── 화면 ─────────────────────────

    const float ColorOut = 0.38f, ColorBack = 0.30f;   // 색이 빠지는 시간, 풀린 뒤 색이 돌아오는 시간 (초)
    TimeStopScreen _screen;
    float _shown = -1f;   // 멈춘 뒤 지난 시간 (화면에 그릴 것이 없으면 -1)

    void OnEnable() => RenderPipelineManager.beginCameraRendering += OnCamera;

    void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= OnCamera;
        WorldScale = 1f;
        _shown = -1f;
    }

    void OnDestroy() => _screen?.Dispose();

    void OnCamera(ScriptableRenderContext context, Camera camera)
    {
        if (_shown < 0f || _screen == null || camera != Camera.main) return;
        float drain = 1f - Mathf.Pow(1f - Mathf.Clamp01(_shown / ColorOut), 2.4f), back = Mathf.Pow(Mathf.Clamp01((_shown - duration) / ColorBack), 1.5f);
        _screen.Enqueue(camera, transform.position, drain * (1f - back));
    }

    // 정지 중: 남은 시간 막대가 뜸
    void OnGUI()
    {
        if (!Active || GameMenu.IsOpen || KillSilhouette.Playing) return;
        float scale = Screen.height / 720f;
        float w = 240f * scale, h = 6f * scale;
        var bar = new Rect((Screen.width - w) * 0.5f, Screen.height * 0.24f, w, h);
        var tint = new Color(0.75f, 0.88f, 1f, 0.95f);
        UiTheme.Bar(bar, scale, new UiTheme.BarLook
        {
            fill = Remaining / Mathf.Max(0.1f, duration),
            fillTop = tint,
            fillBottom = tint,
            slab = 3f,
            alpha = 1f,
        });
    }
}
