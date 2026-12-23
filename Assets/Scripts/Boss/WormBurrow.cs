using UnityEngine;

/// <summary>
/// 지렁이가 땅속에 있는 동안 플레이어가 할 일을 줍니다.
/// - 머리 위 바닥이 불룩 솟은 흙더미(돌 조각)가 따라다니고, 이 흙더미를 쏘면 몸통을 맞힌 것과 같은 피해가 들어갑니다(머리 판정 없음).
/// - 튀어나오기 조금 전부터 그 자리에 붉은 경고 원이 생겨 차오르고, 다 차면 튀어나옵니다. 원 밖으로 피하면 됩니다.
/// WormChase가 매 프레임 Follow · Warn을 부르고, 부르지 않은 프레임에는 서서히 사라집니다. 모두 코드로 만듭니다. 수치는 임시 값입니다.
/// </summary>
public class WormBurrow : MonoBehaviour
{
    [Tooltip("흙더미의 반지름 (m). 쏴서 맞히는 범위도 같음")]
    public float moundRadius = 1.7f;
    [Tooltip("흙더미가 바닥에서 솟는 높이 (m)")]
    public float moundHeight = 0.7f;
    [Tooltip("경고 원의 반지름 (m)")]
    public float warnRadius = 3.6f;
    public Color warnColor = new Color(1f, 0.25f, 0.3f, 0.85f);

    const int RockCount = 9;

    Transform _mound, _warn;
    readonly Transform[] _rocks = new Transform[RockCount];
    readonly Vector3[] _rockHome = new Vector3[RockCount];
    SphereCollider _hitBox;
    Collider _player;
    Material _warnMaterial;
    Mesh _quad;
    float _show, _warnShow, _warnFill, _wobble;
    bool _follow, _warning, _rocksOn = true;
    Vector3 _target, _warnAt;
    WormHole _hole;
    BossTarget _boss;

    /// <summary>땅속 머리의 바로 위 바닥 (이번 프레임)</summary>
    public void Follow(Vector3 ground, bool rocks = true)
    {
        _rocksOn = rocks;
        _follow = true;
        _target = ground;
    }

    /// <summary>튀어나올 자리와 남은 정도 (0 = 막 보이기 시작, 1 = 지금 나옴)</summary>
    public void Warn(Vector3 point, float fill)
    {
        _warning = true;
        _warnAt = point;
        _warnFill = Mathf.Clamp01(fill);
    }

    /// <summary>바닥이 뚫린 순간: 경고 원도 바닥과 함께 깨져 바로 없어짐 (뚫린 구멍 위에 떠서 붉게 물들이지 않게)</summary>
    public void EndWarn()
    {
        _warning = false;
        _warnShow = 0f;
    }

    float _usedScale;

    /// <summary>보스 몸 크기가 바뀌면(난이도) 흙더미 · 경고 원도 같은 비율로</summary>
    public void Rescale(float scale)
    {
        if (_usedScale <= 0f || scale <= 0f) return;
        float r = scale / _usedScale;
        moundRadius *= r;
        moundHeight *= r;
        warnRadius *= r;
        _usedScale = scale;
    }

    void Awake()
    {
        _hole = GetComponent<WormHole>();
        _boss = GetComponent<BossTarget>();
        if (TryGetComponent(out WormBoss worm) && worm.scale > 0f) // 큰 지렁이는 흙더미 · 예고도 크게
        {
            _usedScale = worm.scale;
            moundRadius *= worm.scale;
            moundHeight *= worm.scale;
            warnRadius *= worm.scale;
        }
        if (_boss) _boss.Damaged += OnDamaged;
    }

    void OnDestroy()
    {
        if (_boss) _boss.Damaged -= OnDamaged;
        if (_mound) Destroy(_mound.gameObject);
        if (_warn) Destroy(_warn.gameObject);
        if (_warnMaterial) Destroy(_warnMaterial);
        if (_quad) Destroy(_quad);
    }

    // 흙더미를 맞히면 흙이 튐 (보스는 땅속이라 번쩍임이 안 보이므로)
    void OnDamaged(Vector3 direction)
    {
        if (_show < 0.5f || !_hole) return;
        _wobble = 1f;
        _hole.Dust(4, 3f, 0.6f, 1.4f, _mound.position);
        _hole.Pebbles(6, _mound.position);
    }

