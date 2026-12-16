using UnityEngine;

/// <summary>난이도: 쉬움 / 보통 / 어려움. 메인메뉴에서 고르고 PlayerPrefs에 저장됩니다. 수치는 모두 임시 값입니다.</summary>
public static class Difficulty
{
    public enum Level { Easy = 0, Normal = 1, Hard = 2 }

    static Level _current = Level.Normal;
    static bool _loaded;

    /// <summary>난이도가 바뀜 (보스 체력을 새로 맞추는 데 씀)</summary>
    public static event System.Action Changed;

    public static Level Current
    {
        get
        {
            if (!_loaded)
            {
                _loaded = true;
                _current = (Level)Mathf.Clamp(PlayerPrefs.GetInt("difficulty", (int)Level.Normal), 0, 2);
            }
            return _current;
        }
        set
        {
            if (_loaded && _current == value) return;
            _loaded = true;
            _current = value;
            PlayerPrefs.SetInt("difficulty", (int)value);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }
    }

    public static bool Hard => Current == Level.Hard;

    public static string Name(Level level) => level == Level.Easy ? "쉬움" : level == Level.Hard ? "어려움" : "보통";

    static float Pick(float easy, float normal, float hard) =>
        Current == Level.Easy ? easy : Current == Level.Hard ? hard : normal;

    /// <summary>보스 패턴 · 공격 속도 (쉬움 33% 느림 · 어려움 33% 빠름)</summary>
    public static float BossSpeed => Pick(0.67f, 1f, 1.33f);
    /// <summary>보스가 플레이어에게 주는 피해 (쉬움 33% 감소 · 어려움 33% 증가)</summary>
    public static float BossDamage => Pick(0.67f, 1f, 1.33f);
    /// <summary>기절(경직) 게이지가 차야 하는 양 (쉬움 33% 감소 · 어려움 33% 증가)</summary>
    public static float StunThreshold => Pick(0.67f, 1f, 1.33f);
    /// <summary>보스 체력 (어려움 50% 증가)</summary>
    public static float BossHealth => Pick(1f, 1f, 1.5f);
    /// <summary>Q 스킬을 쓰려고 바치는 탄환 수 (쉬움 없음 · 보통 2 · 어려움 4)</summary>
    public static int SkillAmmoCost => Current == Level.Easy ? 0 : Current == Level.Hard ? 4 : 2;
    /// <summary>Q 스킬 쿨타임 (초)</summary>
    public static float SkillCooldown => Pick(20f, 20f, 25f);
    /// <summary>회복 아이템이 되찾아 주는 플레이어 최대 체력의 비율 (쉬움 40% · 보통 25% · 어려움 15%)</summary>
    public static float PickupHeal => Pick(0.40f, 0.25f, 0.15f);
    /// <summary>보스가 몸샷을 맞아도 화상 · 출혈 도트 피해를 받는지 (어려움은 안 받음)</summary>
    public static bool BodyShotDot => !Hard;
}
