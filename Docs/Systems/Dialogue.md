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

## 실행 어댑터 (`DialogueRunner`)

### 공개 API와 이벤트

- `Play(sequence, mode, onEnded)`, `Play(sequence, onEnded)`(시퀀스 기본 방식), `Interrupt()`, `IsPlaying`, `State`, `CurrentSequence`, `CurrentLine`, `LineIndex`, `LastError`.
- 이벤트: `SequenceStarted`, `LineStarted`, `LineCompleted`, `LineEnded`, `SequenceEnded(reason)`.
- 정상 순서: `SequenceStarted` → 줄마다 `LineStarted` → `LineCompleted` → `LineEnded` → `SequenceEnded(Completed)`, 그다음 `onEnded(Completed)`. 중복 없음.
- `Interrupt()`: 재생·음성 정지, UI 숨김, 자기 입력 제한 해제를 먼저 한 뒤 `SequenceEnded(Interrupted)`와 `onEnded`를 한 번 보낸다. 중단된 줄의 `LineEnded`는 없다. 재생 중이 아니면 아무것도 하지 않는다.
- 이벤트를 보내지 않는 경우: 거부된 `Play`, `OnDisable`·`OnDestroy`(씬 언로드·재시작 포함)의 생명주기 정리. "모든 Play가 SequenceEnded를 보낸다"는 계약이 아니다. 다시 켜도 이어서 재생하지 않는다.

### 교체와 재진입

- 재생 중 `Play`: 새 시퀀스를 먼저 검증한다(실패하면 기존 재생 유지). 통과하면 새 입력 제한을 먼저 걸고 → 기존 재생을 Interrupted로 끝내고 → 기존 제한을 푼 뒤 → 새 재생을 시작한다. 컷신 → 컷신 교체에 입력 제한이 풀리는 순간이 없다.
- 컷신 ↔ 게임플레이 교체도 같은 순서다(게임플레이는 제한 토큰이 없다).
- 이벤트 처리기 안에서 `Play`·`Interrupt`를 다시 불러도 된다. 즉시 실행되고 나중 호출이 이긴다. 바깥 호출은 요청 번호와 상태 기계 세대 번호가 바뀐 것을 보고 남은 처리를 멈춘다(바깥 `Play`는 false를 돌려줄 수 있다). 여러 번 겹쳐 불러도 마지막 호출의 재생이 남는다.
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

- uGUI + TextMeshPro, Screen Space Overlay, `CanvasScaler` Scale With Screen Size 1920×1080, Match 0.5. 캔버스 정렬 순서 100(락온 마커 캔버스 10보다 위).
- 그리기 순서(아래 → 위): 월드 → 락온 마커 → (이후 HUD 뷰) → `ScreenFader` → `DialogueView`. 대사는 검은 화면 위에 보인다.
- `GraphicRaycaster`·`Selectable`·`EventSystem`을 두지 않고 모든 그래픽의 Raycast Target을 끈다. HUD는 입력을 받지 않는다.
- 대화창: 화면 하단 중앙, 좌우는 화면 너비의 14%~86%로 늘어나고 높이 270(기준 해상도). 화자 이름(Bold 34pt, 넘치면 말줄임)과 본문(Regular 34pt, 3줄)을 분리했다. 수동 줄 완성 시 오른쪽 아래 `(SPACE)`, 줄 데이터의 `showAdvanceHint`가 켜져 있으면 대화창 위 오른쪽에 안내 문구(임시 문구 "SPACE 키를 눌러 대화를 넘기세요", Q-039).
- `???` 화자 표기와 원문 오타는 그대로 표시한다(Q-049). 자동 줄에서는 `(SPACE)`를 숨긴다(T-02).
- 이후 목표·튜토리얼·상호작용 뷰는 GameHud 캔버스에서 `ScreenFader`보다 앞(아래) 형제로 추가한다. 빈 자리 컴포넌트는 미리 만들지 않았다.
- `DialogueView.ExternallyHidden`으로 대사 진행과 무관하게 화면에서만 숨길 수 있다.
- 화면 비율 확인(자동): 1920×1080, 1280×720(같은 캔버스 1920×1080), 1024×768(4:3, 캔버스 1663×1247), 2560×1080(21:9, 캔버스 2217×935)에서 대사 25줄 모두 본문 넘침·화자 이름 잘림 없음, 안내 문구가 화면 안. 가장 긴 줄도 4:3에서 2줄.

## 화면 페이드 (`ScreenFader`)

