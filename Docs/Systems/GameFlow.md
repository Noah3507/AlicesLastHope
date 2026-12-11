# 게임 진행 기반 시스템 (챕터 0 1단계)

챕터 0 초원 콘텐츠의 공통 기반이다. 게임 진행 상태, 게임플레이 입력 제한, 비정상 낙하 복구, 스테이지 재시작을 다룬다.
[챕터 0 초원 콘텐츠 개발 계획](../Plans/Chapter0_Meadow_Content_Plan.md)의 1단계에 해당한다. 대사, 폰트, UI는 2단계 범위이며 이 문서에서 다루지 않는다.

코드 위치는 `Assets/_Game/Scripts/Runtime/GameFlow/`(네임스페이스 `AlicesLastHope.GameFlow`)이고, 개발 도구는 `Assets/_Game/Scripts/Runtime/Dev/DevChapter0Tools.cs`에 있다.

## 구성 요소

| 구성 요소 | 종류 | 배치 | 역할 |
|---|---|---|---|
| `GameplayInputGate` | MonoBehaviour, 실행 순서 -200 | 게임 씬의 플레이어 인스턴스(공용 Player.prefab에는 넣지 않음) | 소유자 기반 입력 제한 |
| `JumpReleaseGuard` | 구조체 | `PlayerInputReader` 내부 | 제한 해제 뒤 점프 누수 방지 |
| `OwnerSet` | 순수 C# | 게이트와 복구 중단에서 사용 | 소유자 목록. 중복·null·파괴된 소유자 처리 |
| `GameSessionState` | 정적 클래스 | 없음 | 세션 단위 `OpeningSeen` |
| `Chapter0MeadowProgress` | 순수 C# | `Chapter0Director.Progress` | 초원 스테이지 진행 상태 |
| `Chapter0Director` | MonoBehaviour | 게임 씬 `GameFlow` 오브젝트 | 진행 상태 보관, 스테이지 재시작 |
| `StageSceneLoader` | 정적 클래스 | 없음 | Build Settings에 등록된 경로로 씬 로드(DD-042) |
| `FallRecovery` | MonoBehaviour | 게임 씬 `GameFlow` 오브젝트 | 비정상 낙하 감지와 복구 |
| `FallRecoveryMonitor`, `RecoveryHistory` | 순수 C# | `FallRecovery` 내부 | 시간 판정, 반복 복구 기록 |
| `FallRecoverySettings` | ScriptableObject | `Assets/_Game/Data/GameFlow/FallRecoverySettings_Meadow.asset` | 스테이지별 복구 수치(모두 임시, Q-012·Q-054~Q-059) |
| `DevChapter0Tools` | MonoBehaviour | 게임 씬 `DevTools` 오브젝트 | 개발용 키와 진단 표시(Editor·Development Build 전용) |

배치는 `Chapter01SceneBuilder`가 한다. 아트 원본 씬은 바꾸지 않는다. 게임 씬에서는 기존 `DevFallRespawn`을 `FallRecovery`로 교체했고, Dev 테스트 씬의 `DevFallRespawn`은 그대로 둔다(Q-014).

## 게임플레이 입력 제한 (`GameplayInputGate`)

### 소유자 규칙

- `Block(owner)`로 제한하고 `Unblock(owner)`로 푼다. 소유자가 한 명이라도 남아 있으면 `IsBlocked`가 true다. 여러 소유자가 걸고 푸는 순서는 상관없다.
- 같은 소유자의 중복 `Block`은 무시한다(한 번 `Unblock`으로 풀린다). 등록되지 않은 소유자의 `Unblock`도 무시한다.
- null 소유자와 이미 파괴된 `UnityEngine.Object` 소유자는 거부하고 경고를 남긴다.
- 소유자가 파괴되면(컷씬 오브젝트 삭제 등) `IsBlocked` 조회 시나 게이트의 `Update`에서 자동으로 빠진다. 마지막 소유자가 이렇게 빠지면 일반 `Unblock`과 같은 해제 경로(`Released` 이벤트, 대기 명령 비우기, 점프 누수 방지)를 탄다. 따라서 영구 제한이 남지 않는다.
- **한 시스템이 이유 여러 개로 제한할 때**는 이유마다 별도 토큰 객체를 소유자로 쓴다(예: 대사용 `new object()`, 연출용 `new object()`). 같은 컴포넌트를 두 이유에 함께 쓰면 한 이유를 풀 때 다른 이유의 제한도 함께 풀린다.
- 게이트는 씬 오브젝트이므로 씬을 다시 불러오면 소유자 목록도 함께 사라진다. 새 씬은 제한 없이 시작한다.
- 매 프레임 할당이 없다(소유자 목록은 용량 4로 미리 잡고, 조회는 목록 순회만 한다).

