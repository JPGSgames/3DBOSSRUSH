using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 그래플링훅 (페르소나 5 방식): 맵의 정해진 갈고리 지점(GrapplePoint)을 화면에서 바라보고 G를 누르면,
/// 리볼버 총구에서 그 지점으로 갈고리가 걸리고 플레이어가 지점의 도착 자리로 날아가 섭니다.
/// 걸 수 있는 지점은 화면 안쪽 · 거리 안 · 가려지지 않은 곳이고, 그중 화면 가운데에 가장 가까운 것이 목표(G 표시)가 됩니다.
/// 날아가는 동안은 SimplePlayerMover의 일반 이동이 쉬고(grappling), 도착하면 Launch(0)으로 일반 이동에 돌려줍니다.
/// 플레이가 시작되면 플레이어에 자동으로 붙습니다(씬은 고치지 않음). 수치는 모두 임시 값입니다.
/// </summary>
public class GrapplingHook : MonoBehaviour
{
    [Tooltip("갈고리 키")]
    public Key key = Key.G;
    [Tooltip("걸 수 있는 거리 (m, 플레이어 몸에서)")]
    public float range = 40f;
    [Tooltip("이보다 가까운 지점은 걸지 않음 (m)")]
    public float minRange = 2.5f;
    [Tooltip("화면 가장자리에서 이만큼(0~0.5, 화면 비율) 안쪽에 보이는 지점만 걸 수 있음")]
    public float viewMargin = 0.1f;
    [Tooltip("날아가는 속도 (m/s)")]
    public float travelSpeed = 32f;
    [Tooltip("날아가는 최소 · 최대 시간 (초)")]
    public float minTime = 0.35f, maxTime = 1.3f;
    [Tooltip("도착한 뒤 다시 쏠 수 있을 때까지 (초)")]
    public float cooldown = 0.4f;
    [Tooltip("날아가는 동안 몸이 도는 속도 (도/초)")]
    public float turnSpeed = 1080f;
    public Color ropeColor = new Color(0.85f, 0.78f, 0.62f);
    public float ropeWidth = 0.05f;

    enum State { Idle, Traveling }
    State _state;
    SimplePlayerMover _mover;
    PlayerVitals _vitals;
    PlayerGun _gun;
    PlayerOrbitCamera _orbit;
    CharacterController _cc;

    GrapplePoint _target, _active;
    Vector3 _from, _to;
    float _t, _duration, _readyAt;
    LineRenderer _rope;
    Texture2D _ringTexture;
    GUIStyle _label;

    /// <summary>날아가는 중 (다른 기능이 참고할 수 있게)</summary>
    public static bool AnyActive { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => AnyActive = false;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        foreach (var mover in FindObjectsByType<SimplePlayerMover>(FindObjectsSortMode.None))
            if (!mover.TryGetComponent(out GrapplingHook _)) mover.gameObject.AddComponent<GrapplingHook>();
    }

    void Awake()
    {
        _mover = GetComponent<SimplePlayerMover>();
        _cc = GetComponent<CharacterController>();
        _vitals = PlayerVitals.Of(_mover);
        TryGetComponent(out _gun);
        _orbit = FindFirstObjectByType<PlayerOrbitCamera>();
    }

    void OnDisable() => Finish(false);

    Vector3 Origin
    {
        get
        {
            if (!_gun) TryGetComponent(out _gun);
            var muzzle = _gun ? _gun.Muzzle : null;
            return muzzle ? muzzle.position : transform.position + Vector3.up * 0.4f;
        }
    }

    Camera View
    {
        get
        {
            if (_orbit == null) _orbit = FindFirstObjectByType<PlayerOrbitCamera>();
            return _orbit ? _orbit.GetComponent<Camera>() : Camera.main;
        }
    }

    bool CanUse => !GameMenu.IsOpen && !_mover.inputLocked && !_mover.riding && !_mover.Down
        && !(_vitals && (_vitals.IsDead || _vitals.Knocked)) && Time.timeScale > 0f;

