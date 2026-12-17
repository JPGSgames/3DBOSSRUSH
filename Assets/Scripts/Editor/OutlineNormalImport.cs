using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 외곽선이 모서리 · 솔기에서 끊기지 않게, 모델을 임포트할 때 같은 위치 정점의 법선을 평균해
/// UV3에 탄젠트 공간으로 넣습니다 (OutlineCommon.hlsl이 읽음). 원래 법선과 모델 파일은 그대로입니다.
/// </summary>
public class OutlineNormalImport : AssetPostprocessor
{
    const int Channel = 3;

    static readonly string[] Folders = { "Assets/Characters/", "Assets/Weapons/", "Assets/Resources/" };

    // 계산 방식을 바꾸면 올려서 모델을 다시 임포트하게 함
    public override uint GetVersion() => 1;
    public override int GetPostprocessOrder() => 100;

    void OnPostprocessModel(GameObject root)
    {
        if (!System.Array.Exists(Folders, f => assetPath.StartsWith(f))) return;
        var done = new HashSet<Mesh>();
        foreach (var r in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            if (r.sharedMesh && done.Add(r.sharedMesh)) Bake(r.sharedMesh);
        foreach (var f in root.GetComponentsInChildren<MeshFilter>(true))
            if (f.sharedMesh && done.Add(f.sharedMesh)) Bake(f.sharedMesh);
    }

    static void Bake(Mesh mesh)
    {
        if (!mesh.isReadable) return; // 읽기 불가 메시(Read/Write 꺼짐)는 UV를 못 쓰므로 건너뜀 (외곽선은 원래 법선으로)
        var vertices = mesh.vertices;
        var normals = mesh.normals;
        var tangents = mesh.tangents;
        if (normals.Length != vertices.Length || tangents.Length != vertices.Length) return;

        // 같은 위치의 정점끼리 묶음 (UV · 법선이 갈라진 곳은 정점이 여러 개)
        float cell = Mathf.Max(mesh.bounds.size.magnitude * 1e-5f, 1e-7f);
        var position = new Vector3Int[vertices.Length];
        for (int i = 0; i < vertices.Length; i++) position[i] = Vector3Int.RoundToInt(vertices[i] / cell);

        // 위치마다 그 자리를 쓰는 삼각형 모서리들 (정점, 모서리 각도)
        var corners = new Dictionary<Vector3Int, List<(int vertex, float angle)>>();
        for (int s = 0; s < mesh.subMeshCount; s++)
        {
            if (mesh.GetTopology(s) != MeshTopology.Triangles) continue;
            var t = mesh.GetTriangles(s);
            for (int i = 0; i < t.Length; i += 3)
                for (int k = 0; k < 3; k++)
                {
                    int a = t[i + k], b = t[i + (k + 1) % 3], c = t[i + (k + 2) % 3];
                    float angle = Vector3.Angle(vertices[b] - vertices[a], vertices[c] - vertices[a]);
                    if (!corners.TryGetValue(position[a], out var list)) corners[position[a]] = list = new List<(int, float)>();
                    list.Add((a, angle));
                }
        }

        var smooth = new Vector3[vertices.Length];
        for (int i = 0; i < vertices.Length; i++)
        {
            Vector3 n = normals[i].normalized;
            Vector3 sum = Vector3.zero;
            if (corners.TryGetValue(position[i], out var list))
                foreach (var (vertex, angle) in list)
                {
                    Vector3 other = normals[vertex].normalized;
                    // 얇은 천의 앞 · 뒷면처럼 반대를 보는 면은 섞지 않음 (섞으면 법선이 0에 가까워짐)
                    if (Vector3.Dot(n, other) > -0.2f) sum += other * angle;
                }
            Vector3 s = sum.sqrMagnitude > 1e-12f ? sum.normalized : n;
            if (Vector3.Dot(s, n) < 0.25f) s = n;

            Vector3 tangent = ((Vector3)tangents[i]).normalized;
            Vector3 bitangent = Vector3.Cross(n, tangent) * tangents[i].w;
            smooth[i] = new Vector3(Vector3.Dot(s, tangent), Vector3.Dot(s, bitangent), Vector3.Dot(s, n));
        }
        mesh.SetUVs(Channel, smooth);
    }
}