### 제한 중 동작

`PlayerInputReader`가 게이트를 확인한다. 제한 중에는 다음과 같이 동작한다.

- 이동, 달리기, 점프 명령을 0으로 보낸다. 카메라 기준 yaw는 계속 갱신한다.
- `LookDelta`, `RecenterPressed`, `SwitchDirection`을 0으로 둔다. 락온 입력 처리 경로(`ProcessLockOnInput`) 자체를 실행하지 않는다. 따라서 가운데 버튼과 휠로 락온을 바꾸거나 시점을 정리할 수 없다.
- 중력, 충돌, 착지, 카메라 추적은 계속 돈다. `Time.timeScale`, GameObject·CharacterController 비활성화, 전역 Input Actions 비활성화는 쓰지 않는다.
- 제한이 시작될 때(소유자 0 → 1)와 마지막 소유자가 풀릴 때 `PlayerController.ClearPendingCommand()`로 대기 중인 이동·달리기·점프·락온 입력을 비운다. 속도는 지우지 않는다. 따라서 달리던 중 제한되면 기존 감속 규칙대로 자연 감속한다(임시, Q-053). 속도 초기화는 낙하 복구의 책임이다.

### 점프 누수 방지

마지막 소유자가 풀리면 `JumpReleaseGuard`가 켜진다. 점프 키가 눌려 있지 않은 프레임을 한 번 확인하기 전까지 점프 입력을 버린다.

| 상황 | 결과 |
|---|---|
| 제한 중 Space를 누름 | 저장하지 않는다 |
| 해제와 Space 누름이 같은 프레임 | 점프하지 않는다. 해제가 입력 판독 앞, 사이, 뒤 어디서 일어나도 같다 |
| 한 프레임 안에 눌렀다 뗌 | 점프하지 않는다 |
| Space를 누른 채로 해제 | 떼기 전까지 점프하지 않는다 |
| 해제 뒤 Space를 떼고 다시 누름 | 점프한다 |
| 중첩 제한 중 일부만 해제 | 다른 소유자가 남아 있으므로 점프하지 않는다 |
| 해제 뒤 W/Shift를 누르고 있음 | 현재 입력대로 바로 이동·달리기한다 |

코요테 시간과 점프 버퍼를 두지 않는 규칙(DD-008)은 바꾸지 않았다. `PlayerController.Simulate`가 이동을 처리하지 못한 프레임(컨트롤러 비활성, dt 0)에는 이제 점프 입력을 버린다. 이전에는 남겨 두어 다음 처리 프레임에 버퍼처럼 동작할 수 있었다.

### 락온과의 관계

- 일반 입력 제한은 기존 락온을 해제하지 않는다. 컷씬 중 락온을 유지하는 DD-022 규칙과 같다. 제한 중에는 새 락온·전환·해제 입력만 막힌다.
- 낙하 복구는 기존 락온을 해제한다(`ReleaseLock(Blocked)`).
- `PlayerLockOn.SetLockOnBlocked(bool)`은 소유자 하나만 가정한 설계다. 두 시스템이 동시에 쓰면 먼저 푼 쪽이 다른 쪽의 차단까지 푼다. 이번 단계는 이 API를 쓰지 않는다. 대사 시스템 등이 쓰기 시작할 때 소유자 기반으로 바꿀지 Q-060에서 정한다.
- 기존 규칙(`InputNotAllowed_KeepsLock_BlocksNewInput`): 커서가 풀려 있고 락온이 없으면 가운데 버튼은 시점 정리로 동작한다. 이 규칙은 그대로 두었다. 게이트 제한 중에는 이 경로도 실행되지 않는다.

## 진행 상태와 재시작

