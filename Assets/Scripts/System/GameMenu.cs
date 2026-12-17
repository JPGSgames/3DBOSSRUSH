using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 메인메뉴, ESC 메뉴, 설정, 수동/자동 저장을 담당합니다.
/// 플레이를 시작하면 자동으로 생성되므로 씬에 배치할 필요가 없습니다.
/// </summary>
public class GameMenu : MonoBehaviour
{
    enum Screen_ { Main, Cutscene, Playing, Pause, GameOver }
    enum SlotMode { None, Save, Load }

    /// <summary>메뉴가 열려 있으면 게임 조작을 막습니다.</summary>
    public static bool IsOpen { get; private set; }

    Screen_ _screen = Screen_.Main;
    bool _mainSettings;      // 메인메뉴에서 설정을 연 상태
    bool _confirmNewGame;
    SlotMode _slotMode;      // 슬롯 선택 화면
    int _overwriteSlot = -1; // 덮어쓰기 확인 중인 슬롯
    readonly string[] _slotLabels = new string[SaveSystem.ManualSlotCount + 1];

    SimplePlayerMover _player;
    PlayerVitals _vitals;
    PlayerOrbitCamera _camera;
    SaveData _initialState;  // 새 게임용 시작 상태

    float _autoSaveTimer;
    string _message;
    float _messageUntil;

