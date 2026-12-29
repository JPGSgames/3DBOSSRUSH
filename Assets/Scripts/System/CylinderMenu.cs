using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using static PaperCanvas;

/// <summary>
/// 메인메뉴 첫 화면: 화면을 가득 채운 큰 실린더와, 메뉴 이름이 적힌 탄 네 발.
/// 불러오기는 고른 탄이 약실에 꽂히고 판이 나옵니다. 설정은 꽂힌 실린더가 그대로 설정 화면이 됩니다(CylinderMenu.Settings.cs). 새 게임은 네 발이 한꺼번에 꽂혀 저마다 난이도가 되고, 실린더가 왼쪽으로 굴러가 약실 네 개만 보입니다.
/// 난이도를 고르면 실린더가 돌며 돌아와 발사되고, 총알이 뚫은 큰 A 카드의 구멍(고른 탄의 무늬)을 지나 컷신으로 이어집니다.
/// 무엇을 할지는 GameMenu가 아래 콜백으로 정하고, 여기서는 그림 · 움직임 · 소리만 맡습니다.
/// 시간이 멈춘 메뉴에서 움직이므로 모두 unscaledDeltaTime으로 계산합니다. 시간 · 크기 값은 모두 임시 값입니다.
/// </summary>
public partial class CylinderMenu : MonoBehaviour
{
    public const int NewGame = 0, Load = 1, Settings = 2, Quit = 3;

    enum Phase { Idle, Choose, Cancel, New, Quick, Panel, Back, Dial, Shut, Quit }

    /// <summary>발사되는 순간 (섬광에 가려져 있을 때) 새 게임을 시작</summary>
    public Action onNewGame;
    /// <summary>불러오기 탄이 꽂히기 시작할 때. 판의 내용을 준비</summary>
    public Action onLoad;
    /// <summary>판이나 설정이 다 닫혔을 때</summary>
    public Action onClosed;
    public Action onQuit;
    /// <summary>새 게임이 자동 저장 기록을 덮어쓰는지. 그러면 난이도를 고를 때 알림</summary>
    public Func<bool> overwritesSave;

    /// <summary>불러오기 판이 들어온 정도. 0 = 화면 밖, 1 = 제자리</summary>
    public float PanelShare { get; private set; }
    /// <summary>판을 조작할 수 있는 상태</summary>
    public bool PanelOpen => _phase == Phase.Panel;
    /// <summary>메뉴이거나 발사 연출이 컷신 위에 남아 있는 동안</summary>
    public bool Showing { get; private set; }

    // ───────────────────────── 시간 ─────────────────────────
    // 난이도 고르기: 네 발이 함께 꽂힘 · 왼쪽으로 굴러감 · 이름이 나옴 · 고를 수 있음
    const float LoadAt = 0.19f, RollFrom = 0.27f, RollEnd = 0.8f, NamesAt = 0.56f, ReadyAt = 0.6f, ChooseEnd = 0.9f;
    // 취소: 이름이 접히며 실린더가 굴러 돌아오고, 다 멈추기 전에 탄이 위에서부터 차례로 빠져나옴
    const float CancelRoll = 0.5f, EjectAt = 0.2f, EjectStep = 0.035f, EjectTime = 0.3f, CancelEnd = 0.64f;
    // 난이도를 고른 뒤: 돌면서 제자리로 · 멈춤 · 발사
    const float SpinFrom = 0.1f, StopAt = 0.76f, FireAt = 0.92f;
    const float QuickSeatAt = 0.13f, QuickEnd = 0.42f;  // 불러오기
    const float BackEnd = 0.52f, QuitEnd = 0.62f;
    const float FlashEnd = 0.068f;                      // 발사 뒤 강조 화면 두 장이 끝나고 카드가 나올 때
    const float FireEnd = 0.42f;                        // 카드 구멍을 다 지나 컷신만 남을 때

    static readonly Shell[] Rounds =
    {
        new Shell { name = "새 게임", suit = Suit.Spade },
        new Shell { name = "불러오기", suit = Suit.Heart, red = true },
        new Shell { name = "설정", suit = Suit.Club },
        new Shell { name = "나가기", suit = Suit.Diamond, red = true },
    };
    static readonly Difficulty.Level[] Levels = { Difficulty.Level.Easy, Difficulty.Level.Normal, Difficulty.Level.Hard, Difficulty.Level.VeryHard };

    // ───────────────────────── 자리 ─────────────────────────
    const float RestX = 896f, RestY = 386f, RestRadius = 444.5f;    // 첫 화면의 실린더
    const float SideX = 122f, SideY = 360f, SideRadius = 430f;      // 난이도를 고를 때. x는 화면 왼쪽 끝에서부터
    const float FireX = 878f, FireY = 372f, FireRadius = 478f;      // 발사할 때
    const float NameSize = 112f;
    static readonly Vector2[] NameAt = { new Vector2(520f, 115f), new Vector2(580f, 237f), new Vector2(580f, 483f), new Vector2(520f, 605f) };

    struct Hit { public Rect area; public Action click; public int round, level; }

    /// <summary>지금 순간의 움직임 값</summary>
    struct Pose
    {
        public float fly, pull, seat, slide, panel, drop, step, away, kick;
        public bool loaded; // 고른 탄이 약실에 들어가 있음
    }

