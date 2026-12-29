using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using static PaperCanvas;

/// <summary>
/// 보스를 잡았을 때와 C가 쓰러졌을 때의 결과 연출 · 통계 화면 (시안 build/card-scenes의 C "카드를 쏜다", 의도 docs/intent/card-scenes.md).
/// 승리: 2D 리볼버가 왼쪽 아래에서 한 바퀴 돌며 들어와 조준하고, 쏘면 보스 K♠ 카드가 두 동강 남 → 진홍 판 위에 통계와 등급.
/// 패배: 쓰러지는 동안 소리가 먹먹해지며 작아지고, C의 하트 카드가 들어와 비워진 뒤 비스듬히 잘려 위쪽 반이 미끄러짐 → 검은 판 위에 통계.
/// 화면은 연출을 시작하는 프레임에 한 번 찍어 두고(HUD 없이) 그 그림을 어둡게 하거나 바래게 해서 바탕으로 씀.
/// 무엇을 할지는 GameMenu가 onRetry · onMenu로 정함. 시간 · 크기 값은 모두 임시 값입니다.
/// </summary>
public class ResultScreen : MonoBehaviour
{
    enum Phase { None, Lead, Win, Lose }

    public Action onRetry, onMenu;

    /// <summary>결과 화면이 열려 있음 (승리 · 패배 연출과 통계)</summary>
    public bool Open => _phase == Phase.Win || _phase == Phase.Lose;
    /// <summary>쓰러지는 동안의 앞 연출(소리 먹먹 · 가장자리 어두워짐)을 시작했음</summary>
    public bool Leading => _phase == Phase.Lead;

    // ───────────────────────── 시간 (초) ─────────────────────────
    // 승리: 0 = 보스가 다 쓰러지고 잠깐 쉰 뒤
    const float WCock = 0.52f, WFire = 0.68f, WRows = 1.08f, WGrade = 1.47f, WReady = 1.64f;
    // 패배: 0 = 쓰러지는 동작이 끝났을 때
    const float LDrain = 0.24f, LCut = 0.58f, LRows = 0.84f, LLabel = 0.9f, LReady = 1.4f;
    const float MuffleTime = 1.7f, FadeTime = 2.7f;   // 쓰러진 순간부터 먹먹해지는 데 · 작아지는 데 걸리는 시간
    const float SkipAfter = 0.4f;                     // 보스를 잡으며 누르던 클릭에 연출이 바로 넘어가지 않게

    // ───────────────────────── 리볼버 그림 (원본 1700×1300 그림의 좌표) ─────────────────────────
    const float GunScale = 0.36f;
    static readonly Vector2 GunRest = new Vector2(300f, H * 0.5f + 300f * GunScale); // 총구가 화면 가운데 높이에 오는 자리
    const float MuzzleX = 598.8f;                                                    // 그때 총구의 가로 자리
    static readonly Vector2 Guard = new Vector2(-180f * GunScale, 90f * GunScale);   // 총 가운데에서 본 방아쇠울 (손가락을 걸고 도는 축)
    static readonly Vector2 GunCentre = new Vector2(850f, 650f);
    static readonly Rect BodyAt = new Rect(14f, 193f, 1671f, 1089f), HammerAt = new Rect(400f, 330f, 200f, 170f), TriggerAt = new Rect(604f, 606f, 142f, 214f);
    static readonly Vector2 HammerPivot = new Vector2(563f, 498f), TriggerPivot = new Vector2(653f, 618f);
    static readonly Rect CylinderAt = new Rect(588f, 303f, 332f, 296f);

    static readonly Color32 CylShade = new Color32(240, 108, 148, 255), Lead = new Color32(30, 6, 14, 255);
    static readonly Color32 SpadeDim = new Color32(192, 51, 92, 255), HeartDim = new Color32(26, 16, 20, 255);
    static readonly Color32 WinSub = new Color32(255, 217, 227, 255), WinLine = new Color32(169, 48, 86, 255);
    static readonly Color32 LoseSub = new Color32(185, 164, 172, 255), LoseLine = new Color32(51, 38, 44, 255);
    static readonly Color32 ButtonHover = new Color32(82, 62, 71, 255), PaperHover = new Color32(255, 204, 218, 255);
    static readonly Color32[] SparkColors = { White, Pink, Ink }, ChipColors = { White, Ink, Pink }, TickColors = { White, Ink };

