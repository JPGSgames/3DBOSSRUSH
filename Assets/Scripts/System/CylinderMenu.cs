using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using static PaperCanvas;

/// <summary>
/// 메인메뉴 첫 화면: 화면을 가득 채운 큰 실린더와, 메뉴 이름이 적힌 탄 네 발.
/// 고른 탄이 약실에 꽂히고, 새 게임만 실린더가 닫혀 돌다가 발사되어 총열을 지나 컷신으로 이어집니다.
/// 무엇을 할지는 GameMenu가 아래 콜백으로 정하고, 여기서는 그림 · 움직임 · 소리만 맡습니다.
/// 시간이 멈춘 메뉴에서 움직이므로 모두 unscaledDeltaTime으로 계산합니다. 시간 · 크기 값은 모두 임시 값입니다.
/// </summary>
public class CylinderMenu : MonoBehaviour
{
    public const int NewGame = 0, Load = 1, Settings = 2, Quit = 3;

    enum Phase { Idle, New, Confirm, Quick, Panel, Back, Cancel, Quit }

    /// <summary>발사되는 순간 (섬광에 가려져 있을 때) 새 게임을 시작</summary>
    public Action onNewGame;
    /// <summary>불러오기 · 설정 탄이 꽂히기 시작할 때. 판의 내용을 준비</summary>
    public Action<int> onOpen;
    /// <summary>탄이 다 빠져나와 첫 화면으로 돌아왔을 때</summary>
    public Action onClosed;
    public Action onQuit;
    public Func<bool> needsConfirm;

    /// <summary>불러오기 · 설정 판이 들어온 정도. 0 = 화면 밖, 1 = 제자리</summary>
    public float PanelShare { get; private set; }
    /// <summary>판을 조작할 수 있는 상태</summary>
    public bool PanelOpen => _phase == Phase.Panel;
    /// <summary>메뉴이거나 발사 연출이 컷신 위에 남아 있는 동안</summary>
    public bool Showing { get; private set; }

    // ───────────────────────── 시간 ─────────────────────────
    const float SeatAt = 0.17f, CloseAt = 0.22f, SpinAt = 0.31f, StopAt = 0.98f, FireAt = 1.14f; // 새 게임
    const float QuickSeatAt = 0.13f, QuickEnd = 0.42f;  // 불러오기 · 설정
    const float BackEnd = 0.44f, CancelEnd = 0.24f, QuitEnd = 0.62f;
    const float DiveFrom = 0.1f, DiveTo = 0.58f;        // 발사 뒤 총열을 지나는 동안
    const float FireEnd = 1.4f;                         // 발사 뒤 남은 카드까지 다 사라질 때

    static readonly Shell[] Rounds =
    {
        new Shell { name = "새 게임", suit = Suit.Spade },
        new Shell { name = "불러오기", suit = Suit.Heart, red = true },
        new Shell { name = "설정", suit = Suit.Club },
        new Shell { name = "나가기", suit = Suit.Diamond, red = true },
    };
    static readonly Difficulty.Level[] Levels = { Difficulty.Level.Easy, Difficulty.Level.Normal, Difficulty.Level.Hard, Difficulty.Level.VeryHard };
    static readonly float[] LevelWidths = { 1f, 1f, 1f, 1.45f };

    static readonly Color32[] WhitePink = { White, Pink }, PinkWhite = { Pink, White }, WhiteHotPink = { White, Hot, Pink };
    static readonly Color32[] WhitePinkHot = { White, Pink, Hot }, WhitePinkWhite = { White, Pink, White };
    static readonly Color32[] SparkColors = { White, White, Pink, Hot }, SpinColors = { Pink, White, Hot, Crimson };
    static readonly Color32[] FlightColors = { White, Pink, Ink, White, Wine }, RollColors = { White, Wine, Ink };
    static readonly Color32 DimText = new Color32(255, 227, 235, 255), CardMute = new Color32(227, 213, 218, 255), CardSub = new Color32(122, 102, 109, 255);

    struct Hit { public Rect area; public Action click; public int round; }

