# 공통 대사 시스템과 대화 UI (챕터 0 2단계)

[챕터 0 초원 콘텐츠 개발 계획](../Plans/Chapter0_Meadow_Content_Plan.md)의 2단계다. 대사 데이터, 재생 상태 기계, 대사 진행 입력, 컷신·게임플레이 실행 방식, 임시 HUD(대화창·화면 페이드), 한국어 폰트, 낙하 복구 페이드를 다룬다.
1단계 기반(입력 제한, 점프 누수 방지, 낙하 복구)은 [게임 진행 기반 시스템](GameFlow.md)에 있다.

실제 오프닝 시퀀스, 흰토끼, 목표 UI(T), 이동 튜토리얼, F 상호작용, 숲 트리거, 토끼굴 연출은 이번 단계에 없다(3단계 이후). 지금은 개발 샘플(Ctrl+F10/F11)로만 재생한다.

## 구성 요소

| 구성 요소 | 종류 | 위치 | 역할 |
|---|---|---|---|
| `DialogueLine` | 직렬화 클래스 | `Scripts/Runtime/Dialogue/` | 줄 ID, 화자 표시 이름, 원문, 표시 문장, Manual/Auto, 음성 클립, SPACE 안내 여부, 연출 메모 |
| `DialogueSequence` | ScriptableObject | 같은 곳 | 줄 목록, 기본 재생 방식, 개발 전용 표시, 검증 |
| `DialogueTuning` | ScriptableObject | `Data/Dialogue/DialogueTuning.asset` | Typewriter 속도, 음성 없는 자동 줄 시간, 음성 뒤 1초 |
| `DialogueText` | 정적 클래스 | 같은 곳 | Typewriter 글자 수(유니코드 코드 포인트) |
| `DialoguePlayback` | 순수 C# | 같은 곳 | 재생 상태 기계. Unity 실행 환경에 의존하지 않는다 |
| `DialogueRunner` | MonoBehaviour, 실행 순서 0 | 초원 씬 `Dialogue` 오브젝트(+ `AudioSource`) | 입력·시간·입력 제한·음성·표시 연결, 공개 API와 이벤트 |
| `GameHud` | MonoBehaviour | `Prefabs/UI/GameHud.prefab` | 공통 HUD 캔버스, `UiFontSet` 적용 |
| `DialogueView` | MonoBehaviour | GameHud 자식 | 대사 표시 전용(진행 결정 없음) |
| `ScreenFader` | MonoBehaviour | GameHud 자식 | 화면 암전·복원 |
| `FadeTuning` | ScriptableObject | `Data/UI/FadeTuning.asset` | 페이드 시간(임시 0.25초) |
| `UiFontSet`, `UiTextRole` | ScriptableObject, MonoBehaviour | `UI/Fonts/UiFontSet.asset` | 본문·제목 폰트 한 곳 관리 |
| `FallRecoveryFade` | MonoBehaviour | 초원 씬 `GameFlow` 오브젝트 | 낙하 복구에 페이드를 끼우는 `IFallRecoveryTransition` 어댑터 |
| `DialogueUiBuilder` | Editor | `Scripts/Editor/` | 폰트 에셋·UiFontSet·수치 에셋·GameHud 프리팹·개발 샘플 생성(다시 실행해도 GUID 유지) |

경로는 `Assets/_Game/` 기준이다. 배치는 `Chapter01SceneBuilder`가 한다(아트 원본 씬은 바꾸지 않음).

## 데이터

- `originalText`는 기획 원문 표(Chapter0_Spec 3.1)의 원문 칸을 그대로 둔다(화자 접두, 지문, `(SPACE)`/`(자동)` 표기, 오타 포함). 화면에는 `displayText`만 쓴다.
- 원문을 표시 문장으로 나누는 규칙은 미확정이다(Q-063). 개발 샘플만 임시 규칙(화자 접두·지문 괄호·진행 표기 제거, 오타·`???`·문장부호 유지)으로 만들었다.
- 시퀀스 검증(`DialogueSequence.Validate`)은 입력 제한·음성을 시작하기 전에 한다. 빈 시퀀스, null 줄, 빈 표시 문장, 중복 ID, 지원하지 않는 진행 방식·재생 방식, 게임플레이 방식의 수동 줄을 거부한다.
- 게임플레이 방식에서 수동 줄을 거부하는 것은 같은 Space가 점프와 대사 진행을 함께 일으키지 않게 하는 임시 기술 규칙이다(Q-065). 기획 규칙이 아니다.

### 수치 (`DialogueTuning`, T-03·Q-040)

| 항목 | 값 | 성격 |
|---|---|---|
| Typewriter 속도 | 초당 30자(공백·문장부호 포함) | 임시 |
| 음성 없는 자동 줄 대기 | 문장 완성 후 clamp(1.0 + 글자 수 × 0.05, 1.5, 4.0)초 | 임시 |
| 음성 있는 자동 줄 | max(문장 완성, 음성 종료) + 1.0초 | **1초는 기획 확정 규칙(DD-035)** |

검증: 속도 > 0, 음수 없음, 최소 ≤ 최대. 잘못된 값이면 `Play`를 거부한다.
페이드 시간은 대사 수치와 분리해 `FadeTuning`에 둔다. 페이드는 대사가 아니라 낙하 복구·오프닝·스테이지 전환이 함께 쓰는 화면 전환이라서다(Q-066).

## 재생 상태 기계 (`DialoguePlayback`)

상태: `Idle` → `Typing` → `WaitingAdvance`(수동) 또는 `WaitingAuto`(자동) → 다음 줄 `Typing` … → `Ended`(완료·중단). `Ended`는 다음 `Start`까지 유지한다.

### 한 프레임(`Tick`) 처리 순서

1. 진행 입력이 있으면 먼저 현재 줄에 적용한다. 수동 `Typing` → 문장 완성, 수동 `WaitingAdvance` → 다음 줄. 자동 줄에서는 무시한다. 한 번의 입력은 둘 중 하나만 일으킨다.
2. 입력으로 줄이 바뀌면 그 프레임에는 새 줄의 시간을 흘리지 않는다.
3. 입력이 쓰이지 않았으면 시간을 흘린다. 한 프레임에 줄 전환은 최대 한 번이고, 줄이 끝나고 남은 시간은 버린다. 그래서 긴 프레임(로딩 멈춤 등)에도 줄을 건너뛰지 않는다.
4. 문장이 완성된 프레임에는 줄을 끝내지 않는다(완성된 문장이 최소 한 프레임 보인다).

Typewriter 표시 글자 수 = floor(경과 시간 × 30). 누적 시간 기준이라 프레임률과 무관하다.