    struct Gun { public float x, y, rot, cock, pull, cyl; }
    struct Hit { public Rect area; public Action click; }
    struct Row { public string label, value, sub; }

    Phase _phase;
    float _t, _lead, _leadLength, _muffleClock, _clock, _trauma;
    char _grade;
    string _bossName = "";
    Row[] _rows = Array.Empty<Row>();
    readonly List<(float at, Action act)> _events = new List<(float, Action)>();
    int _event;
    readonly List<Hit> _hits = new List<Hit>();
    Vector2 _mouse;

    PaperCanvas _canvas;
    PaperCanvas Canvas => _canvas ??= new PaperCanvas();
    Texture2D _shot;                 // 연출을 시작할 때 찍어 둔 게임 화면
    bool _shotReady;
    Texture2D _body, _hammer, _trigger, _bossCard, _heartCard, _heartEmpty;
    ListenerMuffle _muffle;

    // 승리: 총 돌리기 · 카드 날아듦 · 공이치기 · 총소리 · 카드 갈라짐 · 등급 도장 / 패배: 하트 날아듦 · 비워짐 · 잘림 · "패배"
    AudioClip _twirlClip, _inClip, _cockClip, _shotClip, _splitClip, _stampClip, _heartClip, _drainClip, _cutClip, _labelClip;
    readonly AudioClip[] _dealClips = new AudioClip[5];   // 기록 한 줄에 카드 한 장
    readonly AudioSource[] _voices = new AudioSource[10]; // 뒤 소리가 앞 소리의 여운을 끊지 않을 만큼
    int _voice;

    // ───────────────────────── 켜고 끄기 ─────────────────────────

    void Awake()
    {
        _body = Resources.Load<Texture2D>("Result/RevolverBody");
        _hammer = Resources.Load<Texture2D>("Result/RevolverHammer");
        _trigger = Resources.Load<Texture2D>("Result/RevolverTrigger");
        _bossCard = Resources.Load<Texture2D>("Result/CardBoss");
        _heartCard = Resources.Load<Texture2D>("Result/CardHeart");
        _heartEmpty = Resources.Load<Texture2D>("Result/CardHeartEmpty");
        _shotClip = Resources.Load<AudioClip>("Sounds/Combat/Gun_Shot_1");
        _twirlClip = Card("Twirl");
        _inClip = Card("In");
        _cockClip = Card("Cock");
        _splitClip = Card("Split");
        _stampClip = Card("Stamp");
        _heartClip = Card("Heart");
        _drainClip = Card("Drain");
        _cutClip = Card("Cut");
        _labelClip = Card("Label");
        for (int i = 0; i < _dealClips.Length; i++) _dealClips[i] = Card("Deal", i + 1);
        static AudioClip Card(string name, int take = 1) => Resources.Load<AudioClip>($"Sounds/Cards/Card_{name}_{take}");
        for (int i = 0; i < _voices.Length; i++)
        {
            _voices[i] = gameObject.AddComponent<AudioSource>();
            _voices[i].playOnAwake = false;
            _voices[i].spatialBlend = 0f;
            _voices[i].bypassListenerEffects = true; // 게임 소리가 먹먹해져도 이 소리는 또렷하게
        }
    }

    void OnDestroy()
    {
        _canvas?.Dispose();
        if (_shot) Destroy(_shot);
    }

    /// <summary>C가 쓰러지기 시작함: 소리가 먹먹해지고 화면 가장자리가 어두워지기 시작. length = 쓰러지는 동작의 길이</summary>
    public void BeginLead(float length)
    {
        if (_phase != Phase.None) return;
        _phase = Phase.Lead;
        _lead = _muffleClock = 0f;
        _leadLength = Mathf.Max(0.1f, length);
        _muffle = ListenerMuffle.Find();
    }