    Phase _phase;
    float _t, _clock, _trauma, _cancelFrom;
    int _picked, _hover = -1, _focus = -1, _event;
    bool _skipRequested, _canLoad, _overwrites;
    readonly float[] _pop = new float[4], _popSpeed = new float[4];
    readonly float[] _lit = new float[4]; // 난이도 이름이 커진 정도
    float _point; // 가운데 별의 무늬가 가리키는 쪽
    float _angle, _angleSpeed, _angleTo;
    readonly List<Hit> _hits = new List<Hit>();
    Vector2 _mouse;

    PaperCanvas _canvas;
    PaperCanvas Canvas => _canvas ??= new PaperCanvas();

    const float LogoWidth = 520f;
    Texture2D _logo; // RE:VOLVER 로고. 총알이 가른 글자, 진홍 배경용 색

    AudioClip _start, _bullet, _end, _shot, _pierce, _dive;
    readonly AudioSource[] _voices = new AudioSource[6];
    int _voice;

    // ───────────────────────── 켜고 끄기 ─────────────────────────

    void Awake()
    {
        _logo = Resources.Load<Texture2D>("Menu/Logo");
        _start = Resources.Load<AudioClip>("Sounds/ReloadStart");
        _bullet = Resources.Load<AudioClip>("Sounds/ReloadBullet");
        _end = Resources.Load<AudioClip>("Sounds/ReloadEnd");
        _shot = Resources.Load<AudioClip>("Sounds/RevolverShot");
        _pierce = Resources.Load<AudioClip>("Sounds/Cards/Card_Pierce_1");
        _dive = Resources.Load<AudioClip>("Sounds/Cards/Card_Dive_1");
        for (int i = 0; i < _voices.Length; i++)
        {
            _voices[i] = gameObject.AddComponent<AudioSource>();
            _voices[i].playOnAwake = false;
            _voices[i].spatialBlend = 0f;
        }
    }

    /// <summary>로딩 화면이 덮은 동안 마우스를 받지 않음</summary>
    public bool Locked { get; set; }

    /// <summary>첫 화면을 처음부터 보여 줌</summary>
    public void Show()
    {
        Showing = true;
        _overlay = false;
        _clock = _trauma = 0f;
        _hover = -1;
        _canLoad = SaveSystem.HasAny;
        for (int i = 0; i < 4; i++) _pop[i] = _popSpeed[i] = _lit[i] = 0f;
        Go(Phase.Idle);
    }

    /// <summary>첫 화면을 바로 끔 (저장한 게임을 불러왔을 때)</summary>
    public void Hide()
    {
        Showing = false;
        PanelShare = 0f;
        NameField = null;
        _hits.Clear();
        _canvas?.Release();
    }

    /// <summary>판이나 설정을 닫고 탄을 다시 빼냄. 난이도를 고르는 중이면 네 발을 모두 되돌림</summary>
    public void Close()
    {
        if (_phase == Phase.Panel) Go(Phase.Back);
        else if (_phase == Phase.Dial) CloseDial();
        else if (_phase == Phase.Choose && _t > 0.3f)
        {
            _cancelFrom = Mathf.Min(_t, ChooseEnd);
            Go(Phase.Cancel);
        }
    }

    void OnDestroy() => _canvas?.Dispose();

    /// <summary>OnGUI에서 화면에 얹음</summary>
    public void Present()
    {
        if (Showing) Canvas.Present();
    }

    void Go(Phase phase)
    {
        _phase = phase;
        _t = 0f;
        _event = 0;
    }

    // ───────────────────────── 매 프레임 ─────────────────────────

    void Update()
    {
        if (!Showing) return;
        var mouse = Mouse.current;
        _mouse = mouse != null ? Canvas.FromScreen(mouse.position.ReadValue()) : new Vector2(-1f, -1f);
        if (Locked) _mouse = new Vector2(-1f, -1f);
        else if (_phase == Phase.Dial) DialInput(mouse);
        else if (mouse != null && mouse.leftButton.wasPressedThisFrame) Click();
        Step(Mathf.Min(Time.unscaledDeltaTime, _phase == Phase.New && _t > FireAt ? 1f / 30f : 0.05f));
    }

    void LateUpdate()
    {
        if (!Showing || !Canvas.Ready) return;
        // 새 글자가 들어와 글꼴 텍스처가 다시 만들어지면 한 번 더 그림
        for (int i = 0; i < 3; i++)
        {
            Canvas.Begin(Screen.width, Screen.height);
            Draw();
            if (Canvas.End()) break;
        }
    }

    void Click()
    {
        if (_phase == Phase.New)
        {
            if (_t > 0.15f && _t < FireAt) _skipRequested = true; // 회전을 건너뛰고 바로 발사
            return;
        }
        if (_phase == Phase.Quick) { _t = QuickEnd; return; }
        foreach (var hit in _hits)
            if (hit.area.Contains(_mouse)) { hit.click(); return; }
    }

    void Pick(int i)
    {
        if (i == Load && !_canLoad) // 빈 탄피는 달그락거리기만 함
        {
            Shake(0.15f);
            Play(_start, 0.03f, 0.5f, 1.2f, 0.08f);
            return;
        }
        _picked = i;
        if (i == NewGame)
        {
            _overwrites = overwritesSave != null && overwritesSave();
            _focus = -1;
            Go(Phase.Choose);
        }
        else if (i == Quit) Go(Phase.Quit);
        else if (i == Settings) OpenDial(false);
        else
        {
            onLoad?.Invoke();
            Go(Phase.Quick);
        }
    }

