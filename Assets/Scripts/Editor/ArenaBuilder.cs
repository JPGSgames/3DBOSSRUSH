using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 메뉴: Tools > 3D Boss Rush > Build Arena
/// 어두운 회색 타일 바닥, 파츠로 조립한 벽, 닫힌 천장을 만들고 조명을 조금 낮춥니다.
/// 다시 실행하면 기존 Arena를 지우고 새로 만듭니다.
/// </summary>
public static class ArenaBuilder
{
    const string Folder = "Assets/Arena";
    const float WallHeight = 10f;
    const float SegmentWidth = 5f;

    // 밝기 설정
    const float SunIntensity = 1.1f;   // 기존 2.0
    static readonly Color Ambient = new Color(0.42f, 0.43f, 0.48f);

    [MenuItem("Tools/3D Boss Rush/Build Arena")]
    public static void Build()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning("Play를 끈 상태에서 실행해 주세요.");
            return;
        }
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", "Arena");

        var floorTex = CreateTextures("Floor", 0.23f, false);
        var wallTex = CreateTextures("Wall", 0.36f, true);

        // 바닥
        var ground = GameObject.Find("Ground");
        if (ground == null)
        {
            ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.localScale = new Vector3(5f, 1f, 5f);
            Undo.RegisterCreatedObjectUndo(ground, "Build Arena");
        }
        var groundRenderer = ground.GetComponent<MeshRenderer>();
        float half = groundRenderer.bounds.extents.x;
        float floorY = ground.transform.position.y;
        Vector3 center = new Vector3(ground.transform.position.x, floorY, ground.transform.position.z);

        // 텍스처 한 장에 타일 2x2개, 타일 한 변 2m
        Undo.RecordObject(groundRenderer, "Build Arena");
        groundRenderer.sharedMaterial = CreateMaterial("FloorTile", Color.white, floorTex,
            Vector2.one * (half * 2f / 4f), 0.12f);

        var wallMat = CreateMaterial("WallStone", Color.white, wallTex, new Vector2(1.25f, 2.5f), 0.05f);
        var pillarMat = CreateMaterial("Pillar", new Color(0.24f, 0.24f, 0.27f), null, Vector2.one, 0.1f);
        var trimMat = CreateMaterial("Trim", new Color(0.17f, 0.17f, 0.2f), null, Vector2.one, 0.15f);
        var ceilingMat = CreateMaterial("Ceiling", new Color(0.4f, 0.4f, 0.43f), null, Vector2.one, 0.05f);

        var old = GameObject.Find("Arena");
        if (old != null) Undo.DestroyObjectImmediate(old);
        var arena = new GameObject("Arena");
        arena.transform.position = center;
        Undo.RegisterCreatedObjectUndo(arena, "Build Arena");

        BuildWalls(arena.transform, half, wallMat, pillarMat, trimMat);
        BuildCeiling(arena.transform, half, ceilingMat, trimMat);
        ApplyLighting();

        // 벽에 붙었을 때 카메라가 벽 속을 비추지 않도록 여유를 둠
        var orbit = Object.FindFirstObjectByType<PlayerOrbitCamera>();
        if (orbit != null)
        {
            Undo.RecordObject(orbit, "Build Arena");
            orbit.collisionRadius = 0.4f;
        }

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log("Arena 생성 완료. Ctrl+S로 씬을 저장하세요.");
    }

    // ───────────────────────── 파츠 ─────────────────────────

    static void BuildWalls(Transform arena, float half, Material wall, Material pillar, Material trim)
    {
        var walls = Group(arena, "Walls");
        int segments = Mathf.CeilToInt(half * 2f / SegmentWidth);
        float width = half * 2f / segments;
        string[] names = { "North", "East", "South", "West" };

        for (int side = 0; side < 4; side++)
        {
            // 북쪽 벽을 만든 뒤 90도씩 돌려 네 면을 구성
            var group = Group(walls, names[side]);
            group.localRotation = Quaternion.Euler(0f, 90f * side, 0f);

            for (int i = 0; i < segments; i++)
                Part(group, "Panel", new Vector3(-half + width * (i + 0.5f), WallHeight / 2f, half + 0.5f),
                    new Vector3(width, WallHeight, 1f), wall, true);

            for (int i = 0; i <= segments; i++)
                Part(group, "Pillar", new Vector3(-half + width * i, WallHeight / 2f, half - 0.15f),
                    new Vector3(0.7f, WallHeight, 0.4f), pillar, true);

            Part(group, "BaseTrim", new Vector3(0f, 0.3f, half - 0.1f), new Vector3(half * 2f, 0.6f, 0.2f), trim, false);
            Part(group, "MiddleBand", new Vector3(0f, 5f, half - 0.08f), new Vector3(half * 2f, 0.3f, 0.16f), trim, false);
            Part(group, "TopTrim", new Vector3(0f, WallHeight - 0.35f, half - 0.15f),
                new Vector3(half * 2f, 0.7f, 0.3f), trim, false);
            Part(group, "Corner", new Vector3(half + 0.5f, WallHeight / 2f, half + 0.5f),
                new Vector3(1f, WallHeight, 1f), pillar, true);
        }
    }

    static void BuildCeiling(Transform arena, float half, Material slab, Material beam)
    {
        var ceiling = Group(arena, "Ceiling");
        float size = half * 2f + 2f;
        Part(ceiling, "Slab", new Vector3(0f, WallHeight + 0.5f, 0f), new Vector3(size, 1f, size), slab, true);

        int count = Mathf.RoundToInt(half * 2f / 10f);
        for (int i = 1; i < count; i++)
        {
            float p = -half + half * 2f / count * i;
            Part(ceiling, "BeamX", new Vector3(0f, WallHeight - 0.25f, p), new Vector3(half * 2f, 0.5f, 0.6f), beam, false);
            Part(ceiling, "BeamZ", new Vector3(p, WallHeight - 0.27f, 0f), new Vector3(0.6f, 0.5f, half * 2f), beam, false);
        }
    }

    static Transform Group(Transform parent, string name)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent, false);
        return t;
    }

    static void Part(Transform parent, string name, Vector3 position, Vector3 size, Material material, bool solid)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = position;
        go.transform.localScale = size;
        var renderer = go.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        // 그림자를 만들면 천장이 햇빛을 가려 실내 전체가 어두워지므로 끔
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        if (!solid) Object.DestroyImmediate(go.GetComponent<Collider>());
    }

    // ───────────────────────── 조명 ─────────────────────────

    static void ApplyLighting()
    {
        foreach (var light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
        {
            if (light.type != LightType.Directional) continue;
            Undo.RecordObject(light, "Build Arena");
            light.intensity = SunIntensity;
        }
        // 하늘에서 오는 빛 대신 고른 실내광을 사용
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = Ambient;
        RenderSettings.reflectionIntensity = 0.3f;
    }

    // ───────────────────────── 텍스처 / 머티리얼 ─────────────────────────

    struct TextureSet { public Texture2D albedo, normal; }

    /// <summary>이음새 없이 반복되는 돌 타일 텍스처와 노멀맵을 만듭니다.</summary>
    static TextureSet CreateTextures(string name, float baseGray, bool brick)
    {
        const int size = 512, cell = 256, grout = 4;
        var heights = new float[size * size];
        var colors = new Color[size * size];
        var random = new System.Random(name.Length * 977);

        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            int row = y / cell;
            int shifted = (x + (brick && row == 1 ? cell / 2 : 0)) % size;
            int lx = shifted % cell, ly = y % cell;
            int edge = Mathf.Min(Mathf.Min(lx, cell - 1 - lx), Mathf.Min(ly, cell - 1 - ly));

            float mottled = Noise(x, y, 8, size) * 0.5f + Noise(x, y, 32, size) * 0.3f + Noise(x, y, 128, size) * 0.2f - 0.5f;
            float speckle = (float)random.NextDouble() - 0.5f;
            float tileShade = (Hash(shifted / cell, row) - 0.5f) * 0.045f;
            float bevel = Mathf.Clamp01((edge - grout) / 8f);

            bool isGrout = edge < grout;
            float gray = isGrout
                ? baseGray * 0.5f + speckle * 0.03f
                : baseGray + tileShade + mottled * 0.13f + speckle * 0.045f;

            int index = y * size + x;
            colors[index] = new Color(gray, gray, gray * 1.05f, 1f);
            heights[index] = bevel + (isGrout ? 0f : mottled * 0.6f + speckle * 0.12f);
        }

        var normals = new Color[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float dx = heights[y * size + (x + 1) % size] - heights[y * size + (x + size - 1) % size];
            float dy = heights[(y + 1) % size * size + x] - heights[(y + size - 1) % size * size + x];
            Vector3 n = new Vector3(-dx * 1.6f, -dy * 1.6f, 1f).normalized;
            normals[y * size + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
        }

        return new TextureSet
        {
            albedo = SaveTexture($"{Folder}/{name}_Albedo.png", size, colors, false),
            normal = SaveTexture($"{Folder}/{name}_Normal.png", size, normals, true),
        };
    }

    // period 단위로 반복되는 값 노이즈
    static float Noise(int x, int y, int cells, int size)
    {
        float fx = (float)x * cells / size, fy = (float)y * cells / size;
        int ix = (int)fx, iy = (int)fy;
        float tx = Mathf.SmoothStep(0f, 1f, fx - ix), ty = Mathf.SmoothStep(0f, 1f, fy - iy);
        int nx = (ix + 1) % cells, ny = (iy + 1) % cells;
        return Mathf.Lerp(
            Mathf.Lerp(Hash(ix, iy), Hash(nx, iy), tx),
            Mathf.Lerp(Hash(ix, ny), Hash(nx, ny), tx), ty);
    }

    static float Hash(int x, int y)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xffff) / 65535f;
        }
    }

    static Texture2D SaveTexture(string path, int size, Color[] pixels, bool isNormal)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGB24, false);
        tex.SetPixels(pixels);
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);

        AssetDatabase.ImportAsset(path);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        importer.wrapMode = TextureWrapMode.Repeat;
        importer.anisoLevel = 8;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    static Material CreateMaterial(string name, Color color, TextureSet? textures, Vector2 tiling, float smoothness)
    {
        string path = $"{Folder}/{name}.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(material, path);
        }
        material.SetColor("_BaseColor", color);
        material.SetFloat("_Smoothness", smoothness);
        if (textures.HasValue)
        {
            material.SetTexture("_BaseMap", textures.Value.albedo);
            material.SetTexture("_BumpMap", textures.Value.normal);
            material.EnableKeyword("_NORMALMAP");
            material.SetTextureScale("_BaseMap", tiling);
        }
        EditorUtility.SetDirty(material);
        return material;
    }
}
