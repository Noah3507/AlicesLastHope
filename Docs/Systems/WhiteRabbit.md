# 흰토끼 (Step 13-1)

- 작성: 2026-12-21, 브랜치 `feat/step13-white-rabbit`
- 근거: 사용자 Step 13-1 흰토끼 최종 구현 요청서(2026-12-21), 아트 패키지 `RBT_WhiteRabbit_Chase.unitypackage`
- **상태: 사용자 직접 플레이 검수 7/7 통과, 최종 승인(DD-127, 2026-12-21), PR #26 병합. Q-130·Q-131은 현재 방식으로 결정.**
- 결정·질문: DD-124~DD-127, Q-046(갱신), Q-130~Q-131(결정됨). 기존 DD-033(실제 흰토끼 도주), DD-052(`GameplayStarted`), DD-066, DD-110~DD-118(마력숲) 유지

초원 오프닝 뒤 흰토끼가 앨리스 앞에서 토끼굴로 뛰어가고(아트 패키지 경로 그대로), 마력숲 NPC 자리에는 같은 모델이 서 있다. 진행 상태·토끼굴 F 상호작용·마력숲 NPC 진행은 기존 코드 그대로이며 흰토끼는 시각 대상이다.

## 아트 패키지 Import

저장소 밖(`_Verification/Step13/pkg`)에서 풀어 경로·GUID·내용을 확인한 뒤 필요한 파일만 원래 `.meta`(GUID)와 함께 복사했다.

| 항목 | 위치 | 비고 |
| --- | --- | --- |
| 모델·애니메이션 | `Assets/Alice project/2. Characters/RBT_WhiteRabbit/Models/RBT_Model.fbx`, `Animations/RBT_Hop_F.fbx`, `RBT_Animator.controller` | Animator 상태는 `RBT_Hop_F` 하나(대기 상태 없음) |
| 프리팹 | `RBT_WhiteRabbit.prefab`(FBX 변형, 배율 0.44, 그림자 끔), `ChasePath/RBT_ChasePath.prefab`(경로 + 토끼 포함) | |
| 경로 데이터 | `ChasePath/RBT_ChasePath_hops.csv` | 참고용 표. 런타임에서 읽지 않는다(경로는 프리팹 직렬화 값) |
| 스크립트 | `Assets/Alice project/Scripts/Characters/RabbitChasePath.cs` | `AliceArt.Runtime` 어셈블리 경계에 맞춰 이 위치로만 옮김. GUID 유지, 내용 무수정 |
| 셰이더·재질·텍스처 | `Shaders/RBT_Fur.shader`(URP), `Materials/` 12개, `Textures/` 12개 | PNG·FBX는 기존 Git LFS 규칙 |

- 저장소에 같은 경로·GUID·클래스 이름이 없어 충돌은 없었다(32개 파일 GUID 전수 비교). 패키지 원본은 저장소에 넣지 않았다.
- 패키지 내용은 요청서 설명과 같다: 1구간 26홉, `playOnStart`, `Begin()`(실행 중·완료면 무시), `IsDone`, `LegStarted/LegFinished/Finished`, 마지막 홉 뒤 `rabbit.gameObject.SetActive(false)`.
- `RBT/Fur` 셰이더는 URP 전용 패스(UniversalForwardOnly·DepthOnly·DepthNormalsOnly)로 오류 없이 가져와졌고 재생 중 모든 재질이 지원된다(자동 시험). 대체 재질은 쓰지 않았다.

## 모델 실측

| 항목 | 값 |
| --- | --- |
| 크기(렌더러 경계) | 0.65 × 1.32 × 0.60 m(프리팹 배율 0.44 그대로). 앨리스 1.65 m 대비 약 0.8배(Q-130) |
| 앞 방향 | +Z(경로 스크립트가 이동 방향으로 `LookRotation`) |
| 충돌체·Rigidbody | 없음(빌더가 혹시 생긴 충돌체도 지운다) |
| 대기 자세 | `RBT_Hop_F` 첫 프레임(속도 0). 패키지의 `waitState`(`RBT_LookWatch`)는 컨트롤러에 없어 스크립트 자체 대체 동작이 쓰인다 |

## 초원 추격(DD-125)

- `Chapter01SceneBuilder.BuildRabbitChase`가 `RBT_ChasePath` 프리팹 인스턴스를 놓고 인스턴스에서만 `playOnStart` 끔, `player` 참조를 연결한다. 게임 씬은 매번 아트 원본에서 다시 만들므로 빌더를 다시 실행해도 하나만 생긴다.
- `Chapter0RabbitChaseStarter`(GameFlow): `Chapter0Director.GameplayStarted`(오프닝 대사·페이드 인 뒤 디렉터당 한 번)를 구독하고 `HasGameplayStarted`도 확인한다. 실제 `Begin()`은 경로의 `Start`(첫 위치·대기 자세)가 끝난 뒤(`IsWaiting`) Update에서 한 번만 부른다. 경로·시작기가 늦게 켜져도 출발이 사라지지 않는다.
- `autoStart`를 끄고 `Begin()`을 부르면 이후 컷씬(Timeline)이 출발 시점을 정할 수 있다.
- 시작 전: 첫 지점 (29.00, 2.01, −0.40), 시작 위치에서 9.6 m, 앨리스를 바라보며 대기. 오프닝 중에는 움직이지 않는다.
- 경로: 26홉 약 14.8초, 착지점은 지면과 최대 0.04 m 차이(빌더 실측, 마지막 홉 제외). 마지막 홉은 토끼굴 구멍 안(지면 아래 1.88 m, 체공 1.2초)으로 들어가며 그 뒤 모델이 꺼진다. 화면에서는 굴로 사라지므로 원본 종료 동작을 그대로 쓴다(DD-033의 "시야에서 사라진 뒤 제거").
- 진행 상태(`RabbitHoleEntered` 등)·토끼굴 F 대상·씬 전환은 바꾸지 않는다. 재시작·새 게임은 씬을 다시 불러 토끼가 다시 대기 → 출발한다.

