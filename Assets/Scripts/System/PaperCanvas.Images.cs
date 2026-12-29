using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 그림(텍스처)을 판에 얹는 부분: 리볼버 옆모습 같은 그림 파일과, 결과 화면이 찍어 둔 게임 화면.
/// 텍스처의 색은 sRGB 값 그대로 쓰므로 그림 파일은 sRGB 끄기(sRGBTexture 0)로 들여옴.
/// </summary>
public sealed partial class PaperCanvas
{
    static readonly int GrayId = Shader.PropertyToID("_Gray");
    static readonly int ContrastId = Shader.PropertyToID("_Contrast");
    static readonly int OpaqueId = Shader.PropertyToID("_Opaque");

    readonly Dictionary<Texture, Material> _pictures = new Dictionary<Texture, Material>();
    readonly Dictionary<UiTheme.Face, Material> _faces = new Dictionary<UiTheme.Face, Material>();
    readonly Dictionary<Font, Material> _foreign = new Dictionary<Font, Material>(); // 지금 언어가 아닌 언어의 글꼴

    Material TypeMaterial(UiTheme.Face face, Font font, Lang.Id language)
    {
        if (language != Lang.Current && face < UiTheme.Face.Display)
        {
            if (!_foreign.TryGetValue(font, out var other)) _foreign[font] = other = Make(_ink.shader);
            return other;
        }
        if (face == UiTheme.Face.Black) return _black;
        if (face == UiTheme.Face.Bold) return _bold;
        if (!_faces.TryGetValue(face, out var material)) _faces[face] = material = Make(_ink.shader);
        return material;
    }

    void DisposeImages()
    {
        foreach (var material in _pictures.Values) if (material) Object.Destroy(material);
        foreach (var material in _faces.Values) if (material) Object.Destroy(material);
        foreach (var material in _foreign.Values) if (material) Object.Destroy(material);
        _pictures.Clear();
        _faces.Clear();
        _foreign.Clear();
    }

    /// <summary>
    /// 이 텍스처를 그릴 재질. gray 0~1 = 흑백으로 바랜 정도, contrast 1 = 그대로 (임팩트 화면은 크게),
    /// opaque = 텍스처의 알파를 무시 (찍어 둔 게임 화면). 한 프레임에 같은 텍스처는 같은 값으로만 그려짐.
    /// </summary>
    Material Picture(Texture texture, float gray, float contrast, bool opaque)
    {
        if (!_pictures.TryGetValue(texture, out var material))
        {
            _pictures[texture] = material = Make(_ink.shader);
            material.mainTexture = texture;
        }
        material.SetFloat(GrayId, Mathf.Clamp01(gray));
        material.SetFloat(ContrastId, contrast);
        material.SetFloat(OpaqueId, opaque ? 1f : 0f);
        return material;
    }

    /// <summary>그림 한 장을 (x, y)부터 w × h 자리에 (지금 자리 옮기기를 따름). tint는 곱할 색과 투명도</summary>
    public void Image(Texture texture, float x, float y, float w, float h, Color32 tint, float gray = 0f, float contrast = 1f, bool opaque = false)
    {
        if (!Ready || !texture) return;
        tint = Faded(tint);
        Use(Pass.Image, Picture(texture, gray, contrast, opaque));
        Quad(Vertex(x, y, tint, new Vector2(0f, 1f)), Vertex(x + w, y, tint, new Vector2(1f, 1f)),
            Vertex(x + w, y + h, tint, new Vector2(1f, 0f)), Vertex(x, y + h, tint, new Vector2(0f, 0f)));
    }

    /// <summary>
    /// 그림을 top[i]와 bottom[i] 사이의 띠 모양으로 잘라 그림. map은 그림 전체가 놓이는 자리 (띠 밖은 안 그려짐).
    /// 찢어진 반쪽 화면처럼 들쭉날쭉한 가장자리를 만들 때 씀. n은 64 이하
    /// </summary>
    public void ImageStrip(Texture texture, Rect map, Vector2[] top, Vector2[] bottom, int n, Color32 tint, float gray = 0f, float contrast = 1f, bool opaque = false)
    {
        if (!Ready || !texture || n < 2) return;
        tint = Faded(tint);
        Use(Pass.Image, Picture(texture, gray, contrast, opaque));
        Vector2 Uv(Vector2 p) => new Vector2((p.x - map.x) / map.width, 1f - (p.y - map.y) / map.height);
        int a = Vertex(top[0].x, top[0].y, tint, Uv(top[0])), b = Vertex(bottom[0].x, bottom[0].y, tint, Uv(bottom[0]));
        for (int i = 1; i < n; i++)
        {
            int c = Vertex(top[i].x, top[i].y, tint, Uv(top[i])), d = Vertex(bottom[i].x, bottom[i].y, tint, Uv(bottom[i]));
            Quad(a, c, d, b);
            a = c;
            b = d;
        }
    }

    /// <summary>top[i]와 bottom[i] 사이를 단색 띠로 채움. n은 64 이하</summary>
    public void Strip(Vector2[] top, Vector2[] bottom, int n, Color32 color)
    {
        n = Mathf.Min(n, _left.Length);
        for (int i = 0; i < n; i++)
        {
            _left[i] = top[i];
            _right[i] = bottom[i];
        }
        FillStrip(n, color);
    }

    /// <summary>화면 가장자리가 어두워짐. 가운데 (rx, ry) 타원 안은 그대로, 바깥으로 갈수록 color에 가까워짐</summary>
    public void Vignette(float cx, float cy, float rx, float ry, Color32 color, float alpha)
    {
        if (alpha <= 0f) return;
        Use(Pass.Ink, _ink);
        var clear = color;
        clear.a = 0;
        var edge = color;
        edge.a = (byte)(255 * Mathf.Clamp01(alpha * Alpha));
        const int n = 48;
        int a = 0, b = 0, c = 0;
        for (int i = 0; i <= n; i++)
        {
            float t = Tau * i / n, x = Mathf.Cos(t), y = Mathf.Sin(t);
            int p = Vertex(cx + x * rx, cy + y * ry, clear);
            int q = Vertex(cx + x * rx * 1.65f, cy + y * ry * 1.65f, edge);
            int r = Vertex(cx + x * rx * 3.2f, cy + y * ry * 3.2f, edge);
            if (i > 0)
            {
                Quad(a, b, q, p);
                Quad(b, c, r, q);
            }
            a = p;
            b = q;
            c = r;
        }
    }

    /// <summary>글자 한 줄의 폭 (기준 좌표)</summary>
    public float TextWidth(string text, float size, UiTheme.Face face)
    {
        var font = UiTheme.FontOf(face);
        if (!font || string.IsNullOrEmpty(text)) return 0f;
        int px = Mathf.Clamp(Mathf.RoundToInt(size * Unit), 6, 160);
        font.RequestCharactersInTexture(text, px);
        float k = size / px, width = 0f;
        foreach (char ch in text)
            if (font.GetCharacterInfo(ch, out var info, px)) width += info.advance * k;
        return width;
    }
}