- `Chapter0MeadowProgress`: `MoveTutorialDone`, `ForestLineDone`, `RabbitHoleEntered`, `CurrentObjectiveId`. 목표는 표시 문구가 아닌 ID다(`Chapter0ObjectiveIds`). 문구와 표시 방식은 2단계와 Q-047에서 정한다.
- `GameSessionState.OpeningSeen`: 게임 실행마다 `RuntimeInitializeOnLoadMethod(SubsystemRegistration)`에서 false가 된다(도메인 리로드를 끈 Editor 재생 포함). 스테이지 재시작과 씬 이동 뒤에도 유지된다. 새 게임은 `StartNewGame()`으로 명시적으로 초기화한다.
- `Chapter0Director.RequestRestart()`
  1. 이미 재시작 중이면 false를 돌려주고 무시한다.
  2. 디렉터를 소유자로 입력을 제한한다.
  3. 한 프레임을 기다린다(2단계 화면 전환 연결 지점).
  4. 현재 씬 경로를 `StageSceneLoader.LoadSingle`로 다시 불러온다. Editor, PlayMode 테스트, Windows 빌드가 같은 경로를 쓴다(DD-042).
  5. 새 씬에서는 진행 상태가 새로 만들어지고, 플레이어는 원래 스폰과 방향에서 시작하며, 복구 상태와 게이트 소유자도 새로 시작한다. `OpeningSeen`은 유지한다.
  6. 로드를 시작하지 못하면(등록되지 않은 경로 등) 제한을 풀고 오류를 남기며 `RestartFailed` 이벤트를 보낸다. 영구 제한이 남지 않는다.

## 비정상 낙하 복구 (`FallRecovery`)

정상 점프, 경사, 뿌리 사이 통과는 건드리지 않는다. 맵 밖으로 떨어졌거나 아무것에도 닿지 않은 채 오래 떨어질 때만 되돌린다. 진행 상태와 `OpeningSeen`은 바꾸지 않는다.

### 안전 위치 기록

- 걸을 수 있는 지면(`IsGrounded`. 단순 받쳐짐 `HasSupport`는 제외)에 `stableGroundTime`(0.3초, 임시 Q-054) 동안 연속으로 서 있어야 한다.
- 위험 영역 중심(초원은 토끼굴)에서 수평 `hazardExcludeRadius`(3m, 임시 Q-055) 밖이어야 한다.
- 위치 검증(`IsPositionUsable`)을 통과해야 한다. 0.1초 간격으로 다시 기록하고, 방향(yaw)도 함께 저장한다.
- 자동 복구가 중단된 동안에는 기록하지 않는다.

### 위치 검증

- 현재 CharacterController의 실제 치수(165cm 캡슐)로 겹침을 검사한다. 트리거와 자기 콜라이더는 제외하고, 투명벽 레이어는 포함한다.
- 발 아래에 경사 한계 이하의 지면이 있어야 한다.
- 위험 영역 밖이어야 한다.

### 복구 조건

| 조건 | 값(임시) | 근거 |
|---|---|---|
| A. 맵 하한 | 발 높이 < `killHeight` -10m (Q-056) | 초원의 걸을 수 있는 지면 최저 높이와 비교했다. 측정값은 아래 검증 절에 있다 |
| B. 긴 자유 낙하 | 지면에도, 다른 면에도 닿지 않은 공중 시간 ≥ 4초 (Q-057) | 단순한 `!HasSupport`가 아니다. 경사 미끄러짐과 뿌리 사이 끼임은 면에 닿아 있으므로 세지 않는다 |

수치는 스테이지별 `FallRecoverySettings` 에셋에 있다. 다른 스테이지는 자기 에셋을 만들어 쓴다.

### 복구 순서

1. 복구 중이면 새 복구를 시작하지 않는다.
2. 복구 컴포넌트를 소유자로 입력을 제한한다. 다른 시스템의 제한은 그대로 둔다.
3. 기존 락온을 해제한다. `RecoveryStarted` 이벤트를 보낸다.
4. 연출 연결 지점 `IFallRecoveryTransition.BeforeTeleport`(2단계 페이드)를 실행한다.
5. 복구 위치를 고른다: 안전 위치 → 스폰 순서. 막혔거나 같은 지점으로 반복 복구 중이면 다음 후보로 넘어간다. 반복 기준은 5초 안에 0.5m 이내 지점으로 2회다(임시).
6. `PlayerController.Teleport`를 호출한다. 속도, 대기 명령, 접지 상태가 초기화되고, `Teleported` 이벤트로 `GroundStepSmoother`의 남은 높이 보정도 지운다.
7. 카메라를 복구 방향 뒤로 맞춘다(`SnapBehind`, Q-059). `RecoveryTeleported` 이벤트를 보낸다.
8. `AfterTeleport` 연결 지점을 실행하고 `postRecoveryInputHold`(0.2초, 임시 Q-058)를 기다린다.
9. 복구 제한을 풀고 `RecoveryFinished` 이벤트를 보낸다.

