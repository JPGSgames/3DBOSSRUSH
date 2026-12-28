using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 메인메뉴, ESC 메뉴, 설정, 수동/자동 저장을 담당합니다.
/// 플레이를 시작하면 자동으로 생성되므로 씬에 배치할 필요가 없습니다.
/// </summary>
public class GameMenu : MonoBehaviour
{
    enum Screen_ { Main, Cutscene, Playing, Pause, Result }
    enum SlotMode { None, Save, Load }

    /// <summary>메뉴가 열려 있으면 게임 조작을 막습니다.</summary>
    public static bool IsOpen { get; private set; }

    Screen_ _screen = Screen_.Main;
    CylinderMenu _cylinder;  // 메인메뉴 첫 화면 (실린더와 탄)
    LoadingScreen _loading;  // 게임을 켠 직후와 저장한 게임을 불러올 때 덮는 검은 화면
    ResultScreen _result;    // 보스를 잡았을 때 · 쓰러졌을 때의 결과 연출과 통계
    MusicPlayer _music;
    bool _mainSettings;      // 메인메뉴에서 설정을 연 상태
    bool _comfort;           // 설정 안의 "멀미 · 번쩍임 줄이기"를 연 상태 (메인메뉴 · 일시정지 공통)
    SlotMode _slotMode;      // 슬롯 선택 화면
    int _pickedSlot = -1;    // 저장할 이름을 정하는 중인 슬롯 (이미 저장이 있으면 덮어쓰기 확인도 같이)
    string _saveTitle = "";  // 그 슬롯에 붙일 이름
    bool _focusTitle;        // 이름 칸을 막 열었음: 바로 글자를 칠 수 있게 입력 칸을 고름
    float _restartAskedAt = -10f; // 일시정지의 "다시 시작"을 한 번 누른 때 (잠깐 안에 한 번 더 누르면 처음부터)
    const float RestartConfirmTime = 3f;
    const string SaveTitleControl = "saveTitle", AutoSaveNameControl = "autoSaveName";
    readonly string[] _slotStates = new string[SaveSystem.ManualSlotCount + 1];
    readonly string[] _slotTitles = new string[SaveSystem.ManualSlotCount + 1];

    SimplePlayerMover _player;
    PlayerVitals _vitals;
    PlayerOrbitCamera _camera;
    SaveData _initialState;  // 새 게임용 시작 상태

    float _autoSaveTimer;
    float _winScaled, _winUnscaled; // 보스가 모두 쓰러진 뒤 지난 시간 (게임 시간 · 실제 시간)

    // 승리 결과는 보스 처치 슬로모션(실제 시간 약 2.5초)과 쓰러지는 동작(게임 시간 1.3초)이 끝나고 잠깐 쉰 뒤에 시작 (임시 값)
    const float WinAfterSlowMo = 2.5f, WinAfterFall = 1.3f, WinBeat = 0.35f;
    string _message;
    float _messageUntil;

    static readonly string[,] KeyList =
    {
        { "W A S D / Shift", "이동 / 빠르게 달리기" },
        { "Space", "점프 (길게 누르면 높이)" },
        { "C", "슬라이딩 (스태미나 사용)" },
        { "마우스 이동 / 휠", "시점 / 거리" },
        { "왼쪽 클릭 / R", "발사 / 재장전" },
        { "오른쪽 클릭", "조준 (누르고 있는 동안)" },
        { "Q", "무작위 스킬 (마나 절반 사용)" },
        { "T", "속성 탄환 끄기 / 켜기 (얻으면 자동 켜짐)" },
        { "E", "쓰러진 데스웜 눈에 카드 던지기 (얼굴 앞)" },
        { "ESC", "메뉴 열기 / 닫기" },
    };
    const float PauseMusic = 0.5f; // 일시정지 동안 전투 곡의 크기 배율 (임시 값)
    const float KeyRow = 24f; // 한 줄 높이. 메인메뉴 설정 판(SettingsPanelHeight)에서 10줄까지 "뒤로" 버튼과 겹치지 않는 값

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