    void Step(float dt)
    {
        _clock += dt;
        _t += dt;
        if (_skipRequested)
        {
            _skipRequested = false;
            _t = FireAt;
            _event = Mathf.Max(_event, 3);
        }
        RunEvents();

        switch (_phase)
        {
            case Phase.New when _t >= FireAt + FireEnd: Hide(); return;
            case Phase.Quick when _t >= QuickEnd: Go(Phase.Panel); break;
            case Phase.Shut when DialTime <= 0f: EndDial(); break;
            case Phase.Back when _t >= BackEnd:
            case Phase.Cancel when _t >= CancelEnd:
                Go(Phase.Idle);
                onClosed?.Invoke();
                break;
        }

        int hover = -1;
        if (_phase == Phase.Idle)
            foreach (var hit in _hits)
                if (hit.round >= 0 && hit.area.Contains(_mouse) && !(hit.round == Load && !_canLoad)) hover = hit.round;
        if (hover != _hover)
        {
            if (hover >= 0) // 탄을 옮겨 갈 때마다 실린더가 한 칸씩 딸깍
            {
                _angleTo += _hover >= 0 && hover < _hover ? -60f : 60f;
                Play(_start, 0.03f, 0.45f, 1.25f, 0.09f);
            }
            _hover = hover;
        }
        StepLevels(dt);
        if (_phase == Phase.Dial || _phase == Phase.Shut) StepDial(dt);

        int steps = Mathf.Max(1, Mathf.CeilToInt(dt / 0.004f));
        float q = dt / steps;
        for (int s = 0; s < steps; s++)
        {
            for (int i = 0; i < 4; i++)
            {
                bool up = hover == i || (_picked == i && (_phase == Phase.Quick || _phase == Phase.Dial && _t < LoadAt));
                _popSpeed[i] += (((up ? 1f : 0f) - _pop[i]) * 620f - _popSpeed[i] * 26f) * q;
                _pop[i] += _popSpeed[i] * q;
            }
            _angleSpeed += ((_angleTo - _angle) * 700f - _angleSpeed * 30f) * q;
            _angle += _angleSpeed * q;
        }
        _trauma = Mathf.Max(0f, _trauma - dt * 2.4f);
    }

    /// <summary>난이도 고르기: 마우스가 놓인 난이도(없으면 지난번에 고른 것)의 이름을 키움</summary>
    void StepLevels(float dt)
    {
        int focus = -1;
        if (_phase == Phase.Choose)
        {
            foreach (var hit in _hits)
                if (hit.level >= 0 && hit.area.Contains(_mouse)) { focus = hit.level; break; }
            if (focus != _focus && focus >= 0) Play(_start, 0.03f, 0.5f, 1.1f + 0.1f * focus, 0.09f);
            _focus = focus;
        }
        bool on = _phase == Phase.New || (_phase == Phase.Choose && _t > ReadyAt - 0.06f);
        int main = focus >= 0 ? focus : (int)Difficulty.Current;
        float ease = 1f - Mathf.Exp(-dt * 22f);
        for (int i = 0; i < 4; i++)
        {
            float to = !on || i != main ? 0f : focus >= 0 || _phase == Phase.New ? 1f : 0.62f;
            _lit[i] += (to - _lit[i]) * ease;
        }
        _point += Mathf.DeltaAngle(_point, main * 60f) * ease;
    }

    // 소리와 흔들림. 소리마다 앞부분을 건너뛰어 "딸깍"이 닿는 순간에 맞음
    void RunEvents()
    {
        switch (_phase)
        {
            case Phase.Choose:
                if (Due(0, LoadAt)) // 네 발이 한 번에 꽂히는 묵직한 딸깍
                {
                    Shake(0.6f);
                    Play(_bullet, 0.17f);
                    Play(_bullet, 0.165f, 0.7f, 0.93f);
                    Play(_bullet, 0.155f, 0.55f, 1.08f);
                    Play(_end, 0.535f, 0.45f, 0.9f);
                }
                if (Due(1, 0.3f)) Play(_start, 0.03f, 0.5f, 0.8f);
                if (Due(2, 0.66f)) Play(_end, 0.535f, 0.7f);
                break;
            case Phase.New:
                if (Due(0, 0f)) Play(_start, 0.2f, 0.9f);
                if (Due(1, SpinFrom)) Play(_end, 0.535f, 0.7f);
                if (Due(2, StopAt)) Play(_start, 0.2f, 0.9f);
                if (Due(3, FireAt))
                {
                    Shake(1f);
                    foreach (var voice in _voices) voice.Stop();
                    Play(_shot, 0.02f);
                }
                // 섬광이 화면을 덮은 다음 프레임에 장면을 바꿈
                if (Due(4, FireAt + 0.016f)) onNewGame?.Invoke();
                if (Due(5, FireAt + FlashEnd)) Play(_pierce, 0f, 0.9f);          // 총알이 카드를 뚫음
                if (Due(6, FireAt + FlashEnd)) Play(_dive, 0f, 0.9f);       // 구멍 속으로 빨려 들어가는 바람. 구멍 테두리가 화면을 벗어날 때 가장 셈
                break;
            case Phase.Quick:
                if (Due(0, QuickSeatAt)) { Shake(0.5f); Play(_bullet, 0.17f); }
                if (Due(1, QuickSeatAt + 0.05f)) Play(_start, 0.15f);
                break;
            case Phase.Back:
                if (Due(0, 0.2f)) Play(_start, 0.19f, 0.7f);
                break;
            case Phase.Cancel:
                if (Due(0, 0f)) Play(_start, 0.03f, 0.5f, 0.8f);         // 구르기 시작
                if (Due(1, EjectAt + 0.04f)) Play(_start, 0.19f, 0.7f); // 탄이 빠짐
                break;
            case Phase.Dial:
            case Phase.Shut:
                DialEvents();
                break;
            case Phase.Quit:
                if (Due(0, 0.31f)) Play(_bullet, 0.17f, 0.5f);
                if (Due(1, QuitEnd)) onQuit?.Invoke();
                break;
        }
    }

