using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using static PaperCanvas;

/// <summary>
/// 보스를 잡았을 때와 C가 쓰러졌을 때의 결과 연출 · 통계 화면 (시안 build/result-screen, 의도 docs/intent/result-screen.md).
/// 승리(시안 A): 2D 리볼버가 들어와 수평으로 쏘고, 총알 선을 따라 화면이 위아래로 갈라져 날아가면 진홍 판 위로 흰 카드(통계)가 올라오고 등급이 찍힘.
/// 패배(시안 B): 쓰러지는 동안 소리가 먹먹해지며 작아지고, 리볼버가 올라오지만 쏘지 못하고 힘없이 떨어짐 → 흰 섬광 → 바랜 흑백 화면에 흰 띠(통계)가 열림.
/// 화면은 연출을 시작하는 프레임에 한 번 찍어 두고(HUD 없이) 그 그림을 자르고 바래게 해서 씀.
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
    const float WGunIn = 0.14f, WGunLand = 0.56f, WCock = 0.68f, WFire = 0.86f, WOut = 1.02f;
    const float WSplit = 1.18f, WCard = 1.3f, WRows = 1.48f, WGrade = 2.0f, WReady = 2.22f;
    // 패배: 0 = 쓰러지는 동작이 끝났을 때
    const float LGunIn = 0.3f, LCock = 1.05f, LPull = 1.34f, LSlip = 1.74f, LFlash = 2.12f;
    const float LBand = 2.2f, LRows = 2.42f, LReady = 2.85f;
    const float MuffleTime = 1.7f, FadeTime = 2.7f;   // 쓰러진 순간부터 먹먹해지는 데 · 작아지는 데 걸리는 시간
    const float SkipAfter = 0.4f;                     // 보스를 잡으며 누르던 클릭에 연출이 바로 넘어가지 않게

    // ───────────────────────── 리볼버 그림 (원본 1700×1300 그림의 좌표) ─────────────────────────
    const float GunScale = 0.36f;
    static readonly Vector2 GunCentre = new Vector2(850f, 650f), Muzzle = new Vector2(1680f, 350f);
    static readonly Rect BodyAt = new Rect(14f, 193f, 1671f, 1089f), HammerAt = new Rect(400f, 330f, 200f, 170f), TriggerAt = new Rect(604f, 606f, 142f, 214f);
    static readonly Vector2 HammerPivot = new Vector2(563f, 498f), TriggerPivot = new Vector2(653f, 618f);
    static readonly Rect CylinderAt = new Rect(588f, 303f, 332f, 296f);

    static readonly Color32 CylShade = new Color32(240, 108, 148, 255), RowFill = new Color32(245, 237, 240, 255), RowHover = new Color32(234, 219, 224, 255);
    static readonly Color32 Sub = new Color32(122, 102, 109, 255), CardMute = new Color32(227, 213, 218, 255), SpadeDim = new Color32(192, 51, 92, 255);
    static readonly Color32 Lead = new Color32(30, 6, 14, 255), PinkNote = new Color32(255, 210, 222, 255);
    static readonly Color32[] SparkColors = { White, Pink, Hot }, TickColors = { White, Ink };

    struct Gun { public float x, y, rot, flip, cock, pull, cyl; }
    struct Hit { public Rect area; public Action click; }
    struct Row { public string label, value, sub; }

    Phase _phase;
    float _t, _lead, _leadLength, _muffleClock, _clock, _trauma;
    float _dir = 1f;                 // 총이 쏘는 쪽 (1 오른쪽, -1 왼쪽)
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
    Texture2D _body, _hammer, _trigger;
    ListenerMuffle _muffle;

    AudioClip _cockClip, _seatClip, _closeClip, _shotClip, _dryClip;
    readonly AudioSource[] _voices = new AudioSource[5];
    int _voice;

    readonly Vector2[] _top = new Vector2[40], _bottom = new Vector2[40], _tear = new Vector2[40];

    // ───────────────────────── 켜고 끄기 ─────────────────────────

    void Awake()
    {
        _body = Resources.Load<Texture2D>("Result/RevolverBody");
        _hammer = Resources.Load<Texture2D>("Result/RevolverHammer");
        _trigger = Resources.Load<Texture2D>("Result/RevolverTrigger");
        _cockClip = Resources.Load<AudioClip>("Sounds/ReloadStart");
        _seatClip = Resources.Load<AudioClip>("Sounds/ReloadBullet");
        _closeClip = Resources.Load<AudioClip>("Sounds/ReloadEnd");
        _shotClip = Resources.Load<AudioClip>("Sounds/Combat/Gun_Shot_1");
        _dryClip = Resources.Load<AudioClip>("Sounds/Combat/Skill_Denied_1");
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
        _dir = 1f;
        _muffle ??= ListenerMuffle.Find();
        _grade = RunStats.Grade;
        _bossName = BossTarget.All.Count > 0 ? BossTarget.All[0].bossName : "";
        _rows = new[]
        {
            new Row { label = "걸린 시간", value = RunStats.TimeText },
            new Row { label = "명중률", value = $"{Mathf.RoundToInt(RunStats.Accuracy * 100f)}%", sub = $"{RunStats.ShownHits} / {RunStats.Shots}" },
            new Row { label = "헤드샷", value = RunStats.Headshots.ToString() },
            new Row { label = "받은 피해", value = RunStats.DamageTaken.ToString() },
            new Row { label = "난이도", value = Difficulty.Name(Difficulty.Current) },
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
            _events.Add((WCock, () => Play(_cockClip, 0.03f, 0.55f, 1.2f, 0.1f)));
            _events.Add((WFire, () => { Shake(0.9f); Play(_shotClip, 0f); }));
            _events.Add((WSplit, () => { Shake(0.25f); Play(_closeClip, 0f, 0.35f, 1.35f, 0.3f); }));
            for (int i = 0; i < 5; i++)
            {
                float pitch = 1.15f + i * 0.04f;
                _events.Add((WRows + i * 0.065f, () => Play(_seatClip, 0.17f, 0.22f, pitch, 0.12f)));
            }
            _events.Add((WGrade + 0.05f, () => { Shake(0.45f); Play(_closeClip, 0.535f, 0.85f, 0.9f); }));
        }
        else
        {
            _events.Add((LCock, () => Play(_cockClip, 0.03f, 0.3f, 0.88f, 0.14f)));
            _events.Add((LPull, () => { Shake(0.08f); Play(_dryClip, 0f); }));
            for (int i = 0; i < 5; i++)
            {
                float pitch = 1.05f + i * 0.03f;
                _events.Add((LRows + i * 0.07f, () => Play(_seatClip, 0.17f, 0.16f, pitch, 0.12f)));
            }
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

    float RestX(PaperCanvas g) => _dir > 0f ? 330f : W - 330f;
    static float RestY => H * 0.5f - (Muzzle.y - GunCentre.y) * GunScale;
    float MuzzleX(PaperCanvas g) => RestX(g) + _dir * (Muzzle.x - GunCentre.x) * GunScale;

    // ═════════ 승리 ═════════

    Gun WinGun(PaperCanvas g)
    {
        float t = _t, f = _dir, e = OutBack(Seg(t, WGunIn, WGunLand), 1.25f), ft = t - WFire;
        var p = new Gun { flip = f, x = Mathf.Lerp(RestX(g) - f * 720f, RestX(g), e), y = RestY, rot = -(1f - Mathf.Clamp01(e)) * 0.22f * f };
        if (t > WGunLand) // 내려앉고 조금 흔들리다 멎음
        {
            float u = t - WGunLand;
            p.rot += f * 0.025f * Mathf.Sin(u * 18f) * Mathf.Exp(-u * 7f);
            p.y += Mathf.Sin(_clock * 2.2f) * 1.5f;
        }
        p.cock = ft < 0f ? OutCubic(Seg(t, WCock, WCock + 0.1f)) : 0f;
        p.rot += f * 0.025f * p.cock; // 쏘기 전에 살짝 숨을 들이켬
        p.cyl = 60f * OutBack(Seg(t, WCock, WCock + 0.14f), 1.6f);
        if (ft >= 0f)
        {
            float recoil = OutCubic(Mathf.Clamp01(ft / 0.045f)) * (1f - OutCubic(Mathf.Clamp01((ft - 0.045f) / 0.3f)));
            p.rot -= recoil * 0.3f * f;
            p.x -= recoil * 46f * f;
            p.pull = Mathf.Clamp01(1f - ft / 0.15f);
        }
        float away = InCubic(Seg(t, WOut, WOut + 0.2f)); // 내려가며 빠져나감
        p.x -= f * 880f * away;
        p.y += 50f * away;
        p.rot += f * 0.18f * away;
        return p;
    }

    void DrawWin(PaperCanvas g)
    {
        var view = ViewRect(g);
        float t = _t;
        if (t < WSplit + 0.5f)
        {
            if (t >= WSplit) DrawWinStats(g, view);
            DrawWinWorld(g, view, Mathf.Min(t, WSplit));
            return;
        }
        DrawWinStats(g, view);
    }

    void DrawWinWorld(PaperCanvas g, Rect view, float t)
    {
        float f = _dir, ft = t - WFire, mx = MuzzleX(g), my = H * 0.5f;
        float dim = 0.55f * OutCubic(Seg(t, 0f, 0.32f));
        bool impact = ft >= 0f && ft < 0.055f;

        if (t < WSplit)
        {
            if (impact)
            {
                // 임팩트 화면: 흑백으로 날카롭게, 붉은 기운
                g.Cover(Ink);
                g.Image(_shot, view.x, view.y, view.width, view.height, new Color32(255, 255, 255, 220), 1f, 4f, true);
                g.Cover(new Color32(255, 0, 64, 70));
            }
            else
            {
                g.Image(_shot, view.x, view.y, view.width, view.height, White, 0f, 1f, true);
                g.Cover(new Color32(11, 8, 10, (byte)(255 * dim)));
            }
        }
        else
        {
            DrawHalves(g, view, dim);
            return;
        }

        if (ft >= 0f)
        {
            g.Focus(mx, my, 70f, 48, 1f - Seg(ft, 0.04f, 0.34f), White, 7f);
            float p = Mathf.Clamp01(ft / 0.1f), edge = f > 0f ? view.xMax + 120f : view.x - 120f;
            float hx = mx + (edge - mx) * p;
            float back = OutCubic(Seg(t, WOut - 0.04f, WSplit)), far = f > 0f ? view.x - 120f : view.xMax + 120f;
            float bx = mx + (far - mx) * back, w = 3.5f + 11f * (1f - Seg(ft, 0f, 0.4f));
            float l = Mathf.Min(bx, hx), r = Mathf.Max(bx, hx);
            g.Box(l, my - w, r - l, w * 2f, Hot);
            g.Box(l, my - w * 0.35f, r - l, w * 0.7f, White);
            if (p < 1f) Slug(g, hx, my, f);
        }

        var gun = WinGun(g);
        if (Mathf.Abs(gun.x - RestX(g)) < 1100f) DrawGun(g, gun);

        if (ft >= 0f && ft < 0.11f)
        {
            float p = OutCubic(ft / 0.11f), bx = mx + f * 24f;
            g.Burst(bx, my, 50f + 240f * p, 13, 3f, Hot, 0.55f);
            g.Burst(bx, my, 30f + 170f * p, 12, 8f, Pink, 0.5f);
            g.Burst(bx, my, 16f + 100f * p, 11, 5f, White, 0.55f);
        }
        if (ft >= 0f) g.Sparks(mx, my, ft, 10, 11f, 900f, 0.35f, SparkColors, 300f);
    }

    /// <summary>총알 선을 따라 찢어진 두 반쪽이 위아래로 벌어져 날아감</summary>
    void DrawHalves(PaperCanvas g, Rect view, float dim)
    {
        float s = _t - WSplit;
        // 금이 간 채 한순간 버티다가, 밀려나듯 점점 빨라지며 위아래로 날아감
        float crack = 7f * OutCubic(Seg(s, 0f, 0.06f));
        float p = Seg(s, 0.06f, 0.42f), fly = p * p * (1.6f - 0.6f * p);
        float open = crack + 540f * fly, turn = 0.06f * _dir * fly;
        int n = Mathf.Min(_tear.Length, 33);
        for (int i = 0; i < n; i++)
        {
            float x = Mathf.Lerp(view.x - 60f, view.xMax + 60f, i / (n - 1f));
            _tear[i] = new Vector2(x, H * 0.5f + (Rnd(i + 3) - 0.5f) * 14f + (i % 2 == 1 ? 3f : -3f));
        }
        for (int side = 0; side < 2; side++)
        {
            bool top = side == 0;
            g.Save();
            g.Translate(W * 0.5f, H * 0.5f + (top ? -open : open));
            g.Rotate(top ? -turn : turn);
            g.Translate(-W * 0.5f, -H * 0.5f);
            for (int i = 0; i < n; i++)
            {
                var far = new Vector2(_tear[i].x, top ? view.y - 120f : view.yMax + 120f);
                _top[i] = top ? far : _tear[i];
                _bottom[i] = top ? _tear[i] : far;
            }
            g.ImageStrip(_shot, view, _top, _bottom, n, White, 0f, 1f, true);
            g.Strip(_top, _bottom, n, new Color32(11, 8, 10, (byte)(255 * dim)));
            // 찢어진 가장자리: 총알 선의 붉은 자국과 흰 종이 결
            float d = top ? -1f : 1f;
            for (int i = 0; i < n; i++)
            {
                _top[i] = _tear[i] + new Vector2(0f, d * (4f + 3f * Rnd(i + 20)));
                _bottom[i] = _tear[i];
            }
            g.Strip(_top, _bottom, n, White);
            for (int i = 0; i < n; i++)
            {
                _bottom[i] = _top[i];
                _top[i] = _bottom[i] + new Vector2(0f, d * 4f);
            }
            g.Strip(_top, _bottom, n, Hot);
            g.Restore();
        }
    }

    void DrawWinStats(PaperCanvas g, Rect view)
    {
        float t = _t;
        g.Cover(Crimson);
        g.DrawSuit(Suit.Spade, 140f, 150f, 420f, SpadeDim);
        Splat(g, 1180f, 610f, 1f);

        DrawGrade(g, t);

        // 카드가 밑에서 올라와 살짝 기운 채 자리를 잡음
        float e = OutBack(Seg(t, WCard, WCard + 0.42f), 1.15f), settle = 1f - OutCubic(Seg(t, WCard, WCard + 0.6f));
        float x0 = 214f, w = 540f, h = 512f, y0 = 104f + (1f - e) * 720f;
        g.Save();
        g.Translate(x0 + w * 0.5f, y0 + h * 0.5f);
        g.Rotate(0.06f * settle);
        g.Translate(-x0 - w * 0.5f, -y0 - h * 0.5f);
        g.Round(x0 + 14f, y0 + 14f, w, h, 18f, Ink);
        g.Round(x0, y0, w, h, 18f, White);
        g.DrawSuit(Suit.Spade, x0 + 50f, y0 + 54f, 34f, Ink);
        g.Text("보스 처치", x0 + 80f, y0 + 54f, 32f, Ink);
        g.Text(_bossName, x0 + w - 36f, y0 + 56f, 15f, Sub, 1, false);
        for (int i = 0; i < _rows.Length; i++)
        {
            float a = OutCubic(Seg(t, WRows + i * 0.065f, WRows + 0.2f + i * 0.065f)), y = y0 + 124f + i * 60f, dx = (1f - a) * 40f;
            if (a <= 0f) continue;
            g.Alpha = a;
            g.Round(x0 + 28f + dx, y - 25f, w - 56f, 50f, 10f, RowFill);
            g.Text(_rows[i].label, x0 + 50f + dx, y, 17f, Sub, -1, false);
            float vw = Value(g, _rows[i].value, x0 + w - 48f, y, 30f, Ink);
            if (_rows[i].sub != null) g.Text(_rows[i].sub, x0 + w - 60f - vw, y + 2f, 14f, Sub, 1, false);
            g.Alpha = 1f;
        }
        float by = y0 + h - 80f;
        bool ready = t >= WReady;
        Button(g, x0 + 28f, by, 236f, 54f, "다시 하기", true, ready, onRetry);
        Button(g, x0 + w - 264f, by, 236f, 54f, "메인메뉴", false, ready, onMenu);
        g.Restore();
    }

    /// <summary>등급: 다이아가 부풀어 오르고 글자가 쾅 찍힘 (카드 뒤에 그려 둘레 선이 카드를 덮지 않게)</summary>
    void DrawGrade(PaperCanvas g, float t)
    {
        float gx = 1000f, gy = 360f, label = Seg(t, WGrade - 0.1f, WGrade + 0.05f);
        if (label <= 0f) return;
        g.Alpha = label;
        g.Text("등급", gx, gy - 218f, 18f, White, 0);
        g.Text("기준은 임시 값", gx, gy + 222f, 13f, PinkNote, 0, false);
        g.Alpha = 1f;
        g.Ticks(gx, gy, 150f, 330f, 16, Seg(t, WGrade + 0.06f, WGrade + 0.45f), 14f, TickColors, 5f);
        float d = OutBack(Seg(t, WGrade - 0.1f, WGrade + 0.12f), 1.6f);
        g.DrawSuit(Suit.Diamond, gx, gy, 400f * d, Ink);
        g.DrawSuit(Suit.Diamond, gx, gy, 330f * d, White);
        float p = Seg(t, WGrade, WGrade + 0.14f);
        if (p <= 0f) return;
        float size = Mathf.Lerp(2.3f, 1f, OutQuart(p)), lh = 180f, lw = 109f * lh / 120f;
        g.Save();
        g.Alpha = Mathf.Clamp01(p * 4f);
        g.Translate(gx, gy);
        g.Scale(size, size);
        g.Rotate((1f - p) * 0.25f - 0.06f);
        g.Word(_grade.ToString(), -lw * 0.5f, -lh * 0.5f, lh, Crimson, Ink, 4f);
        g.Alpha = 1f;
        g.Restore();
    }

    // ═════════ 패배 ═════════

    Gun LoseGun(PaperCanvas g)
    {
        float t = _t, f = _dir, e = OutCubic(Seg(t, LGunIn, LGunIn + 0.6f)), u = t - LSlip;
        var p = new Gun { flip = f, x = Mathf.Lerp(RestX(g) - f * 760f, RestX(g), e), y = Mathf.Lerp(RestY + 300f, RestY, e) };
        p.rot = f * (0.2f * (1f - e) + 0.05f + 0.07f * Seg(t, LGunIn + 0.6f, LSlip));
        // 손이 떨림. 공이치기를 당기려고 힘줄 때 더 떨림
        float strain = 1f + 1.5f * Seg(t, LCock, LPull) * (1f - Seg(t, LPull, LPull + 0.2f));
        p.rot += (Mathf.Sin(_clock * 41f) * 0.006f + Mathf.Sin(_clock * 23f) * 0.004f) * strain;
        float half = 0.55f * OutCubic(Seg(t, LCock, LCock + 0.22f)) + Mathf.Sin(_clock * 37f) * 0.03f * Seg(t, LCock, LCock + 0.1f);
        p.cock = t < LPull ? half : 0f;
        p.cyl = 30f * OutCubic(Seg(t, LCock, LCock + 0.22f));
        p.pull = OutCubic(Seg(t, LPull - 0.06f, LPull)) * (1f - Seg(t, LSlip, LSlip + 0.25f));
        p.y += 6f * OutCubic(Seg(t, LPull, LPull + 0.12f)); // 딸깍 하고 힘이 빠짐
        if (u > 0f)
        {
            p.rot += f * (0.35f * InCubic(Mathf.Clamp01(u / 0.22f)) + 2.4f * u * u);
            p.y += 1500f * u * u + 40f * u;
            p.x += f * 70f * u;
        }
        return p;
    }

    void DrawLose(PaperCanvas g)
    {
        var view = ViewRect(g);
        float t = _t;
        if (t < LFlash)
        {
            float gray = 0.9f * OutCubic(Seg(t, 0f, 0.9f));
            byte b = (byte)(255 * (1f - 0.28f * gray));
            g.Image(_shot, view.x, view.y, view.width, view.height, new Color32(b, b, b, 255), gray, 1f, true);
            g.Cover(new Color32(11, 8, 10, (byte)(255 * 0.3f * OutCubic(Seg(t, LGunIn, LGunIn + 0.4f)))));
            if (t >= LGunIn) DrawGun(g, LoseGun(g));
        }
        else DrawLoseStats(g, view);

        float flash = t < LFlash ? Seg(t, LFlash - 0.05f, LFlash) : 1f - OutCubic(Seg(t, LFlash + 0.1f, LFlash + 0.65f));
        if (flash > 0f) g.Cover(new Color32(255, 255, 255, (byte)(255 * flash)));
    }

    static readonly float[] Columns = { 392f, 590f, 772f, 910f, 1056f };

    void DrawLoseStats(PaperCanvas g, Rect view)
    {
        float t = _t;
        g.Image(_shot, view.x, view.y, view.width, view.height, new Color32(230, 230, 230, 255), 1f, 1f, true);
        g.Cover(new Color32(255, 255, 255, 158));

        // 흰 띠가 눈꺼풀처럼 가운데서 위아래로 열림
        const float y0 = 225f, y1 = 495f;
        float o = OutCubic(Seg(t, LBand, LBand + 0.32f)), mid = (y0 + y1) * 0.5f, bh = (y1 - y0) * o;
        if (o <= 0f) return;
        g.Box(view.x - 20f, mid - bh * 0.5f - 6f, view.width + 40f, bh + 12f, Ink);
        g.Box(view.x - 20f, mid - bh * 0.5f, view.width + 40f, bh, White);
        if (o < 0.9f) return;

        float a = OutCubic(Seg(t, LBand + 0.2f, LBand + 0.45f));
        g.Alpha = a;
        g.DrawSuit(Suit.Heart, 176f, mid - 10f, 130f, CardMute);
        g.Text("패배", 176f, mid + 4f, 30f, Ink, 0);
        float ta = OutCubic(Seg(t, LBand + 0.15f, LBand + 0.4f));
        g.Alpha = ta;
        g.DrawSuit(Suit.Heart, 394f, y0 + 44f, 24f, Crimson);
        g.Text("쓰러졌습니다", 418f, y0 + 44f, 26f, Ink);
        g.Alpha = 1f;
        float line = OutCubic(Seg(t, LBand + 0.12f, LBand + 0.3f));
        if (line > 0f) g.Line(338f, y0 + 28f, Mathf.Lerp(338f, 330f, line), Mathf.Lerp(y0 + 28f, y1 - 28f, line), 6f, Crimson, 3f);

        for (int i = 0; i < _rows.Length && i < Columns.Length; i++)
        {
            float c = OutCubic(Seg(t, LRows + i * 0.07f, LRows + 0.22f + i * 0.07f)), x = Columns[i], dy = (1f - c) * 16f;
            if (c <= 0f) continue;
            g.Alpha = c;
            g.Text(_rows[i].label, x, y0 + 112f + dy, 15f, Sub, -1, false);
            Value(g, _rows[i].value, x, y0 + 154f + dy, 38f, Ink, -1);
            if (_rows[i].sub != null) g.Text(_rows[i].sub, x, y0 + 190f + dy, 13f, Sub, -1, false);
            g.Alpha = 1f;
        }

        float b = Seg(t, LReady - 0.15f, LReady);
        if (b <= 0f) return;
        g.Alpha = b;
        bool ready = t >= LReady;
        Button(g, W - 416f, y1 - 66f, 176f, 46f, "다시 하기", true, ready, onRetry);
        Button(g, W - 226f, y1 - 66f, 176f, 46f, "메인메뉴", false, ready, onMenu);
        g.Alpha = 1f;
    }

    // ═════════ 조각 ═════════

    /// <summary>숫자는 Chakra Petch, 한글(난이도)은 굵은 본문 글꼴. align 1 = 오른쪽 끝이 x. 폭을 돌려줌</summary>
    float Value(PaperCanvas g, string text, float x, float y, float size, Color32 color, int align = 1)
    {
        bool korean = false;
        foreach (char ch in text) if (ch >= '가' && ch <= '힣') { korean = true; break; }
        var face = korean ? UiTheme.Face.Black : UiTheme.Face.Display;
        float px = korean ? size * 0.8f : size;
        g.Text(text, x, y + size * 0.03f, px, color, align, face);
        return g.TextWidth(text, px, face);
    }

    void Button(PaperCanvas g, float x, float y, float w, float h, string label, bool primary, bool enabled, Action click)
    {
        var area = new Rect(x, y, w, h);
        bool hover = enabled && area.Contains(_mouse);
        g.Round(x, y, w, h, 10f, primary ? (hover ? Hot : Crimson) : (hover ? RowHover : RowFill));
        g.Text(label, x + w * 0.5f, y + h * 0.5f, 18f, primary ? White : Ink, 0);
        if (enabled) _hits.Add(new Hit { area = area, click = click });
    }

    /// <summary>날아가는 탄두 (x = 끝)</summary>
    static void Slug(PaperCanvas g, float x, float y, float dir)
    {
        g.Save();
        g.Translate(x, y);
        g.Scale(dir, 1f);
        g.Box(-84f, -10f, 60f, 20f, White);
        g.Box(-87f, -11f, 4f, 22f, White);
        g.Path();
        g.To(-26f, -10f);
        g.Curve(-8f, -10f, 0f, -3f);
        g.To(0f, 3f);
        g.Curve(-8f, 10f, -26f, 10f);
        g.Fill(Crimson);
        g.Restore();
    }

    /// <summary>검은 잉크 얼룩 (승리 판의 오른쪽 아래)</summary>
    static void Splat(PaperCanvas g, float x, float y, float s)
    {
        g.Path();
        for (int i = 0; i < 40; i++)
        {
            float a = Mathf.PI * 2f * i / 40f, r = 120f * s * (0.78f + 0.3f * Rnd(i + 61) + 0.25f * Mathf.Sin(a * 3f + 1f));
            g.To(x + Mathf.Cos(a) * r, y + Mathf.Sin(a) * r * 0.82f);
        }
        g.FillFrom(x, y, Ink);
        for (int i = 0; i < 9; i++)
        {
            float a = -2.6f + 1.8f * Rnd(i + 7), d = 150f + 90f * Rnd(i + 17), r = 7f + 22f * Rnd(i + 27);
            g.Disc(x + Mathf.Cos(a) * d * s, y + Mathf.Sin(a) * d * s, r * s, Ink);
        }
    }

    void DrawGun(PaperCanvas g, Gun p)
    {
        if (!_body) return;
        g.Save();
        g.Translate(p.x, p.y);
        g.Rotate(p.rot);
        g.Scale(GunScale * p.flip, GunScale);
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
