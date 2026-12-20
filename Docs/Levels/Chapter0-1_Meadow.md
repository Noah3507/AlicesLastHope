# 챕터 0-1 초원 맵 통합

- 작성: 2026-12-11, 브랜치 `level/chapter-0-1-integration`
- 원본 패키지: `Alice_chapter0-1.unitypackage` (358,554,702 bytes, 140개 항목, SHA-256 `d7949c53…f745`)
- 참고: 독립 검수 보고서 `_Verification/Chapter01MapReview_v2/REVIEW_REPORT_v2.md` (읽기 전용 참고)

## 임포트 범위

| 구분 | 경로 | 내용 |
| --- | --- | --- |
| 포함 | `Assets/Alice project/**` | 104개 에셋. 패키지의 `.meta`(GUID) 그대로. 폴더 `.meta` 16개는 패키지에 없어 Unity가 새로 만들었다 |
| 제외 | `Assets/Starter Assets/**` | 36개. 임시 3인칭 플레이어·카메라·입력(검수 C-1-1). 게임 씬이 참조하지 않는다 |
| 없음 | `Assets/Settings`, `ProjectSettings`, `Packages` | 패키지에 들어 있지 않다. 프로젝트 설정은 바뀌지 않았다 |

- 임포트 방법: 패키지(tar.gz)에서 `Assets/Alice project/` 항목만 `asset`·`asset.meta` 그대로 풀고 AssetDatabase를 갱신했다. 임포트 후 104개 모두 로드, 셰이더 9개 오류 0, `.meta` 재작성 0, GUID 불일치 0.
- 아트 원본 씬 `Assets/Alice project/1. Scene/chapter 0-1_PlaneRabbit.unity`는 수정하지 않는다(아트 담당 기준본).
- 경로 이동은 Q-002 결정 후 Unity 안에서 `.meta`와 함께 한다.

## 게임 씬

- `Assets/_Game/Scenes/Levels/Chapter0-1_Meadow.unity`: 메뉴 `AlicesLastHope/Levels/Build Chapter 0-1 Meadow Game Scene`(`Chapter01SceneBuilder`)으로 아트 원본을 복제해 만든다. 새 아트 패키지가 오면 같은 메뉴로 다시 만든다(게임 씬에서 직접 바꾼 내용은 사라지므로 바꿀 내용은 빌더에 넣는다).
- 빌더가 하는 일
  - 삭제: `TEMP_ThirdPersonPlayer`(Starter 플레이어, `PlayerFollowCamera`, `UI_EventSystem`), 루트 `Main Camera`(Brain, AudioListener)
  - 레이어: 투명벽 182개(`Road_InvisibleWalls` 150, `RabbitHole_Wall` 32)만 Ignore Raycast(DD-027)
  - 추가: `Player.prefab`, `PlayerCameraRig.prefab`(target 연결), `PlayerSpawn_Temp`, `DevTools`(`DevCursorLock`, `DevChapter0Tools`, `DevPerfBenchmark`). 1단계(2026-12-11)부터 플레이어 인스턴스에 `GameplayInputGate`, `GameFlow` 오브젝트에 `Chapter0Director`와 `FallRecovery`(설정 `Assets/_Game/Data/GameFlow/FallRecoverySettings_Meadow.asset`, 위험 영역 `RabbitHole_Spot`)를 둔다. 이전의 `DevFallRespawn`은 이 씬에서 빠졌다. 이 씬은 Build Settings index 0에 등록된다(DD-042). 자세한 내용은 [게임 진행 기반 시스템](../Systems/GameFlow.md)
  - 맵 모델·재질·나무·지형·잔디·조명·Volume과 경계 배치는 그대로