안전 위치와 스폰을 모두 쓸 수 없으면 `HasFailed` 상태가 된다. 오류를 한 번 남기고 `RecoveryFailed` 이벤트를 보내며, 자동 복구를 멈춘다. 이때 입력 제한은 풀고, 반복 시도나 자동 재로드는 하지 않는다. 새 안전 위치가 기록되거나 스테이지를 재시작하면 풀린다.

### 자동 복구 중단

- `Suspend(owner)`와 `Resume(owner)`로 의도된 낙하나 컷씬 동안 자동 복구를 멈춘다. 여러 소유자가 걸 수 있다.
- 파괴된 소유자는 자동으로 빠진다.
- 중단 중에는 공중 시간과 지상 시간을 세지 않는다. 재개하면 0부터 센다. 따라서 재개 직후 쌓인 공중 시간 때문에 즉시 복구하지 않는다. 맵 하한 아래에 있으면 재개 즉시 복구한다.
- 입력 제한과는 독립이다.

## 개발용 키와 진단 표시

Editor와 Development Build에서만 동작한다(`Debug.isDebugBuild`가 false면 컴포넌트가 꺼진다). 기존 키(F1~F9, `[`, `]`, Home, K, L, Delete, R, M, B, Esc)와 게임 조작 키와 겹치지 않도록 Ctrl 조합을 쓴다. Ctrl+F4는 창 닫기와 겹쳐 쓰지 않는다.

| 키 | 동작 |
|---|---|
| Ctrl+F1 | 진단 표시 켜기/끄기(화면 왼쪽 아래 `[DEV]`) |
| Ctrl+F2 | 입력 제한 A 켜기/끄기 |
| Ctrl+F3 | 입력 제한 B 켜기/끄기(A와 함께 쓰면 중첩 제한) |
| Ctrl+F5 | 스테이지 재시작 |
| Ctrl+F6 | 맵 밖 허공으로 이동(+2m, 맵 하한 복구 재현) |
| Ctrl+F7 | 맵 밖 높은 곳으로 이동(+200m, 4초 자유 낙하 복구 재현) |
| Ctrl+F8 | 자동 복구 중단 켜기/끄기 |
| Ctrl+F9 | 진행 상태 예시 값 설정(재시작 초기화 확인용) |

진단 표시에는 제한 상태와 소유자, 점프 억제 여부, `OpeningSeen`, 재시작 중 여부, 진행 상태, 안전 위치, 지상·공중 타이머, 발 높이, 중단 소유자 수, 복구 횟수·이유·대체 이유, 실패 상태, 마지막 동작이 나온다.

### 기술 부채

- 기존 `DevCursorLock`(Esc), `DevPerfBenchmark`, Dev 씬의 `DevTuningPresetSwitcher`·`DevLockOnTestControls`·`DevFallRespawn`은 Release 빌드에서도 동작한다. 데모 빌드 전에 정리할지 Q-061에서 정한다.

## 테스트

| 파일 | 내용 |
|---|---|
| `Tests/EditMode/GameFlowLogicTests.cs` | 소유자 목록, 게이트 이벤트·파괴된 소유자, 점프 누수 방지 시나리오, 진행·세션 상태, 복구 판정(1/30·1/60·1/144초와 0.1초 끊김), 반복 기록 |
| `Tests/PlayMode/GameplayInputGateTests.cs` | 실제 Player·카메라 프리팹과 가상 키보드·마우스(InputTestFixture, DD-041). 제한 중 입력, 점프 누수(실행 순서 -300/-75/100), 자연 감속 측정, 공중 제한 중 착지 |
| `Tests/PlayMode/FallRecoveryTests.cs` | 맵 하한, 정상 점프·낙하, 받쳐짐, 안전 위치 막힘→스폰, 모두 불가→실패, 다른 소유자 유지, 중단, 진행 상태 유지, 반복 복구 |
| `Tests/PlayMode/Chapter0GameFlowSceneTests.cs` | 실제 초원 씬: 빌더 배치, 재시작, 로드 실패, 맵 밖 복구, 지면 높이 측정, Q-030 시작 위치 측정 |
| `Tests/PlayMode/FrameHook*.cs` | 지정 실행 순서로 한 번 동작하는 테스트 도우미 |

