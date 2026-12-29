using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using static PaperCanvas;

/// <summary>
/// 설정 화면. 설정 탄이 꽂히면 실린더가 왼쪽으로 굴러가고 약실 여섯 개가 저마다 한 묶음의 설정이 됩니다.
/// 약실을 누르면(또는 휠을 돌리면) 실린더가 돌아 그 탄이 가운데에 오고, 설정이 실린더 뒤에서 나옵니다.
/// 키 묶음에서는 키를 누른 뒤 새 키를 눌러 바꿉니다(GameKeys). 값은 GameSettings에 바로 들어가고 닫을 때 저장됩니다.
/// 일시정지에서는 같은 화면이 게임 위를 덮으며 굴러 들어옵니다(ShowSettings). 시간 · 크기 값은 모두 임시 값입니다.
/// </summary>
public partial class CylinderMenu
{
    // ───────────────────────── 내용 ─────────────────────────

    enum RowKind { Switch, Slider, Language, Name }

    class Row
    {
        public string name;
        public RowKind kind;
        public Func<bool> on;
        public Action<bool> turn;
        public Func<float> value;
        public Action<float> slide;
        public Func<string> text;
        public float min, max, step;
    }

    class Group
    {
        public string name, small;
        public bool keys;
        public Row[] rows = Array.Empty<Row>();
    }

    static Row Switch(string name, Func<bool> on, Action<bool> turn) => new Row { name = name, kind = RowKind.Switch, on = on, turn = turn };

    static Row Slider(string name, float min, float max, float step, Func<float> value, Action<float> slide, Func<string> text) =>
        new Row { name = name, kind = RowKind.Slider, min = min, max = max, step = step, value = value, slide = slide, text = text };

    static string Percent(float share) => Mathf.RoundToInt(share * 100f) + "%";

    // 처음 열면 0번이 오른쪽 가운데에 오고 3번만 화면 밖에 가려짐. 새 묶음을 넣을 때는 약실이 여섯 개뿐인 것에 주의
    static readonly Group[] Groups =
    {
        new Group { name = "화면", rows = new[]
        {
            Switch("전체 화면", () => GameSettings.Fullscreen, v => GameSettings.Fullscreen = v),
            Switch("수직 동기화", () => GameSettings.VSync, v => GameSettings.VSync = v),
            Switch("해상도 자동 조절", () => GameSettings.AutoResolution, v => GameSettings.AutoResolution = v),
        } },
        new Group { name = "조작", rows = new[]
        {
            Slider("마우스 감도", 0.02f, 0.5f, 0.01f, () => GameSettings.MouseSensitivity, v => GameSettings.MouseSensitivity = v, () => GameSettings.MouseSensitivity.ToString("0.00")),
            Switch("상하 반전", () => GameSettings.InvertY, v => GameSettings.InvertY = v),
        } },
        new Group { name = "키", keys = true },
        new Group { name = "저장", rows = new[]
        {
            Switch("자동 저장", () => GameSettings.AutoSave, v => GameSettings.AutoSave = v),
            Slider("자동 저장 간격", 10f, 300f, 10f, () => GameSettings.AutoSaveInterval, v => GameSettings.AutoSaveInterval = v, () => Lang.T("{0:0}초", GameSettings.AutoSaveInterval)),
            new Row { name = "자동 저장 이름", kind = RowKind.Name },
        } },
        new Group { name = "소리", rows = new[]
        {
            Slider("전체 음량", 0f, 1f, 0.01f, () => GameSettings.MasterVolume, v => GameSettings.MasterVolume = v, () => Percent(GameSettings.MasterVolume)),
            Slider("음악 음량", 0f, 1f, 0.01f, () => GameSettings.MusicVolume, v => GameSettings.MusicVolume = v, () => Percent(GameSettings.MusicVolume)),
        } },
        // 못 읽는 언어로 바뀌어 있어도 찾을 수 있게 영어를 같이 적음
        new Group { name = "언어", small = "Language", rows = new[] { new Row { name = "언어", kind = RowKind.Language } } },
    };

    /// <summary>GameKey 순서의 이름</summary>
    static readonly string[] KeyNames =
    {
        "앞", "뒤", "왼쪽", "오른쪽", "달리기", "점프", "슬라이딩", "발사", "조준", "재장전", "무작위 스킬", "속성 탄환", "카드 던지기",
    };

    // ───────────────────────── 시간 · 자리 ─────────────────────────