    bool Due(int index, float at)
    {
        if (_event != index || _t < at) return false;
        _event++;
        return true;
    }

    void Shake(float amount) => _trauma = Mathf.Min(1f, _trauma + amount);

    void Play(AudioClip clip, float from, float volume = 1f, float pitch = 1f, float length = 0f)
    {
        if (!clip || !_voices[0]) return;
        var voice = _voices[_voice = (_voice + 1) % _voices.Length];
        voice.Stop();
        voice.clip = clip;
        voice.volume = volume * 0.8f;
        voice.pitch = pitch;
        voice.time = Mathf.Min(from, clip.length * 0.9f);
        voice.Play();
        voice.SetScheduledEndTime(AudioSettings.dspTime + (length > 0f ? length : clip.length));
    }

    // ───────────────────────── 움직임 ─────────────────────────

    Pose Now()
    {
        var o = new Pose { seat = -1f, drop = -1f };
        float t = _t;
        switch (_phase)
        {
            case Phase.Quick:
            case Phase.Panel:
            {
                float tt = _phase == Phase.Panel ? QuickEnd : t;
                o.pull = Mathf.Sin(Mathf.PI * Seg(tt, 0f, 0.07f)) * 0.6f;
                o.fly = InCubic(Seg(tt, 0.03f, QuickSeatAt));
                o.seat = tt - QuickSeatAt;
                o.step = tt < QuickSeatAt + 0.03f ? 0f : 60f * OutCubic(Seg(tt, QuickSeatAt + 0.03f, 0.3f));
                o.slide = o.away = InCubic(Seg(tt, 0.24f, QuickEnd));
                o.panel = OutQuart(Seg(tt, 0.27f, QuickEnd));
                break;
            }
            case Phase.Back:
                o.panel = 1f - InCubic(Seg(t, 0f, 0.14f));
                o.slide = o.away = 1f - OutCubic(Seg(t, 0.05f, 0.32f));
                o.fly = 1f - Return(Seg(t, 0.2f, 0.5f));
                o.step = 60f * (1f - OutCubic(Seg(t, 0.05f, 0.32f)));
                break;
            case Phase.Dial:
            case Phase.Shut:
                t = DialTime;
                if (_phase == Phase.Dial) o.pull = Mathf.Sin(Mathf.PI * Seg(t, 0f, 0.07f)) * 0.6f;
                o.fly = InCubic(Seg(t, 0.03f, LoadAt));
                o.away = InCubic(Seg(t, 0.2f, 0.46f));
                break;
            case Phase.Quit:
                o.drop = t;
                break;
        }
        if (o.seat >= 0f && o.seat < 0.25f) o.kick = Mathf.Exp(-o.seat * 17f);
        o.loaded = _phase != Phase.Idle && o.fly >= 1f;
        return o;
    }

    // CSS의 cubic-bezier와 같은 움직임 곡선
    static float Bezier(float t, float x1, float y1, float x2, float y2)
    {
        if (t <= 0f) return 0f;
        if (t >= 1f) return 1f;
        static float At(float u, float a, float b) => 3f * (1f - u) * (1f - u) * u * a + 3f * (1f - u) * u * u * b + u * u * u;
        float low = 0f, high = 1f;
        for (int i = 0; i < 18; i++)
        {
            float middle = (low + high) * 0.5f;
            if (At(middle, x1, x2) < t) low = middle; else high = middle;
        }
        return At((low + high) * 0.5f, y1, y2);
    }

    static float Whip(float t) => Bezier(t, 0.5f, 0f, 0.1f, 1f);    // 휙 가서 끈끈하게 멈춤
    static float Glide(float t) => Bezier(t, 0.6f, 0f, 0.2f, 1f);
    static float Land(float t) => Bezier(t, 0.1f, 0.9f, 0.2f, 1f);  // 튀어나와 바로 자리 잡음

    static float Return(float t) => Bezier(t, 0.4f, 0f, 0.15f, 1f); // 부드럽게 출발해 길게 멈춤

    // ───────────────────────── 그림 ─────────────────────────

    /// <summary>손으로 그은 선이 1초에 10번 다시 그려지는 느낌</summary>
    int Boil => Mathf.FloorToInt(_clock * 10f);

    void Draw()
    {
        var g = Canvas;
        var o = Now();
        _hits.Clear();
        PanelShare = o.panel;

        float m = _trauma * _trauma, t = _clock * 46f;
        g.Save();
        g.Translate(W * 0.5f + Mathf.Sin(t * 1.7f) * 22f * m, H * 0.5f + Mathf.Sin(t * 2.3f + 1f) * 16f * m);
        g.Rotate(Mathf.Sin(t * 1.1f) * 0.02f * m);
        g.Translate(-W * 0.5f, -H * 0.5f);
        DrawCylinderScene(g, o);
        g.Restore();
        if (o.drop >= 0f) DrawIris(g, o.drop);
    }

