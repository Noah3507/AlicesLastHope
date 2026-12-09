# Quaternius Universal Animation Library (Standard) — 임시 에셋

| 항목 | 내용 |
| --- | --- |
| 출처 | https://quaternius.itch.io/universal-animation-library (제작자 @Quaternius) |
| 원본 파일 | `Universal Animation Library[Standard].zip` → `Unity/UAL1_Standard.fbx` |
| 라이선스 | CC0 1.0 Universal (Public Domain Dedication), 동봉한 `License.txt` 참고 |
| 포함 내용 | 마네킹 모델 1종(본 65개) + 애니메이션 43개. Root Motion이 없는 버전만 포함 |
| 제외한 원본 | `UAL1_Standard_RM.fbx`(Root Motion 버전), Unreal/Godot용 GLB, 설정 안내 이미지, ZIP 원본 |
| 사용 목적 | 플레이어 이동·점프·카메라 프로토타입의 임시 인간형 캐릭터와 이동 애니메이션 |
| 사용 중인 클립 | Idle_Loop, Walk_Loop, Jog_Fwd_Loop, Sprint_Loop, Jump_Start, Jump_Loop, Jump_Land |

## 교체 후 제거 조건

Varco 등으로 제작한 실제 플레이어 모델과 이동·점프 애니메이션이 `Player` 프리팹의 `Visual`에 적용되고, `PlayerMovementTest` 씬에서 이동·점프 확인이 끝나면 이 폴더와 `.meta` 파일을 함께 삭제한다. 삭제 전 `Assets/_Game/Animation/Player/PlayerLocomotion.controller`가 이 FBX의 클립을 더는 참조하지 않는지 확인한다(관련 질문 Q-003).