    // 여는 순서: 설정 탄이 꽂힘(LoadAt) · 굴러감(RollFrom~RollEnd) · 나머지 다섯 발이 차례로 꽂힘 · 줄이 나옴. 닫을 때는 줄을 접고 같은 길을 되감음
    const float HeadFrom = 0.33f, HeadStep = 0.06f, HeadDrop = 0.075f;
    const float RowsAway = 0.13f, ShutTime = 0.52f;
    const float SheetShutTime = 0.36f;                                  // 일시정지에서 닫을 때
    const float DialX = 160f, DialY = 360f, DialRadius = 400f;          // x는 화면 왼쪽 끝에서부터
    const float ControlX = 914f, RowEnd = 1240f;

    float DialLength => _overlay ? 0.62f : 1f;
    float RowsAt => _overlay ? 0.3f : 0.5f;
    float LiveAt => _overlay ? 0.42f : 0.66f;
    static float HeadAt(int i) => i == 0 ? LoadAt : HeadFrom + HeadStep * i;

    /// <summary>여는 움직임에서 지금 어디인지. 닫는 동안에는 거꾸로 흐름</summary>
    float DialTime => _phase == Phase.Shut
        ? Mathf.Max(0f, _shutFrom - Mathf.Max(0f, _t - RowsAway * 0.7f) * DialLength / (_overlay ? SheetShutTime : ShutTime))
        : Mathf.Min(_t, DialLength);

    // ───────────────────────── 상태 ─────────────────────────

    /// <summary>값이 하나라도 바뀌었을 때 (소리 크기 · 감도 등을 바로 적용)</summary>
    public Action onSettingsChanged;
    /// <summary>설정 화면이 나와 있음 (열리고 닫히는 동안 포함)</summary>
    public bool SettingsOpen => Showing && (_phase == Phase.Dial || _phase == Phase.Shut);
    /// <summary>뒤의 화면을 다 가려서 그릴 필요가 없음</summary>
    public bool SettingsCover { get; private set; }
    /// <summary>자동 저장 이름을 쓸 자리 (OnGUI 좌표). 글자 입력은 GameMenu가 이 자리에 IMGUI 칸을 얹어서 받음</summary>
    public Rect? NameField { get; private set; }
    public bool NameFocused { get; set; }

    // 눌리는 곳의 번호. 마우스가 놓인 정도(_warm)를 이 번호로 기억
    const int BackSpot = 6, ResetSpot = 7, LanguageSpot = 8, KeySpot = 10, RowSpot = 30, RowArea = 60, SpotCount = 90;

    struct Spot
    {
        public int id;
        public Rect area;
        public bool round;
        public Action click;
        public Row slider;      // 끌어서 값을 바꾸는 줄
        public float from, to;  // 그 줄에서 가장 작은 값과 큰 값의 x
    }

    readonly List<Spot> _spots = new List<Spot>();
    readonly float[] _warm = new float[SpotCount];
    readonly bool[] _over = new bool[SpotCount];
    readonly float[] _switch = new float[RowArea - RowSpot]; // 스위치 약실에 탄이 들어간 정도
    readonly float[] _chosen = new float[6];                 // 고른 묶음의 탄이 붉어진 정도
    readonly float[] _language = new float[Lang.Names.Length];
    readonly float[] _keyAt = new float[GameKeys.Count];     // 키가 바뀐 때 (잠깐 빛남)
    bool _overlay;          // 일시정지 위에 열림
    int _group, _last = -1; // 지금 묶음, 들어가는 중인 앞 묶음
    float _since = -1f;     // 지금 묶음을 고른 뒤 지난 시간. 0보다 작으면 아직 안 나옴
    float _dial = 90f, _dialFrom, _dialTo = 90f, _dialClock = 99f, _dialLength = 0.3f; // 0번 약실의 각도
    bool _dialLanded = true;
    float _shutFrom, _ask;
    int _wait = -1;         // 새 키를 기다리는 조작
    Spot? _drag;

    // ───────────────────────── 열고 닫기 ─────────────────────────

    /// <summary>일시정지에서 설정을 엶. 닫히면 스스로 꺼짐</summary>
    public void ShowSettings()
    {
        Showing = true;
        _clock = _trauma = 0f;
        _hover = -1;
        _hits.Clear();
        OpenDial(true);
    }