    void DrawCylinderScene(PaperCanvas g, in Pose o)
    {
        if (_phase == Phase.Choose || _phase == Phase.Cancel || _phase == Phase.New)
        {
            DrawLevels(g);
            return;
        }
        if (_phase == Phase.Dial || _phase == Phase.Shut)
        {
            DrawDial(g, o);
            return;
        }
        float enter = OutBack(Seg(_clock, 0f, 0.5f), 1.1f), roll = o.slide * 140f;
        float cx = RestX + o.slide * 1250f + o.kick * 16f, cy = RestY, radius = RestRadius * (1f - o.kick * 0.02f), bore = radius * Chamber;
        float angle = _angle + 30f + o.step + roll - (1f - enter) * 120f;
        var loaded = HoleAt(cx, cy, radius, 270f + o.step + roll);
        g.Cover(Crimson);
        DrawCylinder(g, cx, cy, radius, angle, angle, 0);
        if (o.loaded) g.CaseHead(loaded.x, loaded.y, bore * (1.04f + o.kick * 0.16f), 1f, Rounds[_picked]);

        DrawLogo(g, o.away);
        for (int i = 0; i < 4; i++) DrawRound(g, o, i, cx, cy, radius);
        DrawPopMarks(g);
    }

    /// <summary>튀어나온 탄 끝의 짧은 선. 탄을 고르면 바로 끊기지 않고 줄어듦</summary>
    void DrawPopMarks(PaperCanvas g)
    {
        float keep = _phase == Phase.Idle ? 1f : _phase == Phase.Choose || _phase == Phase.Quick || _phase == Phase.Dial || _phase == Phase.Quit ? 1f - Seg(_t, 0f, 0.07f) : 0f;
        for (int i = 0; i < 4; i++)
        {
            float pop = _pop[i] * keep;
            if (pop <= 0.25f) continue;
            float x = 64f + 24f * _pop[i] + 286f * 1.04f + 14f, y = 264f + i * 80f;
            for (int j = -1; j < 2; j++)
            {
                float a = j * 0.42f + (Rnd(Boil + j + i * 5) - 0.5f) * 0.08f, l = (j != 0 ? 17f : 25f) * pop;
                g.Line(x + Mathf.Cos(a) * 6f, y + j * 15f, x + Mathf.Cos(a) * (6f + l), y + j * 15f + Mathf.Sin(a) * (6f + l), 7f * keep, White, Boil + j);
            }
        }
    }

    /// <summary>발사 직후의 강조 화면: 1 = 흰 바탕에 검정, 2 = 검은 바탕에 빨강. 각각 두 프레임쯤</summary>
    static int Flash(float fire) => fire < 0f ? 0 : fire < 0.034f ? 1 : fire < FlashEnd ? 2 : 0;

    /// <summary>실린더와 빈 약실. point는 가운데 무늬가 가리키는 쪽</summary>
    static void DrawCylinder(PaperCanvas g, float cx, float cy, float radius, float angle, float point, int flash)
    {
        Color32 back = flash == 1 ? White : flash == 2 ? Ink : Crimson, shadow = flash == 0 ? Wine : back, body = flash == 2 ? Red : Ink;
        Color32 inside = flash != 0 ? back : Hollow, wall = flash != 0 ? back : Deep, lip = flash != 0 ? Ink : Pink;
        g.CylinderDisc(cx - 16f, cy + 18f, radius, angle, shadow);
        g.CylinderDisc(cx, cy, radius, angle, body);
        float bore = radius * Chamber, edge = (W - g.View.x) * 0.5f;
        for (int i = 0; i < 6; i++)
        {
            var hole = HoleAt(cx, cy, radius, angle + i * 60f);
            // 화면 왼쪽 밖으로 거의 나간 약실은 닫힘. 난이도를 고를 때 가장자리에 조각이 남지 않고 네 개만 보이게
            float open = flash != 0 ? 1f : OutQuart(Seg(hole.x + bore - edge, 34f, 110f));
            if (open > 0.02f) g.Bore(hole.x, hole.y, bore * open, inside, wall, lip);
        }
        g.Ratchet(cx, cy, radius, angle, back, flash != 0 ? body : White, point);
    }

    /// <summary>발사 전 빠르게 돌 때 탄마다 뒤로 끌리는 잔상 하나</summary>
    static void DrawSpin(PaperCanvas g, float cx, float cy, float radius, float turn, float speed)
    {
        if (speed <= 0.03f) return;
        for (int i = 0; i < 4; i++)
        {
            for (int j = 2; j < 22; j++) // 끝으로 갈수록 작고 촘촘한 원을 이어 매끈한 꼬리로
            {
                float u = j * j / 441f, size = radius * Chamber * 0.92f * u * Mathf.Sqrt(speed);
                var at = HoleAt(cx, cy, radius, 360f - i * 60f + turn - 85f * speed * (1f - u));
                g.Disc(at.x, at.y, size, size, Pink);
            }
        }
    }

    // ───────────────────────── 난이도 고르기와 발사 ─────────────────────────

    /// <summary>난이도(위에서부터 0~3)가 된 탄. 실린더가 반 바퀴 구르므로 메뉴와 위아래가 뒤집힘</summary>
    static ref readonly Shell RoundOf(int level) => ref Rounds[3 - level];