    /// <summary>결과 연출을 시작. 이 프레임 끝의 화면을 찍어 바탕으로 씀</summary>
    public void Play(bool win)
    {
        if (_phase != Phase.Lead) _muffleClock = 0f;
        _phase = win ? Phase.Win : Phase.Lose;
        _t = _clock = _trauma = 0f;
        _event = 0;
        _muffle ??= ListenerMuffle.Find();
        _grade = RunStats.Grade;
        _bossName = BossTarget.All.Count > 0 ? BossTarget.All[0].bossName : "";
        _rows = new[]
        {
            new Row { label = Lang.T("걸린 시간"), value = RunStats.TimeText },
            new Row { label = Lang.T("명중률"), value = $"{Mathf.RoundToInt(RunStats.Accuracy * 100f)}%", sub = $"{RunStats.ShownHits} / {RunStats.Shots}" },
            new Row { label = Lang.T("헤드샷"), value = RunStats.Headshots.ToString() },
            new Row { label = Lang.T("받은 피해"), value = RunStats.DamageTaken.ToString() },
            new Row { label = Lang.T("난이도"), value = Difficulty.Name(Difficulty.Current) },
        };
        BuildEvents(win);
        _shotReady = false;
        StartCoroutine(Capture());
    }

    /// <summary>결과 화면을 닫고 소리를 되돌림 (다시 하기 · 메인메뉴 · 새 게임)</summary>
    public void Hide()
    {
        _phase = Phase.None;
        _hits.Clear();
        StopAllCoroutines();
        if (_muffle) _muffle.Clear();
    }

    /// <summary>OnGUI에서 화면에 얹음</summary>
    public void Present()
    {
        if (_phase != Phase.None) Canvas.Present();
    }

    IEnumerator Capture()
    {
        yield return new WaitForEndOfFrame();
        int w = Screen.width, h = Screen.height;
        if (_shot == null || _shot.width != w || _shot.height != h)
        {
            if (_shot) Destroy(_shot);
            // 판(PaperCanvas)은 sRGB 값을 그대로 다루므로 찍은 값도 바꾸지 않고 둠
            _shot = new Texture2D(w, h, TextureFormat.RGBA32, false, true) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
        }
        _shot.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
        _shot.Apply(false);
        _shotReady = true;
    }

    void BuildEvents(bool win)
    {
        _events.Clear();
        if (win)
        {
            _events.Add((0f, () => Play(_twirlClip, 0.9f)));   // 바람 소리의 세기가 Twirl의 도는 빠르기와 같음 (0초부터 맞춰 만듦)
            _events.Add((0.12f, () => Play(_inClip, 0.8f)));
            _events.Add((WCock, () => Play(_cockClip, 0.9f)));
            _events.Add((WFire, () => { Shake(0.95f); Play(_shotClip); }));
            _events.Add((WFire + 0.06f, () => Play(_splitClip, 0.9f)));   // 강조 화면 두 장이 끝나고 갈라진 카드가 보일 때
            _events.Add((WGrade + 0.03f, () => { Shake(0.5f); Play(_stampClip); }));
        }
        else
        {
            _events.Add((0.04f, () => Play(_heartClip, 0.9f)));
            _events.Add((LDrain, () => Play(_drainClip, 0.9f)));
            _events.Add((LCut, () => { Shake(0.4f); Play(_cutClip); }));   // 자른 뒤 위쪽 반이 미끄러지는 소리까지
            _events.Add((LLabel, () => { Shake(0.3f); Play(_labelClip, 0.9f); }));
        }
        float rows = win ? WRows : LRows, volume = win ? 0.8f : 0.55f;   // 소리 크기는 모두 임시 값
        for (int i = 0; i < _dealClips.Length; i++)
        {
            var clip = _dealClips[i];
            _events.Add((rows + i * 0.05f, () => Play(clip, volume, win ? 1f : 0.92f)));
        }
        _events.Sort((a, b) => a.at.CompareTo(b.at));
    }

    // ───────────────────────── 매 프레임 ─────────────────────────

    float Ready => _phase == Phase.Win ? WReady : LReady;

