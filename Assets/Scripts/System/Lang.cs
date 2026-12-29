using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 화면 글자의 언어. 코드에는 한국어를 그대로 쓰고, 화면에 그리기 직전에 T("한국어")로 지금 언어의 글을 받습니다.
/// 새 글을 넣을 때는 T로 감싸고 아래 표에 일본어를 한 줄 더합니다. 표에 없으면 한국어가 그대로 나오고 경고를 한 번 남깁니다.
/// 플레이어가 붙인 저장 이름처럼 게임이 정한 글이 아닌 것은 T를 거치지 않습니다.
/// </summary>
public static class Lang
{
    public enum Id { Korean = 0, Japanese = 1 }

    /// <summary>설정의 언어 버튼에 쓰는 이름. 언어와 상관없이 늘 그 나라 말로 보임</summary>
    public static readonly string[] Names = { "한국어", "日本語" };

    public static Id Current => GameSettings.Language;

    /// <summary>처음 켰을 때의 언어: Windows가 일본어면 일본어, 그 밖에는 한국어</summary>
    public static Id Default => Application.systemLanguage == SystemLanguage.Japanese ? Id.Japanese : Id.Korean;

    /// <summary>지금 언어로 바꾼 글</summary>
    public static string T(string korean)
    {
        if (Current == Id.Korean || string.IsNullOrEmpty(korean)) return korean;
        if (Japanese.TryGetValue(korean, out string text)) return text;
        if (HasHangul(korean) && _missing.Add(korean)) Debug.LogWarning($"Lang: 일본어가 없는 글입니다: {korean}");
        return korean;
    }

    /// <summary>{0} 자리에 값을 넣는 글. 말의 순서가 달라도 되도록 틀을 통째로 옮김</summary>
    public static string T(string korean, params object[] values) => string.Format(T(korean), values);

    /// <summary>플레이어가 쓴 글(저장 이름)을 어느 언어의 글꼴로 그릴지: 한글이 있으면 한국어, 가나 · 한자가 있으면 일본어, 둘 다 없으면 지금 언어</summary>
    public static Id Of(string text)
    {
        if (HasHangul(text)) return Id.Korean;
        foreach (char ch in text ?? "") if (ch >= '\u3040' && ch <= '\u9fff') return Id.Japanese;
        return Current;
    }

    static bool HasHangul(string text)
    {
        foreach (char ch in text ?? "") if (ch >= '가' && ch <= '힣' || ch >= '\u3131' && ch <= '\u318e') return true;
        return false;
    }

    static readonly HashSet<string> _missing = new HashSet<string>();

