# 플레이어 시스템 (Phase 1: 이동·점프·3인칭 카메라)

승인 근거는 [DESIGN_DECISIONS.md](../DESIGN_DECISIONS.md)의 DD-005~DD-017이다. 임시 해석은 [OPEN_QUESTIONS.md](../OPEN_QUESTIONS.md)의 Q-002~Q-018에 있다. 이 문서는 현재 코드에 구현된 내용만 다룬다.

## 프리팹 구조

`Assets/_Game/Prefabs/Player/Player.prefab` (태그 `Player`)

```
Player                CharacterController, PlayerController, PlayerInputReader, GroundStepSmoother
├─ CameraPivot        발 기준 (0, 1, 0). 카메라 궤도 중심
└─ Visual             PlayerAnimatorBridge, CameraProximityFade
   └─ (모델)          Animator(applyRootMotion = false), SkinnedMeshRenderer
```

`Assets/_Game/Prefabs/Player/PlayerCameraRig.prefab`

```
PlayerCameraRig
├─ Main Camera        Camera(near 0.05), AudioListener, CinemachineBrain
└─ PlayerCamera       CinemachineCamera, CinemachineOrbitalFollow(Sphere), CinemachineHardLookAt,
                      CinemachineDeoccluder, PlayerCameraController
```

콜라이더는 CharacterController 하나뿐이다. 이동 로직은 루트에만 있고 Visual은 결과를 표시하기만 하므로 모델을 바꿔도 이동 로직은 바뀌지 않는다.

## 주요 컴포넌트 (`Assets/_Game/Scripts/Runtime/`)

| 컴포넌트 | 실행 순서 | 역할 |
| --- | --- | --- |
| `PlayerInputReader` | -100 | Input System 액션을 읽어 카메라 yaw 기준 이동 벡터를 만들고 `PlayerController.SetCommand`에 전달한다. 커서가 잠기고 창에 포커스가 있을 때만 Look 입력을 낸다. `RecenterPressed`를 노출한다. |
| `PlayerController` | -50 | 지상 속도·회전, 점프, 코요테 타임, 공중 이동, 천장·벽 처리. `Simulate(dt)`로 1 스텝을 진행한다(`ManualSimulation`이면 테스트가 직접 호출). 이벤트 `Jumped`, `Landed`. `Teleport(pos, yaw)`. |
| `LocomotionMath`, `JumpMath` | - | 프레임률과 무관한 순수 계산(카메라 기준 이동, 지상 속도 단계, 공중 속도 단계, 중력·초기 속도). EditMode 테스트 대상. |
| `PlayerCameraController` | -40 | Orbital Follow 축과 Deoccluder를 튜닝 값으로 설정하고 마우스 입력, 시점 정리를 처리한다. `AddLookInput`, `BeginRecenter`, `SnapBehind(yaw)`. |
| `GroundStepSmoother` | -30 | 지상에서 계단을 오르내릴 때 루트의 순간 높이 변화를 CameraPivot과 Visual에서만 부드럽게 만든다(시간 상수 0.08초, 최대 0.45m). 경사로·공중·순간 이동에는 적용하지 않는다. 이동·충돌 판정은 바꾸지 않는다. |
| `PlayerAnimatorBridge` | 10 | Controller 상태를 Animator 파라미터로 옮긴다. |
| `CameraProximityFade` | 1000 | 카메라가 CameraPivot에 가까우면 Visual 아래 Renderer를 반투명하게 한다. |
| `DevFallRespawn`, `DevCursorLock`, `DevTuningPresetSwitcher` | - | 테스트 씬 전용(Q-013, Q-014, Q-020). 실제 게임에서 쓰지 않는다. |

### 이동 처리 요약

- 지상: 속력만 가감속한다(Original: 0↔3.5 구간 70m/s², 3.5↔6 구간 25m/s²). 이동 방향은 기본적으로 입력 방향으로 즉시 바뀌고 몸은 180도/`turn180Time` 속도로 돈다. `moveDirectionFollowsFacing`을 켜면 이동 중에는 이동 방향도 몸과 같은 속도로 돈다(비교용, Q-020).
- 계단 하강: 지상 이동 중 바닥 접촉을 잃으면 마지막으로 서 있던 면에서 `groundSnapDistance`(0.35m) 이내의 걸을 수 있는 바닥에 붙인다. 점프 중에는 쓰지 않고, 그보다 깊으면 실제 낙하(코요테 타임 적용)다(Q-019).
- 점프: g = 8h/T², v0 = 4h/T. 수직 이동은 등가속도 식(`v·dt − ½g·dt²`)으로 적분해 30/60/144fps에서 같은 높이가 나온다.
- 공중: 상한 = max(도약 속력, 3.5)(Q-004). 입력 방향으로 속력을 유지한 채 각속도 a/v로 회전하고, 방향이 맞은 뒤에만 상한까지 가속한다(Q-005). 입력이 없으면 속도를 유지한다. 몸은 실제 수평 속도 방향을 본다.
- 벽: 공중에서 옆면에 닿으면 수평 속도를 실제 이동량으로 줄여 벽 쪽 속도가 쌓이지 않게 한다.
- 경사: CharacterController slopeLimit = 튜닝 값 + 1도(정확히 45도 경사를 허용하기 위한 여유, Q-009).

