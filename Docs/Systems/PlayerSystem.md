# 플레이어 시스템 (Phase 1: 이동·점프·3인칭 카메라)

> **Step 16 후보 적용 중(사용자 검수 전, Q-142)**: 걷기 1.8 m/s, 지상 가감속 0.14/0.16초, 몸 회전 0.22초, 카메라 거리 3.2m, 새 Blend Tree. 아래 수치는 이전 승인값이며 비교와 근거는 [이동·전투·타격감 개선](GameplayFeel.md)에 있다.

승인 근거는 [DESIGN_DECISIONS.md](../DESIGN_DECISIONS.md)의 DD-005~DD-020이다(현재 조작감 개발 기준은 DD-018). 임시 해석은 [OPEN_QUESTIONS.md](../OPEN_QUESTIONS.md)의 Q-002~Q-024에 있다. 이 문서는 현재 코드에 구현된 내용만 다룬다. 락온(Phase 2)은 [LockOnSystem.md](LockOnSystem.md)에 있다.

## 프리팹 구조

`Assets/_Game/Prefabs/Player/Player.prefab` (태그 `Player`)

```
Player                CharacterController, PlayerController, PlayerInputReader, GroundStepSmoother
├─ CameraPivot        발 기준 (0, 1, 0). 카메라 궤도 중심
└─ Visual             PlayerAnimatorBridge, CameraProximityFade, PlayerWeaponVisual, DevLocomotionCompare
   └─ Model_Alice     Animator(applyRootMotion = false, AlwaysAnimate), SkinnedMeshRenderer 18개 (Step 8, [AliceCharacter](AliceCharacter.md))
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
| `PlayerInputReader` | -100 | Input System 액션을 읽어 카메라 yaw 기준 이동 벡터를 만들고 `PlayerController.SetCommand`에 전달한다. 커서가 잠기고 창에 포커스가 있을 때만 Look 입력을 낸다. `RecenterPressed`를 노출한다. 같은 오브젝트에 `GameplayInputGate`가 있으면 제한 중 모든 게임플레이 입력을 0으로 보내고 해제 뒤 점프 누수를 막는다([게임 진행 기반 시스템](GameFlow.md)). 게이트가 없는 Dev 씬은 기존과 같다. |
| `PlayerInteractor` | -90 | 공통 F키 상호작용(챕터 0 5단계, DD-060). 입력 판독 뒤·이동 앞 Update에서 F(Player/Interact)를 처리하고, 출력 카메라 갱신 직후(CameraUpdatedEvent, 없으면 LateUpdate) 대상을 골라 안내를 갱신한다. 공용 Player.prefab에는 없고 초원 씬 빌더가 씬 인스턴스에 붙인다([상호작용 시스템](Interaction.md)). |
| `PlayerController` | -50 | 지상 속도·회전, 점프, 코요테 타임, 공중 이동, 천장·벽 처리. `Simulate(dt)`로 1 스텝을 진행한다(`ManualSimulation`이면 테스트가 직접 호출). 이벤트 `Jumped`, `Landed`, `Teleported`. `Teleport(pos, yaw)`. `ClearPendingCommand()`(입력 제한 시작·해제 때 대기 명령만 비움, 속도는 유지). 이동을 처리하지 못한 프레임(비활성, dt 0)의 점프 입력은 버린다(DD-008). |
| `LocomotionMath`, `JumpMath` | - | 프레임률과 무관한 순수 계산(카메라 기준 이동, 지상 속도 단계, 공중 속도 단계, 중력·초기 속도). EditMode 테스트 대상. |
| `PlayerCameraController` | -40 | Orbital Follow 축과 Deoccluder를 튜닝 값으로 설정하고 마우스 입력, 시점 정리를 처리한다. `AddLookInput`, `BeginRecenter`, `SnapBehind(yaw)`. |
| `GroundStepSmoother` | -30 | 지상에서 계단을 오르내릴 때 루트의 순간 높이 변화를 CameraPivot과 Visual에서만 부드럽게 만든다(시간 상수 0.08초, 최대 0.45m). 경사로·공중·순간 이동에는 적용하지 않는다(`Teleported` 이벤트에서 남은 보정을 지운다). 이동·충돌 판정은 바꾸지 않는다. |
| `PlayerAnimatorBridge` | 10 | Controller 상태를 Animator 파라미터로 옮긴다. |
| `CameraProximityFade` | 1000 | 카메라가 CameraPivot에 가까우면 Visual 아래 Renderer를 반투명하게 한다. |
| `DevFallRespawn`, `DevCursorLock`, `DevTuningPresetSwitcher` | - | 테스트 씬 전용(Q-013, Q-014, Q-020). 실제 게임에서 쓰지 않는다. 게임 씬의 낙하 복구는 `FallRecovery`다([게임 진행 기반 시스템](GameFlow.md)). |

### 이동 처리 요약

- 지상: 속력만 가감속한다(Original: 0↔3.5 구간 70m/s², 3.5↔6 구간 25m/s²). 이동 방향은 기본적으로 입력 방향으로 즉시 바뀌고 몸은 180도/`turn180Time` 속도로 돈다. `moveDirectionFollowsFacing`을 켜면 이동 중에는 이동 방향도 몸과 같은 속도로 돈다(비교용, Q-020).
- 계단 하강(실측 한계: 걷기 약 0.40m, 달리기 약 0.36m. 0.35m 스냅 거리에 모서리를 넘어가는 높이가 더해진다, Q-019): 지상 이동 중 바닥 접촉을 잃으면 마지막으로 서 있던 면에서 `groundSnapDistance`(0.35m) 이내의 걸을 수 있는 바닥에 붙인다. 점프 중에는 쓰지 않고, 그보다 깊으면 실제 낙하(코요테 타임 적용)다(Q-019).
- 점프: g = 8h/T², v0 = 4h/T. 수직 이동은 등가속도 식(`v·dt − ½g·dt²`)으로 적분해 30/60/144fps에서 같은 높이가 나온다.
- 공중: 상한 = max(도약 속력, 3.5)(Q-004). 입력 방향으로 속력을 유지한 채 각속도 a/v로 회전하고, 방향이 맞은 뒤에만 상한까지 가속한다(Q-005). 입력이 없으면 속도를 유지한다. 몸은 실제 수평 속도 방향을 본다.
- 벽: 공중에서 옆면에 닿으면 수평 속도를 실제 이동량으로 줄여 벽 쪽 속도가 쌓이지 않게 한다.
- 경사: CharacterController slopeLimit = 튜닝 값 + 1도(정확히 45도 경사를 허용하기 위한 여유, Q-009).
- 지상 판정(DD-020): `CollisionFlags.Below`와 함께 이번 이동에서 캡슐 아래 반구가 걸을 수 있는 면(slopeLimit 이내)에 닿았을 때만 지상이다. 가파른 면(slopeLimit 초과, 89도 미만)에 닿는 것만으로는 점프 가능 상태, 코요테 시간, 계단 스냅 기준 높이가 갱신되지 않는다.
- 가파른 면(DD-020): 닿아 있는 동안 면 안쪽으로 미는 수평 속도를 없애고(CharacterController가 면을 따라 위로 밀어 올리지 않게), 떨어지는 중에는 중력을 면 방향으로 적용한다(수직 가속 g·sin²θ, 마찰 없는 경사와 같다). CharacterController는 아래로 움직일 때 가파른 면을 따라 미끄러지지 않고 멈추므로 이 처리가 없으면 면에 걸려 고정된다. 공중에서 가파른 면 때문에 위로 밀려 올라간 높이는 되돌린다. 별도의 미끄러짐 속도·마찰 값은 없다.
- 긴 프레임: `Simulate(dt)`는 프레임을 최대 0.04초(`MaxSimulationStep`, 최대 20개) 단위의 같은 길이 하위 스텝으로 나눠 진행한다. 전체 시간은 그대로이므로 점프 높이·체공 시간·이동 거리는 바뀌지 않고, 지면 밀착 하강량(`groundStickSpeed + 속력·tan(slopeLimit)`)이 한 번에 스냅 거리를 넘지 않아 0.1~0.2초 히치에서도 0.5m 턱이 계단으로 처리되지 않는다. 점프 입력은 첫 하위 스텝에서만 처리한다. 하위 스텝은 최대 20개이므로 dt가 0.8초를 넘으면 한 스텝이 0.04초보다 길어진다(알려진 제한, 아래 "알려진 문제" 참고).

## 입력 액션

`Assets/InputSystem_Actions.inputactions`(프로젝트 전역 액션)의 `Player` 맵을 사용한다.

| 액션 | 바인딩(키보드·마우스) | 용도 |
| --- | --- | --- |
| Move | WASD | 이동 |
| Look | `<Pointer>/delta` | 카메라 회전(감도 0.1도/픽셀) |
| Sprint | Left Shift | 달리기(지상만) |
| Jump | Space | 점프(누른 순간만) |
| Attack | `<Mouse>/leftButton` | 공격(Step 9, 누른 순간만). Enter 바인딩은 Step 9에서 제거(D-8, 대사·완료 화면 전용). [PlayerCombat.md](PlayerCombat.md) |
| Dodge | `<Keyboard>/r` | 회피(Step 9 새 액션, 누른 순간만). [PlayerCombat.md](PlayerCombat.md) |
| RecenterCamera | `<Mouse>/middleButton` | 락온 토글. 락온하지 않았고 대상이 없을 때만 시점 정리(DD-022, [LockOnSystem.md](LockOnSystem.md)) |
| SwitchTarget | `<Mouse>/scroll/y` | 락온 중 대상 전환(Phase 2 추가) |
| ShowObjective | `<Keyboard>/t`(Keyboard&Mouse, 게임패드 없음) | 현재 목표 3초 다시 표시(챕터 0 4단계, DD-056). 자유 조작 중에만 받는다. 이동 코드는 읽지 않고 `Chapter0HudPresenter`가 읽는다([목표 안내 UI](ObjectiveHud.md)) |
| Interact | `<Keyboard>/f`(Keyboard&Mouse), `<Gamepad>/buttonNorth`(Gamepad) | 상호작용(누른 순간만, Hold 없음). 챕터 0 5단계에서 E+Hold → F로 바꿨다(DD-064, 액션·바인딩 ID 유지). `PlayerInteractor`가 읽는다. |

## 튜닝 데이터

`Assets/_Game/Data/Player/`의 ScriptableObject를 Inspector에서 바꾼다.

**현재 개발 기준(DD-018):** `Player.prefab`의 `PlayerController.tuning`은 `Data/Player/Presets/PlayerMovementTuning_CandidateD.asset`(D)을 참조한다. 아래 표의 "개발 기준" 열이 실제 게임 기본값이다. "기획 원본" 열은 `Data/Player/PlayerMovementTuning.asset`(A)과 코드 기본값이며 비교·회귀 테스트용으로 보존한다. 최종 출시 밸런스가 아니며 최종 모델·애니메이션·실제 맵 통합 후 다시 검토할 수 있다.

| 값 | 개발 기준 (D) | 기획 원본 (A) | 출처 | 필드 |
| --- | --- | --- | --- | --- |
| 걷기 / 달리기 속도 | 3.5 / 6 m/s | 3.5 / 6 m/s | 명세 | `PlayerMovementTuning.walkSpeed/runSpeed` |
| 걷기 가속 / 감속 | 0.10 / 0.12 s | 0.05 / 0.05 s | DD-018 (원본: 명세 / 임시) | `walkAccelTime/walkDecelTime` |
| 걷기↔달리기 | 0.1 / 0.1 s | 0.1 / 0.1 s | 임시 | `walkToRunTime/runToWalkTime` |
| 지상 180도 회전 | 0.18 s | 0.1 s | DD-018 (원본: 답변) | `turn180Time` |
| 점프 높이 / 체공 | 1 m / 0.7 s | 1 m / 0.6 s | DD-018 (원본: 답변) | `jumpHeight/jumpAirTime` |
| 코요테 타임 | 0.1 s | 0.1 s | 명세(답변으로 유지) | `coyoteTime` |
| 최대 낙하 속도 | 30 m/s | 30 m/s | 임시(점프 궤적에는 영향 없음) | `maxFallSpeed` |
| 공중 가속 | 35 m/s² (독립값) | 지상 × 0.5 (≈35 m/s²) | DD-018 (원본: 답변, DD-010) | `useIndependentAirAcceleration`, `airAccelerationValue`, `airAccelRatio` |
| 제자리 점프 공중 상한 | 3.5 m/s | 3.5 m/s | 답변 | `airStandingMaxSpeed` |
| 공중 방향 갱신 최소 속도 | 0.1 m/s | 0.1 m/s | 임시 | `airDirectionMinSpeed` |
| 턱 / 경사 | 0.3 m / 45° | 0.3 m / 45° | 임시(Q-009) | `stepOffset/slopeLimit` |
| 지면 밀착 속도 | 2 m/s | 2 m/s | 임시 | `groundStickSpeed` |
| 계단 하강 스냅 거리 | 0.35 m | 0.35 m | 임시(Q-019) | `groundSnapDistance` |
| 이동 방향이 몸 회전을 따름 | 끔(즉시 전환) | 끔 | DD-018 | `moveDirectionFollowsFacing` |
| 캐릭터 높이 / 반지름 / skin | 1.65 / 0.25 / 0.025 m | 같음 | DD-028(165cm, 기존 명세 1.4는 임시) / 임시 / 임시 | `height/radius/skinWidth` (모든 프리셋 동일) |
| 카메라 중심 높이 / 거리 | 1.2 / 4 m | 1.2 / 4 m | DD-029(165cm, 기존 답변 1m, 직접 플레이 채택) / 답변 | `PlayerCameraTuning.pivotHeight/distance` |
| 수직 각도 범위 / 기본 | -10~60° / 15° | -10~60° / 15° | 답변 | `minPitch/maxPitch/defaultPitch` |
| 시점 정리 시간 | 0.2 s | 0.2 s | 답변 | `recenterTime` |
| 마우스 감도 | 0.1 °/px × 배율 | 0.1 °/px × 배율 | DD-018 (Q-021) | `mouseSensitivity`, `invertY`, `PlayerCameraController.SensitivityScale`(설정 메뉴 연결 지점, 기본 1) |
| FOV / Near Clip | 60° / 0.05 m | 60° / 0.05 m | 임시 | `fieldOfView/nearClipPlane` |
| 충돌 반경 / 최소 거리 / 복귀 | 0.2 m / 0.3 m / 0.3 s | 0.2 m / 0.3 m / 0.3 s | 임시 | `collisionRadius/minDistance/collisionReturnTime` |
| 벽 당김 감쇠 | 0 s | 0 s | DD-018 (Q-022) | `collisionPullInTime` |
| 반투명 시작 / 최대 거리 | 1 / 0.5 m | 1 / 0.5 m | 답변 / 임시 | `fadeStartDistance/fadeFullDistance` |
| 최소 불투명도 / 전환 시간 | 0.3 / 0.1 s | 0.3 / 0.1 s | 임시 | `minOpacity/fadeTime` |

## 조작감 비교 프리셋 (D 채택, DD-018)

같은 `PlayerController`에 다른 `PlayerMovementTuning` 에셋을 넣는 방식이다. 이동 코드는 하나다.

| 프리셋 | 에셋 | 가속 | 감속 | 180도 회전 | 체공 | 공중 가속 | 이동 방향 | 마우스 배율 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| A Original | `Data/Player/PlayerMovementTuning.asset` | 0.05 s | 0.05 s | 0.1 s | 0.6 s | 35 m/s² | 즉시 | ×1.0 |
| B Balanced | `Data/Player/Presets/PlayerMovementTuning_Balanced.asset` | 0.10 s | 0.12 s | 0.18 s | 0.7 s | 17.5 m/s² | 몸 따라감 | ×1.5 |
| C Smooth | `Data/Player/Presets/PlayerMovementTuning_Smooth.asset` | 0.15 s | 0.18 s | 0.25 s | 0.8 s | 11.7 m/s² | 몸 따라감 | ×1.5 |
| **D Candidate** | `Data/Player/Presets/PlayerMovementTuning_CandidateD.asset` | 0.10 s | 0.12 s | 0.18 s | 0.7 s | 35 m/s² (독립값, Q-023) | 즉시 | ×1.0 |

D는 2026-12-10 직접 비교 결과를 합친 설정으로, 사용자가 현재 개발 기준값으로 채택했다(DD-018). A/B/C는 비교와 회귀 테스트용으로 보존한다. B의 지상 값과 체공 시간에 즉시 방향 전환, A와 같은 공중 가속, ×1.0 감도를 쓴다. 공중 가속은 DD-010의 × 0.5 규칙을 DD-018로 변경한 것이다.

세 프리셋 모두 걷기 3.5 / 달리기 6 m/s, 점프 1m, 코요테 0.1초, 걷기↔달리기 0.1초다. A/B/C의 공중 가속은 승인 규칙(지상 가속 × 0.5)을 따르므로 지상 가속이 느린 프리셋은 공중 방향 전환도 느려진다. `useIndependentAirAcceleration`을 켠 프리셋(D)만 `airAccelerationValue`를 그대로 쓴다.

테스트 씬 키(개발용, 실제 입력 액션과 무관): F1/F2/F3 프리셋 A/B/C, F8 프리셋 D, F4 이동 방향 방식 토글, F5 마우스 배율 ×1.0/×1.5 토글, F7 카메라 벽 당김 감쇠 0/0.05초 토글, F6 안내 숨기기. 프리셋은 지상에서 멈춘 상태에서 적용된다. F4·F5·F7은 원본 에셋을 바꾸지 않는다. 프리셋 에셋 값을 Inspector에서 고치면 그 에셋 자체가 바뀐다.

## Animator

`Assets/_Game/Animation/Player/PlayerLocomotion.controller`, 루트 모션 없음.

| 파라미터 | 타입 | 값 |
| --- | --- | --- |
| Speed | Float | 수평 속력(m/s). Locomotion 1D Blend Tree 기준 |
| Grounded | Bool | `PlayerController.HasSupport` |
| VerticalSpeed | Float | 수직 속도 |
| Jump | Trigger | `Jumped` 이벤트 |

상태(Step 8, DD-087·DD-088): Locomotion(Idle 0 / Walk_F 1.2 / Run_F 3.5 ×1.25 / Run_F 6 ×1.6), JumpStart(Jump 41f부터 ×0.71), JumpRun(Jump_Run 8f부터 ×0.90, 도약 순간 Speed ≥ 1), Airborne(Fall), Land. 정식 앨리스 클립 7종이며 구성·측정·비교안(B)은 [AliceCharacter.md](AliceCharacter.md)에 있다. 이전 임시 Quaternius 클립(Q-018)은 모두 제거했다. 순간 이동(`Teleported`) 시 브리지가 Jump 트리거를 지우고 Locomotion으로 되돌린다.


### 벽에 막혔을 때 이동 애니메이션 (2026-12-11, 기획 요청)

- Animator `Speed`는 `PlayerController.LocomotionSpeed`다. 지상에서는 명령 속력과 마지막 `Simulate`에서 CharacterController가 실제로 움직인 수평 속력 중 작은 값이고, 공중에서는 명령 속력이다.
- 투명벽·일반 벽에 정면으로 막혀 입력을 유지하면 0(Idle), 벽을 따라 미끄러지면 실제 속력, 벽에서 벗어나면 다시 명령 속력과 같아진다. 일반 이동·달리기·락온 이동에 같다.
- 명령 속력(`HorizontalSpeed`), 가감속, 점프 도약 속력, D 프리셋 값은 바꾸지 않았다.
- 테스트: `PlayerWallLocomotionTests`(14), `Chapter01MeadowSceneTests`(실제 맵 도로 벽·토끼굴 벽).

### 가파른 면 사이에 받쳐졌을 때 (2026-12-11, 직접 플레이 버그 수정)

- 걸을 수 없는 가파른 면(경사 한계 46° 초과)과 다른 벽이 만든 틈에 아래가 막히면, 이전에는 공중 판정이 유지되어 낙하 속도가 최대값(−30 m/s)까지 쌓였다. 그 큰 낙하량을 가파른 면을 따라 바깥쪽으로 옮기는 보정이 매 프레임 벽에 막혀 어느 방향 입력으로도 0m를 움직였고, Animator는 공중 자세였다.
- 수정 1(이동): 공중에서 아래가 막혀(`CollisionFlags.Below`) 실제로 내려가지 못한 만큼은 낙하 속도로 남기지 않는다. 실제로 떨어지는 동안은 실제 이동량과 같아 영향이 없다.
- 수정 2(애니메이션): `PlayerController.HasSupport`를 추가했다. 지상이거나, 최근 0.1초 안에 면에 닿았고 받쳐지기 시작한 뒤 평균 0.5 m/s보다 빠르게 내려가지 않는 상태가 0.1초 이상이면 true다. Animator `Grounded`와 `LocomotionSpeed`가 이 값을 쓴다. 점프 가능 여부와 공중 가속은 기존대로 `IsGrounded`(Q-024)를 따른다.
- 틈에서는 접촉 플래그가 프레임마다 Below/Sides/없음으로 바뀌고 높이가 몇 mm씩 흔들려(144Hz에서 측정), 순간 플래그나 순간 속도가 아닌 유예 시간과 평균 하강 속도로 판단한다.
- 테스트: `Chapter01MeadowSceneTests`의 `RootCrease_*`, `RabbitHolePerimeter_*`.
- 사용자 재검수(2026-12-11): 끼임 해결, 정상 탈출 확인. 뿌리가 밀집된 곳에서 빠져나올 때 간헐적으로 발 움직임이 조금 어색함(비차단, 원인 미확정, Q-035) — 최종 모델·애니메이션 적용 시 재검토.
- 사용자 검수(2026-12-11, 챕터 0 1단계): 초원에서 정지해 있을 때 오른발이 지면에서 간헐적으로 떠 보인다. 양발이 붙어 있는 경우도 있다. 원인 미확정(Idle 클립, 지형 경사, Humanoid 리타게팅, 모델 높이, 발 IK 없음 등 — 측정하지 않음). 같은 발 접지 계열이라 Q-035에 함께 기록했다. 애니메이션·모델·CharacterController 치수·발 IK는 바꾸지 않았다.

## 앨리스 165cm 스케일 (DD-028, DD-029, 2026-12-11)

최종 앨리스(165cm, 아트 담당자 답변)에 맞춰 임시 플레이어를 조정했다. 최종 모델은 아직 통합되지 않았다. 1 Unity Unit = 1m.

| 항목 | 140cm (이전) | 165cm (현재) | 근거 |
| --- | --- | --- | --- |
| 캡슐 높이 / 중심 y | 1.4 / 0.725 m | 1.65 / 0.85 m | DD-028. 중심 = 높이/2 + skin(발 접지 유지) |
| 캡슐 반지름 / skin | 0.25 / 0.025 m | 같음 | 맵 통로·토끼굴 벽·뿌리 검증을 그대로 유지. 165cm 어깨 폭(약 0.4m)보다 넉넉함 |
| 턱 / 경사 한계 | 0.3 m / 45°(+1° 여유) | 같음 | 계단·경사 규칙(Q-009, DD-020)은 키와 무관. 프리팹에 저장된 경사 값만 실행값 46°로 맞춤 |
| 시각 모델 키 / Visual 스케일 | 1.4 m / 0.7633 | 1.65 m / 0.8996 | `PlayerPrototypeBuilder.VisualHeight` |
| Blend Tree 걷기 임계값 / Jog·Sprint 재생 속도 | 0.744 / 0.856·0.953 | 0.877 / 0.726·0.808 | 보폭이 커져 발 미끄러짐 방지(빌더가 스케일로 계산) |
| 카메라 회전 중심 | 1.0 m | 1.2 m | DD-029(사용자 결정). 기본 시점 카메라 높이 2.04 → 2.24 m |
| 카메라 거리 / 기본 각도 / 반투명 거리 | 4 m / 15° / 1·0.5 m | 같음 | 기존 결정 유지 |
| 락온 판정 기준점(`eyeHeight`) | 1.0 m | 1.2 m | 가슴 높이(약 0.72 × 키). 임시(Q-028) |
| 이동·점프 수치, D 프리셋, 락온 규칙 | - | 변경 없음 | |

- 다시 만들 때: 이동 튜닝 4개 프리셋의 `height`, `PlayerCameraTuning.pivotHeight`, `LockOnTuning.eyeHeight`는 데이터에 있다. `AlicesLastHope/Dev/Player Prototype/Apply Visual Height`(또는 Apply Non-destructive Updates)가 프리팹 캡슐·CameraPivot·Visual 스케일과 Blend Tree를 데이터에 맞추며, 이미 맞으면 아무것도 바꾸지 않는다. Rebuild All과 초원 씬 빌더도 같은 값을 쓴다.
- 측정(실제 카메라, `PlayerScaleComparisonTests`, `LockOnFramingTests`):
  - 시작 지점 기본 시점: 화면 세로 중 앨리스 범위 0.282(140cm) → 0.338(165cm, 중심 1.0m) → 0.330(중심 1.2m). 머리 위치 0.586 → 0.597.
  - 락온 같은 높이 적: 15° → 19°(중심 1.0m) → 16°(1.2m). 5m 큰 대상 화면 여백 0.007(1.0m, 머리에 겹침) → 0.048(1.2m). 벽 뒤 대상 카메라 추적 3° → 0°.
  - 구역 12 낮은 대상(2m 단): 39°(140cm) → 41°(165cm·1.2m), 대상 보임, 여백 0.014.
  - 천장 충돌: 머리 위 0.2m 천장에서 상승이 멈추고 바로 떨어짐.
  - 초원 머리 위 공간: 1.4m 캡슐이 서는 37,029개 지점(0.5m 간격) 중 1.65m가 막히는 곳은 7개(남서쪽 숲의 전나무·나무 가지, 경로·토끼굴 밖).
- 비교 스크린샷: [player-165cm-scale-comparison.jpg](../Images/player-165cm-scale-comparison.jpg) — 열은 140cm / 165cm·회전 중심 1.0m / 165cm·회전 중심 1.2m(채택), 행은 시작 지점 / 흙길 벽 / 토끼굴 / 락온 구역 12. `PlayerScaleComparisonTests.Capture_ScaleComparisonShots`(Explicit)로 다시 찍을 수 있다.
- 사용자 직접 플레이 검수(2026-12-11, PR #10): 165cm 크기, 이동, 점프, 애니메이션, 기본 카메라 구도 정상. 카메라 회전 중심 1.2m 최종 채택(DD-029). 초원·토끼굴 나무뿌리 끼임 재발 없음. 락온 구역 2, 6, 12, 13 정상.
- 비차단 사항(수정하지 않음): 큰 나무뿌리가 간헐적으로 카메라 시야를 가림, 이동하면 해소(Q-037). 구역 12에서 앨리스 머리와 대상 하단이 아주 조금 겹치지만 대상과 마커는 충분히 보임(Q-038).
- 미실행·미해결: 이 작업(PR #10)에서는 Windows 빌드를 실행하지 않았다(빌드 설정 변경 없음, 마지막 빌드는 PR #9 시점). 실제 입력 락온 테스트(`RealInputActions_MiddleButtonAndWheel_DriveLockOn`)의 간헐 실패는 미해결로 추적 중이다(PR #10 전체 실행에서 1회 실패, 단독 재실행 22/22 통과, [LockOnSystem](LockOnSystem.md#알려진-제한)).
- 최종 모델 도착 시 재검증: 실제 키와 발 위치(바인드 포즈 1.65m, 발 y=0), 비율에 따른 캡슐 반지름, 클립 보폭과 Blend Tree 재생 속도, 가슴 높이(`eyeHeight`)와 카메라 회전 중심, 근접 반투명 셰이더 지원(Q-003), 머리와 낮은 천장·나뭇가지, 구역 12 구도와 머리 겹침(Q-038), 토끼굴 뿌리 카메라 가림(Q-037), 뿌리 밀집 지점 발 움직임(Q-035).

## 모델 교체 방법

Step 8부터 정식 앨리스(Generic, DD-086)를 쓴다. 현재 절차는 `AlicesLastHope > Dev > Player Prototype > Apply Alice Model (Step 8)`이며 Import 설정·컨트롤러·프리팹을 멱등으로 맞춘다([AliceCharacter](AliceCharacter.md)). 아래는 다른 모델로 바꿀 때의 일반 원칙이다(앨리스는 키 1.65m, +Z, 발 원점이라 스케일 1·회전 없음).

1. 새 모델을 Generic(또는 확정된 리그 방식)으로 임포트한다.
2. `Player.prefab`의 Visual 아래 모델을 교체하고 Animator에 `PlayerLocomotion.controller`와 새 아바타를 연결한다. `applyRootMotion`은 끈다.
3. 모델 발이 Visual 원점(y = 0)에 오고 키가 `PlayerPrototypeBuilder.VisualHeight`(1.65m, DD-028)가 되도록 Visual 아래 모델 스케일을 맞춘다. 앞이 +Z가 아니면 모델 회전으로 보정한다.
4. 셰이더가 URP Lit이 아니면 `CameraProximityFade`가 경고를 출력하고 그림자만 남기는 대체 처리를 한다.
5. 클립을 바꾸면 Blend Tree 임계값과 재생 속도를 새 클립의 이동 속도에 맞춘다.

`AlicesLastHope > Dev > Player Prototype > Build Missing Assets`는 없는 에셋만 만든다. `Apply Non-destructive Updates`는 기존 프리팹과 씬을 다시 만들지 않고 비교 프리셋, `GroundStepSmoother`, `DevTuningPresetSwitcher`만 추가한다. `Rebuild All (Overwrite)`는 Animator·프리팹·테스트 씬을 다시 생성해 수동 변경을 덮어쓰므로 모델 교체 후에는 쓰지 않는다(튜닝 에셋은 항상 보존).

## 카메라 설정

- CinemachineOrbitalFollow Sphere 모드, 반지름 4, 수직 축 -10~60, 수평 축 wrap, recentering 꺼짐, 위치 감쇠 0.
- CinemachineDeoccluder: 태그 `Player` 무시, Pull Camera Forward, 반경 0.2, 복귀 감쇠 0.3, 가려질 때 감쇠 0. 새 레이어나 ProjectSettings 변경 없이 기본 레이어와 태그만 사용한다.
- 시점 정리: smoothstep 보간 0.2초, `Mathf.DeltaAngle`로 최단 경로, 수직 15도 복귀, 전환 중 마우스 입력 무시(Q-007).
- 근접 반투명: 거리 = 카메라와 CameraPivot 사이(Q-008). 반투명 동안만 Renderer별 머티리얼 복사본을 URP Lit Transparent(Queue 3000, ZWrite 끔)로 설정해 쓰고, 불투명으로 돌아오면 원래 `sharedMaterials`를 다시 지정한다. 복사본은 Renderer당 한 번만 만들고 비활성화·파괴 시 삭제한다. 원본 머티리얼 에셋은 바꾸지 않는다.
- 시작 방향 지정: `PlayerCameraController.SnapBehind(yaw)`. 향후 토끼 추격 구간 진입 시 토끼 방향 yaw로 호출한다(DD-016).

### 카메라 벽 당김 감쇠 기술 부채 (2026-12-12)

`collisionPullInTime > 0`은 빠른 카메라 회전에서 벽 침투를 발생시킬 수 있다. 기본값 0에서는 현재 검증 범위 내 침투가 발견되지 않았다. 양수 감쇠값을 채택하기 전 허용 범위에 대한 기획 결정 또는 추가 충돌 방지 대책 및 재검증이 필요하다.

- 현재 기본값은 0(`PlayerCameraTuning.collisionPullInTime`, DD-018). 0.05는 개발용 F7 비교값(`DevTuningPresetSwitcher.comparisonPullInTime`)이며 게임 데이터에 설정돼 있지 않다.
- 측정(벽면 x=-1.8, 벽 쪽으로 450도 회전, 최소 벽면 간격):

| 조건 | 감쇠 0 | 감쇠 0.05 |
|---|---|---|
| 프레임 1/60 고정, 초당 300도(수정된 테스트, 30·60·120·제한 없음) | +0.167m | +0.129m |
| 실제 가변 프레임, 초당 300도(임시 진단, 실측 30/60/120/183~253 fps) | +0.152~+0.201m | +0.179 / +0.126 / +0.092 / +0.070~+0.074m |
| 수정 전 입력(120 fps 이상에서 프레임당 2.5도, 약 250 fps에서 초당 약 625도) | +0.167m | **-0.029, -0.048m(침투)** |

- 초당 300도에서는 침투가 재현되지 않았지만, 감쇠 0.05의 간격은 프레임이 빨라질수록 줄었다. 더 빠른 회전(초당 약 625도)에서는 감쇠 0.05가 벽면 뒤로 최대 4.8cm 들어갔다.
- **N-4 유지(챕터 0 3단계, 2026-12-12)**: 양수 감쇠값을 채택하기 전 고주사율 재검증이 필요하다는 판단을 유지한다. 3단계에서는 감쇠값과 충돌 처리를 바꾸지 않았다.
- **N-2 시간 설정 안전망(챕터 0 3단계, 2026-12-12)**: `PlayerCameraTests.TearDown`이 `Time.captureDeltaTime = 0`으로 복원한다. 테스트가 중간에 실패해도 고정 프레임 시간 설정이 다음 테스트로 새지 않는다. 런타임 변경은 없고 ScreenFade·PlayerCamera 테스트 31/31 통과.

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
- 프레임률 케이스(30/60/144)와 히치 케이스(0.1/0.2초)는 `Simulate(dt)`를 고정 dt로 호출하는 시뮬레이션이며 실제 렌더링 FPS 측정이 아니다.
- `PlayerSteepSlopeAndHitchTests`: 가파른 경사(50/60/75도) 연속 점프·코요테·미끄러짐·고정 여부, 걸을 수 있는 경사(30/45도) 점프·착지, 상자 위 점프, 히치 시 턱 낙하·계단 하강·점프 궤적(DD-020).
- Unity: Window > General > Test Runner. CLI:

```
unity command test run --project-path . -- --mode editor --filter AlicesLastHope.Tests.EditMode --filter-type Assembly
unity command test run --project-path . -- --mode playmode --filter AlicesLastHope.Tests.PlayMode --filter-type Assembly --async-tests true
unity command test status --project-path . -- --detail summary
```

측정값은 `[Measure]` 로그로 Console에 출력된다.

## Phase 1 검증 결과 (2026-12-10)

검증 종류별로 따로 기록한다. 아래 표에 적지 않은 항목은 검증 완료로 보지 않는다.

### 사용자 직접 플레이 검증

사용자가 직접 플레이해 확인했고 특이사항이 없다고 보고한 항목이다. 이 결과를 근거로 사용자가 현재 구현(D 프리셋, DD-020 가파른 면 처리, 긴 프레임 분할 포함)을 Phase 1 개발 기준으로 채택했다. 최종 출시 밸런스가 아니며 기획 담당자 승인 기록이 아니다.

| 항목 | 결과 |
| --- | --- |
| 30°·45° 경사 이동 | 정상 |
| 50° 경사 연속 점프로 오르기 | 오르지 못함(정상) |
| 가파른 경사에서 고정 여부 | 고정되지 않고 내려옴 |
| 가파른 경사 아래 이동·점프 | 정상 |
| 0.2m·0.3m 계단 하강 | 자연스러움 |
| 0.5m 이상 턱 | 정상적으로 낙하 |
| 상자·발판 위로 점프 | 정상 |
| D 프리셋 조작감(이전 비교 테스트) | 전체적으로 만족 |

### 자동 테스트

- EditMode 31/31, PlayMode 106/106, 합계 137개 통과(Unity 6000.3.30f1). Console 경고·오류 0.
- 프레임률(30/60/144fps)과 히치(0.1/0.2초) 케이스는 고정 dt 시뮬레이션이며 실제 렌더링 FPS 측정이 아니다.
- Editor Play Mode 스크립트 확인: 테스트 씬 경사 30/45/50도와 런타임 임시 60/75도 경사 연속 점프(최고 높이 1.000m 이하), `Time.captureDeltaTime` 0.1/0.2초 계단 하강(공중 판정 0프레임).

### Windows 개발 빌드

- `PlayerMovementTest` 씬만 넣은 Development 빌드를 저장소 밖(`C:/UnityProjects/_Verification/PlayerLocomotion/WindowsDevBuild`)에 만들었다. 결과 성공, 오류·경고 0.
- 실행 파일을 약 20초 실행한 로그에 오류·예외가 없었다(씬 로드와 입력 초기화 확인).
- 빌드 실행 파일에서의 조작(이동·점프·카메라 등)은 사용자 확인 기록이 없으므로 검증 완료로 보지 않는다.
- Unity가 빌드할 때 `ProjectSettings.asset`, `UnityConnectSettings.asset`, `Assets/Settings`의 URP 에셋 3개를 다시 쓴다. 빌드 뒤 이 변경은 되돌렸고 커밋하지 않았다.

### 최종 모델·애니메이션·실제 맵 통합 후 재검토

- 미결 기획 질문은 그대로 유지한다: Q-002~Q-015, Q-017~Q-019 미결, Q-016 검토 중.
- 계단·턱 규격(Q-019), 턱 높이·경사 제한(Q-009): 실제 맵 기준으로 다시 확인한다.
- 임시 모델·애니메이션(Q-003, Q-018): 최종 에셋 교체 후 이동 속도와 클립, 계단 높이 보정, 근접 반투명을 다시 확인한다.
- D 프리셋 수치: 최종 모델·애니메이션·맵에서 조작감을 다시 확인할 수 있다(DD-018, DD-019 절차).
- 아래 "알려진 문제"의 낮음 등급 항목.

## 락온 연결 지점 (Phase 2 구현)

자세한 내용은 [LockOnSystem.md](LockOnSystem.md)를 따른다. 플레이어 코드와 맞닿는 부분만 적는다.

- 프리팹: `Player` 루트에 `PlayerLockOn`(-110)이 추가되었다(콜라이더 추가 없음). `PlayerCameraRig`에 임시 마커 Canvas(`LockOnMarker`)가 추가되었다.
- 입력: `PlayerInputReader`가 가운데 버튼·휠을 `PlayerLockOn.HandleInput`에 먼저 넘기고, 락온이 쓰지 않은 가운데 버튼만 `RecenterPressed`로 넘긴다(Q-015 → DD-022).
- 이동: `PlayerCommand`에 `lockOn`, `lockInput`, `lockTargetPosition`, `lockStabilizeDistance`가 추가되었다. `lockOn`이 false면 기존 경로를 그대로 쓴다. 락온 중에는 하위 스텝마다 대상 기준 방향을 다시 계산하고 지상 A/D는 원의 현으로 이동한다(DD-023). 가감속·점프·공중·계단·경사 규칙과 D 수치는 바뀌지 않았다.
- 몸 방향: `UpdateFacing`이 락온 중 정지·걷기·공중은 대상, 지상 달리기는 이동 방향을 본다(DD-017, DD-023).
- 카메라: 별도 Cinemachine 카메라 대신 `PlayerCameraController`가 락온 중 Orbital Follow 축과 반경을 직접 정한다. 해제 시 축 값을 유지한다(DD-024).
- 애니메이션: 락온 전용 옆걸음·뒷걸음이 없어 기존 이동 블렌드 트리를 쓴다(Q-029). 회피·공격 상태는 실제 애니메이션 확정(Q-003) 후 추가한다.

## 알려진 문제 (Phase 1 최종 검수, 2026-12-10)

"해결됨" 표시가 없는 항목은 수정하지 않고 기록만 한 것이다. 조작감이나 게임 규칙에 영향을 주므로 사용자 확인 후 처리한다.

| 중요도 | 내용 | 발생 조건 | 영향 | 해결 방향 |
| --- | --- | --- | --- | --- |
| 높음(해결됨) | 45도보다 가파른 면도 지상으로 판정 | 가파른 면에 캡슐 아래가 닿을 때 | 점프가 회복되어 연속 점프로 가파른 면을 오름(60·75도에서 약 5.8m 측정) | 걸을 수 있는 면 접촉일 때만 지상, 가파른 면은 중력으로 내려감(DD-020). `PlayerSteepSlopeAndHitchTests` |
| 보통(해결됨) | 긴 프레임(히치)에서 낮은 턱 낙하가 지상 이동으로 처리됨 | 0.5m 턱 끝에서 한 프레임이 약 0.1초 이상 걸릴 때(30fps는 정상) | 낙하·착지 없이 아래 바닥에 붙음 | 최대 0.04초 하위 스텝으로 분할(시간 총량 유지). `PlayerSteepSlopeAndHitchTests`, `PlayerCameraTests.Hitch_StepSmoothingHasNoAbnormalJumps` |
| 낮음 | `GroundStepSmoother`가 대상 위치를 상대값으로 더함 | 보정 중 카메라 재연결 등 다른 코드가 CameraPivot 위치를 직접 설정할 때 | 카메라 중심 높이가 어긋난 채 남음 | 기준 위치를 저장해 절대값으로 설정 |
| 낮음 | 계단 보정 감지가 프레임 이동량 기준 | 30fps 이하에서 0.2m 계단을 달릴 때 | 해당 단에서 높이 보정이 빠짐 | 스냅·턱 이벤트 기준으로 감지 |
| 낮음 | 순간 이동 시 계단 보정이 초기화되지 않음 | 0.45m 미만 높이 차의 순간 이동 | 보정이 잠깐 남음 | `Teleport`에서 `ResetOffset` 호출 |
| 낮음(해결됨) | 지상 속도가 명령 속도로 보고됨 | 벽에 막힌 채 이동 입력 | 제자리 달리기 애니메이션, 향후 넉백 계산 영향 | `ActualHorizontalSpeed`·`LocomotionSpeed` 추가(PR #9). `PlayerWallLocomotionTests` |
| 낮음 | 이동 기준 카메라 방향이 1프레임 늦음 | 마우스 회전 중 이동 | 체감 어려운 수준 | `PlayerCameraController.Yaw` 사용 |
| 낮음 | 게임패드 오른쪽 스틱이 픽셀 이동량으로 처리됨 | 게임패드 사용 시 | 회전이 매우 느리고 프레임률에 따라 다름 | 게임패드 지원 시 초당 회전으로 변환 |
| 낮음 | 개발용 스크립트가 실행 빌드에 포함됨 | 모든 빌드 | 테스트 씬에서만 사용되어 실제 영향 없음 | Dev 어셈블리 분리 검토 |
| 낮음(알려진 제한) | 극단적인 프레임 지연에서 하위 스텝이 0.04초를 넘음 | 한 프레임이 0.8초(최대 20개 × 0.04초)를 넘을 때. 로딩 직후나 일시 정지 후 첫 프레임 등 | 스텝마다 지면 밀착 하강량이 커져, 더 긴 프레임에서는 낮은 턱 낙하가 다시 지상 이동으로 처리될 수 있음(미측정) | 이번 단계에서는 코드 변경 없음. 필요하면 하위 스텝 상한 조정 또는 긴 프레임 처리 방식을 검토 |

## Step 9 전투 연결 (2026-12-21)

- Player 프리팹 루트에 `PlayerHealth`·`PlayerCombat`(조정 데이터 `Data/Player/PlayerCombatTuning.asset`)을 더했다(빌더 `Apply Alice Model + Combat`). 씬에 `CombatScenePolicy`가 없으면 아무 동작도 하지 않는다(초원·거인의 방).
- `PlayerController` 강제 이동 최소 확장: `BeginForcedMotion`/`EndForcedMotion`/`StopHorizontal`/`SetFacingImmediate`, `IsForcedMotionActive`, `LastForcedMotionEnd`(Completed·LostGround·Cancelled·Teleported). 강제 이동 중 이동 입력·점프를 쓰지 않고, 공중이 되면 달리기 속도 이하로 제한하고 코요테 점프 없이 끝낸다. 강제 이동이 없을 때 기존 이동·점프·경사·계단 처리는 바뀌지 않았다(기존 PlayMode 회귀 통과).
- 실행 순서: 게이트 −200 → 입력 −100 → 상호작용 −90 → **전투 −80** → 이동 −50 → 카메라 −40 → 애니메이터 브리지 10 → 무기 표시 20.
- 자세한 규칙·수치·테스트: [PlayerCombat.md](PlayerCombat.md).