    void OpenDial(bool overlay)
    {
        _overlay = overlay;
        _group = 0;
        _last = -1;
        _since = -1f;
        _dial = _dialFrom = _dialTo = 90f;
        _dialClock = 99f;
        _dialLanded = true;
        _wait = -1;
        _ask = 0f;
        _drag = null;
        _spots.Clear();
        SettingsCover = !overlay;
        Array.Clear(_warm, 0, _warm.Length);
        Array.Clear(_chosen, 0, _chosen.Length);
        for (int i = 0; i < _keyAt.Length; i++) _keyAt[i] = -9f;
        for (int i = 0; i < _language.Length; i++) _language[i] = (int)GameSettings.Language == i ? 1f : 0f;
        for (int g = 0; g < Groups.Length; g++)
            for (int r = 0; r < Groups[g].rows.Length; r++)
                if (Groups[g].rows[r].kind == RowKind.Switch) _switch[g * 4 + r] = Groups[g].rows[r].on() ? 1f : 0f;
        Go(Phase.Dial);
    }

    /// <summary>뒤로 · ESC: 새 키를 기다리는 중이면 그것만 그만두고, 아니면 닫음</summary>
    void CloseDial()
    {
        if (_wait >= 0)
        {
            _wait = -1;
            Play(_start, 0.03f, 0.5f, 0.9f, 0.09f);
            return;
        }
        _shutFrom = DialTime;
        _drag = null;
        NameField = null;
        GameSettings.Save();
        Go(Phase.Shut);
        Play(_start, 0.03f, 0.5f, 0.8f);
    }

    void EndDial()
    {
        if (_overlay) Hide();
        else Go(Phase.Idle);
        onClosed?.Invoke();
    }

    /// <summary>묶음을 고름. 그 탄이 오른쪽 가운데로 오도록 가까운 쪽으로 돎</summary>
    void Turn(int group)
    {
        if (group == _group) return;
        float by = Mathf.DeltaAngle(_dialTo, 90f - 60f * group);
        _last = _group;
        _group = group;
        _since = 0f;
        _dialFrom = _dial;
        _dialTo += by;
        _dialClock = 0f;
        _dialLength = 0.3f + 0.05f * Mathf.Abs(by) / 60f;
        _dialLanded = false;
        NameField = null;
        Play(_start, 0.03f, 0.6f, 1f, 0.1f);
    }

    // ───────────────────────── 입력 ─────────────────────────

    void DialInput(Mouse mouse)
    {
        if (_drag.HasValue)
        {
            if (mouse != null && mouse.leftButton.isPressed) { Slide(_drag.Value); return; }
            _drag = null;
        }
        if (DialTime < LiveAt) return;
        bool click = mouse != null && mouse.leftButton.wasPressedThisFrame;
        var spot = click ? Under(_mouse) : null;

        if (_wait >= 0)
        {
            // 새 키를 기다리는 중: 다른 키나 "처음 값으로"를 누르면 그것을 하고, 실린더나 "뒤로"를 누르면 그만둠. 나머지는 모두 새 키
            if (spot.HasValue && spot.Value.id != KeySpot + _wait)
            {
                if (spot.Value.id == ResetSpot || spot.Value.id >= KeySpot) spot.Value.click();
                else _wait = -1;
                return;
            }
            int code = GameKeys.Pressed();
            if (code != 0) Assign(code);
            return;
        }

        float wheel = mouse != null ? mouse.scroll.ReadValue().y : 0f;
        if (spot.HasValue)
        {
            if (spot.Value.slider == null) spot.Value.click();
            else
            {
                _drag = spot;
                Slide(spot.Value);
            }
        }
        else if (wheel != 0f && _dialClock > _dialLength * 0.7f) Turn((_group + (wheel < 0f ? 1 : 5)) % 6);
    }

    Spot? Under(Vector2 at)
    {
        for (int i = _spots.Count - 1; i >= 0; i--)
            if ((_spots[i].click != null || _spots[i].slider != null) && Inside(_spots[i], at)) return _spots[i];
        return null;
    }

    static bool Inside(in Spot spot, Vector2 at) =>
        spot.round ? (at - spot.area.center).magnitude <= spot.area.width * 0.5f : spot.area.Contains(at);

    void Assign(int code)
    {
        var key = (GameKey)_wait;
        var swapped = GameKeys.Bind(key, code);
        _keyAt[_wait] = _clock;
        if (swapped.HasValue) _keyAt[(int)swapped.Value] = _clock; // 키를 넘겨주고 대신 받은 조작도 같이 빛남
        _wait = -1;
        Play(_bullet, 0.17f, 0.9f);
    }

    void Slide(in Spot spot)
    {
        var row = spot.slider;
        float was = row.value(), share = Seg(_mouse.x, spot.from, spot.to);
        float now = Mathf.Clamp(Mathf.Round(Mathf.Lerp(row.min, row.max, share) / row.step) * row.step, row.min, row.max);
        if (Mathf.Approximately(was, now)) return;
        row.slide(now);
        float notch = (row.max - row.min) / 10f;
        if (Mathf.FloorToInt((now - row.min) / notch + 0.001f) != Mathf.FloorToInt((was - row.min) / notch + 0.001f)) Play(_start, 0.03f, 0.35f, 1.5f, 0.06f);
        onSettingsChanged?.Invoke();
    }

