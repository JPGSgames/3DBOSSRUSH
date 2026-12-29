using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

/// <summary>설정에서 바꿀 수 있는 조작. 순서는 설정 화면에 나오는 순서 (저장은 이름으로 하므로 바꿔도 됨)</summary>
public enum GameKey { Forward, Back, Left, Right, Run, Jump, Slide, Fire, Aim, Reload, Skill, Element, Card }

/// <summary>
/// 조작마다 어떤 키나 마우스 버튼을 쓰는지 정하는 한 곳. 게임 코드는 Keyboard · Mouse 대신 Held · Down으로 묻고, 화면에 키를 그릴 때는 Label을 씁니다.
/// 바꾼 키는 PlayerPrefs에 저장되어 게임을 다시 켜도 유지됩니다. 이미 쓰는 키를 고르면 두 조작의 키가 서로 바뀌어 키 없는 조작이 생기지 않습니다.
/// ESC(메뉴), 마우스 이동과 휠(시점), 컷신 건너뛰기, 시험 키(F5~F8), G(그래플링훅)는 여기서 바꾸지 않습니다.
/// </summary>
public static class GameKeys
{
    /// <summary>키보드 키는 Key 값 그대로, 마우스 버튼은 MouseBase + 번호</summary>
    const int MouseBase = 1000;
    const int LeftButton = MouseBase, RightButton = MouseBase + 1, MiddleButton = MouseBase + 2, MouseButtons = 5;

    public static readonly int Count = Enum.GetValues(typeof(GameKey)).Length;

    static readonly int[] Defaults =
    {
        (int)Key.W, (int)Key.S, (int)Key.A, (int)Key.D, (int)Key.LeftShift, (int)Key.Space, (int)Key.C,
        LeftButton, RightButton, (int)Key.R, (int)Key.Q, (int)Key.T, (int)Key.E,
    };

    static readonly int[] _codes = (int[])Defaults.Clone();

    // ───────────────────────── 묻기 ─────────────────────────

    /// <summary>누르고 있는지</summary>
    public static bool Held(GameKey key)
    {
        int code = _codes[(int)key];
        return Button(code)?.isPressed == true || Button(OtherSide(code))?.isPressed == true;
    }

    /// <summary>이번 프레임에 눌렀는지</summary>
    public static bool Down(GameKey key)
    {
        int code = _codes[(int)key];
        return Button(code)?.wasPressedThisFrame == true || Button(OtherSide(code))?.wasPressedThisFrame == true;
    }

    static ButtonControl Button(int code)
    {
        if (code >= MouseBase)
        {
            var mouse = Mouse.current;
            if (mouse == null) return null;
            switch (code - MouseBase)
            {
                case 0: return mouse.leftButton;
                case 1: return mouse.rightButton;
                case 2: return mouse.middleButton;
                case 3: return mouse.backButton;
                default: return mouse.forwardButton;
            }
        }
        var keyboard = Keyboard.current;
        return keyboard == null || code == (int)Key.None ? null : keyboard[(Key)code];
    }

    /// <summary>Shift · Ctrl · Alt는 왼쪽과 오른쪽을 같은 키로 봄. 짝이 없으면 None</summary>
    static int OtherSide(int code)
    {
        switch (code)
        {
            case (int)Key.LeftShift: return (int)Key.RightShift;
            case (int)Key.LeftCtrl: return (int)Key.RightCtrl;
            case (int)Key.LeftAlt: return (int)Key.RightAlt;
            default: return (int)Key.None;
        }
    }

    // ───────────────────────── 이름 ─────────────────────────

    /// <summary>화면에 그릴 짧은 이름 (W, Shift, 좌클릭 …)</summary>
    public static string Label(GameKey key)
    {
        int code = _codes[(int)key];
        switch (code)
        {
            case LeftButton: return Lang.T("좌클릭");
            case RightButton: return Lang.T("우클릭");
            case MiddleButton: return Lang.T("휠클릭");
        }
        if (code >= MouseBase) return Lang.T("마우스 {0}", code - MouseBase + 1);

        var k = (Key)code;
        if (k >= Key.A && k <= Key.Z) return k.ToString();
        if (k >= Key.Digit1 && k <= Key.Digit0) return ((k - Key.Digit1 + 1) % 10).ToString();
        if (k >= Key.Numpad0 && k <= Key.Numpad9) return "Num" + (k - Key.Numpad0);
        switch (k)
        {
            case Key.LeftShift: return "Shift";
            case Key.LeftCtrl: return "Ctrl";
            case Key.LeftAlt: return "Alt";
            case Key.UpArrow: return "↑";
            case Key.DownArrow: return "↓";
            case Key.LeftArrow: return "←";
            case Key.RightArrow: return "→";
            case Key.CapsLock: return "Caps";
            case Key.Backspace: return "Back";
            case Key.PageUp: return "PgUp";
            case Key.PageDown: return "PgDn";
            case Key.Insert: return "Ins";
            case Key.Delete: return "Del";
            case Key.NumpadEnter: return "NumEnter";
            case Key.NumpadPlus: return "Num+";
            case Key.NumpadMinus: return "Num-";
            case Key.NumpadMultiply: return "Num*";
            case Key.NumpadDivide: return "Num/";
            case Key.NumpadPeriod: return "Num.";
            case Key.Comma: return ",";
            case Key.Period: return ".";
            case Key.Slash: return "/";
            case Key.Semicolon: return ";";
            case Key.Quote: return "'";
            case Key.LeftBracket: return "[";
            case Key.RightBracket: return "]";
            case Key.Backslash: return "\\";
            case Key.Minus: return "-";
            case Key.Equals: return "=";
            case Key.Backquote: return "`";
            default: return k.ToString();
        }
    }

