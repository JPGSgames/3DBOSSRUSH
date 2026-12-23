using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Q: 총구에서 마른 붓 가닥이 꼬인 빔을 쏩니다.
/// 1) 모으기: 총구로 붓결이 감겨 들어감. 총을 겨누면 닿을 곳까지 점선이 나옴
/// 2) 조준: 다 모은 채 겨눔. 왼쪽 클릭이나 시간이 지나면 쏨
/// 3) 뻗기 · 유지: 겨눈 곳(화면 가운데)을 따라가며, 벽 · 보스에 닿으면 거기서 멈춤
/// 4) 사라지기: 가늘어지며 사라지고, 빔 끝에서 폭발 + 화면 흔들림
/// 빔과 폭발의 모양은 SkillPaint가 그립니다 (시안 B, 2026-12-23 사용자 선택). 쏘는 순간의 흑백 화면과 집중선은 사용자 주문으로 뺐습니다.
/// 컷신은 없고(2026-12-23 사용자 주문), 그동안 C의 동작은 BeamPose가 맡습니다.
/// 플레이가 시작되면 플레이어에 자동으로 붙어 씬은 고치지 않습니다. 수치는 모두 임시 값입니다.
/// </summary>
[DefaultExecutionOrder(120)] // 팔 · 의상이 자리를 잡은 뒤의 총구 위치에서 그림
public class BeamSkill : MonoBehaviour
{
    [Header("키 · 타이밍 (effect.blend 24fps 기준, 임시 값)")]
    public Key key = Key.Q;
    [Tooltip("켜면 이 스크립트가 직접 키를 받음. 랜덤 스킬(RandomSkill)이 붙으면 꺼지고 거기서 시작시킴")]
    public bool useOwnKey = true;
    [Tooltip("모으는 시간. 이동안에도 화면이 보이고 겨눌 수 있음")]
    public float chargeTime = 1.2f;
    [Tooltip("빔이 뻗어 나가는 시간 (블렌드 36~41프레임)")]
    public float extendTime = 3f / 24f;
    [Tooltip("빔이 다 뻗은 뒤 유지되는 시간")]
    public float holdTime = 1.9f;
    [Tooltip("가늘어지며 사라지는 시간")]
    public float fadeTime = 0.25f;
    [Tooltip("빔이 끝난 뒤 추가 무적 시간 (초)")]
    public float safeAfterBeam = 2f;
    [Tooltip("끝난 뒤 다시 쓸 수 있을 때까지")]
    public float cooldown = 0.5f;

    [Header("조준 (임시 값)")]
    [Tooltip("다 모은 뒤 쏘기 전에 기다리며 조준하는 시간 (초). 0이면 바로 쏨")]
    public float aimTime = 0.8f;
    [Tooltip("모으는 시간 중 점선이 나오기 시작하는 지점 (0~1): 총을 앞으로 겨눈 뒤")]
    [Range(0f, 1f)] public float guideFrom = 0.55f;
    [Tooltip("조준하는 동안 왼쪽 클릭하면 기다리지 않고 바로 쏨")]
    public bool clickToFire = true;
    [Tooltip("조준하는 동안 총구에서 빔이 닿을 곳까지 점선을 긋고, 닿을 자리에 표시를 둠 (쏠 때가 다가올수록 빨리 깜빡이며 조여듦)")]
    public bool aimGuide = true;
    [ColorUsage(true, true)] public Color aimGuideColor = new Color(1.6f, 0.45f, 1.1f, 0.9f);
    [Tooltip("점선 굵기 (m)")]
    public float aimGuideWidth = 0.09f;

    [Header("피해 (임시 값)")]
    [Tooltip("빔에 닿은 보스가 1초에 받는 피해")]
    public float damagePerSecond = 18f;
    [Tooltip("피해를 주는 간격 (초)")]
    public float damageInterval = 0.15f;

