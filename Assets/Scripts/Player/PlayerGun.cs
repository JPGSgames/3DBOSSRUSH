using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 총 발사: 마우스 왼쪽 버튼. 누르고 있어도 발사 간격(fireInterval)이 지나야 다음 발이 나갑니다.
/// 리볼버라 6발을 다 쏘면 자동으로 재장전하고, 재장전하는 동안은 쏠 수 없습니다.
/// 조준점은 화면 가운데(락온 중이면 락온한 보스)이고, 총구(Muzzle)에서 그 점을 향해 쏩니다.
/// 맞은 보스는 BossTarget.TakeHit으로 피해를 받습니다.
/// 씬을 고치지 않도록 플레이가 시작되면 SimplePlayerMover가 있는 오브젝트에 자동으로 붙습니다.
/// 탄 · 장전 · 조준 방식은 아직 기획 전이라 모든 수치가 임시 값입니다.
/// 격발 모션은 GunFirePose가 맡습니다: 서 있을 때는 Blender 클립 FireOne을 재생하고 클립의 격발 프레임에 총이 나가며,
/// 움직일 때는 코드로 만든 임시 오른팔 자세가 겹칩니다. 슬라이딩 · 공중에서는 모션 없이(전과 같이) 쏩니다.
/// 쏠 때 다리와 골반은 원래 자세 그대로이고(서 있어도 달려도 몸 방향은 안 바뀜), 머리 · 허리 위 · 오른팔(GunFirePose)이
/// 조준점을 향합니다. 총알은 총구에서 조준점으로 나가고, 뒤쪽 조준도 허리 위를 비틀어 총구가 그쪽을 향하게 합니다.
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
    [Tooltip("쏜 뒤에도 머리 · 허리 위 · 오른팔이 조준한 쪽을 향한 채 있는 시간 (초). 다리와 골반은 돌지 않음")]
    public float faceTime = 0.35f;

    [Header("조준 퍼짐 · 크로스헤어 (모두 임시 값, 각도는 도 단위 반각)")]
    [Tooltip("가만히 서서 오래 겨눴을 때의 퍼짐 (가장 정확)")]
    public float minSpread = 0.5f;
    [Tooltip("움직이거나 공중에 있을 때의 퍼짐 (가장 부정확)")]
    public float maxSpread = 4f;
    [Tooltip("점프 · 낙하 등 공중에 있을 때의 퍼짐 (움직일 때보다 더 벌어짐)")]
    public float jumpSpread = 7f;
    [Tooltip("한 발 쏠 때마다 늘어나는 퍼짐")]
    public float fireKick = 1.5f;
    [Tooltip("가만히 있을 때 퍼짐이 좁아지는 속도 (도/초)")]
    public float shrinkRate = 2.5f;
    [Tooltip("움직일 때 퍼짐이 벌어지는 속도 (도/초)")]
    public float growRate = 14f;
    [Tooltip("움직임으로 보는 최소 속도 (m/s)")]
    public float moveThreshold = 0.3f;
    [Tooltip("줌했을 때 퍼짐 배율 (작을수록 더 정확)")]
    [Range(0.1f, 1f)] public float zoomSpreadScale = 0.5f;
    public Color crosshairColor = Color.white;

    [Header("줌 이동 (임시 값)")]
    [Tooltip("줌하는 동안 이동 속도 배율 (작을수록 느림)")]
    [Range(0.1f, 1f)] public float zoomMoveScale = 0.45f;

    [Header("이펙트")]
    public Color tracerColor = new Color(1f, 0.85f, 0.4f, 1f);
    public float tracerWidth = 0.04f;
    public float tracerTime = 0.06f;
    public float flashTime = 0.05f;

    [Header("소리 (임시: 코드로 만든 소리. 나중에 녹음한 소리로 바꾸려면 아래 클립을 채우세요)")]
    [Range(0f, 1f)] public float volume = 0.6f;
    public AudioClip shotClip;
    public AudioClip reloadClip;

    float _spread;           // 줌을 반영하기 전의 퍼짐
    Camera _camera;
    public float CurrentSpread => _spread * Mathf.Lerp(1f, zoomSpreadScale, _cam ? _cam.ZoomAmount : 0f);

    AudioSource _audio;
    SimplePlayerMover _mover;
    PlayerOrbitCamera _cam;
    Transform _muzzle;
    Light _flash;
    GunFirePose _pose;
    float _nextFireTime;
    float _poseUntil;      // 마지막 격발 요청 뒤 코드 자세의 팔을 들고 있는 시각
    float _queuedUntil;    // 팔이 올라가기 전에 뗀 짧은 클릭도 한 발은 나가게 기억해 둠
    int _ammo;
    float _reloadEndTime = -1f;   // 재장전이 끝나는 시각 (-1이면 재장전 중이 아님)
    public int Ammo => _ammo;
    public bool IsReloading => _reloadEndTime >= 0f;
    float _flashUntil;
    Material _tracerMaterial;
    Material _particleMaterial;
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
        _spread = maxSpread;
        _audio = gameObject.AddComponent<AudioSource>();
        _audio.playOnAwake = false;
        _audio.spatialBlend = 0f;
        if (shotClip == null) shotClip = MakeShotClip();
        if (reloadClip == null) reloadClip = MakeReloadClip(reloadTime);
        _mover = GetComponent<SimplePlayerMover>();
        _cam = _mover ? _mover.orbitCamera : null;
        if (_cam == null) _cam = FindFirstObjectByType<PlayerOrbitCamera>();
        _camera = _cam ? _cam.GetComponent<Camera>() : Camera.main;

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

    void Start()
    {
        var anim = GetComponentInChildren<CCharacterAnim>();
        if (anim == null || _muzzle == null || _mover == null) return;
        if (!anim.TryGetComponent(out _pose)) _pose = anim.gameObject.AddComponent<GunFirePose>();
        _pose.Setup(_mover, _muzzle);
        if (!_pose.enabled) _pose = null;   // 팔 뼈를 못 찾으면 모션 없이 쏨 (모션을 기다리다 영영 못 쏘지 않게)
    }

    void Update()
    {
        if (_flash.enabled && Time.time >= _flashUntil) _flash.enabled = false;

        if (IsReloading && Time.time >= _reloadEndTime)
        {
            _ammo = magazineSize;
            _reloadEndTime = -1f;
        }

        UpdateSpread();
        // 줌하는 동안 느리게 걸음 (줌 정도에 맞춰 부드럽게 바뀜)
        if (_mover) _mover.SpeedScale = Mathf.Lerp(1f, zoomMoveScale, _cam ? _cam.ZoomAmount : 0f);

        var mouse = Mouse.current;
        if (mouse == null || GameMenu.IsOpen || Time.timeScale <= 0f) return;

        // R: 수동 재장전 (탄이 다 차 있거나 이미 재장전 중이면 무시)
        var kb = Keyboard.current;
        if (kb != null && kb.rKey.wasPressedThisFrame && !IsReloading && _ammo < magazineSize)
            StartReload();
        // 커서가 풀려 있으면 이 클릭은 커서를 다시 잡는 용도
        if (Cursor.lockState != CursorLockMode.Locked) return;

        // 누르고 있으면 최소 간격마다 한 발. 재장전 중에는 발사하지 않음
        // (서 있을 때는 클립이 시작해 격발 프레임에 총이 나가므로, 클립은 발사 간격보다 그만큼 먼저 시작함)
        if (mouse.leftButton.wasPressedThisFrame) _queuedUntil = Time.time + QueueTime;
        bool wants = (mouse.leftButton.isPressed || Time.time < _queuedUntil) && !IsReloading && _ammo > 0;
        bool busy = _mover != null && (_mover.Airborne || _mover.Dodging || _mover.Rising || _mover.Sliding);
        bool shoot;
        if (_pose == null || busy)
        {
            // 슬라이딩 · 공중에서는 모션 없이 전과 같이 바로 쏨. 쏘던 모션은 끊음
            if (_pose != null) { _pose.Aiming = false; _pose.Cancel(); }
            shoot = wants && Time.time >= _nextFireTime;
        }
        else
        {
            if (wants) _poseUntil = Time.time + faceTime;
            _pose.Aiming = Time.time < _poseUntil;
            _pose.aimPoint = AimPoint(_camera ? _camera : Camera.main);
            shoot = wants && _pose.TryFire(Time.time >= _nextFireTime - _pose.ShotLead, Time.time >= _nextFireTime);
        }
        if (shoot)
        {
            _queuedUntil = 0f;
            _nextFireTime = Time.time + fireInterval;
            _ammo--;
            Fire();
            // 마지막 탄을 쏘면 바로 재장전
            if (_ammo <= 0) StartReload();
        }
    }

    const float QueueTime = 0.3f;

    void StartReload()
    {
        _reloadEndTime = Time.time + reloadTime;
        _audio.PlayOneShot(reloadClip, volume);
    }

    /// <summary>가만히 있으면 점점 좁아지고, 움직이거나 공중에 있으면 벌어짐</summary>
    void UpdateSpread()
    {
        bool airborne = _mover != null && _mover.Airborne;
        bool moving = _mover != null && (_mover.Speed > moveThreshold || _mover.Sliding);
        if (airborne)
            _spread = Mathf.MoveTowards(_spread, jumpSpread, growRate * Time.deltaTime);
        else if (moving)
            _spread = Mathf.MoveTowards(_spread, maxSpread, growRate * Time.deltaTime);
        else
            _spread = Mathf.MoveTowards(_spread, minSpread, shrinkRate * Time.deltaTime);
    }

    /// <summary>방향을 원뿔 안(반각 angle도)의 무작위 방향으로 흩뜨림</summary>
    static Vector3 ApplySpread(Vector3 direction, float angle)
    {
        if (angle <= 0.001f) return direction;
        Vector3 side = Vector3.Cross(direction, Vector3.up);
        if (side.sqrMagnitude < 0.001f) side = Vector3.right;
        side.Normalize();
        float tilt = angle * Mathf.Sqrt(Random.value);   // 원 안에 고르게 퍼지게
        return Quaternion.AngleAxis(Random.value * 360f, direction) * (Quaternion.AngleAxis(tilt, side) * direction);
    }

    /// <summary>지금 겨누는 곳: 락온 중이면 보스, 아니면 화면 가운데가 닿는 곳</summary>
    Vector3 AimPoint(Camera camera)
    {
        if (_cam != null && _cam.LockTarget != null) return _cam.LockTarget.LockPoint;
        if (camera == null) return transform.position + transform.forward * range;
        Ray view = camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        // 카메라와 캐릭터 사이(카메라가 벽 뒤에 있을 때의 그 벽 등)는 조준으로 치지 않음: 화면 가운데 줄에서 캐릭터 깊이부터 찾음
        Vector3 body = _muzzle ? _muzzle.position : transform.position + Vector3.up * 1.2f;
        float skip = Mathf.Max(0f, Vector3.Dot(body - view.origin, view.direction));
        Vector3 start = view.origin + view.direction * skip;
        return TryHit(start, view.direction, range * 1.5f, out RaycastHit viewHit)
            ? viewHit.point
            : start + view.direction * range;
    }

    void Fire()
    {
        Camera camera = _cam ? _cam.GetComponent<Camera>() : Camera.main;
        if (camera == null) return;

        Vector3 origin = _muzzle ? _muzzle.position : transform.position + Vector3.up * 1.2f;

        // 1) 어디를 겨누는지: 락온 중이면 보스, 아니면 화면 가운데
        Vector3 aimPoint = AimPoint(camera);

        // 2) 총구에서 그 점을 향해 발사
        Vector3 direction = ApplySpread((aimPoint - origin).normalized, CurrentSpread);
        _spread = Mathf.Min(Mathf.Max(maxSpread * 1.5f, jumpSpread), _spread + fireKick);
        Vector3 end = origin + direction * range;
        if (TryHit(origin, direction, range, out RaycastHit hit))
        {
            end = hit.point;
            var boss = hit.collider.GetComponentInParent<BossTarget>();
            bool hitBoss = boss != null && !boss.IsDead;
            if (hitBoss)
            {
                boss.TakeHit(damage, direction);
                if (_cam) _cam.HitImpact();
            }
            SpawnHitParticles(hit.point, hit.normal, hitBoss);
        }

        if (_pose != null) _pose.Kick();   // 코드 자세(움직일 때)의 반동. 서 있을 때는 클립이 반동을 가짐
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

    void DrawCrosshair(float scale)
    {
        if (_camera == null) return;
        // 퍼짐 각도를 화면 픽셀로: 화면 높이의 절반이 시야각의 절반에 해당
        float halfFov = _camera.fieldOfView * 0.5f * Mathf.Deg2Rad;
        float gap = Mathf.Tan(CurrentSpread * Mathf.Deg2Rad) / Mathf.Tan(halfFov) * (Screen.height * 0.5f);
        gap = Mathf.Max(gap, 3f * scale);
        float length = 10f * scale, thick = 2f * scale, outline = 1f * scale;
        Vector2 c = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);

        Color color = IsReloading ? new Color(1f, 1f, 1f, 0.35f) : crosshairColor;
        var oldColor = GUI.color;
        // 위 · 아래 · 왼쪽 · 오른쪽 선과 가운데 점. 어두운 테두리를 먼저 깔아 배경 위에서도 보이게 함
        for (int pass = 0; pass < 2; pass++)
        {
            float o = pass == 0 ? outline : 0f;
            GUI.color = pass == 0 ? new Color(0f, 0f, 0f, color.a * 0.8f) : color;
            GUI.DrawTexture(new Rect(c.x - thick / 2 - o, c.y - gap - length - o, thick + o * 2, length + o * 2), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(c.x - thick / 2 - o, c.y + gap - o, thick + o * 2, length + o * 2), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(c.x - gap - length - o, c.y - thick / 2 - o, length + o * 2, thick + o * 2), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(c.x + gap - o, c.y - thick / 2 - o, length + o * 2, thick + o * 2), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(c.x - thick / 2 - o, c.y - thick / 2 - o, thick + o * 2, thick + o * 2), Texture2D.whiteTexture);
        }
        GUI.color = oldColor;
    }

    void OnGUI()
    {
        if (GameMenu.IsOpen) return;
        float scale = Screen.height / 720f;
        DrawCrosshair(scale);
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

    /// <summary>맞은 자리에서 파편이 튀어 오름. 보스는 빨간 · 주황, 벽 · 바닥은 노란 불꽃 (임시 값)</summary>
    void SpawnHitParticles(Vector3 point, Vector3 normal, bool onBoss)
    {
        if (_particleMaterial == null)
        {
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default");
            _particleMaterial = new Material(shader);
        }

        var go = new GameObject("HitParticles");
        go.transform.SetPositionAndRotation(point + normal * 0.02f, Quaternion.LookRotation(normal));
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.duration = 0.5f;
        main.loop = false;
        main.playOnAwake = false;
        main.stopAction = ParticleSystemStopAction.Destroy;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.8f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(2f, onBoss ? 7f : 5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.06f, onBoss ? 0.2f : 0.12f);
        main.gravityModifier = 1.2f;
        main.startColor = onBoss
            ? new ParticleSystem.MinMaxGradient(new Color(1f, 0.15f, 0.1f), new Color(1f, 0.6f, 0.2f))
            : new ParticleSystem.MinMaxGradient(new Color(1f, 0.9f, 0.4f), new Color(1f, 0.6f, 0.2f));

        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)(onBoss ? 22 : 12)) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 40f;
        shape.radius = 0.03f;

        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));

        var fade = ps.colorOverLifetime;
        fade.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        fade.color = gradient;

        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = _particleMaterial;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;

        ps.Play();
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
