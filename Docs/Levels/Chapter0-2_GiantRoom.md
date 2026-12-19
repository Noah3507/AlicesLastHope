# 챕터 0-2 거인의 방 맵 통합

- 작성: 2026-12-19, 브랜치 `feat/chapter0-step7-giant-room`(7-1 맵 통합·진입·실측). 7-2(진행 상태·상호작용·퍼즐·탈출)와 7-3(최종 검증)은 이 문서에 이어서 적는다.
- 근거: 사용자 7단계 최종 구현 요청서(2026-12-19), 사전 분석 `_Verification/GiantRoomAnalysis/GiantRoom_Package_Analysis.md`, 시험 Import 보고서 `_Verification/GiantRoomImportTest/GiantRoom_TrialImport_Report.md`(저장소 밖, 읽기 전용 참고)
- 관련 결정·질문: DD-074~DD-076, Q-048, Q-050, Q-085~Q-090

## Import 범위

| 구분 | 경로 | 내용 |
| --- | --- | --- |
| 포함 | `Assets/Alice project/GiantRoom_Map/**`, `3. Objects/GiantRoom/**`, `1. Scene/chapter 0-2_1_GiantRoomBF/**`, `Scripts/**`, `README_chapter0-2_GiantRoom.txt` | 패키지 `.meta`(GUID) 그대로. 약 620개 파일, 약 2.8GB |
| 신규 | `Assets/Alice project/Scripts/AliceArt.Runtime.asmdef` | 맵 런타임 스크립트를 별도 어셈블리로 묶는다(DD-075). 게임 런타임·에디터·PlayMode 테스트 asmdef가 참조 |
| 제외 | `GiantRoom_Map/Editor/GiantRoomMapImportCheck.cs` | 렌더링 레이어 이름 자동 변경과 색 공간 경고(U-10). 번호 기반 렌더링 레이어로 같은 결과가 나오는 것을 화면으로 확인 |
| 제외 | `README_GiantRoom_Map.txt` | 제외한 스크립트 안내 |
| Git LFS | `.gitattributes` 한 줄(`Meshes_Fix/**`) | 대용량 메시 폴더만 LFS(커밋 `84e09a0`). 전체 확장자 규칙은 바꾸지 않음 |
| 설정 | `ProjectSettings/EditorBuildSettings.asset` | 거인의 방 플레이 씬 1개 추가(index 2). 그 밖의 `ProjectSettings`·`Packages` 변경 없음 |

- 아트 원본 씬 `GiantRoom_Map/chapter 0-2_1_GiantRoom_Map.unity`는 수정하지 않는다.
- 공개 재배포 권한(맵 제3자 소재 포함)은 아직 확인 전이다(U-1). 확인 전에는 맵이 들어간 커밋을 원격에 push하지 않는다.

## 플레이 씬

`Assets/_Game/Scenes/Levels/Chapter0-2_GiantRoom.unity`: 메뉴 `AlicesLastHope/Levels/Build Chapter 0-2 Giant Room Game Scene` 또는 `GiantRoomSceneBuilder.BuildFromCommandLine`으로 아트 원본을 복제해 만든다.

- 빌더가 하는 일
  - `MapCamera` 끔(화면 카메라는 플레이어 카메라 1개, AudioListener 1개)
  - 맵 진행 노드 13개(`AliceInteractable` 8, `AliceTriggerZone` 4, `AliceProgressGate` 1) 목록을 로그로 남기고 모두 끔. 진행은 우리 시스템이 맡는다(맵 스크립트 판단표)
  - `GiantRoomRenderSetup.applyInEditor = false`(플레이 씬 사본만). 편집 중 품질 설정 파이프라인이 바뀌지 않게 하고 플레이 중에만 적용(DD-076)
  - 플레이어·카메라 리그를 `PlayerSpawn` (−17.00, −14.00, 38.60), yaw 184.5에 배치
  - GameFlow(`Chapter0Director`, `FallRecovery`+페이드, 도착 연출 `Chapter0Opening`, HUD, `PlayerInteractor`, `GiantRoomView`), HUD, Dev 도구 추가
  - 카메라: 후처리 켬, Volume Mask Default 포함, HDR 켬, 안티에일리어싱 없음, FOV 60, near 0.05
  - 빌드 전 품질 설정(파이프라인·LOD bias·이방성 필터)을 저장했다가 빌드 후 되돌린다