## 입력 액션

`Assets/InputSystem_Actions.inputactions`(프로젝트 전역 액션)의 `Player` 맵을 사용한다.

| 액션 | 바인딩(키보드·마우스) | 용도 |
| --- | --- | --- |
| Move | WASD | 이동 |
| Look | `<Pointer>/delta` | 카메라 회전(감도 0.1도/픽셀) |
| Sprint | Left Shift | 달리기(지상만) |
| Jump | Space | 점프(누른 순간만) |
| RecenterCamera | `<Mouse>/middleButton` | 시점 정리. 이번 작업에서 추가 |

## 튜닝 데이터

`Assets/_Game/Data/Player/`의 ScriptableObject를 Inspector에서 바꾼다. 코드 기본값과 에셋 값은 같다.

| 값 | 초기값 | 출처 | 필드 |
| --- | --- | --- | --- |
| 걷기 / 달리기 속도 | 3.5 / 6 m/s | 명세 | `PlayerMovementTuning.walkSpeed/runSpeed` |
| 걷기 가속 / 감속 | 0.05 / 0.05 s | 명세 / 임시 | `walkAccelTime/walkDecelTime` |
| 걷기↔달리기 | 0.1 / 0.1 s | 임시 | `walkToRunTime/runToWalkTime` |
| 지상 180도 회전 | 0.1 s | 답변 | `turn180Time` |
| 점프 높이 / 체공 | 1 m / 0.6 s | 답변 | `jumpHeight/jumpAirTime` |
| 코요테 타임 | 0.1 s | 명세(답변으로 유지) | `coyoteTime` |
| 최대 낙하 속도 | 30 m/s | 임시(점프 궤적에는 영향 없음: 점프 중 최대 6.67m/s) | `maxFallSpeed` |
| 공중 가속 비율 | 0.5 (≈35 m/s²) | 답변 | `airAccelRatio` |
| 제자리 점프 공중 상한 | 3.5 m/s | 답변 | `airStandingMaxSpeed` |
| 공중 방향 갱신 최소 속도 | 0.1 m/s | 임시 | `airDirectionMinSpeed` |
| 턱 / 경사 | 0.3 m / 45° | 임시(Q-009) | `stepOffset/slopeLimit` |
| 지면 밀착 속도 | 2 m/s | 임시 | `groundStickSpeed` |
| 계단 하강 스냅 거리 | 0.35 m | 임시(Q-019) | `groundSnapDistance` |
| 이동 방향이 몸 회전을 따름 | 끔 | 임시(Q-020) | `moveDirectionFollowsFacing` |
| 독립 공중 가속 사용 / 값 | 끔 / 35 m/s² | 잠정 예외(Q-023), D만 켬 | `useIndependentAirAcceleration`, `airAccelerationValue` |
| 캐릭터 높이 / 반지름 / skin | 1.4 / 0.25 / 0.025 m | 명세 / 임시 / 임시 | `height/radius/skinWidth` |
| 카메라 중심 높이 / 거리 | 1 / 4 m | 답변 | `PlayerCameraTuning.pivotHeight/distance` |
| 수직 각도 범위 / 기본 | -10~60° / 15° | 답변 | `minPitch/maxPitch/defaultPitch` |
| 시점 정리 시간 | 0.2 s | 답변 | `recenterTime` |
| 마우스 감도 | 0.1 °/px × 배율 | 임시(Q-021) | `mouseSensitivity`, `invertY`, `PlayerCameraController.SensitivityScale`(설정 메뉴 연결 지점, 기본 1) |
| FOV / Near Clip | 60° / 0.05 m | 임시 | `fieldOfView/nearClipPlane` |
| 충돌 반경 / 최소 거리 / 복귀 | 0.2 m / 0.3 m / 0.3 s | 임시 | `collisionRadius/minDistance/collisionReturnTime` |
| 벽 당김 감쇠 | 0 s | 임시(Q-022) | `collisionPullInTime` |
| 반투명 시작 / 최대 거리 | 1 / 0.5 m | 답변 / 임시 | `fadeStartDistance/fadeFullDistance` |
| 최소 불투명도 / 전환 시간 | 0.3 / 0.1 s | 임시 | `minOpacity/fadeTime` |