- 결과: 활성 카메라 1(MainCamera), CinemachineBrain 1, AudioListener 1, EventSystem 0, PlayerInput 0, 락온 대상 0(테스트 적 없음), 누락 스크립트·프리팹 0, Starter Assets 의존 0.
- 시작 위치 [임시, Q-030 검토 중 — 조건은 DD-032로 확정: 마을에서 가장 가까운 나무 바로 옆 그늘, 토끼굴 방향, 카메라 등 뒤에서 시작 후 자유. 아래 좌표가 조건에 맞는지는 측정 전]: 아트 마커 `trig_spawn_alice_wake`(38.58, 2.40, −0.99)를 지면으로 내린 (38.58, 2.05, −0.99), 방향은 토끼굴 쪽(yaw −95.1°). 마을 쪽 막힘(x=57)에서 약 18m, Spon tree(36.99, 4.93) 옆이다. 1단계 측정(GameFlow.md)에서 DD-032 조건을 만족하는 것으로 보였고, 2026-12-11 사용자 직접 플레이에서 시작 위치가 정상으로 확인됐다. 기획·맵 담당자 승인 전이므로 임시 배치 상태는 유지한다.
- Build Settings에는 등록하지 않았다(빌드는 장면 목록을 지정해 실행).

## 이동 경로와 충돌 (자동 테스트, 실제 Player)

- 스폰 → 토끼굴 앞: 달리기로 12.4초, 공중 판정 0프레임, 추락 0, 막힘 0.
- 토끼굴: 중심으로 4초 밀어도 중심에서 1.81m 밖에서 멈추고 높이 변화 0, 그동안 이동 애니메이션 속력 0(Idle).
- 경로상 계단·턱은 없다. 최대 경사 약 18°(검수 보고서), 18.4° 경사 오르기 테스트에서 애니메이션 끊김 없음.

## 투명벽과 카메라·락온 (DD-027 적용)

도로 투명벽 150개(높이 4~6m, 렌더러 없음), 토끼굴 벽 32개(반지름 1.31~1.58m, 윗면 y 2.70). 회랑 폭 약 11.4~18.7m. 게임 씬에서는 모두 Ignore Raycast(2) 레이어이고 아트 원본 씬은 Default 그대로다.

측정 방법: Play Mode에서 실제 Player·PlayerCameraRig, 30°마다 카메라를 돌려 카메라-피벗 거리를 비교(`Chapter01MeadowSceneTests.Measure_CameraPullInNearInvisibleWalls`, Explicit). 결정 전 측정(2026-12-11):

| 조건 | 회랑 중앙 | 벽에서 0.6m | 토끼굴 앞 |
| --- | --- | --- | --- |
| Default(원본) | 당겨짐 0/48 | 46/96 방향에서 0.3m 이상 당겨짐, 대부분 최소 거리 0.5m(앨리스 머리 안) | 6/12 방향에서 0.5m |
| Ignore Raycast(현재) | 0/48 | 0/96 | 0/12 |

- 락온 가시선(`PlayerLockOn.IsVisible`): 벽 바깥 3·6m 대상 Default 0/14 → Ignore Raycast 13/14. 회랑 안 7/7 유지. 나무 줄기는 계속 가린다(테스트).
- 이동 충돌: 레이어 충돌 행렬에서 Default↔Ignore Raycast가 켜져 있어 CharacterController는 계속 막힌다. 정면 충돌 시 Idle, 벽 따라 미끄러짐 3.35m/s, 점프해도 벽 안쪽에 착지(테스트).
- 자동 테스트: `Scene_SingleCameraStack_NoTempPlayer_SpawnGrounded`(투명벽만 레이어 2, 182개), `Camera_NotPulledInByInvisibleWalls`, `LockOn_SeesAcrossInvisibleWall_ButNotThroughTree`, `RoadInvisibleWall_*`, `Route_SpawnToRabbitHole_*`.

### Ignore Raycast 레이어가 이후 시스템에 미치는 영향

Ignore Raycast(2)는 `Physics.DefaultRaycastLayers`에서 빠진다. 레이어 마스크를 지정하지 않은 `Physics.Raycast`·`SphereCast`·`OverlapSphere`·`CheckCapsule` 등은 투명벽을 무시한다. 물리 충돌(CharacterController, Rigidbody)은 충돌 행렬을 따르므로 그대로 막힌다.