    /// <summary>지금 순간의 움직임 값</summary>
    struct Pose
    {
        public float fly, pull, seat, close, spin, spinSpeed, fire, slide, panel, drop, confirm, step, away, zoom, kick;
        public bool loaded; // 고른 탄이 약실에 들어가 있음
    }

    Phase _phase;
    float _t, _clock, _trauma, _flashHold;
    int _picked, _hover = -1, _event;
    bool _asked, _skipRequested, _canLoad;
    readonly float[] _pop = new float[4], _popSpeed = new float[4], _raise = new float[4];
    float _angle, _angleSpeed, _angleTo;
    readonly List<Hit> _hits = new List<Hit>();
    Vector2 _mouse;

    PaperCanvas _canvas;
    PaperCanvas Canvas => _canvas ??= new PaperCanvas();

    AudioClip _start, _bullet, _end, _shot;
    readonly AudioSource[] _voices = new AudioSource[5];
    int _voice;

    // ───────────────────────── 켜고 끄기 ─────────────────────────

    void Awake()
    {
        _start = Resources.Load<AudioClip>("Sounds/ReloadStart");
        _bullet = Resources.Load<AudioClip>("Sounds/ReloadBullet");
        _end = Resources.Load<AudioClip>("Sounds/ReloadEnd");
        _shot = Resources.Load<AudioClip>("Sounds/RevolverShot");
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
        _clock = _trauma = 0f;
        _hover = -1;
        _canLoad = SaveSystem.HasAny;
        for (int i = 0; i < 4; i++)
        {
            _pop[i] = _popSpeed[i] = 0f;
            _raise[i] = Difficulty.Current == Levels[i] ? 1f : 0f;
        }
        Go(Phase.Idle);
    }

    /// <summary>첫 화면을 바로 끔 (저장한 게임을 불러왔을 때)</summary>
    public void Hide()
    {
        Showing = false;
        PanelShare = 0f;
        _hits.Clear();
    }

    /// <summary>판을 닫고 탄을 다시 빼냄. 확인 카드에서는 취소</summary>
    public void Close()
    {
        if (_phase == Phase.Panel) Go(Phase.Back);
        else if (_phase == Phase.Confirm) Go(Phase.Cancel);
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
        if (phase == Phase.Idle) _asked = false;
    }

    // ───────────────────────── 매 프레임 ─────────────────────────

    void Update()
    {
        if (!Showing) return;
        var mouse = Mouse.current;
        _mouse = mouse != null ? Canvas.FromScreen(mouse.position.ReadValue()) : new Vector2(-1f, -1f);
        if (Locked) _mouse = new Vector2(-1f, -1f);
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
            if (_t > CloseAt && _t < FireAt) _skipRequested = true; // 회전을 건너뛰고 바로 발사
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
        if (i == NewGame) Go(Phase.New);
        else if (i == Quit) Go(Phase.Quit);
        else
        {
            onOpen?.Invoke(i);
            Go(Phase.Quick);
        }
    }