- 반복 실행: 같은 결과(오브젝트 순서만 다르고 fileID 집합은 같음), 누락 스크립트·참조 0
- 도착: 초원 토끼굴 → 3초 암전 → 거인의 방 로드 → 검은 화면 2프레임 유지(Q-085) → 착지음 자리 → 페이드 인 → GR-01~03 자동 컷신 대사 → 조작 → 첫 목표 "목표: 문을 열어 밖으로 나가자"
- 낙하 복구: `GiantRoom_FallRecovery.asset`, killHeight −20(바닥 −14에서 6m 여유). 그 밖의 값은 초원과 같다

## 맵 스크립트 판단표

| 스크립트 | 책임(실제 소스) | 중복·충돌 | 판단 | 근거 |
| --- | --- | --- | --- | --- |
| `AliceProgressNode`/`AliceLevelEvents` | 노드 완료·선행 조건, 전역 정적 이벤트 | 우리 진행 상태(GameSessionState·스테이지 진행)와 이중 기준이 된다 | 사용하지 않음(노드 끔) | 진행 상태는 한 곳에서만 정한다 |
| `AliceInteractable` | 3D 거리 반경 F 상호작용, 숨김/표시, UnityEvent | 우리 `Interactable`(수평 원기둥, 가림 판정, F 안내 UI)과 겹침 | 위치·반경만 참고(7-2에서 우리 대상 배치) | 판정 방식이 다르고 입력 경로가 둘이 된다 |
| `AliceTriggerZone` | 매 프레임 플레이어 위치로 상자 검사 | 우리 구역 판정과 겹침 | 위치·형상만 참고 | 같음 |
| `AliceProgressGate` | 선행 노드 완료 시 숨김/표시 | `Gate_DoorsChecked`가 `InvisibleWalls_DoorPath`를 숨김 | 끔. `GiantRoomView`가 같은 벽을 직접 제어 | 진행 상태에서 표시를 단방향으로 만든다 |
| `GiantRoomState` | 침수 전/후·다리 표시 전환(`SetState`) | 없음 | 단방향 표시 어댑터로 재사용(`GiantRoomView`가 호출) | 상태 → 표시만 하고 진행을 결정하지 않는다 |
| `GiantRoomRenderSetup` | 플레이 중 파이프라인 `GR_URP_Asset`·LOD bias·이방성 교체, 끝나면 복원 | `[ExecuteAlways]`라 편집 중에도 품질 설정을 바꿔 저장될 수 있다 | 재사용, 플레이 씬 사본은 `applyInEditor=false` | 외관 보존. 초원 복귀 시 복원 확인(테스트) |
| `GiantRoomAmbient` | 라이트 프로브 값 재계산 | 없음 | 그대로 | 외관 보존(재베이크 안 함) |
| `AlicePlanarMirror` | 거울·수면 반사(숨은 카메라, `Camera.main` 기준) | 없음 | 그대로 | 화면에서 반사 정상 확인 |
| `AliceOutsideBlurFeature`/`Zone` | 집 밖 흐림 렌더러 기능 | 없음 | 그대로(GR 파이프라인에만 등록) | `_AliceNoBackdropBlur` 1(방 안), 초원 복귀 시 0 |
| `AliceFireFlicker`, `AliceFXEditorPreview` | 난로 불빛, 편집 화면 미리보기 | 없음 | 그대로 | — |
| `GiantRoomMapImportCheck` | 렌더링 레이어 이름 변경 | 프로젝트 설정 변경 | 제외(U-10) | 번호 기반으로 같은 렌더 결과 |

## 마커·상호작용 대응표

좌표는 플레이 씬의 실제 값(빌더 로그)이다. README(chapter0-2) 3장과 다른 값은 "README와 다른 점"에 적었다.

