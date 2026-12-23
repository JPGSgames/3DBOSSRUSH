using UnityEngine;

/// <summary>설정값. PlayerPrefs에 저장되어 게임을 다시 켜도 유지됩니다.</summary>
public static class GameSettings
{
    public static float MasterVolume = 0.8f;
    /// <summary>배경 음악만의 크기 (전체 음량에 곱함)</summary>
    public static float MusicVolume = 0.5f;
    public static float MouseSensitivity = 0.15f;
    public static bool InvertY = false;
    public static bool Fullscreen = false;
    public static bool VSync = true;
    /// <summary>촘촘한 화면에서 3D 장면만 낮은 해상도로 그림 (RenderBudget)</summary>
    public static bool AutoResolution = true;
    // 멀미 · 번쩍임 줄이기. 처음 값은 모두 원래 화면 그대로
    /// <summary>모든 화면 흔들림의 크기 (0 = 끔, 1 = 원래대로). 카메라를 흔드는 곳마다 곱함</summary>
    public static float ScreenShake = 1f;
    /// <summary>달리기 · 명중 · 처치 · 빔 때 시야각이 저절로 넓어지거나 당겨지는 것. 오른쪽 클릭 줌과 조준경은 그대로</summary>
    public static bool FovMotion = true;
    /// <summary>마우스를 놓고 달릴 때 카메라가 저절로 도는 것 (PlayerOrbitCamera.AutoFollow)</summary>
    public static bool AutoCamera = true;
    /// <summary>화면 전체가 하얘지거나 빛이 확 터지는 연출을 줄임</summary>
    public static bool ReduceFlash = false;
    /// <summary>순간적으로 터지는 빛의 세기에 곱함 (줄였을 때의 0.3은 임시 값)</summary>
    public static float FlashScale => ReduceFlash ? 0.3f : 1f;

    public static bool AutoSave = true;
    public static float AutoSaveInterval = 60f;
    /// <summary>자동 저장에 붙일 이름 (비어 있으면 "자동 저장")</summary>
    public static string AutoSaveName = "";

    public static void Load()
    {
        MasterVolume = PlayerPrefs.GetFloat("volume", 0.8f);
        MusicVolume = PlayerPrefs.GetFloat("musicVolume", 0.5f);
        MouseSensitivity = PlayerPrefs.GetFloat("sensitivity", 0.15f);
        InvertY = PlayerPrefs.GetInt("invertY", 0) == 1;
        Fullscreen = PlayerPrefs.GetInt("fullscreen", Screen.fullScreen ? 1 : 0) == 1;
        VSync = PlayerPrefs.GetInt("vsync", 1) == 1;
        AutoResolution = PlayerPrefs.GetInt("autoResolution", 1) == 1;
        ScreenShake = Mathf.Clamp01(PlayerPrefs.GetFloat("screenShake", 1f));
        FovMotion = PlayerPrefs.GetInt("fovMotion", 1) == 1;
        AutoCamera = PlayerPrefs.GetInt("autoCamera", 1) == 1;
        ReduceFlash = PlayerPrefs.GetInt("reduceFlash", 0) == 1;
        AutoSave = PlayerPrefs.GetInt("autoSave", 1) == 1;
        AutoSaveInterval = PlayerPrefs.GetFloat("autoSaveInterval", 60f);
        AutoSaveName = PlayerPrefs.GetString("autoSaveName", "");
    }

    public static void Save()
    {
        PlayerPrefs.SetFloat("volume", MasterVolume);
        PlayerPrefs.SetFloat("musicVolume", MusicVolume);
        PlayerPrefs.SetFloat("sensitivity", MouseSensitivity);
        PlayerPrefs.SetInt("invertY", InvertY ? 1 : 0);
        PlayerPrefs.SetInt("fullscreen", Fullscreen ? 1 : 0);
        PlayerPrefs.SetInt("vsync", VSync ? 1 : 0);
        PlayerPrefs.SetInt("autoResolution", AutoResolution ? 1 : 0);
        PlayerPrefs.SetFloat("screenShake", ScreenShake);
        PlayerPrefs.SetInt("fovMotion", FovMotion ? 1 : 0);
        PlayerPrefs.SetInt("autoCamera", AutoCamera ? 1 : 0);
        PlayerPrefs.SetInt("reduceFlash", ReduceFlash ? 1 : 0);
        PlayerPrefs.SetInt("autoSave", AutoSave ? 1 : 0);
        PlayerPrefs.SetFloat("autoSaveInterval", AutoSaveInterval);
        PlayerPrefs.SetString("autoSaveName", AutoSaveName.Trim());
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
