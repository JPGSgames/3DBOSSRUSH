using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 보스를 처치한 순간의 실루엣 화면: 플레이어가 보던 시점 그대로 배경은 하양, C와 보스와 공격 이펙트(총 · 저격 · 빔 · 카드)는
/// 검정으로 칠하고, 보스의 윤곽과 C 둘레는 가는 흰 선으로 나눕니다. 처치 슬로모션(CameraEffects.BossDeath)과 같이 시작해 잠깐 머문 뒤 붓자국으로 벗겨지며
/// 원래 화면으로 돌아옵니다. 그동안 HUD는 숨깁니다. WormBoss가 부릅니다.
/// 씬은 고치지 않고 처음 쓸 때 스스로 만들어집니다. 수치는 모두 임시 값입니다.
/// </summary>
public class KillSilhouette : MonoBehaviour
{
    const float Hold = 1.25f;    // 실루엣이 머무는 시간 (실제 초). 돌아온 뒤에도 처치 슬로모션(1.8초)이 남아 쓰러지는 몸이 보임
    const float Leave = 0.45f;   // 벗겨지는 시간 (실제 초)

    static KillSilhouette _current;

    /// <summary>실루엣 화면이 나오는 중 (HUD를 숨기는 데 씀)</summary>
    public static bool Playing => _current && _current._time >= 0f;

    /// <summary>실루엣이 화면을 덮은 정도 (1 = 다 덮음, 0 = 없음)</summary>
    public static float Cover => Playing ? 1f - Mathf.Clamp01((_current._time - Hold) / Leave) : 0f;

    KillSilhouetteScreen _screen;
    PlayerOrbitCamera _orbit;
    float _time = -1f;

    /// <summary>처치한 순간 한 번 부름. 땅속에서 쓰러져 보일 몸이 없거나 빔 컷신이 화면을 덮고 있으면 아무 일도 없음.
    /// 설정에서 번쩍임을 줄였으면 화면이 갑자기 하얘지지 않게 넘어가고 처치 슬로모션만 남음</summary>
    public static void Play(WormBoss boss, Transform character)
    {
        if (!boss || !character || GameSettings.ReduceFlash || !AboveGround(boss)) return;
        if (!_current) _current = new GameObject("KillSilhouette").AddComponent<KillSilhouette>();
        if (_current._screen == null) return;
        _current._screen.SetShapes(boss.model, boss.Ground, character);
        _current._time = 0f;
    }

    /// <summary>새 게임 · 불러오기 · 보스 부활: 바로 끝냄</summary>
    public static void Stop()
    {
        if (Playing) _current.End();
    }

    static bool AboveGround(WormBoss boss)
    {
        for (int i = 0; i < boss.JointCount; i++)
            if (boss.JointAt(i).y > boss.Ground) return true;
        return false;
    }

    void Awake() => _screen = KillSilhouetteScreen.Create();
    void OnEnable() => RenderPipelineManager.beginCameraRendering += OnCamera;

    void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= OnCamera;
        End();
    }

    void OnDestroy() => _screen?.Dispose();

    void End()
    {
        _time = -1f;
        _screen?.Clear();
    }

    void LateUpdate()
    {
        if (_time < 0f || GameMenu.IsOpen) return;
        _time += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
        if (_time >= Hold + Leave) End();
    }

    void OnCamera(ScriptableRenderContext context, Camera camera)
    {
        if (_time < 0f || camera != Camera.main) return;
        if (!_orbit) camera.TryGetComponent(out _orbit);
        _screen.Enqueue(camera, Cover, _orbit && _orbit.InsideBoss);
    }
}