    void Update()
    {
        if (_phase == Phase.None) return;
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
        _clock += dt;
        _muffleClock += dt;
        if (_phase == Phase.Lead) _lead += dt;
        UpdateSound();
        if (!Open) return;

        var mouse = Mouse.current;
        _mouse = mouse != null ? Canvas.FromScreen(mouse.position.ReadValue()) : new Vector2(-1f, -1f);
        bool click = mouse != null && mouse.leftButton.wasPressedThisFrame;
        var kb = Keyboard.current;
        bool skip = kb != null && (kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame);
        if (_t < Ready && (click || skip)) { if (_t > SkipAfter) Skip(); }
        else if (click)
            foreach (var hit in _hits)
                if (hit.area.Contains(_mouse)) { hit.click?.Invoke(); return; }

        // 화면을 찍기 전에는 멈춰 둠 (찍는 프레임에는 아무것도 그리지 않음)
        if (!_shotReady) return;
        _t += dt;
        while (_event < _events.Count && _t >= _events[_event].at) _events[_event++].act();
        _trauma = Mathf.Max(0f, _trauma - dt * 2.6f);
    }

    /// <summary>클릭 · Space: 연출을 건너뛰고 바로 통계</summary>
    void Skip()
    {
        if (!_shotReady) return;
        _t = Ready + 0.8f;
        _event = _events.Count;
        _trauma = 0f;
    }

    void UpdateSound()
    {
        if (!_muffle) return;
        if (_phase == Phase.Win)
            _muffle.Set(0f, Mathf.Lerp(1f, 0.35f, Seg(_t, WFire, WFire + 0.15f))); // 총소리 뒤로 게임 소리를 물림
        else
            _muffle.Set(OutCubic(Seg(_muffleClock, 0f, MuffleTime)), Mathf.Lerp(1f, 0.2f, Seg(_muffleClock, 0f, FadeTime)));
    }

    void LateUpdate()
    {
        if (_phase == Phase.None || !Canvas.Ready) return;
        for (int i = 0; i < 3; i++)
        {
            Canvas.Begin(Screen.width, Screen.height);
            Draw(Canvas);
            if (Canvas.End()) break;
        }
    }

    void Shake(float amount) => _trauma = Mathf.Min(1f, _trauma + amount);

    void Play(AudioClip clip, float volume = 1f, float pitch = 1f)
    {
        if (!clip || !_voices[0]) return;
        var voice = _voices[_voice = (_voice + 1) % _voices.Length];
        voice.Stop();
        voice.clip = clip;
        voice.volume = volume * 0.8f;
        voice.pitch = pitch * UnityEngine.Random.Range(0.97f, 1.03f);   // 볼 때마다 조금씩 다르게
        voice.Play();
    }

    // ───────────────────────── 그리기 ─────────────────────────

    Rect ViewRect(PaperCanvas g) => new Rect((W - g.View.x) * 0.5f, (H - g.View.y) * 0.5f, g.View.x, g.View.y);

    void Draw(PaperCanvas g)
    {
        _hits.Clear();
        if (_phase == Phase.Lead)
        {
            g.Vignette(W * 0.5f, H * 0.5f, g.View.x * 0.36f, g.View.y * 0.36f, Lead, 0.6f * Mathf.SmoothStep(0f, 1f, _lead / _leadLength));
            return;
        }
        if (!_shotReady)
        {
            // 화면을 찍는 프레임: 패배는 앞 연출의 어두운 가장자리를 그대로 찍어 이어지게 함
            if (_phase == Phase.Lose) g.Vignette(W * 0.5f, H * 0.5f, g.View.x * 0.36f, g.View.y * 0.36f, Lead, 0.6f);
            return;
        }

        float m = _trauma * _trauma, k = _clock * 46f;
        g.Save();
        g.Translate(W * 0.5f + Mathf.Sin(k * 1.7f) * 22f * m, H * 0.5f + Mathf.Sin(k * 2.3f + 1f) * 16f * m);
        g.Rotate(Mathf.Sin(k * 1.1f) * 0.025f * m);
        g.Translate(-W * 0.5f, -H * 0.5f);
        if (_phase == Phase.Win) DrawWin(g);
        else DrawLose(g);
        g.Restore();
    }

    static Color32 InkAt(float alpha) => new Color32(11, 8, 10, (byte)(255 * Mathf.Clamp01(alpha)));

    // ═════════ 승리 ═════════

