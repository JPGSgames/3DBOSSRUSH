using UnityEngine;

/// <summary>
/// 이 오브젝트와 자식들의 머티리얼에 카툰 셰이더를 입힙니다.
/// 플레이 중의 복사본만 바꾸므로 원본 머티리얼은 그대로이고, 색과 텍스처는 유지됩니다.
/// 이미 그림체 셰이더(Stylized/…, 예: 지렁이 보스의 AnimeSurface)를 쓰는 머티리얼은 그대로 둡니다.
/// </summary>
public class ToonLook : MonoBehaviour
{
    [Tooltip("외곽선 두께 (m). 0이면 외곽선 없음")]
    public float outlineWidth = 0.02f;

    void Start() => Apply(gameObject, outlineWidth);

    public static void Apply(GameObject root, float outlineWidth = 0.02f)
    {
        var toon = Resources.Load<Shader>("Toon");
        if (toon == null || !toon.isSupported)
        {
            Debug.LogWarning("카툰 셰이더를 사용할 수 없어 기본 머티리얼을 유지합니다.");
            return;
        }

        foreach (var renderer in root.GetComponentsInChildren<Renderer>())
        {
            if (!(renderer is MeshRenderer) && !(renderer is SkinnedMeshRenderer)) continue;
            foreach (var material in renderer.materials)
            {
                if (material.shader && material.shader.name.StartsWith("Stylized/")) continue;
                material.shader = toon;
                material.SetFloat("_OutlineWidth", outlineWidth);
            }
        }
    }
}
