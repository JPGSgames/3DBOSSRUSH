using UnityEngine;

/// <summary>
/// 총에 맞으면 연결된 기믹에 신호를 보내는 표적.
/// 기본은 맞을 때마다 켜짐 · 꺼짐이 바뀝니다. duration이 0보다 크면 그 시간만 켜졌다가 저절로 꺼집니다(시간제 버튼).
/// puzzleOnly를 켜면 맞아도 겉모습이 그대로이고 맞은 횟수만 셉니다(순서 맞추기). vanishOnShot을 켜면 한 번 작동하고 사라집니다(밧줄).
/// 충돌체(Collider)가 있어야 맞습니다. 트리거 충돌체는 총알이 지나가므로 쓰지 마세요. 총알 판정은 PlayerGun.HitAt에서 부릅니다.
/// </summary>
public class ShootTarget : MonoBehaviour
{
    [Tooltip("신호를 받을 기믹들")]
    public GimmickReceiver[] receivers;
    [Tooltip("켜면 한 번 맞은 뒤 사라짐 (밧줄처럼 끊어지는 것)")]
    public bool vanishOnShot;
    [Tooltip("맞아도 색이 안 바뀌고 HitCount만 늘어남. 색은 Complete로만 바뀜 (순서 맞추기)")]
    public bool puzzleOnly;
    [Tooltip("0보다 크면 이 시간(초) 뒤 저절로 꺼짐. 다시 쏘면 시간이 처음부터")]
    public float duration;
    [Tooltip("켜진 동안의 색")]
    public Color shotColor = new Color(0.35f, 0.9f, 0.4f);

    [Tooltip("켜졌을 때 색이 바뀌는 부분. 비워 두면 전체")]
    public Renderer[] tinted;

    public bool IsOn { get; private set; }
    public int HitCount { get; private set; }

    float _offAt;

    public void Shot()
    {
        HitCount++;
        if (puzzleOnly || (IsOn && vanishOnShot)) return;
        if (duration > 0f)
        {
            _offAt = Time.time + duration;
            if (!IsOn) Set(true);
        }
        else Set(!IsOn);
    }

    /// <summary>퍼즐이 풀렸을 때: tinted 부분(색 고리)만 color로 칠함</summary>
    public void Complete(Color color)
    {
        IsOn = true;
        shotColor = color;
        Paint(true);
    }

    void Update()
    {
        if (duration <= 0f || !IsOn) return;
        float left = _offAt - Time.time;
        if (left <= 0f) Set(false);
        else if (left < 1.5f) Paint(Mathf.Repeat(left, 0.3f) > 0.15f); // 꺼지기 직전에는 깜빡임
    }

    void Set(bool on)
    {
        IsOn = on;
        Paint(on);
        if (vanishOnShot)
        {
            foreach (var r in GetComponentsInChildren<Renderer>()) r.enabled = false;
            foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;
        }
        if (receivers != null)
            foreach (var r in receivers)
                if (r != null) r.SetOn(on);
    }

    void Paint(bool lit)
    {
        MaterialPropertyBlock block = null;
        if (lit)
        {
            block = new MaterialPropertyBlock();
            block.SetColor("_BaseColor", shotColor);
        }
        var renderers = tinted != null && tinted.Length > 0 ? tinted : GetComponentsInChildren<Renderer>();
        foreach (var r in renderers)
            r.SetPropertyBlock(block); // null = 원래 색
    }
}