    void Flip(Row row)
    {
        bool on = !row.on();
        row.turn(on);
        Play(_bullet, 0.17f, 0.7f, on ? 1.1f : 0.95f);
        onSettingsChanged?.Invoke();
    }

    void Speak(int language)
    {
        if ((int)GameSettings.Language == language) return;
        GameSettings.Language = (Lang.Id)language;
        Play(_bullet, 0.17f, 0.7f, 1.1f);
        onSettingsChanged?.Invoke();
    }

    // ───────────────────────── 매 프레임 ─────────────────────────

    void StepDial(float dt)
    {
        if (_since >= 0f) _since += dt;
        else if (_phase == Phase.Dial && DialTime >= RowsAt) _since = 0f;

        if (_dialClock < 9f)
        {
            _dialClock += dt;
            _dial = Mathf.Lerp(_dialFrom, _dialTo, Whip(Seg(_dialClock, 0f, _dialLength)));
            if (!_dialLanded && _dialClock > _dialLength * 0.72f)
            {
                _dialLanded = true;
                Shake(0.18f);
                Play(_end, 0.535f, 0.8f);
            }
        }

        Array.Clear(_over, 0, _over.Length);
        if (_drag.HasValue) _over[_drag.Value.id] = true;
        else
            foreach (var spot in _spots)
                if (Inside(spot, _mouse)) _over[spot.id] = true;
        float quick = 1f - Mathf.Exp(-dt * 24f);
        for (int i = 0; i < SpotCount; i++)
        {
            if (_over[i] && _warm[i] < 0.02f && (i < 6 || (i >= KeySpot && i < RowSpot))) Play(_start, 0.03f, 0.35f, 1.25f, 0.07f);
            _warm[i] += ((_over[i] ? 1f : 0f) - _warm[i]) * quick;
        }
        for (int i = 0; i < 6; i++) _chosen[i] += ((_phase == Phase.Dial && i == _group && DialTime >= LiveAt - 0.06f ? 1f : 0f) - _chosen[i]) * quick;
        for (int g = 0; g < Groups.Length; g++)
            for (int r = 0; r < Groups[g].rows.Length; r++)
                if (Groups[g].rows[r].kind == RowKind.Switch)
                    _switch[g * 4 + r] = Mathf.MoveTowards(_switch[g * 4 + r], Groups[g].rows[r].on() ? 1f : 0f, dt / 0.16f);
        for (int i = 0; i < _language.Length; i++) _language[i] = Mathf.MoveTowards(_language[i], (int)GameSettings.Language == i ? 1f : 0f, dt / 0.12f);
        _ask += ((_wait >= 0 ? 1f : 0f) - _ask) * (1f - Mathf.Exp(-dt * 20f));
    }

    void DialEvents()
    {
        if (_phase == Phase.Shut)
        {
            if (!_overlay && _event == 0 && DialTime <= LoadAt) // 설정 탄이 다시 빠짐
            {
                _event++;
                Play(_start, 0.19f, 0.7f);
            }
            return;
        }
        if (_overlay)
        {
            if (Due(0, 0f)) Play(_start, 0.03f, 0.5f, 0.8f);
            if (Due(1, 0.4f)) { Shake(0.25f); Play(_end, 0.535f, 0.7f); }
            return;
        }
        if (Due(0, LoadAt)) { Shake(0.4f); Play(_bullet, 0.17f, 0.9f); }
        for (int i = 1; i < 6; i++) // 구르는 동안 나머지 다섯 발이 차례로 꽂힘
            if (Due(i, HeadAt(i) - 0.01f)) { Shake(0.12f); Play(_bullet, 0.17f, 0.32f + 0.03f * i, 1f + 0.04f * i); }
        if (Due(6, 0.76f)) { Shake(0.2f); Play(_end, 0.535f, 0.7f); }
    }

    // ───────────────────────── 그림 ─────────────────────────

