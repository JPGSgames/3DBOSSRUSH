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

    GUIStyle _title, _button, _tabOn, _label, _small, _value, _box, _toast, _sliderTrack, _sliderThumb;

    static readonly Color Background = new Color32(22, 24, 29, 255);
    static readonly Color Panel = new Color32(32, 35, 42, 245);
    static readonly Color ButtonNormal = new Color32(46, 50, 60, 255);
    static readonly Color ButtonHover = new Color32(60, 66, 79, 255);
    static readonly Color Accent = new Color32(86, 140, 214, 255);
    static readonly Color TextColor = new Color32(228, 231, 236, 255);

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
        Difficulty.Changed += ApplyWorms;
        ApplyWorms();
        SetScreen(Screen_.Main);
    }

    string _mainWormName;   // 매우 어려움이 아닐 때의 첫 지렁이 이름

    const float SecondWormGap = 17f;   // 두 지렁이 사이 간격 (m, 임시 값)

    /// <summary>매우 어려움이면 두 번째 지렁이를 켜고(플레이어를 중심으로 돌린 자리), 아니면 끔</summary>
    void ApplyWorms()
    {
        var second = WormBoss.Second;
        var main = WormBoss.Main;
        if (!second || !main) return;
        bool want = Difficulty.TwoWorms;
        // 매우 어려움에서는 두 지렁이가 이름을 가짐 (체력바에 나옴)
        if (_mainWormName == null) _mainWormName = main.Target.bossName;
        main.Target.bossName = want ? "인직 지렁이" : _mainWormName;
        if (second.TryGetComponent(out BossTarget secondTarget)) secondTarget.bossName = "민수 지렁이";
        if (want == second.activeSelf) return;
        if (want)
        {
            // 첫 지렁이 옆(플레이어가 보는 쪽에서 오른쪽)에 나란히 세움. 연출에서 둘이 함께 솟음
            Vector3 origin = _player ? _player.transform.position : Vector3.zero;
            Vector3 to = main.transform.position - origin;
            to.y = 0f;
            Vector3 side = Vector3.Cross(Vector3.up, to.sqrMagnitude > 0.01f ? to.normalized : Vector3.forward);
            second.transform.SetPositionAndRotation(main.transform.position + side * SecondWormGap, main.transform.rotation);
        }
        second.SetActive(want);
        if (want && second.TryGetComponent(out WormBoss worm)) worm.Stand();   // 서 있는 모습으로 시작 (Hide로 숨기면 등장 연출을 받는 첫 지렁이만 다시 나타남)
    }

    void OnDestroy()
    {
        Difficulty.Changed -= ApplyWorms;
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
        var worm = WormBoss.Main ? WormBoss.Main : FindFirstObjectByType<WormBoss>();
        if (worm) worm.Hide(); // 총 컷신 뒤로 보이지 않게
        if (WormBoss.Second && WormBoss.Second.activeSelf && WormBoss.Second.TryGetComponent(out WormBoss second)) second.Hide(); // 등장 연출에서 첫 지렁이와 함께 솟음
        PlayIntro(() => PlayBossEntrance(worm));
    }

    /// <summary>쓰러진 뒤: 처음 상태로 되돌려 연출 없이 바로 시작</summary>
    void Retry()
    {
        Restore(_initialState);
        FaceBoss(WormBoss.Main ? WormBoss.Main : FindFirstObjectByType<WormBoss>());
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
        var second = WormBoss.Second && WormBoss.Second.activeSelf ? WormBoss.Second.GetComponent<WormBoss>() : null;
        if (BossEntrance.Play(cam, _player.transform, worm, second, StartPlaying)) Time.timeScale = 1f; // 돌 · 먼지가 움직이게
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

    void InitStyles()
    {
        // 텍스처가 해제된 경우(씬 전환 등)에는 다시 만듦
        if (_title != null && _box.normal.background != null) return;

        _title = new GUIStyle(GUI.skin.label) { fontSize = 48, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        _title.normal.textColor = TextColor;

        _label = new GUIStyle(GUI.skin.label) { fontSize = 19, alignment = TextAnchor.MiddleLeft, wordWrap = true };
        _label.normal.textColor = _label.hover.textColor = TextColor;
        _value = new GUIStyle(_label) { alignment = TextAnchor.MiddleRight, wordWrap = false };
        _small = new GUIStyle(_label) { fontSize = 17, wordWrap = false };

        var normal = Solid(ButtonNormal);
        var hover = Solid(ButtonHover);
        var accent = Solid(Accent);

        _button = new GUIStyle
        {
            fontSize = 20,
            alignment = TextAnchor.MiddleCenter,
            margin = new RectOffset(4, 4, 4, 4),
            padding = new RectOffset(10, 10, 6, 6),
        };
        SetState(_button.normal, normal);
        SetState(_button.hover, hover);
        SetState(_button.active, accent);

        _tabOn = new GUIStyle(_button);
        SetState(_tabOn.normal, accent);
        SetState(_tabOn.hover, accent);

        _box = new GUIStyle { padding = new RectOffset(24, 24, 20, 20) };
        _box.normal.background = Solid(Panel);

        _toast = new GUIStyle(_label) { alignment = TextAnchor.MiddleCenter, fontSize = 17, wordWrap = false };
        _toast.normal.background = _box.normal.background;
        _toast.hover.background = _box.normal.background;

        _sliderTrack = new GUIStyle { fixedHeight = 6 };
        _sliderTrack.normal.background = normal;
        _sliderThumb = new GUIStyle { fixedWidth = 14, fixedHeight = 18 };
        _sliderThumb.normal.background = _sliderThumb.hover.background = _sliderThumb.active.background = accent;
        _sliderThumb.margin = new RectOffset(0, 0, 0, 0);
        _sliderThumb.overflow = new RectOffset(0, 0, 6, -6);
    }

    static void SetState(GUIStyleState state, Texture2D background)
    {
        state.background = background;
        state.textColor = TextColor;
    }

    static Texture2D Solid(Color color)
    {
        var tex = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
        tex.SetPixel(0, 0, color);
        tex.Apply();
        return tex;
    }

    static void Fill(Rect rect, Color color)
    {
        var old = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = old;
    }

    bool Button(string text, float height = 46f) => GUILayout.Button(text, _button, GUILayout.Height(height));

    void OnGUI()
    {
        InitStyles();
        GUI.depth = -100;

        // 720p 기준으로 화면 크기에 맞춰 확대/축소
        float scale = Mathf.Min(Screen.width / 1280f, Screen.height / 720f);
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
        float w = Screen.width / scale, h = Screen.height / scale;

        if (IsOpen && _screen != Screen_.Cutscene)
        {
            // 메인메뉴는 불투명, ESC 메뉴는 반투명 배경
            Fill(new Rect(0, 0, w, h), _screen == Screen_.Main ? Background : new Color(0f, 0f, 0f, 0.6f));

            if (_screen == Screen_.Main) DrawMain(w, h);
            else if (_screen == Screen_.GameOver) DrawGameOver(w, h);
            else DrawPause(w, h);
        }

        if (_message != null && Time.unscaledTime < _messageUntil)
            GUI.Label(new Rect(w - 340f, h - 64f, 320f, 40f), _message, _toast);
    }

    /// <summary>제목과 패널을 한 덩어리로 화면 가운데에 배치하고 패널 위치를 돌려줍니다.</summary>
    Rect TitledPanel(float w, float h, string title, float width, float height)
    {
        const float titleArea = 90f;
        float top = (h - titleArea - height) / 2f;
        GUI.Label(new Rect(0, top, w, 66), title, _title);
        Fill(new Rect(w / 2 - 30, top + 72, 60, 3), Accent);
        return new Rect((w - width) / 2f, top + titleArea, width, height);
    }

    // 패널 높이를 내용에 맞춰 빈 공간이 생기지 않게 함
    float SlotPanelHeight() => _overwriteSlot >= 0 ? 230f : _slotMode == SlotMode.Save ? 424f : 476f;

    void DrawMain(float w, float h)
    {
        if (_slotMode != SlotMode.None)
        {
            GUILayout.BeginArea(TitledPanel(w, h, "테스트 게임", 560, SlotPanelHeight()), _box);
            DrawSlots();
            GUILayout.EndArea();
        }
        else if (_mainSettings)
        {
            GUILayout.BeginArea(TitledPanel(w, h, "설정", 900, 510), _box);
            GUILayout.BeginHorizontal();
            DrawSettingsColumns();
            GUILayout.EndHorizontal();
            GUILayout.Space(12);
            if (Button("뒤로"))
            {
                GameSettings.Save();
                _mainSettings = false;
            }
            GUILayout.EndArea();
        }
        else if (_confirmNewGame)
        {
            GUILayout.BeginArea(TitledPanel(w, h, "테스트 게임", 420, 176), _box);
            GUILayout.Label("새 게임을 진행하면\n자동 저장 기록을 덮어씁니다.", _label);
            GUILayout.Space(12);
            GUILayout.BeginHorizontal();
            if (Button("취소")) _confirmNewGame = false;
            if (PrimaryButton("새 게임 시작")) NewGame();
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }
        else
        {
            GUILayout.BeginArea(TitledPanel(w, h, "테스트 게임", 480, 372), _box);
            DrawDifficulty();
            if (PrimaryButton("새 게임", 56f))
            {
                if (GameSettings.AutoSave && SaveSystem.Has(SaveSystem.AutoSlot)) _confirmNewGame = true;
                else NewGame();
            }
            GUI.enabled = SaveSystem.HasAny;
            if (Button("불러오기", 56f)) OpenSlots(SlotMode.Load);
            GUI.enabled = true;
            if (Button("설정", 56f)) _mainSettings = true;
            if (Button("나가기", 56f)) Quit();
            GUILayout.EndArea();
        }
    }

    /// <summary>난이도 고르기 (쉬움 · 보통 · 어려움). 새 게임을 시작하기 전에 정함</summary>
    void DrawDifficulty()
    {
        GUILayout.Label("난이도", _small);
        GUILayout.BeginHorizontal();
        foreach (Difficulty.Level level in new[] { Difficulty.Level.Easy, Difficulty.Level.Normal, Difficulty.Level.Hard, Difficulty.Level.VeryHard })
        {
            bool on = Difficulty.Current == level;
            if (GUILayout.Button(Difficulty.Name(level), on ? _tabOn : _button, GUILayout.Height(40f)))
                Difficulty.Current = level;
        }
        GUILayout.EndHorizontal();
        GUILayout.Space(8);
    }

    void DrawPause(float w, float h)
    {
        if (_slotMode != SlotMode.None)
        {
            GUILayout.BeginArea(TitledPanel(w, h, "일시정지", 560, SlotPanelHeight()), _box);
            DrawSlots();
            GUILayout.EndArea();
            return;
        }

        // 왼쪽: 게임 메뉴, 가운데와 오른쪽: 설정
        GUILayout.BeginArea(TitledPanel(w, h, "일시정지", 1130, 484), _box);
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
            : TitledPanel(w, h, "쓰러졌습니다", 360, 222), _box);
        if (slots) DrawSlots();
        else
        {
            if (PrimaryButton("다시 도전", 56f)) Retry();
            GUI.enabled = SaveSystem.HasAny;
            if (Button("불러오기", 56f)) OpenSlots(SlotMode.Load);
            GUI.enabled = true;
            if (Button("메인메뉴로", 56f)) SetScreen(Screen_.Main);
        }
        GUILayout.EndArea();
    }

    void DrawPauseActions()
    {
        GUILayout.BeginVertical(GUILayout.Width(190));
        if (PrimaryButton("계속하기", 56f))
        {
            GameSettings.Save();
            SetScreen(Screen_.Playing);
        }
        if (Button("저장하기", 56f)) OpenSlots(SlotMode.Save);
        GUI.enabled = SaveSystem.HasAny;
        if (Button("불러오기", 56f)) OpenSlots(SlotMode.Load);
        GUI.enabled = true;

        GUILayout.Space(8);
        Divider();
        if (Button("메인메뉴로", 56f))
        {
            if (GameSettings.AutoSave) AutoSaveNow();
            GameSettings.Save();
            SetScreen(Screen_.Main);
        }
        if (Button("게임 종료", 56f)) Quit();
        GUILayout.Label(GameSettings.AutoSave ? "나갈 때 자동 저장" : "나갈 때 저장 안 함", _small);
        GUILayout.EndVertical();
    }

    void DrawSlots()
    {
        bool saving = _slotMode == SlotMode.Save;
        Header(saving ? "저장할 슬롯을 선택하세요" : "불러올 슬롯을 선택하세요");

        if (_overwriteSlot >= 0)
        {
            GUILayout.Label($"{_slotLabels[_overwriteSlot]}\n이 슬롯을 덮어쓸까요?", _label);
            GUILayout.Space(12);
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

        GUILayout.Space(8);
        if (Button("뒤로")) _slotMode = SlotMode.None;
    }

    bool PrimaryButton(string text, float height = 46f) =>
        GUILayout.Button(text, _tabOn, GUILayout.Height(height));

    void Header(string text)
    {
        GUILayout.Label(text, _label);
        Divider();
    }

    void Divider()
    {
        Rect line = GUILayoutUtility.GetRect(1f, 1f, GUILayout.ExpandWidth(true));
        Fill(line, ButtonHover);
        GUILayout.Space(8);
    }

    void VerticalDivider()
    {
        GUILayout.Space(14);
        Rect line = GUILayoutUtility.GetRect(1f, 1f, GUILayout.Width(1), GUILayout.ExpandHeight(true));
        Fill(line, ButtonHover);
        GUILayout.Space(14);
    }

    /// <summary>모든 설정을 한 화면에 두 단으로 표시 (가로 배치 안에서 호출)</summary>
    void DrawSettingsColumns()
    {
        GUI.changed = false;

        GUILayout.BeginVertical(GUILayout.Width(440));
        Header("화면");
        GameSettings.Fullscreen = Toggle("전체 화면", GameSettings.Fullscreen);
        GameSettings.VSync = Toggle("수직 동기화", GameSettings.VSync);
        GUILayout.Space(6);
        Header("조작");
        GameSettings.MouseSensitivity = Slider("마우스 감도", GameSettings.MouseSensitivity, 0.02f, 0.5f,
            GameSettings.MouseSensitivity.ToString("0.00"));
        GameSettings.InvertY = Toggle("상하 반전", GameSettings.InvertY);
        GUILayout.Space(6);
        Header("저장");
        GameSettings.AutoSave = Toggle("자동 저장", GameSettings.AutoSave);
        GameSettings.AutoSaveInterval = Mathf.Round(Slider("자동 저장 간격", GameSettings.AutoSaveInterval, 10f, 300f,
            $"{GameSettings.AutoSaveInterval:0}초") / 10f) * 10f;
        GUILayout.EndVertical();

        VerticalDivider();

        GUILayout.BeginVertical(GUILayout.Width(380));
        Header("소리");
        GameSettings.MasterVolume = Slider("전체 음량", GameSettings.MasterVolume, 0f, 1f,
            $"{Mathf.RoundToInt(GameSettings.MasterVolume * 100)}%");
        GUILayout.Space(8);
        Header("키 설정 (보기 전용)");
        for (int i = 0; i < KeyList.GetLength(0); i++)
        {
            GUILayout.BeginHorizontal(GUILayout.Height(34));
            GUILayout.Label(KeyList[i, 0], _small, GUILayout.Width(140));
            GUILayout.Label(KeyList[i, 1], _small);
            GUILayout.EndHorizontal();
        }
        GUILayout.EndVertical();

        if (GUI.changed) GameSettings.Apply(_camera);
    }

    float Slider(string name, float value, float min, float max, string valueText)
    {
        GUILayout.BeginHorizontal(GUILayout.Height(36));
        GUILayout.Label(name, _label, GUILayout.Width(150));
        GUILayout.BeginVertical();
        GUILayout.Space(14);
        value = GUILayout.HorizontalSlider(value, min, max, _sliderTrack, _sliderThumb);
        GUILayout.EndVertical();
        GUILayout.Space(16);
        GUILayout.Label(valueText, _value, GUILayout.Width(80));
        GUILayout.EndHorizontal();
        return value;
    }

    bool Toggle(string name, bool value)
    {
        GUILayout.BeginHorizontal(GUILayout.Height(36));
        GUILayout.Label(name, _label, GUILayout.Width(150));
        if (GUILayout.Button(value ? "켜짐" : "꺼짐", value ? _tabOn : _button, GUILayout.Width(120), GUILayout.Height(32)))
        {
            value = !value;
            GUI.changed = true;
        }
        GUILayout.EndHorizontal();
        return value;
    }
}