    static readonly string[,] KeyList =
    {
        { "W / A / S / D", "이동" },
        { "Space", "점프 (길게 누르면 높이)" },
        { "C", "슬라이딩 (스태미나 사용)" },
        { "마우스 이동", "시점 회전" },
        { "마우스 휠", "줌 (락온 중: 대상 전환)" },
        { "Tab", "락온 / 해제" },
        { "Q", "빔 (모았다가 발사)" },
        { "ESC", "메뉴 열기 / 닫기" },
    };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        IsOpen = false;
        if (FindFirstObjectByType<SimplePlayerMover>() == null) return; // 플레이어가 없는 씬은 제외
        new GameObject("GameMenu").AddComponent<GameMenu>();
    }

    void Awake()
    {
        _player = FindFirstObjectByType<SimplePlayerMover>();
        _vitals = PlayerVitals.Of(_player);
        _camera = FindFirstObjectByType<PlayerOrbitCamera>();
        SaveSystem.MigrateOldSave();
        GameSettings.Load();
        GameSettings.Apply(_camera);
        _initialState = Capture();
        SetScreen(Screen_.Main);
    }

    void OnDestroy()
    {
        Time.timeScale = 1f;
        IsOpen = false;
    }

    void SetScreen(Screen_ screen)
    {
        _screen = screen;
        IsOpen = screen != Screen_.Playing;
        Time.timeScale = IsOpen ? 0f : 1f;
        _confirmNewGame = false;
        _mainSettings = false;
        _slotMode = SlotMode.None;
        _overwriteSlot = -1;
        UpdateCursor();
    }

    void UpdateCursor()
    {
        if (_screen == Screen_.Cutscene)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            return;
        }
        bool locked = !IsOpen && _camera && _camera.lockCursor && !_camera.requireRightMouse;
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }

    void Update()
    {
        if (_screen == Screen_.Cutscene) return; // 컷신 중 입력(건너뛰기)은 GunIntroCutscene · BossEntrance가 처리

        if (_screen == Screen_.Playing && _vitals.IsDead)
        {
            // 쓰러지는 동안에는 메뉴도 자동 저장도 하지 않음 (쓰러진 채로 저장되지 않게)
            if (_vitals.DownShown) SetScreen(Screen_.GameOver);
            return;
        }

        var kb = Keyboard.current;
        if (kb != null && kb.escapeKey.wasPressedThisFrame)
        {
            if (_slotMode != SlotMode.None)
            {
                // 슬롯 화면에서는 한 단계 뒤로
                if (_overwriteSlot >= 0) _overwriteSlot = -1;
                else _slotMode = SlotMode.None;
            }
            else if (_screen == Screen_.Playing)
            {
                SetScreen(Screen_.Pause);
            }
            else if (_screen == Screen_.Pause)
            {
                GameSettings.Save();
                SetScreen(Screen_.Playing);
            }
            else
            {
                if (_mainSettings) GameSettings.Save();
                _mainSettings = false;
                _confirmNewGame = false;
            }
        }

        if (_screen == Screen_.Playing && GameSettings.AutoSave)
        {
            _autoSaveTimer += Time.deltaTime;
            if (_autoSaveTimer >= GameSettings.AutoSaveInterval) AutoSaveNow();
        }
    }

    void LateUpdate()
    {
        if (IsOpen) UpdateCursor();
    }

    void OnApplicationQuit()
    {
        if (_screen != Screen_.Main && GameSettings.AutoSave && !_vitals.IsDead) AutoSaveNow();
        GameSettings.Save();
    }

    // ───────────────────────── Save / Load ─────────────────────────

    SaveData Capture()
    {
        var data = new SaveData
        {
            playerPosition = _player.transform.position,
            playerRotation = _player.transform.rotation,
            playerDamage = _vitals.DamageTaken,
        };
        if (_camera)
        {
            data.cameraYaw = _camera.yaw;
            data.cameraPitch = _camera.pitch;
            data.cameraDistance = _camera.distance;
        }
        foreach (var boss in BossTarget.All)
            data.bosses.Add(new BossSave { name = boss.name, damageTaken = boss.DamageTaken });
        return data;
    }

    void Restore(SaveData data)
    {
        // CharacterController가 켜져 있으면 위치 이동이 무시될 수 있음
        var cc = _player.GetComponent<CharacterController>();
        cc.enabled = false;
        _player.transform.SetPositionAndRotation(data.playerPosition, data.playerRotation);
        cc.enabled = true;
        _vitals.SetDamage(data.playerDamage);   // 체력 · 스태미나 · 마나도 같이 처음 값으로
        // 총(탄창 · 재장전 · 속성 탄환)과 Q 스킬(쿨타임 · 분신 · 시간 정지)도 처음 상태로
        AcidShot.ClearAll();
        if (_player.TryGetComponent(out PlayerGun gun)) gun.ResetState();
        if (_player.TryGetComponent(out RandomSkill skill)) skill.ResetState();

        foreach (var boss in BossTarget.All)
        {
            var saved = data.bosses.Find(b => b.name == boss.name);
            boss.SetDamage(saved != null ? saved.damageTaken : 0);
        }

        if (_camera)
        {
            _camera.Unlock();
            _camera.yaw = data.cameraYaw;
            _camera.pitch = data.cameraPitch;
            // 예전 기본 거리(6 m)로 저장된 값은 새 기본 거리로 (휠로 바꾼 거리는 그대로)
            if (!Mathf.Approximately(data.cameraDistance, 6f)) _camera.distance = data.cameraDistance;
            _camera.SnapToTarget();
        }
        _autoSaveTimer = 0f;
    }

    void AutoSaveNow()
    {
        _autoSaveTimer = 0f;
        Show(SaveSystem.Write(SaveSystem.AutoSlot, Capture()) ? "자동 저장됨" : "자동 저장에 실패했습니다");
    }

    void SaveToSlot(int slot)
    {
        bool ok = SaveSystem.Write(slot, Capture());
        Show(ok ? $"{SaveSystem.NameOf(slot)}에 저장했습니다" : "저장에 실패했습니다");
        _overwriteSlot = -1;
        RefreshSlotLabels();
    }

    void OpenSlots(SlotMode mode)
    {
        _slotMode = mode;
        _overwriteSlot = -1;
        RefreshSlotLabels();
    }

    // OnGUI는 자주 호출되므로 파일은 화면을 열거나 저장할 때만 읽음
    void RefreshSlotLabels()
    {
        for (int i = 0; i < _slotLabels.Length; i++)
        {
            string state = "비어 있음";
            if (SaveSystem.Has(i))
            {
                var data = SaveSystem.Read(i);
                state = data != null ? data.savedAt : "손상된 파일";
            }
            _slotLabels[i] = $"{SaveSystem.NameOf(i)}    {state}";
        }
    }

    void LoadGame(int slot)
    {
        var data = SaveSystem.Read(slot);
        if (data == null)
        {
            Show("저장 파일을 읽을 수 없습니다");
            return;
        }
        Restore(data);
        SetScreen(Screen_.Playing);
        Show($"{SaveSystem.NameOf(slot)} 불러오기 완료");
    }

    void NewGame()
    {
        Restore(_initialState);

        // 게임 시작 전에 총 컷신 → 보스 등장 연출 → 플레이 시작
        var worm = FindFirstObjectByType<WormBoss>();
        if (worm) worm.Hide(); // 총 컷신 뒤로 보이지 않게
        PlayIntro(() => PlayBossEntrance(worm));
    }

    /// <summary>쓰러진 뒤: 처음 상태로 되돌려 연출 없이 바로 시작</summary>
    void Retry()
    {
        Restore(_initialState);
        FaceBoss(FindFirstObjectByType<WormBoss>());
        StartPlaying();
    }

    /// <summary>보스를 올려다보는 시점으로 맞춤</summary>
    void FaceBoss(WormBoss worm)
    {
        if (!_camera || !worm) return;
        Vector3 to = worm.transform.position - _player.transform.position;
        _camera.yaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
        _camera.pitch = 4f;
        _camera.SnapToTarget();
    }

    /// <summary>현재 위치에서 컷신만 다시 재생 (카메라 조정 확인용)</summary>
    public void ReplayIntro() => PlayIntro(StartPlaying);

    void PlayIntro(System.Action then)
    {
        if (_screen == Screen_.Cutscene || GunIntroCutscene.IsPlaying) return;
        SetScreen(Screen_.Cutscene);
        var cam = _camera ? _camera.GetComponent<Camera>() : Camera.main;
        if (!GunIntroCutscene.Play(cam, _player.transform, then))
            then();
    }

    void PlayBossEntrance(WormBoss worm)
    {
        SetScreen(Screen_.Cutscene);
        FaceBoss(worm); // 연출이 끝나면 이 시점에서 시작
        var cam = _camera ? _camera.GetComponent<Camera>() : Camera.main;
        if (BossEntrance.Play(cam, _player.transform, worm, StartPlaying)) Time.timeScale = 1f; // 돌 · 먼지가 움직이게
        else StartPlaying();
    }

    void StartPlaying()
    {
        SetScreen(Screen_.Playing);
        if (_camera) _camera.SnapToTarget();
    }

    void Quit()
    {
#if UNITY_EDITOR
        // 에디터에서는 플레이 모드 종료 (OnApplicationQuit이 호출됨)
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    void Show(string message)
    {
        _message = message;
        _messageUntil = Time.unscaledTime + 2f;
    }

    // ───────────────────────── UI ─────────────────────────
    // A안 "서브컬처 액션" 스타일 (UiTheme). 크기는 1280×720 기준 값에 _s(화면 배율)를 곱해 씀.
    // GUI.matrix로 통째로 키우면 글자가 흐려지므로, 글자 크기와 칸 크기를 직접 키움.

    const string GameTitle = "3D BOSS RUSH";

    float _s = -1f;          // 지금 화면 배율 (1280×720 = 1)
    GUIStyle _label, _small, _dim, _value, _cell, _sliderTrack, _sliderThumb;
    Texture2D _trackTex, _thumbTex;

    float S(float v) => v * _s;

    void InitStyles(float scale)
    {
        // 화면 크기가 바뀌었거나 텍스처가 해제된 경우(씬 전환 등)에만 다시 만듦
        if (Mathf.Approximately(scale, _s) && _trackTex != null) return;
        _s = scale;

        _label = new GUIStyle(UiTheme.Style(UiTheme.Face.Bold, S(18f), TextAnchor.MiddleLeft, true));
        _label.normal.textColor = UiTheme.Text;
        _small = new GUIStyle(UiTheme.Style(UiTheme.Face.Body, S(16f), TextAnchor.MiddleLeft));
        _small.normal.textColor = UiTheme.Muted;
        _dim = new GUIStyle(UiTheme.Style(UiTheme.Face.Bold, S(13f), TextAnchor.MiddleLeft));
        _dim.normal.textColor = UiTheme.Dim;
        _value = new GUIStyle(UiTheme.Style(UiTheme.Face.Display, S(17f), TextAnchor.MiddleRight));
        _value.normal.textColor = UiTheme.Text;
        _cell = new GUIStyle { margin = new RectOffset(Mathf.RoundToInt(S(5f)), Mathf.RoundToInt(S(5f)), Mathf.RoundToInt(S(4f)), Mathf.RoundToInt(S(4f))) };

        if (_trackTex == null) _trackTex = Solid(new Color(1f, 1f, 1f, 0.2f));
        if (_thumbTex == null) _thumbTex = Solid(UiTheme.Accent);
        _sliderTrack = new GUIStyle { fixedHeight = Mathf.Max(2f, S(4f)) };
        _sliderTrack.normal.background = _trackTex;
        _sliderThumb = new GUIStyle { fixedWidth = S(12f), fixedHeight = S(18f) };
        _sliderThumb.normal.background = _sliderThumb.hover.background = _sliderThumb.active.background = _thumbTex;
        _sliderThumb.margin = new RectOffset(0, 0, 0, 0);
        _sliderThumb.overflow = new RectOffset(0, 0, Mathf.RoundToInt(S(7f)), -Mathf.RoundToInt(S(7f)));
    }

    static Texture2D Solid(Color color)
    {
        var tex = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
        tex.SetPixel(0, 0, color);
        tex.Apply();
        return tex;
    }

    /// <summary>레이아웃 안의 기울어진 버튼</summary>
    bool Button(string text, float height = 46f, UiTheme.ButtonKind kind = UiTheme.ButtonKind.Normal, float width = 0f)
    {
        Rect rect = width > 0f
            ? GUILayoutUtility.GetRect(S(width), S(height), _cell, GUILayout.Width(S(width)), GUILayout.Height(S(height)))
            : GUILayoutUtility.GetRect(S(100f), S(height), _cell, GUILayout.ExpandWidth(true), GUILayout.Height(S(height)));
        return UiTheme.Button(rect, text, kind, _s, S(height >= 52f ? 20f : 17f));
    }

    bool PrimaryButton(string text, float height = 46f) => Button(text, height, UiTheme.ButtonKind.Primary);

    void OnGUI()
    {
        GUI.depth = -100;
        float scale = Mathf.Min(Screen.width / 1280f, Screen.height / 720f);
        InitStyles(scale);
        float w = Screen.width, h = Screen.height;

        if (IsOpen && _screen != Screen_.Cutscene)
        {
            if (_screen == Screen_.Main)
            {
                // 메인메뉴: 뒤의 신전 화면 위에 왼쪽이 짙은 그늘
                GUI.DrawTexture(new Rect(0, 0, w, h), UiTheme.MenuShade);
                // 슬롯 · 설정 · 확인 창은 가운데 판이라 뒤를 한 번 더 어둡게
                if (_slotMode != SlotMode.None || _mainSettings || _confirmNewGame)
                    UiTheme.Fill(new Rect(0, 0, w, h), new Color(UiTheme.Ink.r, UiTheme.Ink.g, UiTheme.Ink.b, 0.55f));
                DrawMain(w, h);
            }
            else
            {
                UiTheme.Fill(new Rect(0, 0, w, h), new Color(UiTheme.Ink.r, UiTheme.Ink.g, UiTheme.Ink.b, 0.72f));
                if (_screen == Screen_.GameOver) DrawGameOver(w, h);
                else DrawPause(w, h);
            }
        }

        if (_message != null && Time.unscaledTime < _messageUntil) DrawToast(w, h);
    }

    /// <summary>오른쪽 아래 알림: 기울어진 어두운 판에 노란 선</summary>
    void DrawToast(float w, float h)
    {
        if (Event.current.type != EventType.Repaint) return;
        var style = UiTheme.Style(UiTheme.Face.Bold, S(16f), TextAnchor.MiddleLeft);
        float width = UiTheme.Width(_message, style) + S(44f);
        var plate = new Rect(w - S(32f) - width, h - S(70f), width, S(40f));
        UiTheme.Skewed(plate, UiTheme.Plate, UiTheme.MenuSkew);
        var old = UiTheme.BeginSkew(plate.center.y, UiTheme.MenuSkew);
        UiTheme.Fill(new Rect(plate.x, plate.y, S(4f), plate.height), UiTheme.Accent);
        UiTheme.EndSkew(old);
        UiTheme.Label(new Rect(plate.x + S(22f), plate.y, width - S(22f), plate.height), _message, style, UiTheme.Text, 0f);
    }

    /// <summary>제목과 판을 한 덩어리로 화면 가운데에 놓고 판 안쪽(여백 뺀) 자리를 돌려줌. 제목은 판 왼쪽 위에 맞춤</summary>
    Rect TitledPanel(float w, float h, string title, float width, float height)
    {
        const float titleArea = 74f;
        width = S(width);
        height = S(height);
        float top = (h - S(titleArea) - height) / 2f;
        var panel = new Rect((w - width) / 2f, top + S(titleArea), width, height);

        if (Event.current.type == EventType.Repaint)
        {
            var titleStyle = UiTheme.Style(title == GameTitle ? UiTheme.Face.DisplayItalic : UiTheme.Face.Black, S(36f), TextAnchor.LowerLeft);
            UiTheme.Label(new Rect(panel.x + S(4f), top, width, S(54f)), title, titleStyle, UiTheme.Text, 0.6f, S(2f));
            UiTheme.Skewed(new Rect(panel.x + S(8f), top + S(60f), S(72f), S(4f)), UiTheme.Accent, 0.6f);

            UiTheme.Fill(panel, UiTheme.Plate);
            UiTheme.Outline(panel, UiTheme.Line, Mathf.Max(1f, S(1f)));
            UiTheme.Fill(new Rect(panel.x, panel.y, S(48f), S(3f)), UiTheme.Accent);
            UiTheme.Fill(new Rect(panel.xMax - S(14f), panel.yMax - S(3f), S(14f), S(3f)), UiTheme.Accent);
        }
        float pad = S(24f), padTop = S(22f);
        return new Rect(panel.x + pad, panel.y + padTop, panel.width - pad * 2f, panel.height - padTop * 2f);
    }

    // 판 높이를 내용에 맞춰 빈 공간이 생기지 않게 함
    float SlotPanelHeight() => _overwriteSlot >= 0 ? 236f : _slotMode == SlotMode.Save ? 430f : 484f;

    void DrawMain(float w, float h)
    {
        if (_slotMode != SlotMode.None)
        {
            GUILayout.BeginArea(TitledPanel(w, h, GameTitle, 560, SlotPanelHeight()));
            DrawSlots();
            GUILayout.EndArea();
        }
        else if (_mainSettings)
        {
            GUILayout.BeginArea(TitledPanel(w, h, "설정", 920, 520));
            GUILayout.BeginHorizontal();
            DrawSettingsColumns();
            GUILayout.EndHorizontal();
            GUILayout.Space(S(12f));
            if (Button("뒤로"))
            {
                GameSettings.Save();
                _mainSettings = false;
            }
            GUILayout.EndArea();
        }
        else if (_confirmNewGame)
        {
            GUILayout.BeginArea(TitledPanel(w, h, GameTitle, 440, 186));
            GUILayout.Label("새 게임을 진행하면\n자동 저장 기록을 덮어씁니다.", _label);
            GUILayout.Space(S(12f));
            GUILayout.BeginHorizontal();
            if (Button("취소")) _confirmNewGame = false;
            if (PrimaryButton("새 게임 시작")) NewGame();
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }
        else DrawHome(w, h);
    }

    /// <summary>메인메뉴 첫 화면: 왼쪽에 큰 제목, 난이도, 번호 붙은 기울어진 메뉴. 오른쪽으로 노란 사선</summary>
    void DrawHome(float w, float h)
    {
        float top = Mathf.Max(0f, (h - S(720f)) * 0.5f);
        float left = S(88f);

        if (Event.current.type == EventType.Repaint)
        {
            // 사선 두 줄 (화면 위아래를 넘게 길게)
            var pivot = new Vector2(S(560f), h * 0.5f);
            var old = GUI.matrix;
            GUIUtility.RotateAroundPivot(14f, pivot);
            UiTheme.Fill(new Rect(pivot.x - S(9f), -h, S(18f), h * 3f), UiTheme.Fade(UiTheme.Accent, 0.9f));
            UiTheme.Fill(new Rect(pivot.x + S(24f), -h, S(3f), h * 3f), UiTheme.Fade(UiTheme.Accent, 0.5f));
            GUI.matrix = old;
            UiTheme.Fill(new Rect(0f, h - S(3f), w * 0.22f, S(3f)), UiTheme.Accent);

            var titleStyle = UiTheme.Style(UiTheme.Face.DisplayItalic, S(76f), TextAnchor.UpperLeft);
            UiTheme.Label(new Rect(left, top + S(86f), S(460f), S(170f)), "3D BOSS\nRUSH", titleStyle, UiTheme.Text, 0.5f, S(3f));
            UiTheme.Skewed(new Rect(left + S(4f), top + S(262f), S(120f), S(4f)), UiTheme.Accent, 0.6f);

            UiTheme.Label(new Rect(left, top + S(330f), S(200f), S(20f)), "난이도", _dim, UiTheme.Dim, 0f);
        }

        // 난이도 탭
        var levels = new[] { Difficulty.Level.Easy, Difficulty.Level.Normal, Difficulty.Level.Hard, Difficulty.Level.VeryHard };
        float[] widths = { 1f, 1f, 1f, 1.3f };
        float tabY = top + S(356f), tabH = S(36f), gap = S(6f), total = S(400f);
        float unit = (total - gap * (levels.Length - 1)) / 4.3f, x = left;
        for (int i = 0; i < levels.Length; i++)
        {
            var rect = new Rect(x, tabY, unit * widths[i], tabH);
            bool on = Difficulty.Current == levels[i];
            if (UiTheme.Button(rect, Difficulty.Name(levels[i]), on ? UiTheme.ButtonKind.Selected : UiTheme.ButtonKind.Normal, _s, S(14f)))
                Difficulty.Current = levels[i];
            x += rect.width + gap;
        }

        // 메뉴
        float y = top + S(414f), itemH = S(52f), step = S(62f);
        if (UiTheme.Button(new Rect(left - S(6f), y, total, itemH), "새 게임", UiTheme.ButtonKind.Primary, _s, S(21f), "01"))
        {
            if (GameSettings.AutoSave && SaveSystem.Has(SaveSystem.AutoSlot)) _confirmNewGame = true;
            else NewGame();
        }
        GUI.enabled = SaveSystem.HasAny;
        if (UiTheme.Button(new Rect(left - S(6f), y + step, total, itemH), "불러오기", UiTheme.ButtonKind.Normal, _s, S(19f), "02"))
            OpenSlots(SlotMode.Load);
        GUI.enabled = true;
        if (UiTheme.Button(new Rect(left - S(6f), y + step * 2f, total, itemH), "설정", UiTheme.ButtonKind.Normal, _s, S(19f), "03"))
            _mainSettings = true;
        if (UiTheme.Button(new Rect(left - S(6f), y + step * 3f, total, itemH), "나가기", UiTheme.ButtonKind.Normal, _s, S(19f), "04"))
            Quit();
    }

    void DrawPause(float w, float h)
    {
        if (_slotMode != SlotMode.None)
        {
            GUILayout.BeginArea(TitledPanel(w, h, "일시정지", 560, SlotPanelHeight()));
            DrawSlots();
            GUILayout.EndArea();
            return;
        }

        // 왼쪽: 게임 메뉴, 가운데와 오른쪽: 설정
        GUILayout.BeginArea(TitledPanel(w, h, "일시정지", 1150, 500));
        GUILayout.BeginHorizontal();
        DrawPauseActions();
        VerticalDivider();
        DrawSettingsColumns();
        GUILayout.EndHorizontal();
        GUILayout.EndArea();
    }

    void DrawGameOver(float w, float h)
    {
        bool slots = _slotMode != SlotMode.None;
        GUILayout.BeginArea(slots
            ? TitledPanel(w, h, "쓰러졌습니다", 560, SlotPanelHeight())
            : TitledPanel(w, h, "쓰러졌습니다", 380, 236));
        if (slots) DrawSlots();
        else
        {
            if (PrimaryButton("다시 도전", 52f)) Retry();
            GUI.enabled = SaveSystem.HasAny;
            if (Button("불러오기", 52f)) OpenSlots(SlotMode.Load);
            GUI.enabled = true;
            if (Button("메인메뉴로", 52f)) SetScreen(Screen_.Main);
        }
        GUILayout.EndArea();
    }

    void DrawPauseActions()
    {
        GUILayout.BeginVertical(GUILayout.Width(S(200f)));
        if (PrimaryButton("계속하기", 52f))
        {
            GameSettings.Save();
            SetScreen(Screen_.Playing);
        }
        if (Button("저장하기", 52f)) OpenSlots(SlotMode.Save);
        GUI.enabled = SaveSystem.HasAny;
        if (Button("불러오기", 52f)) OpenSlots(SlotMode.Load);
        GUI.enabled = true;

        GUILayout.Space(S(8f));
        Divider();
        if (Button("메인메뉴로", 52f))
        {
            if (GameSettings.AutoSave) AutoSaveNow();
            GameSettings.Save();
            SetScreen(Screen_.Main);
        }
        if (Button("게임 종료", 52f)) Quit();
        GUILayout.Label(GameSettings.AutoSave ? "나갈 때 자동 저장" : "나갈 때 저장 안 함", _dim, GUILayout.Height(S(28f)));
        GUILayout.EndVertical();
    }

    void DrawSlots()
    {
        bool saving = _slotMode == SlotMode.Save;
        Header(saving ? "저장할 슬롯을 선택하세요" : "불러올 슬롯을 선택하세요");

        if (_overwriteSlot >= 0)
        {
            GUILayout.Label($"{_slotLabels[_overwriteSlot]}\n이 슬롯을 덮어쓸까요?", _label);
            GUILayout.Space(S(12f));
            GUILayout.BeginHorizontal();
            bool cancel = Button("취소");
            bool overwrite = PrimaryButton("덮어쓰기");
            GUILayout.EndHorizontal();
            if (cancel) _overwriteSlot = -1;
            else if (overwrite) SaveToSlot(_overwriteSlot);
            return;
        }

        // 자동 저장 슬롯은 불러오기에서만 표시
        for (int i = saving ? 1 : SaveSystem.AutoSlot; i <= SaveSystem.ManualSlotCount; i++)
        {
            GUI.enabled = saving || SaveSystem.Has(i);
            if (Button(_slotLabels[i], 48f))
            {
                if (!saving) LoadGame(i);
                else if (SaveSystem.Has(i)) _overwriteSlot = i;
                else SaveToSlot(i);
            }
            GUI.enabled = true;
        }

        GUILayout.Space(S(8f));
        if (Button("뒤로")) _slotMode = SlotMode.None;
    }

    /// <summary>작은 제목 + 노란 점 + 가는 선</summary>
    void Header(string text)
    {
        Rect rect = GUILayoutUtility.GetRect(S(100f), S(28f), GUILayout.ExpandWidth(true), GUILayout.Height(S(28f)));
        if (Event.current.type == EventType.Repaint)
        {
            UiTheme.Skewed(new Rect(rect.x + S(2f), rect.center.y - S(5f), S(4f), S(10f)), UiTheme.Accent, UiTheme.MenuSkew);
            UiTheme.Label(new Rect(rect.x + S(14f), rect.y, rect.width, rect.height), text, UiTheme.Style(UiTheme.Face.Black, S(16f)), UiTheme.Text, 0f);
        }
        Divider();
    }

    void Divider()
    {
        Rect line = GUILayoutUtility.GetRect(1f, Mathf.Max(1f, S(1f)), GUILayout.ExpandWidth(true));
        if (Event.current.type == EventType.Repaint) UiTheme.Fill(line, new Color(1f, 1f, 1f, 0.14f));
        GUILayout.Space(S(8f));
    }

    void VerticalDivider()
    {
        GUILayout.Space(S(14f));
        Rect line = GUILayoutUtility.GetRect(Mathf.Max(1f, S(1f)), 1f, GUILayout.Width(Mathf.Max(1f, S(1f))), GUILayout.ExpandHeight(true));
        if (Event.current.type == EventType.Repaint) UiTheme.Fill(line, new Color(1f, 1f, 1f, 0.14f));
        GUILayout.Space(S(14f));
    }

    /// <summary>모든 설정을 한 화면에 두 단으로 표시 (가로 배치 안에서 호출)</summary>
    void DrawSettingsColumns()
    {
        GUI.changed = false;

        GUILayout.BeginVertical(GUILayout.Width(S(440f)));
        Header("화면");
        GameSettings.Fullscreen = Toggle("전체 화면", GameSettings.Fullscreen);
        GameSettings.VSync = Toggle("수직 동기화", GameSettings.VSync);
        GUILayout.Space(S(6f));
        Header("조작");
        GameSettings.MouseSensitivity = Slider("마우스 감도", GameSettings.MouseSensitivity, 0.02f, 0.5f,
            GameSettings.MouseSensitivity.ToString("0.00"));
        GameSettings.InvertY = Toggle("상하 반전", GameSettings.InvertY);
        GUILayout.Space(S(6f));
        Header("저장");
        GameSettings.AutoSave = Toggle("자동 저장", GameSettings.AutoSave);
        GameSettings.AutoSaveInterval = Mathf.Round(Slider("자동 저장 간격", GameSettings.AutoSaveInterval, 10f, 300f,
            $"{GameSettings.AutoSaveInterval:0}초") / 10f) * 10f;
        GUILayout.EndVertical();

        VerticalDivider();

        GUILayout.BeginVertical(GUILayout.Width(S(380f)));
        Header("소리");
        GameSettings.MasterVolume = Slider("전체 음량", GameSettings.MasterVolume, 0f, 1f,
            $"{Mathf.RoundToInt(GameSettings.MasterVolume * 100)}%");
        GUILayout.Space(S(8f));
        Header("키 설정 (보기 전용)");
        for (int i = 0; i < KeyList.GetLength(0); i++)
        {
            GUILayout.BeginHorizontal(GUILayout.Height(S(32f)));
            GUILayout.Label(KeyList[i, 0], _small, GUILayout.Width(S(140f)), GUILayout.Height(S(32f)));
            GUILayout.Label(KeyList[i, 1], _small, GUILayout.Height(S(32f)));
            GUILayout.EndHorizontal();
        }
        GUILayout.EndVertical();

        if (GUI.changed) GameSettings.Apply(_camera);
    }

    float Slider(string name, float value, float min, float max, string valueText)
    {
        GUILayout.BeginHorizontal(GUILayout.Height(S(38f)));
        GUILayout.Label(name, _label, GUILayout.Width(S(150f)), GUILayout.Height(S(38f)));
        Rect rect = GUILayoutUtility.GetRect(S(100f), S(38f), GUILayout.ExpandWidth(true), GUILayout.Height(S(38f)));
        var track = new Rect(rect.x, rect.center.y - _sliderTrack.fixedHeight * 0.5f, rect.width, _sliderTrack.fixedHeight);
        if (Event.current.type == EventType.Repaint)
            UiTheme.Fill(new Rect(track.x, track.y, track.width * Mathf.InverseLerp(min, max, value), track.height), UiTheme.Fade(UiTheme.Accent, 0.55f));
        value = GUI.HorizontalSlider(track, value, min, max, _sliderTrack, _sliderThumb);
        GUILayout.Space(S(16f));
        GUILayout.Label(valueText, _value, GUILayout.Width(S(80f)), GUILayout.Height(S(38f)));
        GUILayout.EndHorizontal();
        return value;
    }

    bool Toggle(string name, bool value)
    {
        GUILayout.BeginHorizontal(GUILayout.Height(S(38f)));
        GUILayout.Label(name, _label, GUILayout.Width(S(150f)), GUILayout.Height(S(38f)));
        if (Button(value ? "켜짐" : "꺼짐", 32f, value ? UiTheme.ButtonKind.Selected : UiTheme.ButtonKind.Normal, 120f))
        {
            value = !value;
            GUI.changed = true;
        }
        GUILayout.EndHorizontal();
        return value;
    }
}