    void DrawDial(PaperCanvas g, in Pose o)
    {
        _spots.Clear();
        NameField = null;
        float t = DialTime, left = (W - g.View.x) * 0.5f, cx, cy, radius, angle, point;
        bool opening = _phase == Phase.Dial;
        if (_overlay)
        {
            // 진홍 종이가 왼쪽에서 쓸고 들어오고 실린더가 그 위를 굴러 옴
            float sheet = Whip(Seg(t, 0f, 0.44f)), roll = Whip(Seg(t, 0.04f, 0.5f)), edge = Mathf.Lerp(left - 90f, W - left + 60f, sheet);
            SettingsCover = edge >= W - left;
            g.Box(left - 900f, -900f, edge + 46f - left + 900f, 2600f, Wine);
            g.Box(left - 900f, -900f, edge - left + 900f, 2600f, Crimson);
            cx = Mathf.Lerp(left - 500f, left + DialX, roll);
            cy = DialY;
            radius = DialRadius;
            angle = _dial - 150f * (1f - roll);
            point = 90f - 150f * (1f - roll);
        }
        else
        {
            float roll = Whip(Seg(t, RollFrom, RollEnd)), kick = opening && t >= LoadAt ? Mathf.Exp(-(t - LoadAt) * 17f) : 0f;
            cx = Mathf.Lerp(RestX, left + DialX, roll) + kick * 18f * (1f - roll);
            cy = Mathf.Lerp(RestY, DialY, roll);
            radius = Mathf.Lerp(RestRadius, DialRadius, roll) * (1f - kick * 0.02f);
            // 첫 화면에서 설정 탄이 꽂힌 왼쪽 약실(270도)이 0번. 어느 묶음에서 닫아도 거기로 돌아감
            float home = 270f + 360f * Mathf.Round((_dial - 270f) / 360f), rest = _angle + 30f;
            angle = Mathf.Lerp(home, _dial, roll) + _angle - _angleTo;
            point = rest + Mathf.DeltaAngle(rest, 90f) * roll; // 가운데 무늬는 고른 약실 쪽을 가리킴
            g.Cover(Crimson);
        }

        DrawRows(g, left);
        DrawCylinder(g, cx, cy, radius, angle, point, 0);
        if (!_overlay) DrawLogo(g, InCubic(Seg(t, 0.02f, 0.2f)));
        bool live = opening && t >= LiveAt;
        for (int i = 0; i < 6; i++) DrawHead(g, i, t, cx, cy, radius, angle, left, live);
        if (!_overlay)
        {
            for (int i = 0; i < 4; i++) DrawRound(g, o, i, cx, cy, radius);
            DrawPopMarks(g);
        }
        DrawBack(g, Land(_overlay ? Seg(t, 0.3f, 0.55f) : Seg(t, 0.6f, 0.85f)), left, live);
        DrawAsk(g, left);
    }

    /// <summary>약실에 꽂힌 탄의 뒤통수. 그 묶음의 이름이 적혀 있음</summary>
    void DrawHead(PaperCanvas g, int i, float t, float cx, float cy, float radius, float angle, float left, bool live)
    {
        float drop = 1f, kick = 0f, bore = radius * Chamber;
        if (!_overlay)
        {
            float at = HeadAt(i);
            if (i == 0) { if (t < at) return; }
            else drop = Seg(t, at - HeadDrop, at);
            if (drop <= 0f) return;
            if (t >= at && _phase == Phase.Dial) kick = Mathf.Exp(-(t - at) * 17f);
        }
        var hole = HoleAt(cx, cy, radius, angle + i * 60f);
        // 화면 밖으로 거의 나간 약실은 닫히므로(DrawCylinder) 탄도 같이 작아짐
        float open = OutQuart(Seg(hole.x + bore - left, 34f, 110f));
        if (open <= 0.02f) return;
        float warm = _warm[i], chosen = _chosen[i], r = bore * open * (Mathf.Lerp(1.42f, 1f, InCubic(drop)) + kick * 0.12f) * (1f + 0.05f * warm);
        float lit = Mathf.Max(warm, chosen);
        if (lit > 0.02f) g.Ring(hole.x, hole.y, r * (0.99f + 0.06f * lit), r * 0.12f * lit, White); // 뒤통수 가장자리에서 바깥으로 자람
        g.Disc(hole.x, hole.y, r, White);
        g.Ring(hole.x, hole.y, r * 0.87f, r * 0.06f, Crimson);
        g.Disc(hole.x, hole.y, r * 0.7f, Color32.Lerp(Ink, Red, chosen));

        var group = Groups[i];
        string name = Lang.T(group.name);
        float size = Fit(g, name, bore * 0.5f, bore * 1.12f);
        // 화면 왼쪽에 걸친 약실에서는 이름이 잘리지 않게 안쪽으로 조금 밀어 줌 (긴 이름은 탄 테두리에 닿지 않는 만큼만)
        float half = g.TextWidth(name, size) * 0.5f;
        float inside = Mathf.Clamp(left + 8f - (hole.x - half), 0f, Mathf.Clamp(bore * 0.66f - half, 0f, bore * 0.16f));
        g.Save();
        g.Translate(hole.x + inside, hole.y);
        g.Scale(r / bore, r / bore);
        g.Text(name, 0f, group.small != null ? -bore * 0.1f : 0f, size, White, 0);
        if (group.small != null) g.Text(group.small, 0f, bore * 0.3f, bore * 0.19f, White, 0, false);
        g.Restore();
        if (live) _spots.Add(new Spot { id = i, area = new Rect(hole.x - bore, hole.y - bore, bore * 2f, bore * 2f), round = true, click = () => Turn(i) });
    }