## 마력숲 NPC(DD-126)

- `MagicForestSceneBuilder.BuildNpc`가 기존 `NpcPlaceholder` 안의 흰 구를 `NpcWhiteRabbit`(RBT_WhiteRabbit 프리팹 + `RabbitStillPose`)로 바꾼다. 위치는 NPC 지점 왼쪽 0.6 m 지면, 앨리스 쪽을 본다. 흔들말 임시 캡슐·조명은 그대로.
- 표시는 기존 표시물 정책을 그대로 따른다: 암전 중 대화 확정(`CommitNpcMet`)에서 표시물이 꺼지고, 확정 전 실패·중단이면 남으며, 대화 뒤 체크포인트 재시작에서는 처음부터 꺼져 있고, 새 게임에서는 다시 보인다. 새 상태나 생성 코드는 없다.
- 추격 경로(`RabbitChasePath`)는 숲에 없다. F 대상·접근 반경·안내 문구는 그대로다.

## 시험(2026-12-21)

| 실행 | 범위 | 결과 |
| --- | --- | --- |
| PlayMode | `WhiteRabbitSceneTests`(새 4개), 숲 `Npc_F…`, `Npc_AbortBeforeCommit…`(새), `Death…`, `Arrival…`, 초원 토끼굴 배치·실제 F→거인의 방, GameFlow 빌더 배치·재시작, 오프닝 BC, 초원 구조·시작→토끼굴 동선 | 15/15 통과 |

- 자동 검사: 인스턴스 자동 출발 꺼짐·26홉·충돌체 없음·셰이더 지원, 오프닝 중 정지, 게임플레이 뒤 한 번 출발·시작 시 카메라 화면 안·중복 Begin 무시, 착지 지면 차 < 0.15 m, 완료 뒤 숨김·진행 불변·토끼굴 대상 유지, 재시작 뒤 다시 대기·출발, 늦은 활성화. 숲: 모델 표시·정지 자세·경로 없음, 대화 확정 뒤 숨김, 확정 전 중단 시 유지 → 다시 대화 후 숨김(중복 없음), 대화 뒤 재시작 시 없음.
- 사람이 확인할 것: 털 질감·색, 점프 애니메이션과 이동의 조화, 크기 인상, 굴로 사라지는 모습, 숲 정지 자세의 자연스러움.
- 요청서 8장에 따라 전체 회귀·Windows 빌드·성능 측정은 하지 않았다.

## 독립 코드 교차검수 반영

읽기 전용 검수 결과 차단 결함은 없었다(시작기 한 번 호출·늦은 활성화·이벤트 해제, 숲 표시 정책, Import GUID 충돌 없음, 빌더 재실행 시 중복 없음, 충돌체 없음 확인).

| 지적 | 처리 |
| --- | --- |
| 착지 표본 수 단언이 느린 기계에서 실패 가능(4배속, 웅크림 0.047초) | 2배속으로 낮추고, 착지점 26개(굴 홉 제외)를 지면과 정적으로 직접 비교 |
| 중복 `Begin` 검사가 시작기 횟수만 봄 | 추가 호출 뒤 대기 상태로 돌아가지 않고 첫 지점으로 되돌아가지 않는지 단언 |
| 숲 토끼 높이 미검사 | NPC 지점과 높이 차 < 0.3 m 단언(빌더 실측 −5.12 vs −5.13) |
| 시작 시 화면 안 검사가 카메라 정착에 의존 | 유지. 현재 시작 방향 기준이며 시작 위치를 바꾸면 함께 본다 |
| `RBT/Fur`에 그림자 패스 없음 | 아트 원본 그대로 둔다(프리팹도 그림자 끔) |

| 실행 | 범위 | 결과 |
| --- | --- | --- |
| PlayMode | 검수 반영 뒤 `WhiteRabbitSceneTests` 4개 + 숲 NPC 2개 | 6/6 통과 |

## 사용자 직접 플레이 검수 결과 (2026-12-21)

7/7 통과, 최종 승인(DD-127). 추가 테스트·빌드는 사용자 판단으로 생략했다.

| # | 항목 | 결과 |
| --- | --- | --- |
| 1 | 오프닝 직후 흰토끼 등장·이동(오프닝 중 정지) | 통과 |
| 2 | 모델 크기·방향·털 재질·점프 애니메이션·착지 | 통과 |
| 3 | 토끼굴로 사라진 뒤 토끼굴 F → 거인의 방 | 통과 |
| 4 | 초원 재시작 시 흰토끼 재등장 | 통과 |
| 5 | 마력숲 직접 실행 시 NPC 지점 흰토끼 표시 | 통과 |
| 6 | F 대화 후 흰토끼 표시 종료와 기존 추격 진행 | 통과 |
| 7 | 기존 조작·목표·UI·진행 회귀 없음 | 통과 |