| 이후 기능 | 영향 | 권장 |
| --- | --- | --- |
| 상호작용(F) 감지 | 기본 마스크의 Raycast·Overlap은 투명벽 너머 대상도 찾는다. 토끼굴 둘레 벽 안쪽(구멍)을 대상으로 잡을 수 있다 | 상호작용 범위는 트리거 볼륨이나 거리로 정하고, 벽 너머를 막아야 하면 마스크에 레이어 2를 명시한다. 상호작용 트리거 자체를 Ignore Raycast에 두지 않는다(같은 마스크로 다시 걸러질 수 있음) |
| 공격 판정(근접·투사체) | 기본 마스크의 Raycast·SphereCast 공격은 투명벽을 통과해 벽 너머 적을 맞힌다. Rigidbody 투사체는 충돌 행렬대로 투명벽에 부딪힌다 | 회랑 밖에 적을 두지 않는다면 문제 없다. 막아야 하면 공격 질의 마스크에 레이어 2를 추가한다 |
| 적 AI 시야·경로 | 기본 마스크 시야 Raycast는 투명벽을 무시하므로 벽 너머 앨리스를 "본다". NavMesh는 투명벽을 Ignore Raycast여도 굽기 설정(레이어 포함 여부)에 따라 다르다 | 시야 질의 마스크를 명시하고, NavMesh 굽기 시 투명벽 레이어 포함 여부를 정한다 |
| 지면 검사·스폰 배치 | 기본 마스크 하향 Raycast가 투명벽 윗면에 닿지 않아 오히려 안전하다(빌더 스폰 계산도 이 방식) | 그대로 |
| 카메라 충돌(Deoccluder) | `CollideAgainst` = Default만이라 투명벽을 무시한다. 다른 레이어를 추가할 때 레이어 2를 넣지 않는다 | 그대로 |
| 락온 | `DefaultRaycastLayers` 기준이라 투명벽 너머 대상도 보인다(락온 거리 15m 안) | 회랑 밖 적 배치 시 기획 확인 |

다른 레벨에도 같은 용도의 벽이 늘어나면 전용 레이어(예: `PlayerBlocker`, TagManager 변경·승인 필요)로 옮기는 것을 검토한다.

## 토끼굴 상호작용 위치 (분석만, 구현 안 함, Q-033)

- 2026-12-11 기획 답변으로 조건 확정(DD-034): 접근 가능한 투명벽 주변 전체에서 상호작용, 벽에 닿기 전 안내, 방향 제한 없음, 최초 성공 전까지 접근할 때마다 안내, 성공 시 즉시 입력 제한. 아래 "구멍 쪽을 볼 때만" 선택지는 종료됐다. 남은 것은 범위 수치(임시 반지름 3.0m, T-08)다. 구현 계획: [챕터 0 콘텐츠 개발 계획](../Plans/Chapter0_Meadow_Content_Plan.md) 5단계.

- 중심 `RabbitHole_Spot`(−33.88, 0.00, −7.44), 빈 마커 `trig_rabbit_hole_fall`(−33.90, 0.53, −7.49).
- 오브젝트: `RabbitHole_Mound`(지름 4.5m 흙더미, 충돌 없음), `RabbitHole_Dirt`(MeshCollider), `RabbitHole_Shaft`(깊이 약 25m), `rabbit hole` 나무, 뒤쪽 `Rabbit tree`(−34.59, −10.31)와 `TreeRoots_Ancient`.
- 설 수 있는 위치(반지름 2.2m 원, 30° 간격): 북·동·서 쪽은 가능, 남~남서(180~240°)는 뿌리 때문에 불가. 경로는 북동쪽에서 도착한다.
- 제안(미확정, Q-033): 중심 기준 수평 반지름 약 2.6m 원기둥 트리거(높이 3m 내외). 구멍 쪽을 볼 때만 안내할지는 기획 답변 후 사용자가 정한다. 트리거는 Ignore Raycast가 아닌 레이어에 두고 상호작용 감지는 트리거 이벤트나 거리로 한다(아래 영향 표). 토끼굴 벽은 유지한다. 상호작용·대사·튜토리얼은 구현하지 않았다.

## 챕터 0 진행용 맵 기준점 (2026-12-11, 분석만)