    /// <summary>실린더 뒤에서 나오고 들어가는 설정 줄</summary>
    void DrawRows(PaperCanvas g, float left)
    {
        if (_since < 0f) return;
        if (_last >= 0 && _since < 0.16f) DrawGroup(g, _last, 9f, InCubic(Seg(_since, 0f, 0.15f)), left, false);
        float away = _phase == Phase.Shut ? InCubic(Mathf.Clamp01(_t / RowsAway)) : 0f;
        if (away < 1f) DrawGroup(g, _group, _since - (_last >= 0 ? 0.13f : 0.1f), away, left, _phase == Phase.Dial && _since > 0.3f);
    }

    /// <summary>실린더 오른쪽 가장자리의 x. 줄은 이 곡선을 따라 시작함</summary>
    static float DialEdge(float y) => DialX + Mathf.Sqrt(Mathf.Max(0f, DialRadius * DialRadius - (y - DialY) * (y - DialY)));

    void DrawGroup(PaperCanvas g, int index, float t, float away, float left, bool live)
    {
        var group = Groups[index];
        float Slid(float order) => left - (1f - Land(Seg(t, order * 0.04f, order * 0.04f + 0.3f))) * 900f - away * 900f;
        if (group.keys)
        {
            for (int i = 0; i <= GameKeys.Count; i++) // 마지막 칸은 "처음 값으로"
            {
                int column = i / 7, line = i % 7;
                float y = 122f + line * 82f, x = column == 1 ? 912f : DialEdge(y) + 30f, end = column == 1 ? RowEnd : 872f;
                g.Save();
                g.Translate(Slid(line * 0.6f + column), 0f);
                if (i == GameKeys.Count) DrawReset(g, x, y, end, left, live);
                else DrawKey(g, i, x, y, end, left, live);
                g.Restore();
            }
            return;
        }
        int n = group.rows.Length;
        float gap = n < 3 ? 170f : 150f;
        for (int i = 0; i < n; i++)
        {
            float y = 364f + (i - (n - 1) * 0.5f) * gap;
            g.Save();
            g.Translate(Slid(i), 0f);
            DrawRow(g, group.rows[i], index * 4 + i, DialEdge(y) + 38f, y, left, live);
            g.Restore();
        }
    }

