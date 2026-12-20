# 목표 안내 UI와 이동 튜토리얼 (챕터 0 4단계)

챕터 0 초원에서 오프닝이 끝나고 조작이 가능해지면 화면 상단 중앙에 "목표: 토끼를 쫓아가자"를 3초 표시하고, 왼쪽 아래에 기본 조작 안내 5개 항목을 함께 보여 준다. T키로 현재 목표를 다시 볼 수 있고, 이동 튜토리얼은 `trig_UI_off_halfway` 종료선을 처음 넘을 때 짧게 사라진 뒤 다시 나오지 않는다. 결정은 DD-056~DD-059, 미확정 사항은 Q-069~Q-074에 둔다.

근거를 다음처럼 구분한다.

| 구분 | 내용 |
| --- | --- |
| 기획 확정 | 목표 문구(DD-047 맞춤법), 상단 3초, T 재표시(원문), 튜토리얼 항목(이동·점프·달리기·카메라 회전·가운데 버튼 정면 복귀, DD-036), 종료 마커 `trig_UI_off_halfway`(A-09), 재등장 없음(A-14), 재시작 시 초기화(DD-038) |
| UI 디자이너 시안 | 양피지·키캡·마우스 이미지, 1920×1080 배치 좌표, 글자색, 튜토리얼 표시 순서(위→아래: 정면 복귀·회전·이동·달리기·점프), 컷신 대사 중 체력바 외 HUD 숨김 |
| 사용자 승인 | 4단계 구현 요청서(2026-12-18)의 동작 규칙, UI PNG 9개 공개 저장소 업로드(2026-12-18) |
| 임시값 | 목표 페이드 0.25 / 유지 2.5 / 페이드 0.25초, 튜토리얼 종료 페이드 0.3초, 종료선 방향·반폭·높이, 튜토리얼 받침 불투명도, 달리기 문구 "이동 중 달리기", 글꼴 크기 |
| 기술 선택 | 제한 시작 시 즉시 숨김·해제 후 자동 재표시 없음·새 목표 보류(최신 하나), 선분–평면 교차 판정, 순간 이동 제외, 표시 상태 기계 |
| 최종 디자인 검토 대상 | 최종 글꼴(Maru Buri·Cinzel), 최종 크기, 받침, 게임플레이 대사창과 튜토리얼 겹침(해결, DD-066), 양피지 축소·왼쪽 목표 추적 |

## 구성 요소