    void Build()
    {
        // 흙더미가 있어도 돌이나 맞힘 판정이 사라졌으면(플레이 중 스크립트를 다시 불러온 뒤 등) 다시 만듦
        if (_mound && _hitBox && _rocks[0]) return;
        if (_mound) Destroy(_mound.gameObject);
        if (_warn) Destroy(_warn.gameObject);
        if (_warnMaterial) Destroy(_warnMaterial);
        if (_quad) Destroy(_quad);
        // 보스가 맞아 빨개질 때 같이 물들지 않게 보스의 자식으로 두지는 않고, 맞힘 판정용 충돌체만 보스 아래에 둠
        _mound = new GameObject("WormMound").transform;
        var random = new System.Random(11);
        float R(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());
        for (int i = 0; i < RockCount; i++)
        {
            var rock = new GameObject("Rock", typeof(MeshFilter), typeof(MeshRenderer)).transform;
            rock.SetParent(_mound, false);
            rock.GetComponent<MeshFilter>().sharedMesh = _hole.Rock;
            rock.GetComponent<MeshRenderer>().sharedMaterial = _hole.RockMaterial;
            bool middle = i == 0;
            float angle = 360f * i / (RockCount - 1) + R(-15f, 15f);
            float distance = middle ? 0f : moundRadius * R(0.45f, 0.8f);
            _rockHome[i] = Quaternion.Euler(0f, angle, 0f) * Vector3.forward * distance;
            rock.localRotation = Quaternion.Euler(0f, angle, 0f) * Quaternion.Euler(middle ? 0f : R(-40f, -15f), R(-30f, 30f), R(-20f, 20f));
            rock.localScale = middle ? new Vector3(1.6f, 1.1f, 1.6f) : new Vector3(R(0.8f, 1.2f), R(0.5f, 0.8f), R(1f, 1.4f));
            _rocks[i] = rock;
        }

        // 맞힘 판정: 보스의 자식이어야 총이 BossTarget을 찾음. 카메라 · 이동에는 걸리지 않게 Ignore Raycast 층
        var box = new GameObject("MoundHitBox") { layer = 2 };
        box.transform.SetParent(transform, false);
        _hitBox = box.AddComponent<SphereCollider>();
        _hitBox.radius = moundRadius;
        _hitBox.enabled = false;
        var player = FindFirstObjectByType<SimplePlayerMover>();
        if (player) player.TryGetComponent(out _player);

        _warn = new GameObject("WormWarning", typeof(MeshFilter), typeof(MeshRenderer)).transform;
        _quad = new Mesh { name = "WarnQuad" };
        _quad.SetVertices(new[] { new Vector3(-1, 0, -1), new Vector3(-1, 0, 1), new Vector3(1, 0, 1), new Vector3(1, 0, -1) });
        _quad.SetUVs(0, new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) });
        _quad.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
        _quad.RecalculateBounds();
        _warn.GetComponent<MeshFilter>().sharedMesh = _quad;
        var shader = Resources.Load<Shader>("WarningRing");
        _warnMaterial = new Material(shader ? shader : Shader.Find("Sprites/Default"));
        var renderer = _warn.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = _warnMaterial;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        SeeThroughScreen.MarkAttack(renderer);

        _mound.gameObject.SetActive(false);
        _warn.gameObject.SetActive(false);
    }

    void LateUpdate()
    {
        if (!_hole) return;
        Build();
        float dt = Time.deltaTime * TimeStop.WorldScale;
        bool dead = _boss && _boss.IsDead;

        // 흙더미: 땅속 머리를 따라 미끄러지듯 움직이고, 솟고 가라앉음
        _show = Mathf.MoveTowards(_show, _follow && !dead ? 1f : 0f, dt * (_follow ? 4f : 3f));
        if (_follow)
        {
            if (!_mound.gameObject.activeSelf) _mound.position = _target;
            _mound.position = Vector3.Lerp(_mound.position, _target, 1f - Mathf.Exp(-dt * 18f));
        }
        _mound.gameObject.SetActive(_show > 0.001f);
        bool hittable = _show > 0.5f && !dead;
        if (_hitBox.enabled != hittable)
        {
            _hitBox.enabled = hittable;
            // 껐다 켠 충돌체는 무시 설정이 풀리므로 켤 때마다 알려 줌 (플레이어가 흙더미에 걸리지 않게)
            if (hittable && _player && _player.enabled) Physics.IgnoreCollision(_player, _hitBox, true);
        }
        if (_mound.gameObject.activeSelf)
        {
            _wobble = Mathf.MoveTowards(_wobble, 0f, dt * 4f);
            float time = Time.time;
            for (int i = 0; i < RockCount; i++)
            {
                if (!_rocks[i]) continue;
                if (_rocks[i].gameObject.activeSelf != _rocksOn) _rocks[i].gameObject.SetActive(_rocksOn);   // 땅속 이동 중에는 바위 파편이 따라다니지 않음
                if (!_rocksOn) continue;
                // 흙이 들썩이는 느낌으로 조금씩 오르내림
                float bob = 0.12f * Mathf.Sin(time * 14f + i * 1.7f) + 0.25f * _wobble * Mathf.Sin(time * 40f + i);
                float lift = (i == 0 ? moundHeight : moundHeight * 0.55f) + bob;
                _rocks[i].localPosition = _rockHome[i] + Vector3.up * (lift * _show - (1f - _show) * 0.6f);
            }
            if (_hitBox) _hitBox.transform.position = _mound.position + Vector3.up * (moundHeight * 0.5f);
        }

        // 경고 원
        _warnShow = Mathf.MoveTowards(_warnShow, _warning && !dead ? 1f : 0f, dt * (_warning ? 8f : 3f));
        _warn.gameObject.SetActive(_warnShow > 0.001f);
        if (_warn.gameObject.activeSelf)
        {
            if (_warning) _warn.position = _warnAt + Vector3.up * 0.12f; // 바닥 판 사이의 작은 높이 차에 묻히지 않게
            _warn.localScale = Vector3.one * warnRadius;
            _warnMaterial.SetColor("_Color", warnColor);
            _warnMaterial.SetFloat("_Fill", _warnFill);
            _warnMaterial.SetFloat("_Alpha", _warnShow);
        }

        _follow = _warning = false;
        _rocksOn = true;
    }
}