    void DrawRow(PaperCanvas g, Row row, int slot, float x, float y, float left, bool live)
    {
        int id = RowSpot + slot, area = RowArea + slot;
        float near = Mathf.Max(_warm[id], _warm[area]);
        string name = Lang.T(row.name);
        float size = Fit(g, name, 40f, ControlX - x - 26f);
        g.Save();
        g.Translate(x, y);
        g.Scale(1f + 0.06f * near, 1f + 0.06f * near);
        g.Text(name, 0f, 0f, size, Color32.Lerp(Ink, White, near * 1.5f));
        g.Restore();
        // 스위치는 줄 어디를 눌러도 바뀜
        if (live) AddSpot(area, new Rect(x - 30f, y - 56f, RowEnd - x + 30f, 112f), left, row.kind == RowKind.Switch ? () => Flip(row) : (Action)null);

        switch (row.kind)
        {
            case RowKind.Switch:
            {
                const float r = 36f;
                float cx = ControlX + r, seated = _switch[slot];
                SmallBore(g, cx, y, r, 4f, Pink);
                if (seated > 0.02f)
                {
                    g.Alpha = Seg(seated, 0f, 0.5f);
                    g.CaseHead(cx, y, r * Mathf.Lerp(1.7f, 1f, InCubic(seated)), 1f, SwitchRound);
                    g.Alpha = 1f;
                }
                bool on = row.on();
                g.Text(Lang.T(on ? "켜짐" : "꺼짐"), cx + r + 22f, y, 32f, on ? White : Ink);
                break;
            }
            case RowKind.Slider:
            {
                const float width = 212f, from = ControlX + 14f, to = ControlX + width - 14f;
                float warm = _warm[id], at = Mathf.Lerp(from, to, Mathf.InverseLerp(row.min, row.max, row.value()));
                g.Round(ControlX, y - 13f, width, 26f, 13f, Ink);
                g.Round(ControlX + 5f, y - 8f, Mathf.Max(16f, at - ControlX), 16f, 8f, White);
                g.Disc(at, y, 25f + 3f * warm, Ink);
                g.Disc(at, y, 21f + 3f * warm, White);
                g.Disc(at, y, 12f + 2f * warm, Red);
                DrawValue(g, row.text(), RowEnd, y);
                if (live)
                    _spots.Add(new Spot { id = id, area = new Rect(left + ControlX - 20f, y - 40f, width + 40f, 80f), slider = row, from = left + from, to = left + to });
                break;
            }
            case RowKind.Language:
                for (int i = 0; i < Lang.Names.Length; i++)
                {
                    const float r = 18f;
                    int choice = i;
                    bool on = (int)GameSettings.Language == i;
                    float cx = ControlX + 20f + i * 168f, seated = _language[i];
                    SmallBore(g, cx, y, r, 3.5f, Pink);
                    if (seated > 0.02f)
                    {
                        g.Disc(cx, y, r * seated, White);
                        g.Disc(cx, y, 10f * seated, Red);
                    }
                    g.Text(Lang.Names[i], cx + 30f, y, 34f, on ? White : Color32.Lerp(Ink, White, _warm[LanguageSpot + i]), -1, UiTheme.Face.Black, (Lang.Id)i);
                    if (live) AddSpot(LanguageSpot + i, new Rect(cx - 24f, y - 36f, 162f, 72f), left, () => Speak(choice));
                }
                break;
            case RowKind.Name:
            {
                const float width = RowEnd - ControlX, height = 56f;
                var box = new Rect(ControlX, y - height * 0.5f, width, height);
                float edge = live && NameFocused ? 5f : 4f * near;
                if (edge > 0.1f) g.Round(box.x - edge, box.y - edge, width + edge * 2f, height + edge * 2f, 13f, Ink);
                g.Round(box.x, box.y, width, height, 10f, White);
                string text = GameSettings.AutoSaveName;
                if (string.IsNullOrEmpty(text)) g.Text(SaveSystem.NameOf(SaveSystem.AutoSlot), box.x + NamePad, y, NameFont, Faint, -1, false);
                else if (!live) g.Text(text, box.x + NamePad, y, NameFont, Ink, -1, UiTheme.Face.Bold, Lang.Of(text)); // 자리를 잡으면 입력 칸이 대신 그림
                if (live) NameField = g.ToScreen(new Rect(box.x + left, box.y, width, height));
                break;
            }
        }
    }

    /// <summary>이름 칸의 글자 크기와 왼쪽 여백 (1280×720 기준)</summary>
    public const float NameFont = 25f, NamePad = 20f;
    static readonly Color32 Faint = new Color32(150, 132, 140, 255);
    static readonly Shell SwitchRound = new Shell { name = "", suit = Suit.Diamond, red = true };

    void DrawKey(PaperCanvas g, int i, float x, float y, float end, float left, bool live)
    {
        int id = KeySpot + i;
        bool waiting = _wait == i;
        string name = Lang.T(KeyNames[i]), key = GameKeys.Label((GameKey)i);
        var face = UiTheme.KeyFace(key);
        float warm = _warm[id], fresh = Mathf.Clamp01(1f - (_clock - _keyAt[i]) / 0.7f);
        float width = Mathf.Max(56f, g.TextWidth(key, 25f, face) + 28f), cap = end - width;
        g.Text(name, x, y, Fit(g, name, 27f, cap - x - 14f), Color32.Lerp(Ink, White, Mathf.Max(warm, waiting ? 1f : 0f, fresh) * 1.5f));
        if (waiting) // 새 키를 기다리는 빈 약실
            SmallBore(g, end - 30f, y, 26f, 5f, Color32.Lerp(Pink, White, 0.5f + 0.5f * Mathf.Sin(_clock * 7f)));
        else
        {
            float grow = 1f + 0.16f * fresh, edge = 4f * warm;
            g.Save();
            g.Translate(cap + width * 0.5f, y);
            g.Scale(grow, grow);
            g.Round(-width * 0.5f + 3f, -20f, width, 52f, 10f, Ink);
            if (edge > 0.1f) g.Round(-width * 0.5f - edge, -26f - edge, width + edge * 2f, 52f + edge * 2f, 13f, Ink);
            g.Round(-width * 0.5f, -26f, width, 52f, 10f, Color32.Lerp(White, Red, fresh));
            g.Text(key, 0f, 1f, 25f, Color32.Lerp(Ink, White, fresh), 0, face);
            g.Restore();
        }
        if (live) AddSpot(id, new Rect(x - 10f, y - 38f, end - x + 20f, 76f), left, () =>
        {
            _wait = i;
            Play(_start, 0.19f, 0.6f, 1.1f);
        });
    }

