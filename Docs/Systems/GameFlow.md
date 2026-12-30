# 게임 진행 기반 시스템 (챕터 0 1단계)

챕터 0 초원 콘텐츠의 공통 기반이다. 게임 진행 상태, 게임플레이 입력 제한, 비정상 낙하 복구, 스테이지 재시작을 다룬다.
[챕터 0 초원 콘텐츠 개발 계획](../Plans/Chapter0_Meadow_Content_Plan.md)의 1단계에 해당한다. 대사, 폰트, UI와 낙하 복구 페이드는 2단계 [공통 대사 시스템과 대화 UI](Dialogue.md)에 있다.

코드 위치는 `Assets/_Game/Scripts/Runtime/GameFlow/`(네임스페이스 `AlicesLastHope.GameFlow`)이고, 개발 도구는 `Assets/_Game/Scripts/Runtime/Dev/DevChapter0Tools.cs`에 있다.

## 구성 요소

| 구성 요소 | 종류 | 배치 | 역할 |
|---|---|---|---|
| `GameplayInputGate` | MonoBehaviour, 실행 순서 -200 | 게임 씬의 플레이어 인스턴스(공용 Player.prefab에는 넣지 않음) | 소유자 기반 입력 제한 |
| `JumpReleaseGuard` | 구조체 | `PlayerInputReader` 내부 | 제한 해제 뒤 점프 누수 방지 |
| `GamePause` | 정적 클래스 | 없음 | 메뉴가 열린 동안 게임을 멈춘다. `Time.timeScale`을 바꾸는 유일한 곳(DD-170, [정식 UI](OfficialUi.md#일시-정지)) |
| `GameSettings` | 정적 클래스 | 없음 | 음량·시점 감도 저장과 적용(DD-178). 진행 상태와 별개 |
| `OwnerSet` | 순수 C# | 게이트와 복구 중단에서 사용 | 소유자 목록. 중복·null·파괴된 소유자 처리 |
| `GameSessionState` | 정적 클래스 | 없음 | 세션 단위 `OpeningSeen` |
| `Chapter0MeadowProgress` | 순수 C# | `Chapter0Director.Progress` | 초원 스테이지 진행 상태 |
| `Chapter0Director` | MonoBehaviour | 게임 씬 `GameFlow` 오브젝트 | 진행 상태 보관, 스테이지 재시작 |
| `StageSceneLoader` | 정적 클래스 | 없음 | Build Settings에 등록된 경로로 씬 로드(DD-042) |
| `FallRecovery` | MonoBehaviour | 게임 씬 `GameFlow` 오브젝트 | 비정상 낙하 감지와 복구 |
| `FallRecoveryMonitor`, `RecoveryHistory` | 순수 C# | `FallRecovery` 내부 | 시간 판정, 반복 복구 기록 |
| `FallRecoverySettings` | ScriptableObject | `Assets/_Game/Data/GameFlow/FallRecoverySettings_Meadow.asset` | 스테이지별 복구 수치(모두 임시, Q-012·Q-054~Q-059) |
| `Chapter0HudPresenter` | MonoBehaviour | 게임 씬 `GameFlow` 오브젝트 | 목표 안내·이동 튜토리얼 표시 조정(4단계, [목표 안내 UI](ObjectiveHud.md)) |
| `Chapter0TutorialEndLine` | MonoBehaviour | 게임 씬 `GameFlow/MoveTutorialEndLine` | `trig_UI_off_halfway` 종료선 통과를 진행 상태에 기록(4단계, DD-058) |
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
- **일반 `object` 토큰의 해제 책임**: `UnityEngine.Object`가 아닌 토큰(`new object()` 등)은 파괴라는 개념이 없어 자동 정리되지 않는다. 그런 토큰으로 제한한 시스템은 반드시 직접 `Unblock`해야 한다(비활성화·실패 경로 포함). 놓치면 씬을 다시 불러오기 전까지 제한이 남는다.

### 제한 중 동작

`PlayerInputReader`가 게이트를 확인한다. 제한 중에는 다음과 같이 동작한다.

- 이동, 달리기, 점프 명령을 0으로 보낸다. 카메라 기준 yaw는 계속 갱신한다.
- `LookDelta`, `RecenterPressed`, `SwitchDirection`을 0으로 둔다. 락온 입력 처리 경로(`ProcessLockOnInput`) 자체를 실행하지 않는다. 따라서 가운데 버튼과 휠로 락온을 바꾸거나 시점을 정리할 수 없다.
- 중력, 충돌, 착지, 카메라 추적은 계속 돈다. `Time.timeScale`, GameObject·CharacterController 비활성화, 전역 Input Actions 비활성화는 쓰지 않는다.
- 제한이 시작될 때(소유자 0 → 1)와 마지막 소유자가 풀릴 때 `PlayerController.ClearPendingCommand()`로 대기 중인 이동·달리기·점프·락온 입력을 비운다. 속도는 지우지 않는다. 따라서 달리던 중 제한되면 기존 감속 규칙대로 자연 감속한다(임시, Q-053). 속도 초기화는 낙하 복구의 책임이다.

### 같은 프레임의 늦은 제한

실행 순서: 게이트 -200 → `PlayerLockOn` -110 → `PlayerInputReader` -100 → `PlayerController` -50 → `PlayerCameraController` -40 → `GroundStepSmoother` -30. 제한(`Block`)은 호출 즉시 `BlockStarted`를 보내고, 리더가 그 자리에서 아직 소비되지 않은 입력을 비운다. 이미 실행된 동작은 되돌리지 않는다.

| 제한 시점(같은 프레임) | 이동·점프 | 시점·시점 정리 | 락온 입력(가운데 버튼·휠) |
|---|---|---|---|
| A. 리더 전 | 판독하지 않는다 | 판독하지 않는다 | 처리하지 않는다 |
| B. 리더 뒤, 이동 전 | 대기 명령을 버린다(`ClearPendingCommand`) | `LookDelta`·`RecenterPressed`를 0으로 만들어 카메라가 쓰지 않는다 | 리더가 이미 처리했다(되돌리지 않음) |
| C. 이동 뒤, 카메라 전 | 이미 실행됐다(점프 포함) | 0으로 만들어 카메라가 쓰지 않는다 | 이미 처리했다 |
| D. 카메라 뒤 | 이미 실행됐다 | 이미 적용됐다 | 이미 처리했다 |

- 어느 경우든 다음 프레임부터 모든 입력이 막히고, 기존 락온은 풀리지 않는다(DD-022).
- 같은 프레임 제한 후 해제에서도 해제 경로가 점프 누수 방지를 켜므로 점프가 새지 않는다.
- B와 C에서 리더가 이미 처리한 락온 획득·전환은 제한 전 입력으로 본다. 소급 취소 구조는 만들지 않았다.
- 테스트: `LateBlockSameFrame_*`(제한 시점 -300, -75, -45, 100).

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
- `PlayerLockOn.SetLockOnBlocked(bool)`은 소유자 하나만 가정한 설계다. 두 시스템이 동시에 쓰면 먼저 푼 쪽이 다른 쪽의 차단까지 푼다. 이번 단계는 이 API를 쓰지 않는다. 추천: 첫 실제 컷씬을 연결하는 단계 전에 기존 `OwnerSet`을 재사용해 소유자 기반으로 바꾼다(Q-060, 미결).
- 낙하 복구는 해제 이유로 기존 `LockOnReleaseReason.Blocked`를 쓴다. 복구 전용 이유가 필요한지는 Q-060 작업에서 함께 검토한다.
- 기존 규칙(`InputNotAllowed_KeepsLock_BlocksNewInput`): 커서가 풀려 있고 락온이 없으면 가운데 버튼은 시점 정리로 동작한다. 이 규칙은 그대로 두었다. 게이트 제한 중에는 이 경로도 실행되지 않는다.

## 진행 상태와 재시작

- `Chapter0MeadowProgress`: `MoveTutorialDone`, `ForestLineDone`, `RabbitHoleEntered`, `CurrentObjectiveId`. 목표는 표시 문구가 아닌 ID다(`Chapter0ObjectiveIds`). 문구와 표시 방식은 2단계와 Q-047에서 정한다.
- 5단계 사용자 검수 반영(DD-066): 게임플레이 대사 중에는 이동 튜토리얼과 최초 상호작용 튜토리얼 줄만 숨기고 완료 상태는 바꾸지 않는다. 컷신 대사·컷신은 체력바를 포함한 일반 HUD를 모두 숨긴다(체력바는 아직 없음). 자세한 내용은 [목표 안내와 이동 튜토리얼](ObjectiveHud.md).
- 5단계(DD-062): `InteractTutorialDone`/`MarkInteractTutorialDone()`를 더했다. 최초 상호작용 성공 전까지 F 안내 아래 튜토리얼 문구를 보이는 기준이며, 새 진행 상태(스테이지 재시작)로 초기화된다. 챕터 연결은 `Chapter0HudPresenter`(`IInteractionContext`)가 맡는다([상호작용 시스템](Interaction.md)).
- `GameSessionState.OpeningSeen`: 게임 실행마다 `RuntimeInitializeOnLoadMethod(SubsystemRegistration)`에서 false가 된다(도메인 리로드를 끈 Editor 재생 포함). 스테이지 재시작과 씬 이동 뒤에도 유지된다. 새 게임은 `StartNewGame()`으로 명시적으로 초기화한다.
- `Chapter0Director.RequestRestart()`
  1. 이미 재시작 중이면 false를 돌려주고 무시한다.
  2. 디렉터를 소유자로 입력을 제한한다.
  3. 한 프레임을 기다린다(2단계 화면 전환 연결 지점).
  4. 현재 씬 경로를 `StageSceneLoader.LoadSingle`로 다시 불러온다. Editor, PlayMode 테스트, Windows 빌드가 같은 경로를 쓴다(DD-042).
  5. 새 씬에서는 진행 상태가 새로 만들어지고, 플레이어는 원래 스폰과 방향에서 시작하며, 복구 상태와 게이트 소유자도 새로 시작한다. `OpeningSeen`은 유지한다.
  6. 로드를 시작하지 못하면(등록되지 않은 경로 등) 제한을 풀고 오류를 남기며 `RestartFailed` 이벤트를 보낸다. 영구 제한이 남지 않는다.
- 비활성화와 중복 방지
  - 디렉터가 비활성이면 `RequestRestart`는 false를 돌려주고 경고만 남긴다(제한을 걸지 않는다).
  - 로드 요청 전에 비활성화되면 대기 중인 재시작 코루틴을 멈추고 이 재시작의 제한만 푼다. 다른 시스템의 제한은 그대로다. 다시 켜도 재개되지 않는다.
  - 로드를 요청한 뒤(`IsLoadRequested`)에는 `LoadSceneAsync`를 취소할 수 없다. 비활성화돼도 취소했다고 보고하지 않고, 재시작 상태와 제한을 그대로 둔다. 따라서 다시 켜거나 다시 요청해도 두 번째 로드는 요청되지 않는다. 씬이 바뀌면 디렉터와 게이트가 함께 사라진다.
- 재시작과 낙하 복구가 겹치면 각자 자기 토큰으로 제한한다. 씬이 다시 로드되면서 복구 컴포넌트가 파괴되고, 진행 중이던 복구는 `OnDisable`에서 취소된다.

## 오프닝과 게임플레이 시작 (챕터 0 3단계)

중간발표용 임시 오프닝(DD-048)이다. 연출은 `Chapter0Opening`, 시작 모드·게임플레이 시작·시청 기록·재시작은 `Chapter0Director`가 맡는다(DD-051). 둘 다 초원 씬의 `GameFlow` 오브젝트에 있고 씬 빌더가 참조를 연결한다.

### 시작 모드

- 디렉터는 `[DefaultExecutionOrder(100)]`로 씬의 다른 컴포넌트(페이더 등)보다 늦게 `Awake`한다. `Awake`에서 `GameSessionState.OpeningSeen`이 false이고 `opening.Prepare()`가 성공하면 `Opening`, 아니면 `Direct`다(미시청인데 오프닝이 없거나 준비에 실패하면 경고).
- `Prepare()` 재진입(PR #16 교차 검수 R-1): 입력 제한(게이트 `BlockStarted`)과 락온 해제(`LockReleased`)는 처리기를 동기 호출한다. 오프닝은 `Block` 전에 입력 제한 소유 표시를 켜고 호출 뒤 실제 상태와 맞춘다. `Block`·`ReleaseLock` 뒤마다 상태·세대·활성 여부를 확인해, 처리기가 오프닝을 껐으면(Aborted) 암전·대사·소유권 획득 없이 false를 돌려준다. `Abort`가 이미 자기 소유권만 정리했다. 디렉터는 자기 `Prepare` 도중 `Idle` → `Aborted`가 된 경우 오프닝 경로에 남아 `Start`의 `Begin`이 실패하고, Aborted 계약대로 게임플레이 시작·시청 기록이 없다. 그 밖의 `Prepare` 거부(비활성 등)는 기존처럼 Direct다.
- `Opening`: `Prepare()`가 `Awake`에서 바로 입력 제한(오프닝 소유), `FallRecovery.Suspend`, 기존 락온 해제(`ReleaseLock(Blocked)`)를 얻고, 진행 중인 복구가 없으면 `ScreenFader.SetAlpha(1)`로 암전한다. 첫 렌더링 전에 화면이 검다(자동 테스트 A에서 URP `beginCameraRendering`으로 확인). 페이더가 아직 활성화되지 않아 암전이 거부되면 `Start`의 실행 루틴에서 한 번 더 시도한다(여전히 첫 렌더링 전).
- `Direct`: `Start` 다음 프레임에 게임플레이를 시작한다(씬의 다른 `Start` 초기화가 끝난 뒤). `enabled = false`는 컴포넌트의 코루틴을 멈추지 않으므로 `OnDisable`이 Direct 대기 코루틴을 직접 멈추고, 다시 켜지면 `OnEnable`이 새 대기를 시작한다(PR #16 교차 검수 R-2). 같은 프레임에 끄고 켜도 대기는 하나이고 `GameplayStarted`는 한 번이다.

### 오프닝 상태 전이 (`Chapter0OpeningState`)

`Idle` → `Prepared`(`Prepare`) → [`WaitingInitialRecovery`: 이미 진행 중인 복구가 끝날 때까지] → `Dialogue`(암전 확인 후 `DialogueRunner.Play(Cutscene)`) → [`WaitingRecovery`: 대사 중 외부 복구가 끝날 때까지] → `FadingIn`(`SnapBehind(player.FacingYaw)` 후 `FadeIn`) → `Completed`(결과 Completed 또는 Abnormal). 비활성화·파괴는 어느 실행 상태에서든 `Aborted`.

- 소유권: 입력 제한과 Suspend는 `Prepare`부터 `Completed`까지 오프닝이 가지며, 대사 실행기의 컷신 제한이 풀린 뒤에도 페이드 인이 끝날 때까지 유지한다. 해제는 `Resume` 다음 `Unblock` 순서이고 자기 소유권만 푼다. 마지막 Space를 누른 채면 기존 점프 누수 방지(게이트 `Released` → `JumpReleaseGuard`)로 점프하지 않는다.
- 페이드 핸들: 오프닝은 자기 암전 핸들(`Blackout`)과 페이드 인 핸들(`FadeInHandle`)만 다룬다. 페이드 인은 암전이 아직 현재 요청일 때만 시작하고, 정리할 때는 `ReleaseIfCurrent`로 자기 요청일 때만 화면을 푼다. 다른 소유자(낙하 복구 등)의 요청은 덮어쓰지 않는다.
- 대사 감시: 재생 시작 때 `GateToken`을 기록하고 매 프레임 실행기 파괴·비활성, 다른 재생으로 교체, 외부 복구 시작을 확인한다. 종료 이유가 Completed가 아니면 문제로 기록한다. 외부 복구가 시작되면 자기 대사만 `Interrupt`한다.

### 진행 중인 복구와의 충돌 (Q-067 A안, DD-050)

- 시작 때 복구가 진행 중이면(`FallRecovery.IsRecovering`, 컴포넌트가 꺼진 상태의 외부 요청 복구 포함) 입력 제한·Suspend만 얻고 대사와 암전을 미룬다. 복구가 끝나면 암전 후 정상 진행한다.
- 대사·페이드 중 외부 `RequestRecovery`(Suspend를 무시함)가 오면 대사를 멈추거나 페이드 인이 교체되고, 복구가 끝난 뒤 Abnormal로 끝낸다. 복구가 끝나기 전에는 게임플레이를 시작하지 않는다.

### 비정상 종료 (DD-054)

- Abnormal: 재생 거부, 실행기 비활성·파괴·중단, 다른 재생으로 교체, 암전 실패(페이더 비활성 등, 대사 없이 바로 종료), 페이드 인 취소(자기 화면을 `ReleaseIfCurrent`), 페이드 인 교체(복구가 있으면 끝날 때까지 대기), 외부 복구. 경고 로그(`LastIssue`)를 남기고 자기 소유권만 정리한 뒤 게임플레이를 시작한다. 시청 기록은 남기지 않는다.
- Aborted(`OnDisable`·`OnDestroy`): 실행 루틴을 멈추고, 자기 대사만 중단하고, 자기 핸들만 풀고, 소유권을 푼다. 콜백을 부르지 않으므로 게임플레이 시작·시청 기록이 없다. 다시 켜도 재개하지 않고 `Prepare`·`Begin`은 `Idle`·`Prepared`에서만 받는다.

### GameplayStarted 계약 (DD-052)

- `Chapter0Director.GameplayStarted`(`HasGameplayStarted`)는 디렉터마다 최대 한 번이다. 오프닝 결과가 Completed·Abnormal이거나 Direct 대기가 끝나 시작 조건이 갖춰지고, 디렉터가 활성이며, 재시작 중이 아니고, 로드 요청 전일 때만 발생한다. 조건이 안 맞으면 보류(`IsGameplayStartPending`)하고 재시작 실패·취소 뒤나 재활성화 때 처리한다.
- 구독자마다 예외를 격리해 `Debug.LogException`으로 남긴다. 구독자 안에서 디렉터를 끄거나 재시작을 요청해도 나머지 구독자는 이번 이벤트를 받는다.
- 4단계 목표 UI와 6단계 흰토끼가 이 이벤트를 시작 신호로 쓴다. `Start`에서 구독해도 놓치지 않는다.

### 재시작과 시청 기록 (DD-053, DD-055)

- `RequestRestart(Chapter0RestartSession)`: `Keep`(기존, Ctrl+F5), `NewGame`(Ctrl+Shift+F5), `MarkOpeningSeen`(Ctrl+Shift+F9). 세션 변경은 `LoadSingle`이 로드 요청을 실제로 접수한 직후에만 적용한다. 거부(중복·비활성)·실패·로드 전 취소는 세션을 바꾸지 않는다.
- 시청 기록은 Completed로 끝난 오프닝의 디렉터가 실제로 게임플레이를 시작하는 순간에만 남긴다. 완료와 같은 프레임(예: 게이트 `Released` 처리기)에 재시작이 요청되면 기록과 시작을 보류하고, 재시작이 성공하면 새 씬에서 오프닝을 다시 재생한다. 실패하거나 로드 전에 취소되면 보류한 완료를 처리해 기록하고 시작한다.
- 대사·페이드 인 중 재시작(Ctrl+F5)은 이전 씬의 오프닝이 Aborted로 정리되고 새 씬에서 처음부터 재생한다. 완료 후 재시작은 오프닝을 건너뛰고 진행 상태만 초기화한다.

### 테스트

- `Chapter0OpeningSceneTests`(PlayMode, 실제 초원 씬·실제 Input Actions·InputTestFixture): A 첫 렌더링 암전, B·C 19줄 실제 Space 진행·안내·자동 줄·페이드 중 입력 차단·마지막 Space 유지·점프·이동·시점, D 재시작·경쟁 조건·실패·취소·새 게임·Direct, E 다른 소유자·외부 복구, F 비정상 종료, G 생명주기·구독자, H 개발 키, I 씬 연결. 테스트마다 `StartNewGame`으로 시작하고 `GameSessionState.ResetForTests()`(internal)로 복원한다.
- `Chapter0OpeningControlledTests`(PlayMode, 통제된 구성): 시작 때 이미 진행 중인 복구(꺼진 컴포넌트 포함), 복구 대기 중 비활성화, 재생 거부, 암전 실패, 기존 락온 해제, `Prepare` 재진입(R1: `BlockStarted`·`LockReleased` 처리기가 오프닝을 끔, 다른 소유자의 제한·Suspend 보존, 실제 디렉터로 GameplayStarted·시청 기록 없음 확인). 테스트 전용 `Chapter0Opening.Configure`는 internal이다.
- `Chapter0OpeningSceneTests`의 `D_R2_*`: Direct 시작 프레임에 디렉터를 끔(다시 켬)·같은 프레임에 끄고 켬. 실행 순서 200의 테스트 도우미가 디렉터 `Start` 직후에 토글한다.
- 기존 초원 씬 테스트(`Chapter01MeadowSceneTests`, `Chapter0GameFlowSceneTests`, `Chapter0DialogueSceneTests`, `PlayerScaleComparisonTests`)는 로드 전에 `StartNewGame(); MarkOpeningSeen();`으로 Direct 시작을 명시한다.
- 씬 빌더 재실행 검증: 재생성한 씬과 커밋된 씬을 fileID를 뺀 객체 종류·이름·스크립트·값 단위로 비교해 같음을 확인했다(빌더는 실행마다 fileID를 새로 만들므로 줄 단위 diff는 생긴다). `Chapter0Opening`은 하나다.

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
- 겹침·바닥 조회 결과 버퍼(16·8개)가 가득 차면 일부 결과가 빠졌을 수 있다. 이때는 할당하는 전체 조회(`OverlapCapsule`·`RaycastAll`)로 다시 확인해 잘못된 "안전" 판정을 막는다. 드문 경우라 평소에는 할당이 없다.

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
8. `AfterTeleport` 연결 지점을 실행하고 `postRecoveryInputHold`(0.2초, 임시 Q-058)를 기다린다. 초원 씬에서는 2단계 `FallRecoveryFade`가 4·8에서 암전·복원(각 0.25초)을 하므로 0.2초는 복원이 끝난 뒤부터 센다([대사 시스템](Dialogue.md#낙하-복구-페이드-fallrecoveryfade)).
9. 복구 제한을 풀고 `RecoveryFinished` 이벤트를 보낸다.

**비활성화 중 취소**: `enabled = false`만으로는 코루틴이 멈추지 않으므로 `OnDisable`이 진행 중인 복구 루틴을 멈추고 세대 번호를 바꾼다. 이후 순간 이동, `RecoveryFinished`, `RecoveryCount` 증가는 일어나지 않는다. 이 복구가 건 제한만 풀고 다른 시스템의 제한은 그대로 둔다. 이미 끝난 순간 이동은 되돌리지 않는다. 다시 켜도 이전 루틴은 재개되지 않는다. 진행 중인 복구를 이렇게 취소하면 `RecoveryCancelled` 이벤트를 보낸다(2단계 추가, 페이드 어댑터가 화면을 되돌리는 데 쓴다). GameObject가 비활성이면 복구를 시작하지 않는다. 컴포넌트만 끈 상태에서 `Tick`이나 `RequestRecovery`를 직접 부르는 것은 테스트 경로로 그대로 동작한다.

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
| Ctrl+F9 | 진행 상태 예시 값 설정(재시작 초기화 확인용). 4단계부터 진행 상태 알림으로 화면에도 반영된다: 이동 튜토리얼이 사라지고 시험 목표 식별자가 3초 표시된다(코드 변경 없음) 5단계부터 최초 상호작용 튜토리얼도 완료로 표시한다. |
| Ctrl+Shift+F5 | 새 게임으로 재시작: 시청 기록을 지우고 오프닝을 다시 재생한다(3단계, DD-053) |
| Ctrl+Shift+F9 | 오프닝 시청 처리 후 재시작: 오프닝을 건너뛴다(3단계, DD-053) |
| Ctrl+F10 | 컷신 대사 샘플만 재생(5단계부터 Shift가 눌려 있으면 실행하지 않음) |
| Ctrl+Shift+F10 | 상호작용 검수 세트 생성(5단계, 다시 누르면 지우고 다시 만듦, 오프닝·입력 제한·낙하 복구·재시작 중 거부). 대상 배치는 [상호작용 시스템](Interaction.md#개발-검수-세트ctrlshiftf10) |

Shift가 눌려 있으면 Ctrl+F5·Ctrl+F9의 기존 동작은 실행하지 않는다. 기능 키가 모두 쓰이고 있어 같은 재시작 계열 F5와 세션·진행 상태 계열 F9에 Shift를 더했다(Alt는 OS·드라이버 단축키와 겹칠 수 있어 쓰지 않음). 오프닝 중에는 Ctrl+F6·F7(맵 밖 이동)과 Ctrl+F10·F11(샘플 대사, 오프닝 대사를 교체함)을 무시하고 진단 표시에 이유를 남기며, 이미 예약된 지연 샘플(Ctrl+F12)은 실행하지 않고 버린다. Ctrl+F5는 오프닝 중에도 동작한다. 진단 표시에 시작 모드, 오프닝 상태·결과·문제, GameplayStarted, 보류 여부가 추가됐다.

진단 표시에는 제한 상태와 소유자, 점프 억제 여부, `OpeningSeen`, 재시작 중 여부, 진행 상태, 안전 위치, 지상·공중 타이머, 발 높이, 중단 소유자 수, 복구 횟수·이유·대체 이유, 실패 상태, 마지막 동작이 나온다.

### 기술 부채

- 기존 `DevCursorLock`(Esc), `DevPerfBenchmark`, Dev 씬의 `DevTuningPresetSwitcher`·`DevLockOnTestControls`·`DevFallRespawn`은 Release 빌드에서도 동작한다. 데모 빌드 전에 정리할지 Q-061에서 정한다.
  - 추천(Q-061, 미결): `DevCursorLock`은 정식 게임 커서 관리 시스템을 구현하기 전까지 Release에서도 유지하고, 기존 개발 도구는 그 단계에서 정리한다.
- `InputFixtureActions`(테스트 전용)는 Input System 비공개 내부(`InputSystem.s_Manager`, `InputManager.actions`)에 리플렉션으로 접근한다. Input System을 업그레이드하면 깨질 수 있다. 깨지면 Assert가 "Input System internals changed"로 바로 알린다. 향후 `PlayerInputReader`가 액션 에셋을 주입받는 방식으로 바꾸면 없앨 수 있지만, 이번에는 런타임 구조를 바꾸지 않았다.
- (E, 4단계 발견) TMP 동적 폰트 테스트의 시작 씬 의존: Editor가 `Chapter0-1_Meadow`를 연 채 시작하면(직전 PlayMode 실행이나 씬 작업 뒤) 폰트 에셋이 메모리에서 atlas를 만들어 `FontAssets_AreDynamicMultiAtlas_ClearedOnBuild`가 실패한다. 3단계 씬으로도 재현되며 원인 오브젝트는 아직 특정하지 않았다. 전체 EditMode는 빈 씬에서 시작해 실행한다(`Library/LastSceneManagerSetup.txt`는 저장소 밖 로컬 캐시). 후속: 원인 오브젝트 특정 또는 테스트가 디스크의 에셋 내용을 읽도록 개선.
- SampleScene은 Build Settings index 1에 그대로 둔다. 데모 빌드 전에 참조 관계를 확인하고 별도 승인으로 제거를 검토한다(Q-062, 미결).

## 테스트

| 파일 | 내용 |
|---|---|
| `Tests/EditMode/GameFlowLogicTests.cs` | 소유자 목록, 게이트 이벤트·파괴된 소유자, 점프 누수 방지 시나리오, 진행·세션 상태, 복구 판정(1/30·1/60·1/144초와 0.1초 끊김), 반복 기록 |
| `Tests/PlayMode/GameplayInputGateTests.cs` | 실제 Player·카메라 프리팹과 가상 키보드·마우스(InputTestFixture, DD-041). 제한 중 입력, 점프 누수(실행 순서 -300/-75/100), 같은 프레임 늦은 제한(-300/-75/-45/100: 이동·점프·시점·시점 정리·휠), 자연 감속 측정, 공중 제한 중 착지. SetUp이 중간에 실패해도 Fixture와 Input System 전역 상태를 복원한다 |
| `Tests/PlayMode/FallRecoveryTests.cs` | 맵 하한, 정상 점프·낙하, 받쳐짐, 안전 위치 막힘→스폰, 모두 불가→실패, 다른 소유자 유지, 중단, 진행 상태 유지, 반복 복구, 순간 이동 전·후 대기 중 비활성화(취소·재개 없음·다른 소유자 유지) |
| `Tests/PlayMode/Chapter0GameFlowSceneTests.cs` | 실제 초원 씬: 빌더 배치, 재시작, 로드 실패, 로드 요청 전 비활성화 취소, 로드 요청 뒤 중복 로드 없음, 맵 밖 복구, 락온 대상 없는 가운데 버튼 시점 정리, 지면 높이 측정, Q-030 시작 위치 측정 |
| `Tests/PlayMode/FrameHook*.cs` | 지정 실행 순서로 한 번 동작하는 테스트 도우미 |

### 테스트 대기 시간 원칙

PlayMode 테스트의 `Time.captureDeltaTime`은 `Time.deltaTime`(논리 시간)만 고정한다. `Time.unscaledDeltaTime`, `ScreenFader`(unscaled), `AudioSource` 재생은 실제 시간으로 진행한다. 그래서 실제 프레임 속도가 바뀌면 고정 프레임 수만큼 지난 시점의 실제 경과 시간이 달라진다(2026-12-12, 약 250 fps 환경에서 테스트 4개 실패).

- 실시간 요소(페이드, 음성, 실시간 코루틴)가 끝나야 하는 대기는 고정 프레임 수 대신 **완료 상태**(`IsRecovering == false`, `HasFailed`, `IsPlaying == false` 등)를 기다린다.
- 대기 상한은 프레임 수나 논리 시간이 아니라 **실제 시간**(`Time.realtimeSinceStartup`)으로 둔다. 상한에 도달하면 복구·게이트 소유자·페이드·음성 상태를 메시지에 넣어 `Assert.Fail`한다.
- 논리 시간에 대한 단언(예: 음성 자동 줄이 논리 3초 이상)은 그대로 둔다. 실제 시간 하한 단언은 추가하지 않는다.
- 회전·이동량처럼 프레임 시간에 비례하는 입력을 검증할 때는 `captureDeltaTime`으로 프레임 시간을 고정하고, 이전 값을 `finally`에서 복원한다.
- 실제 프레임 속도 제한(`Application.targetFrameRate`)은 검증 조건을 바꾸는 진단 용도로만 쓰고, 테스트 통과를 위한 우회로 쓰지 않는다.
- 적용: `Chapter0GameFlowSceneTests.RealMap_FallOffMap_RecoversToSafeGround`(실제 시간 상한 6초·3초), `ScreenFadeTests.RecoveryFailure_ClearsScreen`(4초), `DialogueRunnerTests.VoicedAutoLine_EndsOneSecondAfterVoice`(8초), `PlayerCameraTests.Collision_PullInDampingComparison_NeverShowsBehindWall`(프레임 시간 1/60 고정).
- N-a(PR #16 교차 검수, 수정하지 않음, PR #15 후속 N-1과 같은 범주): `Chapter0OpeningSceneTests.BC_FullOpening_*`의 페이드 인 중 입력 차단 확인은 6프레임 동안 `FadingIn`이 유지된다고 단언한다. 페이드 인은 실제 시간 0.25초(Q-066 임시값)이므로 실제 프레임이 약 24 fps보다 느리면 6프레임 전에 페이드가 끝나 실패할 수 있다(런타임 결함 아님). 프레임 수·허용 오차는 바꾸지 않았고 N-1(느린 기기의 실제 시간 상한)과 함께 처리한다.
- 남은 위험(수정하지 않음): `ScreenFadeTests`의 `IsRecovering` 대기 3곳은 논리 3초 상한이지만, 그 시점에 남은 실시간 페이드가 없어 위험이 낮다. `Chapter0DialogueSceneTests` 오프닝 샘플은 논리 30초 상한이며 실제 음성이 연결되면 같은 문제가 생길 수 있다. 음성 자동 줄 테스트는 실제 프레임이 약 22 fps보다 느리면 논리 3초(180프레임)를 채우기 전에 실제 시간 상한 8초에 도달한다.

## 테스트 실행

### 일괄 실행(batch mode)의 한계

- `LockOnCameraTests`, `LockOnFramingTests`, `PlayerScaleComparisonTests`는 `WaitForEndOfFrame`을 쓴다. 일괄 실행에서는 이 yield가 호출되지 않아("not evoked in batchmode") 실행이 멈춘다. 이 테스트를 고치거나 허용 오차를 바꾸지 않았다. Editor(그래픽 장치가 있는 실행)로 돌린다.
- 일괄 실행에는 창 포커스가 없다. 가상 장치가 아닌 실제 마우스 장치로 입력하던 `LockOnTargetingTests.RealInputActions_MiddleButtonAndWheel_DriveLockOn`은 입력이 버려질 수 있었다. 2026-12-12 InputTestFixture 격리로 포커스 의존을 없앴다([락온 시스템 기술 부채 B](LockOnSystem.md#기술-부채-b-실제-입력-락온-테스트의-os-포커스-의존-2026-12-12)).
- `PlayerCameraTests`의 일부는 실제 프레임 시간(`Time.deltaTime`)을 써서 일괄 실행에서 결과가 실행마다 달라진다.
- `-testFilter`는 전방 탐색·대안(`|`) 정규식을 무시한다. 클래스 목록을 세미콜론으로 나열한다.

일괄 실행이 가능한 PlayMode 클래스(11개): `Chapter01MeadowSceneTests`, `Chapter0GameFlowSceneTests`, `FallRecoveryTests`, `GameplayInputGateTests`, `LockOnMovementTests`, `LockOnTargetingTests`, `PlayerCameraTests`, `PlayerMovementTests`, `PlayerStairsAndPresetTests`, `PlayerSteepSlopeAndHitchTests`, `PlayerWallLocomotionTests`.

```
unity test . --mode EditMode --filter "^AlicesLastHope\." -o <결과.xml>
unity test . --mode PlayMode --filter "AlicesLastHope.Tests.PlayMode.FallRecoveryTests;AlicesLastHope.Tests.PlayMode.GameplayInputGateTests;..." -o <결과.xml>
```

### Editor 실행(전체)

Editor를 닫은 상태에서 그래픽 장치가 있는 Editor로 전체를 돌린다(`-batchmode` 없이, 로그에 `BatchMode: 0`). Test Runner 창에서 전체 실행하는 것과 같은 테스트 집합이다.

```
"<Unity 6000.3.30f1>/Editor/Unity.exe" -projectPath <프로젝트> -runTests -testPlatform PlayMode -testFilter "^AlicesLastHope\." -testResults <결과.xml> -logFile <로그>
```

`AlicesLastHope.` 필터로 Input System 패키지 자체 테스트를 제외하고 프로젝트 테스트만 센다.

## Windows Development Build

```
unity build . --target StandaloneWindows64 --execute-method AlicesLastHope.Editor.WindowsDevBuild.BuildFromCommandLine -o "<저장소 밖 출력 폴더>" --log-file "<로그>" --no-tail
```

- CLI의 `-o`는 Unity에 `-buildOutput <폴더>`로 전달되고, `BuildFromCommandLine`은 `-buildOutput`만 읽는다. CLI에 `-buildOutput`을 직접 넘기면 인자 오류가 난다. Unity.exe를 직접 부를 때는 `-batchmode -quit -executeMethod ... -buildOutput <폴더>`를 쓴다.
- 빌드는 `ProjectSettings.asset`, `UnityConnectSettings.asset`, `Assets/Settings`의 URP 에셋 3개를 다시 쓴다. 빌드 전 상태를 복사해 두었다가 빌드 뒤 그 복사본으로 되돌린다(HEAD로 되돌리면 로컬 변경을 덮어쓸 수 있다). 빌드 결과물과 빌드 로그(인증 토큰이 들어 있다)는 커밋하지 않는다.
- 빌드와 커밋 대응: 폴더 이름에 커밋을 붙인다(예: `WindowsDevBuild_4f5c157`).
- 빌드 점검(7-3, `DevBuildSmoke`): Development Build를 `-alh-smoke` 인자로 실행하면 초원 → 거인의 방(실제 `RequestLoad`) → 측정 지점·쿠키·침수·티컵 탈출·완료 화면·Enter 새 게임을 자동으로 확인하고 `persistentDataPath/smoke`에 보고서와 캡처를 남긴 뒤 종료한다. 에디터·Release·인자 없는 실행에서는 아무것도 만들지 않는다. 단계는 개발용 상태 설정과 대상 직접 요청으로 옮기므로 실제 입력 완주를 대체하지 않는다. 결과는 [거인의 방 7-3](../Levels/Chapter0-2_GiantRoom.md#7-3-최종-통합-검증-2026-12-20-dd-085).

## Windows 발표용 출시 빌드 (중간발표, DD-129)

```
Unity.exe -batchmode -quit -projectPath <프로젝트> -buildTarget StandaloneWindows64 -buildWindows64Player "<저장소 밖 폴더>\AlicesLastHope.exe" -logFile "<로그>"
```

- Development Build·Script Debugging을 켜지 않는다. 씬은 Build Settings 목록 그대로이고, 개발 빌드처럼 CombatTest를 덧붙이지 않는다.
- 개발용 도구(`Dev*`)는 모두 `Debug.isDebugBuild`가 false면 키·표시·무적을 끈다. Pipeline 런타임은 빌드에 들어가지 않는다(빌드 로그에서 확인).
- 출력의 `*_BurstDebugInformation_DoNotShip` 폴더는 제출물에서 뺀다.
- 개발 빌드와 같이 빌드가 다시 쓰는 설정 파일 5개는 빌드 전에 복사해 두고 빌드 뒤 되돌린다.
- 제출물은 빌드 폴더(실행 방법·조작키 TXT 포함)와 그 ZIP이며 저장소 밖 `_Builds/Presentation`에 둔다. 빌드 결과물은 커밋하지 않는다.

## 검증 결과

### 중간발표 Windows 출시 빌드 최종 검수 (2026-12-21)

- 기준 main `33d84b8`(PR #27 병합, 흰토끼·마력숲 최종 대사 포함). Windows 64비트 출시 빌드 성공(오류 0, 약 20분 41초). 빌드 폴더 약 2.6GB, 제출용 ZIP 약 1.56GB.
- AI 확인: ZIP을 다른 폴더에 실제로 풀어 원본과 파일 191개 동일, 필수 파일(`UnityPlayer.dll`, `*_Data`, `MonoBleedingEdge`, `D3D12`) 포함, 풀어낸 EXE 실행 시 첫 씬 로드까지 `Player.log` 오류·예외 0건. 플레이 조작은 하지 않았다.
- 사용자 직접 플레이 검수 11/11 통과: 초원 → 거인의 방 → 마력숲 → 경기장 입구 → 완료 화면 → 새 게임까지 정상, 개발용 진단 화면·단축키 비활성 확인.
- 실행하지 않은 검사: 전체 자동 테스트 재실행(요청에 따라 생략), Unity가 설치되지 않은 다른 PC에서의 실행(미검증).

### 챕터 0 4단계 최종 검수와 병합 (2026-12-18)

- 양피지 정렬 수정 후(`541972a`) 사용자 최종 UI 검수 5항목 통과. 사용자가 기능 검수·독립 교차 검수 결과를 승인하고 PR #17 병합을 승인했다.
- 유지하는 비차단 항목: C4-3 재시작 실패·비율 테스트 확대(9단계), C4-4·Q-071 대사와 튜토리얼 겹침(7단계, 대사 중 숨김 정책은 승인 전 미도입), C4-5 `Configure` 접근 유지, 기술 부채 E(폰트 테스트 시작 씬 의존), Q-069·Q-070·Q-072·Q-073·Q-074, 최종 글꼴·UI 디자인.

### 챕터 0 4단계 최종 수정과 검증 (2026-12-18, 사용자 최종 UI 확인 전)

- 사용자 직접 플레이(`1e531a9`): 기능 항목 모두 통과. 독립 교차 검수(Claude 채팅): 병합 차단 결함 없음. UI 디자인은 최종 확인 대기([목표 안내 UI](ObjectiveHud.md#양피지-글자-정렬-최종-수정-2026-12-18)).
- 수정: 양피지 제목·안내 묶음을 20px 올려 가운데 정렬(`5a7bcbd`), 새 HUD 문구 글리프 테스트 추가(`e85e9ea`), 종료 마커 좌표 문서 정정. 런타임 로직은 바꾸지 않았다.
- 전체 EditMode 164/164(빈 씬 시작, 기술 부채 E 회피 조건). 집중 PlayMode(`Chapter0ObjectiveHudSceneTests`·`DialogueTextRenderTests`) 22/22. 전체 PlayMode(non-batch) 연속 2회 388/388, 388/388(신규 1).
- 빌더 2회 실행: 오류 0, GameHud.prefab 바이트 동일, 씬은 fileID만 다르고 내용 동일. 폰트 에셋 변경 없음.
- Windows Development Build(`e85e9ea`): 성공, 277MB, 새 폴더 `_Verification/Chapter0Step4/WindowsDevBuild_e85e9ea`(저장소 밖). 약 40초 실행, `Player.log` 45줄 오류·예외 0건. 빌드가 바꾼 설정 파일 5개는 백업으로 되돌렸고 보존 파일 14개 해시가 작업 전과 같다.

### 챕터 0 4단계 자동 검증 (2026-12-18, 사용자 직접 플레이 전)

- 브랜치 `feat/chapter0-step4-objective-tutorial`, 런타임·씬 최종 커밋 `647e608`(이후 문서만). 기준 main `3943c75`(EditMode 144, PlayMode 371).
- 전체 EditMode 164/164(신규 20). 전체 PlayMode(non-batch Editor) 연속 2회 387/387, 387/387(신규 16). 집중 테스트 `ObjectiveHudLogicTests` 20/20, `Chapter0ObjectiveHudSceneTests` 16/16, `Chapter0GameFlowSceneTests` 13/13.
- 첫 전체 실행에서 찾은 두 문제를 고쳤다. (1) `Restart_ReloadsScene_ResetsProgress_KeepsOpening_SpawnsAtStart`가 재시작 뒤 새 씬의 첫 목표 설정(DD-056)과 충돌해 2회 모두 실패 → 단언을 새 계약에 맞췄다. (2) HUD 문구를 에셋에 넣어 두면 Editor에서 씬을 열 때 폰트 에셋에 글리프가 생겼다 → 문구를 실행 중에 채우도록 바꿨다.
- 환경 의존 실패(기존, 기술 부채 E): Editor가 초원 씬을 연 채 시작하면 `DialogueAssetTests.FontAssets_AreDynamicMultiAtlas_ClearedOnBuild` 2건이 실패한다(atlas 2048). 3단계 씬·프리팹(HEAD)으로 바꿔도 같아서 4단계 변경과 무관하다. 빈 씬으로 시작한 전체 EditMode는 164/164.
- 빌더 재실행(배치): 오류 0, 컴포넌트 1개씩, 폰트·설정 파일 변경 없음.
- Windows Development Build(`647e608`): 성공, 277MB, 출력 `_Verification/Chapter0Step4/WindowsDevBuild_647e608`(저장소 밖). 약 40초 실행 후 종료, `Player.log` 오류·예외 0건(3단계와 같은 내용). 빌드가 자동으로 바꾼 URP·ProjectSettings 파일은 작업 전 백업으로 되돌렸고 보존 파일 14개 해시가 작업 전과 같다. 화면과 키 입력은 사용자 직접 플레이로 확인한다.

### 챕터 0 3단계 자동 검증 (2026-12-12, 사용자 직접 플레이 전)

- 브랜치 `feature/chapter0-step3-opening`, 런타임 최종 커밋 `da68369`(이후 테스트·문서만). 기준 main `105ac13`(EditMode 132, PlayMode 319).
- 전체 EditMode 144/144. 전체 PlayMode(non-batch Editor) 연속 2회 362/362, 362/362. 신규 PlayMode 43개(오프닝 씬 30, 통제된 구성 6, 대사 실행기 시작 예외 5, 비활성 페이더 복구 2), 신규 EditMode 12개.
- 기술 부채 A 회귀 테스트는 수정 전 0/5 실패, 수정 후 통과를 확인했다.
- 씬 빌더·오프닝 데이터 빌더 재실행: 컴파일 오류·경고 0, 데이터 변경 없음, 씬은 fileID 외 동일.
- Windows Development Build(`01ff420`): 성공, 276MB, 출력 `_Verification/Chapter0Step3/WindowsDevBuild_01ff420`(저장소 밖). 약 35초 실행 후 정상 종료, `Player.log` 오류·예외 0건. 화면과 키 입력은 사용자 직접 플레이로 확인한다.
- 테스트 실행 중 TMP가 Regular 폰트 에셋에 글꼴 기능 레코드(합자·자간)를 추가해 저장하는 부작용이 있다(글리프·아틀라스는 그대로). 실행 산출물이라 커밋하지 않고 되돌린다.

### 챕터 0 3단계 독립 교차 검수 반영 (2026-12-12, 사용자 직접 플레이 전)

PR #16을 ChatGPT와 일반 Claude가 독립 교차 검수했고, 지적 3건을 고쳤다(기획 결정·오프닝 데이터·표시 문장 변경 없음).

| ID | 원인 | 수정 | 수정 전 재현 |
|---|---|---|---|
| R-1 | `Prepare`가 `Block` 뒤에 `holdsGate`를 켜서, `BlockStarted` 처리기가 오프닝을 끄면 `Abort`가 제한을 풀지 못하고(누수) `Prepare`가 계속 진행해 중단된 오프닝을 암전했다. `LockReleased`도 같은 경로 | 호출 전 소유 표시 + 호출 뒤 상태 확인, 중단이면 false. 디렉터는 그 경우 Aborted 계약 유지 | 3/3 실패: 오프닝 제한 남음(`gate=[Chapter0Opening]`), 알파 1(암전 유지), 중단됐는데 `Prepare` true |
| R-2 | `OnDisable`이 코루틴을 멈추지 않고 참조만 지워, 꺼진 동안 Direct 대기가 계속 돌아 시작 조건을 켰다(주석도 틀림) | `StopCoroutine` 후 null, 주석 수정 | 끈 채 유지 1/1 실패(꺼진 동안 `pending=True`). 같은 프레임 끄고 켜기는 기존 중복 방지(`MarkReady`) 때문에 수정 전에도 통과 |
| R-3 | 정리 경로의 음성 정지·UI 숨김 예외가 이후 정리(토큰 해제 등)를 끊었다 | 각각 따로 격리·기록 | 4/4 실패: 예외가 기록 없이 밖으로 나감, 교체 때 새 `Play` false, `Shutdown`에서 UI 정리 미실행 |

- 런타임 최종 커밋 `f86cdd9`. 신규 PlayMode 테스트 9개(R1 3, R2 2, R3 4). 수정 후 9/9 통과.
- 관련 묶음(오프닝 씬·통제, 대사 실행기, 디렉터·게임 진행 씬, 대사 씬, 게이트, 락온 4종, 화면 페이드, 낙하 복구) 229/229.
- 전체 EditMode 144/144. 전체 PlayMode(non-batch Editor) 연속 2회 371/371, 371/371(기존 362 + 신규 9). 컴파일 오류·경고 0. 입력 시스템 전역 상태 복원 단언(`InputFixtureActions.IsRestored`)이 모든 TearDown에서 통과했다.
- Windows Development Build(`f86cdd9`): 성공, 274MB, 빌드 오류·경고 0(로그의 기존 Licensing 환경 메시지 1줄 제외). 출력 `_Verification/Chapter0Step3R/WindowsDevBuild_f86cdd9`(저장소 밖, 기존 `_01ff420`은 그대로 두고 쓰지 않는다). 약 40초 실행 후 직접 종료, `Player.log` 오류·예외·경고 0건. 빌드가 다시 쓴 설정 파일 5개는 빌드 전 백업으로 되돌렸다.
- 테스트 실행 중 TMP 폰트 에셋 기능 레코드 저장은 이번에도 발생해 매번 되돌렸다.

### 챕터 0 3단계 최종 검수와 병합 (2026-12-12)

- ChatGPT와 일반 Claude 최종 독립 재검수: 둘 다 병합 가능. R-1·R-2·R-3 해결과 회귀 검증 확인, 병합 차단 결함 없음.
- 사용자 직접 플레이(`WindowsDevBuild_f86cdd9`, 체크리스트 20항목): **20/20 통과**. 마지막 미확인 항목이던 오프닝 중 개발 키 보호도 정상.
- 사용자 승인으로 PR #16 병합(승인 HEAD `b63e6f3`, 런타임 최종 `f86cdd9`). 3단계 구현·검수 완료, 4단계는 설계 검토·구현 요청서 승인 후 착수.
- 유지하는 비차단 항목: N-1·N-a(저속 프레임 테스트 안정성), Q-068과 줄 진행 중 음성 처리 예외([대사 시스템 기술 부채 D](Dialogue.md#기술-부채-2단계-최종-검수)), 고주사율 카메라 감쇠 재검증(N-4), Licensing Client 환경 메시지, TMP 폰트 에셋 재저장, 임시 암전 오프닝의 정식 컷신 교체, 기존 미결 기획 질문.

### 사용자 직접 플레이 검수 (2026-12-11, PR #12 최종 승인)

빌드 `4f5c157`, PR head `8df2aaa`(이후 문서만 변경). 1단계는 구현·검수 완료로 기록한다.

| 구분 | 내용 |
|---|---|
| 사용자 직접 검수 통과 — Editor(초원) | 기본 이동·카메라, 입력 제한·해제, 중첩 제한, Space 누수 방지, 공중 제한·착지, 일반 낙하 복구, 장시간 자유 낙하 복구, 의도된 낙하 중 복구 중단·재개, 진행 상태·재시작, 실제 맵 정상 이동, 시작 위치(Q-030) |
| 사용자 직접 검수 통과 — Windows Development Build | 시작·초원 표시, WASD·달리기·점프·카메라, Ctrl+F1 진단 표시, Ctrl+F2 제한·해제, 해제 시 Space 누수 방지, Ctrl+F6 낙하 복구, Ctrl+F9 뒤 Ctrl+F5 재시작 |
| 사용자 직접 검수 통과 — 기존 Dev 씬 회귀 | PlayerMovementTest(이동·달리기, 점프·착지, 계단·경사), LockOnTest(가운데 버튼 락온·해제, 휠 전환, 락온 중 이동·카메라 추적) |
| 수동 검수 불가 | 달리는 중 입력 제한: Shift+W 중 Ctrl+F2가 인식되지 않았다. 원인 미확정(키보드 동시 입력 제한·단축키 충돌은 추정일 뿐). 개발 키는 바꾸지 않았다. 자동 테스트 측정(6m/s → 0.217초, 0.57m 정지)을 근거로 둔다 |
| 자동 테스트 통과 | 아래 "교차 검토 반영 후" 결과. 전체 PlayMode가 모든 실행에서 통과한 것은 아니다(3회 중 2회 268/268) |
| 기존 간헐 실패 | `RealInputActions_MiddleButtonAndWheel_DriveLockOn`: main에서도 같은 간헐 실패. 원인 미확정, 기술 부채 유지 |
| 추후 재검토 기술 부채 | 정지 시 오른발이 간헐적으로 떠 보임(Q-035에 추가, 최종 모델·애니메이션 때 재검토). 입력 제한 중 자연 감속(Q-053, 대사·컷씬 연결 때 재검토). Q-060(첫 컷씬 연결 전), Q-061(정식 커서·출시 빌드 정리 때), Q-062(데모 빌드 준비 때) |

임시 수치(Q-053~Q-059)와 Q-030 시작 위치는 기능 검수를 통과했을 뿐 최종 기획 수치나 기획 승인으로 확정하지 않았다.

### 교차 검토 반영 후 (2026-12-11, 커밋 4f5c157)

Editor 실행(`BatchMode: 0`) 결과다. 사용자 직접 플레이 검수 전이다.

- EditMode: 99/99 통과.
- PlayMode 전체(프로젝트 테스트 268개, 이번 신규 14개 포함)

| 실행 | 결과 | 실패 |
|---|---|---|
| 전체 1 | 266/268 | `FallRecoveryTests.DisabledWhileWaitingBeforeTeleport_*`(신규 테스트의 카운터가 이전 테스트에서 이어짐, 테스트 결함. 테스트마다 초기화하게 고쳤다), `RealInputActions_MiddleButtonAndWheel_DriveLockOn` |
| 전체 2 | 268/268 | 없음 |
| 전체 3 | 268/268 | 없음 |
| `LockOnTargetingTests`+`FallRecoveryTests` 단독 ×3 | 35/35 ×3 | 없음 |
| `GameplayInputGateTests`+`LockOnTargetingTests` | 50/50 | 없음 |
| 락온 4개 클래스 | 77/77 | 없음 |

- 이전 일괄 실행 실패 3개
  - `RealInputActions_MiddleButtonAndWheel_DriveLockOn`: Editor 전체 3회 중 1회 실패, 단독·조합 5회 모두 통과. main(a5badde)에서도 전체 3회 중 1회 같은 메시지로 실패했다. 이번 변경과 무관한 기존 간헐 실패다. 원인(포커스 또는 실제 장치 입력 타이밍)은 확정하지 못했다.
  - `PlayerCameraTests.Stairs_CameraAndVisualHeightChangeSmoothly`, `Collision_PullInDampingComparison_NeverShowsBehindWall(0.05f)`: Editor 전체 3회 모두 통과. 일괄 실행에서만 실패한다.
- 일괄 실행에서 못 돌린 3개 클래스: `LockOnCameraTests` 18/18, `LockOnFramingTests` 11/11, `PlayerScaleComparisonTests` 2/2. Editor 전체 3회 모두 통과.
- main(a5badde) 비교: 저장소 밖 임시 worktree(분리 HEAD)에서 Editor 전체 3회. 213/214, 214/214, 214/214. 유일한 실패는 위 `RealInputActions`다. 비교 뒤 worktree를 지웠다.
- 같은 프레임 늦은 제한: 리더 뒤 값 비우기를 뺀 상태로 돌리면 신규 테스트 8개 중 5개가 실패한다(시점 30도 적용, 시점 정리 실행). 넣은 상태에서는 모두 통과한다.
- SetUp 실패 주입(커밋하지 않음): `GameplayInputGateTests` SetUp의 Fixture 단계와 월드 단계에서 번갈아 예외를 던지고 뒤이어 `LockOnMovementTests`, `LockOnTargetingTests`, `PlayerMovementTests`를 돌렸다. 주입한 28개만 SetUp 실패였고, 뒤 클래스는 79/80 통과했다(실패 1개는 위 기존 간헐 실패 `RealInputActions`). "Project-wide input actions are not assigned" 오류는 0건이었다.
- Windows Development Build(4f5c157): 성공, 264MB, 오류·경고 0, 42초. 출력은 저장소 밖 `_Verification/Chapter0Step1/WindowsDevBuild_4f5c157`. 실행하면 초원 씬이 그려지고 플레이어가 보인다(창 캡처로 확인). `Player.log`에 오류·예외 0건. 키 입력(이동, 카메라, Ctrl 개발 키, 제한·해제, Space, 복구, 재시작)은 자동화하지 못해 사용자 플레이 검수로 남긴다.

### 1단계 최초 구현 (556db4a)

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

## 숲 진입·토끼굴 진입 (6단계, DD-068~DD-071)

### 숲 진입 대사 (`Chapter0ForestEntryTrigger`, `GameFlow`)

- 참조: 디렉터, 플레이어 루트, `Forest_DarkVolume`(같은 GameObject의 Collider를 Awake·Configure에서 모음), `DialogueRunner`, `Chapter0_Forest`(C0-FOREST), `Chapter0RabbitHoleEntry`. 값: `entryDistanceOffset` 0(Q-082), `retryDelaySeconds` 1.
- Update(기본 실행 순서) 확인 순서: ① `ForestLineDone`이면 아무것도 하지 않음(거리도 재지 않음) → ② 최근접 거리 갱신(진단) → ③ 디렉터 활성·`HasGameplayStarted`, 재시작·로드 요청 아님, 게이트 제한 없음, 토끼굴 연출 실행 중 아님(`IsRunning`: Idle·Aborted만 허용) → ④ 대사 재생 중이면 대기 → ⑤ 재시도 대기 → ⑥ 거리 ≤ blendDistance + offset이면 `Play(forest, Gameplay)`.
- 기록: Play true 또는 Play 안에서 종료 콜백이 오면 즉시 `MarkForestLineDone`. 거부면 기록 없이 1초 뒤 재시도(경고 1회).
- 요청서의 "토끼굴 연출이 Idle" 조건은 `!IsRunning`으로 구현했다. Aborted(비활성화·파괴로 중단된 연출)는 소유권을 이미 모두 풀었으므로 숲 대사를 막지 않는다.
- 같은 프레임 F 수락: `PlayerInteractor`(−90)가 먼저 실행돼 토끼굴 연출이 게이트를 잡으므로 숲 트리거는 시작하지 않는다. 숲 대사 중 F 수락은 그 대사를 즉시 Interrupt한다(DD-037).

### 토끼굴 진입 연출 (`Chapter0RabbitHoleEntry`, `GameFlow`)

상태: `Idle` → (F 수락) `Dialogue` 또는 수락 때 진행 중인 복구가 있으면 `WaitingInitialRecovery` → `Dialogue` → `WaitingBlackout` → `Holding` → `TransitionPending` → (씬 언로드로 `Aborted`). 비정상이면 어느 단계에서든 `Restoring` → `Idle`(Result `Abnormal`). 비활성화·파괴는 `Aborted`(다시 켜지면 `Idle`). 결과: `None`, `TransitionRequested`, `Abnormal`, `Aborted`.

이벤트 순서(실제 코드):

1. **F 수락(동기, `Interactable.RequestHandler = TryBegin`)**: 검사(Idle, 활성, 디렉터 활성·게임플레이 시작·재시작/로드 아님, 실행기·시퀀스·페이더·게이트 있음; `RabbitHoleEntered` 값으로는 거절하지 않음) → 세대 +1, `Dialogue`, 대상 끔 → `FallRecovery.Suspend(this)` → `GameplayInputGate.Block(this)` → 재검사 → 락온 해제 → 재검사 → 게임플레이 대사 재생 중이면 `Interrupt` → 재검사 → 코루틴 시작 → true. 이어서 `Interactable`이 성공 이벤트를 보내고 `PlayerInteractor`가 최초 상호작용 튜토리얼을 완료한다. 예외는 자기 소유권을 되돌리고 false(밖으로 던지지 않음).
2. **다음 프레임**: 진행 중인 복구가 있으면 끝날 때까지 대기(복구 화면 보존).
3. `LineStarted` 구독 → `Play(C0-RABBITHOLE, Cutscene)`. 성공이고 아직 끝나지 않았으며 그 시퀀스가 현재 컷신이면 `GateToken`을 자기 재생 식별자로 저장.
4. **RH-02 시작**: 자기 재생·현재 세대·시퀀스·인덱스·줄 ID가 맞으면 한 번만 `FadeOut(1.0초)`(D-3). 매 프레임 `LineIndex`로 놓친 시작을 보조 확인한다. 외부 복구가 화면을 맡고 있으면 덮어쓰지 않는다.
5. 대사 종료 이유가 Completed가 아니거나 RH-02 암전이 시작되지 않았으면 비정상.
6. `WaitingBlackout`: 자기 암전 완료 대기(Completed이고 여전히 현재 요청, 페이더 활성이어야 함).
7. `Holding`: unscaled 3.0초. 대사 정상 종료와 암전 완료가 모두 끝난 뒤부터 센다. 매 프레임 암전 유지·복구 없음 확인.
8. `TransitionPending`: `director.RequestRabbitHoleTransition()`. false면 복원. true면 `Result = TransitionRequested`, 매 프레임 재시작·로드 중인지 확인하고, `IsLoadRequested`를 처음 본 프레임에 `MarkRabbitHoleEntered()` 한 번. 로드 전에 재시작이 끝나면(실패·취소) 복원. 게이트·복구 중지·암전은 씬이 바뀔 때까지 유지한다.
9. 씬 언로드: `OnDisable`·`OnDestroy` → Abort가 조용히 정리.

소유권:

| 자원 | 획득 | 정상 진행 중 | 비정상 복원(Restoring) | 중단(Abort) |
| --- | --- | --- | --- | --- |
| 입력 제한(`GameplayInputGate`, 소유자 = 연출) | 수락 즉시 | 씬 전환까지 유지 | 마지막 외부 호출로 `Unblock(this)` | `Unblock(this)` |
| 자동 복구 중지(`FallRecovery.Suspend`) | 수락 즉시 | 유지 | `Resume(this)`(입력 해제 직전) | `Resume(this)` |
| 컷신 대사(자기 `GateToken`) | 다음 프레임 Play | 끝까지 재생 | 아직 자기 재생이면 `Interrupt` | 자기 재생이면 `Interrupt`(콜백은 세대로 무시) |
| 암전(`Blackout` 핸들) | RH-02 시작 | 전환까지 유지 | 아직 현재 요청이면 `ReleaseIfCurrent(fadeInSeconds)` | `ReleaseIfCurrent(0)` |
| 복원 페이드(`RestoreHandle`) | 복원 중 | — | 완료 대기, 취소인데 현재면 즉시 투명 | `ReleaseIfCurrent(0)` |
| 토끼굴 대상 활성 | 처리기 등록 뒤 Idle에서 켬 | 수락 때 끔 | 같은 씬에서 유효하면 다시 켬(재시도) | 끔(처리기도 해제) |
| 진행 기록 `RabbitHoleEntered` | 실제 로드 요청을 본 시점 1회 | — | 바꾸지 않음 | 바꾸지 않음 |

다른 소유자의 입력 제한·복구 중지·대사·페이드는 해제하지 않는다. 비정상 복원·중단 뒤 같은 씬이면 새 F 요청으로 다시 시도할 수 있다(게이트 해제 가드로 누르고 있던 F는 무시).

### 7단계 연결 지점 (`Chapter0Director.RequestRabbitHoleTransition`, DD-071)

현재(6단계 임시 D-1): 이미 재시작 중이거나 로드를 요청했으면 true, 그 밖에는 `RequestRestart(Keep)` 결과. 7단계에서는 이 메서드 안을 거인의 방 로드로 바꾼다. 연출이 기대하는 계약은 그대로다: true = 스테이지를 떠나는 중이며 곧 `IsRestarting` 또는 `IsLoadRequested`가 참이다(로드 요청 시점에 진입 기록), false = 거절(연출이 화면·입력을 복원하고 재시도 허용). 로드 전에 떠나는 상태가 풀리면 연출은 실패로 보고 복원한다.

### 개발 도구 (`DevChapter0Tools`, 새 키 없음)

- 오프닝 보호(Ctrl+F6·F7 맵 밖 낙하, Ctrl+F10·F11 샘플 대사 무시, 대기 중인 지연 샘플 취소)를 토끼굴 연출 실행 중에도 같게 적용한다(진단 표시에 "rabbit hole sequence running"). 재시작 키(Ctrl+F5, Ctrl+Shift+F5, Ctrl+Shift+F9)는 허용한다.
- Ctrl+F1 진단 표시에 숲(거리/경계/완료/시도/문제)과 토끼굴(상태/결과/문제) 두 줄을 추가했다.

### 6단계 사용자 검수(2026-12-19, DD-073)

- 사용자 직접 플레이 검수 18/18 통과(2026-12-19, 에디터와 Windows Development Build 모두, 빌드에서 토끼굴 진입 → 암전 → 초원 재시작 확인).
- 말줄임표 표기와 현재 연출(RH-02 시작 1.0초 페이드, 대사·페이드 완료 뒤 3.0초 암전, 강제 회전 없음)을 유지한다. 토끼굴 범위(반지름 3m, 높이 0.5/2.5)는 검수로 채택했다(Q-033).
- 후속: ESC 일시정지 메뉴와 게임 종료 기능은 최종 통합 단계에서 구현한다(Q-047).

## 거인의 방 진행·퍼즐·탈출 (7-2, DD-077~DD-083)

### 구조

| 구성 요소 | 역할 |
| --- | --- |
| `GiantRoomProgress` | 진행 플래그(두 문, 구역 대사, 탁자 분기, 자, 튜토리얼, 다리, 절망, 쿠키, 침수, 티스푼, 탈출). Mark는 멱등이고 바뀔 때만 `Changed`. `DeriveObjective()`로 목표 계산, `ToViewState()`로 맵 표시 상태 |
| `GiantRoomFlow` | 상호작용 조건(`Can*`)에 따라 대상 켜기·끄기, 구역 판정(`Wants*` + `ClosestPoint`, 자유 조작일 때만, 한 프레임 한 구역), 확정 메서드(`Commit*`), 대본 작성, 침수 안전, 개발용 단계 이동 |
| `GiantRoomView` | 진행 → 맵 표시(침수·다리·초기 경로 벽·자/쿠키/티스푼 숨김), 멱등 |
| `StageCutsceneRunner` | 대본 단계 실행(대사·암전·유지·페이드 인·확정·알림·순간이동·카메라·사용자 단계)과 소유권 계약 |
| `StageNoticeView` | 알림(중앙 상단)·안내(중앙 오른쪽) 칸, 소유자별, 컷신 대사·암전 중에는 숨김 |
| `StageCompletionView` | 흰 화면(티컵 끝)·임시 완료 화면·"불러오는 중…" |

### 연출 실행기 계약 (`StageCutsceneRunner`)

- 시작 거부: 이미 실행 중, 비활성, 게임플레이 전, 떠나는 중, 낙하 복구 중, 인벤토리 열림, 참조 없음.
- 수락 순서: 새 소유 토큰 → 낙하 복구 일시정지 → 입력 제한 → 락온 해제 → 게임플레이 대사 중단. 수락 중 다른 소유자로 바뀌면 되돌린다.
- 실패 판정(매 단계): 낙하 복구 시작, 디렉터 재시작·로드(대본이 `ExpectsStageLeave`를 켠 경우 제외), 단계 문제, 자기 암전이 다른 페이드로 대체.
- 확정(Commit) 전 실패: 실행한 단계만 되돌린다(등록한 되돌리기, 자기 대사 중단, 자기 암전 페이드 인). 확정 뒤 실패: `AfterCommitFailure`로 확정 상태를 다시 적용하고 화면·입력만 복원한다.
- 끝: 상태 정리 → `Finished(result)` → 복구 재개 → 입력 제한 해제(마지막). 비활성·파괴 시 중단(Aborted).

### 대본 요약

| 대본 | 단계 |
| --- | --- |
| 큰 문·작은 문 | 대사(컷신) → 확정. 두 문이 모두 끝나면 게임플레이 대사 3줄 |
| 자 | 확정(인벤토리 해제·추가·자 숨김) → 알림 3초 → 인벤토리 튜토리얼(I 안내 → 열림 → 정보 안내 3초 → 닫기 안내 → 닫힘) |
| 다리 | 암전 0.5초 → 확정(자 삭제) → "읏챠!" → 페이드 인 → 게임플레이 대사 |
| 절망 | 대사 → 암전 시작(기다리지 않음)과 "어떡해…" → 3초 유지 → 확정 → 페이드 인 → 대사 |
| 쿠키 | 먹는 모션 자리 → 확정 → 대사(U-4) |
| 물약·침수 | 마시는 모션 자리 → 대사 2개 → 암전 → 확정(침수·안전 처리) → 3초 유지 → 페이드 인 → 대사 → 카메라 대문 쪽 → 대사 |
| 티스푼 | 대사 → 확정 → "무기: 티스푼을 획득하였습니다." |
| 티컵 | 대사 → 자동 이동(짧은 컷, 경유점, 끝에서 흰 화면) → 대사(마지막 SPACE) → 암전 → 확정(탈출) → 완료 화면 → Enter 새 게임 |

### 스테이지 로드 (DD-081)

`StageSceneLoader.LoadSingle`이 로드 동안 `backgroundLoadingPriority`를 High로 올리고 `completed`에서 원래 값으로 되돌린다. 1초가 넘으면 `StageLoadingIndicator`("불러오는 중…")가 오른쪽 아래에 뜨고 로드가 끝나면 사라진다. 토끼굴 3초 암전과 병행 사전 로드는 보류(Q-094).

### 개발 도구 (DD-083)

Ctrl+Shift+U/G/H/B/N/M/P/Y/X 단계 이동, Z 같은 세션 재시작, Q 진단 표시. 진행은 `DevAdvanceTo`(같은 확정 메서드)로만 앞당긴다. 자동 테스트는 앞 단계 준비에만 이것을 쓰고, 검증 대상 상호작용은 가상 키보드 F/Tab/ESC/Enter/SPACE로 한다.

## Step 9 전투 연결 (2026-12-21)

- `GameSessionState.CombatUnlocked`/`UnlockCombat()`: 스토리 전투 해금 플래그(마력숲 첫 조우에서 호출 예정, Q-111). 실행 시·`StartNewGame`에서 false. 씬에 `CombatScenePolicy`가 없으면 true여도 전투가 열리지 않는다(초원·거인의 방).
- 게이트: 사망은 `PlayerCombat` 자신을 소유자로 제한하고 사망 중 매 프레임 다시 확인한다. 다른 소유자(대사·컷씬·낙하 복구 등)의 해제로 풀리지 않는다. 전투 행동은 게이트 제한이 시작되면 즉시 취소되고, 제한을 지나 누르고 있던 공격·회피 키는 다시 눌러야 한다(점프 누수 방지와 같은 규칙).
- 사망 재시작(D-5 임시): 쓰러짐 4.3초 + 1초 뒤 한 번, 씬의 `IDeathRestartHandler`가 있으면 그것(CombatTest는 같은 씬 리셋), 없으면 `StageSceneLoader.LoadSingle(현재 씬)`. 실패하면 사망 상태와 제한을 유지하고 오류를 남긴다. `Chapter0Director.RequestRestart`와는 별개 경로다(초원·거인의 방에서는 전투가 열리지 않아 쓰이지 않음, 실제 연결은 Q-110).
- 낙하 복구·순간 이동은 진행 중 전투 행동(사망 제외)을 정리하고 HP를 유지한다. 컷씬 직접 제어(`ManualSimulation`)·CharacterController 끔도 행동을 취소한다.

## 마력숲 진행 (Step 11, DD-110~DD-117)

- 거인의 방 탈출 확정 → 인벤토리 전체를 세션으로 복사(`GameSessionState.SaveInventory(InventoryModel)`, Step 15) → `RequestLoad(Chapter1-1_MagicForest)`. 거절·실패가 확인된 뒤에만 기존 임시 완료 화면으로 대체(D10).
- `Chapter0IntroPolicy.StageFlow`: 디렉터 도입 연출 없이 바로 게임플레이 시작, 도착 연출은 `ForestFlow`가 세션 기록(`ForestArrivalSeen`)으로 맡는다.
- 세션 기록 추가: `CarriedItemIds`·`InventoryUnlocked`, `ForestArrivalSeen`·`ForestNpcMet`·`CombatTutorialShown`·`ForestCheckpoint`·`ForestClearedEncounters`·조우 대사 기록·`ForestRewardClaimed`·`HeartPotionCount`·`ForestCompleted`. `StartNewGame`·실행 초기화가 모두 지운다(D12).
- `StageCutsceneRunner`: 컷씬 동안 `EnemyActivity.Suspend`·`PlayerHealth.SuppressDamage`(완료·롤백·중단 모든 경로 해제), 플레이어 사망 중 새 컷씬 거절("player is dead").
- `StageCompletionView.ShowCompletion(title, body, prompt)`: 스테이지별 완료 문구(경기장 '프로토타입 완료', 마력숲은 불러오기 실패 안내). 기존 무인자 호출은 거인의 방 문구 그대로.
- Step 15: `GameSessionState.Inventory`가 수량·퀵슬롯·크로노·드롭 기록의 원본이다. `CarriedItemIds`·`InventoryUnlocked`·`HeartPotionCount`는 이 값을 읽는다. `CursorClaim`은 `EscapeKeyClaim`과 같은 방식의 커서 소유 표시다([인벤토리](Inventory.md)).
- 자세한 흐름·배치·대사 교정은 [마력숲](../Levels/Chapter1_MagicForest.md).

## 경기장 연결 (Step 19-2, DD-186~DD-189)

- 마력숲 입구 대사 → 마력숲 완료 확정 → `RequestLoad(Chapter1-2_Arena)`(세션 유지). 실패하면 한 번 자동 재시도하고, 그 뒤에는 Enter 재시도를 기다린다.
- 완료 확정 뒤 숲에 남으면 입구 구역에서 대사 없이 불러오기만 다시 한다.
- `ArenaFlow`가 도착 연출, 사망 재시작, 임시 완료를 맡는다. 세션 기록 `ArenaEntered`는 사망 뒤 재시작 위치에만 쓴다. `ForestCompleted`의 뜻은 그대로다.
- 자세한 내용은 [경기장](../Levels/Chapter1-2_Arena.md).

## 타이틀과 일시 정지 (Step 18-2, DD-176·DD-177)

- Build Settings 순서는 `Title`, 초원, `SampleScene`, 거인의 방, 마력숲이다. 런타임은 번호가 아니라 경로로 씬을 불러온다.
- 새 게임: `OfficialTitleScreen` → `StageSceneLoader.LoadSingle(초원)` → 로드가 시작되면 `GameSessionState.StartNewGame()`. 타이틀에는 `Chapter0Director`가 없다.
- 타이틀 복귀: `OfficialPauseMenu` → `Chapter0Director.RequestLoad(Title)`. 세션은 이때 지우지 않고 다음 새 게임에서 초기화한다.
- 멈춘 동안(`GamePause.IsPaused`) `PlayerInputReader`, `PlayerCombat`, `PlayerInteractor`, `PlayerItemUse`, `Chapter0HudPresenter`는 입력을 버린다.
- 화면과 조작은 [정식 UI](OfficialUi.md#일시-정지-메뉴)에 있다.
