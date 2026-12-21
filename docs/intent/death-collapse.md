# 사망 쓰러짐 모션 다시 만들기 (2026-12-21 사용자 확정)

## 목표 (Why)
지금 사망 클립(`Death`, `C_down.fbx`, 1.0초)은 몸이 통째로 넘어가 뻣뻣하고, 쓰러지는 리듬이 일정하고 빨라서 정적으로 보인다.

## 결과물
- `Death` 클립을 새로 만든다: 맞는 순간 잠깐 멈칫 → 휘청이며 무릎이 꺾임 → **앞으로 고꾸라져 엎드린 채** 멈춘다.
- 버티는 순간과 무너지는 순간 사이에 완급을 준다 (일정한 속도로 끝나지 않게).
- 길이 1.0초 → 약 1.6~2초. `PlayerVitals.DieTime`과 `KnockdownClipSetup`의 프레임 수, c-unity `build_knock.py`의 표 길이를 함께 맞춘다.
- 스타일: C답게 절제된 느낌 ([[c-character-motion-style]]). 크게 날아가거나 손을 뻗는 연극적 동작 없음. 총은 손에 쥔 채 몸과 함께 떨어진다 (가정, 다르면 사용자가 정정).

## 만드는 방법
Blender 클립 (`blender-stylized-motion`). 먼저 핵심 자세 몇 장(멈칫, 무릎 꺾임, 엎드린 마지막 자세)을 스틸로 보여 주고 고른 뒤 애니메이션으로 만든다.
`C_down.fbx`는 c-unity `build_knock.py`로 내보낸다 (`down=<경로>`). 다른 클립(KnockAway, GetUp, DownDie, Flinch)은 그대로 다시 내보내져야 한다.

## 완료 기준
사용자가 게임에서 직접 죽어 보고 괜찮다고 하면 완료.

## 하지 않을 것 (Out of scope)
- 날아가 넘어짐(KnockAway), 일어나기(GetUp), 넘어진 채 사망(DownDie), 움찔(Flinch) 클립.
- 사망 화면 연출 (카메라, UI).