| 맵 마커 | 월드 좌표 | 반경·크기 | 맵 선행 조건 | 우리 기능(7-2) | README와 다른 점 |
| --- | --- | --- | --- | --- | --- |
| `PlayerSpawn` | (−17.00, −14.00, 38.60) | — | — | 도착 스폰·재시작·낙하 대체 스폰 | 같음 |
| `StageExit` | (−16.60, −7.90, 0.60) | — | — | 탈출 연출 목표(U-8) | 같음 |
| `Interact_Door_Large` | (−16.60, −14.00, 4.00) | r 3.5 | — | 큰 문 조사 | 같음 |
| `Interact_Door_Small` | (−22.55, −14.00, 3.00) | r 3.0 | — | 작은 문 조사 | 같음 |
| `Gate_DoorsChecked` | — | — | 두 문 | 두 문 확정 → `GiantRoomView`가 초기 경로 벽 끔 | 같음 |
| `Dialogue_DeskArrival` | (6.60, −6.40, 5.20) | 15.0×2.0×7.2 | — | 작업책상 목표 지점 구역 | 같음 |
| `Dialogue_RulerNear` | (11.26, −5.98, 6.89) | 4.0×2.2×4.0 | — | 접이식 자 근처 구역 | 같음 |
| `Interact_Ruler` | (11.26, −6.98, 6.89) | r 2.2 | — | 접이식 자 줍기(`ENV_Ruler_01` 숨김) | 같음 |
| `Dialogue_TableArrival` | (−44.80, −7.90, 43.15) | 2.0×2.2×2.4, 회전 121° | — | 원형 탁자 앞 구역 | README (−44.60, −8.90, 43.60), 2.8×2.0×2.8 |
| `Interact_BridgePlacement` | (−44.80, −8.90, 43.15) | r 1.6 | 자 | 다리 놓기(`GiantRoom.PlaceBridge`) | README (−44.00, −8.55, 43.00) |
| `Event_BridgeCrossed` | (−39.30, −7.00, 39.82) | 2.0×1.2×2.0, 회전 117° | 다리 | 다리 건너편 진입(절망 컷신) | README (−41.60, −7.00, 41.20) |
| `Interact_Cookie` | (−36.82, −7.41, 38.09) | r 1.8 | 다리 건넘 | 쿠키 먹기 | README (−39.12, −7.41, 39.47) |
| `Interact_Potion` | (−36.45, −7.41, 38.51) | r 1.8 | 쿠키 | 물약 마시기 → 침수(`GiantRoom.Flood`) | README (−38.75, −7.41, 39.89) |
| `Interact_Teaspoon` | (−32.56, −7.89, 36.82) | r 2.4 | 물약 | 티스푼 줍기(`ENV_Teaspoon_02_Red_Flooded` 숨김) | README (−41.81, −7.90, 35.40) |
| `Interact_Teacup` | (−32.22, −7.67, 37.78) | r 2.4 | 티스푼 | 티컵 타기·탈출(U-8) | README (−41.92, −7.90, 33.36) |

- 투명벽은 모두 `Ignore Raycast`(레이어 2)의 트리거 아닌 BoxCollider다.
  - `InvisibleWalls_DoorPath`(콜라이더 3, `Wall_PathLeft`/`Right`/`Back`): 스폰 주변 통로 x −27.5 ~ −12.2, z 1.2 ~ 40.5. **초기 경로 벽**
  - `InvisibleWalls_Fireplace`(`Wall_FireplaceBlock`), `InvisibleWalls_RoundTable`(`Wall_TableRim_00~23`, 침수 전), `InvisibleWalls_RoundTable_Flooded`

## 초기 경로 투명벽

- `GiantRoomState`는 이 벽을 직접 켜고 끄지 않는다. 벽이 `DryState` 아래에 있어 침수 표시로 바뀌면 함께 꺼지고, 원래 게이트(`Gate_DoorsChecked`, 플레이 씬에서 끔)가 두 문 조사 뒤 숨긴다.
- 우리 쪽은 `GiantRoomView.Apply`가 진행 상태에 따라 `DoorPathWalls`를 명시적으로 켜고 끈다(초기: 켬). 개발 도구 Ctrl+Shift+O가 검수용으로 잠시 열고 다시 닫는다(실제 문 퍼즐 완료로 치지 않음, 진행 상태를 바꾸지 않음).