### 글자 수와 유니코드 범위

- TextMeshPro `maxVisibleCharacters`와 같은 단위인 유니코드 코드 포인트로 센다. 서로게이트 쌍(이모지 등)은 한 글자, 공백·문장부호·줄바꿈은 각각 한 글자다.
- 한글 완성형, 호환 자모(ㄴ, ㅜ, ㅏ), `…`, `“ ”`, `~`, `꺠` 같은 원문 글자는 모두 한 글자다. 대사 25줄 모두 TMP `textInfo.characterCount`와 같은지 PlayMode 테스트로 확인한다.
- 제한: 결합 문자 열(분해형 한글 자모 조합, 이모지 ZWJ 열)은 화면에서 한 글자처럼 보여도 코드 포인트마다 센다(TMP와 같음). 현재 대사에는 없다.
- 표시 텍스트는 Rich Text를 끈다(원문의 `<` 같은 글자를 태그로 해석하지 않는다). 전체 문장을 한 번 넣고 `maxVisibleCharacters`만 바꾸므로 줄바꿈 위치와 크기가 흔들리지 않는다.

### 자동 줄과 음성

- 음성 길이는 `DialogueRunner`가 `clip.length / |pitch|`로 넘긴다. 테스트는 길이를 주입한다.
- 논리 종료 시각 뒤에도 실제 `AudioSource`가 아직 재생 중(일시정지 포함)이면 줄을 끝내지 않는다(`holdForVoice`). 그래서 `clip.length`만으로 일찍 끝내지 않고, `isPlaying`만 믿지도 않는다(재생이 실패해 바로 멈춰도 논리 시각까지는 기다림).
- 현재 조합 방식(2026-12-12 확인, 변경하지 않음): 종료 시각 = max(논리 종료 시각 `max(문장 완성, 음성 길이) + 1초`, 실제 음성 재생 종료). 실제 음성이 논리 시간보다 늦게 끝나면 **실제 음성 종료 직후** 줄이 끝나고 그 뒤 1초는 기다리지 않는다. 일반 플레이(논리 시간 ≈ 실제 시간)에서는 DD-035("음성 종료 1초 후")와 같다. 차이는 논리 시간이 실제 시간보다 빨리 흐를 때(테스트의 `captureDeltaTime`, 0과 1 사이 timeScale)만 생긴다. 측정: 약 237 fps 테스트에서 실제 음성 2.04초 종료 직후 줄 종료(논리 8.48초). 이 경우에도 실제 음성 종료 뒤 1초를 보장할지는 기획 확인이 필요하다(미등록, 사용자 보고).

## 실행 어댑터 (`DialogueRunner`)

### 공개 API와 이벤트

- `Play(sequence, mode, onEnded)`, `Play(sequence, onEnded)`(시퀀스 기본 방식), `Interrupt()`, `IsPlaying`, `State`, `CurrentSequence`, `CurrentLine`, `LineIndex`, `LastError`.
- 이벤트: `SequenceStarted`, `LineStarted`, `LineCompleted`, `LineEnded`, `SequenceEnded(reason)`.
- 정상 순서: `SequenceStarted` → 줄마다 `LineStarted` → `LineCompleted` → `LineEnded` → `SequenceEnded(Completed)`, 그다음 `onEnded(Completed)`. 중복 없음.
- `Interrupt()`: 재생·음성 정지, UI 숨김, 자기 입력 제한 해제를 먼저 한 뒤 `SequenceEnded(Interrupted)`와 `onEnded`를 한 번 보낸다. 중단된 줄의 `LineEnded`는 없다. 재생 중이 아니면 아무것도 하지 않는다.
- 이벤트를 보내지 않는 경우: 거부된 `Play`, `OnDisable`·`OnDestroy`(씬 언로드·재시작 포함)의 생명주기 정리. "모든 Play가 SequenceEnded를 보낸다"는 계약이 아니다. 다시 켜도 이어서 재생하지 않는다.

### Play 반환값

| 반환 | 뜻 | 이 재생의 종료 이벤트·onEnded |
|---|---|---|
| `true` | 시작했고 지금 현재 재생이다 | 나중에 완료·중단 때 한 번 |
| `false`, 시작 전 거부 | 비활성, null, 잘못된 수치·시퀀스. 기존 재생·입력 제한은 그대로다(`LastError`, 경고 로그) | 없음 |
| `false`, 시작 전 대체 | 시작 전에 다른 요청이 끼어들었다. 게이트 `BlockStarted` 처리기, 이전 재생의 종료 처리기, 게이트 `Released` 처리기에서 다른 `Play`·`Interrupt`가 불렸거나 실행기가 꺼진 경우다(`LastError` "superseded…") | 없음 |
| `false`, 시작 후 대체 | 시퀀스는 시작했지만 시작 이벤트(`SequenceStarted`·첫 `LineStarted`) 처리기가 이 재생을 중단하거나 다른 재생으로 바꿨다 | **이미 호출됐을 수 있다**(중단이면 `SequenceEnded(Interrupted)`와 onEnded가 Play가 돌아오기 전에 끝남) |

| `false`, 시작 중 내부 예외(3단계 추가) | `playback.Start` 안에서 실행기 내부(UI 표시, 음성 재생)가 예외를 던졌다. 예외는 `Debug.LogException`으로 남기고 `Play` 밖으로 내보내지 않는다. 이 요청이 아직 현재 요청이면 `LastError`("start failed with exception: …")와 경고 로그를 남기고 재생 상태를 정리한다(요청 번호 증가, 재생 취소, 음성 정지, UI 숨김, 시퀀스·onEnded 해제, 자기 입력 제한 토큰을 마지막에 해제). 시작 중 처리기에서 끼어든 중첩 `Play`가 이미 현재 재생이면 그 재생과 입력 제한, `LastError`를 건드리지 않고 자기 토큰만 정리한다. 정리 중 게이트 `Released` 처리기가 새 재생을 시작해도 그 재생은 살아남는다 | 없음(시작하지 못한 재생이므로 `SequenceEnded`·onEnded를 부르지 않는다) |

3단계 이후 콘텐츠 제어 코드는 `false`만 보고 종료 처리(진행 상태 갱신, 다음 연출 시작, 입력 복구)를 다시 하지 않는다. 종료 처리는 onEnded나 `SequenceEnded`에서만 한다. 거부 이유가 필요하면 `LastError`를 본다.

### 이벤트 예외 정책

