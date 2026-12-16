# C 이동 애니메이션 리듬 — 확정된 의도

인터뷰(2026-12-15)로 확정한 내용입니다. 구현은 새 세션에서 `develop`에서 분기한 `feature/anim-rhythm` 같은 브랜치로 시작합니다.

## 목표 (Why)

C의 이동이 조작에 비해 몸이 늦게 따라와 굼떠 보인다. 이동 클립을 **젠레스 존 제로 같은 리듬**으로 다시 짜서 속도감을 낸다.
단순히 재생 속도를 올리는 것이 아니라, 클립 안의 완급을 바꾼다.

- 예비 동작(anticipation)은 짧게(2~4프레임 수준)
- 핵심 자세(박차기, 멈춰 선 자세, 착지)는 잠깐 붙잡기(hold)
- 나머지 구간은 빠르게 풀기

## 대상

C의 이동 클립(`Assets/Characters/C/C.fbx`, 60 fps, 목록은 `docs/CHARACTER_C.md`).

- `RunStart`, `GunRun`, `RunStop0`..`7`, `StopSettle`
- `RunReverse0`..`3`, `RunReverseGo`
- `JumpAir`, `JumpAirL`, `JumpAirR`, `Land`, `LandMid`, `LandDeep`, `LandRun*`
- `SlideStart`, `SlideHold`, `SlideEnd`, `SlideEndRun`
- `StepShort`, `StepLong`

## 방법

- **클립과 이동 수치를 함께 바꾼다.** 이동 클립 대부분은 시계가 아니라 이동 거리나 속도에 맞춰 재생되므로, 클립만 바꾸거나 배속만 하면 발이 미끄러지거나 동작이 늘어진다.
  - 손볼 수치: 가속 시간(지금 1.0초), 정지 감속 14 m/s², 급반전 감속 21 m/s², 박차기 가속 15 m/s²(1.8 m 기준).
  - 수치는 에이전트가 **임시 값**으로 제안하고, 최종 결정은 사용자가 한다(`docs/AGENT_GUIDE.md` "기획 결정은 사람에게").
- 클립은 원본 프로젝트(c-unity)의 Blender 스크립트(`Tools/gunrun/build_gunrun.py`)로 바뀐 수치에 맞춰 다시 만든다. 디딘 발이 미끄러지지 않아야 한다.
- 손으로 쓰는 모션 작업은 `blender-stylized-motion` 스킬을 따른다.

## 성공 기준

- 바뀌기 전과 후의 플레이 영상을 나란히 보고, 사용자가 "속도감 있다"고 판단한다.
- 클립끼리 이어지는 지점이 그대로 맞는다: `Idle` 첫 프레임, `GunRun`의 발 위상(0 · 0.5), `RunStop*` → `StopSettle` → `Idle`.
- 바뀐 수치에서 출발 · 정지 · 급반전 때 발이 미끄러지지 않는다.
- Unity 콘솔에 에러가 없다. 확인하지 못한 항목은 PR에 "확인 못 함"이라고 적는다.

## 제약

- C의 움직임은 여성스럽고 절제된 쪽을 유지한다. 군인 같은 자세, 과한 몸짓, 게처럼 옆으로 걷기는 넣지 않는다.
- `main` · `develop`에 직접 커밋하지 않는다. PR은 `develop`으로 연다.
- 같은 PR에서 `docs/CHARACTER_C.md`(클립 길이 · 이동 수치)와 `docs/GAME.md`(이동 수치 · 변경 기록)를 고친다.
- **순서 정하기**: 넘어짐(knockdown) · 재장전 애니메이션도 같은 `C.fbx`를 고치기로 순서가 잡혀 있다. 시작하기 전에 사용자에게 이 작업을 어느 순서에 넣을지 묻는다.

## 하지 않을 것 (Out of scope)

- 지렁이 보스 애니메이션
- 격발 클립(`FireOne`, `FireTwo`)
- `Idle`의 자세와 분위기
- 조준 자세 · 넘어짐 · 재장전 애니메이션
- 카메라, 사운드