    void Step(float dt)
    {
        _clock += dt;
        float before = _t;
        _t += dt;
        if (_skipRequested)
        {
            _skipRequested = false;
            _t = FireAt;
            _event = Mathf.Max(_event, 4);
        }
        if (_phase == Phase.New && !_asked && before < CloseAt && _t >= CloseAt && needsConfirm != null && needsConfirm())
        {
            RunEvents(); // 탄이 꽂히는 소리는 카드가 뜨기 전에
            Go(Phase.Confirm);
            _asked = true;
        }
        RunEvents();

        switch (_phase)
        {
            case Phase.New when _t >= FireAt + FireEnd: Hide(); return;
            case Phase.Quick when _t >= QuickEnd: Go(Phase.Panel); break;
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

        int steps = Mathf.Max(1, Mathf.CeilToInt(dt / 0.004f));
        float q = dt / steps;
        for (int s = 0; s < steps; s++)
        {
            for (int i = 0; i < 4; i++)
            {
                bool up = hover == i || (_picked == i && (_phase == Phase.New || _phase == Phase.Quick || _phase == Phase.Confirm));
                _popSpeed[i] += (((up ? 1f : 0f) - _pop[i]) * 620f - _popSpeed[i] * 26f) * q;
                _pop[i] += _popSpeed[i] * q;
                _raise[i] += ((Difficulty.Current == Levels[i] ? 1f : 0f) - _raise[i]) * Mathf.Min(1f, q * 18f);
            }
            _angleSpeed += ((_angleTo - _angle) * 700f - _angleSpeed * 30f) * q;
            _angle += _angleSpeed * q;
        }
        _trauma = Mathf.Max(0f, _trauma - dt * 2.4f);
    }

    // 소리와 흔들림. 소리마다 앞부분을 건너뛰어 "딸깍"이 닿는 순간에 맞음
    void RunEvents()
    {
        switch (_phase)
        {
            case Phase.New:
                if (Due(0, SeatAt)) { Shake(0.55f); Play(_bullet, 0.17f); }
                if (Due(1, CloseAt)) Play(_end, 0.535f, 0.8f);
                if (Due(2, CloseAt + 0.1f)) Shake(0.4f);
                if (Due(3, StopAt)) { Shake(0.3f); Play(_start, 0.2f, 0.9f); }
                if (Due(4, FireAt))
                {
                    Shake(1f);
                    foreach (var voice in _voices) voice.Stop();
                    Play(_shot, 0.02f);
                }
                // 섬광이 화면을 덮은 다음 프레임에 장면을 바꿈
                if (Due(5, FireAt + 0.016f)) onNewGame?.Invoke();
                break;
            case Phase.Quick:
                if (Due(0, QuickSeatAt)) { Shake(0.5f); Play(_bullet, 0.17f); }
                if (Due(1, QuickSeatAt + 0.05f)) Play(_start, 0.15f);
                if (Due(2, 0.24f)) Shake(0.3f);
                break;
            case Phase.Back:
                if (Due(0, 0.2f)) Play(_start, 0.19f, 0.7f);
                break;
            case Phase.Cancel:
                if (Due(0, 0.02f)) Play(_start, 0.19f, 0.7f);
                break;
            case Phase.Quit:
                if (Due(0, 0.31f)) { Shake(0.25f); Play(_bullet, 0.17f, 0.5f); }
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
        var o = new Pose { seat = -1f, fire = -1f, drop = -1f };
        float t = _t;
        switch (_phase)
        {
            case Phase.New:
            case Phase.Confirm:
            {
                bool confirm = _phase == Phase.Confirm;
                float tt = confirm ? CloseAt : t;
                o.pull = Mathf.Sin(Mathf.PI * Seg(tt, 0f, 0.12f));
                o.fly = InCubic(Seg(tt, 0.05f, SeatAt));
                o.seat = confirm ? t + 0.05f : tt - SeatAt;
                o.close = tt <= CloseAt ? 0f : OutBack(Seg(tt, CloseAt, CloseAt + 0.14f), 1.4f);
                float s = Seg(tt, SpinAt, StopAt), w = tt - StopAt;
                o.spin = OutCubic(s);
                o.spinSpeed = tt > SpinAt && tt < StopAt ? Mathf.Pow(1f - s, 1.3f) : 0f;
                if (w > 0f) o.step = -5f * Mathf.Exp(-w * 26f) * Mathf.Cos(w * 60f);
                o.fire = tt - FireAt;
                o.away = _asked ? (confirm ? OutCubic(Seg(t, 0f, 0.2f)) : 1f) : InCubic(Seg(tt, CloseAt, CloseAt + 0.25f));
                o.zoom = Mathf.Pow(Seg(tt, StopAt, FireAt), 2f);
                if (confirm) o.confirm = OutBack(Mathf.Clamp01(t / 0.16f), 1.5f);
                break;
            }
            case Phase.Quick:
            case Phase.Panel:
            {
                float tt = _phase == Phase.Panel ? QuickEnd : t;
                o.pull = Mathf.Sin(Mathf.PI * Seg(tt, 0f, 0.07f)) * 0.6f;
                o.fly = InCubic(Seg(tt, 0.03f, QuickSeatAt));
                o.seat = tt - QuickSeatAt;
                o.step = tt < QuickSeatAt + 0.03f ? 0f : 60f * OutBack(Seg(tt, QuickSeatAt + 0.03f, 0.26f), 2.4f);
                o.slide = o.away = InCubic(Seg(tt, 0.24f, QuickEnd));
                o.panel = OutQuart(Seg(tt, 0.27f, QuickEnd));
                break;
            }
            case Phase.Back:
                o.panel = 1f - InCubic(Seg(t, 0f, 0.14f));
                o.slide = o.away = 1f - OutCubic(Seg(t, 0.06f, 0.22f));
                o.fly = 1f - OutBack(Seg(t, 0.2f, 0.42f), 1.6f);
                o.step = 60f * (1f - OutCubic(Seg(t, 0.1f, 0.24f)));
                break;
            case Phase.Cancel:
                o.fly = 1f - OutBack(Seg(t, 0f, 0.22f), 1.6f);
                o.away = 1f - OutCubic(Seg(t, 0f, 0.22f));
                break;
            case Phase.Quit:
                o.drop = t;
                break;
        }
        if (o.seat >= 0f && o.seat < 0.25f) o.kick = Mathf.Exp(-o.seat * 17f);
        o.loaded = _phase != Phase.Idle && o.fly >= 1f;
        return o;
    }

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
        if (o.fire >= 0f) DrawCards(g, o.fire);
    }

    Vector2 _muzzle; // 발사한 약실이 화면에 보이는 자리

    void DrawCylinderScene(PaperCanvas g, in Pose o)
    {
        float fire = o.fire, enter = OutBack(Seg(_clock, 0f, 0.5f), 1.1f), roll = o.slide * 140f, spin = o.spin * 1080f;
        float off = 1f - o.close, cx = 878f + 18f * off + o.slide * 1250f + o.kick * 16f, cy = 372f + 14f * off;
        float radius = 478f * (0.93f + 0.07f * Mathf.Min(o.close, 1.1f)) * (1f - o.kick * 0.02f), bore = radius * Chamber;
        float angle = _angle + 30f + o.step + spin + roll - (1f - enter) * 120f;
        var loaded = HoleAt(cx, cy, radius, 270f + o.step + spin + roll);

        // 발사하면 카메라가 잠깐 버티다가 약실을 지나 총열 속으로 빨려 들어감
        float dive = fire >= 0f ? Seg(fire, DiveFrom, DiveTo) : 0f;
        float depth = fire >= 0f
            ? (BarrelEnd - 0.07f) * (0.35f * dive + 0.65f * dive * dive * dive) - 0.05f * Mathf.Sin(Mathf.PI * Seg(fire, 0.03f, 0.12f))
            : 0f;
        bool past = depth > 0.93f;
        float centring = Mathf.Clamp01(depth * 1.5f);
        _muzzle = new Vector2(Mathf.Lerp(loaded.x, W * 0.5f, centring), Mathf.Lerp(loaded.y, H * 0.5f, centring));
        float zoom = (1f + 0.035f * o.zoom) / Mathf.Max(0.05f, 1f - depth);

        if (dive < 1f)
        {
            if (!past)
            {
                g.Save();
                g.Translate(_muzzle.x, _muzzle.y);
                if (fire > 0f) g.Rotate(-0.5f * Mathf.Clamp01(depth));
                g.Scale(zoom, zoom);
                g.Translate(-loaded.x, -loaded.y);
                DrawCylinder(g, o, cx, cy, radius, angle, loaded);
                g.Restore();
                int flash = Flash(fire);
                if (flash > 0) g.Focus(_muzzle.x, _muzzle.y, bore * (flash == 1 ? 1.9f : 2.6f), 46, 1f, flash == 1 ? Ink : White, flash * 13);
            }
            if (fire >= 0.05f)
                g.Barrel(_muzzle.x, _muzzle.y, bore * 1.035f, depth, past ? 2400f : bore * zoom * Mathf.Clamp01((fire - 0.05f) / 0.05f), Boil);
        }
        if (fire >= 0f) return;

        DrawLeftSide(g, o);
        for (int i = 0; i < 4; i++) DrawRound(g, o, i, cx, cy, radius);
        if (_phase == Phase.Idle)
            for (int i = 0; i < 4; i++)
                if (_pop[i] > 0.25f) // 튀어나온 탄 끝의 짧은 선
                {
                    float x = 64f + 24f * _pop[i] + 286f * 1.04f + 14f, y = 264f + i * 80f;
                    for (int j = -1; j < 2; j++)
                    {
                        float a = j * 0.42f + (Rnd(Boil + j + i * 5) - 0.5f) * 0.08f, l = (j != 0 ? 17f : 25f) * _pop[i];
                        g.Line(x + Mathf.Cos(a) * 6f, y + j * 15f, x + Mathf.Cos(a) * (6f + l), y + j * 15f + Mathf.Sin(a) * (6f + l), 7f, White, Boil + j);
                    }
                }
        DrawSeatEffects(g, o, cx, cy, radius, bore * 2f);

        if (o.slide > 0f && o.slide < 1f && _phase == Phase.Quick)
            for (int i = 0; i < 9; i++) // 옆으로 굴러 나가며 남기는 줄
            {
                float y = 40f + i * 80f + 30f * Rnd(i), x = cx - radius * 0.8f;
                g.Line(x - 620f * o.slide * (0.5f + Rnd(i + 3)), y, x, y, 8f + 16f * Rnd(i + 7), RollColors[i % 3], i);
            }
        DrawConfirm(g, o.confirm);
        if (o.drop >= 0f) DrawDropMarks(g, o.drop);
    }

    /// <summary>발사 직후의 강조 화면: 1 = 흰 바탕에 검정, 2 = 검은 바탕에 빨강. 각각 두 프레임쯤</summary>
    static int Flash(float fire) => fire < 0f ? 0 : fire < 0.034f ? 1 : fire < 0.068f ? 2 : 0;

    void DrawCylinder(PaperCanvas g, in Pose o, float cx, float cy, float radius, float angle, Vector2 loaded)
    {
        float fire = o.fire, bore = radius * Chamber;
        int flash = Flash(fire);
        Color32 back = flash == 1 ? White : flash == 2 ? Ink : Crimson, shadow = flash == 1 ? White : flash == 2 ? Ink : Wine;
        Color32 body = flash == 2 ? Red : Ink, inside = flash != 0 ? back : Hollow, wall = flash != 0 ? back : Deep, lip = flash != 0 ? Ink : Pink;

        g.Cover(back);
        if (flash == 0 && fire < 0f) g.Focus(loaded.x, loaded.y, radius * 0.62f, 44, o.zoom, Deep, Boil * 7);
        g.CylinderDisc(cx - 16f, cy + 18f, radius, angle, shadow);
        g.CylinderDisc(cx, cy, radius, angle, body);
        if (fire >= 0f) g.Cracks(loaded.x, loaded.y, bore, radius * 1.05f, OutCubic(Mathf.Clamp01(fire / 0.07f)), flash != 0 ? back : Hot, 5f);
        for (int i = 0; i < 6; i++)
        {
            var hole = HoleAt(cx, cy, radius, angle + i * 60f);
            g.Bore(hole.x, hole.y, bore, inside, wall, lip);
        }
        g.Ratchet(cx, cy, radius, angle, flash == 1 ? White : flash == 2 ? Ink : Crimson, flash != 0 ? body : White);

        if (o.spinSpeed > 0.03f)
            for (int i = 0; i < 13; i++) // 도는 쪽으로 끌리는 붓 자국
            {
                float a = angle * (1f + 0.06f * Rnd(i)) * Mathf.Deg2Rad + Rnd(i + 9) * Mathf.PI * 2f, l = (0.35f + 1.15f * Rnd(i + 20)) * o.spinSpeed;
                g.ArcLine(cx, cy, radius * (0.31f + 0.66f * Rnd(i + 3)), a - l, a, radius * (0.014f + 0.034f * Rnd(i + 31)) * (0.35f + 0.65f * o.spinSpeed), SpinColors[i % 4], i + Boil);
            }
        if (o.loaded && fire < 0f) g.CaseHead(loaded.x, loaded.y, bore * (1.04f + o.kick * 0.16f), 1f, Rounds[_picked]);
        if (_phase == Phase.New) g.Ticks(loaded.x, loaded.y, bore * 1.15f, bore * 1.75f, 12, Seg(_t - StopAt, 0f, 0.2f), 11f, WhitePink, 31f);

        if (fire < 0.034f) return;
        // 총구 화염: 바깥부터 연기 → 불꽃 혀 → 충격 고리 → 불티
        float grow = OutCubic(Mathf.Clamp01((fire - 0.02f) / 0.09f)), thin = 1f - Seg(fire, 0.1f, 0.3f);
        if (flash != 2)
        {
            float s = OutCubic(Seg(fire, 0.05f, 0.4f));
            for (int i = 0; i < 11; i++)
            {
                float a = Mathf.PI * 2f * (i + Rnd(i)) / 11f;
                g.Puff(loaded.x + Mathf.Cos(a) * bore * (1f + 1.9f * s), loaded.y + Mathf.Sin(a) * bore * (1f + 1.9f * s),
                    bore * (0.35f + 0.35f * Rnd(i + 6)) * Mathf.Sin(Mathf.PI * Mathf.Clamp01(0.25f + s * 0.75f)), i * 2.1f, i % 3 != 0 ? Wine : Deep);
            }
        }
        g.Tongues(loaded.x, loaded.y, bore * 3.1f * grow, 15, thin * 1.1f, 3f, flash == 2 ? White : Hot);
        g.Tongues(loaded.x, loaded.y, bore * 2.4f * grow, 13, thin, 9f, flash == 2 ? Red : Pink);
        g.Tongues(loaded.x, loaded.y, bore * 1.75f * grow, 11, thin * 0.95f, 17f, White);
        g.Shock(loaded.x, loaded.y, bore * 1.2f, radius * 1.25f, Seg(fire, 0.04f, 0.34f), 46f, WhitePinkWhite, 7f);
        g.Sparks(loaded.x, loaded.y, fire - 0.03f, 30, 11f, 2500f, 0.34f, SparkColors, 300f);
    }

    /// <summary>총열을 빠져나오며 같이 쏟아지는 카드. 컷신이 시작된 화면 위에 남아 흩어짐</summary>
    void DrawCards(PaperCanvas g, float fire)
    {
        if (fire < 0.03f) return;
        float outside = fire - DiveTo;
        if (outside > 0f && outside < 0.5f)
        {
            g.Ticks(W * 0.5f, H * 0.5f, 330f, 1000f, 26, Seg(outside, -0.02f, 0.26f), 24f, WhitePinkHot, 51f);
            g.Shock(W * 0.5f, H * 0.5f, 420f, 980f, Seg(outside, -0.03f, 0.3f), 60f, PinkWhite, 57f);
        }
        g.Cards(_muzzle.x, _muzzle.y, fire - 0.03f, 9, 3f);
        g.Cards(W * 0.5f, H * 0.5f, outside + 0.06f, 6, 40f, 230f, 1.6f);
    }

    void DrawLeftSide(PaperCanvas g, in Pose o)
    {
        g.Save();
        g.Translate(-o.away * 700f, 0f);
        g.Word("3D BOSS", 52f, 44f, 62f, White, Ink, 1f);
        g.Word("RUSH", 52f, 118f, 62f, White, Ink, 9f);
        g.Text("난이도", 52f, 612f, 14f, White);

        const float y = 634f, h = 38f, gap = 8f;
        float unit = (330f - gap * 3f) / 4.45f, x = 52f;
        for (int i = 0; i < Levels.Length; i++)
        {
            float w = unit * LevelWidths[i];
            bool on = Difficulty.Current == Levels[i];
            g.Save();
            g.Translate(x + w * 0.5f, y - _raise[i] * 7f + h * 0.5f);
            g.Rotate(_raise[i] * -2.2f * Mathf.Deg2Rad);
            g.Round(-w * 0.5f, -h * 0.5f, w, h, 6f, on ? White : Wine);
            g.Text(Difficulty.Name(Levels[i]), 0f, 0f, 15f, on ? Ink : DimText, 0);
            g.Restore();
            if (_phase == Phase.Idle)
            {
                var level = Levels[i];
                AddHit(new Rect(x, y - 8f, w, h + 12f), () =>
                {
                    Difficulty.Current = level;
                    Play(_start, 0.03f, 0.5f, 1.3f, 0.08f);
                });
            }
            x += w + gap;
        }
        g.Restore();
    }

    void AddHit(Rect area, Action click, int round = -1) => _hits.Add(new Hit { area = area, click = click, round = round });

    /// <summary>i번째 탄: 자기 줄에 놓여 있거나, 약실로 날아가거나, 탄피처럼 떨어짐</summary>
    void DrawRound(PaperCanvas g, in Pose o, int i, float cx, float cy, float radius)
    {
        bool mine = _picked == i && _phase != Phase.Idle, spent = i == Load && !_canLoad;
        if (mine && o.loaded) return; // 실린더가 그림
        const float h = 64f, length = 286f, rowX = 64f;
        float rowY = 264f + i * 80f, pop = _pop[i], size = 1f + pop * 0.04f, enter = OutQuart(Seg(_clock, 0.05f + i * 0.05f, 0.5f + i * 0.05f));
        float x = rowX - (1f - enter) * 460f - (mine ? o.pull * 26f : o.away * 560f) + pop * 24f;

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
            g.Bullet(x + Mathf.Min(t, 0.54f) * 230f, y, h, length, turn, 0f, Rounds[i]);
            return;
        }

        float fly = mine ? o.fly : 0f;
        if (fly != 0f)
        {
            DrawFlight(g, fly, x, rowY, HoleAt(cx, cy, radius, 270f), radius * Chamber * 2f, Rounds[i]);
            return;
        }
        if (_phase == Phase.Idle && !spent) g.Bullet(x + 7f, rowY + 9f, h * size, length * size, 0f, 0f, Rounds[i], false, Wine);
        g.Alpha = spent ? 0.6f : 1f;
        g.Bullet(x, rowY, h * size, length * size, 0f, 0f, Rounds[i], spent);
        g.Alpha = 1f;
        if (_phase == Phase.Idle && enter > 0.95f) AddHit(new Rect(rowX - 14f, rowY - 39f, length + 44f, 78f), () => Pick(i), i);
    }