- 외부 구독자(`SequenceStarted`, `LineStarted`, `LineCompleted`, `LineEnded`, `SequenceEnded`)와 onEnded는 **구독자 하나씩** 따로 호출한다. 한 구독자가 던진 예외는 `Debug.LogException(e, runner)`로 남기고 다음 구독자로 넘어간다. 예외를 조용히 버리지 않는다.
- `SequenceEnded`와 onEnded는 서로 독립이다. `SequenceEnded` 구독자가 던져도 onEnded는 한 번 호출된다.
- 입력 제한 해제, UI 숨김, 음성 정지, 재생 상태 변경은 외부 호출보다 **먼저** 끝난다. 외부 예외가 정리를 막지 않는다. 상태 기계(`DialoguePlayback`)에는 예외가 전달되지 않으므로 이후 진행·종료가 그대로 된다.
- 전달 정책(재진입):
  - 시작·줄 이벤트는 처리기가 다른 재생을 시작하거나 현재 재생을 끝내면, 그 재생이 더 이상 현재가 아니므로 **남은 구독자에게 보내지 않는다**. 이미 끝난 재생의 줄 이벤트가 새 재생 뒤에 도착하지 않게 하려는 것이다.
  - 종료 이벤트와 onEnded는 종료한 시퀀스와 콜백을 지역 변수로 들고 **모든 구독자에게 끝까지** 보낸다. 앞 구독자가 새 재생을 시작했으면 뒤 구독자는 새 재생의 `SequenceStarted` 뒤에 이전 재생의 `SequenceEnded`를 받는다. 구독자는 인자의 시퀀스로 어느 재생인지 구분한다.
  - 이전 재생의 처리기는 새 재생의 UI·음성·입력 제한을 바꾸지 않는다. 정리는 이벤트 전에 끝났고 이후 처리는 지역 변수만 쓴다.
