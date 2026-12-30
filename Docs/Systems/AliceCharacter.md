# 정식 앨리스 캐릭터와 기본 애니메이션 (Step 8)

> **Step 17에서 모델·치마 뼈대·클립을 2026-12-24 에셋으로 교체했다(DD-164~DD-166).** 뼈 수, 삼각형 수, 점프 시작 프레임 등 아래 Step 8·9 수치 중 바뀐 것은 [Step 17 절](#step-17-새-모델과-클립으로-교체-2026-12-30)을 따른다.

> **Step 16-1 사용자 승인 값 적용(DD-155)**: 걷기는 보폭을 조금 넓힌 파생 클립(1.6 m/s ×1.0), 달리기는 원본 Run_F ×1.0을 쓰고, `PlayerLocomotion_WalkB`는 이전 A안(걷기에 Run_F)을 담는 비교용으로 바뀌었다. 아래 A/B 설명은 이전 기록이다. [이동·전투·타격감 개선](GameplayFeel.md)

승인 근거는 [DESIGN_DECISIONS.md](../DESIGN_DECISIONS.md)의 DD-086~DD-091, 관련 질문은 [OPEN_QUESTIONS.md](../OPEN_QUESTIONS.md)의 Q-102~Q-106이다(Q-102·Q-103·Q-105 해결). 이동·점프 물리와 카메라는 [PlayerSystem.md](PlayerSystem.md)를 따르며 이번 단계에서 바뀌지 않았다. 이 문서는 현재 코드와 에셋에 구현된 내용만 다룬다.

상태: **완료.** 기술 검수와 사용자 직접 플레이 검수(21/21)를 통과했고 PR #21로 병합했다. 걷기·달리기 배속, 점프 시작 프레임·배속, 착지 표시 시간, 낙하 자세 전환 기준은 DD-019 절차에 따라 사용자 플레이로 채택했다(DD-091).

## 에셋 구성

위치: `Assets/_Game/Art/Characters/Alice/` (원본 ZIP은 저장소 밖에 그대로 둔다. FBX·PNG는 Git LFS)

| 폴더 | 내용 |
| --- | --- |
| `Model/Alice_Character.fbx` | 모델 1개. 최상위 `Alice`(아마추어) 아래 `hips` 루트 뼈 76개, SkinnedMeshRenderer 18개 |
| `Animations/Alice@ALC_*.fbx` | 애니메이션 21종(모델 메시 없음, 60fps) |
| `Animations/Derived/ALC_Jump*_InPlace.anim` | 점프 2종의 제자리 파생 클립(에디터가 생성, 원본 불변, Git LFS). 아래 "점프" 참고 |
| `Textures/T_*.png` | 22장(BaseColor 13, Normal 9). 알파 없음 |
| `Materials/M_*.mat` | URP Lit 13개(에디터가 생성) |

실측(`AliceCharacterImport.Analyze`, 바인드 포즈를 실제로 구워서 잰 값):

| 항목 | 명세 | 실제 |
| --- | --- | --- |
| 키(무기 제외) | 1.65m | 0.0001 ~ 1.6501m(발바닥 원점) → 시각 스케일 0.99995(사실상 1) |
| 앞 방향 | +Z | +Z(발끝 toe.L_end z 0.097 > 발목 z −0.087) |
| 삼각형 | 약 112,000 | 112,452(이 중 Teaspoon 20,000) |
| 메시 | 18 | 18: Body, Boot_L/R, DressTop, Face, Hair, Hand_L/R, Neck, Necklace, NecklineTrim, Skirt, Sock_L/R, SockLining_L/R, Teaspoon, WaistTrim |
| 재질 / 텍스처 | 13 / 22 | 13 / 22 |
| 뼈 | 76 | 76, 루트 뼈 hips |
| 무기 뼈 | `hips/.../hand.R/weapon` | `Alice/hips/spine/chest/upper_chest/shoulder.R/upper_arm.R/forearm.R/hand.R/weapon`(파일 최상위 `Alice` 노드 포함) |
| 클립 프레임 | 명세 표 | 21종 모두 일치(Idle 120, Walk 60, Run 44, Jump 106, Jump_Run 73, Fall 48, Land 72, 공격 122/84/120, 회피 8종 162, Hit 84, Death 376, Heal 96) |
| 무기 Scale 곡선 | 공격 1, 나머지 0 | 21종 모두 일치 |

명세와 다른 점: 무기 뼈 경로 앞에 `Alice/`가 붙는다(Unity가 FBX 최상위 노드를 유지). 텍스처 3장(Boots, DressTop, Socks BaseColor)은 원본 4096이고 Unity 기본 최대 크기 2048로 가져온다(Q-105). 재배포 제한 문구는 제공 자료에서 찾지 못했다(사용자 push 승인, 요청서 24.2).

용량(작업 트리): 모델·애니메이션 FBX 약 21MB, 파생 클립 약 14MB(텍스트 YAML, LFS), 텍스처 약 83MB(LFS), 재질 73KB.

## Import 설정 (`AliceCharacterImport`, 에디터)

메뉴 `AlicesLastHope/Dev/Alice Character/Configure Import`(또는 Player 빌더의 Apply Alice Model이 함께 실행). 여러 번 실행해도 이미 맞으면 아무것도 바꾸지 않는다.

- 모델: Generic, Avatar `Create From This Model`, Root node `Alice/hips`, 애니메이션 Import 끔, 재질은 `Materials/M_*`로 다시 연결.
- 애니메이션 21종: Generic, Avatar `Copy From Other`(모델 Avatar), **Preserve Hierarchy 켬**(끄면 단일 루트 `Alice`가 접혀 곡선 경로가 `hips/...`가 되어 모델에 하나도 붙지 않는다. 켠 뒤 21종 모두 777/777 곡선 연결), Root node `Alice/hips`, 재질·메시 Import 안 함. 반복: Idle, Walk_F, Run_F, Fall.
- Bake Into Pose(적용 명세 7장): 회전은 회피 8종만 끔, Y는 전부 켬, XZ는 공격·회피만 끔(Step 9 이동 정보 보존). Original 기준 유지.
- 텍스처: `_Normal`은 Normal map(sRGB 끔), 나머지는 기본.
- 재질: URP Lit, `_BaseMap`·`_BumpMap`(`_NORMALMAP`), 불투명. Metallic/Smoothness: Teaspoon 0.9/0.65, Necklace 0.5/0.5, Hair·Face 0/0.3, 나머지 0/0.2(명세에 값이 없어 정한 임시값, Q-105). `CameraProximityFade`가 쓰는 `_Surface`·`_BaseColor`를 지원한다.

## Player 프리팹

```
Player                CharacterController(1.65/0.25/중심 0.85), PlayerController, PlayerInputReader, GroundStepSmoother (변경 없음)
├─ CameraPivot        1.2m (변경 없음)
└─ Visual             PlayerAnimatorBridge, CameraProximityFade, PlayerWeaponVisual, DevLocomotionCompare
   └─ Model_Alice     Alice_Character.fbx 프리팹 인스턴스. Animator(PlayerLocomotion.controller, Alice Avatar, applyRootMotion 끔, AlwaysAnimate)
```

- 임시 Quaternius 모델과 그 클립 참조는 모두 없앴다(씬·프리팹·컨트롤러에 남은 참조 0).
- `PlayerPrototypeBuilder.ApplyAliceModel`(메뉴 `Apply Alice Model (Step 8)`, 배치 `ApplyAliceModelFromCommandLine`): Import 설정 → 파생 점프 클립 → 컨트롤러 A·B 갱신 → 프리팹 모델 교체·연결. 컨트롤러는 임시 경로에 새로 만든 뒤 내용이 같으면 버리고, 다르면 기존 파일에 덮어써 GUID를 유지한다. 두 번째 실행은 파일 바이트를 하나도 바꾸지 않는다(테스트 `Builder_ApplyAliceModel_IsIdempotent`).

## Animator

`Assets/_Game/Animation/Player/PlayerLocomotion.controller`(A, 기본). 파라미터 Speed·Grounded·VerticalSpeed·Jump와 상태 Locomotion·JumpStart·Airborne·Land는 그대로이고 JumpRun 상태를 더했다.

### 걷기·달리기 (DD-087, DD-091 채택)

| Blend Tree | Speed 임계값 | 클립 | 재생 배속 |
| --- | --- | --- | --- |
| A(기본) | 0 / 1.2 / 3.5 / 6 | Idle / Walk_F / Run_F / Run_F | 1 / 1 / 1.25 / 1.6 |
| B(비교용) | 0 / 1.2 / 3.5 / 6 | Idle / Walk_F / **Walk_F** / Run_F | 1 / 1 / **1.8** / 1.6 |

- 실제 이동 속도(걷기 3.5, 달리기 6 m/s)는 바꾸지 않았다. 클립 권장 속도(걷기 약 1.2, 달리기 약 2.8 m/s)와 차이가 커서 걷기 속도 3.5에서는 A가 달리기 클립을 천천히(×1.25), B가 걷기 클립을 빠르게(×1.8) 재생한다. 달리기 6에서 ×1.6은 초기 상한이며 절대 기준이 아니다(Q-102).
- 비교 방법: 개발 빌드·에디터에서 **Ctrl+Shift+V**로 A ↔ B를 바꾼다(화면 왼쪽 위에 "Walk A/B" 표시). `DevLocomotionCompare`는 `Debug.isDebugBuild`일 때만 동작한다. B 컨트롤러: `Animation/Player/Dev/PlayerLocomotion_WalkB.controller`.

### 점프 (DD-088)

- 선택: Space로 실제 점프가 일어나는 프레임(`Jumped` 이벤트)에 Jump 트리거를 켠다. 기준 속력은 **도약 직전 마지막으로 받쳐져 있던 프레임의 실제 지상 속력**(`LocomotionSpeed`)이다: 1 m/s 미만이면 JumpStart(Jump), 이상이면 JumpRun(Jump_Run). 벽을 밀며 제자리에서 뛰면 제자리 점프, 코요테 점프는 달리던 속력으로 고른다. 두 전이는 AnyState에서 바로 가며 트리거가 한 번만 쓰이므로 도약 뒤 입력이 바뀌어도 다시 고르지 않는다.
- 시작 지점·배속(체공 0.7초에 공중 구간을 맞춘 초기값): Jump는 41f부터 ×0.71(공중 구간 41~71f), Jump_Run은 8f부터 ×0.90(8~46f). 준비 동작을 기다리지 않으므로 물리 점프가 늦어지지 않는다.
- 공중 구간이 끝나면 Airborne(Fall)로, 착지하면 Land 또는 Locomotion으로 간다.
- **수직 이동 처리**: 요청서 11.3의 초기안(점프 2종 Root Y Bake 끔 + applyRootMotion 끔)을 실제로 측정했다. Generic 리그에서는 hips 상승이 자세에 그대로 남아 머리가 제자리 점프 +0.34m, 달리기 점프 +0.59m 더 올라갔다(빈 `OnAnimatorMove` 처리기를 붙여도 같음). 그래서 11.4의 대체안 중 **비파괴 별도 클립**을 택했다: 에디터가 원본 클립을 그대로 두고 `Derived/ALC_Jump*_InPlace.anim`을 만들며, 공중 구간의 각 프레임에서 낮은 쪽 발바닥이 서 있을 때보다 올라간 만큼만 hips Y를 내린다. 다리 접기 자세는 그대로이고 나머지 곡선(무기 Scale 포함)은 원본과 같다. Y Bake는 명세대로 켰다.
- 측정(평지, 프레임 1/60초 고정, `AliceAnimationTests`): 물리 상승 1.000m(변경 없음). 클립이 더한 머리 높이: 제자리 +0.023m, 달리기 +0.074m(수정 전 +0.339 / +0.590). 공중에서 가장 낮은 발끝과 캡슐 바닥 차이 −0.009m(제자리), −0.046m(달리기, 다리를 앞뒤로 벌린 자세). 점프 상태는 Space 다음 첫 프레임에 시작. 파생 클립의 프레임당 hips 변화 최대값은 원본과 같다(공중 구간 경계에서 튐 없음).
- 대표 캡처(옆에서 본 모습, 빨간 막대 = 캡슐 바닥 높이): [서 있기](../Images/step8-alice-01_idle.png), [제자리 점프 정점](../Images/step8-alice-04_standing_jump_apex.png)(무릎을 접은 자세, 발이 캡슐 바닥에 있음), [달리기 점프 정점](../Images/step8-alice-05_running_jump_apex.png). `AliceAnimationTests.Capture_RepresentativePoses`(Explicit)로 다시 찍을 수 있다(`ALH_SHOT_DIR`).

### 낙하·착지·순간 이동

- 걸어서 떨어지기: Locomotion → Airborne은 `!Grounded && VerticalSpeed < −1.5 m/s`(자유 낙하 약 0.09초 뒤). 점프 클립은 재생하지 않는다. 순간 이동·작은 단차의 짧은 공중에서 Fall이 튀지 않게 하는 임시 기준(Q-103).
- 착지: 정지 상태면 Land를 약 0.3초 보여 준 뒤(0.15초 블렌드) Locomotion. 착지 순간 Speed > 0.5면 바로 Locomotion, Land 중 이동을 시작하면 0.1초 안에 Locomotion. 이동·점프 입력은 애니메이션과 무관하게 물리가 즉시 처리한다(착지 직후 재점프 가능, 점프 버퍼 없음).
- 순간 이동(`PlayerController.Teleported`): `PlayerAnimatorBridge`가 Jump 트리거를 지우고 Speed·VerticalSpeed 0, Locomotion 처음으로 되돌린다. 공중에 놓이면 다음 프레임부터 실제 Grounded·VerticalSpeed에 따라 Airborne으로 간다(Idle 강제 아님).
- 대사·컷신·인벤토리: 입력 제한 중 `PlayerInputReader`가 이동 명령 0을 계속 넘겨 감속·중력·착지가 그대로 돈다 → 실제 속도가 0이 되면 Idle. 공중이면 떨어지는 자세를 유지한다.
- 티컵 탑승: 기존 연출 코드가 그대로 Transform을 옮긴다(ManualSimulation, CC 끔, 경로·타이밍 변경 없음). 브리지는 CharacterController가 꺼져 있는 동안 Speed 0·Grounded·VerticalSpeed 0으로 서 있는 자세를 준다(달리던 중 꺼져도 달리는 자세가 남지 않음, 독립 검수 반영). 탑승 중 Speed 0.3 미만, 점프·낙하 상태 없음(거인의 방 전체 흐름 테스트).

## 티스푼 (DD-089 → Step 9 DD-097)

> Step 9부터 티스푼 보유 + 공격 1~3타 중에만 손에 보인다(DD-097, Q-104 결정). 아래는 Step 8 기록이다.

- `PlayerWeaponVisual`(Visual)이 무기 Renderer(`Teaspoon`) 표시를 혼자 맡는다. Step 8은 항상 숨김(`forceRenderingOff`): 초원 시작, 거인의 방, 획득 전후, 티컵, 완료 화면, 새 게임.
- 아이템 보유는 바꾸지 않고 읽기만 한다: `HasWeaponItem` = `PlayerInventory.FirstOfKind(ItemKind.Weapon) != null`. Step 9에서 보유·전투 허용·공격 상태에 따라 `SetVisible`을 부르도록 넓힌다.
- 공격 클립의 무기 Scale 곡선(공격 1, 나머지 0)과 무기 뼈는 보존했다. 등에 메는 표시는 구현하지 않았다(Q-104).

## Step 9 준비 정보 (Import·검증만, 게임플레이 연결 없음)

> Step 9에서 연결했다: 공격 3종·Dodge_F/B는 제자리 파생 클립, Hit_F·Death·Item_Heal은 원본(아래 "Step 9 전투 클립 연결"). 측면·대각선 회피 6종은 연결하지 않았다(Q-113). 아래 표의 "원본" 이동량은 Step 8 측정 기록이다.

| 클립 | 프레임 | 루트 이동(hips, 원본) | Import |
| --- | --- | --- | --- |
| Attack_01 / 02 / 03 | 122 / 84 / 120 | 앞으로 0.24 / 0.73 / 0.41m | XZ Bake 끔(이동 보존), 무기 Scale 1 |
| Dodge F / B | 162 | +2.38 / −2.19m(Z) | 회전·XZ Bake 끔 |
| Dodge L / R | 162 | −2.378 / +2.378m(X, 왼쪽이 −X) | 회전·XZ Bake 끔 |
| Dodge FL / FR / BL / BR | 162 | (±1.725, 1.665) / (±1.546, −1.546) | 회전·XZ Bake 끔 |
| Hit_F / Death / Item_Heal | 84 / 376 / 96 | 제자리 | 전부 Bake |

Step 9에서 공격·회피 루트 이동을 쓰려면 Animator의 `deltaPosition`을 PlayerController로 넘기는 경로가 필요하다(applyRootMotion은 계속 끔). 락온 전용 옆걸음·뒷걸음 클립은 없다(락온 보류, [LockOnSystem](LockOnSystem.md#step-8-보류-결정)).

## 명세와 달라진 부분 (요청서 23.2 형식)

### D-1 점프 수직 이동 처리

1. 원본 명세: 앨리스 적용 명세 — 점프 2종에 자체 수직 이동 약 0.6m 포함.
2. 승인된 변경: 요청서 11.3 — Root Y Bake 끔 + applyRootMotion 끔을 우선 검증, 안 되면 11.4 대체안.
3. 기존 구현: 임시 모델은 제자리 Humanoid 클립이라 이 문제가 없었다.
4. 이번 적용: Y Bake 켬(명세대로) + 에디터 생성 제자리 파생 클립(공중 구간의 낮은 발 기준 hips Y 보정).
5. 이유: 11.3 방식에서 Generic 리그는 hips 상승이 자세에 남아 머리가 +0.34/+0.59m 더 올라감(측정).
6. 영향: Animator가 원본 대신 파생 `.anim` 2개를 참조. 원본 FBX·클립 불변. 빌더가 원본에서 다시 만든다.
7. 검증: 클립이 더한 머리 높이 +0.023/+0.074m, 물리 1.000m, 파생 클립 곡선 비교 테스트.
8. 후속: 사용자 플레이로 자연스러움 확인(Q-103). 어색하면 짧은 도약 + Fall 대체안으로 바꿀 수 있다.

### D-2 무기 뼈 경로

1. 원본: `hips/spine/.../hand.R/weapon`.
2. 승인된 변경: 없음(요청서 14.1 "실제 경로 확인").
3. 기존 구현: 없음.
4. 이번 적용: `Alice/hips/.../hand.R/weapon`(Root node `Alice/hips`, Preserve Hierarchy).
5. 이유: FBX 최상위 아마추어 노드 `Alice`가 유지된다. 클립 곡선 경로를 모델과 맞추려고 Preserve Hierarchy를 켰다.
6. 영향: Step 9 무기 코드는 이 경로를 쓴다.
7. 검증: 21종 777/777 곡선 연결, 무기 Scale 곡선 테스트.
8. 후속: 없음.

### D-3 달리기 점프 배속

1. 원본: 없음. 2. 승인된 변경: 요청서 11.3 초기값 약 0.91. 3. 기존: 없음.
4. 이번 적용: 0.905(공중 구간 38f ÷ 60 ÷ 체공 0.7초 = 0.905, 표시 0.90). Jump는 30f/60/0.7 = 0.714.
5. 이유: Candidate D 체공 시간(데이터)에서 계산. 6. 영향: 점프 표시 타이밍만.
7. 검증: EditMode 컨트롤러 테스트. 8. 후속: 사용자 플레이(Q-103).

### D-4 걸어서 떨어질 때 Fall 전환 조건

1. 원본: 요청서 11.6 — 실제 Grounded·VerticalSpeed에 따라 Fall.
2. 승인된 변경: 없음. 3. 기존: `!Grounded`만으로 전환(0.15초 블렌드).
4. 이번 적용: `!Grounded && VerticalSpeed < −1.5 m/s`.
5. 이유: 지면 위 순간 이동 직후와 작은 단차에서 Fall 자세가 잠깐 튀는 것을 측정으로 확인(순간 이동 직후 Airborne → Land → Locomotion).
6. 영향: 걸어서 떨어질 때 Fall 시작이 약 0.09초 늦어진다. 점프 경로는 무관.
7. 검증: 순간 이동 직후 Locomotion만, 2m 단에서 Airborne 정상.
8. 후속: 사용자 플레이(Q-103).

### D-5 텍스처 최대 크기

1. 원본: BaseColor 3장 4096. 2. 승인된 변경: 없음(요청서 19.3 무분별한 해상도 감소 금지). 3. 기존: Unity 기본 최대 2048.
4. 이번 적용: 기본값 2048 유지(원본 파일 불변). 5. 이유: 별도 설정 없이 가져온 결과이며 다른 캐릭터 텍스처와 같은 기준. 4096이 필요한지는 화면에서 판단.
6. 영향: 부츠·상의·양말 디테일. 7. 검증: 화면 확인은 사용자 검수 항목 1.
8. 후속: Q-105.

## 검증 결과 (2026-12-20, 기술 검수)

아래는 사용자 직접 플레이 검수 전에 실행한 자동 검증과 측정 결과다. 사용자 검수 결과는 다음 절에 있다.

- 자동 테스트(최종 코드): EditMode 217/217, PlayMode 499/501 통과(실패 0, 건너뜀 2는 측정 전용 Explicit). 신규 `AliceCharacterAssetTests`(9개), `AliceAnimationTests`(12개 + 캡처 1개 Explicit), 거인의 방 전체 흐름 테스트에 무기 숨김·티컵 자세·새 게임 Animator 확인 추가. `PlayerAssetTests`는 임시 모델 전제(Humanoid)를 Generic으로 바꾸고 키 계산에서 무기를 뺐다.
- 독립 코드 검수(높음 0 · 중간 3 · 낮음 9) 반영: 분석 파일 경로를 프로젝트 `Logs/`(또는 `-alhAnalyzeOut`)로, 점프 배속과 프리팹 튜닝 체공 시간 일치 테스트, PlayMode 시간 고정(`Time.captureDeltaTime`), 컨트롤러 비교 항목 확대, 파생 클립 전체 곡선·설정 비교, `BuildPlayerPrefab`의 B 컨트롤러 덮어쓰기 플래그, 연출 이동 중 서 있는 자세, 벽을 밀며 뛸 때 제자리 점프, 착지 조건 경계(0.4999). 보류: `SaveAssets` 호출 최소화(파일 변화 없음), 빌더 멱등 테스트가 실패 시 파일을 다시 쓰는 점(의도된 동작).
- Windows Development Build(`_Verification/Step8/WindowsDevBuild_step8`, 저장소 밖): 2,437MB(7-3 2,360MB), 오류 0·경고 0. 빌드 전후 프로젝트 설정 바이트 복구 확인. `-alh-smoke` 2회: 거인의 방 진입~쿠키·물약·침수·티스푼·티컵·완료·Enter 새 게임 정상, 실제 Space 점프 1회(상승 1.00m, Locomotion > JumpStart > Land > Locomotion), 티스푼 획득 뒤·티컵 뒤·새 게임 뒤 모두 숨김. 플레이어 로그 예외·Missing·Avatar/Animator/셰이더 경고 0.
- 성능(Intel Arc 130V, 1920×1080, VSync 끔, 같은 날 같은 PC에서 7-3 빌드 ddc9505도 다시 측정):

| 지점 | 7-3 빌드(오늘 재측정) | Step 8 1회 | Step 8 2회 |
| --- | --- | --- | --- |
| 스폰 | 70fps, CPU 9.9 / GPU 14.1ms | 66fps | 68fps, CPU 10.2 / GPU 14.3ms |
| 스폰, 앨리스 숨김 → 표시 | — | 69 → 67fps | 71 → 68fps(CPU +0.3ms, GPU +0.7ms, 그리기 +70, 삼각형 92,452) |
| 책상 위·소파 위·거울 앞·둥근 탁자 | 69 / 60 / 68 / 58fps | 65 / 57 / 62 / 56fps | 69 / 58 / 67 / 57fps |
| 침수 뒤 두 지점 | 49 / 49fps | 48 / 48fps | 49 / 49fps |
| 쿠키 앞(기존 무거운 지점) | 22fps, 쿠키 대사 중앙값 84.7ms | 18fps, 49.0ms | 11fps, 86.8ms |
| 티컵 탑승 중앙값 | 19.5ms | 20.3ms | 19.6ms |

앨리스 모델 비용은 같은 자리 표시/숨김 비교로 약 2~3fps(CPU 0.3ms, GPU 0.7ms)다. 쿠키 앞은 같은 빌드끼리도 실행마다 크게 달라(7-3 빌드 기록 37fps → 오늘 22fps) 기존 지점의 특성으로 보고 이번 변경 문제로 판단하지 않는다(맵 MeshCollider 겹침, 7-3 기록). 최적화는 하지 않았다(요청서 19.3).

## 사용자 직접 플레이 검수 (2026-12-20)

- 결과: **21/21 통과.** 티스푼 획득 전후 캐릭터에 무기가 보이지 않는 현재 동작을 정상으로 확인했다.
- 채택(DD-091): Q-102 걷기 A안과 달리기 ×1.6 유지, Q-103 현재 점프·낙하·착지 표시 유지, Q-105 현재 텍스처·재질 유지, 기존 이동·점프·카메라·충돌 설정 유지.
- 세부 애니메이션의 자연스러움 개선은 후속 통합 검수에서 필요할 때 진행하며, Step 8에서는 추가 수정하지 않는다.
- B안 컨트롤러(`Dev/PlayerLocomotion_WalkB.controller`)와 Ctrl+Shift+V 전환은 개발 빌드 전용 비교 도구로 남긴다.

## 기존 미결 사항 재확인 (요청서 17.4)

- Q-035(정지 시 발 뜸): 평지 Idle에서 낮은 발끝이 지면 위 0.022m(측정). 발 IK가 없어 경사에서는 한쪽 발이 뜰 수 있는 구조는 그대로다. 초원에서 사용자 확인 필요.
- Q-037(뿌리 카메라 가림): 카메라 회전 중심·거리·충돌을 바꾸지 않아 조건이 같다. 근접 반투명은 앨리스 재질 13개 모두 동작(측정: `M_Hair (Fade)`). 사용자 확인 필요.
- Q-038(구역 12 머리 겹침): 키(1.65m)·회전 중심(1.2m)이 같아 구도 판정 결과가 같다(락온 구도 테스트 통과). 락온 보류 중이라 실제 플레이 영향 없음.

## Step 9 전투 클립 연결 (2026-12-21, DD-098)

- Q-106 B안: `applyRootMotion=false`, 물리는 CharacterController 강제 이동만. Step 9 실측(`CombatClipAnalysis`, 모델 기준 hips 수평 이동 최대값): Attack_01 0.251m, Attack_02 0.726m, Attack_03 0.728m(1.2초 이후 꼬리에서 0.23m 되돌아옴), Dodge_F 2.460m, Dodge_B 2.608m(최대 지점). Bake·Root Motion 설정만으로는 빠지지 않는다(deltaPosition 0이어도 모델 공간 hips가 움직임, Step 8 점프와 같은 현상).
- `AliceCharacterImport.BuildInPlaceCombatClips`: `Animations/Derived/ALC_{Attack_01,Attack_02,Attack_03,Dodge_F,Dodge_B}_InPlace.anim`. 프레임마다 hips 모델 기준 수평 위치를 0프레임 값으로 되돌리는 만큼 부모 공간 hips 위치 곡선을 고친다. 높이·회전(공격 자세의 몸 비틀기, 약 +75°에서 시작하는 옆으로 선 자세)·무기 Scale 곡선·나머지 곡선은 원본 그대로. 원본 FBX·Import 설정 불변, 이미 같으면 다시 쓰지 않는다(빌더 재실행 0바이트, EditMode 멱등 테스트).
- 파생 결과: 5종 모두 수평 이동 0.000m, 높이 차 0.0000m(EditMode). 실제 Player 1타 재생 중 hips 모델 기준 이동 0.004m(PlayMode).
- 원본 유지: Hit_F(0.11m 흔들림 후 0으로 복귀), Death(쓰러지며 0.775m, 자연스러운 쓰러짐), Item_Heal(이동 없음).
- Animator A/B 공통 전투 상태 11개·`Combat`·`CombatSpeed` 파라미터, AnyState 점프 전이 `Combat == false` 조건: [PlayerCombat.md](PlayerCombat.md#애니메이션-q-106-b안).

## Step 17: 새 모델과 클립으로 교체 (2026-12-30)

상태: **완료.** 집중 테스트와 사용자 직접 플레이 검수(10/10)를 통과해 최종 승인됐고 PR #38로 병합했다(DD-167). 결정은 DD-164~DD-167, 남은 질문은 Q-150~Q-152다.

적용 에셋: `Alice_Unity_Player_20261224`(적용 명세 `Alice_Spec.md` 2026-12-24). 원본 ZIP은 저장소 밖에 둔다. Step 8과 같은 캐릭터의 개정본이고 텍스처 22장은 저장소에 있던 파일과 바이트까지 같아 다시 넣지 않았다. 자료에 재배포 제한 문구는 없다.

### 바뀐 것

| 항목 | 이전 | Step 17 |
| --- | --- | --- |
| 뼈 | 76 | **146**(몸 66개는 그대로, 치마 10 → 80) |
| 삼각형 | 112,452 | **173,278** |
| 메시 / 재질 / 텍스처 | 18 / 13 / 22 | 같음 |
| 키 | 1.650m | 1.650m(실측 0.0001~1.6501m) |
| 클립 곡선 연결 | 777/777 | **1477/1477**(가져온 42종 모두) |
| 동작이 바뀐 클립 | - | Run_F, Jump_Run, Jump(작은 차이), Dodge_F·FL·FR의 일어나기(106~144프레임) |

나머지 사용 클립은 몸 동작이 같고 치마 뼈 곡선만 새것이다. 이전 치마 뼈 이름을 쓰는 클립을 새 모델에 섞지 않도록 모델과 21종을 한 번에 바꿨다.

모습: [서 있기](../Images/step17-alice-idle.png), [달리기](../Images/step17-alice-run.png), [달리기 점프 정점](../Images/step17-alice-running-jump-apex.png)([이전 모델](../Images/step8-alice-05_running_jump_apex.png)). 이전 모델은 다리를 벌리면 치마 안쪽이 드러나고 자락이 각졌는데 새 치마는 다리를 따라 부드럽게 휜다.

### 폴더

| 위치 | 내용 | 게임 연결 |
| --- | --- | --- |
| `Model/`, `Animations/Alice@ALC_*.fbx` 21종 | 같은 경로에 덮어씀. `.meta` GUID 유지 | 사용 |
| `Animations/Alice@ALC_Parry_*`, `ALC_LockOn_Walk_*` | 패링 2종, 락온 걷기 3종(걷기만 반복) | 없음 |
| `Animations/Cutscene/Alice@ALC_CS_*.fbx` | 컷씬 16종 | 없음 |
| `Hair/Alice_Hair_01~10.fbx` | 머리카락 길이 10단계. 1단계는 모델에 붙은 머리와 같다 | 없음 |

연결하지 않은 31개는 `AliceCharacterImport`의 `ReservedClips`·`CutsceneClips`·`HairPath`로 관리하고, Player 프리팹과 Animator가 참조하지 않는 것을 테스트로 확인한다.

### 재질 연결

새 FBX는 목과 티스푼 재질 이름이 `M_Neck.001`, `M_Teaspoon.001`이다. Import 도구가 뒤의 번호를 떼고 기존 `M_Neck`, `M_Teaspoon`에 연결한다. 재질 에셋과 Metallic·Smoothness 값은 바꾸지 않았다. 명세의 재질 값은 적용하지 않았다(Q-105의 승인 값 유지).

### 파생 클립과 재생 구간

파생 클립 10개(점프 2, 전투 5, 걷기·달리기 보폭 3)를 모두 새 원본에서 다시 만들었다.

- **달리기**: 새 원본 ×1.0. 디딘 발 속도 2.94 m/s로 6 m/s에서 약 51% 미끄러진다. 같은 방법으로 잰 이전 원본(2.97 m/s)과 거의 같다(Q-143 유지). 걷기와 발 순서를 맞추는 시작 위치도 가장 잘 맞는 지점이 0.24 → 0.23으로 거의 그대로여서 0.28을 유지한다.
- **달리기 점프**: 새 원본은 오른발이 10프레임에 떨어진다(이전 8). 착지는 46프레임으로 같다. 재생 시작을 8 → **10프레임**, 배속을 0.905 → **0.857**로 바꿨다. 체공 0.7초에 맞춘 값이라 점프 높이·거리·시간은 그대로다. 공중에서 발끝과 캡슐 바닥 차이는 −0.046m에서 0.000m로 줄었다.
- **제자리 점프**: 이륙 41, 착지 71프레임이 그대로라 바꾸지 않았다.
- **앞 회피**: 바닥에 닿는 46프레임과 일어나기 시작 80프레임이 그대로다. 바뀐 106~144프레임은 표시 구간 1.15~2.50초(69~150프레임) 안에 모두 들어온다. 구간과 원본 배속 ×1.0, 논리 시간 1.35초를 바꾸지 않았다. 명세상 완전히 선 자세는 154프레임이라 마지막 4프레임은 지금처럼 대기 자세로 섞인다.
- **보폭 넓힌 달리기**(비교 화면 전용, 게임에 쓰지 않음): 새 원본에서는 1.25배로 보폭이 1.18배만 늘어 허벅지 폭을 1.30배로 올렸다(보폭 1.21배).

`PlayerMotionAnalysis`의 디딘 발 측정도 고쳤다. 발목이 가장 낮은 순간만 접지로 세면 새 달리기에서는 착지 직후 3프레임만 잡힌다. 이어서 앞꿈치로 버티며 뒤로 밀리는 구간까지 센다. 걷기 측정값은 1.52 m/s로 이전과 같다.

### 그대로 둔 값

키 1.65m, 걷기 1.6 m/s와 보정 걷기 클립, 달리기 6 m/s, 카메라 3.2m, 점프 물리, 공격 0.68/0.64/0.74초, 공격 중 회피 금지, 회피 거리·무적·재사용, 일어나기 원본 배속, 피해·넉백·HP. 이동은 계속 CharacterController만 하고 Root Motion은 쓰지 않는다. 조정 데이터 에셋은 한 바이트도 바뀌지 않았다. 명세의 권장 이동 속도 1.2/2.9 m/s는 적용하지 않았다.

티스푼: 새 클립도 무기 뼈 크기 곡선이 공격에서 1, 나머지 게임 클립에서 0이라 `PlayerWeaponVisual`의 표시 제어와 어긋나지 않는다. 패링 2종도 1이고, 컷씬 `CupRow`만 1.45다(컷씬 통합 때 확인).

### 검증

- Import: 컴파일 오류 0, 아바타 유효, 곡선 1477/1477 연결(42종), 기본 재질·빠진 재질 0.
- EditMode 집중 테스트 66/66, PlayMode 집중 테스트 135/135(이동·점프·공격·회피·피격·회복·사망·티스푼 표시·타격 판정, 거인의 방 필수 점프 경로).
- 첫 EditMode 실행에서 3개가 실패했다. 2개는 위의 접지 측정 방식, 1개는 이전 이동 비교용 배속 상수를 잘못 바꾼 것이었다. 측정과 상수를 고쳤고 미끄러짐·보폭 허용 기준은 유지했다. 뼈 수와 삼각형 수, 달리기 점프 프레임은 새 에셋 값으로 갱신했다.
- 성능(Editor, 1920×1080, 앨리스를 켰을 때와 숨겼을 때의 GPU 시간 차이): CombatTest 약 0.4 → 0.4~0.5ms, 마력숲 약 0.2 → 0.4ms. 1ms 미만의 증가다. 앨리스를 숨긴 마력숲 자체도 측정마다 9.9~11.9ms로 흔들려 전체 프레임 시간은 비교하지 않았다. 빌드에서는 재지 않았다.

### 사용자 직접 플레이 검수 (2026-12-30)

10/10 통과, 실패 0, 미검수 0: 모델과 치마 움직임, 걷기·달리기와 전환, 제자리·달리기 점프, 공격 1~3타와 티스푼 표시, 앞뒤 회피와 기상, 피격·회복·사망, 목·티스푼 재질과 텍스처, 기존 조작감과 카메라, 마력숲 이동·전투, 거인의 방 등반과 점프.

### 하지 않은 것과 한계

- 전체 회귀, Windows 빌드, 전 구간 자동 완주는 요청에 따라 실행하지 않았다.
- 측면·대각선 회피 6종, 패링, 락온 걷기, 컷씬 16종은 에디터에서 새 모델에 입힌 자세 모음으로 뼈대와 치마가 깨지지 않는 것만 확인했다. 게임은 입력 방향으로 돌아 앞 회피를 쓴다(PlayerCombat D-3).
- 머리카락 10단계는 뼈 146개의 순서와 `head` 바인드 포즈가 모델의 머리와 같고 재질도 `M_Hair`라 메시만 바꿔 쓸 수 있다. 게임 화면에서 바꿔 보지는 않았다.
- 새 뼈대용 컷씬 클립 2종과 이전 `.anim`들이 빠져 있다(Q-150). 패링·락온·머리카락 성장은 각 기능을 만들 때 연결한다(Q-151, Q-152).