    [Header("연출 카메라 (임시 값)")]
    [Tooltip("스킬을 쓰는 동안 카메라를 고정된 구도로 바꿈 (마우스 · 이동 입력은 멈춤)")]
    public bool cinematicCamera = true;
    [Tooltip("켜면 스킬을 쓰는 동안에도 마우스로 에임을 움직일 수 있음 (연출 카메라를 쓰지 않고 평소 카메라로). 이동은 여전히 멈춤")]
    public bool freeAim = true;
    /// <summary>연출 카메라를 실제로 쓰는지 (freeAim이면 쓰지 않음)</summary>
    bool CinemaOn => cinematicCamera && !freeAim;
    [Tooltip("총구 기준 카메라 자리: 오른쪽, 위, 뒤 (m). 모으는 동안 '가까이' 자리로 천천히 다가감")]
    public Vector3 shotFar = new Vector3(3.2f, 1.6f, 7.5f);
    public Vector3 shotNear = new Vector3(2.6f, 1.2f, 5.5f);
    [Tooltip("카메라가 바라보는 곳: 빔 방향으로 총구에서 이만큼 앞 (m)")]
    public float shotLookAhead = 12f;
    public float shotFov = 62f;
    [Tooltip("연출 카메라로 넘어가는 시간 / 원래 카메라로 돌아오는 시간 (초)")]
    public float shotBlendIn = 0.25f;
    public float shotBlendOut = 0.45f;
    [Tooltip("빔이 뻗는 순간 화면 흔들림 (m)")]
    public float shotShake = 0.18f;

    [Header("끝 폭발 (빔이 끝나는 순간, 임시 값)")]
    [Tooltip("빔이 끝나는 순간 빔 끝(닿은 곳)에서 폭발")]
    public bool endExplosion = true;
    [Tooltip("폭발 반지름 (m)")]
    public float blastRadius = 7f;
    [Tooltip("폭발의 빛이 사라지는 시간 (초)")]
    public float blastTime = 0.7f;
    [Tooltip("폭발 순간 화면 흔들림 (m)")]
    public float blastShake = 0.5f;
    [Tooltip("흔들림이 잦아드는 시간 (초)")]
    public float blastShakeTime = 0.8f;
    [Tooltip("폭발 범위 안 보스가 받는 피해 (0이면 없음)")]
    public int blastDamage = 16;

    [Header("크기 (m, 임시 값)")]
    [Tooltip("빔의 굵기 (반지름). 둘레를 비추는 빛의 범위를 정함. 그려지는 모양은 SkillPaintBeam에 있음")]
    public float coreRadius = 0.7f;
    [Tooltip("조준 점선이 총구에서 이만큼 떨어져 시작함")]
    public float chargeRadius = 1.4f;
    [Tooltip("빔이 닿는 최대 거리")]
    public float maxRange = 40f;
    [Tooltip("총구에서 1 m 멀어질 때마다 빔이 굵어지는 비율 (0이면 끝까지 같은 굵기)")]
    public float widenPerMeter = 0.12f;
    [Tooltip("가장 굵어졌을 때 총구 쪽 굵기의 몇 배까지")]
    public float widenMax = 5f;
    [Tooltip("빔이 겨눈 곳을 따라가는 빠르기 (1/초)")]
    public float aimFollow = 12f;

    [Tooltip("빔이 둘레를 비추는 빛의 색")]
    public Color lightColor = new Color(1f, 0.32f, 0.58f);

    enum Phase { Idle, Charge, Aim, Extend, Hold, Fade }

    public bool Active => _phase != Phase.Idle;
    /// <summary>모으기 진행 0~1 (동작이 읽음)</summary>
    public float ChargeProgress => _phase == Phase.Charge ? Mathf.Clamp01(_phaseTime / Mathf.Max(0.01f, chargeTime)) : 1f;
    /// <summary>다 모은 뒤 조준 진행 0~1</summary>
    public float AimProgress => _phase == Phase.Aim ? Mathf.Clamp01(_phaseTime / Mathf.Max(0.01f, aimTime)) : _phase == Phase.Charge ? 0f : 1f;
    /// <summary>빔이 나가기 시작한 뒤 지난 시간 (초). 쏘는 중이 아니면 -1</summary>
    public float FireTime => _phase switch { Phase.Extend => _phaseTime, Phase.Hold => extendTime + _phaseTime, Phase.Fade => extendTime + holdTime + _phaseTime, _ => -1f };
    public Vector3 MuzzlePosition => Origin();
    public Vector3 BeamDirection => _dir;
    public Transform EffectRoot => _root;
    /// <summary>누군가 빔을 쓰는 중 (총 발사를 막는 데 씀)</summary>
    public static bool AnyActive { get; private set; }