    /// <summary>
    /// 새 게임: 네 발이 함께 꽂히고 실린더가 왼쪽으로 굴러가, 보이는 약실 네 개 옆에 난이도 이름과 그 탄의 무늬가 나옴.
    /// 취소하면 굴러 돌아오며 네 발을 메뉴 줄에 돌려놓음.
    /// 고르면 그 탄이 발사 자리에 오도록 돌며 돌아와 발사
    /// </summary>
    void DrawLevels(PaperCanvas g)
    {
        bool firing = _phase == Phase.New, cancel = _phase == Phase.Cancel;
        int pick = (int)Difficulty.Current;
        float t = firing ? 9f : cancel ? _cancelFrom : _t, back = cancel ? _t : 0f, p = firing ? _t : -1f, fire = p - FireAt;
        if (fire >= FlashEnd)
        {
            DrawCardHole(g, fire, RoundOf(pick).suit);
            return;
        }
        int flash = Flash(fire);
        float left = (W - g.View.x) * 0.5f, roll = Whip(Seg(t, RollFrom, RollEnd)), turn = -180f * roll, speed = 0f, zoom = 1f, kick = _phase == Phase.Choose && t >= LoadAt ? Mathf.Exp(-(t - LoadAt) * 17f) : 0f;
        if (cancel)
        {
            // 첫 화면의 약실 자리(반 칸 어긋난 -30도)까지 한 방향으로만 구름
            float home = Return(Seg(back, 0f, CancelRoll));
            turn = Mathf.Lerp(turn, -30f, home);
            roll *= 1f - home;
        }
        float cx = Mathf.Lerp(RestX, left + SideX, roll) + kick * 18f * (1f - roll), cy = Mathf.Lerp(RestY, SideY, roll);
        float radius = Mathf.Lerp(RestRadius, SideRadius, roll) * (1f - kick * 0.02f);
        if (firing)
        {
            float go = Glide(Seg(p, 0.08f, StopAt - 0.02f)), s = Seg(p, SpinFrom, StopAt), after = p - StopAt;
            cx = Mathf.Lerp(cx, FireX, go);
            cy = Mathf.Lerp(cy, FireY, go);
            radius = Mathf.Lerp(radius, FireRadius, go);
            turn += Mathf.Repeat(270f - pick * 60f, 360f) * OutCubic(s) + 720f * OutCubic(s) - 14f * Mathf.Sin(Mathf.PI * Seg(p, 0f, 0.18f));
            if (after > 0f) turn -= 4f * Mathf.Exp(-after * 26f) * Mathf.Sin(after * 60f);
            if (s > 0f && s < 1f) speed = Mathf.Pow(1f - s, 1.3f) * Seg(p, SpinFrom, SpinFrom + 0.05f);
            zoom += 0.035f * Mathf.Pow(Seg(p, StopAt, FireAt), 2f);
        }
        float angle = _angle + 30f + 30f * OutCubic(Seg(t, 0f, 0.12f)) + turn, bore = radius * Chamber;
        var loaded = HoleAt(cx, cy, radius, 180f + pick * 60f + turn);

        g.Cover(flash == 1 ? White : flash == 2 ? Ink : Crimson);
        if (_phase == Phase.Choose) DrawPopMarks(g);
        DrawLogo(g, cancel ? 1f - Land(Seg(back, 0.24f, 0.6f)) : InCubic(Seg(t, 0.02f, 0.2f)));
        if (roll > 0.5f || cancel) DrawLevelNames(g, t, p, left);

        g.Save();
        g.Translate(loaded.x, loaded.y);
        g.Scale(zoom, zoom);
        g.Translate(-loaded.x, -loaded.y);
        float point = angle + Mathf.DeltaAngle(angle, _point) * Seg(t, 0.7f, 0.9f) * (1f - Seg(firing ? p : back, 0f, firing ? 0.12f : 0.2f));
        DrawCylinder(g, cx, cy, radius, angle, point, flash);
        DrawSpin(g, cx, cy, radius, turn, speed);
        if (fire < 0f) DrawLevelRounds(g, t, cx, cy, radius, turn, kick, roll);
        if (flash == 2) DrawMuzzle(g, loaded, bore, fire);
        g.Restore();

        DrawCancel(g, Land(Seg(t, 0.6f, 0.85f)) * (1f - Seg(firing ? p : back, 0f, 0.1f)), left);
    }

    /// <summary>메뉴 줄에서 날아와 약실에 꽂히는 네 발. 꽂힌 뒤에는 뒤통수만</summary>
    void DrawLevelRounds(PaperCanvas g, float t, float cx, float cy, float radius, float turn, float kick, float roll)
    {
        float bore = radius * Chamber, pull = Mathf.Sin(Mathf.PI * Seg(t, 0f, 0.09f));
        bool cancel = _phase == Phase.Cancel;
        for (int i = 3; i >= 0; i--)
        {
            int level = 3 - i;
            var hole = HoleAt(cx, cy, radius, 360f - i * 60f + turn);
            // 1 = 약실 속, 0 = 메뉴 줄
            float fly = cancel ? 1f - Return(Seg(_t, EjectAt + i * EjectStep, EjectAt + i * EjectStep + EjectTime)) : InCubic(Seg(t, 0.06f, LoadAt));
            if (fly < 1f)
            {
                bool spent = i == Load && !_canLoad;
                float x = 64f - (cancel ? 0f : pull * 26f) + _pop[i] * 24f, y = 264f + i * 80f, size = 1f + _pop[i] * 0.04f;
                g.Alpha = spent ? Mathf.Lerp(0.6f, 1f, fly) : 1f;
                // 그림자는 탄이 줄에서 뜨면 오므라들고 내려앉으면 벌어짐
                float lift = cancel ? 1f - fly / 0.02f : 1f - Seg(t, 0f, 0.06f);
                if (!spent && lift > 0f) g.Bullet(x + 7f * lift, y + 9f * lift, 64f * size, 286f * size, 0f, 0f, Rounds[i], false, Wine);
                if (fly <= 0f) g.Bullet(x, y, 64f * size, 286f * size, 0f, 0f, Rounds[i], spent);
                else DrawFlight(g, fly, x, y, hole, bore * (cancel ? 2.08f / 1.18f : 2f), Rounds[i], spent); // 빠질 때는 꽂혀 있던 크기에서 시작
                g.Alpha = 1f;
                continue;
            }
            float lit = _lit[level] * (_phase == Phase.New ? 1f - Seg(_t, 0f, 0.12f) : 1f);
            float ring = lit * Seg(roll, 0.6f, 0.95f);
            if (ring > 0.02f) g.Ring(hole.x, hole.y, bore + 7f, 11f * ring, White);
            g.CaseHead(hole.x, hole.y, bore * (1.04f + kick * 0.16f) * (1f + 0.07f * lit), 1f, Rounds[i]);
            if (_phase == Phase.Choose && t >= ReadyAt) AddHit(new Rect(hole.x - bore, hole.y - bore * 0.6f, bore * 2f, bore * 1.2f), () => StartNew(Levels[level]), -1, level);
        }
    }

