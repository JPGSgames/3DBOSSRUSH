using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// WormBoss.fbx를 가져올 때 메시를 색칠할 부위별로 나눕니다 (원본에는 재질이 없음).
/// 몸통 · 머리: 0 = 살, 1 = 가시 · 이빨 (떨어져 있는 작은 조각) / 눈: 0 = 흰자, 1 = 눈동자.
/// 같은 이름으로 모델을 덮어써도 다시 나뉩니다.
/// </summary>
public class WormBossImport : AssetPostprocessor
{
    const float SpikeSize = 3f;     // 이보다 작은 조각은 가시 · 이빨 (m)
    const float PupilRadius = 0.36f;

    public override uint GetVersion() => 2;

    void OnPostprocessModel(GameObject root)
    {
        if (!assetPath.EndsWith("/WormBoss.fbx")) return;
        foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            bool eye = smr.name == "eye";
            if (!eye && smr.name != "body" && smr.name != "head") continue;
            var mesh = smr.sharedMesh;
            var vertices = mesh.vertices;
            for (int i = 0; i < vertices.Length; i++) vertices[i] = smr.transform.TransformPoint(vertices[i]);
            var triangles = mesh.triangles;
            var isDetail = eye ? FindPupil(vertices) : FindSmallParts(vertices, triangles);

            var main = new List<int>();
            var detail = new List<int>();
            for (int t = 0; t < triangles.Length; t += 3)
            {
                bool d = isDetail[triangles[t]] && isDetail[triangles[t + 1]] && isDetail[triangles[t + 2]];
                var list = d ? detail : main;
                list.Add(triangles[t]);
                list.Add(triangles[t + 1]);
                list.Add(triangles[t + 2]);
            }
            mesh.subMeshCount = 2;
            mesh.SetTriangles(main, 0);
            mesh.SetTriangles(detail, 1);
            smr.sharedMaterials = new[] { smr.sharedMaterial, smr.sharedMaterial };
        }
    }

    /// <summary>눈알 앞쪽(+Z) 가운데</summary>
    static bool[] FindPupil(Vector3[] v)
    {
        var bounds = new Bounds(v[0], Vector3.zero);
        foreach (var p in v) bounds.Encapsulate(p);
        var result = new bool[v.Length];
        for (int i = 0; i < v.Length; i++)
        {
            Vector3 d = v[i] - bounds.center;
            result[i] = d.z > 0f && new Vector2(d.x, d.y).magnitude < PupilRadius;
        }
        return result;
    }

    /// <summary>이어진 조각끼리 묶어 크기가 작은 조각의 점을 찾음 (UV 경계에서 나뉜 점은 위치로 합침)</summary>
    static bool[] FindSmallParts(Vector3[] v, int[] triangles)
    {
        var parent = new int[v.Length];
        var first = new Dictionary<Vector3Int, int>();
        for (int i = 0; i < v.Length; i++)
        {
            var key = Vector3Int.RoundToInt(v[i] * 10000f);
            if (!first.TryGetValue(key, out int same)) first[key] = same = i;
            parent[i] = same;
        }
        int Root(int i)
        {
            while (parent[i] != i) i = parent[i] = parent[parent[i]];
            return i;
        }
        for (int t = 0; t < triangles.Length; t += 3)
        {
            parent[Root(triangles[t + 1])] = Root(triangles[t]);
            parent[Root(triangles[t + 2])] = Root(triangles[t]);
        }

        var parts = new Dictionary<int, Bounds>();
        for (int i = 0; i < v.Length; i++)
        {
            int r = Root(i);
            if (!parts.TryGetValue(r, out var b)) b = new Bounds(v[i], Vector3.zero);
            b.Encapsulate(v[i]);
            parts[r] = b;
        }
        var result = new bool[v.Length];
        for (int i = 0; i < v.Length; i++) result[i] = parts[Root(i)].size.magnitude < SpikeSize;
        return result;
    }
}