    // 한 번에 던지듯 돌다가 끝에서 끈적하게 멎음. 과녁을 지나치지 않음
    static float Whip(float t) => 1f - Mathf.Pow(1f - Mathf.Pow(Seg(t, 0.02f, 0.62f), 1.75f), 3.8f);
    static float Twirl(float t) => (Mathf.PI * 2f + 0.25f) * (1f - Whip(t));

    /// <summary>왼쪽 아래에서 방아쇠울에 손가락을 걸고 한 바퀴 돌며 들어와, 공이치기를 당기고 조금 물러나 버팀</summary>
    void DrawTwirl(PaperCanvas g, float t)
    {
        float e = OutCubic(Seg(t, -0.03f, 0.27f)), m = Mathf.SmoothStep(0f, 1f, Seg(t, 0.24f, 0.54f)), rot = Twirl(t);
        float x = Mathf.Lerp(Mathf.Lerp(-330f, 392f, e), GunRest.x + Guard.x + 22f, m) - 42f * Mathf.SmoothStep(0f, 1f, Seg(t, 0.5f, WFire));
        float y = Mathf.Lerp(Mathf.Lerp(1080f, 418f, e), GunRest.y + Guard.y, m), size = Mathf.Lerp(1.2f, 1f, e);
        g.Save();
        g.Translate(x, y);
        g.Scale(size, size);
        // 빠르게 도는 동안만 총구 뒤에 남는 초승달 자국
        float swept = Twirl(t - 0.06f) - rot, head = rot - 0.33f, k = Mathf.Clamp01((swept - 0.5f) / 0.8f);
        if (k > 0f)
        {
            float l = Mathf.Min(swept, 1.9f);
            g.ArcLine(0f, 0f, 372f, head + l * 1.12f, head, 50f * k, Hot, 4f);
            g.ArcLine(0f, 0f, 364f, head + l, head, 31f * k, White, 9f);
        }
        g.Rotate(rot);
        DrawGun(g, new Gun { x = -Guard.x, y = -Guard.y, cock = OutCubic(Seg(t, WCock, WCock + 0.08f)), cyl = 60f * OutCubic(Seg(t, WCock, WCock + 0.09f)) });
        g.Restore();
    }

    void DrawWin(PaperCanvas g)
    {
        const float x = 940f, y = 360f, rot = 0.1f;
        var view = ViewRect(g);
        float t = _t, ft = t - WFire;
        if (ft < 0f)
        {
            g.Image(_shot, view.x, view.y, view.width, view.height, White, 0f, 1f, true);
            g.Cover(InkAt(0.66f * OutCubic(Seg(t, 0f, 0.2f))));
            float e = OutQuart(Seg(t, 0.12f, 0.36f));
            g.Card(_bossCard, Mathf.Lerp(view.xMax + 280f, x, e), y, rot + 0.12f * (1f - e), Hot);
            DrawTwirl(g, t);
            return;
        }
        if (ft < 0.06f) // 강조 화면 두 장: 흰 바탕에 검은 카드, 검은 바탕에 빨간 카드
        {
            bool first = ft < 0.03f;
            Color32 line = first ? Red : White;
            g.Cover(first ? White : Ink);
            g.Focus(x, y, 300f, 50, 1f, first ? Ink : White, 9f);
            g.Save();
            g.Translate(x, y);
            g.Rotate(rot);
            g.Round(-CardW * 0.5f, -CardH * 0.5f, CardW, CardH, 30f, first ? Ink : Red);
            g.Restore();
            g.Box(MuzzleX, y - 9f, view.xMax + 60f - MuzzleX, 18f, line);
            g.Burst(MuzzleX + 20f, y, 170f, 13, 3f, line, 0.5f);
            DrawGun(g, new Gun { x = GunRest.x - 20f, y = GunRest.y, rot = -0.08f, pull = 1f, cyl = 60f });
            return;
        }

        g.Cover(Crimson);
        g.DrawSuit(Suit.Spade, 300f, 420f, 760f, SpadeDim);
        float k = 1f - Mathf.Pow(1f - Seg(ft, 0.1f, 0.52f), 5f);
        g.HalfCard(_bossCard, x, y, rot, -0.03f, false, -30f * k, 15f * k, -0.02f * k, Ink);
        g.HalfCard(_bossCard, x, y, rot, -0.03f, true, 46f * k, -13f * k, 0.045f * k, Ink);
        float f = 1f - Seg(ft, 0.06f, 0.3f);
        if (f > 0f) // 총알이 지나간 선
        {
            g.Box(view.x - 60f, y - 14f * f, view.width + 120f, 28f * f, Hot);
            g.Box(view.x - 60f, y - 5f * f, view.width + 120f, 10f * f, White);
        }
        g.Sparks(x, y, ft - 0.04f, 22, 11f, 1500f, 0.4f, SparkColors, 500f);
        g.Chips(x, y, ft - 0.04f, 20, 6f, ChipColors, 1100f);
        float away = InCubic(Seg(ft, 0.2f, 0.38f));
        if (away < 1f) // 반동으로 들렸다가 화면 밖으로 빠짐
        {
            float recoil = 1f - Mathf.SmoothStep(0f, 1f, Seg(ft, 0.11f, 0.3f));
            DrawGun(g, new Gun
            {
                x = GunRest.x - 50f * recoil - 900f * away, y = GunRest.y + 40f * away, rot = -0.32f * recoil + 0.15f * away,
                pull = Mathf.Clamp01(1f - ft / 0.15f), cyl = 60f,
            });
        }
        DrawRecords(g, 76f, 520f, true);
        DrawGrade(g, 1136f, 540f, 290f, t);
    }

