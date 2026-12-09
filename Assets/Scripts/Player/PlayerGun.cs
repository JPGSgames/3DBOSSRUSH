using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 총 발사: 마우스 왼쪽 버튼. 누르고 있어도 발사 간격(fireInterval)이 지나야 다음 발이 나갑니다.
/// 리볼버라 6발을 다 쏘면 자동으로 재장전하고, 재장전하는 동안은 쏠 수 없습니다.
/// 조준점은 화면 가운데(락온 중이면 락온한 보스)이고, 총구(Muzzle)에서 그 점을 향해 쏩니다.
/// 맞은 보스는 BossTarget.TakeHit으로 피해를 받습니다.
/// 씬을 고치지 않도록 플레이가 시작되면 SimplePlayerMover가 있는 오브젝트에 자동으로 붙습니다.
/// 탄 · 장전 · 조준 방식은 아직 기획 전이라 모든 수치가 임시 값입니다.
/// </summary>
public class PlayerGun : MonoBehaviour
{
    [Header("발사 (모두 임시 값)")]
    [Tooltip("한 발당 피해")]
    public int damage = 10;
    [Tooltip("한 번에 들어가는 탄 수 (리볼버)")]
    public int magazineSize = 6;
    [Tooltip("자동 재장전에 걸리는 시간 (초)")]
    public float reloadTime = 1.8f;
    [Tooltip("한 발과 다음 발 사이 최소 간격 (초). 누르고 있어도 이 간격마다 한 발씩만 나감")]
    public float fireInterval = 0.4f;
    public float range = 80f;
    [Tooltip("쏠 때 몸이 조준 방향을 바라보는 시간 (초)")]
    public float faceTime = 0.35f;

    [Header("이펙트")]
    public Color tracerColor = new Color(1f, 0.85f, 0.4f, 1f);
    public float tracerWidth = 0.04f;
    public float tracerTime = 0.06f;
    public float flashTime = 0.05f;

    [Header("소리 (임시: 코드로 만든 소리. 나중에 녹음한 소리로 바꾸려면 아래 클립을 채우세요)")]
    [Range(0f, 1f)] public float volume = 0.6f;
    public AudioClip shotClip;
    public AudioClip reloadClip;

