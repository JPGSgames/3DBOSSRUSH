using UnityEditor;
using UnityEngine;

/// <summary>보스 모델을 고르면 씬 화면에도 바로 그 모델이 보이게 함 (WormModel)</summary>
[CustomEditor(typeof(WormModel))]
public class WormModelEditor : Editor
{
    public override void OnInspectorGUI()
    {
        var model = (WormModel)target;
        // 고르기 · 실행 취소 · 프리팹 값으로 되돌리기 뒤에도 보이는 모델이 고른 것과 같게
        if (Event.current.type == EventType.Layout) Show(model);
        using (new EditorGUI.DisabledScope(Application.isPlaying)) DrawDefaultInspector();
        if (Application.isPlaying) EditorGUILayout.HelpBox("모델은 플레이를 멈춘 뒤에 바꿀 수 있습니다.", MessageType.Info);
    }

    /// <summary>고른 모델만 켬. 이미 맞으면 아무것도 바꾸지 않음</summary>
    public static void Show(WormModel model)
    {
        if (Application.isPlaying || !model.Chosen) return;
        Set(model.Chosen, true);
        if (model.Other) Set(model.Other, false);
    }

    static void Set(Transform part, bool on)
    {
        if (part.gameObject.activeSelf == on) return;
        Undo.RecordObject(part.gameObject, "보스 모델 바꾸기");
        part.gameObject.SetActive(on);
    }
}