## 검증 결과

2026-12-11 기준 자동 테스트 결과다. Editor를 띄우지 않고 일괄 실행(batch mode)으로 돌렸다. 사용자 직접 플레이 검수 전이다.

- EditMode: 99/99 통과(신규 25).
- PlayMode: 일괄 실행이 가능한 11개 테스트 클래스 220/223 통과. 신규 40개(입력 제한 20, 낙하 복구 10, 초원 씬 10)는 모두 통과했다.
  - 실패 3개는 이번 변경과 무관한 일괄 실행 환경 문제로 판단했다. Editor Test Runner에서 다시 확인해야 한다.
    - `LockOnTargetingTests.RealInputActions_MiddleButtonAndWheel_DriveLockOn`: 가상 입력 Fixture 없이 실제 마우스 장치에 입력을 넣는다. 일괄 실행에서는 창 포커스가 없어 기본 배경 동작이 입력을 버린다. 이전 PR에서도 간헐 실패로 기록된 테스트다.
    - `PlayerCameraTests.Stairs_CameraAndVisualHeightChangeSmoothly`, `Collision_PullInDampingComparison_NeverShowsBehindWall(0.05f)`: 실제 `Time.deltaTime`에 따라 결과가 실행마다 달라진다. `GroundStepSmoother` 변경을 빼고 돌려도 같은 실패가 났다.
  - `LockOnCameraTests`, `LockOnFramingTests`, `PlayerScaleComparisonTests`는 `WaitForEndOfFrame`을 써서 일괄 실행에서 동작하지 않는다("not evoked in batchmode", 이후 실행이 멈춤). 실행하지 못했다. 변경 전 코드로 돌린 기준 실행도 같은 곳에서 멈췄다.
- 자체 리뷰 중 발견해 고친 문제:
  - InputTestFixture 종료 뒤 `InputSystem.actions`가 비어 이후 테스트 68개가 실패했다. Fixture 앞뒤로 같은 에셋을 복원하게 고쳤다(테스트 전용).
  - 순간 이동 직후 `GroundStepSmoother`가 이동 전 접지 상태와 비교해 계단처럼 보정했다(`Hitch_StepSmoothingHasNoAbnormalJumps` 실패). 순간 이동 때 보정 기록을 새로 시작하게 고쳤다.

측정값(조작감 수치 확정이 아니라 판단 근거다, DD-019):

| 항목 | 결과 |
|---|---|
| 달리기(6m/s) 중 제한 | 기존 감속으로 0.217초, 0.57m 뒤 정지(Q-053) |
| 점프 중 제한 | 중력으로 0.60초 뒤 착지 |
| 초원 정상 이동 회귀(30·60·144fps, 0.1초 끊김) | 복구 0회. 자유 낙하 최대 0.73~0.76초, 지면이 아닌 시간 최대 5.55~6.57초(뿌리 틈), 최저 발 높이 0.19m, 위험 영역 안 안전 위치 기록 0회 |
| 초원 걸을 수 있는 지면 높이 | 0.19~14.33m(18,990개 표본). `killHeight` -10m까지 여유 10.19m(Q-056) |
| 초원 맵 밖 낙하 | 1.32초 뒤 안전 위치(스폰)로 복구 |
| 재시작 | 0.04초. 로드 실패 시 입력 제한이 풀린다 |
| Q-030 시작 위치 | (38.58, 2.05, -0.99), 방향 264.9도. 토끼굴 방향과 0.0도 차이, 토끼굴 72.7m, 마을 입구 18.6m. 가장 가까운 나무 "Spon tree" 6.2m(캐노피 13.8m), 해 고도 48.6도에서 앨리스가 그늘 안에 있다. 스폰은 바꾸지 않았다 |