    /// <summary>실린더 뒤에서 미끄러져 나오는 난이도 이름. 어려울수록 옆의 무늬가 많고, 무늬는 그 약실의 탄과 같음</summary>
    void DrawLevelNames(PaperCanvas g, float t, float p, float left)
    {
        for (int i = 0; i < 4; i++)
        {
            float e = Land(Seg(t, NamesAt + i * 0.045f, NamesAt + 0.3f + i * 0.045f)) * (1f - InCubic(_phase == Phase.Cancel ? Seg(_t, i * 0.02f, 0.14f + i * 0.02f) : Seg(p, 0f, 0.13f)));
            if (e <= 0f) continue;
            string name = Difficulty.Name(Levels[i]);
            // 이름이 길면(일본어) 커졌을 때 옆의 무늬까지 화면에 들어오는 만큼만 커짐
            float full = g.TextWidth(name, NameSize), room = W - NameAt[i].x - 83f - i * 42f;
            float lit = _lit[i], scale = Mathf.Lerp(0.5f, Mathf.Min(1f, room / Mathf.Max(1f, full)), lit), x = left + NameAt[i].x, y = NameAt[i].y, from = x - (1f - e) * 430f;
            var color = Color32.Lerp(Ink, White, lit * 1.6f);
            g.Save(); // 글자 크기가 매 프레임 달라지므로 한 크기로 만들어 두고 줄여 그림
            g.Translate(from, y);
            g.Scale(scale, scale);
            g.Text(name, 0f, 0f, NameSize, color);
            g.Restore();
            float next = from + full * scale + Mathf.Lerp(26f, 40f, lit);
            for (int j = 0; j <= i; j++) g.DrawSuit(RoundOf(i).suit, next + j * Mathf.Lerp(24f, 42f, lit), y + 2f, Mathf.Lerp(26f, 46f, lit), color);
            if (_phase != Phase.Choose || t < ReadyAt) continue;
            var level = Levels[i];
            float half = i == 1 || i == 2 ? 70f : 58f;
            AddHit(new Rect(x - 60f, y - half, 660f, half * 2f), () => StartNew(level), -1, i);
        }
    }

    void DrawCancel(PaperCanvas g, float e, float left)
    {
        if (e <= 0f) return;
        const float w = 104f, h = 44f;
        float x = W - left - 136f, y = 26f - (1f - e) * 90f;
        var area = new Rect(x, y, w, h);
        bool over = _phase == Phase.Choose && area.Contains(_mouse);
        g.Round(x + 4f, y + 5f, w, h, 9f, Ink);
        g.Round(x, y, w, h, 9f, over ? Ink : White);
        g.Text(Lang.T("취소"), x + w * 0.5f, y + h * 0.5f, 18f, over ? White : Ink, 0);
        if (_overwrites) g.Text(Lang.T("새 게임을 진행하면 자동 저장 기록을 덮어씁니다."), x - 20f, y + h * 0.5f, 15f, White, 1, false);
        if (_phase == Phase.Choose) AddHit(area, Close);
    }

    /// <summary>총구 화염 (강조 화면 둘째 장에서만): 불꽃 혀</summary>
    static void DrawMuzzle(PaperCanvas g, Vector2 at, float bore, float fire)
    {
        float grow = OutCubic(Mathf.Clamp01((fire - 0.02f) / 0.09f));
        g.Tongues(at.x, at.y, bore * 3.1f * grow, 15, 1.1f, 3f, White);
        g.Tongues(at.x, at.y, bore * 2.4f * grow, 13, 1f, 9f, Red);
        g.Tongues(at.x, at.y, bore * 1.75f * grow, 11, 0.95f, 17f, White);
    }

    void StartNew(Difficulty.Level level)
    {
        Difficulty.Current = level;
        Go(Phase.New);
    }

    /// <summary>총알이 뚫은 큰 A 카드. 고른 탄의 무늬로 뚫린 구멍으로 이미 시작된 컷신이 보이고, 카메라가 그 속으로 들어감</summary>
    static void DrawCardHole(PaperCanvas g, float fire, Suit suit)
    {
        const float cx = W * 0.5f, cy = H * 0.5f;
        float hit = fire - FlashEnd, p = Seg(fire, FlashEnd, FireEnd);
        // 멈춰 있지 않고 나오자마자 다가옴. 화면보다 조금 크게 시작해 빈 둘레가 금방 채워짐
        float zoom = 1.3f * Mathf.Pow(24f / 1.3f, p * p * 0.65f + p * 0.35f);
        g.Cover(Crimson);
        g.AceHole(suit, cx, cy, -0.05f, zoom);
        if (hit < 0.02f) g.Burst(cx, cy, 170f * zoom, 12, 8f, White, 0.55f);
    }