## 등산 경로 실측(U-2)

**방식**: PlayMode에서 실제 `Player.prefab`(CharacterController, 실제 `PlayerMovementTuning`)을 `ManualSimulation`으로 움직였다. 0.25m 높이맵으로 걷기·떨어지기·점프 후보를 만들고 최단 경로를 찾은 뒤, 그 경로를 실제 컨트롤러에 입력(이동 방향·달리기·점프 누름)으로 재생했다. 재생에서 실패한 점프는 금지하고 다시 찾았다. **사람이 직접 조작한 검증이 아니다.** 직접 조작 통과는 사용자 검수 항목이다.

- 적용 수치(변경 없음): 걷기 3.5, 달리기 6 m/s, 점프 높이 1m, 체공 0.7초(중력 16.33), 공중 가속 35 m/s², 계단 0.3m, 경사 45°, 캡슐 높이 1.65m
- 측정 코드는 임시 테스트였고 커밋하지 않았다(`_Verification/Step7/measure/src`). 결과 원문: `_Verification/Step7/measure/climb_routes.txt`

| 조건 | 도달 가능한 면 |
| --- | --- |
| 초기 경로 벽 켬(시작 상태) | 바닥만, 약 552 m²(통로 안). 책상·소파·탁자에 갈 수 없음 → 두 문 조사가 탐색 개방 조건이라는 기획과 맞음 |
| 초기 경로 벽 끔(두 문 조사 뒤 재현) | 약 3,349 m². 최고 y −4.44(주방 선반 물약병) |

### 바닥 → 작업책상: 통과(변경 없음)

출발: 통로 밖 바닥, 빨래 더미 `ENV_FabricPile_68` 앞 (−2.4, −14.0, 16.4) 부근. 모두 제자리 달리기 점프(도움닫기 없음).

| # | 출발 → 착지 | 높이 차 | 수평 거리 | 결과 |
| --- | --- | --- | --- | --- |
| 1 | FabricPile_68 → FabricPile_141 | +0.95 | 1.90 | 통과 |
| 2 | FabricPile_141 → FabricPile_123 | +0.91 | 0.90 | 통과 |
| 3 | FabricPile_123 → FabricPile_126 | +0.94 | 0.75 | 통과 |
| 4 | FabricPile_126 → FabricPile_090 | +0.99 | 1.58 | 통과 |
| 5 | FabricPile_090 → FabricPile_121 | +0.93 | 0.79 | 통과 |
| — | FabricPile_121 → `ENV_Desk_02` 윗면 (−0.9, −7.0, 7.4) | 걷기 | — | 도달 |

- 실패한 대안: FabricPile_090 → 책상 직접 점프(높이 +0.98, 수평 1.95)는 0.74m 낮게 떨어졌다. 위 경로로는 통과.
- 주의: 모든 점프가 높이 0.91~0.99m로 최대 점프 높이(1.0m)에 가깝다. 여유가 1~9cm라 사람이 조작하면 실패가 잦을 수 있다(Q-089).
- 재생 중 바닥 걷기 조향 1회 보정(같은 높이, 점프와 무관)

### 바닥 → 소파 → 원형 탁자 쪽: 소파·식탁 의자까지 통과, 탁자 윗면은 다리 필요

출발: 통로 밖 바닥, 책 더미 앞 (−29.9, −14.0, 25.4). 모두 달리기 점프.

