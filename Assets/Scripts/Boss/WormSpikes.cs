using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 지렁이의 큰 가시와 바깥 이빨이 하나씩 따로 움직임. 보이기만 하고 판정 · 피해와는 상관없음.
/// 가시마다 뼈가 있는 모델(WormBossDetail)에만 붙이며, 그런 뼈가 없는 원래 모델에서는 아무것도 하지 않습니다.
/// - 평소: 머리에서 꼬리로 물결치듯 숨 쉬고, 가끔 하나씩 움찔함
/// - 포효 · 노려봄: 머리 쪽부터 차례로 곤두서서 떪 (이빨은 벌어지고, 노려볼 때는 오므림)
/// - 빠르게 나아가거나 땅속을 지날 때: 뒤로 눕고, 멈추면 출렁이며 돌아옴
/// - 총에 맞으면 맞은 자리 둘레의 가시가 튐 / 기절 · 쓰러짐: 힘이 빠져 늘어진 채 멈춤
/// 몸을 놓은 뒤(WormBoss.Posed)에만 움직이므로 시간 정지 중에는 같이 멈춥니다. 수치는 모두 임시 값입니다.
/// </summary>
[RequireComponent(typeof(WormBoss))]
public class WormSpikes : MonoBehaviour
{
    [Header("몸통 가시 (도, + = 꼬리 쪽으로 세워짐)")]
    [Tooltip("평소 물결치는 각도")] public float breathe = 6f;
    [Tooltip("곤두설 때 세우는 각도")] public float bristle = 34f;
    [Tooltip("빠르게 나아가거나 땅속을 지날 때 뒤로 눕는 각도")] public float sweep = 58f;
    [Tooltip("기절 · 쓰러졌을 때 늘어지는 각도")] public float limp = -13f;
    [Header("이빨 (도, + = 바깥으로 벌어짐)")]
    [Tooltip("포효할 때 벌어지는 각도")] public float toothOpen = 20f;
    [Tooltip("노려볼 때 오므리는 각도")] public float toothClench = 13f;
    [Header("움직이는 느낌")]
    [Tooltip("물결이 몸을 타고 가는 속도 (m/초)")] public float waveSpeed = 70f;
    [Tooltip("이 속도(m/초)로 나아가면 끝까지 누움")] public float sweepSpeed = 34f;
    [Tooltip("총에 맞은 자리 둘레의 가시가 튀는 세기 (도/초)")] public float hitKick = 520f;
    [Tooltip("가시 하나가 움찔하는 간격 (초)")] public float twitchEvery = 5f;

    class Spike
    {
        public Transform bone;
        public Quaternion rest;
        public Vector3 hinge;       // 부모 뼈 기준 회전축: + 각도면 끝이 꼬리 쪽으로
        public Vector3 last;        // 지난 프레임 자리
        public float along, angle, velocity, phase, stiff, next;
        public bool tooth, crown;   // 이빨 · 머리 뒤쪽 가시 (원래 뒤로 누워 있음)
    }

    readonly List<Spike> _spikes = new List<Spike>();
    WormBoss _boss;
    float _front = -10f;            // 곤두서는 물결이 지나온 거리 (머리에서, m)
    float _clock;
    bool _placed;

    void Awake() => _boss = GetComponent<WormBoss>();

    void Start()
    {
        if (!_boss.model) return;
        foreach (var bone in _boss.model.GetComponentsInChildren<Transform>(true))
        {
            bool tooth = bone.name.StartsWith("tooth.");
            if (!tooth && !bone.name.StartsWith("spike.")) continue;
            Vector3 back = Back(bone.parent);
            Vector3 outward = Vector3.ProjectOnPlane(bone.localPosition, back);
            if (back == Vector3.zero || outward.sqrMagnitude < 1e-8f) continue;
            _spikes.Add(new Spike
            {
                bone = bone, rest = bone.localRotation, last = bone.position, tooth = tooth, crown = !tooth && bone.parent.name == "head",
                hinge = Vector3.Cross(outward, back).normalized,
                along = _boss.NearestAlong(bone.position, out _),
                phase = Random.value * 10f, stiff = Random.Range(85f, 170f), next = Random.value * twitchEvery,
            });
        }
        enabled = _spikes.Count > 0;
    }

    void OnEnable()
    {
        _boss.Posed += Move;
        _boss.Target.Damaged += OnHit;
        _boss.Target.Restored += OnRestored;
    }

    void OnDisable()
    {
        _boss.Posed -= Move;
        if (!_boss.Target) return;
        _boss.Target.Damaged -= OnHit;
        _boss.Target.Restored -= OnRestored;
    }

