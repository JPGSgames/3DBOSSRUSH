using UnityEngine;

/// <summary>설정값. PlayerPrefs에 저장되어 게임을 다시 켜도 유지됩니다.</summary>
public static class GameSettings
{
    /// <summary>화면 글자의 언어 (Lang)</summary>
    public static Lang.Id Language = Lang.Id.Korean;
    public static float MasterVolume = 0.8f;
    /// <summary>배경 음악만의 크기 (전체 음량에 곱함)</summary>
    public static float MusicVolume = 0.5f;
    public static float MouseSensitivity = 0.15f;
    public static bool InvertY = false;
    public static bool Fullscreen = false;
    public static bool VSync = true;
    /// <summary>촘촘한 화면에서 3D 장면만 낮은 해상도로 그림 (RenderBudget)</summary>
    public static bool AutoResolution = true;
    public static bool AutoSave = true;
    public static float AutoSaveInterval = 60f;
    /// <summary>자동 저장에 붙일 이름 (비어 있으면 "자동 저장")</summary>
    public static string AutoSaveName = "";

    public static void Load()
    {
        int language = PlayerPrefs.GetInt("language", (int)Lang.Default);
        Language = System.Enum.IsDefined(typeof(Lang.Id), language) ? (Lang.Id)language : Lang.Id.Korean;
        MasterVolume = PlayerPrefs.GetFloat("volume", 0.8f);
        MusicVolume = PlayerPrefs.GetFloat("musicVolume", 0.5f);
        MouseSensitivity = PlayerPrefs.GetFloat("sensitivity", 0.15f);
        InvertY = PlayerPrefs.GetInt("invertY", 0) == 1;
        Fullscreen = PlayerPrefs.GetInt("fullscreen", Screen.fullScreen ? 1 : 0) == 1;
        VSync = PlayerPrefs.GetInt("vsync", 1) == 1;
        AutoResolution = PlayerPrefs.GetInt("autoResolution", 1) == 1;
        AutoSave = PlayerPrefs.GetInt("autoSave", 1) == 1;
        AutoSaveInterval = PlayerPrefs.GetFloat("autoSaveInterval", 60f);
        AutoSaveName = PlayerPrefs.GetString("autoSaveName", "");
        GameKeys.Load();
    }

    public static void Save()
    {
        PlayerPrefs.SetInt("language", (int)Language);
        PlayerPrefs.SetFloat("volume", MasterVolume);
        PlayerPrefs.SetFloat("musicVolume", MusicVolume);
        PlayerPrefs.SetFloat("sensitivity", MouseSensitivity);
        PlayerPrefs.SetInt("invertY", InvertY ? 1 : 0);
        PlayerPrefs.SetInt("fullscreen", Fullscreen ? 1 : 0);
        PlayerPrefs.SetInt("vsync", VSync ? 1 : 0);
        PlayerPrefs.SetInt("autoResolution", AutoResolution ? 1 : 0);
        PlayerPrefs.SetInt("autoSave", AutoSave ? 1 : 0);
        PlayerPrefs.SetFloat("autoSaveInterval", AutoSaveInterval);
        PlayerPrefs.SetString("autoSaveName", AutoSaveName.Trim());
        GameKeys.Save();
        PlayerPrefs.Save();
    }

    public static void Apply(PlayerOrbitCamera cam)
    {
        AudioListener.volume = MasterVolume;
        QualitySettings.vSyncCount = VSync ? 1 : 0;
        if (Screen.fullScreen != Fullscreen) Screen.fullScreen = Fullscreen;
        if (cam)
        {
            cam.rotateSpeed = MouseSensitivity;
            cam.invertY = InvertY;
        }
    }
}
