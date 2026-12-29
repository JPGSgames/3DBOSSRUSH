using UnityEngine;

/// <summary>난이도: 쉬움 / 보통 / 어려움. 메인메뉴에서 고르고 PlayerPrefs에 저장됩니다. 수치는 모두 임시 값입니다.</summary>
public static class Difficulty
{
    public enum Level { Easy = 0, Normal = 1, Hard = 2, VeryHard = 3 }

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
                _current = (Level)Mathf.Clamp(PlayerPrefs.GetInt("difficulty", (int)Level.Normal), 0, 3);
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

    /// <summary>매우 어려움 (새 패턴 · 따라가는 경고 원 · 더 큰 몸)</summary>
    public static bool VeryHard => Current == Level.VeryHard;
    /// <summary>몸샷이 경직 게이지를 채우는 배율 (매우 어려움 0.8배, 임시 값. 헤드샷은 그대로)</summary>
    public static float BodyStunScale => VeryHard ? 0.8f : 1f;
    /// <summary>보스 몸 크기 배율 (모든 난이도 1배. 난이도별로 키우고 싶으면 여기서)</summary>
    public static float BossSize => 1f;

    /// <summary>어려움 이상 (매우 어려움은 지금은 어려움과 모든 값이 똑같음)</summary>
    public static bool Hard => Current >= Level.Hard;

    public static string Name(Level level) =>
        level == Level.Easy ? "쉬움" : level == Level.Hard ? "어려움" : level == Level.VeryHard ? "매우 어려움" : "보통";

    static float Pick(float easy, float normal, float hard, float veryHard) =>
        Current == Level.Easy ? easy : Current == Level.Normal ? normal : Current == Level.Hard ? hard : veryHard;
    static float Pick(float easy, float normal, float hard) => Pick(easy, normal, hard, hard);

    /// <summary>보통 이상: 지렁이의 염산 뱉기 · 지진 충격파 패턴이 나옴</summary>
    public static bool SpecialPatterns => Current >= Level.Normal;
    /// <summary>돌진 페이크 최대 횟수 (어려움 1번 · 매우 어려움 2번 · 그 아래는 없음)</summary>
    public static int MaxFeints => VeryHard ? 2 : Hard ? 1 : 0;
    /// <summary>염산 투사체 · 충격파가 나아가는 속도 배율 (쉬움 33% 느림 · 보통 25% 느림 · 어려움 10% 느림). 쉬움에는 2페이즈의 염산만 나옴</summary>
    public static float HazardSpeed => Pick(0.67f, 0.75f, 0.9f, 1f);
    /// <summary>염산 투사체 크기 배율 (쉬움 · 보통 25% 작음)</summary>
    public static float AcidSize => Hard ? 1f : 0.75f;
    /// <summary>충격파 수에서 빼는 개수 (보통은 1개 적음)</summary>
    public static int QuakeWaveCut => Current == Level.Normal ? 1 : 0;

    /// <summary>보스 패턴 · 공격 속도 (쉬움 33% 느림 · 보통 15% 빠름 · 어려움 33% 빠름 · 매우 어려움 40% 빠름)</summary>
    public static float BossSpeed => Pick(0.67f, 1.15f, 1.33f, 1.49f);
    /// <summary>보스가 플레이어에게 주는 피해 (쉬움 33% 감소 · 어려움 33% 증가)</summary>
    public static float BossDamage => Pick(0.67f, 1f, 1.33f, 1.5f);
    /// <summary>지렁이 돌진에 부딪힌 피해 (쉬움 · 보통 · 어려움 · 매우 어려움, 임시 값)</summary>
    public static int ChargeDamage => Mathf.RoundToInt(Pick(20f, 25f, 30f, 35f));
    /// <summary>기절(경직) 게이지가 차야 하는 양 (쉬움 33% 감소 · 어려움 33% 증가)</summary>
    public static float StunThreshold => Pick(0.67f, 1f, 1.33f);
    /// <summary>보스 체력 (어려움 50% 증가 · 매우 어려움 2배)</summary>
    /// <summary>빔을 끝까지 다 맞혔을 때 차는 경직 게이지 비율 (쉬움 100% · 보통 75% · 어려움 · 매우 어려움 50%)</summary>
    public static float BeamStunShare => Pick(1f, 0.75f, 0.5f, 0.5f);
    /// <summary>분신 폭발에 맞았을 때 차는 경직 게이지 비율 (쉬움 30% · 보통 20% · 어려움 · 매우 어려움 10%)</summary>
    public static float DecoyStunShare => Pick(0.3f, 0.2f, 0.1f, 0.1f);
    public static float BossHealth => Pick(1f, 1f, 1.5f, 2f);
    /// <summary>Q 스킬을 쓰려고 바치는 탄환 수 (모든 난이도에서 없음)</summary>
    public static int SkillAmmoCost => 0;
    /// <summary>Q 스킬 쿨타임 (초): 쉬움 5 · 보통 10 · 어려움 · 매우 어려움 15</summary>
    public static float SkillCooldown => Pick(5f, 10f, 15f, 20f);
    /// <summary>회복 아이템이 되찾아 주는 플레이어 최대 체력의 비율 (쉬움 25% · 보통 25% · 어려움 15%)</summary>
    public static float PickupHeal => Pick(0.25f, 0.25f, 0.15f, 0.10f);
    /// <summary>Q 스킬의 "내 체력 회복"이 되찾아 주는 최대 체력의 비율 (쉬움 25% · 보통 25% · 어려움 15%)</summary>
    public static float SkillHeal => Pick(0.25f, 0.25f, 0.15f);
    /// <summary>보스를 총으로 한 번 맞힐 때 차는 마나 (최대 마나의 %, 난이도가 오를수록 적게)</summary>
    public static float ManaPerHit => Pick(12f, 8f, 6f);
    /// <summary>Q 스킬을 쓸 때마다 드는 마나 (최대 마나의 비율, 난이도와 상관없이 절반)</summary>
    public const float SkillManaCost = 0.5f;
    /// <summary>보스가 몸샷을 맞아도 화상 · 출혈 도트 피해를 받는지 (어려움은 안 받음)</summary>
    public static bool BodyShotDot => !Hard;
}
