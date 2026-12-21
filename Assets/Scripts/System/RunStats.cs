using UnityEngine;

/// <summary>
/// 한 판의 기록: 걸린 시간, 쏜 탄 · 맞힌 탄, 헤드샷, 받은 피해. 결과 화면(ResultScreen)이 보여 줌.
/// 새 게임 · 다시 도전 · 불러오기 때 처음부터 다시 셈 (기록은 저장하지 않음).
/// </summary>
public static class RunStats
{
    public static float Seconds { get; private set; }
    public static int Shots { get; private set; }
    public static int Hits { get; private set; }
    public static int Headshots { get; private set; }
    public static int DamageTaken { get; private set; }

    public static void Reset()
    {
        Seconds = 0f;
        Shots = Hits = Headshots = DamageTaken = 0;
    }

    public static void Tick(float seconds) => Seconds += seconds;
    public static void Shot() => Shots++;
    /// <summary>탄이 보스에 맞음 (몸샷 포함)</summary>
    public static void Hit(bool head)
    {
        Hits++;
        if (head) Headshots++;
    }
    public static void Damaged(int amount) => DamageTaken += Mathf.Max(0, amount);

    /// <summary>맞힌 탄 / 쏜 탄 (0~1). 관통탄이 여러 번 맞아도 1을 넘지 않음</summary>
    public static float Accuracy => Shots > 0 ? Mathf.Clamp01((float)Hits / Shots) : 0f;
    public static int ShownHits => Mathf.Min(Hits, Shots);

    /// <summary>"03:42.18"</summary>
    public static string TimeText
    {
        get
        {
            int cs = Mathf.FloorToInt(Seconds * 100f);
            return $"{cs / 6000:00}:{cs / 100 % 60:00}.{cs % 100:00}";
        }
    }

    /// <summary>
    /// 이긴 판의 등급 S · A · B · C. 기준은 임시 값:
    /// 명중률 70% 이상 2점 · 50% 이상 1점, 받은 피해 15 이하 3점 · 45 이하 2점 · 75 이하 1점, 시간 2분 30초 이하 2점 · 5분 이하 1점.
    /// 합이 6점 이상 S, 4점 이상 A, 2점 이상 B, 나머지 C.
    /// </summary>
    public static char Grade
    {
        get
        {
            int score = 0;
            float acc = Accuracy;
            score += acc >= 0.7f ? 2 : acc >= 0.5f ? 1 : 0;
            score += DamageTaken <= 15 ? 3 : DamageTaken <= 45 ? 2 : DamageTaken <= 75 ? 1 : 0;
            score += Seconds <= 150f ? 2 : Seconds <= 300f ? 1 : 0;
            return score >= 6 ? 'S' : score >= 4 ? 'A' : score >= 2 ? 'B' : 'C';
        }
    }
}