## 조작감 비교 프리셋 (확정 기획값 아님, Q-020)

같은 `PlayerController`에 다른 `PlayerMovementTuning` 에셋을 넣는 방식이다. 이동 코드는 하나다.

| 프리셋 | 에셋 | 가속 | 감속 | 180도 회전 | 체공 | 공중 가속 | 이동 방향 | 마우스 배율 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| A Original | `Data/Player/PlayerMovementTuning.asset` | 0.05 s | 0.05 s | 0.1 s | 0.6 s | 35 m/s² | 즉시 | ×1.0 |
| B Balanced | `Data/Player/Presets/PlayerMovementTuning_Balanced.asset` | 0.10 s | 0.12 s | 0.18 s | 0.7 s | 17.5 m/s² | 몸 따라감 | ×1.5 |
| C Smooth | `Data/Player/Presets/PlayerMovementTuning_Smooth.asset` | 0.15 s | 0.18 s | 0.25 s | 0.8 s | 11.7 m/s² | 몸 따라감 | ×1.5 |
| **D Candidate** | `Data/Player/Presets/PlayerMovementTuning_CandidateD.asset` | 0.10 s | 0.12 s | 0.18 s | 0.7 s | 35 m/s² (독립값, Q-023) | 즉시 | ×1.0 |

D는 2026-12-10 직접 비교 결과를 합친 최종 후보다(Q-020). B의 지상 값과 체공 시간에 즉시 방향 전환, A와 같은 공중 가속, ×1.0 감도를 쓴다. 공중 가속만 승인 규칙의 잠정 예외이며 기획 확인 전까지 확정값이 아니다.

세 프리셋 모두 걷기 3.5 / 달리기 6 m/s, 점프 1m, 코요테 0.1초, 걷기↔달리기 0.1초다. A/B/C의 공중 가속은 승인 규칙(지상 가속 × 0.5)을 따르므로 지상 가속이 느린 프리셋은 공중 방향 전환도 느려진다. `useIndependentAirAcceleration`을 켠 프리셋(D)만 `airAccelerationValue`를 그대로 쓴다.

테스트 씬 키(개발용, 실제 입력 액션과 무관): F1/F2/F3 프리셋 A/B/C, F8 프리셋 D, F4 이동 방향 방식 토글, F5 마우스 배율 ×1.0/×1.5 토글, F7 카메라 벽 당김 감쇠 0/0.05초 토글, F6 안내 숨기기. 프리셋은 지상에서 멈춘 상태에서 적용된다. F4·F5·F7은 원본 에셋을 바꾸지 않는다. 프리셋 에셋 값을 Inspector에서 고치면 그 에셋 자체가 바뀐다.

## Animator

`Assets/_Game/Animation/Player/PlayerLocomotion.controller`, 루트 모션 없음.

| 파라미터 | 타입 | 값 |
| --- | --- | --- |
| Speed | Float | 수평 속력(m/s). Locomotion 1D Blend Tree 기준 |
| Grounded | Bool | `PlayerController.IsGrounded` |
| VerticalSpeed | Float | 수직 속도 |
| Jump | Trigger | `Jumped` 이벤트 |

상태: Locomotion(Idle 0 / Walk 0.74 / Jog 3.5 / Sprint 6), JumpStart, Airborne, Land. 임시 클립 7개는 Quaternius UAL Standard에서 가져온다(Q-018).

## 임시 모델 교체 방법

1. 새 모델을 Humanoid(또는 확정된 리그 방식, Q-003)로 임포트한다.
2. `Player.prefab`의 Visual 아래 모델을 교체하고 Animator에 `PlayerLocomotion.controller`와 새 아바타를 연결한다. `applyRootMotion`은 끈다.
3. 모델 발이 Visual 원점(y = 0)에 오고 키가 약 1.4m가 되도록 Visual 아래 모델 스케일을 맞춘다. 앞이 +Z가 아니면 모델 회전으로 보정한다.
4. 셰이더가 URP Lit이 아니면 `CameraProximityFade`가 경고를 출력하고 그림자만 남기는 대체 처리를 한다.
5. 클립을 바꾸면 Blend Tree 임계값과 재생 속도를 새 클립의 이동 속도에 맞춘다.

`AlicesLastHope > Dev > Player Prototype > Build Missing Assets`는 없는 에셋만 만든다. `Apply Non-destructive Updates`는 기존 프리팹과 씬을 다시 만들지 않고 비교 프리셋, `GroundStepSmoother`, `DevTuningPresetSwitcher`만 추가한다. `Rebuild All (Overwrite)`는 Animator·프리팹·테스트 씬을 다시 생성해 수동 변경을 덮어쓰므로 모델 교체 후에는 쓰지 않는다(튜닝 에셋은 항상 보존).

