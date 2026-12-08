using UnityEngine;

/// <summary>
/// 락온 구도 계산. 플레이어 발을 화면 아래쪽의 정해진 높이에 두고, 보스 머리가 위쪽 선을 넘지 않게
/// 카메라의 상하 각도와 시야각을 정합니다.
/// 화면 높이는 뷰포트 값(0 = 아래 끝, 1 = 위 끝)입니다.
/// </summary>
public static class LockOnFraming
{
    /// <summary>수평 방향 aim을 보는 카메라에서 점이 올라가 있는 각도(도). 아래면 음수</summary>
    public static float Elevation(Vector3 eye, Vector3 aim, Vector3 point)
    {
        Vector3 d = point - eye;
        return Mathf.Atan2(d.y, Mathf.Max(0.1f, Vector3.Dot(d, aim))) * Mathf.Rad2Deg;
    }

    /// <summary>시야각 fov에서 화면 높이 line이 화면 중앙과 이루는 각도(도)</summary>
    static float LineAngle(float line, float fov) =>
        Mathf.Atan((2f * line - 1f) * Mathf.Tan(0.5f * fov * Mathf.Deg2Rad)) * Mathf.Rad2Deg;

    /// <summary>부드럽게 따라가는 중에도 아래 끝(low)이 화면 높이 line 밑으로 빠지지 않는 각도</summary>
    public static float KeepAbove(float pitch, float low, float fov, float line) =>
        Mathf.Min(pitch, low - LineAngle(line, fov));

    /// <summary>아래 끝(low)과 위 끝(high) 각도가 두 선 사이에 들어가는지</summary>
    public static bool Fits(float low, float high, float fov, float bottomLine, float topLine) =>
        high - low <= LineAngle(topLine, fov) - LineAngle(bottomLine, fov);

    /// <summary>
    /// 카메라가 올려다보는 각도(도, 내려다보면 음수)와 필요한 만큼 넓힌 시야각.
    /// 다 넓혀도 안 들어가면 위아래가 똑같이 넘치게 둡니다.
    /// </summary>
    public static float Aim(float low, float high, float baseFov, float maxExtraFov,
        float bottomLine, float topLine, out float fov)
    {
        fov = baseFov;
        while (!Fits(low, high, fov, bottomLine, topLine) && fov < baseFov + maxExtraFov)
            fov = Mathf.Min(fov + 0.5f, baseFov + maxExtraFov);

        float fromBottom = low - LineAngle(bottomLine, fov);
        if (Fits(low, high, fov, bottomLine, topLine)) return fromBottom;
        return 0.5f * (fromBottom + high - LineAngle(topLine, fov));
    }
}