| 구성 요소 | 위치 | 역할 |
| --- | --- | --- |
| `Chapter0MeadowProgress` | `Scripts/Runtime/GameFlow/` | 단일 기준. `CurrentObjectiveId`, `MoveTutorialDone`. 값이 실제로 바뀔 때만 `ObjectiveChanged`, 처음 완료될 때만 `MoveTutorialCompleted`(구독자 예외 격리) |
| `Chapter0ObjectiveIds` / `Chapter0ObjectiveTexts` | 같은 파일 | 식별자(`c0.chase_rabbit`)와 표시 문구("목표: 토끼를 쫓아가자")를 분리한 고정 표. 표에 없는 식별자는 식별자 그대로 표시(개발 도구) |
| `ObjectiveDisplayTimeline` | `Scripts/Runtime/UI/` | 목표 표시 시간·알파 상태 기계(Hidden·FadeIn·Visible·FadeOut, 순수 C#) |
| `ObjectiveHudTuning` | `Scripts/Runtime/UI/`, 에셋 `Data/UI/ObjectiveHudTuning.asset` | 표시 시간 임시값(unscaled 초) |
| `ObjectiveView` / `MovementTutorialView` | `Scripts/Runtime/UI/` | 표시만(CanvasGroup 알파, 문구) |
| `Chapter0HudPresenter` | `Scripts/Runtime/GameFlow/`, 씬 `GameFlow` | 게임플레이 시작, 첫 목표 설정(없을 때만), T 입력, 제한 상태, 타이머, 튜토리얼, 켜짐·꺼짐 동기화, 재시작 |
| `Chapter0TutorialEndLine` | `Scripts/Runtime/GameFlow/`, 씬 `GameFlow/MoveTutorialEndLine` | 종료선 통과를 진행 상태에 직접 기록(표시 조정기가 꺼져 있어도 기록) |
| `HudObjectiveUiBuilder` | `Scripts/Editor/` | 스프라이트 가져오기 설정, 목표·튜토리얼 뷰 생성(GameHud 프리팹), 튜닝 에셋, 메뉴 `Tools/AlicesLastHope/Build Objective HUD + Chapter 0-1 Scene` |

퀘스트 관리자, 이벤트 버스, DontDestroyOnLoad는 두지 않았다.

## 표시 조건 (자유 조작)

다음을 모두 만족할 때만 목표·튜토리얼을 보이고 T를 받는다. 하나라도 깨지면 둘 다 즉시 숨기고 목표 타이머를 끝낸다.

- `Chapter0Director.HasGameplayStarted`, 디렉터 `isActiveAndEnabled`
- `!IsRestarting`, `!IsLoadRequested`
- `!GameplayInputGate.IsBlocked`(오프닝, 컷신 대사, 낙하 복구, 개발용 제한 A/B)
- GameHud 활성

`IsBlocked` 조회는 파괴된 소유자를 정리하며 `Released`를 낼 수 있다. 표시 조정기는 이 알림에서 T 가드만 걸고, 표시 여부는 매 프레임 조건을 다시 평가한다. 그래서 `Released` 직후 같은 프레임에 다른 `Block`이 걸리는 재진입도 숨김을 유지한다. `RestartFailed`에 기대지 않는다(로드 전 취소는 이 이벤트를 내지 않음): 재시작 플래그를 매 프레임 확인한다.

게임플레이 대사(입력 제한 없음)는 목표를 유지하고 T도 받는다. 컷신 대사는 입력을 막으므로 HUD를 숨긴다(UI 시안: 체력바 외 HUD 숨김, 체력바는 아직 없음).

**정책 변경(사용자 승인 2026-12-19, DD-066)**: 게임플레이 대사가 실제로 진행 중이면(`DialogueRunner.IsPlaying` 그리고 `CurrentMode` = Gameplay) 이동 튜토리얼 전체와 F 안내의 최초 상호작용 튜토리얼 줄만 숨긴다. 목표 자동 표시·T 재표시, 이동·카메라, F 안내와 실행은 유지하고 입력 제한도 걸지 않는다. 완료 상태는 바꾸지 않는다(대사 중 종료선 통과는 정상 완료). 대사가 끝나면(정상 종료·중단·교체 뒤 종료) 미완료 튜토리얼만 다시 보인다. 컷신 대사·컷신은 앞으로 체력바를 포함한 모든 일반 HUD를 숨긴다(체력바·물약·전투 HUD는 아직 없고 구현 때 따른다). 표시 조정기는 매 프레임 실행기 상태를 읽으므로 이벤트 순서와 무관하다.

## 목표 안내

- 게임플레이가 시작되면(오프닝 완료 또는 Direct 시작) 목표가 없을 때만 `ChaseRabbit`을 설정한다. 이 변경 알림으로 3초 표시한다. 제한 중이면 보류했다가 풀린 뒤 표시한다.
- 총 시간 3초 = 페이드 인 0.25 + 유지 2.5 + 페이드 아웃 0.25(임시, Q-069). UI가 숨겨져도 목표 데이터는 그대로다.
- T(`Player/ShowObjective`)는 현재 목표를 다시 3초 표시한다. 다시 누르면 마지막 유효 입력부터 3초로 다시 센다.
  - 페이드 인 중: 현재 알파에서 계속 올라간다.
  - 유지 중: 알파 1 유지(깜빡임 없음).
  - 페이드 아웃 중: 현재 알파에서 다시 올라간다. 다시 올라가는 시간은 3초 안에 포함된다.
- 시간은 프레임 수가 아니라 unscaled 초다. 한 프레임에 큰 dt가 들어와도 남은 시간 기준으로 바로 맞는 상태가 된다.
- 제한 정책(기술 선택): 제한이 시작되면 즉시 숨기고 타이머를 끝낸다. 풀려도 이전 목표를 자동으로 다시 보이지 않는다. 제한 중에 바뀐 새 목표는 최신 하나만 보류했다가 풀린 뒤 표시한다. 목표 없음으로 바뀌면 즉시 숨긴다.

### T 입력 계약

- `Assets/InputSystem_Actions.inputactions`의 Player 맵에 `ShowObjective`(Button, `<Keyboard>/t`, Keyboard&Mouse)를 추가했다. 게임패드 바인딩은 없다. 다른 액션·바인딩은 바꾸지 않았다. `Keyboard.current.tKey`를 직접 읽지 않는다.
- 누른 프레임에만 한 번 처리한다(누르고 있어도 반복 없음, 같은 프레임 중복 소비 없음).
- 자유 조작이 아닐 때의 T는 무시하고 저장하지 않는다.
- 점프와 같은 `JumpReleaseGuard`로, 제한·비표시 상태를 지나 누르고 있던 T는 뗀 뒤 다시 눌러야 한다. 해제 프레임(`GameplayInputGate.LastReleaseFrame`)의 T도 무시한다.

## 이동 튜토리얼

- 다섯 항목을 동시에 표시한다. 완료는 항목별이 아니라 종료선 통과 하나로 판정한다.
- 완료되면 0.3초 페이드 아웃(임시, Q-069)한다. 완료 문구와 소리는 없고 다시 나오지 않는다. 되돌아가 다시 지나가도 변화가 없다.
- 낙하 복구·컷신 중에는 숨기고, 조작이 돌아오면 미완료일 때 다시 보인다. 스테이지 재시작은 새 진행 상태라 처음부터 다시 보인다.
- 달리기는 Shift를 누른 채 이동할 때만 동작하므로 문구를 "이동 중 달리기"로 했다(임시, Q-072).

### 종료선 (`trig_UI_off_halfway`)

아트 마커는 수정하지 않는다. 빌더가 마커 위치에 `MoveTutorialEndLine` 오브젝트를 따로 만든다.

Unity 측정(게임 씬, 2026-12-18, 임시 측정 스크립트로 일괄 실행):

| 항목 | 값 |
| --- | --- |
| 마커 | `Meadow/trig_UI_off_halfway`, 위치 (2.10, 2.89, −3.29), 회전 0, 스케일 2.8×1.4×2.8(빈 Transform, 콜라이더·렌더러 없음) |
| 마커 위치 변화 | 계획서·명세서의 약 (−4.88, 2.26, −3.29)와 다르다. 현재 아트 씬 기준으로 시작점에서 x 방향 약 36.5m, 시작–토끼굴 거리의 약 50% |
| 지면 높이 | 마커 x에서 1.86m. 회랑 단면 +z 쪽으로 낮아짐(벽 근처 약 1.3m), −z 쪽으로 높아짐(약 2.2m) |
| 회랑 경계 | 마커 x, 높이 1m에서 +z 투명벽 `L_36`까지 6.78m, −z 투명벽 `R_38`까지 5.22m(Ignore Raycast 레이어, 높이 약 4m). 회랑 폭 약 12m |
| 진행 방향 | 두 벽을 잇는 선에 수직, 시작(+x)→토끼굴(−x): yaw 약 266° |
| 플레이어 | CharacterController 높이 1.65, 반지름 0.25, 발 기준 위치. 점프 높이 1m, 걷기 3.5m/s, 달리기 6m/s |
| 우회 경로 | 도로 양쪽 투명벽(L·R·Pocket)과 양 끝 벽(End_West·End_East)이 이어져 있어 마커 x를 지나지 않고 토끼굴로 갈 수 없다. 벽 높이(약 4m)는 점프(1m)로 넘을 수 없다 |

판정(기술 선택): 이전 프레임 위치 → 현재 위치 선분이 마커를 지나는 수직 평면을 뒤에서 앞으로 넘고, 교차점이 오른쪽(+z) 8m·왼쪽(−z) 6.5m 반폭, 마커 높이 −3m~+3.5m 안이면 완료한다(임시값: 측정 벽 거리 + 여유, 점프 포함). 선분 판정이라 저fps의 큰 이동도 놓치지 않는다. 큰 이동은 제외하지 않는다. `PlayerController.Teleported`(낙하 복구·개발 도구)는 이전 위치를 새 위치로 바꿔 넘은 것으로 보지 않는다. 뒤로 넘는 것은 무시한다.

## HUD 배치

- 기존 GameHud Canvas·CanvasScaler(1920×1080, Match 0.5)를 그대로 쓴다. 새 Canvas·EventSystem·GraphicRaycaster는 없다. 모든 Image·TMP의 Raycast Target은 꺼져 있다.
- 형제 순서: `ObjectiveView` → `MovementTutorialView` → `ScreenFader` → `DialogueView`. 목표·튜토리얼은 암전 아래라 오프닝 암전 위로 보이지 않는다. DialogueView 순서는 그대로다.
- 좌표는 UI 시안(1920×1080, 왼쪽 위 기준)을 그대로 옮겼다.
  - 양피지: (640, 36) 640×168, 원본 1280×336의 정확히 절반이라 원본 비율 그대로 그린다(9-slice 경계 216/122는 폭 조정에 대비해 스프라이트에만 설정).
  - 목표 제목 중심 (976, 100) 36px 진갈색, 안내 "T키로 목표 다시 확인" 중심 (976, 139) 24px(빌더 상수 `ObjectiveTitleCenterY`·`ObjectiveHintCenterY`). 장 표시(976, 80)는 이번 범위가 아니라 두지 않았다.
  - 최종 정렬 수정(2026-12-18, 사용자 피드백): 시안 좌표 (976, 120)·(976, 159)는 제목만 양피지 가운데에 두어 제목+안내 묶음이 아래로 치우쳤다. 두 글자를 같은 간격(39px)으로 20px 올려 묶음을 양피지 안쪽 영역 가운데에 맞췄다. 상세는 아래 "양피지 글자 정렬"을 본다.
  - 튜토리얼 영역 왼쪽 아래 480×440. 휠 클릭 마우스 중심 (141, 672), 마우스 이동 (141, 745), W (116, 790)·A (61, 845)·S (116, 845)·D (171, 845) 각 50×50, Shift (124, 909) 97×43, Space (89, 965) 132×43. 글자 28px, 왼쪽 정렬 x 245, 중심 y 672·745·868·929·985.
  - 밝은 초원에서 읽히도록 튜토리얼 뒤에 검은 반투명 받침(알파 0.55, 임시, Q-073)을 두었다.
- 글꼴은 기존 UiFontSet(Noto Sans KR Regular·Bold)이며 TMP 폰트 에셋을 새로 만들거나 다시 만들지 않았다. 목표·안내·튜토리얼 문구는 프리팹·씬의 TMP 글자에 넣지 않고 데이터(`Chapter0ObjectiveTexts`, `MovementTutorialView.labelTexts`)로 두어 실행 중에 채운다. 글자를 에셋에 넣으면 Editor에서 초원 씬을 열기만 해도 동적 폰트 에셋에 글리프가 생겨 폰트 에셋이 바뀐다(전체 EditMode에서 `FontAssets_AreDynamicMultiAtlas_ClearedOnBuild` 실패로 발견, 수정 후 `HudPrefab_ObjectiveAndTutorialText_AreEmptyInAsset_LabelsAreData`로 고정). 그래서 Scene 뷰에서는 문구가 보이지 않는다. 키캡 영문은 이미지에 인쇄된 글자를 쓴다. 가장 작은 글자는 24px(1920 기준 18px 이상)이다.

### 양피지 글자 정렬 (최종 수정, 2026-12-18)

양피지 PNG·크기·위치, 문구, 색, 글꼴·크기, 계층, 3초 페이드, T 동작, 화면 비율 처리는 바꾸지 않았다. 바꾼 것은 두 TMP의 세로 위치뿐이다(그룹 RectTransform 추가 없음).

| 항목 | 수정 전 | 수정 후 |
| --- | --- | --- |
| Parchment | 앵커·피벗 (0.5, 1), anchoredPosition (0, −36), 640×168 | 같음 |
| Title(TMP, 36px Bold) | 앵커 (0.5, 1), 피벗 (0.5, 0.5), anchoredPosition (16, −84), 520×48 | anchoredPosition (16, **−64**), 나머지 같음 |
| RecallHint(TMP, 24px Regular) | 앵커 (0.5, 1), 피벗 (0.5, 0.5), anchoredPosition (16, −123), 520×34 | anchoredPosition (16, **−103**), 나머지 같음 |
| 제목–안내 중심 간격 | 39px | 39px(유지) |
| 렌더링 글자 영역(1920×1080 화면 y, 실제 캡처 측정) | 제목 106~137, 안내 150~170, 묶음 106~170(중심 138) | 제목 86~117, 안내 130~150, 묶음 86~150(중심 118) |
| 안쪽 테두리선까지 여백(위 57 / 아래 180) | 위 49px, 아래 10px | 위 29px, 아래 30px |

- 실제 글자 배치 영역: PNG(1280×336, 화면에 절반 크기)의 알파 영역은 y 11~322(화면 41~197)다. 장식 테두리 안쪽 선이 원본 y ≈ 38, 288(화면 ≈ 55~57, 180)에 있어 그 사이(화면 약 57~180, 중심 약 118.5)를 글자 영역으로 보았다. 가로는 왼쪽 밀랍 봉인(화면 x 약 640~715)과 오른쪽 모서리 장식을 피하는 기존 x 중심 976·폭 520을 그대로 쓴다(글자 끝 x 약 812~1140, 봉인과 겹침 없음).
- 측정 방법: 같은 임시 캡처 테스트(커밋하지 않음)로 같은 카메라·해상도·상태에서 수정 전(HEAD `1e531a9`)과 수정 후를 찍고, 양피지 가운데 열의 어두운 글자 픽셀 행을 셌다. 캡처: `C:\UnityProjects\_Verification\Chapter0Step4\fix1\before\`, `...\fix1\after\`(저장소 밖, 02 오프닝 직후, 04 T 재표시, 05 밝은 배경, 06 어두운 숲, 10a~10e 16:9·4:3·16:10·21:9·1280×720).
- 확인: 모든 비율에서 글자가 테두리·봉인과 겹치지 않고 잘리지 않는다. 튜토리얼 HUD는 수정 전과 같다.
- 사용자 최종 UI 검수 통과(2026-12-18, 수정 후 5항목). 최종 글꼴(Q-070)·크기·받침(Q-073) 등 정식 UI 디자인은 이후 작업으로 남는다.

## UI 에셋

원본: UI 디자이너가 전달한 UI 묶음(ZIP)을 저장소 밖 검증 폴더(`C:\UnityProjects\_Verification\Chapter0Step4\ui_extract\기본 UI\`)에 풀고 실제 쓰는 PNG 9개만 가져왔다. 픽셀은 수정하지 않았다. ZIP·HTML·미리보기·아틀라스·배경은 가져오지 않았다. 공개 저장소 업로드는 사용자가 승인했다(2026-12-18). `*.png`는 Git LFS(DD-026)다.

가져오기 설정: Sprite (2D and UI), Single, Alpha Is Transparency, Alpha Source Input, NPOT None, 밉맵 없음, Max Size 2048(축소 없음), Compression High Quality, sRGB, Clamp, Bilinear, Pixels Per Unit 100.

| 원본(ZIP 내부) | 해상도 | SHA-256 | Unity 경로 |
| --- | --- | --- | --- |
| 퀘스트/UI_QuestParchment_01.png | 1280×336 | de98880751aac81b32bc0bef984a5a03c6e969cbf28be28d655210ed492048ef | Assets/_Game/UI/Sprites/Objective/UI_QuestParchment_01.png |
| 조작/UI_MoveKey_01.png (W) | 64×64 | d8501b814a00c05d81fb9e6efbbe7da9713e568e5d88f4c999cb66a4e6e270da | Assets/_Game/UI/Sprites/Controls/UI_MoveKey_01.png |
| 조작/UI_MoveKey_02.png (A) | 64×64 | 395e100c4081c37bd0e08bbf9a74dccff48c93f4c8b0edbc8724573caa50c8e5 | Assets/_Game/UI/Sprites/Controls/UI_MoveKey_02.png |
| 조작/UI_MoveKey_03.png (S) | 64×64 | c8a9ed4257be37c833cb587b8e4147522910571ef478d4ceed4099b9825c4f34 | Assets/_Game/UI/Sprites/Controls/UI_MoveKey_03.png |
| 조작/UI_MoveKey_04.png (D) | 64×64 | 96221f775a85dbf768c6b85cef05600c18256eef00d1d10902735e96d7ff6fe2 | Assets/_Game/UI/Sprites/Controls/UI_MoveKey_04.png |
| 조작/UI_ActionKey_01.png (Shift) | 146×64 | e4fbf42b6bb647a07880f2fcec07c931547649c59e56ae7b145c2225c4f2231e | Assets/_Game/UI/Sprites/Controls/UI_ActionKey_01.png |
| 조작/UI_ActionKey_02.png (Space) | 196×64 | 36522ca8a5064f85836c40ccf03c8222b06fba53c67d66a64a0d1a218ab9327d | Assets/_Game/UI/Sprites/Controls/UI_ActionKey_02.png |
| 조작/UI_Mouse_02.png (마우스 이동) | 64×64 | f320865022f15a89959bfdce94eb8fec66e1fab285819b3e35d6eae968247703 | Assets/_Game/UI/Sprites/Controls/UI_Mouse_02.png |
| 조작/UI_Mouse_04.png (휠 클릭) | 64×64 | 62e42631c8a52ca882e86e2d8afab36866106b41c15092b466f13f9d5dfb1bd6 | Assets/_Game/UI/Sprites/Controls/UI_Mouse_04.png |
| 조작/UI_ActionKey_03.png (F, 5단계 상호작용 안내) | 64×64 | af39a581bffe51bfe780b2fdd20c04b5145621eebc8ea62e4c1c332c32fdba2c | Assets/_Game/UI/Sprites/Controls/UI_ActionKey_03.png |

가이드는 `UI_Mouse_04`를 "휠 클릭 락온"으로 부르지만, 가운데 버튼은 락온 대상이 없을 때 카메라 정면 복귀다(DD-022). 그래서 레이아웃 시안대로 "카메라 정면 복귀" 안내에 썼다.

## 빌더와 재생성

- `Tools/AlicesLastHope/Build Objective HUD + Chapter 0-1 Scene`(명령줄 `AlicesLastHope.Editor.HudObjectiveUiBuilder.BuildHudAndSceneFromCommandLine`)은 스프라이트 설정 → 튜닝 에셋(없을 때만) → GameHud 프리팹 → 초원 게임 씬 순서로 다시 만든다. 폰트 에셋은 만들지 않는다.
- `DialogueUiBuilder.BuildAll`도 같은 뷰를 만든다. 프리팹을 다시 만들면 씬의 인스턴스 참조가 바뀔 수 있으므로 씬도 다시 만든다.
- 다시 실행해도 표시 조정기·종료선·뷰가 하나씩만 생기고 누락 스크립트·빈 참조가 없음을 PlayMode 테스트가 확인한다. 원본 아트 씬과 Dev 씬은 바꾸지 않는다.
- 개발 도구(Ctrl+F9 진행 상태 설정)는 코드 변경 없이 진행 상태 알림으로 화면에 반영된다(튜토리얼 페이드 아웃, 시험 목표 식별자 표시). 새 키는 없다.

## 테스트

- EditMode `ObjectiveHudLogicTests`(20): 식별자·문구 표, 진행 상태 알림(중복 없음, 예외 격리), 표시 상태 기계(전체 주기, 페이드 인·유지·페이드 아웃 중 재표시, 큰 dt, 숨김, 0초), 튜닝 기본값, 종료선(중앙 걷기·달리기, 비대칭 가장자리, 점프 높이, 멈춤·되돌아가기·평행, 저fps 큰 걸음, 재통과), T 액션 바인딩.
- EditMode `DialogueAssetTests.ExistingPlayerAndUiMaps_AreUnchanged`: Player 액션 목록에 `ShowObjective`만 추가로 기대하도록 바꿨다(다른 검사는 그대로).
- PlayMode `Chapter0GameFlowSceneTests.Restart_ReloadsScene_ResetsProgress_KeepsOpening_SpawnsAtStart`: 재시작 뒤 새 씬의 게임플레이가 시작되면 표시 조정기가 첫 목표를 다시 설정하므로(DD-056), "목표 없음" 단언을 "게임플레이 시작 전이면 없음, 시작 후면 첫 목표"로 바꾸고 새 진행 상태 객체인지 확인을 더했다. 다른 진행 상태 초기화 단언은 그대로다.
- PlayMode `Chapter0ObjectiveHudSceneTests`(16, 실제 씬·실제 Input Actions·가상 키보드): 씬 구성(한 번씩 연결, 그리기 순서, Raycast·Canvas, 스프라이트·문구·글꼴·글리프·최소 크기, 마커 불변, 누락 스크립트·빈 참조 없음), 오프닝 경로(오프닝 중 숨김 → 완료 후 약 3초 표시), T(반복 없음·다시 누르면 총 시간 재시작·페이드 아웃 중 현재 알파에서 복원), 제한 중 T 무시·저장 안 함·누른 채 해제 무시·해제 프레임 무시, 제한 즉시 숨김·자동 재표시 없음, 새 목표 보류(최신 하나, Released→Block 재진입), 파괴된 소유자 정리, 게임플레이 대사 유지·컷신 숨김, 낙하 복구 숨김·복귀, 종료선(순간 이동 제외, 멈춤·되돌아가기, 가장자리·저fps 큰 걸음, 실제 W 입력과 점프로 왼쪽 가장자리 통과, 표시 조정기 꺼짐 중 기록), 늦게 켜진 표시 조정기, 재시작 초기화, Ctrl+F9 반영.

## 화면 확인 (Unity Editor, 2026-12-18)

임시 캡처 테스트(커밋하지 않음)로 실제 씬의 메인 카메라와 GameHud를 RenderTexture에 그려 저장했다. 캡처 동안에만 Canvas를 Screen Space - Camera로 바꿨다(CanvasScaler 계산은 같음). 저장 위치는 저장소 밖 `C:\UnityProjects\_Verification\Chapter0Step4\shots\`다.

1 오프닝 중 숨김(암전) · 2 오프닝 직후 목표+튜토리얼 · 3 3초 뒤 목표 사라짐(튜토리얼 유지) · 4 T 재표시 · 5 밝은 흙길 · 6 어두운 숲 · 7 종료선 바로 앞 · 8 종료선 통과 후 튜토리얼 사라짐 · 9 게임플레이 대사와 HUD 동시 표시 · 10 16:9(1920×1080, 1280×720)·4:3(1440×1080)·16:10(1728×1080)·21:9(2520×1080).

확인 결과: 모든 비율에서 양피지는 상단 중앙, 튜토리얼은 왼쪽 아래에 잘림 없이 표시된다. 글리프 누락은 없다. 밝은 초원에서 튜토리얼 글자는 받침(0.55)으로 읽힌다. 게임플레이 대사창(임시 디자인, 화면 폭 14~86%)이 튜토리얼 글자 일부와 겹친다(Q-071). 캡처는 HUD 문구를 실행 중에 채우도록 바꾸기 전 빌드로 찍었다. 바뀐 것은 문구를 넣는 시점뿐이고 배치·문구는 같으며, 실행 중 문구는 PlayMode 테스트가 확인한다.

## 사용자 직접 플레이 체크리스트

사용자가 Editor에서 직접 플레이로 확인했다(2026-12-18, PR #17 `1e531a9` 기준). 기능 항목은 모두 통과했다. 마지막 항목(실제 UI 크기·위치·가독성)은 양피지 글자 정렬 수정 후(`541972a`) 사용자 최종 UI 검수 5항목(제목·안내 위아래 균형, 양피지 크기·위치 불변, 두 문구 정확, T·3초 표시 유지, 튜토리얼 HUD 의도치 않은 변화 없음)을 통과했다. 사용자가 기능 검수·교차 검수 결과와 함께 승인하고 PR #17 병합을 승인했다. 개발 키 Ctrl+F6/F7로 낙하시킨 일반 낙하 중에도 T가 동작하는 것은 자유 조작 정책(DD-056)에 맞는 동작으로 확인했다(수정 대상 아님).

- [x] 오프닝 중 목표 및 이동 튜토리얼이 보이지 않는지.
- [x] 오프닝 종료 후 첫 목표가 자동 표시되는지.
- [x] 목표 문구와 T키 안내가 정확한지.
- [x] 목표가 페이드 포함 약 3초 후 사라지는지.
- [x] T키로 다시 표시되는지.
- [x] 표시 중 T키를 누르면 시간이 초기화되는지.
- [x] T키를 길게 눌러도 반복 표시되지 않는지.
- [x] 페이드 아웃 중 T키를 눌러도 깜빡임이 없는지.
- [x] 다섯 조작 안내가 동시에 표시되는지.
- [x] 이동, 점프, 달리기, 카메라 조작을 해도 개별 항목이 사라지지 않는지.
- [x] 휠 클릭 안내가 실제 카메라 정면 복귀 동작과 일치하는지.
- [x] 종료 마커 중앙 통과 시 튜토리얼이 사라지는지.
- [x] 종료 마커 양쪽 가장자리에서도 완료되는지.
- [x] 점프 또는 달리기 중 통과해도 완료되는지.
- [x] 뒤로 돌아가도 튜토리얼이 다시 나타나지 않는지.
- [x] 완료 전 낙하 복구 시 숨김 및 복구가 정상인지.
- [x] 완료 후 낙하 복구 시 재등장하지 않는지.
- [x] 조작 제한 중 T키가 작동하지 않는지.
- [x] 조작 제한 해제 후 새 T키 입력이 정상 작동하는지.
- [x] 스테이지 재시작 후 목표 및 튜토리얼이 초기화되는지.
- [x] 기존 오프닝, 대사, 이동, 점프, 카메라가 정상인지.
- [x] 실제 UI의 크기, 위치 및 가독성이 적절한지. — 정렬 수정 후 사용자 최종 UI 검수 통과

## 알려진 한계와 후속

- Q-069 표시 시간 임시값, Q-070 최종 글꼴, Q-071 게임플레이 대사창과 튜토리얼 겹침, Q-072 튜토리얼 순서·달리기 문구, Q-073 최종 크기·받침, Q-074 양피지 축소·왼쪽 상시 목표.
- 독립 교차 검수(Claude 채팅, 2026-12-18): 병합 차단 결함 없음. 지적 사항은 이 문서의 임시 표기 N-1~N-6과 3단계 검수 표기(N-1·N-4 등)가 겹치지 않도록 "4단계 교차 검수 C4-1~C4-6"으로 적는다.
  - C4-1(처리): 새 HUD 문구 글리프 누락 테스트 `DialogueTextRenderTests.ObjectiveHudTexts_RenderWithoutMissingGlyphs` 추가(실제 원본 글꼴, 목표·안내·튜토리얼 5개 문구를 각 TMP 역할 글꼴로 렌더링). 기존 `Chapter0ObjectiveHudSceneTests`의 씬 글꼴 `HasCharacters` 검사는 그대로 둔다.
  - C4-2(처리): `Docs/Levels/Chapter0-1_Meadow.md`·명세서의 종료 마커 좌표를 실측 (2.10, 2.89, −3.29)로 정정. 마커와 판정 로직은 바꾸지 않았다.
  - C4-3(후속, 9단계): 재시작 실패·화면 비율 자동 테스트 추가는 9단계 안정화에서 다룬다.
  - C4-4(후속, 7단계, Q-071): 게임플레이 대사와 튜토리얼 겹침은 7단계에서 다시 본다. 대사 중 튜토리얼을 숨기는 정책은 승인 없이 넣지 않는다. → 2026-12-19 사용자 승인으로 5단계 PR #18에서 처리(DD-066, Q-071 해결).
  - C4-5(유지): `Configure` 접근 범위는 그대로 둔다.
  - C4-6(기존 부채): 폰트 테스트 환경 문제는 [게임 흐름 기술 부채 E](GameFlow.md#기술-부채)로 유지한다. 최종 수정 후 빈 씬 시작 전체 EditMode 통과로 새 폰트 회귀가 없음을 확인했다.
- Q-072 달리기 문구 "이동 중 달리기", Q-073 받침 55%는 그대로 둔다. 최종 글꼴과 UI 디자인은 이후 작업이다.
- 후속 작업(범위 밖): 체력바·물약·재화·인벤토리 HUD, F키 상호작용 안내(5단계), 대화 UI 재디자인(하단 DIM 자막), 최종 UI 크기 조정.

## 거인의 방 목표 (7-2, DD-078)

| 목표 ID | 문구 | 시점 |
| --- | --- | --- |
| `c0.gr.open_door` | 목표: 문을 열어 밖으로 나가자 | 도착(7-1) |
| `c0.gr.find_way` | 목표: 문을 열 방법을 찾아보자 | 두 문 조사 뒤 |
| `c0.gr.find_bridge` | 목표: 다리로 쓸 만한 물체를 찾자 | 분기 ① 탁자 먼저 |
| `c0.gr.take_ruler` | 목표: 접이식 자를 챙기자 | 분기 ③ 자를 보고 탁자 |
| `c0.gr.return_to_table` | 목표: 다시 탁자 앞으로 돌아가자 | 분기 ① 자 획득 |
| `c0.gr.find_crossing` | 목표: 자를 이용해 건널 수 있는 곳을 찾자 | 분기 ②·③ 자 획득 |
| (없음) | — | 다리 ~ 절망(Q-096) |
| `c0.gr.eat` | 목표: 배를 채우자 | 절망 뒤 |
| `c0.gr.drink` | 목표: 음료수를 마시자 | 쿠키 뒤 |
| `c0.gr.get_out` | 목표: 문 밖으로 나갈 방법을 찾아보자 | 침수 뒤 |

목표는 `GiantRoomProgress.DeriveObjective()`가 진행에서 계산해 디렉터 진행 상태에 넣고, 표시 조건(입력 제한·컷신 대사 중 보류, 3초 표시)은 기존 규칙을 그대로 쓴다. 획득 알림·튜토리얼 안내는 `Chapter0HudPresenter.ShowNotice` 채널(`StageNoticeView`, 거인의 방 별도 캔버스)로 보낸다.

## 긴 목표 문구 맞춤 (7-2 사용자 검수, DD-084)

검수에서 "목표: 자를 이용해 건널 수 있는 곳을 찾자"(36px, 줄바꿈 없음·넘침 허용)가 밀랍 봉인과 오른쪽 장식 위로 넘쳤다. 프리팹·양피지 아트·위치는 그대로 두고 `ObjectiveView.SetText`가 문구를 맞춘다.

| 조건 | 배치 |
| --- | --- |
| 36px로 안전 폭 500px 안 | 기존 승인 배치 그대로(제목 36px 한 줄, 안내 위치 같음) |
| 넘치면 | 같은 한 줄로 30px까지 1px씩 줄임 |
| 30px로도 넘치면 | 가운데에 가까운 띄어쓰기("목표:" 바로 뒤 제외)에서 두 줄, 28→24px, 제목 칸 82px(가운데 같음), 안내 21px 아래로 |
| 24px 두 줄로도 넘치면(현재 없음) | 칸 안 자동 줄바꿈·말줄임 |

- 안전 영역(양피지 왼쪽 위 기준): 가로 80~605px(봉인 끝 약 75, 오른쪽 안쪽 테두리 약 620), 세로 21~144px(안쪽 테두리선). `Text`는 줄바꿈 없는 원래 문구를 돌려준다.
- 등록 목표 10종: 8종 기존 배치, `c0.gr.find_crossing` 30px·`c0.gr.get_out` 32px 한 줄. 잉크 영역 기준 제목–안내 간격 약 10px(한 줄), 15px(두 줄 시험 문구). PlayMode 테스트가 모든 등록 문구를 검사한다.
- 화면비 16:9·16:10·4:3·21:9·1280×720 캡처: `C:\UnityProjects\_Verification\Step7_2\shots`.