    /// <summary>등급: 다이아가 빠르게 커져 딱 멈추고 글자가 쾅 찍힘. 잘린 카드의 오른쪽 아래에 겹침</summary>
    void DrawGrade(PaperCanvas g, float x, float y, float size, float t)
    {
        float label = OutCubic(Seg(t, WGrade - 0.07f, WGrade + 0.01f));
        if (label <= 0f) return;
        g.Ticks(x, y, size * 0.4f, size * 0.86f, 16, Seg(t, WGrade + 0.06f, WGrade + 0.42f), 14f, TickColors, 5f);
        float d = OutQuart(Seg(t, WGrade - 0.1f, WGrade + 0.1f));
        g.DrawSuit(Suit.Diamond, x, y, size * d, Ink);
        g.DrawSuit(Suit.Diamond, x, y, size * 0.82f * d, White);
        g.Alpha = label;
        g.Round(x - 34f, y - 198f, 68f, 32f, 8f, Ink);
        g.Text(Lang.T("등급"), x, y - 182f, 17f, White, 0);
        g.Alpha = 1f;
        float p = Seg(t, WGrade, WGrade + 0.13f);
        if (p <= 0f) return;
        float drop = Mathf.Lerp(2.3f, 1f, OutQuart(p)), h = size * 0.44f, w = 109f * h / 120f;
        g.Save();
        g.Alpha = Mathf.Clamp01(p * 4f);
        g.Translate(x, y);
        g.Scale(drop, drop);
        g.Rotate((1f - p) * 0.25f - 0.06f);
        g.Word(_grade.ToString(), -w * 0.5f, -h * 0.5f, h, Crimson, Crimson, 4f);
        g.Alpha = 1f;
        g.Restore();
    }

    // ═════════ 패배 ═════════