    Phase _phase;
    float _phaseTime, _nextReady, _length;
    float _damageTimer, _damageCarry, _camWeight, _shake, _charged;
    Vector3 _aimTarget;
    Vector3 _dir, _shotOrigin, _anchorLocal;   // 연출 카메라 기준점: 총구 자리 (몸 기준으로 따라감)
    float _anchorYVelocity;
    bool _hasHit;
    Collider _hitCollider;
    Camera _camera;

    // 끝 폭발
    Light _blastLight;
    float _blastTime = -1f, _blastShakeAmount;

    SimplePlayerMover _mover;
    PlayerOrbitCamera _cam;
    PlayerGun _gun;
    Transform _muzzle;

    Transform _root;
    Light _light;
    Light[] _beamLights;   // 빔을 따라 놓인 빛 (바닥이 빔 색으로 물듦)
    readonly RaycastHit[] _hits = new RaycastHit[16];

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        foreach (var mover in FindObjectsByType<SimplePlayerMover>(FindObjectsSortMode.None))
            if (!mover.TryGetComponent(out BeamSkill _)) mover.gameObject.AddComponent<BeamSkill>();
    }

    void Awake()
    {
        _mover = GetComponent<SimplePlayerMover>();
        _cam = _mover ? _mover.orbitCamera : null;
        if (_cam == null) _cam = FindFirstObjectByType<PlayerOrbitCamera>();
        _camera = _cam ? _cam.GetComponent<Camera>() : Camera.main;
        foreach (var t in GetComponentsInChildren<Transform>(true))
            if (t.name == "Muzzle") { _muzzle = t; break; }
        Build();
        var anim = GetComponentInChildren<CCharacterAnim>();
        if (anim && !anim.TryGetComponent(out BeamPose _)) anim.gameObject.AddComponent<BeamPose>(); // 빔 전용 동작
    }

    void OnDisable()
    {
        if (_phase != Phase.Idle)
        {
            Sfx.Stop("Beam_Charge");
            Sfx.Stop("Beam_Fire");
        }
        if (_root) _root.gameObject.SetActive(false);
        _phase = Phase.Idle;
        _camWeight = 0f;
        LockInput(false);
        SkillPaint.BeamEnd();
        _blastTime = -1f;
        _blastShakeAmount = 0f;
        if (_blastLight) _blastLight.enabled = false;
    }

    readonly List<Material> _seeThrough = new List<Material>();

    // 빔을 쏘는 동안: 카메라와 캐릭터 사이의 보스를 비쳐 보이게 함 (끝나면 0으로 되돌림)
    void UpdateSeeThrough()
    {
        if (!AnyActive || !_camera) return;
        if (_seeThrough.Count == 0)
            foreach (var boss in BossTarget.All)
            {
                if (boss == null) continue;
                foreach (var r in boss.GetComponentsInChildren<Renderer>())
                    foreach (var m in r.materials)
                        if (m.HasProperty("_NearClip")) _seeThrough.Add(m);
            }
        float reach = Vector3.Distance(_camera.transform.position, transform.position) + 1f;
        foreach (var m in _seeThrough)
            if (m) m.SetFloat("_NearClip", reach);
    }

    void EndSeeThrough()
    {
        foreach (var m in _seeThrough)
            if (m) m.SetFloat("_NearClip", 0f);
        _seeThrough.Clear();
    }

    void LockInput(bool locked)
    {
        AnyActive = locked;
        if (_cam) _cam.beamView = locked;
        if (!locked) EndSeeThrough();
        if (_mover) _mover.inputLocked = locked;
        if (_cam) _cam.inputLocked = locked && CinemaOn;
    }

    void OnDestroy()
    {
        if (_root) Destroy(_root.gameObject);
        if (_blastLight) Destroy(_blastLight.gameObject);
    }

    // ───────────────────────── 입력 · 단계 ─────────────────────────

    /// <summary>지금 빔을 시작할 수 있는지 (쓰는 중 · 식히는 중 · 메뉴 · 쓰러짐이면 안 됨)</summary>
    public bool CanBegin =>
        _phase == Phase.Idle && !GameMenu.IsOpen && Time.timeScale > 0f && Time.time >= _nextReady && !(_mover && _mover.Down);

    /// <summary>다른 스크립트(RandomSkill)가 빔을 시작시킴</summary>
    public void StartBeam()
    {
        if (CanBegin) Begin();
    }

    void Update()
    {
        if (!useOwnKey || !CanBegin) return;
        var kb = Keyboard.current;
        if (kb != null && kb[key].wasPressedThisFrame) Begin();
    }

    void Begin()
    {
        _phase = Phase.Charge;
        _phaseTime = 0f;
        _aimTarget = AimPoint();   // Q를 누른 순간 조준점이 가리키던 곳
        _dir = (_aimTarget - Origin()).normalized;
        if (_dir.sqrMagnitude < 0.5f) _dir = transform.forward;
        _damageTimer = 0f;
        _damageCarry = 0f;
        _charged = 0f;
        _shotOrigin = Origin();
        _anchorLocal = transform.InverseTransformPoint(_shotOrigin);
        _anchorYVelocity = 0f;
        LockInput(true);
        Sfx.Play("Beam_Charge");
        FaceBeam();
        _root.gameObject.SetActive(true);
    }

    void Next(Phase phase)
    {
        _phase = phase;
        _phaseTime = 0f;
        switch (phase)
        {
            case Phase.Extend:
                Sfx.Stop("Beam_Charge", 0.05f);
                Sfx.Play("Beam_Fire");
                if (_cam) _cam.HitImpact();
                _shake = shotShake;
                break;
            case Phase.Fade:
                if (endExplosion) Explode(Origin() + _dir * _length);
                SkillPaint.BeamResidue();
                break;
            case Phase.Idle:
                SkillPaint.BeamEnd();
                _root.gameObject.SetActive(false);
                _nextReady = Time.time + cooldown;
                LockInput(false);
                // 빔이 끝난 직후 잠깐 더 무적 (쏘던 자리에서 바로 맞지 않게)
                if (TryGetComponent(out PlayerVitals vitals)) vitals.GrantFullSafe(safeAfterBeam);
                break;
        }
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f || GameMenu.IsOpen) return;

        UpdateSeeThrough();
        if (_phase != Phase.Idle)
        {
            _phaseTime += dt;
            // 다 모으면 조준 단계로. 조준 시간이 지나거나 왼쪽 클릭하면 쏨
            if (_phase == Phase.Charge && _phaseTime >= chargeTime) Next(aimTime > 0f ? Phase.Aim : Phase.Extend);
            else if (_phase == Phase.Aim && (_phaseTime >= aimTime || FirePressed())) Next(Phase.Extend);
            else if (_phase == Phase.Extend && _phaseTime >= extendTime) Next(Phase.Hold);
            else if (_phase == Phase.Hold && _phaseTime >= holdTime) Next(Phase.Fade);
            else if (_phase == Phase.Fade && _phaseTime >= fadeTime) Next(Phase.Idle);
        }
        if (_phase != Phase.Idle) UpdateBeam(dt);
        UpdateCamera(dt);
        if (_blastTime >= 0f) UpdateBlast(dt);
    }

    // ───────────────────────── 조준 표시 ─────────────────────────

    LineRenderer _guide, _guideMark;

    /// <summary>조준 단계의 점선(총구 → 닿을 곳)과 닿을 자리의 빛나는 표시. BeamParticle 셰이더(더하기 합성)</summary>
    void BuildAimGuide(Shader particleShader)
    {
        var dash = new Material(particleShader);
        dash.SetFloat("_Star", 0f);
        dash.SetFloat("_Core", 0.45f);
        dash.SetFloat("_Glow", 0.5f);
        dash.SetFloat("_Intensity", 1.6f);
        // 줄 방향으로 늘어난 알맹이가 이어져 점선이 됨
        _guide = NewGuideLine("BeamAimGuide", dash, LineTextureMode.Tile);
        _guide.textureScale = new Vector2(0.35f, 1f);

        var mark = new Material(particleShader);
        mark.SetFloat("_Star", 0f);
        mark.SetFloat("_Core", 0.2f);
        mark.SetFloat("_Intensity", 2.2f);
        _guideMark = NewGuideLine("BeamAimMark", mark, LineTextureMode.Stretch);
    }

    LineRenderer NewGuideLine(string name, Material material, LineTextureMode mode)
    {
        var go = new GameObject(name);
        go.transform.SetParent(_root, false);
        var line = go.AddComponent<LineRenderer>();
        line.useWorldSpace = true;
        line.positionCount = 2;
        line.sharedMaterial = material;
        line.textureMode = mode;
        line.alignment = LineAlignment.View;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        line.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        go.SetActive(false);
        return line;
    }

    /// <summary>총을 겨눈 뒤부터 쏘기 전까지: 빔이 나갈 길을 점선으로, 닿을 자리를 표시. 쏠 때가 다가올수록 빨리 깜빡이고 표시가 조여듦</summary>
    void UpdateAimGuide(Vector3 origin)
    {
        float waited = _phase == Phase.Charge ? _phaseTime - chargeTime * guideFrom : _phase == Phase.Aim ? chargeTime * (1f - guideFrom) + _phaseTime : -1f;
        bool on = aimGuide && waited >= 0f && _guide && _guideMark;
        if (_guide) _guide.gameObject.SetActive(on);
        if (_guideMark) _guideMark.gameObject.SetActive(on);
        if (!on) return;

        float k = Mathf.Clamp01(waited / Mathf.Max(0.01f, chargeTime * (1f - guideFrom) + aimTime));
        float blink = GameSettings.ReduceFlash ? 1f : 0.7f + 0.3f * Mathf.Sin(waited * Mathf.Lerp(10f, 30f, k));
        Color color = aimGuideColor;
        color.a *= blink * Mathf.Clamp01(waited / 0.15f);
        Vector3 end = origin + _dir * _length;

        _guide.SetPosition(0, origin + _dir * Mathf.Min(chargeRadius, _length * 0.5f)); // 총구에 감기는 붓결 바깥에서 시작
        _guide.SetPosition(1, end);
        _guide.widthMultiplier = aimGuideWidth;
        _guide.startColor = _guide.endColor = color;

        // 닿을 자리: 카메라를 향한 정사각형 하나. 아무것에도 닿지 않으면 작게
        float size = Mathf.Lerp(2.4f, 1f, k) * (_hasHit ? 1f : 0.5f);
        Vector3 right = _camera ? _camera.transform.right : transform.right;
        _guideMark.SetPosition(0, end - right * (size * 0.5f));
        _guideMark.SetPosition(1, end + right * (size * 0.5f));
        _guideMark.widthMultiplier = size;
        _guideMark.startColor = _guideMark.endColor = color;
    }

    /// <summary>조준하는 동안 왼쪽 클릭: 바로 쏨 (조준 단계에 막 들어온 순간의 클릭은 받지 않음)</summary>
    bool FirePressed()
    {
        var mouse = Mouse.current;
        return clickToFire && mouse != null && _phaseTime > 0.1f && mouse.leftButton.wasPressedThisFrame;
    }

    /// <summary>몸이 빔 방향을 바라보게 (스킬을 쓰는 동안 계속)</summary>
    void FaceBeam()
    {
        Vector3 flat = _dir;
        flat.y = 0f;
        if (_mover && flat.sqrMagnitude > 0.001f) _mover.transform.rotation = Quaternion.LookRotation(flat, Vector3.up);
    }

    void UpdateBeam(float dt)
    {
        // 연출 카메라를 쓰면 Q를 누른 순간 조준점이 가리키던 곳을 계속 정확히 겨눔 (몸이 돌며 총구가 움직여도 그 점을 향함).
        // 연출 카메라가 꺼져 있으면 지금 조준점을 부드럽게 따라감
        FaceBeam(); // 총구 자리를 재기 전에 몸부터 돌림
        Vector3 origin = Origin();
        bool follow = !CinemaOn;
        if (follow) _aimTarget = AimPoint();
        Vector3 want = _aimTarget - origin;
        if (want.sqrMagnitude > 0.25f)
            _dir = follow ? Vector3.Slerp(_dir, want.normalized, 1f - Mathf.Exp(-aimFollow * dt)).normalized : want.normalized;
        FaceBeam();
        _root.SetPositionAndRotation(origin, Quaternion.LookRotation(_dir));
        _length = CastLength(origin, _dir, out _hasHit, out _hitCollider);

        bool waiting = _phase == Phase.Charge || _phase == Phase.Aim;
        float chargeSpan = chargeTime + extendTime;
        _charged = _phase switch
        {
            Phase.Charge => _phaseTime / chargeSpan,
            Phase.Aim => chargeTime / chargeSpan,   // 다 모은 채로 기다림
            Phase.Extend => (chargeTime + _phaseTime) / chargeSpan,
            _ => 1f,
        };
        float grow = _phase switch
        {
            Phase.Charge or Phase.Aim => 0f,
            Phase.Extend => EaseOut(_phaseTime / extendTime),
            Phase.Hold => 1f,
            _ => 1f - Mathf.Clamp01(_phaseTime / fadeTime),
        };
        UpdateAimGuide(origin);

        // 뻗을 때는 앞으로 쭉 뻗고, 끝날 때는 길이는 그대로 둔 채 가늘어짐
        float length = _phase == Phase.Fade ? _length : _length * grow;
        if (waiting) SkillPaint.BeamCharge(origin, _charged, dt);
        else
        {
            bool hitting = _hasHit && grow > 0.5f && _phase != Phase.Fade;
            if (hitting) Damage(dt);
            SkillPaint.BeamFire(origin, _dir, length, _phase == Phase.Fade ? grow : 1f, hitting, dt);
        }
        UpdateLights(origin, length, waiting ? _charged : grow, !waiting);
    }

    /// <summary>총구의 빛과, 쏘는 동안 빔을 따라 놓인 빛</summary>
    void UpdateLights(Vector3 origin, float length, float power, bool firing)
    {
        _light.intensity = Mathf.Lerp(3f, 20f, power) * (_phase == Phase.Fade ? Mathf.Clamp01(power / 0.35f) : 1f) * GameSettings.FlashScale;
        for (int i = 0; i < _beamLights.Length; i++)
        {
            float k = (i + 1f) / (_beamLights.Length + 1f);
            var l = _beamLights[i];
            l.enabled = firing;
            l.transform.position = origin + _dir * length * k;
            l.range = 8f + coreRadius * Widen(length * k) * 6f;
            l.intensity = _light.intensity * 0.6f;
        }
    }

    // ───────────────────────── 조준 · 길이 ─────────────────────────

    Vector3 Origin() => _muzzle ? _muzzle.position : transform.position + Vector3.up * 1.2f + transform.forward * 0.4f;

    Vector3 AimPoint()
    {
        if (!_gun) TryGetComponent(out _gun);
        Camera camera = _cam ? _cam.GetComponent<Camera>() : Camera.main;
        if (_gun) return _gun.AimPoint(camera);
        return Origin() + transform.forward * maxRange;
    }

    /// <summary>빔이 닿는 길이. 플레이어 자신과 트리거는 무시</summary>
    float CastLength(Vector3 origin, Vector3 dir, out bool hit, out Collider hitCollider)
    {
        int count = Physics.RaycastNonAlloc(origin, dir, _hits, maxRange, ~0, QueryTriggerInteraction.Ignore);
        float best = maxRange;
        hit = false;
        hitCollider = null;
        for (int i = 0; i < count; i++)
        {
            if (_hits[i].transform.IsChildOf(transform)) continue;
            if (_hits[i].distance < best) { best = _hits[i].distance; hit = true; hitCollider = _hits[i].collider; }
        }
        return Mathf.Max(0.05f, best);
    }

    /// <summary>빔에 닿은 보스에게 damageInterval마다 피해</summary>
    void Damage(float dt)
    {
        _damageTimer += dt;
        if (_damageTimer < damageInterval) return;
        float elapsed = _damageTimer;
        _damageTimer = 0f;
        var boss = _hitCollider ? _hitCollider.GetComponentInParent<BossTarget>() : null;
        if (boss == null || boss.IsDead) return;
        _damageCarry += damagePerSecond * elapsed;
        int damage = Mathf.FloorToInt(_damageCarry);
        if (damage <= 0) return;
        _damageCarry -= damage;
        // 빔을 끝까지 다 맞히면 경직 게이지가 난이도 비율만큼 참 (맞은 시간에 비례)
        boss.TakeHit(damage, _dir, null, false, Difficulty.BeamStunShare * elapsed / Mathf.Max(0.1f, holdTime));
    }

    // ───────────────────────── 연출 카메라 ─────────────────────────

    /// <summary>
    /// 스킬을 쓰는 동안 카메라를 총구 오른쪽 뒤의 고정된 구도로 옮김 (컷신처럼).
    /// 자유시점 카메라(PlayerOrbitCamera)가 자리를 잡은 뒤 그 위에 섞어 덮으므로, 섞는 정도를 내리면 원래 카메라로 부드럽게 돌아옴
    /// </summary>
    void UpdateCamera(float dt)
    {
        if (_camera == null) return;
        if (!CinemaOn) { _camWeight = 0f; BlastShake(dt); return; }
        // 빔이 끝난 뒤에도 폭발이 커지는 동안은 구도를 잡고 있다가 원래 카메라로 돌아감
        bool hold = _phase != Phase.Idle || (_blastTime >= 0f && _blastTime < blastTime * 0.5f);
        float target = hold ? 1f : 0f;
        float time = target > _camWeight ? shotBlendIn : shotBlendOut;
        _camWeight = Mathf.MoveTowards(_camWeight, target, dt / Mathf.Max(0.01f, time));
        if (_camWeight <= 0f) { BlastShake(dt); return; }

        // 구도는 그대로 두고 캐릭터를 따라감 (점프 · 이동 관성으로 움직여도 화면 밖으로 나가지 않게). 높이는 살짝 늦게 따라가 덜 출렁임
        Vector3 follow = transform.TransformPoint(_anchorLocal);
        _shotOrigin.x = follow.x;
        _shotOrigin.z = follow.z;
        _shotOrigin.y = Mathf.SmoothDamp(_shotOrigin.y, follow.y, ref _anchorYVelocity, 0.08f, Mathf.Infinity, dt);

        Vector3 forward = _dir;
        forward.y = 0f;
        forward = forward.sqrMagnitude > 1e-4f ? forward.normalized : transform.forward;
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        Vector3 offset = Vector3.Lerp(shotFar, shotNear, EaseOut(_charged));   // 모으는 동안 천천히 다가감
        Vector3 position = _shotOrigin + right * offset.x + Vector3.up * offset.y - forward * offset.z;
        Quaternion rotation = Quaternion.LookRotation(_shotOrigin + _dir * shotLookAhead - position);

        _shake = Mathf.MoveTowards(_shake, 0f, dt * Mathf.Max(0.01f, shotShake) * 3f);
        Vector2 jitter = Random.insideUnitCircle * (_shake * GameSettings.ScreenShake);
        position += rotation * new Vector3(jitter.x, jitter.y, 0f);

        float w = Mathf.SmoothStep(0f, 1f, _camWeight);
        var t = _camera.transform;
        t.SetPositionAndRotation(Vector3.Lerp(t.position, position, w), Quaternion.Slerp(t.rotation, rotation, w));
        _camera.fieldOfView = Mathf.Lerp(_camera.fieldOfView, shotFov, w);
        BlastShake(dt);
    }

    /// <summary>폭발 흔들림: 카메라가 자리를 잡은 뒤 위치 · 기울기를 마구 흔들고 점점 잦아듦 (카메라는 매 프레임 자리를 새로 잡으므로 쌓이지 않음)</summary>
    void BlastShake(float dt)
    {
        if (_blastShakeAmount <= 0f) return;
        _blastShakeAmount = Mathf.MoveTowards(_blastShakeAmount, 0f, dt * blastShake / Mathf.Max(0.05f, blastShakeTime));
        float k = _blastShakeAmount * GameSettings.ScreenShake;
        var t = _camera.transform;
        t.position += t.rotation * (Random.insideUnitSphere * k);
        t.rotation *= Quaternion.Euler(Random.Range(-1f, 1f) * k * 3f, Random.Range(-1f, 1f) * k * 3f, Random.Range(-1f, 1f) * k * 6f);
    }

    // ───────────────────────── 끝 폭발 ─────────────────────────

    void Explode(Vector3 at)
    {
        _blastTime = 0f;
        _blastShakeAmount = blastShake;
        _blastLight.transform.position = at;
        SkillPaint.BeamBlast(at, blastRadius);
        if (_cam) _cam.HitImpact();
        Sfx.At("Beam_Blast", at);
        UpdateBlast(0f);

        if (blastDamage <= 0) return;
        var hit = new HashSet<BossTarget>();
        foreach (var c in Physics.OverlapSphere(at, blastRadius, ~0, QueryTriggerInteraction.Collide))
        {
            var boss = c.GetComponentInParent<BossTarget>();
            if (boss == null || boss.IsDead || !hit.Add(boss)) continue;
            Vector3 push = boss.transform.position - at;
            boss.TakeHit(blastDamage, push.sqrMagnitude > 1e-4f ? push.normalized : _dir, null, false, 0f);
        }
    }

    /// <summary>폭발이 둘레를 비추는 빛이 잦아듦</summary>
    void UpdateBlast(float dt)
    {
        _blastTime += dt;
        float t = _blastTime / Mathf.Max(0.05f, blastTime);
        _blastLight.enabled = t < 1f;
        if (t >= 1f) { _blastTime = -1f; return; }
        _blastLight.range = blastRadius * 5f;
        _blastLight.intensity = 40f * (1f - t) * (1f - t) * GameSettings.FlashScale;
    }

    /// <summary>총구에서 meters만큼 떨어진 곳의 굵기 배율</summary>
    float Widen(float meters) => Mathf.Min(1f + widenPerMeter * Mathf.Max(0f, meters), Mathf.Max(1f, widenMax));

    static float EaseOut(float t)
    {
        t = Mathf.Clamp01(t);
        return 1f - (1f - t) * (1f - t) * (1f - t);
    }

    // ───────────────────────── 만들기 ─────────────────────────

    void Build()
    {
        _root = new GameObject("BeamVFX").transform;
        _light = NewLight("BeamLight", _root);
        _light.transform.localPosition = new Vector3(0f, 0f, 0.3f);
        _light.range = 25f;
        _beamLights = new Light[3];
        for (int i = 0; i < _beamLights.Length; i++) _beamLights[i] = NewLight("BeamLight" + (i + 1), _root);
        _blastLight = NewLight("BeamBlastLight", null);
        _blastLight.enabled = false;

        var particleShader = Resources.Load<Shader>("BeamParticle");
        if (particleShader) BuildAimGuide(particleShader);
        else Debug.LogWarning("BeamSkill: Resources의 BeamParticle 셰이더를 찾지 못해 조준 표시를 끕니다.");
        KillSilhouetteScreen.Keep(_root);
        _root.gameObject.SetActive(false);
    }

    Light NewLight(string name, Transform parent)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = lightColor;
        l.shadows = LightShadows.None;
        return l;
    }
}