## 카메라 설정

- CinemachineOrbitalFollow Sphere 모드, 반지름 4, 수직 축 -10~60, 수평 축 wrap, recentering 꺼짐, 위치 감쇠 0.
- CinemachineDeoccluder: 태그 `Player` 무시, Pull Camera Forward, 반경 0.2, 복귀 감쇠 0.3, 가려질 때 감쇠 0. 새 레이어나 ProjectSettings 변경 없이 기본 레이어와 태그만 사용한다.
- 시점 정리: smoothstep 보간 0.2초, `Mathf.DeltaAngle`로 최단 경로, 수직 15도 복귀, 전환 중 마우스 입력 무시(Q-007).
- 근접 반투명: 거리 = 카메라와 CameraPivot 사이(Q-008). 반투명 동안만 Renderer별 머티리얼 복사본을 URP Lit Transparent(Queue 3000, ZWrite 끔)로 설정해 쓰고, 불투명으로 돌아오면 원래 `sharedMaterials`를 다시 지정한다. 복사본은 Renderer당 한 번만 만들고 비활성화·파괴 시 삭제한다. 원본 머티리얼 에셋은 바꾸지 않는다.
- 시작 방향 지정: `PlayerCameraController.SnapBehind(yaw)`. 향후 토끼 추격 구간 진입 시 토끼 방향 yaw로 호출한다(DD-016).

## 테스트 씬

`Assets/_Game/Scenes/Dev/PlayerMovementTest.unity` (빌드 설정에 포함하지 않음)

| 구역 | 내용 |
| --- | --- |
| 1 | 평지, 시작 위치 |
| 2 | 계단 단 높이 0.2 / 0.3 / 0.4m |
| 3 | 경사 30 / 45 / 50도 |
| 4 | 점프 발판 0.5 / 0.9 / 1.1m |
| 5 | 간격 점프 |
| 6 | 코요테 타임 확인용 발판 끝 |
| 7 | 벽과 모서리 |
| 8 | 폭이 다른 통로 |
| 9 | 높이 1.6m 천장 |
| 10 | 기둥 |
| 11 | 계단과 언덕 |
| 12 | 작은 방(카메라 충돌·근접 반투명) |
| 13 | 높이 2.25m 테이블 |

조작: WASD 이동, Shift 달리기, Space 점프, 마우스 회전, 가운데 버튼 시점 정리, Esc 커서 해제, 좌클릭 다시 잠금. y < -10으로 떨어지면 시작 위치로 돌아간다.

## 테스트 실행

- EditMode: `Assets/_Game/Tests/EditMode/` (`AlicesLastHope.Tests.EditMode`) — 계산식, 튜닝 에셋, 입력 액션, Animator, 프리팹 구조.
- PlayMode: `Assets/_Game/Tests/PlayMode/` (`AlicesLastHope.Tests.PlayMode`) — 실제 CharacterController로 이동·점프·공중·지형, 실제 프리팹과 Cinemachine Brain으로 카메라·반투명.
- 프레임률 케이스(30/60/144)는 `Simulate(dt)`를 고정 dt로 호출하는 시뮬레이션이며 실제 렌더링 FPS 측정이 아니다.
- Unity: Window > General > Test Runner. CLI:

```
unity command test run --project-path . -- --mode editor --filter AlicesLastHope.Tests.EditMode --filter-type Assembly
unity command test run --project-path . -- --mode playmode --filter AlicesLastHope.Tests.PlayMode --filter-type Assembly --async-tests true
unity command test status --project-path . -- --detail summary
```

측정값은 `[Measure]` 로그로 Console에 출력된다.

## 향후 락온·전투 연결 지점 (미구현)

- 입력: `PlayerInputReader.RecenterPressed`를 락온 토글 판단으로 바꾸고, 대상이 없을 때만 `PlayerCameraController.BeginRecenter()`를 호출한다(Q-015).
- 몸 방향: `PlayerController.UpdateFacing`이 지상은 이동 방향, 공중은 속도 방향을 사용한다. 락온 시 대상 방향을 넘기는 분기를 추가한다(DD-017, Q-016).
- 이동 기준: 이동 벡터는 `PlayerCommand.move`(월드 수평)로 들어오므로 락온 이동(대상 기준 원형 이동)은 입력 리더에서 벡터를 만들어 넘기면 된다.
- 카메라: 락온 카메라는 별도 CinemachineCamera를 추가해 우선순위로 전환하는 방식을 검토한다. 현재 카메라의 Yaw/Pitch는 공개되어 있어 락온 해제 시 방향 유지에 사용할 수 있다.
- 애니메이션: 현재 Animator는 이동·점프만 있다. 회피·공격 상태는 실제 애니메이션 확정(Q-003) 후 추가한다.