    void DrawLose(PaperCanvas g)
    {
        const float x = 356f, y = 352f, rot = -0.06f, cut = -0.42f;
        var view = ViewRect(g);
        float t = _t, d = t - LCut;
        if (d < 0f)
        {
            float gray = OutCubic(Seg(t, 0f, 0.3f)), e = OutQuart(Seg(t, 0.04f, 0.36f));
            byte b = (byte)(255 * (1f - 0.28f * gray));
            g.Image(_shot, view.x, view.y, view.width, view.height, new Color32(b, b, b, 255), gray, 1f, true);
            g.Cover(InkAt(0.6f * OutCubic(Seg(t, 0.05f, 0.35f))));
            float empty = OutCubic(Seg(t, LDrain, LDrain + 0.22f)); // 하트가 위에서부터 비워짐
            g.Card(_heartEmpty, Mathf.Lerp(view.x - 320f, x, e), y, rot - 0.1f * (1f - e), Hot, empty < 1f ? _heartCard : null, Mathf.Lerp(-104f, 150f, empty));
            return;
        }

        g.Cover(Ink);
        g.DrawSuit(Suit.Heart, 1080f, 420f, 760f, HeartDim);
        // 위쪽 반이 자른 선을 따라 미끄러져 내려와 점점 느려지며 멎음
        float k = OutQuart(Seg(d, 0.03f, 0.42f)), slide = 104f * k;
        g.HalfCard(_heartEmpty, x, y, rot, cut, false, 20f * k, 10f * k, 0.015f * k, Wine);
        g.HalfCard(_heartEmpty, x, y, rot, cut, true, -Mathf.Cos(cut) * slide, -Mathf.Sin(cut) * slide, -0.05f * k, Wine);
        float f = 1f - Seg(d, 0.03f, 0.16f);
        if (f > 0f)
        {
            g.Save();
            g.Translate(x, y);
            g.Rotate(cut);
            g.Box(-1900f, -7f * f, 3800f, 14f * f, White);
            g.Restore();
        }

        float label = OutCubic(Seg(t, LLabel, LLabel + 0.14f));
        if (label > 0f)
        {
            g.Save();
            g.Alpha = label;
            g.Translate(318f, 572f);
            g.Rotate(-0.045f);
            g.Round(-84f, -35f, 168f, 70f, 14f, Ink);
            g.Text(Lang.T("패배"), 0f, 0f, 40f, White, 0);
            g.Alpha = 1f;
            g.Restore();
        }
        DrawRecords(g, 690f, 520f, false);
    }

    // ═════════ 조각 ═════════

    /// <summary>판 위에 바로 적는 제목 · 다섯 가지 기록 · 버튼 두 개 (여섯 번째 기록은 승리의 등급, 패배의 "패배")</summary>
    void DrawRecords(PaperCanvas g, float x, float w, bool win)
    {
        float t = _t, t0 = win ? WRows : LRows, title = OutCubic(Seg(t, t0 - 0.06f, t0 + 0.1f));
        if (title <= 0f) return;
        Color32 sub = win ? WinSub : LoseSub, line = win ? WinLine : LoseLine;
        g.Alpha = title;
        g.DrawSuit(win ? Suit.Spade : Suit.Heart, x + 20f, 96f, 46f, win ? White : Hot);
        g.Text(Lang.T(win ? "보스 처치" : "쓰러졌습니다"), x + 56f, 96f, 44f, White);
        g.Text(Lang.T(_bossName), x + w, 102f, 17f, sub, 1, false);
        g.Alpha = 1f;
        for (int i = 0; i < _rows.Length; i++)
        {
            float a = OutCubic(Seg(t, t0 + i * 0.05f, t0 + 0.16f + i * 0.05f)), y = 186f + i * 78f;
            if (a <= 0f) continue;
            g.Box(x, y + 37f, w * a, 3f, line);
            g.Alpha = a;
            g.Text(_rows[i].label, x, y + 4f, 20f, sub, -1, false);
            float vw = Value(g, _rows[i].value, x + w, y, 46f, White);
            if (_rows[i].sub != null) g.Text(_rows[i].sub, x + w - 16f - vw, y + 6f, 16f, sub, 1, false);
            g.Alpha = 1f;
        }
        float b = OutCubic(Seg(t, t0 + 0.4f, t0 + 0.56f)), bw = (w - 16f) * 0.5f;
        if (b <= 0f) return;
        g.Alpha = b;
        if (win)
        {
            Button(g, x, 604f, bw, 58f, Lang.T("다시 하기"), Ink, ButtonHover, White, onRetry);
            Button(g, x + bw + 16f, 604f, bw, 58f, Lang.T("메인메뉴"), Paper, PaperHover, Ink, onMenu);
        }
        else
        {
            Button(g, x, 604f, bw, 58f, Lang.T("다시 하기"), Crimson, Hot, White, onRetry);
            Button(g, x + bw + 16f, 604f, bw, 58f, Lang.T("메인메뉴"), LoseLine, ButtonHover, White, onMenu);
        }
        g.Alpha = 1f;
    }