    /// <summary>둥글게 날아가며 점점 뒤통수만 보이게 돌아감</summary>
    static void DrawFlight(PaperCanvas g, float f, float x, float y, Vector2 target, float hole, in Shell round)
    {
        float arc = Mathf.Sin(Mathf.Clamp01(f) * Mathf.PI), h = Mathf.LerpUnclamped(64f, hole * 1.18f, f);
        Vector2 At(float u) => new Vector2(Mathf.LerpUnclamped(x, target.x, u), Mathf.LerpUnclamped(y, target.y, u) - Mathf.Sin(Mathf.Clamp01(u) * Mathf.PI) * 46f);
        var now = At(f);
        if (f > 0.05f)
            for (int j = 0; j < 7; j++)
            {
                float w = h * 0.42f * (j - 3) / 3f;
                var tail = At(Mathf.Max(0f, f - 0.35f - 0.45f * Rnd(j + 5)));
                g.Line(tail.x, tail.y + w * 0.55f, now.x, now.y + w, 5f + 13f * Rnd(j + 12), FlightColors[j % 5], j);
            }
        float turn = Mathf.Clamp01(f);
        g.Bullet(now.x, now.y, h, 286f * (1f + 0.35f * arc), (target.y - y) / 900f * arc, turn * turn, round);
    }