    AudioSource _audio;
    SimplePlayerMover _mover;
    PlayerOrbitCamera _cam;
    Transform _muzzle;
    Light _flash;
    float _nextFireTime;
    int _ammo;
    float _reloadEndTime = -1f;   // 재장전이 끝나는 시각 (-1이면 재장전 중이 아님)
    public int Ammo => _ammo;
    public bool IsReloading => _reloadEndTime >= 0f;
    float _flashUntil;
    Material _tracerMaterial;
    readonly RaycastHit[] _hits = new RaycastHit[16];

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        foreach (var mover in FindObjectsByType<SimplePlayerMover>(FindObjectsSortMode.None))
            if (!mover.TryGetComponent(out PlayerGun _)) mover.gameObject.AddComponent<PlayerGun>();
    }

    void Awake()
    {
        _ammo = magazineSize;
        _audio = gameObject.AddComponent<AudioSource>();
        _audio.playOnAwake = false;
        _audio.spatialBlend = 0f;
        if (shotClip == null) shotClip = MakeShotClip();
        if (reloadClip == null) reloadClip = MakeReloadClip(reloadTime);
        _mover = GetComponent<SimplePlayerMover>();
        _cam = _mover ? _mover.orbitCamera : null;
        if (_cam == null) _cam = FindFirstObjectByType<PlayerOrbitCamera>();

        // 총 프리팹의 총구. 없으면 가슴 높이에서 쏨
        foreach (var t in GetComponentsInChildren<Transform>(true))
            if (t.name == "Muzzle") { _muzzle = t; break; }

        var lightObject = new GameObject("MuzzleFlash");
        lightObject.transform.SetParent(_muzzle ? _muzzle : transform, false);
        _flash = lightObject.AddComponent<Light>();
        _flash.type = LightType.Point;
        _flash.color = tracerColor;
        _flash.range = 4f;
        _flash.intensity = 4f;
        _flash.shadows = LightShadows.None;
        _flash.enabled = false;
    }

    void Update()
    {
        if (_flash.enabled && Time.time >= _flashUntil) _flash.enabled = false;

        if (IsReloading && Time.time >= _reloadEndTime)
        {
            _ammo = magazineSize;
            _reloadEndTime = -1f;
        }

        var mouse = Mouse.current;
        if (mouse == null || GameMenu.IsOpen || Time.timeScale <= 0f) return;
        // 커서가 풀려 있으면 이 클릭은 커서를 다시 잡는 용도
        if (Cursor.lockState != CursorLockMode.Locked) return;

        // 누르고 있으면 최소 간격마다 한 발. 재장전 중에는 발사하지 않음
        if (mouse.leftButton.isPressed && !IsReloading && _ammo > 0 && Time.time >= _nextFireTime)
        {
            _nextFireTime = Time.time + fireInterval;
            _ammo--;
            Fire();
            // 마지막 탄을 쏘면 바로 재장전
            if (_ammo <= 0)
            {
                _reloadEndTime = Time.time + reloadTime;
                _audio.PlayOneShot(reloadClip, volume);
            }
        }
    }

    void Fire()
    {
        Camera camera = _cam ? _cam.GetComponent<Camera>() : Camera.main;
        if (camera == null) return;

        Vector3 origin = _muzzle ? _muzzle.position : transform.position + Vector3.up * 1.2f;

        // 1) 어디를 겨누는지: 락온 중이면 보스, 아니면 화면 가운데
        Vector3 aimPoint;
        if (_cam != null && _cam.LockTarget != null)
            aimPoint = _cam.LockTarget.LockPoint;
        else
        {
            Ray view = camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            aimPoint = TryHit(view.origin, view.direction, range * 1.5f, out RaycastHit viewHit)
                ? viewHit.point
                : view.origin + view.direction * range;
        }

        // 2) 총구에서 그 점을 향해 발사
        Vector3 direction = (aimPoint - origin).normalized;
        Vector3 end = origin + direction * range;
        if (TryHit(origin, direction, range, out RaycastHit hit))
        {
            end = hit.point;
            var boss = hit.collider.GetComponentInParent<BossTarget>();
            if (boss != null && !boss.IsDead)
            {
                boss.TakeHit(damage, direction);
                if (_cam) _cam.HitImpact();
            }
        }

        // 몸이 겨눈 방향을 바라보게
        Vector3 flat = direction;
        flat.y = 0f;
        if (_mover && flat.sqrMagnitude > 0.001f) _mover.Face(flat.normalized, faceTime);

        _audio.PlayOneShot(shotClip, volume);
        ShowTracer(origin, end);
        _flash.enabled = true;
        _flashUntil = Time.time + flashTime;
    }

    // ───────────────────────── 임시 소리 (코드로 만듦) ─────────────────────────

    const int SampleRate = 44100;

    /// <summary>총소리: 짧은 잡음 폭발 + 낮은 울림</summary>
    static AudioClip MakeShotClip()
    {
        var rng = new System.Random(1);
        int n = (int)(SampleRate * 0.4f);
        var data = new float[n];
        float low = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
            low += (noise - low) * 0.25f;   // 잡음을 눌러 둔탁하게
            float boom = Mathf.Sin(2f * Mathf.PI * (140f - 90f * t) * t) * Mathf.Exp(-t * 14f);
            float crack = noise * Mathf.Exp(-t * 45f);
            data[i] = Mathf.Clamp((crack * 0.7f + low * Mathf.Exp(-t * 16f) * 1.2f + boom * 0.9f) * 0.9f, -1f, 1f);
        }
        return MakeClip("GunShot", data);
    }

    /// <summary>재장전 소리: 철컥 소리를 시간에 맞춰 여러 번 (열기 → 탄 넣기 → 닫기)</summary>
    static AudioClip MakeReloadClip(float length)
    {
        int n = (int)(SampleRate * Mathf.Max(0.5f, length));
        var data = new float[n];
        var rng = new System.Random(2);
        // (시작 비율, 세기, 높이)
        AddClick(data, rng, 0.05f * length, 1.0f, 1400f);                    // 실린더 열림
        for (int i = 0; i < 6; i++)
            AddClick(data, rng, (0.28f + i * 0.085f) * length, 0.45f, 2400f + i * 90f); // 탄 하나씩 넣기
        AddClick(data, rng, 0.88f * length, 1.0f, 1100f);                    // 닫힘
        return MakeClip("Reload", data);
    }

    static void AddClick(float[] data, System.Random rng, float time, float gain, float pitch)
    {
        int start = (int)(time * SampleRate);
        int len = (int)(SampleRate * 0.06f);
        for (int i = 0; i < len && start + i < data.Length; i++)
        {
            float t = i / (float)SampleRate;
            float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
            float tone = Mathf.Sin(2f * Mathf.PI * pitch * t);
            data[start + i] += (noise * 0.5f + tone * 0.6f) * Mathf.Exp(-t * 90f) * gain * 0.6f;
        }
    }

    static AudioClip MakeClip(string name, float[] data)
    {
        var clip = AudioClip.Create(name, data.Length, 1, SampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    void OnGUI()
    {
        if (GameMenu.IsOpen) return;
        float scale = Screen.height / 720f;
        var style = new GUIStyle(GUI.skin.label)
        {
            fontSize = Mathf.RoundToInt(28 * scale),
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.LowerRight
        };
        style.normal.textColor = IsReloading ? new Color(1f, 0.6f, 0.3f) : Color.white;
        string text = IsReloading ? "재장전 중..." : _ammo + " / " + magazineSize;
        var rect = new Rect(0f, 0f, Screen.width - 30f * scale, Screen.height - 24f * scale);
        GUI.Label(rect, text, style);
    }

    /// <summary>자기 자신(플레이어와 그 자식)은 건너뛰고 가장 가까운 충돌체를 찾음</summary>
    bool TryHit(Vector3 origin, Vector3 direction, float distance, out RaycastHit result)
    {
        int count = Physics.RaycastNonAlloc(origin, direction, _hits, distance, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        result = default;
        bool found = false;
        for (int i = 0; i < count; i++)
        {
            if (_hits[i].transform.IsChildOf(transform)) continue;
            if (_hits[i].distance < best)
            {
                best = _hits[i].distance;
                result = _hits[i];
                found = true;
            }
        }
        return found;
    }

    void ShowTracer(Vector3 from, Vector3 to)
    {
        if (_tracerMaterial == null)
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            _tracerMaterial = new Material(shader) { color = tracerColor };
        }

        var go = new GameObject("Tracer");
        var line = go.AddComponent<LineRenderer>();
        line.sharedMaterial = _tracerMaterial;
        line.positionCount = 2;
        line.SetPosition(0, from);
        line.SetPosition(1, to);
        line.startWidth = line.endWidth = tracerWidth;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        Destroy(go, tracerTime);
    }
}