- 알파 1 = 완전히 검음. `FadeOut(s)` 0→1, `FadeIn(s)` 1→0, `SetAlpha(a)`. 0초는 즉시, 음수·NaN은 즉시로 처리한다.
- unscaled time이라 `Time.timeScale = 0`에서도 진행한다. 테스트의 `Time.captureDeltaTime`과도 무관하게 실시간으로 진행한다.
- 한 번에 한 요청만 화면을 맡는다. 새 요청은 현재 알파에서 이어서 시작하고 이전 요청은 `Replaced`로 끝난다(반전·재시작 시 화면이 튀지 않음). 요청 상태는 `Running`, `Completed`, `Replaced`, `Cancelled`이고 `Wait()`는 셋 중 하나로 반드시 끝난다.
- `Cancel(handle)`은 그 요청이 아직 현재일 때만 동작한다. `ReleaseIfCurrent(handle, s)`는 자기 요청이 아직 마지막 요청일 때만 화면을 되돌린다. 그래서 오래된 요청의 정리 코드가 다른 소유자의 새 암전을 풀지 않는다.
- 비활성화되면 진행 중인 요청을 `Cancelled`로 끝내고 투명하게 되돌린다. 전역 스케줄러는 없다.

## 낙하 복구 페이드 (`FallRecoveryFade`)

1단계 `IFallRecoveryTransition`에 연결한다. 복구 조건·안전 위치·자동 복구 중단 규칙은 바꾸지 않았고 연출 없이도 동작한다.

순서: 복구 시작(입력 제한·락온 해제) → 암전 0.25초 → **완전히 검을 때** 순간 이동·카메라 정렬 → 복원 0.25초 → 기존 입력 유지 0.2초 → 해제.

- 0.2초 유지는 복원이 끝난 뒤부터 센다(Q-058 메모대로). 순간 이동 뒤 입력이 풀리기까지 약 0.45초다. 측정: 암전 0.25초, 복원 0.26초(실시간), 복원 뒤 유지 0.22초(scaled).
- 검은 화면이 남지 않는 경로: 순간 이동 전 취소, 순간 이동 뒤 취소, 복구 실패(AfterTeleport가 호출되지 않음), 어댑터 비활성화, 페이더 비활성화, 씬 언로드. 어댑터는 자기 페이드 요청이 아직 화면을 맡고 있을 때만 되돌린다. 다른 소유자가 화면을 맡았으면 그대로 둔다.
- 기존 인터페이스만으로는 비활성화 취소를 알 수 없어서 `FallRecovery`에 최소 변경 두 가지를 넣었다. `RecoveryCancelled` 이벤트(`OnDisable`에서 진행 중 복구를 취소할 때)와 `Transition` 읽기 속성이다. 복구 알고리즘은 바꾸지 않았다.
- 어댑터를 끄면 자기 등록을 풀어 이후 복구는 연출 없이 동작하고, 다시 켜면 다시 등록한다.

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
| PlayMode | `DialogueRunnerTests` | 가상 키보드·게임패드: 완성→진행→종료, 점프 누수 없음, 시작 때 눌림·시작 프레임 입력, 자동 줄과 눌린 채 전환, 컷신 중 이동 차단, 게임패드·동시 입력, 포커스, 게임플레이 이동·점프, 수동 줄 거부, 소유권, 교체(입력 제한 끊김 없음), 모드 간 교체, 잘못된 교체, 재진입, 비활성화·파괴, 음성, 음성 자동 줄, timeScale 0, 표시 |
| PlayMode | `ScreenFadeTests` | unscaled 페이드·0초·음수, 교체·반전·오래된 소유자, 비활성화, 복구 페이드 순서·시간, 취소(순간 이동 전·후), 어댑터 비활성화, 다른 소유자, 실패 |
| PlayMode | `DialogueTextRenderTests` | 25줄 실제 TMP 렌더링(누락 글리프·글자 수), 화면 비율 4종 대화창 배치 |
| PlayMode | `Chapter0DialogueSceneTests` | 실제 초원 씬 배치(중복 없음, 참조, 정렬 순서), Ctrl+F10 샘플을 Space로 끝까지(점프 없음, OpeningSeen 그대로), Ctrl+F11 중 이동 |

## 알려진 한계

- 표시 문장 분리 규칙(Q-063), 음성 교체 규칙(Q-064), 게임플레이 수동 줄 거부(Q-065), 페이드 시간(Q-066), SPACE 안내 문구는 임시다.
- 한 번에 대사 하나만 재생한다(대사 대기열 없음). 숲 대사 중 토끼굴 상호작용 같은 경우는 해당 단계에서 `Interrupt`·교체로 처리한다(DD-037).
- 결합 문자 열은 코드 포인트마다 센다(위 유니코드 범위).