    /// <summary>탄이 꽂히는 순간: 별 섬광, 끊어진 고리, 튀는 선과 종이 조각, 실린더 테두리의 떨림선</summary>
    void DrawSeatEffects(PaperCanvas g, in Pose o, float cx, float cy, float radius, float hole)
    {
        float t = o.slide < 0.3f ? o.seat : -1f;
        if (t < 0f || t >= 0.5f) return;
        var at = HoleAt(cx, cy, radius, 270f);
        if (t < 0.05f) g.Burst(at.x, at.y, hole * (0.85f + t * 5f), 9, 4f, White, 0.5f);
        g.Shock(at.x, at.y, hole * 0.5f, hole * 1.5f, Seg(t, 0.01f, 0.24f), 26f, WhitePink, 3f);
        g.Ticks(at.x, at.y, hole * 0.62f, hole * 1.35f, 16, Seg(t, 0f, 0.2f), 15f, WhiteHotPink, 8f);
        g.Chips(at.x, at.y, t, 16, 3f, WhiteHotPink, 860f);
        float p = Seg(t, 0.02f, 0.2f);
        if (p <= 0f || p >= 1f) return;
        for (int j = 0; j < 3; j++)
            for (int s = -1; s <= 1; s += 2)
                g.ArcLine(cx, cy, radius * (1.035f + 0.035f * j + 0.03f * p), Mathf.PI + s * (0.16f + 0.05f * j), Mathf.PI + s * (0.42f - 0.04f * j), 9f * (1f - p), White, j);
    }