    void DrawLogo(PaperCanvas g, float away)
    {
        g.Save();
        g.Translate(-away * 900f, 0f);
        if (_logo) g.Image(_logo, 28f, 76f, LogoWidth, LogoWidth * _logo.height / _logo.width, White);
        g.Restore();
    }

    void AddHit(Rect area, Action click, int round = -1, int level = -1) => _hits.Add(new Hit { area = area, click = click, round = round, level = level });

    /// <summary>i번째 탄: 자기 줄에 놓여 있거나, 약실로 날아가거나, 탄피처럼 떨어짐</summary>
    void DrawRound(PaperCanvas g, in Pose o, int i, float cx, float cy, float radius)
    {
        bool mine = _picked == i && _phase != Phase.Idle, spent = i == Load && !_canLoad;
        if (mine && o.loaded) return; // 실린더가 그림
        const float h = 64f, length = 286f, rowX = 64f;
        float rowY = 264f + i * 80f, pop = _pop[i], size = 1f + pop * 0.04f, enter = OutQuart(Seg(_clock, 0.05f + i * 0.05f, 0.5f + i * 0.05f));
        float x = rowX - (1f - enter) * 460f - (mine ? o.pull * 26f : o.away * (560f + Mathf.Max(0f, g.View.x - W) * 0.5f)) + pop * 24f;

        if (mine && o.drop >= 0f) // 나가기: 기우뚱하다가 떨어져 한 번 튐
        {
            const float floor = H - 30f, fall = 0.31f;
            float t = o.drop, y, turn;
            if (t < fall)
            {
                float q = t / fall;
                y = Mathf.Lerp(rowY, floor, q * q);
                turn = q * 1.15f;
            }
            else
            {
                float q = t - fall;
                y = floor - Mathf.Max(0f, 300f * q - 1300f * q * q);
                turn = 1.15f + Mathf.Min(q, 0.23f) * 2f;
            }
            float drift = x + Mathf.Min(t, 0.54f) * 230f, near = 1f - Seg(t, 0f, 0.08f);
            if (near > 0f) g.Bullet(drift + 7f * near, y + 9f * near, h, length, turn, 0f, Rounds[i], false, Wine);
            g.Bullet(drift, y, h * Mathf.Lerp(1f, size, near), length * Mathf.Lerp(1f, size, near), turn, 0f, Rounds[i]);
            return;
        }

        float fly = mine ? o.fly : 0f;
        // 그림자는 탄이 줄에서 뜨면 오므라들고 내려앉으면 벌어짐
        float lift = !mine ? 1f : _phase == Phase.Back || _phase == Phase.Shut ? 1f - fly / 0.02f : 1f - Seg(_t, 0f, 0.05f);
        if (!spent && lift > 0f) g.Bullet(x + 7f * lift, rowY + 9f * lift, h * size, length * size, 0f, 0f, Rounds[i], false, Wine);
        if (fly > 0f)
        {
            // 빠질 때는 꽂혀 있던 크기와 자리에서 시작
            DrawFlight(g, fly, x, rowY, HoleAt(cx, cy, radius, 270f + (_phase == Phase.Back ? o.step : 0f)), radius * Chamber * (_phase == Phase.Back || _phase == Phase.Shut ? 2.08f / 1.18f : 2f), Rounds[i]);
            return;
        }
        g.Alpha = spent ? 0.6f : 1f;
        g.Bullet(x, rowY, h * size, length * size, 0f, 0f, Rounds[i], spent);
        g.Alpha = 1f;
        if (_phase == Phase.Idle && enter > 0.95f) AddHit(new Rect(rowX - 14f, rowY - 39f, length + 44f, 78f), () => Pick(i), i);
    }

    /// <summary>둥글게 날아가며 점점 뒤통수만 보이게 돌아감</summary>
    static void DrawFlight(PaperCanvas g, float f, float x, float y, Vector2 target, float hole, in Shell round, bool spent = false)
    {
        float arc = Mathf.Sin(Mathf.Clamp01(f) * Mathf.PI), h = Mathf.LerpUnclamped(64f, hole * 1.18f, f);
        Vector2 At(float u) => new Vector2(Mathf.LerpUnclamped(x, target.x, u), Mathf.LerpUnclamped(y, target.y, u) - Mathf.Sin(Mathf.Clamp01(u) * Mathf.PI) * 46f);
        var now = At(f);
        float turn = Mathf.Clamp01(f);
        g.Bullet(now.x, now.y, h, 286f * (1f + 0.35f * arc), (target.y - y) / 900f * arc, turn * turn, round, spent);
    }

    /// <summary>나가기: 약실이 닫히듯 화면이 동그랗게 좁아지며 꺼짐</summary>
    static void DrawIris(PaperCanvas g, float t)
    {
        float p = InCubic(Seg(t, 0.26f, 0.58f));
        if (p <= 0f) return;
        float r = g.View.magnitude * 0.56f * (1f - p);
        var black = new Color32(0, 0, 0, 255);
        if (r <= 1f) { g.Cover(black); return; }
        g.Ring(W * 0.5f + r / 30f, H * 0.5f + r / 30f, r + 100f, 200f, Wine);
        g.Ring(W * 0.5f, H * 0.5f, r + 6f, 8f, Pink);
        g.Ring(W * 0.5f, H * 0.5f, r + 9f + 900f, 1800f, black);
    }
}