    static readonly Dictionary<string, string> Japanese = new Dictionary<string, string>
    {
        // 첫 화면 (CylinderMenu)
        { "새 게임", "はじめから" },
        { "불러오기", "ロード" },
        { "설정", "設定" },
        { "나가기", "終了" },
        { "취소", "キャンセル" },
        { "새 게임을 진행하면 자동 저장 기록을 덮어씁니다.", "新しく始めるとオートセーブが上書きされます。" },

        // 난이도 (Difficulty)
        { "쉬움", "イージー" },
        { "보통", "ノーマル" },
        { "어려움", "ハード" },
        { "매우 어려움", "ベリーハード" },

        // 일시정지 (GameMenu)
        { "일시정지", "ポーズ" },
        { "계속하기", "つづける" },
        { "다시 시작", "リスタート" },
        { "한 번 더 눌러 확인", "もう一度押して確定" },
        { "처음부터 다시 시작합니다", "最初からやり直します" },
        { "저장하기", "セーブ" },
        { "메인메뉴로", "メインメニューへ" },
        { "게임 종료", "ゲームを終了" },
        { "나갈 때 자동 저장", "終了時にオートセーブ" },
        { "나갈 때 저장 안 함", "終了時にセーブしない" },
        { "뒤로", "戻る" },

        // 저장 · 불러오기 (GameMenu · SaveSystem)
        { "자동 저장", "オートセーブ" },
        { "슬롯 {0}", "スロット {0}" },
        { "자동 저장됨", "オートセーブしました" },
        { "자동 저장에 실패했습니다", "オートセーブに失敗しました" },
        { "{0}에 저장했습니다", "{0} にセーブしました" },
        { "저장에 실패했습니다", "セーブに失敗しました" },
        { "비어 있음", "空き" },
        { "손상된 파일", "破損したファイル" },
        { "저장 파일을 읽을 수 없습니다", "セーブデータを読み込めません" },
        { "{0} 불러오기 완료", "{0} をロードしました" },
        { "저장 이름을 정하세요", "セーブ名を決めてください" },
        { "이 슬롯을 덮어씁니다.", "このスロットに上書きします。" },
        { "{0}에 새로 저장합니다.", "{0} に新しくセーブします。" },
        { "{0} (비워 두면 이 이름)", "{0} (空欄ならこの名前)" },
        { "덮어쓰기", "上書き" },
        { "저장", "セーブ" },
        { "저장할 슬롯을 선택하세요", "セーブするスロットを選んでください" },
        { "불러올 슬롯을 선택하세요", "ロードするスロットを選んでください" },

        // 설정 (CylinderMenu.Settings)
        { "화면", "画面" },
        { "언어", "言語" },
        { "전체 화면", "フルスクリーン" },
        { "수직 동기화", "垂直同期" },
        { "해상도 자동 조절", "解像度自動調整" },
        { "조작", "操作" },
        { "마우스 감도", "マウス感度" },
        { "상하 반전", "上下反転" },
        { "자동 저장 간격", "セーブ間隔" },
        { "자동 저장 이름", "オートセーブ名" },
        { "{0:0}초", "{0:0}秒" },
        { "소리", "サウンド" },
        { "전체 음량", "全体音量" },
        { "음악 음량", "BGM音量" },
        { "켜짐", "オン" },
        { "꺼짐", "オフ" },

        // 키 바꾸기 (CylinderMenu.Settings · GameKeys)
        { "키", "キー" },
        { "앞", "前進" },
        { "뒤", "後退" },
        { "왼쪽", "左移動" },
        { "오른쪽", "右移動" },
        { "달리기", "ダッシュ" },
        { "점프", "ジャンプ" },
        { "슬라이딩", "スライディング" },
        { "발사", "射撃" },
        { "조준", "エイム" },
        { "재장전", "リロード" },
        { "무작위 스킬", "ランダムスキル" },
        { "카드 던지기", "カード投げ" },
        { "처음 값으로", "初期値に戻す" },
        { "바꿀 키를 누르세요", "新しいキーを押してください" },
        { "좌클릭", "左クリック" },
        { "우클릭", "右クリック" },
        { "휠클릭", "ホイール" },
        { "마우스 {0}", "マウス{0}" },

        // 로딩 · 연출
        { "로딩중", "読込中" },
        { "건너뛰기", "スキップ" },

        // 보스 이름 (BossTarget.bossName)
        { "데스웜", "デスワーム" },

        // Q 스킬 (RandomSkill)
        { "빔", "ビーム" },
        { "보스 회복", "ボス回復" },
        { "체력 회복", "体力回復" },
        { "환영 분신", "幻影の分身" },
        { "속성 탄환", "属性弾" },
        { "시간 정지", "時間停止" },
        { "저격총", "狙撃銃" },
        { "탄환", "弾" },

        // 결과 화면 (ResultScreen)
        { "걸린 시간", "経過時間" },
        { "명중률", "命中率" },
        { "헤드샷", "ヘッドショット" },
        { "받은 피해", "被ダメージ" },
        { "난이도", "難易度" },
        { "등급", "ランク" },
        { "보스 처치", "ボス撃破" },
        { "쓰러졌습니다", "力尽きました" },
        { "패배", "敗北" },
        { "다시 하기", "リトライ" },
        { "메인메뉴", "メインメニュー" },
    };
}
