using UnityEngine;

/// <summary>
/// 보스 등장 연기 "무게" (2026-12-22 사용자가 고른 시안 A): 높이 솟구침 → 머리가 제 무게로 털썩 떨어졌다가 되튐
/// → 숨을 들이켜며 몸을 뒤로 젖힘 → 온몸으로 덮치며 포효 → 평소 서 있는 자세로.
/// 몸을 높이별 각도표로 굽히고 위쪽일수록 늦게 따라오게 합니다. 각도: 0 = 똑바로 위, + = 플레이어 쪽으로 숙임, 90 = 수평.
/// 표의 시각은 땅을 뚫은 뒤 지난 시간(초)이고, 수치는 모두 임시 값입니다. BossEntrance가 WormBoss.act에 걸어 둔 동안만 씁니다.
/// </summary>
public class WormEntranceAct
{
    static readonly AnimationCurve Length = K(0,-.42f, .12f,.25f, .42f,1.16f, .62f,1.2f, 1.15f,.80f, 1.45f,.86f, 1.95f,.84f, 2.45f,1.0f, 2.68f,.90f, 3.9f,.88f, 5.0f,1f);   // 서 있는 길이의 배수
    // 높이 0.3 · 0.6 · 0.85 · 1에서의 숙임
    static readonly AnimationCurve Low = K(0,0, .45f,-7, .9f,-16, 1.2f,-24, 1.5f,-28, 1.95f,-22, 2.45f,-34, 2.68f,4, 3.0f,0, 3.9f,-2);
    static readonly AnimationCurve Mid = K(0,0, .45f,-10, .9f,14, 1.2f,52, 1.5f,34, 1.95f,34, 2.45f,-14, 2.7f,62, 3.0f,52, 3.9f,48);
    static readonly AnimationCurve Neck = K(0,0, .4f,-14, .85f,62, 1.2f,144, 1.5f,112, 1.95f,102, 2.45f,30, 2.72f,112, 3.0f,96, 3.9f,94);
    static readonly AnimationCurve Head = K(0,0, .4f,-10, .85f,95, 1.2f,168, 1.5f,132, 1.95f,112, 2.45f,64, 2.74f,122, 3.0f,106, 3.9f,106);
    static readonly AnimationCurve Side = K(0,0, .5f,8, 1.2f,-14, 1.6f,-6, 2.45f,8, 2.7f,-4, 3.3f,3, 3.9f,0);
    static readonly AnimationCurve Twist = K(0,300, .5f,90, 1.0f,0);   // 드릴처럼 돌며 나옴 (도)
    static readonly AnimationCurve Swell = K(0,0, 1.1f,.1f, 1.3f,.9f, 1.7f,.2f, 2.2f,.3f, 2.45f,1.2f, 2.75f,.3f, 3.9f,0);   // 떨어진 충격 · 들이켠 숨으로 부푸는 정도
    static readonly AnimationCurve Gaze = K(0,0, 1.5f,0, 1.95f,.75f, 2.4f,.55f, 2.68f,1, 3.9f,1, 4.6f,0);   // 머리가 aimAt을 보는 정도
    static readonly AnimationCurve Roaring = K(0,0, 2.5f,0, 2.66f,1, 3.65f,1, 3.95f,0);
    static readonly AnimationCurve Standing = K(0,0, 3.9f,0, 5.0f,1);   // 1 = 평소 서 있는 자세
    const float Lag = 0.16f;         // 머리가 밑동보다 늦는 시간

    /// <summary>땅을 뚫은 뒤 지난 시간 (초)</summary>
    public float time;
    /// <summary>머리가 노려볼 곳</summary>
    public Vector3 aimAt;

    public float Roar => Roaring.Evaluate(time);
    float Stand => Mathf.SmoothStep(0f, 1f, Standing.Evaluate(time));

    /// <summary>길이 · 포효 · 서 있는 정도를 보스에 넣음</summary>
    public void Drive(WormBoss boss)
    {
        boss.extension = Length.Evaluate(time) * boss.standLength;
        boss.spin = Twist.Evaluate(time);
        boss.roar = Roar;
        boss.curl = Stand;
    }

    /// <summary>높이 v(0 = 땅, 1 = 머리)에서 몸의 숙임 · 옆 각도. 끝날 때는 서 있는 자세(들어온 값)로 넘어감</summary>
    public void Bend(float v, ref float pitch, ref float side)
    {
        float t = Mathf.Max(0f, time - Lag * v);
        float low = Low.Evaluate(t), mid = Mid.Evaluate(t), neck = Neck.Evaluate(t), head = Head.Evaluate(t);
        float p = v < 0.3f ? low * Mathf.SmoothStep(0f, 1f, v / 0.3f)
            : v < 0.6f ? Mathf.SmoothStep(low, mid, (v - 0.3f) / 0.3f)
            : v < 0.85f ? Mathf.SmoothStep(mid, neck, (v - 0.6f) / 0.25f)
            : Mathf.SmoothStep(neck, head, (v - 0.85f) / 0.15f);
        float s = Side.Evaluate(t) * v;
        // 포효: 목이 울컥이며 출렁
        float r = Roar * v;
        p += r * (6f * Mathf.Sin(time * 8.2f - v * 4f) + Mathf.Sin(time * 31f - v * 6f));
        s += r * 7f * Mathf.Sin(time * 5.3f - v * 3f);
        pitch = Mathf.Lerp(p, pitch, Stand);
        side = Mathf.Lerp(s, side, Stand);
    }

    /// <summary>높이 v에서 더 굵어지는 비율. 아래에서 위로 번짐</summary>
    public float Girth(float v) => 0.1f * Swell.Evaluate(Mathf.Max(0f, time - 0.18f * v)) * Mathf.SmoothStep(0f, 1f, v * 3f);

    /// <summary>머리를 aimAt 쪽으로 돌림. 포효하는 동안은 흔들고 비틂</summary>
    public Quaternion Aim(Quaternion frame, Vector3 head, Vector3 up)
    {
        float gaze = Mathf.Clamp01(Gaze.Evaluate(time));
        if (gaze <= 0f) return frame;
        float r = Roar;
        var shake = Quaternion.Euler(r * 7f * Mathf.Sin(time * 8.2f + 1f), r * 9f * Mathf.Sin(time * 5.3f + 0.6f), r * 12f * Mathf.Sin(time * 6.4f));
        return Quaternion.Slerp(frame, Quaternion.LookRotation(aimAt - head, up) * shake, gaze);
    }

    /// <summary>시각 · 값을 번갈아 적은 표. 값을 넘치지 않는 부드러운 기울기로 이음</summary>
    static AnimationCurve K(params float[] v)
    {
        var c = new AnimationCurve();
        for (int i = 0; i < v.Length; i += 2) c.AddKey(new Keyframe(v[i], v[i + 1]));
        for (int i = 0; i < c.length; i++)   // 넘치지 않는 부드러운 기울기
        {
            var k = c[i]; float m = 0f;
            if (i > 0 && i < c.length - 1)
            {
                float a = (k.value - c[i - 1].value) / (k.time - c[i - 1].time), b = (c[i + 1].value - k.value) / (c[i + 1].time - k.time);
                m = a * b > 0f ? 2f * a * b / (a + b) : 0f;
            }
            k.inTangent = k.outTangent = m; c.MoveKey(i, k);
        }
        return c;
    }
}
