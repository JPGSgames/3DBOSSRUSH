using UnityEngine;

/// <summary>2페이즈 위험물의 임시 모양 (이펙트 · 모델은 따로 만들 예정)</summary>
static class HazardShapes
{
    static Material _warn;

    /// <summary>바닥의 위험한 자리를 알리는 납작한 원</summary>
    public static Transform Disc(Vector3 at)
    {
        if (!_warn) _warn = new Material(Shader.Find("Sprites/Default")) { color = new Color(0.55f, 0.02f, 0.12f, 0.55f) };
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = "HazardWarn";
        Object.Destroy(go.GetComponent<Collider>());
        go.transform.position = at + Vector3.up * 0.1f;
        go.transform.localScale = new Vector3(0.1f, 0.01f, 0.1f);
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = _warn;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        SeeThroughScreen.MarkAttack(r);
        return go.transform;
    }

    public static PlayerVitals VitalsOf(Transform player) =>
        player && player.TryGetComponent(out SimplePlayerMover mover) ? PlayerVitals.Of(mover) : null;
}