    /// <summary>부모 뼈 기준으로 꼬리 쪽을 향하는 방향 (머리는 바로 앞의 눈을 보고, 몸은 다음 마디를 보고 앎)</summary>
    static Vector3 Back(Transform bone)
    {
        foreach (Transform child in bone)
        {
            if (bone.name == "head" ? child.name != "eye" : !child.name.StartsWith("body") && child.name != "tail") continue;
            Vector3 to = child.localPosition.normalized;
            return bone.name == "head" ? -to : to;
        }
        return Vector3.zero;
    }

    void OnRestored() { _front = -10f; _placed = false; foreach (var s in _spikes) s.angle = s.velocity = 0f; }

    // 맞은 자리는 알려 주지 않아서, 조준하는 카메라의 한가운데에 가까운 가시일수록 세게
    void OnHit(Vector3 direction)
    {
        var view = Camera.main;
        if (!view || direction == Vector3.zero) return;
        Vector3 from = view.transform.position, way = view.transform.forward;
        float reach = 2.2f * _boss.scale;
        foreach (var s in _spikes)
        {
            Vector3 to = s.bone.position - from;
            float off = (to - way * Vector3.Dot(to, way)).magnitude / reach;
            s.velocity += hitKick * Mathf.Exp(-off * off) * Random.Range(0.6f, 1.2f) * (s.tooth ? -0.5f : 1f);
        }
    }

    void Move()
    {
        float dt = Mathf.Min(Time.deltaTime * TimeStop.WorldScale, 0.05f);
        if (dt <= 0f) return;
        _clock += dt;
        bool limpNow = _boss.Stunned || _boss.Target.IsDead;
        float tense = limpNow ? 0f : Mathf.Max(_boss.roar, _boss.stare * 0.75f, _boss.thrash * 0.8f);
        _front = Mathf.MoveTowards(_front, tense > 0.05f ? _boss.SpineLength + 10f : -10f, waveSpeed * dt);

        foreach (var s in _spikes)
        {
            Vector3 at = s.bone.position, moved = at - s.last;
            s.last = at;
            float target;
            if (limpNow) target = s.tooth ? 4f : s.crown ? 6f : limp;
            else
            {
                float up = Mathf.Clamp01((_front - s.along) / 8f) * Mathf.Max(tense, 0.3f);
                float shiver = up * Mathf.Sin(_clock * 41f + s.phase * 7f) * 3.5f;
                float wave = Mathf.Sin(_clock * 1.7f - s.along * 0.16f + s.phase * 0.12f);
                if (s.tooth)
                    target = wave * 4f + shiver * 0.6f + toothOpen * _boss.roar - toothClench * _boss.stare * (1f - _boss.roar);
                else
                {
                    // 나아가는 속도 (축 방향)와 흙이 가시를 뒤로 눕힘. 나오는 순간의 순간이동은 세지 않음
                    Vector3 back = Vector3.Cross(s.bone.parent.TransformDirection(s.hinge), OutwardOf(s));
                    float speed = _placed && moved.sqrMagnitude < 36f ? Mathf.Max(0f, -Vector3.Dot(moved, back) / dt) : 0f;
                    float lay = Mathf.Clamp01(speed / sweepSpeed);
                    if (at.y < _boss.Ground - 0.3f) lay = Mathf.Max(lay, 0.85f);
                    target = Mathf.Lerp(wave * breathe + shiver + bristle * up, sweep, lay);
                    if (s.crown) target *= 0.4f;
                }
                s.next -= dt;
                if (s.next < 0f)
                {
                    s.next = twitchEvery * Random.Range(0.5f, 1.6f);
                    s.velocity += Random.Range(110f, 230f) * (Random.value < 0.5f ? -1f : 1f);
                }
            }

            // 가시마다 굳기가 다른 스프링. 늘어질 때는 출렁이지 않고 가라앉음 (기절한 몸은 가만히 있어야 함)
            float stiff = limpNow ? 30f : s.stiff, damp = 2f * Mathf.Sqrt(stiff) * (limpNow ? 1f : 0.34f);
            for (float left = dt; left > 1e-5f; left -= 0.012f)
            {
                float step = Mathf.Min(left, 0.012f);
                s.velocity += (stiff * (target - s.angle) - damp * s.velocity) * step;
                s.angle += s.velocity * step;
            }
            float low = s.tooth ? -18f : -22f, high = s.tooth ? 30f : s.crown ? 28f : 74f;
            if (s.angle < low || s.angle > high) { s.angle = Mathf.Clamp(s.angle, low, high); s.velocity *= -0.2f; }
            s.bone.localRotation = Quaternion.AngleAxis(s.angle, s.hinge) * s.rest;
        }
        _placed = true;
    }

    // 회전축 × 바깥 = 꼬리 쪽
    static Vector3 OutwardOf(Spike s) => Vector3.ProjectOnPlane(s.bone.position - s.bone.parent.position, s.bone.parent.TransformDirection(Back(s.bone.parent))).normalized;
}
