using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

/// <summary>
/// 로딩 화면: 검은 화면 오른쪽 아래에서 리볼버 실린더가 한 칸씩 돌고, 읽어 온 만큼 약실에 탄이 찹니다.
/// 여섯 발이 다 차면 실린더 자리에서 화면이 둥글게 열립니다. 시간은 모두 임시 값입니다.
/// GameMenu가 만들어서 씁니다 (게임을 켠 직후, 저장한 게임을 불러올 때).
/// </summary>
public class LoadingScreen : MonoBehaviour
{
    const int Chambers = 6;
    const float CloseTime = 0.24f;  // 검은 화면이 덮이는 시간
    const float StepTime = 0.38f;   // 한 칸 돌고 탄이 꽂히기까지 한 박자
    const float TurnTime = 0.24f;   // 그중 실린더가 도는 시간
    const float SeatTime = 0.2f;    // 약실이 맨 위에 거의 다 왔을 때 탄이 꽂힘
    const float PopTime = 0.18f;    // 탄이 꽂히며 커지는 시간
    const float HoldTime = 0.2f;   // 다 찬 뒤 열리기 전까지
    const float OpenTime = 0.42f;   // 화면이 열리는 시간
    const float Radius = 54f;       // 실린더 크기 (1280×720 기준)

    enum Phase { Close, Load, Hold, Open }

    /// <summary>화면을 덮고 있는 동안 true. 이때는 메뉴 입력을 받지 않음</summary>
    public bool Showing { get; private set; }

    static readonly PaperCanvas.Suit[] Suits =
    {
        PaperCanvas.Suit.Spade, PaperCanvas.Suit.Heart, PaperCanvas.Suit.Club, PaperCanvas.Suit.Diamond, PaperCanvas.Suit.Spade, PaperCanvas.Suit.Heart,
    };

    PaperCanvas _canvas;
    Phase _phase;
    float _t, _clock, _progress;
    bool _seated;                                         // 이번 박자에 탄을 꽂을 차례가 지났는지
    int _steps, _loaded;                                  // 지금까지 돈 칸 수, 찬 탄 수
    readonly float[] _loadedAt = new float[Chambers];     // 약실마다 탄이 찬 시각 (비었으면 음수)
    Action _onOpen;

    /// <summary>
    /// covered: 화면이 이미 검은 상태로 시작 (게임을 켠 직후).
    /// work: 검은 화면 뒤에서 할 일. 0~1의 진행도를 돌려줌. onOpen: 화면이 열리기 시작할 때.
    /// </summary>
    public void Run(bool covered, IEnumerator<float> work, Action onOpen)
    {
        StopAllCoroutines();
        _canvas ??= new PaperCanvas();
        Showing = true;
        _onOpen = onOpen;
        _clock = _progress = 0f;
        _steps = _loaded = 0;
        _seated = false;
        for (int i = 0; i < Chambers; i++) _loadedAt[i] = -1f;
        Go(covered ? Phase.Load : Phase.Close);
        StartCoroutine(Work(work));
    }

    IEnumerator Work(IEnumerator<float> work)
    {
        while (_phase == Phase.Close) yield return null;
        yield return null; // 검은 화면이 한 번 그려진 다음에 시작
        while (work.MoveNext())
        {
            _progress = work.Current;
            yield return null;
        }
        _progress = 1f;
    }

    void Go(Phase phase)
    {
        _phase = phase;
        _t = 0f;
    }