    /// <summary>숫자는 Chakra Petch, 한글 · 일본어(난이도)는 굵은 본문 글꼴. 오른쪽 끝이 x. 폭을 돌려줌</summary>
    static float Value(PaperCanvas g, string text, float x, float y, float size, Color32 color)
    {
        bool words = false;
        foreach (char ch in text) if (ch >= '\u3040') { words = true; break; } // 가나 · 한자 · 한글은 모두 이 뒤에 있음
        var face = words ? UiTheme.Face.Black : UiTheme.Face.Display;
        float px = words ? size * 0.8f : size;
        g.Text(text, x, y + size * 0.03f, px, color, 1, face);
        return g.TextWidth(text, px, face);
    }

    /// <summary>연출이 다 나온 뒤에만 눌림</summary>
    void Button(PaperCanvas g, float x, float y, float w, float h, string label, Color32 fill, Color32 over, Color32 text, Action click)
    {
        var area = new Rect(x, y, w, h);
        bool enabled = _t >= Ready;
        g.Round(x, y, w, h, 10f, enabled && area.Contains(_mouse) ? over : fill);
        g.Text(label, x + w * 0.5f, y + h * 0.5f, 18f, text, 0);
        if (enabled) _hits.Add(new Hit { area = area, click = click });
    }

    void DrawGun(PaperCanvas g, Gun p)
    {
        if (!_body) return;
        g.Save();
        g.Translate(p.x, p.y);
        g.Rotate(p.rot);
        g.Scale(GunScale, GunScale);
        g.Translate(-GunCentre.x, -GunCentre.y);
        g.Save();
        g.Translate(HammerPivot.x, HammerPivot.y);
        g.Rotate(-p.cock * 0.5f);
        g.Translate(-HammerPivot.x, -HammerPivot.y);
        g.Image(_hammer, HammerAt.x, HammerAt.y, HammerAt.width, HammerAt.height, White);
        g.Restore();
        g.Save();
        g.Translate(TriggerPivot.x, TriggerPivot.y);
        g.Rotate(p.pull * 0.25f);
        g.Translate(-TriggerPivot.x, -TriggerPivot.y);
        g.Image(_trigger, TriggerAt.x, TriggerAt.y, TriggerAt.width, TriggerAt.height, White);
        g.Restore();
        g.Image(_body, BodyAt.x, BodyAt.y, BodyAt.width, BodyAt.height, White);
        CylinderSide(g, CylinderAt, p.cyl);
        g.Restore();
    }

    /// <summary>총의 창으로 보이는 실린더 옆면: 분홍 몸통, 아래쪽 그늘, 약실 홈이 돌아감</summary>
    static void CylinderSide(PaperCanvas g, Rect at, float degrees)
    {
        float w = at.width, R = at.height * 0.5f, x0 = at.x, x1 = at.xMax, cy = at.center.y;
        g.Path();
        g.To(x0, cy - R);
        g.To(x1 - w * 0.1f, cy - R);
        g.Curve(x1, cy - R, x1, cy - R * 0.86f);
        g.To(x1, cy + R * 0.86f);
        g.Curve(x1, cy + R, x1 - w * 0.1f, cy + R);
        g.To(x0, cy + R);
        g.FillFrom(at.center.x, cy, Pink);
        g.Box(x0, cy + R * 0.52f, w * 0.92f, R * 0.48f, CylShade);
        for (int i = 0; i < 6; i++)
        {
            float a = (degrees + 30f + i * 60f) * Mathf.Deg2Rad, s = Mathf.Sin(a);
            if (s <= 0.08f) continue;
            float yy = cy - R * Mathf.Cos(a), hh = R * 0.25f * s, xs = x0 + w * 0.3f;
            g.Path();
            g.Arc(xs, yy, hh * 0.8f, hh, Mathf.PI * 0.5f, Mathf.PI * 1.5f, 10);
            g.To(x1 - w * 0.04f, yy - hh);
            g.To(x1 - w * 0.04f, yy + hh);
            g.FillFrom(xs + w * 0.2f, yy, Crimson);
            g.Box(x0 + w * 0.14f, yy - hh * 0.35f, w * 0.055f, hh * 0.7f, Wine);
        }
    }
}
