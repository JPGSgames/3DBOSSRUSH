using UnityEngine;

/// <summary>
/// 표적(puzzleOnly)을 order 순서대로 쏘면 receivers를 켜고 과녁의 색 고리를 solvedColor로 칠합니다.
/// 맞는지 틀리는지는 한 발마다 알려 주지 않고, order 길이만큼 쏠 때마다 한 번에 확인합니다. 틀리면 소리만 나고 처음부터입니다.
/// </summary>
public class SequencePuzzle : MonoBehaviour
{
    [Tooltip("맞혀야 하는 순서")]
    public ShootTarget[] order;
    public GimmickReceiver[] receivers;
    [Tooltip("다 맞혔을 때의 색 (밝은 연두색)")]
    public Color solvedColor = new Color(0.65f, 1f, 0.3f);

    int[] _seen;
    int _shots;
    bool _wrong, _solved;

    void Start()
    {
        _seen = new int[order.Length];
    }

    void Update()
    {
        if (_solved || order == null || order.Length == 0) return;

        for (int i = 0; i < order.Length && !_solved; i++)
            while (_seen[i] < order[i].HitCount && !_solved)
            {
                _seen[i]++;
                Press(order[i]);
            }
    }

    void Press(ShootTarget target)
    {
        if (order[_shots] != target) _wrong = true;
        _shots++;
        if (_shots < order.Length) return;

        if (_wrong) Sfx.At("Hit_Deflect", target.transform.position);
        else
        {
            _solved = true;
            foreach (var t in order) t.Complete(solvedColor);
            foreach (var r in receivers)
                if (r != null) r.SetOn(true);
        }
        _shots = 0;
        _wrong = false;
    }
}