| # | 출발 → 착지 | 높이 차 | 수평 거리 | 결과 |
| --- | --- | --- | --- | --- |
| 1 | 바닥 → `ENV_Book_Blue` | +0.57 | 0.56 | 통과 |
| 2 | Book_Blue → `Book_Heap7_02` | +0.71 | 2.15 | 통과 |
| 3 | Heap7_02 → `Heap5_04` | +1.00 | 1.68 | 통과 |
| 4 | Heap5_04 → `Heap6_05` | +0.64 | 1.60~2.93 | 통과 |
| 5 | Heap6_05 → `ENV_Sofa_02` 좌석 (y −10.6) | +0.45~0.63 | 1.60~3.02 | **소파 도달**(5회) |
| 6 | 소파 좌석 → `Book_Sofa_Blue` | +0.55 | 1.46 | 통과 |
| 7 | Book_Sofa_Blue → `Cushion_sofa_2` | +0.56 | 0.90 | 통과 |
| 8 | 쿠션 → 쿠션 위 | +0.97 | 0.90 | 통과 |
| 9 | 쿠션 → 소파 등받이 위 (y −7.09) | +0.98 | 1.46 | 통과 |
| 10 | 소파 위 → `ENV_DiningChair_01` (y −6.6) | +0.46 | 2.14 | 통과 |
| 11 | 의자 → `ENV_Kitchen_02` 조리대 (y −6.4) | +0.19 | 2.50 | 통과 |
| 12 | 조리대 → `ENV_DiningChair_02` (y −8.75, 다리 놓는 자리) | −2.37 | 5.51 | 통과(도움닫기 0.75m) |

- 원형 탁자 앞 `Dialogue_TableArrival`·`Interact_BridgePlacement` 자리(식탁 의자 2)까지 12회 점프로 도달했다.
- `ENV_RoundTable_03` 윗면(y −7.47 ~ −7.41)은 다리 없이 어떤 경로로도 닿지 않는다(탁자 둘레 투명벽 24조각, 높이 7.4m). 접이식 자 다리가 의도된 관문으로 보인다. 다리 콜라이더로 건너는 검증은 7-2에서 한다.
- 실패한 대안: 소파 → 책(수평 2.57m), 의자 → 조리대(3.69m) 등 먼 점프는 실제 물리에서 실패해 경로에서 뺐다.
- 결론: **원래 경로를 고칠 근거는 없다(U-2 보완 요청 없음).** 다만 높이 여유가 작은 점프가 많아 직접 플레이 난이도 확인이 필요하다(Q-089).

### 검수 지점(개발 도구)

`DevGiantRoomTools`(Editor·Development Build): Ctrl+Shift+J/K/L은 아래 바닥 출발 지점으로 순간 이동한다. 경로를 건너뛰지 않는다. 통로 밖이라 초기 경로 벽과 관계없이 오를 수 있지만, 정상 흐름 재현은 Ctrl+Shift+O(벽 열기)로 한다.

| 키 | 지점 | 위치 |
| --- | --- | --- |
| Ctrl+Shift+J | 책상 등산 출발(빨래 더미 앞) | (−3.2, −14.0, 17.6) |
| Ctrl+Shift+K | 소파 등산 출발(책 더미 앞) | (−29.0, −14.0, 25.9) |
| Ctrl+Shift+L | 식탁 아래 바닥(떨어진 뒤 재도전) | (−41.5, −14.0, 33.5) |

- 성능 측정 지점(`DevPerfBenchmark`, 실행 인자 `-alh-perfbench`): 스폰 (−17.0, −14.0, 38.6), 책상 윗면 `desk_top_overview` (2.5, −6.98, 6.5, `ENV_Desk_02`), 소파 등받이 위 `sofa_top` (−44.6, −7.05, 30.0), 거울 앞 바닥 `mirror_floor` (12.1, −14.0, 31.5)
- 자동 테스트(`Chapter0GiantRoomSceneTests`)가 위 7개 지점 모두 발밑 0.2m 안에 바닥이 있고 플레이어 캡슐이 겹치지 않는지 확인한다. 책상 지점은 처음 (−1.0, −7.0, 7.5)로 잡았으나 책상 가장자리 밖 빨래 더미 위라 윗면 탐색 후 옮겼다

## 침수 전후

`GiantRoomView.Apply(flooded: true, bridge: true)`로 표시만 바꿔 확인하고 초기 상태로 되돌렸다(씬 저장 안 함).

