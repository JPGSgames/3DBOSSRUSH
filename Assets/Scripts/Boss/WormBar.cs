using UnityEngine;

/// <summary>
/// 지렁이 보스의 체력바. 가시 돋은 몸통이 그대로 막대입니다(얼굴 · 꼬리 없음, BossTarget의 OnGUI에서 부름).
/// 체력이 깎이면 오른쪽부터 결을 따라 너덜너덜하게 뜯겨 나가며 살점이 떨어지고, 잃은 자리에는 어두운 껍질이 남습니다.
/// 방금 잃은 만큼은 잠깐 하얗게 남았다가 줄고, 위험하면 몸이 박동에 맞춰 달아오릅니다. 수치는 모두 임시 값입니다.
/// 그림은 게임에 쓰는 WormBoss.fbx의 마디 26개를 곧게 펴서 그린 것입니다 (Resources/BossBar).
/// </summary>
public static class WormBar
{
    const float Length = 960f, Height = 80f;   // 그림의 크기 (1080p 픽셀, 가시까지)

    static readonly int MaskId = Shader.PropertyToID("_MaskTex"), StateId = Shader.PropertyToID("_State"), ShapeId = Shader.PropertyToID("_Shape");
    static Texture2D _body, _mask;
    static Material _material;
    static bool _tried;

    /// <summary>그림이 다 있으면 true. 아니면 BossTarget이 보통 막대를 그림</summary>
    public static bool Ready
    {
        get
        {
            if (!_tried)
            {
                _tried = true;
                _body = Resources.Load<Texture2D>("BossBar/WormBody");
                _mask = Resources.Load<Texture2D>("BossBar/WormBodyMask");
                var shader = Resources.Load<Shader>("BossBar/WormBar");
                if (_body && _mask && shader)
                {
                    _material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                    _material.SetTexture(MaskId, _mask);
                }
                else Debug.LogWarning("WormBar: 체력바 그림을 찾지 못했습니다 (Resources/BossBar)");
            }
            return _material;
        }
    }

    /// <summary>폭이 width일 때의 그림 높이 (가시까지)</summary>
    public static float HeightFor(float width) => width * Height / Length;

    /// <summary>area: 몸통 그림 전체가 들어갈 자리</summary>
    public static void Draw(Rect area, float scale, HealthBar.Look look)
    {
        if (Event.current.type != EventType.Repaint) return;
        float share = look.dead ? 0f : Mathf.Clamp01(look.shown);
        Shed(share);

        Rect shaken = HealthBar.Shaken(area, scale, look);
        _material.SetVector(StateId, new Vector4(share, Mathf.Clamp01(look.trail), look.flash * 0.85f, look.danger ? look.beat : 0f));
        _material.SetVector(ShapeId, new Vector4(Length, area.width / Length, look.alpha, 0f));
        Graphics.DrawTexture(shaken, _body, _material, 0);
        DrawChips(area, look.alpha);
    }

    // ───────────────────────── 살점 ─────────────────────────

    struct Chip
    {
        public Vector2 at, speed;   // 막대 그림 안의 자리와 속도 (1080p 픽셀)
        public float size, spin, born, life;
        public Color color;
    }

    const float Gravity = 840f;
    static readonly Color Ink = new Color32(27, 13, 18, 255);
    static readonly Color[] Skins = { new Color32(200, 50, 79, 255), new Color32(238, 90, 112, 255), new Color32(122, 29, 58, 255), new Color32(231, 179, 182, 255) };
    static readonly Vector2[] Corners = { new Vector2(0f, 1.2f), new Vector2(1.7f, 0.7f), new Vector2(3f, 1.1f), new Vector2(4.6f, 0.6f) };   // 각도, 반지름

    static readonly Chip[] _chips = new Chip[48];
    static int _next;
    static float _lastShare;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Clear()
    {
        System.Array.Clear(_chips, 0, _chips.Length);
        _lastShare = 0f;
    }

    /// <summary>지난번보다 줄었으면 줄어든 자리에서 살점이 떨어짐. 많이 깎일수록 많이</summary>
    static void Shed(float share)
    {
        float was = _lastShare;
        _lastShare = share;
        if (share >= was) return;
        int count = Mathf.Clamp(Mathf.RoundToInt((was - share) * 160f), 2, 16);
        for (int i = 0; i < count; i++)
            _chips[_next++ % _chips.Length] = new Chip
            {
                at = new Vector2(Random.Range(share, was) * Length, Height * 0.5f + Random.Range(-18f, 18f)),
                speed = new Vector2(Random.Range(-40f, 90f), Random.Range(-170f, -20f)),
                size = Random.Range(3.5f, 8.5f), spin = Random.Range(-9f, 9f), born = Time.time, life = Random.Range(0.45f, 0.8f),
                color = Skins[Random.Range(0, Skins.Length)],
            };
    }

    static void DrawChips(Rect area, float alpha)
    {
        bool open = false;
        float unit = area.width / Length;
        foreach (Chip chip in _chips)
        {
            float age = Time.time - chip.born;
            if (chip.life <= 0f || age < 0f || age >= chip.life) continue;
            if (!open)
            {
                open = true;
                _material.SetPass(1);
                GL.Begin(GL.TRIANGLES);
            }
            Vector2 at = area.position + (chip.at + chip.speed * age + new Vector2(0f, Gravity * 0.5f * age * age)) * unit;
            float size = chip.size * unit * Mathf.Min(1f, (chip.life - age) / 0.2f), turn = chip.spin * age;
            Shape(at, size * 1.45f, turn, UiTheme.Fade(Ink, alpha));
            Shape(at, size, turn, UiTheme.Fade(chip.color, alpha));
        }
        if (open) GL.End();
    }

    static void Shape(Vector2 at, float size, float turn, Color color)
    {
        GL.Color(color);
        Vector2 first = Corner(0, at, size, turn);
        for (int i = 1; i < Corners.Length - 1; i++)
        {
            GL.Vertex(first);
            GL.Vertex(Corner(i, at, size, turn));
            GL.Vertex(Corner(i + 1, at, size, turn));
        }
    }

    static Vector2 Corner(int i, Vector2 at, float size, float turn)
    {
        float angle = Corners[i].x + turn;
        return at + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (Corners[i].y * size);
    }
}