    /// <summary>CharacterController 중심에서 발까지 (도착 자리의 발 위치 → 몸 중심 위치 변환용)</summary>
    float FeetToCenter => _cc.height * 0.5f - _cc.center.y + _cc.skinWidth;

    void Update()
    {
        var kb = Keyboard.current;
        if (_state == State.Traveling)
        {
            if (!CanUse) { Finish(false); return; }
            Travel(Time.deltaTime);
            return;
        }
        _target = CanUse ? FindTarget() : null;
        if (kb != null && _target != null && kb[key].wasPressedThisFrame && Time.time >= _readyAt) Begin(_target);
    }

    // ───────────────────────── 겨냥 ─────────────────────────

    /// <summary>화면 안에서 가장 가운데에 가깝고 가려지지 않은 갈고리 지점</summary>
    GrapplePoint FindTarget()
    {
        var camera = View;
        if (camera == null) return null;
        Vector3 body = transform.position;
        GrapplePoint best = null;
        float bestScore = float.MaxValue;
        foreach (var point in GrapplePoint.All)
        {
            if (point == null) continue;
            float limit = point.range > 0f ? point.range : range;
            Vector3 anchor = point.Anchor;
            float distance = Vector3.Distance(body, anchor);
            if (distance > limit || distance < minRange) continue;
            if (Vector3.Distance(body, point.LandingFeet + Vector3.up * FeetToCenter) < 1.5f) continue; // 이미 도착 자리에 있음

            Vector3 vp = camera.WorldToViewportPoint(anchor);
            if (vp.z <= 0f || vp.x < viewMargin || vp.x > 1f - viewMargin || vp.y < viewMargin || vp.y > 1f - viewMargin) continue;
            float score = new Vector2(vp.x - 0.5f, vp.y - 0.5f).sqrMagnitude;
            if (score >= bestScore || !Visible(point, anchor)) continue;
            best = point;
            bestScore = score;
        }
        return best;
    }

    /// <summary>몸에서 지점까지 가리는 것이 없는지 (지점 바로 앞 0.6 m와 플레이어 · 지점 자신은 무시)</summary>
    bool Visible(GrapplePoint point, Vector3 anchor)
    {
        Vector3 from = transform.position + Vector3.up * 0.6f;
        Vector3 to = anchor - from;
        float length = to.magnitude - 0.6f;
        if (length <= 0f) return true;
        foreach (var hit in Physics.RaycastAll(from, to / to.magnitude, length, ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit.collider.transform.IsChildOf(transform) || hit.collider.transform.IsChildOf(point.transform)) continue;
            return false;
        }
        return true;
    }

    // ───────────────────────── 이동 ─────────────────────────

    void Begin(GrapplePoint point)
    {
        _active = point;
        _from = transform.position;
        _to = point.LandingFeet + Vector3.up * FeetToCenter;
        _duration = Mathf.Clamp(Vector3.Distance(_from, _to) / travelSpeed, minTime, maxTime);
        _t = 0f;
        _state = State.Traveling;
        AnyActive = true;
        _mover.grappling = true;
        EnsureRope();
    }

    void Travel(float dt)
    {
        _t = Mathf.Min(1f, _t + dt / _duration);
        // 먼저 빠르게 솟고(세로) 나중에 앞으로 나감(가로): 발판 모서리에 걸리지 않고 위로 올라섬
        float up = Mathf.Sin(_t * Mathf.PI * 0.5f);
        float along = _t * _t;
        Vector3 next = new Vector3(
            Mathf.Lerp(_from.x, _to.x, along), Mathf.Lerp(_from.y, _to.y, up), Mathf.Lerp(_from.z, _to.z, along));
        _cc.Move(next - transform.position);

        Vector3 flat = new Vector3(_to.x - _from.x, 0f, _to.z - _from.z);
        if (flat.sqrMagnitude > 0.25f)
            transform.rotation = Quaternion.RotateTowards(transform.rotation,
                Quaternion.LookRotation(flat, Vector3.up), turnSpeed * dt);

        if (_t >= 1f) Finish(true);
    }