    void Update()
    {
        if (!Showing) return;
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f); // 읽느라 멈칫한 뒤에 동작을 건너뛰지 않게
        _t += dt;
        _clock += dt;
        switch (_phase)
        {
            case Phase.Close when _t >= CloseTime: Go(Phase.Load); break;
            case Phase.Load:
                if (!_seated && _t >= SeatTime)
                {
                    _seated = true;
                    if (_loadedAt[TopChamber] < 0f && _progress >= (_loaded + 1f) / Chambers - 0.001f)
                    {
                        _loadedAt[TopChamber] = _clock;
                        _loaded++;
                    }
                }
                if (_t < StepTime) break;
                if (_loaded == Chambers) { Go(Phase.Hold); break; }
                _t -= StepTime;
                _steps++;
                _seated = false;
                break;
            case Phase.Hold when _t >= HoldTime:
                Go(Phase.Open);
                _onOpen?.Invoke();
                _onOpen = null;
                break;
            case Phase.Open when _t >= OpenTime:
                Showing = false;
                _canvas.Release();
                break;
        }
    }

    /// <summary>지금 맨 위에 온 약실 (실린더가 시계 방향으로 도므로 거꾸로 셈)</summary>
    int TopChamber => (Chambers - _steps % Chambers) % Chambers;

    void LateUpdate()
    {
        if (!Showing || !_canvas.Ready) return;
        // 새 글자가 들어와 글꼴 텍스처가 다시 만들어지면 한 번 더 그림
        for (int i = 0; i < 3; i++)
        {
            _canvas.Begin(Screen.width, Screen.height);
            Draw(_canvas);
            if (_canvas.End()) break;
        }
    }

    void Draw(PaperCanvas g)
    {
        // 화면비가 달라도 실제 화면의 오른쪽 아래 모서리에 맞춤
        float right = (PaperCanvas.W + g.View.x) * 0.5f, bottom = (PaperCanvas.H + g.View.y) * 0.5f;
        float cx = right - 88f, cy = bottom - 84f;
        g.Cover(new Color32(0, 0, 0, 255));

        float ease = PaperCanvas.OutBack(Mathf.Clamp01(_t / TurnTime), 1.2f);
        float angle = (_phase == Phase.Load ? _steps - 1f + ease : _steps) * 60f;
        float alpha = _phase == Phase.Close ? PaperCanvas.Seg(_t, CloseTime * 0.6f, CloseTime) : _phase == Phase.Open ? 1f - PaperCanvas.Seg(_t, 0f, 0.1f) : 1f;
        float kick = _phase == Phase.Hold ? 0.1f * (1f - PaperCanvas.OutCubic(_t / HoldTime)) : 0f; // 여섯 발이 다 차면 한 번 튐
        if (alpha > 0f)
        {
            g.Alpha = alpha;
            DrawCylinder(g, cx, cy, Radius * (1f + kick), angle);
            // 점이 늘어나도 글자가 움직이지 않게 왼쪽 맞춤
            string word = Lang.T("로딩중"); // 어느 말이든 세 글자라 뒤의 점 자리가 맞음
            float x = cx - Radius - 136f;
            g.Text(word, x, cy, 26f, PaperCanvas.White);
            int dots = _phase == Phase.Hold || _phase == Phase.Open ? 3 : 1 + (int)(_clock / 0.4f) % 3;
            for (int i = 0; i < dots; i++) g.DrawSuit(PaperCanvas.Suit.Diamond, x + 84f + i * 13f, cy + 6f, 11f, PaperCanvas.Hot);
            g.Alpha = 1f;
        }

        // 실린더 자리에서 둥글게 닫히고 열림
        float open = _phase == Phase.Close ? 1f - PaperCanvas.OutCubic(Mathf.Clamp01(_t / CloseTime))
            : _phase == Phase.Open ? PaperCanvas.InCubic(Mathf.Clamp01(_t / OpenTime)) : 0f;
        if (open <= 0f) return;
        float r = open * (g.View.magnitude + 40f);
        g.Hole(cx, cy, r);
        g.Ring(cx, cy, r + 5f, 12f, PaperCanvas.Crimson);
    }

    void DrawCylinder(PaperCanvas g, float cx, float cy, float radius, float angle)
    {
        g.CylinderDisc(cx, cy, radius, angle, PaperCanvas.Crimson);
        for (int i = 0; i < Chambers; i++)
        {
            var at = PaperCanvas.HoleAt(cx, cy, radius, i * 60f + angle);
            float r = radius * PaperCanvas.Chamber;
            g.Disc(at.x, at.y, r, new Color32(0, 0, 0, 255));
            if (_loadedAt[i] < 0f) continue;
            // 조금 크게 나타나 약실에 눌려 들어가며 딱 멈춤 (튕기지 않음)
            float press = Mathf.Lerp(1.3f, 1f, PaperCanvas.OutCubic(Mathf.Clamp01((_clock - _loadedAt[i]) / PopTime)));
            var shell = new PaperCanvas.Shell { suit = Suits[i], red = Suits[i] == PaperCanvas.Suit.Heart || Suits[i] == PaperCanvas.Suit.Diamond };
            g.CaseHead(at.x, at.y, r * 0.94f * press, 1f, shell);
        }
        g.Ratchet(cx, cy, radius, angle, PaperCanvas.Ink, PaperCanvas.White);
    }

    /// <summary>OnGUI에서 모든 화면 위에 얹음</summary>
    public void Present()
    {
        if (!Showing) return;
        if (_canvas.Ready) _canvas.Present();
        else UiTheme.Fill(new Rect(0f, 0f, Screen.width, Screen.height), Color.black);
    }

    void OnDestroy() => _canvas?.Dispose();

    // ───────────────────────── 할 일 ─────────────────────────

    // 처음 쓸 때 읽으면 멈칫하는 것들: 새 게임 컷신, 스킬과 이펙트의 셰이더, 보스 체력바, 재장전 소리
    static readonly string[] Heavy =
    {
        GateEntrance.WalkPath, GateEntrance.LeadPath, GunIntroCutscene.ResourcePath, SniperSkill.ModelPath, "BeamParticle",
        SkillPaint.ShaderPath, SkillPaint.DecoyShaderPath, TimeStopScreen.ShaderPath, "BrushHit", "SniperPaint", "SniperReadyWave", SeeThroughScreen.ShaderPath, BossCut.ShaderPath, "WarningRing", "SoftDust", "HoleMask", "HoleGround", AcidFx.ShaderPath, ShockwaveFx.ShaderPath, RoarBlurScreen.ShaderPath, HurtStrokes.ShaderPath, KillSilhouetteScreen.ShaderPath, ManaGainFx.ShaderPath,
        "BossBar/WormBody", "BossBar/WormBodyMask", "BossBar/WormBar", "Effects/FloorChunk", "Effects/FloorChunkBroken", "Sounds/ReloadStart", "Sounds/ReloadBullet", "Sounds/ReloadEnd", "Sounds/RevolverShot",
    };

    // 읽은 뒤에도 처음 쓸 때 만드느라 멈칫하는 것들. 보이지 않는 채로 만들어 두기만 함 (ChargeFx · CrawlFx는 ShockwaveFx의 재질을 같이 씀)
    static readonly Action[] Effects =
    {
        ShockwaveFx.Warm, ChargeFx.Warm, CrawlFx.Warm, EruptionFx.Warm, AcidFx.Warm, InkShotFx.Warm, BrushHitFx.Warm, ManaGainFx.Warm, HurtStrokes.Warm,
        SkillPaint.Warm, HealPickup.Warm, () => _ = WormBar.Ready, GunIntroCutscene.Warm, UiTheme.Warm,
    };

    const float SoundPatience = 10f; // 소리를 이만큼(초) 기다려도 다 읽지 못하면 그냥 엶. 소리 때문에 게임이 안 켜지면 안 됨 (임시 값)

    readonly List<UnityEngine.Object> _kept = new List<UnityEngine.Object>(); // 다시 내려가지 않게 붙잡아 둠

    /// <summary>게임을 켠 직후: 나중에 멈칫할 에셋을 미리 읽고, 이펙트를 만들어 두고, 소리가 다 읽힐 때까지 기다림</summary>
    public IEnumerator<float> Warm(GameObject player)
    {
        float all = Heavy.Length + Effects.Length + 2f, done = 0f; // 2: 저격총, 소리
        for (int i = 0; i < Heavy.Length; i++)
        {
            var request = Resources.LoadAsync(Heavy[i]);
            while (!request.isDone) yield return (done + request.progress) / all;
            if (request.asset) _kept.Add(request.asset);
            // 셰이더는 읽어 두기만 하면 처음 그리는 순간에 준비하느라 또 멈칫함
            if (request.asset is Shader shader) ShaderWarmup.WarmupShader(shader, new ShaderWarmupSetup());
            if (request.asset is AudioClip clip) clip.LoadAudioData();
            yield return ++done / all;
        }
        foreach (var effect in Effects)
        {
            Make(effect);
            yield return ++done / all;
        }
        if (player) Make(() => SniperSkill.Of(player).Warm());
        yield return ++done / all;
        // 효과음은 Sfx가, 음악은 MusicPlayer가 뒤에서 읽고 있음
        for (float waited = 0f; Sfx.LoadedShare < 1f || MusicPlayer.Loading; waited += Mathf.Min(Time.unscaledDeltaTime, 0.05f))
        {
            if (waited > SoundPatience)
            {
                Debug.LogWarning($"[LoadingScreen] 소리를 {SoundPatience}초 안에 다 읽지 못해 그냥 엽니다 (효과음 {Sfx.LoadedShare:P0}, 음악 읽는 중: {MusicPlayer.Loading}).", this);
                break;
            }
            yield return (done + 0.9f * Sfx.LoadedShare) / all; // 음악까지 끝나야 마지막 탄이 참
        }
        yield return 1f;
    }

    // 하나를 못 만들어도 로딩은 끝까지 감. 여기서 멈추면 검은 화면에서 게임이 열리지 않음
    void Make(Action make)
    {
        try { make(); }
        catch (Exception e) { Debug.LogException(e, this); }
    }

    /// <summary>한 번에 끝나는 일</summary>
    public static IEnumerator<float> Once(Action work)
    {
        work();
        yield return 1f;
    }
}