    /// <summary>새 게임 확인 카드. 탄은 이미 약실에 들어 있고 이 카드가 방아쇠</summary>
    void DrawConfirm(PaperCanvas g, float p)
    {
        if (p <= 0f) return;
        const float x = 290f, y = 420f, w = 400f, h = 184f;
        g.Save();
        g.Translate(x, y);
        g.Rotate((1f - p) * 0.3f);
        g.Scale(p, p);
        g.Round(-w * 0.5f + 10f, -h * 0.5f + 12f, w, h, 16f, Ink);
        g.Round(-w * 0.5f, -h * 0.5f, w, h, 16f, White);
        g.DrawSuit(Suit.Spade, -w * 0.5f + 34f, -h * 0.5f + 38f, 30f, Ink);
        g.Text("새 게임을 진행하면", -w * 0.5f + 62f, -h * 0.5f + 38f, 19f, Ink);
        g.Text("자동 저장 기록을 덮어씁니다.", -w * 0.5f + 62f, -h * 0.5f + 66f, 19f, Ink);
        ConfirmButton(g, "취소", -w * 0.5f + 24f, 112f, false, Close);
        ConfirmButton(g, "새 게임 시작", -w * 0.5f + 148f, 228f, true, () =>
        {
            Go(Phase.New);
            _t = CloseAt;
            _event = 1; // 탄은 이미 꽂혔으니 닫히는 것부터
        });
        g.Restore();

        void ConfirmButton(PaperCanvas canvas, string text, float left, float width, bool main, Action click)
        {
            const float top = h * 0.5f - 68f, height = 48f;
            var area = new Rect(x + left, y + top, width, height);
            bool over = area.Contains(_mouse);
            canvas.Round(left, top, width, height, 8f, main ? (over ? Red : Hot) : over ? CardSub : CardMute);
            canvas.Text(text, left + width * 0.5f, top + height * 0.5f, 19f, main || over ? White : Ink, 0);
            if (_phase == Phase.Confirm) AddHit(area, click);
        }
    }

    /// <summary>나가기: 떨어지는 탄의 줄과 바닥에 닿을 때의 튐</summary>
    static void DrawDropMarks(PaperCanvas g, float t)
    {
        const float fall = 0.31f;
        if (t < fall)
            for (int j = 0; j < 3; j++)
            {
                float y = Mathf.Lerp(504f, H - 30f, t / fall * (t / fall));
                g.Line(96f + j * 70f + t * 160f, y - 150f * t / fall - 40f * j * t, 96f + j * 70f + t * 200f, y - 30f, 9f, White, j);
            }
        g.Ticks(140f, H - 18f, 20f, 150f, 9, Seg(t, fall, 0.5f), 14f, WhitePink, 5f, Mathf.PI, Mathf.PI);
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
