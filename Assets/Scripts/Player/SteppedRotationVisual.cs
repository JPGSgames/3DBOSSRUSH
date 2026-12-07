using UnityEngine;

/// <summary>
/// 애니메이션처럼 캐릭터 회전이 뚝뚝 끊겨 보이게 합니다.
/// 카메라에서 본 캐릭터의 각도를 일정 간격(angleStep)으로만 바꾸므로,
/// 카메라를 돌려도, 캐릭터가 방향을 바꿔도 끊겨서 회전합니다.
/// 보이는 모습만 바꾸며 실제 방향(이동, 공격 판정)은 그대로입니다.
/// </summary>
[DefaultExecutionOrder(100)] // 카메라가 움직인 뒤에 계산
public class SteppedRotationVisual : MonoBehaviour
{
    [Tooltip("한 번에 꺾이는 각도. 22.5 = 16방향, 45 = 8방향. 클수록 더 끊겨 보임")]
    [Range(5f, 90f)] public float angleStep = 22.5f;

    [Tooltip("1초에 최대 몇 번 각도를 바꿀지. 작을수록 더 끊겨 보임")]
    [Range(2f, 30f)] public float stepsPerSecond = 12f;

    [Tooltip("경계 각도에서 앞뒤로 떨리는 것을 막는 여유 각도")]
    public float hysteresis = 3f;

    Transform _visual;
    float _heldAngle;      // 화면에 보여주는 각도 (카메라 기준)
    float _nextStepTime;

    void Start()
    {
        // 자식(방향 표시, 마법봉, 나중에 넣을 모델)을 보이는 전용 부모 아래로 옮김
        _visual = new GameObject("Visual").transform;
        _visual.SetParent(transform, false);
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            Transform child = transform.GetChild(i);
            if (child != _visual) child.SetParent(_visual, false);
        }

        _heldAngle = Snap(RelativeAngle(out _));
    }

    void LateUpdate()
    {
        float actual = RelativeAngle(out float cameraYaw);

        if (Time.time >= _nextStepTime &&
            Mathf.Abs(Mathf.DeltaAngle(_heldAngle, actual)) > angleStep * 0.5f + hysteresis)
        {
            _heldAngle = Snap(actual);
            _nextStepTime = Time.time + 1f / stepsPerSecond;
        }

        // 카메라 방향에 고정된 각도를 더해야, 각도가 바뀌기 전까지 화면상 모습이 멈춰 있음
        _visual.rotation = Quaternion.Euler(0f, cameraYaw + _heldAngle, 0f);
    }

    /// <summary>카메라에서 플레이어를 보는 방향을 기준으로 한 캐릭터의 실제 각도</summary>
    float RelativeAngle(out float cameraYaw)
    {
        cameraYaw = 0f;
        Camera cam = Camera.main;
        if (cam != null)
        {
            Vector3 view = transform.position - cam.transform.position;
            cameraYaw = Mathf.Atan2(view.x, view.z) * Mathf.Rad2Deg;
        }
        return Mathf.DeltaAngle(cameraYaw, transform.eulerAngles.y);
    }

    float Snap(float angle) => Mathf.Round(angle / angleStep) * angleStep;
}