- 정리 경로의 실행기 내부 예외(PR #16 교차 검수 R-3): `Shutdown`·`EndCurrent`(중단·교체)·`AbandonFailedStart`·완료 종료의 음성 정지와 UI 숨김(`DialogueView.Hide`)은 각각 따로 예외를 격리해 `Debug.LogException`으로 남긴다. 하나가 실패해도 다른 정리, 자기 토큰 해제, 참조·콜백·상태 기계 정리, 종료 이벤트 순서는 그대로 진행한다. 새 재생 우선 규칙과 다른 소유자 보존도 바뀌지 않는다. 테스트 전용 주입 지점 `CleanupFaultForTests`(internal)로 재현한다.
- 입력 제한 토큰: 새 컷신 토큰은 `Play`의 `try/finally`로 보호한다. 대체·시작 실패·예외로 재생에 인계되지 못하면 이 호출이 건 토큰만 푼다. 다른 재생·다른 소유자의 토큰은 건드리지 않는다.
- 게이트 이벤트 재진입: 제한 해제는 게이트 `Released`를 동기 호출한다. 중단할 때는 상태 기계를 먼저 끝낸 뒤 제한을 풀기 때문에, `Released` 처리기에서 `Play`를 불러도 바깥 `Interrupt`가 새 재생을 다시 끊지 않는다. 게이트 `BlockStarted` 처리기에서 `Play`를 부르면 안쪽 호출이 이기고 바깥 `Play`는 대체로 끝나 자기 토큰을 푼다. `GameplayInputGate`는 바꾸지 않았다.

### 교체와 재진입

- 재생 중 `Play`: 새 시퀀스를 먼저 검증한다(실패하면 기존 재생 유지). 통과하면 새 입력 제한을 먼저 걸고 → 기존 재생을 Interrupted로 끝내고 → 기존 제한을 푼 뒤 → 새 재생을 시작한다. 컷신 → 컷신 교체에 입력 제한이 풀리는 순간이 없다.
- 컷신 ↔ 게임플레이 교체도 같은 순서다(게임플레이는 제한 토큰이 없다).
- 이벤트 처리기(대사 이벤트, onEnded, 게이트 `BlockStarted`·`Released`) 안에서 `Play`·`Interrupt`를 다시 불러도 된다. 즉시 실행되고 나중 호출이 이긴다. 바깥 호출은 요청 번호와 상태 기계 세대 번호가 바뀐 것을 보고 남은 처리를 멈춘다(바깥 `Play`는 false를 돌려줄 수 있다). 여러 번 겹쳐 불러도 마지막 호출의 재생이 남는다.
- 완료 처리기(`onEnded`)에서 다음 컷신을 바로 이어 재생하면, 완료로 제한이 풀린 직후 같은 프레임 안에서 다시 걸린다. 그 사이에 다른 스크립트의 Update가 끼지 않으므로 입력이 새지 않는다.

### 입력 제한

- 컷신 방식: 재생마다 새 소유자 토큰으로 `GameplayInputGate.Block`을 첫 줄 전에 건다. 완료·중단·교체·비활성화·파괴 모든 경로에서 자기 토큰만 푼다. 다른 소유자(낙하 복구, 진행 관리자 등)의 제한은 건드리지 않는다.
- 게이트 제한 중 락온은 기존 규칙대로 유지된다(DD-022, `PlayerLockOn` 변경 없음, Q-060 유지).
- 게임플레이 방식: 제한하지 않는다. 이동·달리기·점프·카메라가 그대로이고 대사 진행 입력을 읽지 않는다.
- 컷신이 시작될 때 달리던 플레이어는 1단계 규칙대로 자연 감속한다(약 0.217초, 0.57m, Q-053 후속).

### 대사 진행 입력 (`Dialogue/Advance`)

- 새 액션 맵 `Dialogue`, 액션 `Advance`(Button), 바인딩 Keyboard Space(Keyboard&Mouse), Gamepad buttonSouth(Gamepad). 기존 Player·UI 맵과 control scheme은 바꾸지 않았다(Jump·Interact E+Hold 유지, Objective/T·F 변경 없음, C-1 A안).
- 프로젝트 전역 액션은 `PlayerInputReader`가 에셋 전체를 켜므로 Dialogue 맵도 켜진다. 실행기는 Advance가 꺼져 있을 때만 그 액션 하나를 켜고, 자기가 켠 것만 끈다. 전역 액션 에셋이 바뀌면(테스트) 다시 찾는다.
- 한 번의 물리 입력은 최대 한 번의 진행 동작(`WasPressedThisFrame`, 한 프레임에 한 번). 키보드와 게임패드를 같은 프레임에 눌러도 액션은 한 번만 눌린다.
- release-to-arm: 재생 시작·교체 때, 포커스가 돌아왔을 때 Advance가 눌려 있으면 뗄 때까지 무시한다(1단계 `JumpReleaseGuard` 구조체를 별도 인스턴스로 재사용). 시작 직후 첫 프레임의 입력도 무시된다.
- 포커스가 없으면(`Application.isFocused`, 테스트는 `FocusOverride`) 진행 입력을 무시한다. 커서 잠금과는 무관하다. 커서 시스템은 만들지 않았다.
- 점프 누수: 실행 순서 0이라 `PlayerInputReader`(-100)가 먼저 "제한 중"으로 읽는다. 마지막 줄을 넘기는 프레임에 제한이 풀리면 1단계 `JumpReleaseGuard`가 Space를 뗄 때까지 점프를 막는다. 별도 점프 차단 장치를 추가하지 않았다.

| 누수 경우 | 처리 |
|---|---|
| 시작 때 Space를 누르고 있음 | 뗄 때까지 무시 |
| 시작 프레임에 누름 | 무시(뗀 뒤 다시 눌러야 함) |
| 한 번 눌러 완성과 진행이 함께 일어남 | 일어나지 않음(입력은 하나만 적용) |
| 누르고 있음 | 한 번만 동작 |
| 자동 줄이 끝나는 프레임에 누름 | 자동 줄은 입력 무시, 다음 줄에 넘어가지 않음 |
| 마지막 수동 줄 뒤 누르고 있음 | 점프 없음(JumpReleaseGuard) |
| 교체 때 남은 입력 | 교체 때 다시 release-to-arm |
| 포커스 상실·복귀 | 상실 중 무시, 복귀 때 release-to-arm |
| 키보드와 게임패드 동시 | 액션 한 번 |
| 게임플레이 방식의 점프 | 점프 정상, 대사는 입력을 읽지 않음 |

### 음성 (연결 구조만, 실제 음성 없음)

- 클립이 있으면 줄 시작에 한 번 재생한다(반복 없음, 2D).
- 수동 줄을 완성하는 Space는 음성을 멈추지 않는다.
- 다음 수동 줄로 넘어가면 이전 음성을 멈춘다(임시 규칙, Q-064). 중단·교체·재시작·비활성화도 음성을 멈춘다.

### 시간 정책

- 대사는 scaled time(`Time.deltaTime`)을 쓴다. `Time.timeScale = 0`이면 대사가 멈추고 음성도 일시정지했다가 이어서 재생한다.
- 제한: timeScale이 0도 1도 아니면 대사 논리 시간과 음성 재생 속도가 어긋난다. 현재 게임에 그런 경우가 없다.
- 창 포커스를 잃어도 음성은 계속된다(Editor). 빌드는 Unity 기본 설정상 비활성 창에서 실행이 멈춘다.
- 페이드는 unscaled time이다(아래).

## HUD (`GameHud`, 임시 디자인)

> Step 18-2부터 실제 스테이지의 대사는 [정식 UI](OfficialUi.md#대사와-사망-화면)의 대사창에 그린다(DD-179). 아래 대화창 설명은 정식 UI가 없는 테스트 환경에만 해당한다. `DialogueRunner`와 `DialogueView`의 공개 API는 그대로다.

- uGUI + TextMeshPro, Screen Space Overlay, `CanvasScaler` Scale With Screen Size 1920×1080, Match 0.5. 캔버스 정렬 순서 100(락온 마커 캔버스 10보다 위).
- 그리기 순서(아래 → 위): 월드 → 락온 마커 → `ObjectiveView` → `MovementTutorialView`(4단계) → `ScreenFader` → `DialogueView`. 대사는 검은 화면 위에 보이고, 목표·튜토리얼은 암전 아래에 있다.
- `GraphicRaycaster`·`Selectable`·`EventSystem`을 두지 않고 모든 그래픽의 Raycast Target을 끈다. HUD는 입력을 받지 않는다.
- 대화창: 화면 하단 중앙, 좌우는 화면 너비의 14%~86%로 늘어나고 높이 270(기준 해상도). 화자 이름(Bold 34pt, 넘치면 말줄임)과 본문(Regular 34pt, 3줄)을 분리했다. 수동 줄 완성 시 오른쪽 아래 `(SPACE)`, 줄 데이터의 `showAdvanceHint`가 켜져 있으면 대화창 위 오른쪽에 안내 문구(임시 문구 "SPACE 키를 눌러 대화를 넘기세요", Q-039).
- `???` 화자 표기와 원문 오타는 그대로 표시한다(Q-049). 자동 줄에서는 `(SPACE)`를 숨긴다(T-02).
- 목표·이동 튜토리얼 뷰(4단계)는 GameHud 캔버스에서 `ScreenFader`보다 앞(아래) 형제로 추가했다([목표 안내 UI](ObjectiveHud.md)). 이후 상호작용 뷰도 같은 방식으로 추가한다. 컷신 대사(입력 제한) 중에는 목표·튜토리얼을 숨기고, 게임플레이 대사 중에는 유지한다(DD-059). 현재 임시 대화창은 게임플레이 대사 중 튜토리얼 글자와 겹친다(Q-071).
- `DialogueView.ExternallyHidden`으로 대사 진행과 무관하게 화면에서만 숨길 수 있다.
- 화면 비율 확인(자동): 1920×1080, 1280×720(같은 캔버스 1920×1080), 1024×768(4:3, 캔버스 1663×1247), 2560×1080(21:9, 캔버스 2217×935)에서 대사 25줄 모두 본문 넘침·화자 이름 잘림 없음, 안내 문구가 화면 안. 가장 긴 줄도 4:3에서 2줄.

## 화면 페이드 (`ScreenFader`)

- 알파 1 = 완전히 검음. `FadeOut(s)` 0→1, `FadeIn(s)` 1→0, `SetAlpha(a)`. 0초는 즉시, 음수·NaN은 즉시로 처리한다.
- unscaled time이라 `Time.timeScale = 0`에서도 진행한다. 테스트의 `Time.captureDeltaTime`과도 무관하게 실시간으로 진행한다.
- 한 번에 한 요청만 화면을 맡는다. 새 요청은 현재 알파에서 이어서 시작하고 이전 요청은 `Replaced`로 끝난다(반전·재시작 시 화면이 튀지 않음). 요청 상태는 `Running`, `Completed`, `Replaced`, `Cancelled`이고 `Wait()`는 셋 중 하나로 반드시 끝난다.
- `Cancel(handle)`은 그 요청이 아직 현재일 때만 동작한다. `ReleaseIfCurrent(handle, s)`는 자기 요청이 아직 마지막 요청일 때만 화면을 되돌린다. 그래서 오래된 요청의 정리 코드가 다른 소유자의 새 암전을 풀지 않는다.
- 비활성화되면 진행 중인 요청을 `Cancelled`로 끝내고 투명하게 되돌린다. 전역 스케줄러는 없다.
- 비활성 상태(컴포넌트 꺼짐 또는 GameObject 비활성)의 요청:

  | 요청 | 결과 |
  |---|---|
  | 목표 알파 0(`FadeIn`, `SetAlpha(0)`, `ReleaseIfCurrent`) | 즉시 알파 0, `Completed` |
  | 목표 알파 > 0(`FadeOut`, `SetAlpha(>0)`) | 알파를 바꾸지 않음, `Cancelled`(`Wait()`는 바로 끝남) |

  거부된 요청은 다시 켜져도 재개되지 않는다. 비활성 페이더가 검은 화면을 남기거나, 다시 켜질 때 검은 화면이 나타나지 않게 하려는 것이다. 활성 상태의 동작과 초기 알파는 바꾸지 않았다.
- 낙하 복구 중 페이더가 비활성이면 암전 요청이 `Cancelled`로 끝나 화면 연출 없이 순간 이동한다(복구 자체는 진행).

## 낙하 복구 페이드 (`FallRecoveryFade`)

1단계 `IFallRecoveryTransition`에 연결한다. 복구 조건·안전 위치·자동 복구 중단 규칙은 바꾸지 않았고 연출 없이도 동작한다.

순서: 복구 시작(입력 제한·락온 해제) → 암전 0.25초 → **완전히 검을 때** 순간 이동·카메라 정렬 → 복원 0.25초 → 기존 입력 유지 0.2초 → 해제.

- 0.2초 유지는 복원이 끝난 뒤부터 센다(Q-058 메모대로). 순간 이동 뒤 입력이 풀리기까지 약 0.45초다. 측정: 암전 0.25초, 복원 0.26초(실시간), 복원 뒤 유지 0.22초(scaled).
- 검은 화면이 남지 않는 경로: 순간 이동 전 취소, 순간 이동 뒤 취소, 복구 실패(AfterTeleport가 호출되지 않음), 어댑터 비활성화, 페이더 비활성화, 씬 언로드. 어댑터는 자기 페이드 요청이 아직 화면을 맡고 있을 때만 되돌린다. 다른 소유자가 화면을 맡았으면 그대로 둔다.
- 기존 인터페이스만으로는 비활성화 취소를 알 수 없어서 `FallRecovery`에 최소 변경 두 가지를 넣었다. `RecoveryCancelled` 이벤트(`OnDisable`에서 진행 중 복구를 취소할 때)와 `Transition` 읽기 속성이다. 복구 알고리즘은 바꾸지 않았다.
- 어댑터를 끄면 자기 등록을 풀어 이후 복구는 연출 없이 동작하고, 다시 켜면 다시 등록한다.

## 페이더 공유와 낙하 복구 (3·7단계 필수 연결 규칙)

2단계에서 `ScreenFader`의 실제 콘텐츠 사용처는 낙하 복구뿐이다. 페이더는 "마지막 요청이 화면을 맡는" 단일 실행 정책이라, 오프닝·토끼굴 전환이 들어오면 다음 충돌이 생길 수 있다.

- 다른 페이드 요청이 복구 암전을 대체하면, 완전히 검어지기 전에 순간 이동할 수 있다.
- 다른 연출이 화면을 검게 유지하는 중에 낙하 복구가 페이더를 가져가면, 복구가 끝나면서 그 암전을 풀 수 있다.

이번 단계에서는 전역 페이드 소유권 시스템을 만들지 않는다. 대신 화면을 제어하는 연출(3단계 오프닝, 7단계 토끼굴 진입)은 다음을 **반드시** 지킨다.

1. 연출 소유자 객체로 `FallRecovery.Suspend(owner)`를 얻는다. 암전을 시작하기 **전에** 얻는다.
2. 연출 종료·중단·실패, 씬 언로드·재시작 같은 생명주기 정리에서 **자기 소유권만** `Resume(owner)`한다.
3. 이미 진행 중인 복구가 `Suspend`만으로 취소된다고 가정하지 않는다. `Suspend`는 새 자동 복구를 막을 뿐이다. 진행 중인 복구와 연출이 겹치는 경우의 정책(복구가 끝날 때까지 기다림, 연출 시작을 미룸 등)은 3·7단계 구현 때 정하고 자동 테스트로 검증한다(Q-067).

## 실제 오프닝 데이터 (챕터 0 3단계)

- 에셋: `Assets/_Game/Data/Dialogue/Chapter0_Opening.asset`, sequenceId `C0-OPENING`, `defaultMode` Cutscene, `developmentOnly` false, 19줄(C0-OP-01~19). 개발 샘플 `DevDialogue_CutsceneSample`·`DevDialogue_GameplaySample`은 그대로 두고 분리한다.
- 생성: `Chapter0OpeningDataBuilder`(메뉴 "Tools/AlicesLastHope/Build Chapter 0 Opening Dialogue", `-executeMethod AlicesLastHope.Editor.Chapter0OpeningDataBuilder.BuildFromCommandLine`). 있으면 불러와 덮어쓰므로 다시 실행해도 에셋·참조가 중복되지 않는다. 초원 씬 빌더는 데이터가 없으면 먼저 만든다.
- 줄 데이터: `originalText`는 [Chapter0_Spec](../Story/Chapter0_Spec.md) 3.1 원문 칸 그대로, `displayText`는 화자·괄호 지문·진행 표기를 뺀 실제 발화(승인된 맞춤법 수정만 적용, DD-046·DD-047), `speakerDisplayName`은 `???`·`앨리스`·`흰 토끼`, `directionNote`는 줄 지문(OP-01·02·05·09), `mode`는 OP-03·09·10만 Auto, `showAdvanceHint`는 OP-01~04만 true(DD-045), `voiceClip`은 모두 비어 있다(자동 줄은 임시 시간 공식, Q-040).
- 표시 문장 전체와 원문 대비 수정 목록은 [Chapter0_Spec 4.3](../Story/Chapter0_Spec.md)에 있다.
- 자동 테스트: `Chapter0OpeningDataTests`(EditMode)가 독립 기대표, Spec 원문 대조, 진행·안내·지문·음성, 화자 접두·괄호 없음, "원문에서 분리 규칙과 승인된 수정만 적용한 결과 = 표시 문장", OP-01 자모·따옴표·말줄임표, 개발 샘플과의 분리, 빌더 재실행 결과를 확인한다. `DialogueAssetTests`는 `Assets/_Game`의 모든 대사 시퀀스 표시 문장·화자의 글자가 Noto Sans KR Regular·Bold에 있는지 확인한다.

## 폰트 (DD-039)

- 원본: Noto Sans KR Regular·Bold OTF(noto-cjk `Sans2.004`, SubsetOTF/KR). `Assets/ThirdParty/Fonts/NotoSansKR/`에 원본 그대로, `OFL.txt`(라이선스 전문)와 `README.md`(출처, 정확한 URL, 버전, 내려받은 날, 파일별 SHA-256, 사용처). 일반 Git(.otf는 LFS 규칙 대상 아님, `.gitattributes` 변경 없음).
- TMP 폰트 에셋: `Assets/_Game/UI/Fonts/NotoSansKR-Regular SDF.asset`(본문), `NotoSansKR-Bold SDF.asset`(제목). Dynamic, 샘플링 90pt, 여백 9, SDFAA, 아틀라스 2048×2048, 다중 아틀라스, Clear Dynamic Data On Build 켜짐. 저장된 에셋에는 생성된 글리프가 없다(테스트로 확인).
- 메모리: 아틀라스 한 장이 Alpha8 2048×2048 = 4MB다. 글자가 한 장을 넘으면 4MB씩 늘어난다. 대사 25줄과 UI 문구는 한 장에 들어간다.
- 모든 HUD 텍스트는 `UiFontSet`(본문·제목)에서 폰트를 받는다. TMP Settings의 전역 기본 폰트(LiberationSans)는 바꾸지 않았다.
- Editor에서 플레이하면 동적 글리프가 메모리의 폰트 에셋에 추가된다. TMP가 Editor 종료 때와 빌드 전에 지운다. 커밋 전에 폰트 에셋이 바뀌었는지 확인한다.
- TMP Essential Resources: ugui 패키지에 들어 있는 공식 패키지만 가져왔다(`Assets/TextMesh Pro/`: LiberationSans와 OFL, TMP Settings, 줄바꿈 규칙 파일, EmojiOne 스프라이트와 출처 고지, 기본 스타일 시트, TMP 셰이더, 약 4MB). Examples & Extras는 가져오지 않았다. `EmojiOne.png`는 기존 `.png` LFS 규칙으로 들어간다.
- 글리프 확인: 기획 원문 표에서 대사 25줄(ID 25개, `(SPACE)` 16 · `(자동)` 9)과 UI 문구를 추출해 FontEngine으로 글자마다 두 폰트를 확인한다(EditMode). 실제 TMP 렌더링으로 25줄의 동적 글리프 생성, 누락 경고 없음, 글자 수 일치를 확인한다(PlayMode, 메모리 전용 임시 폰트 에셋 사용).
- 빌드 배포용 제3자 고지 목록은 9단계 범위다.

## 개발 샘플과 키 (Editor·Development Build 전용)

| 키 | 동작 |
|---|---|
| Ctrl+F10 | 컷신 샘플: C0-OP-01(수동), OP-02(수동), OP-03(자동), OP-04(수동). SPACE 안내 표시 |
| Ctrl+F11 | 게임플레이 샘플: C0-FR-01(자동) |
| Ctrl+F12 | 지연 시작(3초) 켜기/끄기. 켜면 Ctrl+F10/F11이 3초 뒤 시작한다. 달리는 중 대사 시작을 검수하려고 둔 개발 도구 전용 기능이다(1단계 검수에서 Shift+W 중 Ctrl 키 조합이 인식되지 않은 경우 대비) |

- 샘플 에셋: `Assets/_Game/Data/Dialogue/Dev/`(개발 전용 표시). 실제 오프닝·숲·토끼굴 트리거, `OpeningSeen`, 진행 상태와 연결하지 않는다.
- 기존 Ctrl+F1~F9는 그대로다. 진단 표시는 대화창을 가리지 않도록 화면 왼쪽 위로 옮겼고 대사 상태(방식, 줄, 글자 수, 진행 입력 무시 여부, 지연 시작)를 함께 보여 준다.
- `DevChapter0Tools`는 Release 빌드에서 꺼지지만 샘플 에셋은 씬 참조로 빌드에 포함된다(약 1KB). 정리는 Q-061·9단계와 함께 한다.

## 테스트

| 종류 | 파일 | 내용 |
|---|---|---|
| EditMode | `DialoguePlaybackTests` | Typewriter 프레임률 무관, 코드 포인트 글자 수, 수동 완성→진행, 자동 입력 무시·시간 공식·상한, 음성 길이 우선·실제 음성 대기, 긴 프레임 줄 건너뛰기 없음, 0·음수·NaN 시간, 중단·취소·잘못된 시작·재시작, 재진입 3종, 검증, 수치 |
| EditMode | `DialogueAssetTests` | Advance 액션 바인딩, 기존 맵·ID·바인딩·scheme 보존, 원문 25줄 추출, 두 폰트 글리프, 폰트 에셋 설정·동적 데이터 없음, UiFontSet·TMP 기본 폰트 유지, HUD 프리팹 구조, 샘플 원문 보존, 수치 에셋 |
| PlayMode | `DialogueRunnerTests` | 가상 키보드·게임패드: 완성→진행→종료, 점프 누수 없음, 시작 때 눌림·시작 프레임 입력, 자동 줄과 눌린 채 전환, 컷신 중 이동 차단, 게임패드·동시 입력, 포커스, 게임플레이 이동·점프, 수동 줄 거부, 소유권, 교체(입력 제한 끊김 없음), 모드 간 교체, 잘못된 교체, 재진입, 비활성화·파괴, 음성, 음성 자동 줄, timeScale 0, 표시, 구독자 예외 격리(onEnded·SequenceEnded·시작·줄 이벤트, 복수 구독자, 예외와 재진입), 게이트 `Released`·`BlockStarted` 재진입, 종료 처리기에서 비활성화 |
| PlayMode | `ScreenFadeTests` | unscaled 페이드·0초·음수, 교체·반전·오래된 소유자, 비활성화, 복구 페이드 순서·시간, 취소(순간 이동 전·후), 어댑터 비활성화, 다른 소유자, 실패, 비활성 페이더 요청(암전 거부·복원 허용·재개 없음) |
| PlayMode | `DialogueTextRenderTests` | 25줄 실제 TMP 렌더링(누락 글리프·글자 수), 화면 비율 4종 대화창 배치 |
| PlayMode | `Chapter0DialogueSceneTests` | 실제 초원 씬 배치(중복 없음, 참조, 정렬 순서), Ctrl+F10 샘플을 Space로 끝까지(점프 없음, OpeningSeen 그대로), Ctrl+F11 중 이동 |

## 알려진 한계

- 표시 문장 분리 규칙(Q-063), 음성 교체 규칙(Q-064), 게임플레이 수동 줄 거부(Q-065), 페이드 시간(Q-066), SPACE 안내 문구는 임시다.
- 한 번에 대사 하나만 재생한다(대사 대기열 없음). 숲 대사 중 토끼굴 상호작용 같은 경우는 해당 단계에서 `Interrupt`·교체로 처리한다(DD-037).
- 결합 문자 열은 코드 포인트마다 센다(위 유니코드 범위).
- 페이더는 단일 실행 정책이다. 연출과 낙하 복구가 함께 쓰는 규칙은 위 "페이더 공유와 낙하 복구"에 있다(Q-067).

## 검증 결과 (PR #13, 2026-12-12)

검수 대상 커밋 `b7fc79b`(런타임 코드는 `5208c49`와 같음). 이 검수 뒤 병합 전 변경은 문서뿐이다.

### 사용자 직접 플레이 검수 — 체크리스트 17/17 통과

- Windows Development Build `C:\UnityProjects\_Verification\Chapter0Step2\WindowsDevBuild_b7fc79b\AlicesLastHope.exe`(저장소 밖)에서 16항목 통과: 한글·특수문자 표시, 타자기 효과, 수동 대사 진행, 자동 대사 진행, 대화창 디자인, 컷신 중 이동 차단, 마지막 Space의 점프 누수 방지, 대사 종료 후 조작 복구, 게임플레이 대사 중 이동·점프, 달리기 중 컷신 시작, 대사 교체, 낙하 복구 페이드, 컷신과 낙하 복구 중첩, 대사 중 재시작, 페이드 중 재시작, 기본 이동·카메라.
  - 달리기 중 컷신 시작: Ctrl+F12(지연 시작) → Ctrl+F10 예약 → W+Shift로 달리기로 재검수, 정상 정지 확인.
- 락온 회귀(17번째 항목)는 **Windows 빌드가 아니라 Unity Editor**에서 검수했다. 빌드의 초원 씬에는 락온 대상이 없어서 `Assets/_Game/Scenes/Dev/LockOnTest.unity`를 Play Mode로 실행했다. 사용자가 확인한 5가지: 가운데 버튼 락온, 휠 대상 전환, 락온 중 이동·카메라, 가운데 버튼 해제, 해제 뒤 자유 카메라 조작 — 모두 정상. LockOnTest의 18개 구역 전체를 검수한 것은 아니다.

### 독립 교차 검토

ChatGPT와 일반 Claude 채팅에서 최신 수정 커밋을 각각 독립 검토했다. 공통 결론: R-1·R-2·R-3 해결, 게이트 `Released`·`BlockStarted` 재진입 수정 확인, 추가 회귀 테스트 적절, 병합 전 필수 코드 수정 없음, 직접 플레이 통과를 전제로 병합 가능. 일반 Claude 검토의 추가 발견은 아래 기술 부채 A로 기록했다.

### 자동 테스트와 빌드

| 항목 | 결과 |
|---|---|
| EditMode 전체 | 132/132 |
| PlayMode 전체 | **318/319**, 전체 실행 2회 같은 결과. 실패 1건은 기존 간헐 실패 `RealInputActions_MiddleButtonAndWheel_DriveLockOn`(기술 부채 B). **전체 자동 테스트가 통과한 것은 아니다** |
| 신규·관련 테스트 | 59/59 |
| 신규 회귀 테스트 | 14개(DialogueRunner 9, ScreenFade 5). 수정 전 코드에서 12개 실패로 문제 재현 확인 |
| Windows Development Build | 성공(빌더 보고 오류 0·경고 0), `Player.log` 30초 실행 오류·예외 0건 |

## 기술 부채 (2단계 최종 검수)

| 항목 | 내용 | 처리 시점 |
|---|---|---|
| A. `DialogueRunner` 내부 예외 정리 | **3단계 처리(2026-12-12, 사용자 검수 전)**: 위 "Play 반환값"의 내부 예외 행대로 고쳤다. 수정 전에는 회귀 테스트 5개가 모두 실패(예외가 `Play` 밖으로 나감), 수정 후 통과. 테스트: `DialogueRunnerTests.StartFault_*`(컷신·게임플레이, 중첩 게임플레이·컷신 재생, 정리 중 `Released` 처리기의 새 재생). 테스트 전용 내부 훅 `LineStartFaultForTests`(internal, `InternalsVisibleTo`)로 예외를 재현한다. 원래 기록: `playback.Start` 도중 외부 구독자가 아니라 실행기 내부(UI 표시, 음성 재생)에서 예외가 나면, `Play`의 `finally`가 입력 제한과 참조는 정리해도 상태 기계가 `Typing`으로 남을 수 있다(일반 Claude 최종 검토). 이 실패 경로의 상태 기계·음성·UI·입력 제한·재진입 안전성을 검토하고 최소 수정과 회귀 테스트를 추가한다. `Cancel`·`Hide`를 무조건 부르는 방식으로 정하지 말고, 그 사이 시작된 새 재생을 손상시키지 않는지 확인한다. **최종 상태(PR #16 교차 검수 반영, 2026-12-12)**: 남아 있던 정리 경로의 내부 예외(음성 정지·UI 숨김)도 고쳤다(R-3, 위 "이벤트 예외 정책"). 수정 전 회귀 테스트 4개(`DialogueRunnerTests.CleanupFault_*`)가 모두 실패(정리 예외가 기록 없이 밖으로 나가고 이후 정리가 끊김)했고 수정 후 통과했다. 시작 예외와 정리 예외 모두 처리 완료. ChatGPT·일반 Claude 최종 재검수 승인, 사용자 직접 플레이 20/20 통과(PR #16 병합). | 3단계(완료) |
| B. 기존 락온 간헐 테스트 | `RealInputActions_MiddleButtonAndWheel_DriveLockOn`의 실패 빈도가 높아진 원인 조사. 실제 기능은 사용자 Editor 검수 통과. 테스트 기준 완화·삭제·실패 무시로 해결하지 않는다. **원인 확인(2026-12-12)**: Editor OS 포커스 의존(런타임 결함 아님). InputTestFixture 격리로 테스트 수정, 별도 PR 검토 중. 상세는 [락온 시스템 기술 부채 B](LockOnSystem.md#기술-부채-b-실제-입력-락온-테스트의-os-포커스-의존-2026-12-12) | 3단계 착수 전(수정 PR 병합 대기) |
| C. 비활성 페이더와 낙하 복구 | **3단계 처리(2026-12-12, PR #16 병합)**: 런타임 변경 없이 통과하는 회귀 테스트 2개를 추가했다(`ScreenFadeTests.Recovery_WithFaderComponentDisabled_*`, `Recovery_WithFaderGameObjectInactive_*`). 복구가 끝나고 입력 제한이 풀리며 화면이 밝은 상태로 남는다. 7단계 토끼굴 페이더 연결 때도 같은 조건을 확인한다. 원래 기록: 복구 시작 전부터 `ScreenFader`가 비활성이면 암전 없이 복구가 끝나고 입력 제한이 정상 해제되는지 검증하는 통합 회귀 테스트(현재는 페이더 단위 테스트만 있음). | 3·7단계 페이더 연결 작업 |
| D. 줄 진행 중 음성 처리 예외(비차단, PR #16 최종 재검수) | 일반 Claude 최종 재검수에서 언급. R-3은 정리 경로(`Shutdown`·`EndCurrent`·`AbandonFailedStart`·완료 종료)의 음성 정지·UI 숨김만 격리했다. 줄 진행 중의 음성 처리(줄 시작 `PlayVoice`, 수동 줄 종료 `StopVoice`)에서 `AudioSource` 예외가 나면 그 줄의 이후 처리가 끊길 수 있다(시작 줄의 예외는 기술 부채 A 경로로 정리된다). 현재 실제 음성이 없어 재현 경로가 없고 수정하지 않았다. | 실제 음성 적용 단계에서 Q-068과 함께 검토 |
| 환경: Licensing Client 서명 검증 | 빌드 로그 시작부에 `Code 10 while verifying Licensing Client signature` → `LicensingClient has failed validation; ignoring`. 같은 로그에서 이후 라이선스 확인과 빌드는 성공했고, 1단계 빌드 로그에도 같은 메시지가 있다. 서명 검증 실패의 원인은 확인하지 않았다. | 환경 미해결, 추적 유지 |

### 이후 단계 확인 사항

| 항목 | 시점 |
|---|---|
| Q-063 원문 → 표시 문장 분리 규칙 | 3단계에서 결정(DD-046) |
| Q-060 락온 차단 소유권 | 실제 컷신 연결 전 |
| Q-061 개발 도구·샘플 에셋 정리 | 기존 계획대로(9단계) |
| Q-064~Q-066 음성 교체, 게임플레이 수동 줄, 페이드 시간 | 임시 정책·수치 유지(기획·직접 플레이 확인 전 확정하지 않음) |
| Q-067 연출과 진행 중 복구의 충돌 정책 | 3단계에서 A안 결정(DD-050), 7단계도 같은 규칙 |
| Q-068 실제 음성 종료 후 1초 보장(PR #15 후속 N-3) | 실제 음성 연결 단계. 3단계는 질문 등록만 했고 런타임을 바꾸지 않았다 |
| DD-043·DD-044 | 사용자 승인과 일치, 유지 |

## 숲·토끼굴 대사 데이터 (챕터 0 6단계, DD-068·DD-070·DD-072)

- `Assets/_Game/Data/Dialogue/Chapter0_Forest.asset`: sequenceId `C0-FOREST`, 기본 방식 Gameplay, 줄 `C0-FR-01`(앨리스, 자동, 안내 없음, 음성 없음). 표시 "어디로 도망간 거야…", 원문 `앨리스: 어디로 도망간거야…(자동)`.
- `Assets/_Game/Data/Dialogue/Chapter0_RabbitHole.asset`: sequenceId `C0-RABBITHOLE`, 기본 방식 Cutscene, 줄 `C0-RH-01` "여기로 도망간 건가…?", `C0-RH-02` "어, 어어… 으아아아악!"(원문은 `originalText`에 그대로). RH-02 시작이 페이드 아웃 신호다(DD-070).
- 생성: `Chapter0OpeningDataBuilder`가 오프닝과 함께 두 시퀀스를 만든다(메뉴·`BuildFromCommandLine`, 같은 경로·GUID를 갱신하는 멱등 빌드).
- 오프닝 표시 문장 15줄을 사용자 승인 문구로 교정했다(DD-072, 전후 표는 [Chapter0_Spec 4.4](../Story/Chapter0_Spec.md)). 재생 시간은 글자 수에 따라 달라질 수 있다(타이핑 속도·자동 대기 규칙은 그대로).
- **소유 식별**: 컷신 재생은 Play 직후의 `GateToken`(재생마다 새 객체)으로 자기 재생을 식별한다(토끼굴 연출, 오프닝과 같은 규칙). 게임플레이 재생은 토큰이 null이므로 숲 트리거는 종료 콜백과 `CurrentSequence`·`CurrentMode`로 식별하고, 완료 기록은 재생 수락 시점에 끝내 이후 식별이 필요 없게 했다.
- 숲 대사(게임플레이) 중 토끼굴 F 수락은 `Interrupt`로 숲 대사를 즉시 끝낸다(음성 포함, DD-037). 토끼굴 대사(컷신) 중에는 진행 입력이 없고(자동 줄) 일반 HUD는 숨는다(DD-066). 대화창은 페이더 위에 그려져 비명이 검은 화면 위에 보이고, 대사가 끝나면 3초 동안 순수한 검은 화면이 된다.

## 거인의 방 대사 데이터 (7-2, DD-078)

`GiantRoomDataBuilder`가 `Assets/_Game/Data/Dialogue/GiantRoom/Chapter0_GR_*.asset` 25개를 만든다(같은 에셋 갱신, GUID 유지). 표시 문장은 요청서 부록 A, 원문은 `originalText`. 두 문·다리 "읏챠!"·절망·쿠키·물약·침수·티스푼·티컵·탈출은 컷신 방식, 두 문 뒤 3줄·탁자·책상·자 근처·다리 뒤 한 줄은 게임플레이 방식(이동 가능, 모두 자동). 탈출 마지막 줄만 SPACE. 연출 메모는 `directionNote`(모션·사운드 자리, Q-092). "이!!"는 "이!"로만 교정(Q-097).

### 7-2 사용자 검수 교정 (DD-084)

- 기획서 원문 오기 3곳을 생성기(`GiantRoomDataBuilder`)에서 고치고 대사 에셋을 다시 만들었다: "이!"→"아!" 두 줄(C0-GR-TABLE-NORULER-SEEN-02, C0-GR-TABLE-RULER-FIRST-02), "찾ㅇ…"→"찾…"(C0-GR-POTION-02). 전체 목록은 [거인의 방 문서](../Levels/Chapter0-2_GiantRoom.md#7-2-사용자-검수-수정-2026-12-20-dd-084).
- 회귀 방지: EditMode `AllDisplayTexts_NoStrayJamo_NoDoubleSpaces_CorrectedLinesStay`가 모든 대사·UI 문구를 검사한다(예외는 오프닝 첫 대사 메아리 자모와 같은 문구의 개발용 견본).