| 대상 | Unity 위치 | 용도 |
| --- | --- | --- |
| `trig_UI_off_halfway`(`Meadow.fbx` 노드, 2.8×1.4×2.8m) | **(2.10, 2.89, −3.29)**(4단계 Unity 실측, 회전 0, 빈 Transform). 처음 기록한 약 (−4.88, 2.26, −3.29)는 잘못된 추정값이라 정정 | 이동 튜토리얼 종료(DD-036, DD-058). 마커는 수정하지 않고 같은 위치에 `GameFlow/MoveTutorialEndLine`(yaw 266°, 진행 방향 −x)을 둔다. 마커 x에서 높이 1m 투명벽까지 +z 6.78m(`L_36`), −z 5.22m(`R_38`), 회랑 폭 약 12m. 판정 범위(임시): 오른쪽(+z) 8m, 왼쪽(−z) 6.5m, 높이 −3~+3.5m. 상세: [목표 안내 UI](../Systems/ObjectiveHud.md#종료선-trig_ui_off_halfway) |
| `Forest_DarkVolume`(로컬 Volume, priority 10, blendDistance 14, 트리거 상자 77개, Default 레이어) | 흙길 부근 상자 경계 x ≈ −28~−30, 효과 시작 약 x = −14 | 숲 진입 대사(DD-037, Q-045) |

- `Meadow.fbx` 노드 좌표는 Editor 없이 FBX를 직접 읽었고, Unity 좌표는 FBX x 부호를 뒤집은 값이다(시작·토끼굴 마커로 검증). 구현 단계에서 Editor로 다시 측정한다.
- 기존 카메라·락온·지면 질의는 `QueryTriggerInteraction.Ignore`라 볼륨 트리거 상자의 영향을 받지 않는다.
- 상세: [챕터 0 정리](../Story/Chapter0_Spec.md) 5장.

## 토끼굴 뿌리 끼임 버그 (2026-12-11, 직접 플레이 발견, 수정)

- 현상: 토끼굴 동남쪽 큰 나무 뿌리 근처에서 공중 자세로 멈추고 어떤 입력으로도 움직이지 못함.
- 재현 위치: (−32.92, 0.57, −8.92). `TreeRoots_Ancient`(concave MeshCollider, Default)의 71° 면과 `RabbitHole_Wall`의 W_26~W_28(BoxCollider, Ignore Raycast) 사이 틈. 지형(`terrain`, `RabbitHole_Dirt`)은 캡슐 바닥에서 약 0.25m 아래에 있다. 콜라이더끼리 관통하거나 잘못 겹친 것은 아니며, 캡슐(반지름 0.25m)이 두 면에 동시에 닿아 지면까지 내려가지 못하는 기하 구조다.
- 수정 전 측정: grounded false, CharacterController.isGrounded true, CollisionFlags Below|Sides, verticalVelocity −30.0(최대 낙하 속도 고정), HorizontalSpeed 0, ActualHorizontalSpeed 0, 8방향 입력 각 1초 이동 거리 0.000~0.001m, 점프+입력도 0.001m. 낙하 속도만 매 프레임 0으로 두면 2.7m 빠져나와, 쌓인 낙하 속도가 원인임을 확인했다. 원시 `CharacterController.Move`로는 같은 위치에서 1m 이동할 수 있었다.
- 주변 2,560가지 접근(시작점 × 8방향 × 걷기/달리기)에서 공중 판정으로 0m에 갇히는 경우 8건 → 수정 후 영구 끼임 0, 공중 자세 정지 0, 제자리 달리기 0. 틈에서 막힌 방향으로 미는 동안 멈춰 있는 것(28건)은 정상 막힘이며 모두 다른 방향으로 3m 이상 빠져나온다.
- 맵 콜라이더, 아트 원본, 씬 빌더는 바꾸지 않았다. 토끼굴 투명벽은 그대로이며 둘레 양방향 주행에서 구멍 중심 1.0m 이내 진입과 추락이 없다.
- 상세 원인과 판정 규칙: [PlayerSystem](../Systems/PlayerSystem.md#가파른-면-사이에-받쳐졌을-때-2026-12-11-직접-플레이-버그-수정).

## 성능 (2026-12-11, 최종)

- 측정 도구: `DevPerfBenchmark`(게임 씬 `DevTools`). 빌드를 `-alh-perfbench` 인자로 실행하면 지점마다 3초 대기 후 15초 동안 카메라를 360° 돌리며 프레임 시간을 기록하고 `%USERPROFILE%/AppData/LocalLow/DefaultCompany/AlicesLastHope/perfbench.txt`에 쓴 뒤 종료한다. 인자가 없으면 동작하지 않는다.
- 환경: Windows 릴리스 빌드(Mono, D3D12, 210MB), 1920×1080 창 모드, VSync 끔·프레임 제한 없음(실행 중에만), 품질 PC(URP 설정 변경 없음). Samsung 960XHA, Intel Core Ultra 5 228V, Intel Arc 130V, RAM 32GB. 측정 중 Unity Editor가 백그라운드에서 실행 중이었고 노트북 전원 모드는 통제하지 않았다.

| 지점 | 위치 | 프레임 수 | 평균 ms | 평균 FPS | p95 ms | p99 ms | 최대 ms | 1% Low FPS |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 시작 지점 | (38.58, 2.05, −0.99) | 2738 | 5.48 | 182.5 | 7.31 | 8.05 | 20.91 | 111.9 |
| 흙길 중간 | (5.00, 1.73, −1.50) | 2373 | 6.32 | 158.2 | 8.11 | 8.89 | 10.35 | 106.9 |
| 숲 | (−20.00, 0.73, 1.00) | 2065 | 7.27 | 137.6 | 8.13 | 8.79 | 18.67 | 93.6 |
| 토끼굴 앞 | (−32.50, 0.25, −4.60) | 1991 | 7.54 | 132.7 | 8.63 | 9.27 | 10.13 | 104.5 |

- 1% Low = 가장 느린 1% 프레임의 평균 시간을 FPS로 바꾼 값.
- 플레이어 시점(카메라 반경 4m) 기준이다. 넓은 시야(상공 전경)는 측정하지 않았다. 검수 보고서의 넓은 시야 53~98 FPS와 LOD 없음(C-2-4)은 그대로 유효하다.

## PR #9 최종 상태 (2026-12-11)

- 사용자 직접 플레이 검수: 시작 위치·시점, 흙길 이동·달리기·점프·카메라, 투명벽 Idle 전환과 벽 따라 이동, 숲·토끼굴 카메라와 체감 성능 정상. 토끼굴 뿌리 끼임은 수정 후 재검수에서 해결 확인.
- 자동 테스트(최종 코드): EditMode 71/71, PlayMode 211/211(신규 맵 테스트 8개 포함). Console 오류·경고 0.
- 간헐 실패: 실제 입력 락온 테스트 1개가 전체 실행에서 한 번 실패, 단독 재실행 2회 통과 — [LockOnSystem 알려진 제한](../Systems/LockOnSystem.md#알려진-제한)에 추적 사항으로 기록.
- 남은 항목: Q-030(시작 위치, 임시), Q-033(토끼굴 상호작용 범위·방향, 미구현), Q-035(뿌리 밀집 지점 발 움직임, 정지 시 오른발이 간헐적으로 떠 보임, 비차단), DD-028(앨리스 165cm 스케일 조정, 별도 브랜치), 넓은 시야 성능·트리 LOD(아트).
- 릴리스 빌드 `Builds/Chapter01_Release`는 뿌리 끼임 수정 전 버전이다.

## 숲 진입·토끼굴 (6단계, 2026-12-19)

빌더(`Chapter01SceneBuilder`)가 `GameFlow`에 `Chapter0ForestEntryTrigger`, `Chapter0RabbitHoleEntry`, 자식 `RabbitHoleInteraction`(`Interactable`)을 추가한다. 아트 오브젝트·투명벽·낙하 위험 영역·지형·이동 튜토리얼 종료선은 바꾸지 않았다. `Forest_DarkVolume`이나 `RabbitHole_Spot`이 없으면 빌더가 예외를 던진다.

**`Forest_DarkVolume` 실측(Unity, 6단계)**: BoxCollider 81개(이전 문서 77개 정정), 모두 트리거·사용 중, Default 레이어, 루트 Transform 단위 행렬. 로컬 Volume, priority 10, blendDistance 14. 숲 진입 대사는 플레이어 발 위치에서 활성 Collider까지의 최근접 거리가 14m(+ 여유 0, Q-082) 이하가 되는 순간 나온다(DD-068). 그 경계(흙길):

| z | 경계 x | z | 경계 x |
| --- | --- | --- | --- |
| −11 | −16.85 | −2 | −10.85 |
| −10 | −16.10 | −1 | −10.10 |
| −9 | −15.50 | 0 | −9.50 |
| −8 | −15.00 | 1 | −9.00 |
| −7 | −14.60 | 2 | −8.60 |
| −6 | −14.30 | 3 | −8.30 |
| −5 | −13.75 | 4 | −8.05 |
| −4 | −12.75 | 5 | −7.90 |
| −3.3 | −12.02 | 6 | −7.80 |
| −3 | −11.75 | 7 | −7.75 |

이동 튜토리얼 종료선(마커 x 2.10, z −3.29)에서 흙길 중앙으로 약 14m 서쪽이다. `RabbitHole_Spot`(−33.88, 0.00, −7.44)은 볼륨 상자 안(거리 0)이다.

**토끼굴 대상 높이 실측**: 중심(마커 y 0.004)에서 반지름 1.8~3.2m, 15° 간격(0° = 북쪽 +z, 시계 방향) 지면 레이(DefaultRaycastLayers, 트리거 무시). 값은 중심 기준 지면 높이 최소~최대(m).

| 방향 | 지면 높이 | 맞은 표면 | 방향 | 지면 높이 | 맞은 표면 |
| --- | --- | --- | --- | --- | --- |
| 0° | +0.24~+0.30 | 흙·지형 | 180° | +4.23~+4.70 | 나무 메시(설 수 없음) |
| 15° | +0.22~+0.27 | 흙·지형 | 195° | +4.36~+4.87 | 나무 메시(설 수 없음) |
| 30° | +0.20~+0.25 | 흙·지형 | 210° | +4.21~+4.69 | 나무 메시(설 수 없음) |
| 45°~75° | +0.19~+0.23 | 흙·지형 | 225° | +3.61~+4.05 | 나무 메시(설 수 없음) |
| 90° | +0.21~+0.25 | 흙·지형 | 240° | +0.24~+0.72 | 흙·지형·뿌리 |
| 105° | +0.23~+0.29 | 흙·지형 | 255° | +0.22~+0.46 | 흙·지형·뿌리 |
| 120° | +0.26~+0.49 | 흙·지형·뿌리 | 270° | +0.22~+0.48 | 흙·지형·뿌리 |
| 135° | +0.29~+0.65 | 흙·지형·뿌리 | 285° | +0.25~+0.41 | 흙·지형·뿌리 |
| 150° | +0.31~+0.84 | 흙·뿌리·지형 | 300° | +0.26~+0.34 | 흙·지형·뿌리 |
| 165° | +3.65~+4.09 | 나무 메시(설 수 없음) | 315°~345° | 약 +0.26~+0.37 | 흙·지형 |

접근 가능한 지면은 +0.19~+0.84m로 [−0.3, +1.0] 안이므로 heightBelow 0.5 / heightAbove 2.5(합계 3m, T-08)를 유지했다(DD-069). 남~남서(165~225°)는 뿌리 위 나무 메시라 원기둥 높이 밖이며 설 수 없다. 토끼굴 투명벽(W_0~W_31)은 중심에서 수평 1.12~1.42m에 있다. 자동 테스트에서 북·동·서·북동·북서 모두 중심 2.16m(벽 정지 1.81m보다 0.35m 바깥)에서 카메라를 반대쪽으로 둔 채 안내가 보였고, 3.3m에서는 안내·실행이 없었다.

## 흰토끼 추격 (Step 13-1, 2026-12-21)

- `RBT_ChasePath`(아트 패키지, 26홉) 인스턴스와 `GameFlow/Chapter0RabbitChaseStarter`를 빌더가 추가한다(DD-125). 아트 원본 씬은 수정하지 않았다.
- 출발 지점 (29.00, 2.01, −0.40)은 시작 위치에서 9.6 m 앞이고, 경로 착지점은 지면과 최대 0.04 m 차이다. 마지막 홉은 토끼굴 구멍 안(−33.88, −5.00, −7.44)으로 들어가 모델이 꺼진다.
- 토끼굴 F·거인의 방 전환·투명벽은 그대로다. 자세한 내용은 [흰토끼](../Systems/WhiteRabbit.md).