    // ───────────────────────── 바꾸기 ─────────────────────────

    /// <summary>이번 프레임에 새로 눌린 키나 마우스 버튼. 바꿀 수 없는 키이거나 아무것도 안 눌렸으면 0</summary>
    public static int Pressed()
    {
        var keyboard = Keyboard.current;
        if (keyboard != null && keyboard.anyKey.wasPressedThisFrame)
            foreach (var key in keyboard.allKeys)
                if (key != null && key.wasPressedThisFrame && Allowed(key.keyCode)) return OneSide(key.keyCode);
        for (int i = 0; i < MouseButtons; i++)
            if (Button(MouseBase + i)?.wasPressedThisFrame == true) return MouseBase + i;
        return 0;
    }

    static bool Allowed(Key key)
    {
        switch (key)
        {
            case Key.None:
            case Key.Escape:        // 메뉴
            case Key.F5: case Key.F6: case Key.F7: case Key.F8: // 시험 키
            case Key.LeftMeta: case Key.RightMeta: case Key.ContextMenu: case Key.PrintScreen: // Windows가 가져감
                return false;
            default:
                return key <= Key.F12; // 그 뒤는 키보드마다 다른 특수 키
        }
    }

    static int OneSide(Key key) =>
        (int)(key == Key.RightShift ? Key.LeftShift : key == Key.RightCtrl ? Key.LeftCtrl : key == Key.RightAlt ? Key.LeftAlt : key);

    /// <summary>조작의 키를 바꿈. 이미 다른 조작이 쓰던 키면 서로 맞바꾸고 그 조작을 돌려줌</summary>
    public static GameKey? Bind(GameKey key, int code)
    {
        if (code <= 0) return null;
        int other = Array.IndexOf(_codes, code);
        GameKey? swapped = null;
        if (other >= 0 && other != (int)key)
        {
            _codes[other] = _codes[(int)key];
            swapped = (GameKey)other;
        }
        _codes[(int)key] = code;
        return swapped;
    }

    public static void Reset() => Array.Copy(Defaults, _codes, Count);

    // ───────────────────────── 저장 ─────────────────────────

    static string PrefName(GameKey key) => "key." + key;

    static string CodeName(int code) => code >= MouseBase ? "Mouse" + (code - MouseBase) : ((Key)code).ToString();

    static int CodeOf(string name)
    {
        if (string.IsNullOrEmpty(name)) return 0;
        if (name.StartsWith("Mouse") && int.TryParse(name.Substring(5), out int button))
            return button >= 0 && button < MouseButtons ? MouseBase + button : 0;
        return Enum.TryParse(name, out Key key) && Enum.IsDefined(typeof(Key), key) && Allowed(key) ? OneSide(key) : 0;
    }

    public static void Load()
    {
        Reset();
        // 저장된 값이 겹치거나 읽을 수 없으면(손상된 파일) 모두 처음 값으로
        var codes = (int[])Defaults.Clone();
        for (int i = 0; i < Count; i++)
        {
            string saved = PlayerPrefs.GetString(PrefName((GameKey)i), "");
            if (saved.Length == 0) continue;
            codes[i] = CodeOf(saved);
        }
        for (int i = 0; i < Count; i++)
            if (codes[i] <= 0 || Array.IndexOf(codes, codes[i]) != i) return;
        Array.Copy(codes, _codes, Count);
    }

    /// <summary>PlayerPrefs.Save는 GameSettings.Save가 부름</summary>
    public static void Save()
    {
        for (int i = 0; i < Count; i++) PlayerPrefs.SetString(PrefName((GameKey)i), CodeName(_codes[i]));
    }
}