    /// <summary>끝냄. arrived면 도착 자리에 정확히 서게 맞춤</summary>
    void Finish(bool arrived)
    {
        bool wasTraveling = _state == State.Traveling;
        _state = State.Idle;
        AnyActive = false;
        _readyAt = Time.time + cooldown;
        if (_rope) _rope.enabled = false;
        if (!wasTraveling || _mover == null) return;
        if (arrived && (transform.position - _to).sqrMagnitude > 0.04f)
        {
            _cc.enabled = false; // CharacterController는 끈 채로 옮겨야 위치가 바뀜
            transform.position = _to;
            _cc.enabled = true;
            Physics.SyncTransforms();
        }
        _mover.grappling = false;
        _mover.Launch(Vector3.zero);
        _active = null;
    }

    // ───────────────────────── 모습 ─────────────────────────

    void EnsureRope()
    {
        if (_rope == null)
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            var go = new GameObject("GrappleRope");
            _rope = go.AddComponent<LineRenderer>();
            _rope.positionCount = 2;
            _rope.startWidth = _rope.endWidth = ropeWidth;
            _rope.numCapVertices = 2;
            _rope.sharedMaterial = new Material(shader) { color = ropeColor };
            _rope.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _rope.receiveShadows = false;
            _rope.useWorldSpace = true;
        }
        _rope.enabled = true;
    }

    void LateUpdate()
    {
        if (_rope == null || !_rope.enabled || _active == null) return;
        _rope.SetPosition(0, Origin);
        _rope.SetPosition(1, _active.Anchor);
    }

    void OnGUI()
    {
        if (_state != State.Idle || GameMenu.IsOpen || !CanUse) return;
        var camera = View;
        if (camera == null) return;
        if (_ringTexture == null) _ringTexture = MakeRing();
        if (_label == null)
            _label = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };

        float scale = Screen.height / 720f;
        Color old = GUI.color;
        foreach (var point in GrapplePoint.All)
        {
            if (point == null) continue;
            float limit = point.range > 0f ? point.range : range;
            Vector3 sp = camera.WorldToScreenPoint(point.Anchor);
            if (sp.z <= 0f || Vector3.Distance(transform.position, point.Anchor) > limit) continue;
            bool targeted = point == _target;
            float size = (targeted ? 64f : 26f) * scale;
            var rect = new Rect(sp.x - size / 2f, Screen.height - sp.y - size / 2f, size, size);
            GUI.color = targeted ? new Color(1f, 1f, 1f, 1f) : new Color(1f, 1f, 1f, 0.45f);
            GUI.DrawTexture(rect, _ringTexture);
            if (!targeted) continue;
            _label.fontSize = Mathf.RoundToInt(28f * scale);
            GUI.color = new Color(0f, 0f, 0f, 0.7f);
            GUI.Label(new Rect(rect.x + 2f, rect.y + 2f, rect.width, rect.height), key.ToString(), _label);
            GUI.color = new Color(0.9f, 0.1f, 0.25f, 1f);
            GUI.Label(rect, key.ToString(), _label);
        }
        GUI.color = old;
    }

    static Texture2D MakeRing()
    {
        const int n = 64;
        var texture = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float r = Vector2.Distance(new Vector2(x, y), new Vector2(n / 2f - 0.5f, n / 2f - 0.5f)) / (n / 2f);
                float a = Mathf.Clamp01(1f - Mathf.Abs(r - 0.82f) / 0.12f);
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        texture.Apply();
        return texture;
    }

    void OnDestroy()
    {
        if (_rope) Destroy(_rope.gameObject);
        if (_ringTexture) Destroy(_ringTexture);
        AnyActive = false;
    }
}