    void DrawReset(PaperCanvas g, float x, float y, float end, float left, bool live)
    {
        float warm = _warm[ResetSpot], width = end - x;
        string name = Lang.T("처음 값으로");
        g.Round(x, y - 27f, width, 54f, 10f, Color32.Lerp(Ink, White, warm));
        g.Text(name, x + width * 0.5f, y, Fit(g, name, 23f, width - 24f), Color32.Lerp(White, Ink, warm), 0);
        if (live) AddSpot(ResetSpot, new Rect(x, y - 27f, width, 54f), left, () =>
        {
            GameKeys.Reset();
            _wait = -1;
            for (int i = 0; i < _keyAt.Length; i++) _keyAt[i] = _clock;
            Play(_end, 0.535f, 0.8f);
        });
    }

    void DrawBack(PaperCanvas g, float e, float left, bool live)
    {
        if (e <= 0f) return;
        const float w = 104f, h = 44f;
        float x = W - left - 136f, y = 26f - (1f - e) * 90f, warm = _warm[BackSpot];
        string name = Lang.T("뒤로");
        g.Round(x + 4f, y + 5f, w, h, 9f, Ink);
        g.Round(x, y, w, h, 9f, Color32.Lerp(White, Ink, warm));
        g.Text(name, x + w * 0.5f, y + h * 0.5f, Fit(g, name, 18f, w - 16f), Color32.Lerp(Ink, White, warm), 0);
        if (live) AddSpot(BackSpot, new Rect(x, y, w, h), 0f, CloseDial);
    }

    /// <summary>키를 바꾸는 동안 아래에 나오는 안내</summary>
    void DrawAsk(PaperCanvas g, float left)
    {
        float e = _phase == Phase.Dial ? _ask : 0f;
        if (e < 0.02f) return;
        string ask = Lang.T("바꿀 키를 누르세요"), cancel = Lang.T("취소");
        float a = g.TextWidth(ask, 20f), b = g.TextWidth(cancel, 16f), width = a + b + 130f, end = width * 0.5f;
        g.Save();
        g.Translate(left + 880f, 682f + (1f - e) * 30f);
        g.Alpha = e;
        g.Round(-end, -26f, width, 52f, 12f, Ink);
        g.Text(ask, -end + 24f, 0f, 20f, White);
        g.Round(end - b - 78f, -13f, 46f, 26f, 6f, Pink);
        g.Text("ESC", end - b - 55f, 0.5f, 15f, Ink, 0, UiTheme.Face.Display);
        g.Text(cancel, end - 22f, 0f, 16f, Pink, 1);
        g.Alpha = 1f;
        g.Restore();
    }

    /// <summary>오른쪽 끝을 맞춘 값. 숫자는 숫자 글꼴, 뒤에 붙는 "초" 같은 말은 본문 글꼴</summary>
    static void DrawValue(PaperCanvas g, string text, float end, float y)
    {
        int cut = 0;
        while (cut < text.Length && text[cut] < 0x80) cut++;
        string number = text.Substring(0, cut), unit = text.Substring(cut);
        if (unit.Length > 0)
        {
            g.Text(unit, end, y, 28f, White, 1);
            end -= g.TextWidth(unit, 28f) + 3f;
        }
        g.Text(number, end, y, 36f, White, 1, UiTheme.Face.Display);
    }

    /// <summary>스위치나 키 자리로 쓰는 작은 빈 약실. 테두리는 작아져도 굵게</summary>
    static void SmallBore(PaperCanvas g, float x, float y, float r, float line, Color32 lip)
    {
        const float full = 104.5f;
        g.Save();
        g.Translate(x, y);
        g.Scale(r / full, r / full);
        g.Bore(0f, 0f, full, Hollow, Deep, lip);
        g.Restore();
        g.Ring(x, y, r + line * 0.5f, line, lip);
    }

    /// <summary>폭 안에 들어가는 글자 크기 (넘치지 않으면 size 그대로)</summary>
    static float Fit(PaperCanvas g, string text, float size, float width) => Mathf.Min(size, size * width / Mathf.Max(1f, g.TextWidth(text, size)));

    void AddSpot(int id, Rect area, float left, Action click)
    {
        area.x += left;
        _spots.Add(new Spot { id = id, area = area, click = click });
    }
}