- 침수: `DryState` 끔, `FloodedState` 켬, 초기 경로 벽(DryState 아래) 꺼짐, 수면과 떠 있는 쿠션·책·의자 보임(대문 개방 모습은 7-2에서 확인)
- 수면 콜라이더·티스푼/티컵 도달성·대문 통과·대문 밖 컵 이동 경로는 7-2(U-8)에서 실제 이동으로 확인한다. 7-1에서는 표시 전환만 확인했다
- 복원: flooded false, bridge false, 벽 켬

## 렌더링·카메라

- 플레이 중 파이프라인 `GR_URP_Asset`, 초원으로 나가면 `PC_RPAsset`·`_AliceNoBackdropBlur` 0·초원 하늘로 복원(자동 테스트)
- 화면 카메라 1개, Main Camera FOV 60, near 0.05, far 5000(Cinemachine 렌즈 값, 초원과 같음), HDR 켬
- 거울: 실제 프레임이 지나면 방·문·천장이 반사된다(첫 렌더 직후 캡처에서는 반사 텍스처가 비어 검게 보였다. 가시성 갱신 뒤 정상)
- 흐림: 방 안에서 바깥 흐림 기능 켜짐(`_AliceNoBackdropBlur` 1). 바깥을 보는 RefCam(`door_view`, `stage2_cam`)은 하늘만 보인다(탈출 연출 때 다시 확인)
- 후처리: 볼륨 효과가 적용된 어두운 난로 조명. 원본 조명은 바꾸지 않았다
- FOV 60 대 40: 40은 캐릭터가 화면을 많이 가리고 주변 가구가 잘 안 보인다. 맵 RefCam(앨리스 눈높이)은 71.7이다. 60 유지를 추천(Q-086)
- near 0.05 대 0.2: 책 더미에 붙은 화면에서 차이를 찾지 못했다. 0.05 유지
- 캡처: `_Verification/Step7/measure/*.png`(01·02 스폰 FOV 60/40, 06·07 near, 08 거울, 20·21 RefCam, 30 침수)

## 성능 기초 측정

에디터 PlayMode, 1600×900 오프스크린 렌더+동기화 기준 참고값이다(빌드 측정은 7-3).

| 시점 | 렌더 중앙값 | p90 | 에디터 프레임 평균 | Batches | SetPass | 삼각형 |
| --- | --- | --- | --- | --- | --- | --- |
| 스폰(게임 카메라) | 21.6 ms | 29.7 ms | 24.5 ms | 401 | 57 | 10.3 M |
| 방 전경(alice_eye) | 13.7 ms | 17.3 ms | 15.8 ms | 201 | 70 | 4.2 M |
| 거울 시점 | 8.5 ms | 9.0 ms | 14.8 ms | 350 | 84 | 3.9 M |

- 로드 직후 첫 프레임 끊김 약 0.3~0.8초(Q-087). 도착 암전 중에 일어나 화면에는 보이지 않는다
- 스폰 시점이 가장 무겁다(난로 쪽 삼각형 1천만). 빌드에서 다시 측정한다

## 7-1 자동 테스트 결과 (2026-12-19)

| 실행 | 결과 | 기준(6단계) |
| --- | --- | --- |
| EditMode 전체 | 192/192 통과 | 186 + 새 6(`Chapter0GiantRoomDataTests`) |
| PlayMode 전체 | 474/474 통과 | 461 + 13(`Chapter0StageLoadControlledTests` 11 케이스, `Chapter0GiantRoomSceneTests` 2). 토끼굴 전체 흐름 테스트는 초원 재시작 확인에서 거인의 방 로드 확인으로 바뀌어 이름만 교체 |

- 앞선 전체 실행 1회는 473/474였다. 실패는 새 지점 검사가 스폰에 서 있는 플레이어 자신의 캡슐을 장애물로 센 테스트 문제였고, 이어서 책상 성능 지점이 책상 밖이던 것을 고쳤다. 게임 코드 결함은 없었다.
- 7-3에서 전체 회귀 2회와 Windows 빌드 측정을 한다. 7-1에서는 빌드를 하지 않았다.