        UiTheme.PrepareSuits();
        _cylinder = gameObject.AddComponent<CylinderMenu>();
        _cylinder.overwritesSave = () => GameSettings.AutoSave && SaveSystem.Has(SaveSystem.AutoSlot);
        _cylinder.onNewGame = () => NewGame(true);
        _cylinder.onOpen = round =>
        {
            if (round == CylinderMenu.Settings) _mainSettings = true;
            else OpenSlots(SlotMode.Load);
        };
        _cylinder.onClosed = () =>
        {
            _mainSettings = false;
            _comfort = false;
            _slotMode = SlotMode.None;
        };
        _cylinder.onQuit = Quit;
        _loading = gameObject.AddComponent<LoadingScreen>();
        _result = gameObject.AddComponent<ResultScreen>();
        _music = gameObject.AddComponent<MusicPlayer>();
        _result.onRetry = () =>
        {
            _result.Hide();
            Retry();
        };
        _result.onMenu = () =>
        {
            _result.Hide();
            SetScreen(Screen_.Main);
        };
        foreach (var boss in BossTarget.All) _music.Prepare(boss.music); // 등장하는 순간 멈칫하지 않게
        SetScreen(Screen_.Main);
        _cylinder.Locked = true; // 로딩 화면 뒤에서 미리 그려 두되 입력은 받지 않음
        RenderBudget.HideWorld(MainCamera, false);
        // 로딩 화면이 덮은 동안에는 뒤에서 신전을 한 번 그려 둠 (첫 전투 화면에서 셰이더를 준비하느라 멈칫하지 않게)
        _loading.Run(true, _loading.Warm(_player.gameObject), () =>
        {
            _cylinder.Locked = false;
            if (_screen == Screen_.Main) RenderBudget.HideWorld(MainCamera, true);
        });
    }

    Camera MainCamera => _camera ? _camera.GetComponent<Camera>() : Camera.main;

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
        _mainSettings = false;
        _comfort = false;
        _slotMode = SlotMode.None;
        _pickedSlot = -1;
        _restartAskedAt = -10f;
        GUIUtility.keyboardControl = 0; // 닫힌 화면의 글자 칸에 입력이 남지 않게
        RenderBudget.HideWorld(MainCamera, screen == Screen_.Main);
        if (screen == Screen_.Main) _cylinder.Show();
        else if (screen == Screen_.Playing) _cylinder.Hide(); // 컷신으로 넘어갈 때는 발사 연출이 위에 남아 있다가 스스로 꺼짐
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
        Cursor.visible = !locked && !_loading.Showing;
    }

    void Update()
    {
        UpdateMusic();
        if (_loading.Showing) return;
        if (_screen == Screen_.Cutscene) return; // 컷신 중 입력(건너뛰기)은 GateEntrance · GunIntroCutscene · BossEntrance가 처리

        if (_screen == Screen_.Playing && _vitals.IsDead)
        {
            // 쓰러지는 동안에는 메뉴도 자동 저장도 하지 않음 (쓰러진 채로 저장되지 않게).
            // 쓰러지는 순간부터 소리가 먹먹해지고, 동작이 끝나면 패배 결과
            _result.BeginLead(_vitals.downTime);
            if (_vitals.DownShown) ShowResult(false);
            return;
        }

        if (_screen == Screen_.Playing && BossTarget.AllDefeated)
        {
            // 보스를 다 잡음: 시간은 더 세지 않고, 슬로모션과 쓰러지는 동작이 끝나면 승리 결과 (그 사이 되살아나면 다시 셈)
            _winScaled += Time.deltaTime;
            _winUnscaled += Time.unscaledDeltaTime;
            if (_winUnscaled >= WinAfterSlowMo + WinBeat && _winScaled >= WinAfterFall + WinBeat) ShowResult(true);
            return;
        }
        _winScaled = _winUnscaled = 0f;
        if (_screen == Screen_.Playing) RunStats.Tick(Time.unscaledDeltaTime);

        var kb = Keyboard.current;
        if (kb != null && kb.escapeKey.wasPressedThisFrame)
        {
            if (_comfort && _slotMode == SlotMode.None)
            {
                _comfort = false; // 설정으로 한 단계 뒤로
            }
            else if (_screen == Screen_.Main)
            {
                CloseMainPanel();
            }
            else if (_slotMode != SlotMode.None)
            {
                // 슬롯 화면에서는 한 단계 뒤로
                if (_pickedSlot >= 0) _pickedSlot = -1;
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
        }

        if (_screen == Screen_.Playing && GameSettings.AutoSave)
        {
            _autoSaveTimer += Time.deltaTime;
            if (_autoSaveTimer >= GameSettings.AutoSaveInterval) AutoSaveNow();
        }
    }

    /// <summary>지금 화면과 전투 상황에 맞는 곡을 알려 줌. 로비 곡은 메인메뉴에서만, 전투 곡은 보스마다 다름(BossTarget.music)</summary>
    void UpdateMusic()
    {
        if (_screen == Screen_.Main || _loading.Showing)
        {
            _music.Want(_loading.Showing ? null : MusicPlayer.Lobby);
            return;
        }

        BossTarget boss = null;
        if (_screen != Screen_.Result && !_vitals.IsDead)
            boss = BossTarget.All.Find(b => b && b.isActiveAndEnabled && !b.IsDead && !string.IsNullOrEmpty(b.music));
        // 등장 연출: 솟는 순간 드럼과 베이스로 시작하고, 포효가 끝나면 나머지 악기가 들어옴
        bool cutscene = _screen == Screen_.Cutscene;
        if (!boss || (cutscene && BossEntrance.Clock < BossEntrance.BurstAt - MusicPlayer.Lead))
        {
            _music.Want(null);
            return;
        }
        bool band = cutscene ? BossEntrance.Clock >= BossEntrance.RoarEnd : !boss.stunned; // 기절한 동안은 드럼과 베이스만
        _music.Want(boss.music, boss.musicBar, band, band && boss.InDanger, _screen == Screen_.Pause ? PauseMusic : 1f);
    }

    /// <summary>메인메뉴의 설정 · 불러오기 판을 닫음. 탄이 약실에서 다시 빠져나옴</summary>
    void CloseMainPanel()
    {
        if (_mainSettings) GameSettings.Save();
        _cylinder.Close();
    }

    void LateUpdate()
    {
        if (IsOpen) UpdateCursor();
    }

    void OnApplicationQuit()
    {
        if (_screen != Screen_.Main && _screen != Screen_.Result && GameSettings.AutoSave && !_vitals.IsDead && !BossTarget.AllDefeated) AutoSaveNow();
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
            difficulty = (int)Difficulty.Current,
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
        // 지렁이에 매달린 채 저장된 예전 파일은 몸이 기울어 있으므로 똑바로 세움
        var facing = Quaternion.Euler(0f, data.playerRotation.eulerAngles.y, 0f);
        // CharacterController가 켜져 있으면 위치 이동이 무시될 수 있음
        var cc = _player.GetComponent<CharacterController>();
        cc.enabled = false;
        _player.transform.SetPositionAndRotation(data.playerPosition, facing);
        cc.enabled = true;
        _vitals.SetDamage(data.playerDamage);   // 체력 · 스태미나 · 마나도 같이 처음 값으로
        // 총(탄창 · 재장전 · 속성 탄환)과 Q 스킬(쿨타임 · 분신 · 시간 정지)도 처음 상태로
        AcidShot.ClearAll();
        HealPickup.ClearAll();
        if (_player.TryGetComponent(out PlayerGun gun)) gun.ResetState();
        if (_player.TryGetComponent(out RandomSkill skill)) skill.ResetState();
        if (_player.TryGetComponent(out EyeCardThrow card)) card.ResetState();

        foreach (var boss in BossTarget.All)
        {
            var saved = data.bosses.Find(b => b.name == boss.name);
            boss.SetDamage(saved != null ? saved.damageTaken : 0);
        }

        if (_camera)
        {
            _camera.yaw = data.cameraYaw;
            _camera.pitch = data.cameraPitch;
            // 예전 기본 거리(6 m)로 저장된 값은 새 기본 거리로 (휠로 바꾼 거리는 그대로)
            if (!Mathf.Approximately(data.cameraDistance, 6f)) _camera.distance = data.cameraDistance;
            _camera.SnapToTarget();
        }
        _autoSaveTimer = 0f;
        _winScaled = _winUnscaled = 0f;
        RunStats.Reset();   // 결과 화면의 기록은 새 게임 · 다시 도전 · 불러오기 때마다 처음부터
        _result.Hide();
    }

    /// <summary>승리 · 패배 결과 연출과 통계를 띄움 (게임은 멈춤)</summary>
    void ShowResult(bool win)
    {
        SetScreen(Screen_.Result);
        _result.Play(win);
    }

    void AutoSaveNow()
    {
        _autoSaveTimer = 0f;
        var data = Capture();
        data.title = GameSettings.AutoSaveName.Trim(); // 설정에서 정한 이름 (비어 있으면 "자동 저장")
        Show(SaveSystem.Write(SaveSystem.AutoSlot, data) ? "자동 저장됨" : "자동 저장에 실패했습니다");
    }

    void SaveToSlot(int slot)
    {
        var data = Capture();
        data.title = _saveTitle.Trim();
        bool ok = SaveSystem.Write(slot, data);
        Show(ok ? $"{SaveSystem.TitleOf(slot, data)}에 저장했습니다" : "저장에 실패했습니다");
        _pickedSlot = -1;
        RefreshSlotStates();
    }

    /// <summary>저장할 슬롯을 고름: 이름을 정하는 단계로 (이미 저장이 있으면 그 이름을 그대로 채워 둠)</summary>
    void PickSlot(int slot)
    {
        _pickedSlot = slot;
        var data = SaveSystem.Has(slot) ? SaveSystem.Read(slot) : null;
        _saveTitle = data != null && data.title != null ? data.title.Trim() : "";
        _focusTitle = true;
    }

    void OpenSlots(SlotMode mode)
    {
        _slotMode = mode;
        _pickedSlot = -1;
        RefreshSlotStates();
    }

    // OnGUI는 자주 호출되므로 파일은 화면을 열거나 저장할 때만 읽음
    void RefreshSlotStates()
    {
        for (int i = 0; i < _slotStates.Length; i++)
        {
            string state = "비어 있음", title = SaveSystem.NameOf(i);
            if (SaveSystem.Has(i))
            {
                var data = SaveSystem.Read(i);
                state = data != null ? SaveSystem.DetailOf(data) : "손상된 파일"; // 난이도와 저장한 때
                title = SaveSystem.TitleOf(i, data);
            }
            _slotStates[i] = state;
            _slotTitles[i] = title;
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
        _cylinder.Locked = true;
        _loading.Run(false, LoadingScreen.Once(() =>
        {
            // 받은 피해는 저장한 난이도의 보스 체력 기준이므로 난이도부터 맞춤 (새 게임 · 다시 도전은 메뉴에서 고른 난이도 그대로)
            if (System.Enum.IsDefined(typeof(Difficulty.Level), data.difficulty)) Difficulty.Current = (Difficulty.Level)data.difficulty;
            Restore(data);
        }), () =>
        {
            _cylinder.Locked = false;
            SetScreen(Screen_.Playing);
            if (_camera) _camera.SnapToTarget();
            Show($"{SaveSystem.TitleOf(slot, data)} 불러오기 완료");
        });
    }

    /// <summary>fromShot: 메인메뉴의 발사 연출에 이어서 시작</summary>
    void NewGame(bool fromShot)
    {
        Restore(_initialState);

        // 게임 시작 전에 문으로 들어오는 컷신 → 총 컷신 → 보스 등장 연출 → 플레이 시작
        var worm = FindFirstObjectByType<WormBoss>();
        if (worm) worm.Hide(); // 컷신 뒤로 보이지 않게
        void Boss() => PlayBossEntrance(worm);
        if (!PlayGate(Boss, fromShot)) PlayIntro(Boss, fromShot);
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

    /// <summary>문으로 들어오는 컷신. 끊지 않고 총 컷신까지 이어진 뒤 then을 부름. 에셋이 없으면 false</summary>
    bool PlayGate(System.Action then, bool fromShot)
    {
        if (_screen == Screen_.Cutscene || GunIntroCutscene.IsPlaying) return false;
        var before = _screen;
        SetScreen(Screen_.Cutscene);
        if (!GateEntrance.Play(MainCamera, _player.transform, then, fromShot))
        {
            SetScreen(before);
            return false;
        }
        Time.timeScale = 1f; // 먼지가 움직이게
        return true;
    }

    void PlayIntro(System.Action then, bool fromShot = false)
    {
        if (_screen == Screen_.Cutscene || GunIntroCutscene.IsPlaying) return;
        SetScreen(Screen_.Cutscene);
        if (!GunIntroCutscene.Play(MainCamera, _player.transform, then, fromShot))
            then();
    }

    void PlayBossEntrance(WormBoss worm)
    {
        SetScreen(Screen_.Cutscene);
        FaceBoss(worm); // 연출이 끝나면 이 시점에서 시작
        if (BossEntrance.Play(MainCamera, _player.transform, worm, StartPlaying)) Time.timeScale = 1f; // 돌 · 먼지가 움직이게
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
    // 리볼버 스타일 (UiTheme): 흰 트럼프 카드 판에 검은 글자, 진홍 포인트. 크기는 1280×720 기준 값에 _s(화면 배율)를 곱해 씀.
    // GUI.matrix로 통째로 키우면 글자가 흐려지므로, 글자 크기와 칸 크기를 직접 키움.

    float _s = -1f;          // 지금 화면 배율 (1280×720 = 1)
    GUIStyle _label, _small, _dim, _value, _cell, _sliderTrack, _sliderThumb, _field;

    float S(float v) => v * _s;

    void InitStyles(float scale)
    {
        // 화면 크기가 바뀌었을 때만 다시 만듦
        if (Mathf.Approximately(scale, _s) && _label != null) return;
        _s = scale;

        _label = new GUIStyle(UiTheme.Style(UiTheme.Face.Bold, S(18f), TextAnchor.MiddleLeft, true));
        _label.normal.textColor = UiTheme.Ink;
        _small = new GUIStyle(UiTheme.Style(UiTheme.Face.Body, S(16f), TextAnchor.MiddleLeft));
        _small.normal.textColor = UiTheme.CardSub;
        _dim = new GUIStyle(UiTheme.Style(UiTheme.Face.Bold, S(13f), TextAnchor.MiddleLeft));
        _dim.normal.textColor = UiTheme.CardSub;
        _value = new GUIStyle(UiTheme.Style(UiTheme.Face.Display, S(17f), TextAnchor.MiddleRight));
        _value.normal.textColor = UiTheme.Ink;
        _cell = new GUIStyle { margin = new RectOffset(Mathf.RoundToInt(S(5f)), Mathf.RoundToInt(S(5f)), Mathf.RoundToInt(S(4f)), Mathf.RoundToInt(S(4f))) };
        // 글자 입력 칸: 바탕은 TextBox에서 직접 그리고, 글자만 먹색으로
        _field = new GUIStyle(UiTheme.Style(UiTheme.Face.Bold, S(18f), TextAnchor.MiddleLeft))
        {
            clipping = TextClipping.Clip,
            padding = new RectOffset(Mathf.RoundToInt(S(14f)), Mathf.RoundToInt(S(14f)), 0, 0),
        };
        _field.normal.textColor = _field.hover.textColor = _field.focused.textColor = _field.active.textColor = UiTheme.Ink;

        // 슬라이더의 줄과 ♦ 손잡이는 Slider에서 직접 그림
        _sliderTrack = new GUIStyle { fixedHeight = S(24f) };
        _sliderThumb = new GUIStyle { fixedWidth = S(24f), fixedHeight = S(24f) };
    }

    /// <summary>레이아웃 안의 버튼</summary>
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
        if (_loading.Showing && Event.current.type != EventType.Repaint && Event.current.type != EventType.Layout) return; // 뒤의 버튼이 눌리지 않게
        float scale = Mathf.Min(Screen.width / 1280f, Screen.height / 720f);
        InitStyles(scale);
        float w = Screen.width, h = Screen.height;

        _cylinder.Present();
        _result.Present();
        if (IsOpen && _screen != Screen_.Cutscene && _screen != Screen_.Result)
        {
            if (_screen == Screen_.Main) DrawMainPanel(w, h);
            else
            {
                UiTheme.Fill(new Rect(0, 0, w, h), UiTheme.Fade(UiTheme.Ink, 0.72f));
                DrawPause(w, h);
            }
        }

        if (_message != null && Time.unscaledTime < _messageUntil) DrawToast(w, h);
        _loading.Present();
    }

    /// <summary>오른쪽 위 알림: 작은 카드 한 장 (오른쪽 아래는 탄창 자리)</summary>
    void DrawToast(float w, float h)
    {
        if (Event.current.type != EventType.Repaint) return;
        var style = UiTheme.Style(UiTheme.Face.Bold, S(16f), TextAnchor.MiddleLeft);
        float width = UiTheme.Width(_message, style) + S(64f);
        var plate = new Rect(w - S(32f) - width, S(32f), width, S(42f));
        UiTheme.Card(new Rect(plate.x + S(4f), plate.y + S(5f), plate.width, plate.height), UiTheme.Crimson, S(8f));
        UiTheme.Card(plate, Color.white, S(8f));
        UiTheme.DrawSuit(PaperCanvas.Suit.Spade, new Vector2(plate.x + S(24f), plate.center.y), S(20f), UiTheme.Ink);
        UiTheme.Label(new Rect(plate.x + S(44f), plate.y, width - S(44f), plate.height), _message, style, UiTheme.Ink, 0f);
    }

    /// <summary>
    /// 화면 가운데에 흰 카드 한 장을 놓고 제목 아래 안쪽 자리를 돌려줌.
    /// 왼쪽 위와 오른쪽 아래 귀퉁이에 카드 무늬, 뒤에 색종이 그림자.
    /// </summary>
    Rect TitledPanel(float w, float h, string title, float width, float height, PaperCanvas.Suit suit, Color shadow)
    {
        const float titleArea = 62f;
        width = S(width);
        height = S(height + titleArea);
        var panel = new Rect((w - width) / 2f, (h - height) / 2f, width, height);

        if (Event.current.type == EventType.Repaint)
        {
            bool red = suit == PaperCanvas.Suit.Heart || suit == PaperCanvas.Suit.Diamond;
            Color ink = red ? UiTheme.Red : UiTheme.Ink;
            UiTheme.Card(new Rect(panel.x + S(14f), panel.y + S(16f), panel.width, panel.height), shadow, S(20f));
            UiTheme.Card(panel, Color.white, S(20f));
            UiTheme.DrawSuit(suit, new Vector2(panel.x + S(40f), panel.y + S(42f)), S(36f), ink);
            UiTheme.DrawSuit(suit, new Vector2(panel.xMax - S(32f), panel.yMax - S(34f)), S(30f), ink, true);
            UiTheme.Label(new Rect(panel.x + S(70f), panel.y + S(16f), width, S(52f)), title,
                UiTheme.Style(UiTheme.Face.Black, S(32f), TextAnchor.MiddleLeft), UiTheme.Ink, 0f);
        }
        float pad = S(28f), padTop = S(22f);
        return new Rect(panel.x + pad, panel.y + padTop + S(titleArea), panel.width - pad * 2f, panel.height - S(titleArea) - padTop * 2f);
    }

    // 판 높이를 내용에 맞춰 빈 공간이 생기지 않게 함
    float SlotPanelHeight() => _pickedSlot >= 0 ? 300f : _slotMode == SlotMode.Save ? 430f : 484f;
    // 설정 판 높이 (왼쪽 단에 "자동 저장 이름" 줄이 들어가도 "뒤로" 버튼과 겹치지 않는 값)
    const float SettingsPanelHeight = 570f;

    /// <summary>메인메뉴의 불러오기 · 설정 판. 실린더가 굴러 나간 자리로 카드가 미끄러져 들어옴</summary>
    void DrawMainPanel(float w, float h)
    {
        float share = _cylinder.PanelShare;
        bool slots = _slotMode != SlotMode.None;
        if (share <= 0f || (!slots && !_mainSettings)) return;
        // 들어오고 나가는 동안에는 눌리지 않게
        if (!_cylinder.PanelOpen && (Event.current.isMouse || Event.current.isKey || Event.current.type == EventType.ScrollWheel)) return;

        var size = slots ? new Vector2(560f, SlotPanelHeight()) : new Vector2(940f, SettingsPanelHeight);
        if (share < 1f && Event.current.type == EventType.Repaint)
        {
            // 뒤따라 들어와 그림자 자리에 겹치는 카드 두 장
            SlideCard(w, h, size, share - 0.34f * (1f - share) * 1.4f, (1f - share) * 0.52f, UiTheme.Ink);
            SlideCard(w, h, size, share - 0.17f * (1f - share) * 1.4f, (1f - share) * 0.36f, UiTheme.Hot);
        }

        var old = GUI.matrix;
        GUI.matrix = Slide(w, h, share, (1f - share) * 0.2f) * old;
        GUILayout.BeginArea(slots
            ? TitledPanel(w, h, "불러오기", size.x, size.y, PaperCanvas.Suit.Heart, UiTheme.Ink)
            : TitledPanel(w, h, "설정", size.x, size.y, PaperCanvas.Suit.Club, UiTheme.Ink));
        if (slots) DrawSlots();
        else
        {
            GUILayout.BeginHorizontal();
            DrawSettingsColumns();
            GUILayout.EndHorizontal();
            GUILayout.FlexibleSpace();
            if (BackButton())
            {
                if (_comfort) _comfort = false;
                else CloseMainPanel();
            }
        }
        GUILayout.EndArea();
        GUI.matrix = old;
    }

    /// <summary>화면 오른쪽 밖에서 가운데로 미끄러지는 자리</summary>
    Matrix4x4 Slide(float w, float h, float share, float radians)
    {
        var centre = new Vector3(w * 0.5f, h * 0.5f);
        return Matrix4x4.Translate(centre + new Vector3((1f - share) * (w * 0.5f + S(260f)), 0f))
            * Matrix4x4.Rotate(Quaternion.Euler(0f, 0f, radians * Mathf.Rad2Deg)) * Matrix4x4.Translate(-centre);
    }

    void SlideCard(float w, float h, Vector2 size, float share, float radians, Color color)
    {
        var old = GUI.matrix;
        GUI.matrix = Slide(w, h, Mathf.Clamp01(share), radians) * old;
        float width = S(size.x), height = S(size.y + 62f);
        UiTheme.Card(new Rect((w - width) * 0.5f, (h - height) * 0.5f, width, height), color, S(20f));
        GUI.matrix = old;
    }

    /// <summary>판 아래 가운데의 검은 "뒤로" 버튼</summary>
    bool BackButton()
    {
        GUILayout.BeginHorizontal();
        GUILayout.FlexibleSpace();
        bool clicked = Button("뒤로", 46f, UiTheme.ButtonKind.Dark, 190f);
        GUILayout.FlexibleSpace();
        GUILayout.EndHorizontal();
        return clicked;
    }

    void DrawPause(float w, float h)
    {
        if (_slotMode != SlotMode.None)
        {
            GUILayout.BeginArea(TitledPanel(w, h, "일시정지", 560, SlotPanelHeight(), PaperCanvas.Suit.Spade, UiTheme.Crimson));
            DrawSlots();
            GUILayout.EndArea();
            return;
        }

        // 왼쪽: 게임 메뉴, 가운데와 오른쪽: 설정
        GUILayout.BeginArea(TitledPanel(w, h, "일시정지", 1170, SettingsPanelHeight, PaperCanvas.Suit.Spade, UiTheme.Crimson));
        GUILayout.BeginHorizontal();
        DrawPauseActions();
        VerticalDivider();
        DrawSettingsColumns();
        GUILayout.EndHorizontal();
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
        // 다시 시작: 쓰러졌을 때의 "다시 하기"와 같음 (처음 상태로, 연출 없이). 잘못 눌러 진행을 잃지 않게 한 번 더 눌러야 함
        bool asking = Time.unscaledTime - _restartAskedAt < RestartConfirmTime;
        if (Button(asking ? "한 번 더 눌러 확인" : "다시 시작", 52f, asking ? UiTheme.ButtonKind.Primary : UiTheme.ButtonKind.Normal))
        {
            if (!asking) _restartAskedAt = Time.unscaledTime;
            else
            {
                GameSettings.Save();
                Retry();
                Show("처음부터 다시 시작합니다");
            }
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

        if (_pickedSlot >= 0)
        {
            // 이름 정하기 (+ 이미 저장이 있으면 덮어쓰기 확인). Enter = 저장
            bool exists = SaveSystem.Has(_pickedSlot);
            Header("저장 이름을 정하세요");
            GUILayout.Label(exists
                ? $"{_slotTitles[_pickedSlot]}    {_slotStates[_pickedSlot]}\n이 슬롯을 덮어씁니다."
                : $"{SaveSystem.NameOf(_pickedSlot)}에 새로 저장합니다.", _label);
            GUILayout.Space(S(8f));
            var e = Event.current;
            bool enter = e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
                && GUI.GetNameOfFocusedControl() == SaveTitleControl;
            if (enter) e.Use();
            Rect field = GUILayoutUtility.GetRect(S(100f), S(46f), _cell, GUILayout.ExpandWidth(true), GUILayout.Height(S(46f)));
            _saveTitle = TextBox(field, SaveTitleControl, _saveTitle, $"{SaveSystem.NameOf(_pickedSlot)} (비워 두면 이 이름)");
            if (_focusTitle && e.type == EventType.Repaint)
            {
                GUI.FocusControl(SaveTitleControl);
                _focusTitle = false;
            }
            GUILayout.Space(S(12f));
            GUILayout.BeginHorizontal();
            bool cancel = Button("취소");
            bool save = PrimaryButton(exists ? "덮어쓰기" : "저장");
            GUILayout.EndHorizontal();
            if (cancel) _pickedSlot = -1;
            else if (save || enter) SaveToSlot(_pickedSlot);
            return;
        }

        Header(saving ? "저장할 슬롯을 선택하세요" : "불러올 슬롯을 선택하세요");

        // 자동 저장 슬롯은 불러오기에서만 표시
        for (int i = saving ? 1 : SaveSystem.AutoSlot; i <= SaveSystem.ManualSlotCount; i++)
        {
            GUI.enabled = saving || SaveSystem.Has(i);
            if (SlotButton(i))
            {
                if (!saving) LoadGame(i);
                else PickSlot(i);
            }
            GUI.enabled = true;
        }

        GUILayout.Space(S(8f));
        if (BackButton())
        {
            if (_screen == Screen_.Main) CloseMainPanel();
            else _slotMode = SlotMode.None;
        }
    }

    /// <summary>저장 슬롯 한 줄: 왼쪽에 카드 무늬와 이름, 오른쪽에 난이도와 저장한 때</summary>
    bool SlotButton(int slot)
    {
        Rect rect = GUILayoutUtility.GetRect(S(100f), S(48f), _cell, GUILayout.ExpandWidth(true), GUILayout.Height(S(48f)));
        bool clicked = UiTheme.Plain(rect, UiTheme.ButtonKind.Normal, _s, out Color color);
        if (Event.current.type != EventType.Repaint) return clicked;
        var suit = slot == SaveSystem.AutoSlot ? PaperCanvas.Suit.Spade : PaperCanvas.Suit.Diamond;
        UiTheme.DrawSuit(suit, new Vector2(rect.x + S(26f), rect.center.y), S(22f), slot == SaveSystem.AutoSlot ? color : UiTheme.Fade(UiTheme.Red, color.a));
        UiTheme.Label(new Rect(rect.x + S(48f), rect.y, rect.width, rect.height), _slotTitles[slot], UiTheme.Style(UiTheme.Face.Black, S(17f)), color, 0f);
        UiTheme.Label(new Rect(rect.x, rect.y, rect.width - S(20f), rect.height), _slotStates[slot],
            UiTheme.Style(UiTheme.Face.Bold, S(16f), TextAnchor.MiddleRight), UiTheme.Fade(color, 0.7f), 0f);
        return clicked;
    }

    /// <summary>작은 진홍 제목 + 오른쪽으로 이어지는 가는 선</summary>
    void Header(string text)
    {
        Rect rect = GUILayoutUtility.GetRect(S(100f), S(30f), GUILayout.ExpandWidth(true), GUILayout.Height(S(30f)));
        if (Event.current.type != EventType.Repaint) return;
        var style = UiTheme.Style(UiTheme.Face.Black, S(16f));
        UiTheme.Label(rect, text, style, UiTheme.Hot, 0f);
        float from = rect.x + UiTheme.Width(text, style) + S(12f);
        UiTheme.Fill(new Rect(from, rect.center.y, rect.xMax - from, Mathf.Max(1f, S(2f))), UiTheme.CardMute);
    }

    void Divider()
    {
        Rect line = GUILayoutUtility.GetRect(1f, Mathf.Max(1f, S(1f)), GUILayout.ExpandWidth(true));
        if (Event.current.type == EventType.Repaint) UiTheme.Fill(line, UiTheme.CardMute);
        GUILayout.Space(S(8f));
    }

    void VerticalDivider()
    {
        GUILayout.Space(S(14f));
        Rect line = GUILayoutUtility.GetRect(Mathf.Max(1f, S(1f)), 1f, GUILayout.Width(Mathf.Max(1f, S(1f))), GUILayout.ExpandHeight(true));
        if (Event.current.type == EventType.Repaint) UiTheme.Fill(line, UiTheme.CardMute);
        GUILayout.Space(S(14f));
    }

    /// <summary>모든 설정을 한 화면에 두 단으로 표시 (가로 배치 안에서 호출)</summary>
    void DrawSettingsColumns()
    {
        if (_comfort)
        {
            DrawComfort();
            return;
        }
        GUI.changed = false;

        GUILayout.BeginVertical(GUILayout.Width(S(440f)));
        Header("화면");
        GameSettings.Fullscreen = Toggle("전체 화면", GameSettings.Fullscreen);
        GameSettings.VSync = Toggle("수직 동기화", GameSettings.VSync);
        GameSettings.AutoResolution = Toggle("해상도 자동 조절", GameSettings.AutoResolution);
        bool comfort = LinkRow("멀미 · 번쩍임", "줄이기 설정");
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
        GameSettings.AutoSaveName = TextRow("자동 저장 이름", AutoSaveNameControl, GameSettings.AutoSaveName, SaveSystem.NameOf(SaveSystem.AutoSlot));
        GUILayout.EndVertical();

        VerticalDivider();

        GUILayout.BeginVertical(GUILayout.Width(S(404f)));
        Header("소리");
        GameSettings.MasterVolume = Slider("전체 음량", GameSettings.MasterVolume, 0f, 1f,
            $"{Mathf.RoundToInt(GameSettings.MasterVolume * 100)}%");
        GameSettings.MusicVolume = Slider("음악 음량", GameSettings.MusicVolume, 0f, 1f,
            $"{Mathf.RoundToInt(GameSettings.MusicVolume * 100)}%");
        GUILayout.Space(S(8f));
        Header("키 설정 (보기 전용)");
        for (int i = 0; i < KeyList.GetLength(0); i++)
        {
            GUILayout.BeginHorizontal(GUILayout.Height(S(KeyRow)));
            GUILayout.Label(KeyList[i, 0], _small, GUILayout.Width(S(140f)), GUILayout.Height(S(KeyRow)));
            GUILayout.Label(KeyList[i, 1], _small, GUILayout.Width(S(264f)), GUILayout.Height(S(KeyRow))); // 긴 설명이 단을 넓혀 음량 숫자를 밀어내지 않게
            GUILayout.EndHorizontal();
        }
        GUILayout.EndVertical();

        if (GUI.changed) GameSettings.Apply(_camera);
        if (comfort) _comfort = true;
    }

    /// <summary>멀미가 나거나 번쩍이는 빛이 불편한 사람을 위한 설정. 설정 두 단이 있던 자리에 대신 그림 (가로 배치 안에서 호출)</summary>
    void DrawComfort()
    {
        GUILayout.BeginVertical(GUILayout.Width(S(873f))); // 설정 두 단과 그 사이 선을 합친 폭
        Header("멀미 · 번쩍임 줄이기");
        GameSettings.ScreenShake = Mathf.Round(Slider("화면 흔들림", GameSettings.ScreenShake, 0f, 1f,
            $"{Mathf.RoundToInt(GameSettings.ScreenShake * 100)}%") * 20f) / 20f;
        Note("총 반동, 맞았을 때, 보스가 땅을 울리거나 돌진할 때 화면이 흔들리는 크기. 0%면 흔들리지 않습니다.");
        GameSettings.FovMotion = Toggle("시야각 변화", GameSettings.FovMotion);
        Note("달리거나 보스를 맞힐 때 화면이 넓어졌다 좁아지는 효과. 오른쪽 클릭 조준은 그대로입니다.");
        GameSettings.AutoCamera = Toggle("카메라 자동 회전", GameSettings.AutoCamera);
        Note("마우스를 놓고 옆으로 움직이면 카메라가 저절로 도는 기능. 끄면 마우스를 움직일 때만 돕니다.");
        GameSettings.ReduceFlash = Toggle("번쩍임 줄이기", GameSettings.ReduceFlash);
        Note("화면 전체가 하얘지는 연출을 빼고, 빔 · 저격 · 폭발의 빛을 약하게 합니다. 번쩍임이 모두 없어지지는 않습니다.");
        GUILayout.Space(S(8f));
        GUILayout.BeginHorizontal();
        if (Button("모두 줄이기", 46f, UiTheme.ButtonKind.Primary)) SetComfort(0f, false, false, true);
        if (Button("원래대로")) SetComfort(1f, true, true, false);
        if (_screen == Screen_.Pause && Button("설정으로 돌아가기", 46f, UiTheme.ButtonKind.Dark)) _comfort = false; // 메인메뉴에는 판 아래에 "뒤로"가 있음
        GUILayout.EndHorizontal();
        GUILayout.EndVertical();
    }

    static void SetComfort(float shake, bool fov, bool autoCamera, bool reduceFlash)
    {
        GameSettings.ScreenShake = shake;
        GameSettings.FovMotion = fov;
        GameSettings.AutoCamera = autoCamera;
        GameSettings.ReduceFlash = reduceFlash;
    }

    /// <summary>설정 한 줄 아래의 흐린 설명</summary>
    void Note(string text)
    {
        Rect rect = GUILayoutUtility.GetRect(S(100f), S(30f), GUILayout.ExpandWidth(true), GUILayout.Height(S(30f)));
        UiTheme.Label(new Rect(rect.x, rect.y - S(6f), rect.width, rect.height), text, UiTheme.Style(UiTheme.Face.Body, S(15f)), UiTheme.CardSub, 0f);
    }

    /// <summary>설정 한 줄: 왼쪽 이름, 오른쪽에 다른 판을 여는 버튼</summary>
    bool LinkRow(string name, string text)
    {
        GUILayout.BeginHorizontal(GUILayout.Height(S(38f)));
        GUILayout.Label(name, _label, GUILayout.Width(S(150f)), GUILayout.Height(S(38f)));
        Rect rect = GUILayoutUtility.GetRect(S(100f), S(38f), GUILayout.ExpandWidth(true), GUILayout.Height(S(38f)));
        bool clicked = UiTheme.Button(new Rect(rect.x, rect.y + S(4f), S(140f), rect.height - S(8f)), text, UiTheme.ButtonKind.Normal, _s, S(16f));
        GUILayout.EndHorizontal();
        return clicked;
    }

    float Slider(string name, float value, float min, float max, string valueText)
    {
        GUILayout.BeginHorizontal(GUILayout.Height(S(38f)));
        GUILayout.Label(name, _label, GUILayout.Width(S(150f)), GUILayout.Height(S(38f)));
        Rect rect = GUILayoutUtility.GetRect(S(100f), S(38f), GUILayout.ExpandWidth(true), GUILayout.Height(S(38f)));
        float grip = S(24f);
        value = GUI.HorizontalSlider(new Rect(rect.x, rect.center.y - grip * 0.5f, rect.width, grip), value, min, max, _sliderTrack, _sliderThumb);
        if (Event.current.type == EventType.Repaint)
        {
            float at = rect.x + grip * 0.5f + (rect.width - grip) * Mathf.InverseLerp(min, max, value), thick = Mathf.Max(2f, S(4f));
            UiTheme.Fill(new Rect(rect.x, rect.center.y - thick * 0.5f, rect.width, thick), UiTheme.CardMute);
            UiTheme.Fill(new Rect(rect.x, rect.center.y - thick * 0.5f, at - rect.x, thick), UiTheme.Hot);
            UiTheme.DrawSuit(PaperCanvas.Suit.Diamond, new Vector2(at, rect.center.y), S(28f), UiTheme.Hot);
        }
        GUILayout.Space(S(16f));
        GUILayout.Label(valueText, _value, GUILayout.Width(S(80f)), GUILayout.Height(S(38f)));
        GUILayout.EndHorizontal();
        return value;
    }

    /// <summary>설정 한 줄: 왼쪽 이름, 오른쪽 글자 입력 칸</summary>
    string TextRow(string name, string control, string value, string placeholder)
    {
        GUILayout.BeginHorizontal(GUILayout.Height(S(38f)));
        GUILayout.Label(name, _label, GUILayout.Width(S(150f)), GUILayout.Height(S(38f)));
        Rect rect = GUILayoutUtility.GetRect(S(100f), S(38f), GUILayout.ExpandWidth(true), GUILayout.Height(S(38f)));
        value = TextBox(new Rect(rect.x, rect.y + S(3f), rect.width, rect.height - S(6f)), control, value, placeholder);
        GUILayout.EndHorizontal();
        return value;
    }

    /// <summary>흰 카드 위의 글자 입력 칸 (SaveSystem.TitleLength 글자까지). 비어 있으면 흐린 글자로 placeholder를 보여 줌</summary>
    string TextBox(Rect rect, string control, string value, string placeholder)
    {
        value ??= "";
        bool focused = GUI.GetNameOfFocusedControl() == control;
        if (Event.current.type == EventType.Repaint)
        {
            UiTheme.Card(rect, UiTheme.CardRow, S(10f));
            UiTheme.CardOutline(rect, focused ? UiTheme.Hot : UiTheme.CardMute, Mathf.Max(1f, S(2f)), S(10f));
            if (value.Length == 0)
                UiTheme.Label(new Rect(rect.x + S(14f), rect.y, rect.width - S(28f), rect.height), placeholder,
                    UiTheme.Style(UiTheme.Face.Body, S(16f)), UiTheme.Fade(UiTheme.CardSub, 0.8f), 0f);
        }
        var settings = GUI.skin.settings;
        Color cursor = settings.cursorColor, selection = settings.selectionColor;
        settings.cursorColor = UiTheme.Ink;
        settings.selectionColor = UiTheme.Fade(UiTheme.Hot, 0.35f);
        GUI.SetNextControlName(control);
        value = GUI.TextField(rect, value, SaveSystem.TitleLength, _field);
        settings.cursorColor = cursor;
        settings.selectionColor = selection;
        return value;
    }

    bool Toggle(string name, bool value)
    {
        GUILayout.BeginHorizontal(GUILayout.Height(S(38f)));
        GUILayout.Label(name, _label, GUILayout.Width(S(150f)), GUILayout.Height(S(38f)));
        Rect rect = GUILayoutUtility.GetRect(S(100f), S(38f), GUILayout.ExpandWidth(true), GUILayout.Height(S(38f)));
        // 알약 모양 스위치 안을 ♦가 오감
        var pill = new Rect(rect.x, rect.center.y - S(13f), S(54f), S(26f));
        if (GUI.Button(new Rect(pill.x, rect.y, S(130f), rect.height), GUIContent.none, GUIStyle.none))
        {
            value = !value;
            GUI.changed = true;
        }
        if (Event.current.type == EventType.Repaint)
        {
            UiTheme.Card(pill, value ? UiTheme.Hot : UiTheme.CardMute, pill.height * 0.5f);
            UiTheme.DrawSuit(PaperCanvas.Suit.Diamond, new Vector2(value ? pill.xMax - S(14f) : pill.x + S(14f), pill.center.y), S(20f), value ? Color.white : UiTheme.CardSub);
            UiTheme.Label(new Rect(pill.xMax + S(14f), rect.y, S(60f), rect.height), value ? "켜짐" : "꺼짐",
                UiTheme.Style(UiTheme.Face.Bold, S(16f)), UiTheme.CardSub, 0f);
        }
        GUILayout.EndHorizontal();
        return value;
    }
}
