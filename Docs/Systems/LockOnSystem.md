# 락온 시스템 (Phase 2)

승인 근거는 [DESIGN_DECISIONS.md](../DESIGN_DECISIONS.md)의 DD-022~DD-025, 임시 가정은 [OPEN_QUESTIONS.md](../OPEN_QUESTIONS.md)의 Q-025~Q-029다. 이 문서는 현재 코드에 구현된 내용만 다룬다. 플레이어 이동·카메라 기본 구조는 [PlayerSystem.md](PlayerSystem.md)를 따른다.

출처 표기:

- [기존 명세] `Docs/Drafts/Player_Control_Combat_Spec_1127.md` 락온 항목
- [기획자 답변 2026-12-10] 사용자가 Phase 2 요청서로 전달한 기획 담당자 답변
- [기존 개발 기준] DD-018(D 프리셋)과 Phase 1 구현
- [개발자 지정 임시 구현] 기획 승인이 없는 개발용 결정. 교체 가능하게 데이터·정책으로 분리했다
- [플레이 테스트 후 조정 필요] 사용자 직접 플레이로 채택할 조작감 수치(DD-019)

## Step 8 보류 결정

[사용자 Step 8 요청서 15장, 2026-12-16 기획 담당자 논의, DD-090] 현재 개발 범위는 락온 없이 우선 구현한다. **삭제가 아니라 보류**다.

- 보존: `PlayerLockOn`, `LockOnTarget`, `LockOnMarker`, 락온 입력·카메라·이동 처리, 데이터·프로필, `LockOnTest` 개발 씬, 락온 자동 테스트 전부(Step 8에서 코드·테스트 변경 없음).
- 하지 않은 일: 락온 전용 Animator 상태·옆걸음·뒷걸음·머리/상체 추적·LookAt IK, 락온 카메라 개선, 리팩터링.
- 가운데 버튼: 초원·거인의 방에는 `LockOnTarget`이 없어 누르면 일반 시점 정리(`RecenterPressed`)가 동작한다. 그대로 유지.
- 앨리스 모델 교체 뒤에도 키 1.65m·회전 중심 1.2m가 같아 구도 판정(구역 12 머리 겹침, Q-038)은 같다.
- Step 9(적 배치) 후속: 게임 씬 인스턴스에서만 `PlayerLockOn.SetLockOnBlocked`(기존)로 막는 최소 변경을 우선 검토한다. 새 잡몹에 `LockOnTarget`을 붙이지 않고, 컷신 종료 등에서 차단이 풀려 락온이 켜지지 않는지 확인한다. 다시 쓸 일정이나 전투 검수 필요가 생기면 재활성화한다.

## 범위

포함: 대상 컴포넌트와 대상별 프로필, 최초 락온, 락온 상태와 수동·자동 해제, 휠 대상 전환, 가운데 버튼의 시점 정리 공유, 대상 기준 지상 이동과 A/D 원형 보정, 락온 중 공중 이동, 상태별 몸 방향, 락온 카메라, 임시 원형 마커, 전투·컷씬용 최소 API, 개발 테스트 씬.

제외: 공격, 회피, HP, 적 AI, 컷씬 시스템, 튜토리얼, 최종 에셋·애니메이션, 게임패드, Phase 3 이후 기능.

## 구성

```
Player (프리팹)            … PlayerLockOn 추가 (콜라이더 추가 없음)
PlayerCameraRig (프리팹)
└─ LockOnMarkerCanvas      Canvas(Screen Space Overlay), CanvasScaler(1920×1080, 높이 기준), LockOnMarker
   └─ Marker               Image(raycastTarget 끔, 고리 스프라이트는 실행 중 생성)
적 (예: 개발 씬의 Enemy)    LockOnTarget(+ 프로필, 기준점 Transform)
```

| 파일 (`Assets/_Game/Scripts/Runtime/`) | 실행 순서 | 역할 |
| --- | --- | --- |
| `LockOn/LockOnTarget` | - | 락온 대상. 활성화되면 정적 목록에 등록된다(후보 탐색에서 씬 전체를 찾지 않음). `IsTargetable`, `SetTargetable`, `NotifyDefeated`, `TargetPosition`, 정적 이벤트 `BecameUnavailable`. 도메인 리로드를 끈 경우를 위해 `SubsystemRegistration`에서 목록과 구독을 비운다. |
| `LockOn/LockOnTargetProfile` (SO) | - | 대상별 규칙: 최초 락온 거리 제한 사용·값, 화면 안 필요 여부, 거리 해제 사용·거리·시간, 가림 해제 시간, 카메라 반경, 상하 각도 계산용 세로 범위. `Validate()`. |
| `LockOn/LockOnTuning` (SO) | - | 플레이어 쪽 값: 판정 높이, 진입·전환 시간, yaw·pitch·반경 추적 시간, 선호 각도·안전 영역, 안정화 거리, 마커 크기·가림 불투명도. |
| `LockOn/LockOnMath` | - | 순수 함수: 화면 중심 거리(종횡비 보정), 최초 선택, 좌우 전환, 해제 타이머, 수평 yaw, 상하 각도 탐색. |
| `LockOn/PlayerLockOn` | -110 | 락온 상태. `CurrentTarget`, `IsLocked`, `TryGetTargetPoint`, `ReleaseLock(reason)`, `SetLockOnBlocked`, `HandleInput`, `TryAcquire`, `TrySwitch`, `Tick(dt)`. 이벤트 `LockAcquired`, `TargetChanged`, `LockReleased`. |
| `LockOn/LockOnMarker` | 1100 | 임시 마커. Cinemachine Brain 갱신 직후(`CinemachineCore.CameraUpdatedEvent`) 실제 출력 카메라로 위치를 계산한다. |
| `Player/PlayerInputReader` | -100 | 가운데 버튼·휠을 `PlayerLockOn.HandleInput`에 먼저 넘기고, 락온이 쓰지 않은 가운데 버튼만 시점 정리(`RecenterPressed`)로 넘긴다. 락온 중이면 이동 명령에 원본 입력과 대상 기준점을 넣는다. |
| `Player/PlayerController` | -50 | 락온 명령이면 대상 기준 방향과 원형 보정으로 이동한다(아래). |
| `Camera/PlayerCameraController` | -40 | 락온 중 yaw·pitch·반경을 제어한다(아래). |

프레임 순서: 개발 이동기(-200) → `PlayerLockOn.Tick`(-110, 이전 프레임 위치 기준 유효성·자동 해제) → 입력(-100, 락온 입력 → 이동 명령) → 이동(-50) → 카메라(-40) → Brain(LateUpdate) → 마커.

## 입력

| 액션 | 바인딩 | 용도 |
| --- | --- | --- |
| `Player/RecenterCamera` | `<Mouse>/middleButton` | 락온 토글. 락온하지 않았을 때 대상이 없으면 기존 시점 정리(0.2초) |
| `Player/SwitchTarget` (신규, Value/Axis) | `<Mouse>/scroll/y` | 락온 중 대상 전환. 값의 부호만 쓴다(+ = 휠 위 = 오른쪽) |

- [기획자 답변] 가운데 버튼: 락온 중이면 해제, 아니면 유효한 대상이 있을 때 락온, 없으면 시점 정리. 한 번의 입력에 동작은 하나다.
- 입력은 프레임당 한 번 소비한다. 같은 프레임에 가운데 버튼과 휠이 함께 오면 가운데 버튼만 처리한다. 전환은 프레임당 최대 한 번이다. 휠 쿨다운은 두지 않았다.
- 락온 중 마우스 시점 회전 입력은 무시한다.
- [개발자 지정 임시 구현] 포커스가 없거나 커서가 잠기지 않았으면(기존 Look 입력 조건과 같음) 락온 상태는 유지하고 새 락온·전환은 막는다. 이때 락온 중의 가운데 버튼은 효과 없이 소비하고, 락온하지 않았을 때의 가운데 버튼은 기존처럼 시점 정리로 넘긴다. 다시 포커스를 얻어도 밀린 입력으로 대상이 바뀌지 않는다.

## 대상 선택

판정 기준점 [개발자 지정 임시 구현, Q-028]: 플레이어 루트(발) + `eyeHeight`(1.2m, 앨리스 165cm 가슴 높이. 140cm 기준일 때 1.0m). CameraPivot과 달리 계단 보정(GroundStepSmoother)의 영향을 받지 않는다. 거리 = 이 점과 대상 기준점 사이 3D 거리.

후보 조건(최초 락온과 전환 공통, [기획자 답변]): 활성·락온 가능·사망 아님, 프로필의 최초 락온 거리 이내(일반 10m), 화면 안이고 카메라 앞(프로필이 화면 밖을 허용하면 생략), 가려지지 않음.

가시성 [개발자 지정 임시 구현, Q-028]: 판정 기준점에서 대상 기준점까지 `Physics.RaycastNonAlloc`(트리거 무시). 결과가 거리순이라고 가정하지 않고 모든 충돌을 검사하며, 버퍼(16)가 가득 차면 두 배로 키워 다시 검사한다(최대 1024). 플레이어 자신, 대상 자신의 콜라이더, 다른 `LockOnTarget`의 콜라이더는 장애물로 보지 않는다. 새 레이어·태그는 추가하지 않았다.

- 카메라에서는 보이지만 앨리스에게 가려진 대상(낮은 벽)은 고르지 않는다.
- 앨리스에게는 보이지만 카메라에서 가려진 대상(머리 위 판)은 고를 수 있다.

최초 선택 [기획자 답변 + 기술 규칙]: 화면 안 후보 중 화면 중심과의 거리가 가장 작은 후보. 거리는 가로 차이에 종횡비를 곱해 화면 높이 단위로 잰다. 차이가 `ScreenEpsilon`(1e-4) 이내면 3D 거리가 가까운 후보(1mm 이내 동일), 그래도 같으면 InstanceID가 작은 후보. 카메라 뒤 후보의 투영 좌표는 쓰지 않는다.

화면 밖 보스 [개발자 지정 임시 구현, Q-026]: 프로필의 `requireOnScreenForInitialLock`이 꺼진 대상(임시 유니콘)은 화면 안의 정상 후보가 하나도 없을 때만 고른다. 이때 카메라 정면과의 각도가 작은 순, 같으면 3D 거리, InstanceID 순이다. 가려진 보스는 고르지 않고, 보스 강제 우선순위는 없다. 기획 승인 사항이 아니다.

## 대상 전환

- [기획자 답변] 락온 중 휠 위 = 현재 대상보다 화면 오른쪽, 휠 아래 = 왼쪽에서 가장 가까운 후보. 후보 조건은 최초 락온과 같다. 후보가 없으면 현재 대상을 유지하고 반대편으로 순환하지 않는다.
- 화면 좌우 순서(기술 규칙): 뷰포트 x가 작을수록 왼쪽. x 차이가 `ScreenEpsilon` 이내면 y가 낮은(화면 아래) 쪽을 왼쪽, 그것도 같으면 InstanceID가 작은 쪽을 왼쪽으로 본다. 모든 후보에 하나의 순서가 있으므로 같은 x의 후보도 휠로 갈 수 있고 순환하지 않는다.
- 카메라 앞에 있는 후보끼리만 비교한다(화면 밖이라도 카메라 앞이면 비교 가능). 현재 대상이 카메라 뒤에 있으면 전환하지 않는다.
- 전환하면 거리·가림 타이머를 초기화한다.

## 해제

| 조건 | 처리 | 출처 |
| --- | --- | --- |
| 가운데 버튼 | 즉시 `Manual` | 기존 명세 |
| 거리 ≥ 15m가 연속 3초 초과 | `Distance`. 15m 미만이 되면 타이머 0 | 기획자 답변 |
| 연속 2초 가림 | `Occluded`. 보이면 타이머 0 | 기획자 답변 |
| 사망(`NotifyDefeated`) | 즉시 `TargetDefeated` | 기획자 답변 |
| 비활성화·파괴 | 즉시 `TargetUnavailable` | 기획자 답변 |
| 락온 불가 전환(`SetTargetable(false)`) | 즉시 `TargetUntargetable` | 기획자 답변 |
| 컷씬·외부 차단(`SetLockOnBlocked(true)`) | 즉시 `Blocked`, 차단 중 새 락온 불가(가운데 버튼은 시점 정리) | 기획자 답변 |
| `PlayerLockOn` 비활성화 | `PlayerDisabled` | 기술 처리 |

- 두 타이머는 독립이다. 거리 타이머는 3초를 "초과"해야, 가림 타이머는 2초에 "이르면" 해제한다(경계 비교에 1e-4초 허용 오차).
- 화면 밖으로 나가는 것은 해제 조건이 아니다.
- 자동 해제 뒤 다른 대상으로 옮기지 않고, 컷씬이 끝나도 이전 대상을 복구하지 않는다.
- 즉시 해제는 `LockOnTarget.BecameUnavailable` 이벤트로 처리하고, 매 프레임 `Tick`에서도 Unity null·비활성·사망·락온 불가를 다시 확인한다. 해제 이벤트는 락온 상태가 바뀔 때 한 번만 발생한다.
- 후보 전체 탐색은 최초 락온과 전환 때만 한다. 매 프레임은 현재 대상의 거리·Raycast 1회·화면 투영만 계산한다(목록·버퍼 재사용, 할당 없음).

## 대상 프로필

| 값 | 일반 적 | 임시 유니콘 | 출처 |
| --- | --- | --- | --- |
| 최초 락온 거리 제한 | 사용, 10m | 없음 | 기획자 답변 |
| 화면 안 필요 | 예 | 아니요(화면 안 후보가 없을 때만) | 개발자 지정 임시(Q-026) |
| 거리 해제 | 15m, 3초 초과 | 없음 | 기획자 답변 |
| 가림 해제 | 2초 | 2초 | 기획자 답변 |
| 카메라 반경 | 0(기본 4m) | 6m | 기획자 답변(6m는 임시, Q-027) |
| 세로 범위(상하 각도 계산) | 1.4m | 3m | 개발자 지정 임시 |

데이터: `Assets/_Game/Data/LockOn/LockOnTuning.asset`, `LockOnProfile_NormalEnemy.asset`, `LockOnProfile_UnicornBoss_Temp.asset`. 개발 씬의 키 큰 대상은 `Assets/_Game/Scenes/Dev/LockOnTest_Data/LockOnProfile_DevTallEnemy.asset`(세로 5m)을 쓴다.

## 이동 (DD-023)

`PlayerCommand`에 `lockOn`, `lockInput`, `lockTargetPosition`, `lockStabilizeDistance`를 추가했다. `lockOn`이 false(기본값)면 기존 경로를 그대로 쓴다.

- 방향: 하위 스텝마다 현재 위치에서 대상 기준점까지의 수평 방향 f를 다시 계산한다(대상 위치는 프레임 동안 고정, 예측하지 않음). W = f, S = −f, D = f의 오른쪽, A = 왼쪽. 대각선은 크기 1로 정규화한다. 수평 거리가 `moveStabilizeDistance`(0.3m) 미만이면 직전 유효 방향을 쓴다. 이 거리는 접근을 막는 최소 거리가 아니다.
- 지상 속력: 기존 `StepGroundSpeed`(D의 가감속) 그대로다. 락온 중에는 이동 방향이 입력 방향으로 즉시 바뀐다(비락온 기본 동작과 같음, `moveDirectionFollowsFacing` 미적용). 그래서 W/S↔A/D 전환, 락온 진입, A↔D 반전에서 속력이 튀지 않고 기존 규칙대로 변한다.
- 원형 보정: 정지 대상 주위에서 접선 방향으로 직선 이동하면 매 스텝 반경이 √(r² + s²)로 커진다. 이동량 s를 대상 기준 반경 성분 a(대상 쪽 +)와 접선 성분 b로 나누고, 새 반경 r1 = r0 − a, 회전각 θ = −b / ((r0 + r1)/2)로 offset을 회전·축척해 변위 = offset' − offset을 쓴다. 순수 A/D는 반경이 그대로이고(현 이동), 대각선은 반경 성분을 유지한다. 반경이 안정화 거리 미만이거나 대상을 지나쳐야 하면 직선 변위를 쓴다.
- 입력을 놓아 감속하는 동안에도 마지막 입력의 대상 기준 방향(예: D = 오른쪽 접선)을 현재 위치에서 다시 계산해 원을 따라 멈춘다(고정 월드 방향이면 반경이 벌어진다).
- `horizontalVelocity`는 접선 방향 × 지상 속력 그대로라 점프 도약 속력과 공중 상한의 의미가 바뀌지 않는다. 지면 밀착 하강량·계단 스냅·경사 처리는 기존과 같다. 충돌은 CharacterController 결과를 따르고 Transform을 강제로 옮기거나 반경으로 되돌리지 않는다.
- 공중: 기존 공중 규칙(도약 속력 유지, 상한, 독립 공중 가속 35m/s²)을 그대로 쓰고 입력 방향 기준만 대상으로 바꾼다. 원형 보정은 하지 않는다. 락온 진입·해제·전환은 공중 속도를 초기화하지 않는다.
- 공중 가속: 기획자 답변의 "지상 가속의 절반"과 D의 독립 35m/s²가 충돌한다. D를 유지했다(Q-025).

## 몸 방향

| 상태 | 방향 | 출처 |
| --- | --- | --- |
| 지상 정지·걷기 | 대상 | 기존 명세 |
| 지상 Shift 달리기(입력 있음) | 이동 방향 | 기존 명세 |
| 공중 | 대상 | DD-017 |

회전 속도는 기존 `turn180Time` 그대로다. 대상과의 수평 거리가 안정화 거리 미만이면 방향을 바꾸지 않는다.

## 카메라 (DD-024)

별도 Cinemachine 카메라를 만들지 않고 기존 `PlayerCameraController`가 Orbital Follow 축을 직접 정한다. Deoccluder와 근접 반투명은 그대로 동작한다.

- yaw: 목표 = 앨리스 → 대상 수평 방향(카메라가 앨리스 뒤에서 대상 쪽을 봄, 카메라·앨리스·대상 일직선). 수평 거리가 `cameraYawStabilizeDistance`(0.6m) 미만이면 직전 목표를 유지한다.
- 진입 0.2초 [기존 명세]·전환 0.2초 [임시]: 시작 각도에서 매 프레임 다시 계산한 실시간 목표까지 smoothstep 보간(±180 경계는 최단 방향). 끝나면 `SmoothDampAngle`(0.12초, maxSpeed 720도/s [임시])로 따라간다. maxSpeed는 엄격한 상한이 아니다.
- 선행 보정 [개발자 지정 임시 구현]: SmoothDamp는 일정한 속도로 움직이는 목표를 속도 × smoothTime만큼 늦게 따라간다. 원 궤도 이동이나 움직이는 대상에서 일직선이 깨지지 않도록 목표 yaw 변화 속도(저역 통과 0.1초, 최대 540도/s)에 smoothTime을 곱한 만큼 앞선 값을 목표로 쓴다(`yawLeadFactor` 1, 0이면 끔). 한 프레임에 20도를 넘는 변화(순간 이동, 머리 위 통과)는 속도에 넣지 않는다. 대가로 이동을 멈추면 3~6도 정도 지나쳤다가 돌아온다(아래 측정).
- pitch [개발자 지정 임시 구현]: −10~60도 범위에서 1도 간격과 선호 각도(15도)를 후보로, 대상 세로 범위(프로필 `framingHeight`)의 위·아래 끝이 화면 세로 안전 영역(0.8) 안에 드는 각도 중 선호 각도에 가장 가까운 값을 고른다. 직전 값이 여전히 가능하고 차이가 1.5도 미만이면 직전 값을 유지한다(떨림 방지). 가능한 각도가 없으면 넘침이 가장 작은 각도를 쓰고 `LockFramingFeasible = false`로 보고한다. FOV·반경·회전 중심은 바꾸지 않는다. 앨리스는 HardLookAt 구조상 항상 화면 중앙이다. 0.2초 SmoothDamp로 따라간다. 우선순위: 충돌 안전(Deoccluder) > 상하 각도 제한 > 앨리스 화면 중앙 > 대상 세로 범위.
- 대상 시야 확인 [개발자 지정 임시 구현, 2026-12-11 구역 12 수정]: 앨리스가 대상을 볼 수 있을 때(`PlayerLockOn.CurrentTargetVisible`)는 위 후보 중 대상 기준점(마커 위치)이 실제로 보이는 각도를 먼저 고른다. 보인다 = (1) 화면 세로로 앨리스 몸(CharacterController 높이) 범위 밖에 마커 반지름(1080p 28px의 절반, NDC 0.026) 이상 떨어져 있고(카메라·앨리스·대상이 수평 일직선이라 세로만 본다) (2) 명목 카메라 위치에서 대상 기준점까지 지형·벽 콜라이더가 없다(트리거·락온 대상은 무시, Q-028과 같은 규칙). 선호 각도에 가까운 순서로 확인하고 처음 보이는 각도에서 멈춘다(보통 레이캐스트 1회). 보이는 각도가 없거나 앨리스도 대상을 못 보면(벽 뒤 등) 기존 규칙 결과를 그대로 쓴다. 벽 뒤 대상 때문에 카메라가 벽 위로 올라가지 않으며 가림 해제 타이머가 처리한다. 디버그 표시의 `camera view clear/blocked`가 결과다.
- 반경: 대상 프로필의 `cameraRadius`(일반 0 → 기본 4m, 유니콘 6m)로 `SmoothDamp`(0.3초 [임시]). 해제되면 기본 거리로 돌아간다. `ApplyTuning`을 반복 호출하지 않고 CameraPivot 위치도 건드리지 않는다.
- 해제: 그 순간의 yaw·pitch를 그대로 두고 추적 속도를 버린다. 자동 시점 정리는 하지 않는다. Deoccluder가 카메라를 당긴 상태에서 해제해도 축 값이 그대로라 카메라가 튀지 않는다.
- 락온 중 시점 정리 요청과 마우스 입력은 무시하고, 시점 정리 중 락온하면 시점 정리를 멈춘다.

## 마커 [개발자 지정 임시 구현, Q-029]

- 대상 기준점(몸 중앙) 위치의 고리. 1080p 기준 28px, CanvasScaler(높이 기준)로 화면 높이에 비례한다.
- 화면 밖이면 숨긴다(락온은 유지). 가려진 채 락온이 유지되면 불투명도 0.4.
- 락온 획득·전환·해제 이벤트에서 즉시 갱신하고, Brain이 카메라를 갱신한 직후 다시 계산해 한 프레임 늦게 따라가지 않는다.
- GraphicRaycaster·EventSystem이 없고 Image의 raycastTarget을 껐다. 실행 중 만든 텍스처·스프라이트는 `OnDestroy`에서 지운다. 구독은 `OnDisable`에서 해제한다.

## 전투·컷씬용 API

```csharp
// 적
target.NotifyDefeated();            // 사망: 후보 제외, 락온 중이면 즉시 해제
target.SetTargetable(false);        // 무적·연출 등: 즉시 해제
// 플레이어
lockOn.CurrentTarget / IsLocked / TryGetTargetPoint(out point)
lockOn.ReleaseLock(LockOnReleaseReason.Manual);
lockOn.SetLockOnBlocked(true);      // 컷씬 시작: 즉시 해제, 새 락온 금지. false여도 복구하지 않음
lockOn.LockAcquired / TargetChanged / LockReleased  // 이벤트
```

## 개발 테스트 씬

`Assets/_Game/Scenes/Dev/LockOnTest.unity` (Build Settings에 넣지 않음). `AlicesLastHope/Dev/Lock-On/Build Lock-On Test Scene (Missing Only)` 또는 `PlayerPrototypeBuilder`의 전체 생성·비파괴 갱신이 만든다(`LockOnTestBuilder`).

| # | 구역 | 확인 내용 |
| --- | --- | --- |
| 1 | Single target | 기본 락온·해제·이동 |
| 2 | Multi-target center pick | 화면 중심 선택 |
| 3 | Left/right switch + same screen x | 휠 전환, 순환 없음, 같은 x(받침대 위 대상) |
| 4 | 10 m initial lock boundary | 9.5m 가능, 10.5m 불가 |
| 5 | 15 m / 3 s release boundary | 바닥 선(대상에서 15m) 밖 3초 초과 시 해제 |
| 6 | Target behind wall | 완전 가림 / 낮은 벽(카메라 보임·앨리스 가림) / 머리 위 판(앨리스 보임·카메라 가림) |
| 7 | Briefly occluded mover | 약 1초 가림, 유지 |
| 8 | Occluded over 2 s | 약 3초 가림, 2초에 해제 |
| 9 | Linear ping-pong mover | 이동 대상 추적 |
| 10 | Fast orbiter around player start | 120도/s 궤도 대상 |
| 11 | High platform target | 3m 발판 위 대상, 상하 각도 낮춤 |
| 12 | Low target | 2m 단 위에서 낮은 대상 |
| 13 | Tall target | 5m 대상 세로 범위 |
| 14 | Unicorn boss arena (temp) | 거리 제한 없음, 반경 6m, 화면 밖 선택, 경기장 안 일반 적 |
| 15 | Narrow corridor | Deoccluder와 락온 카메라 |
| 16 | Stairs and slopes | 계단·경사에서 락온 이동 |
| 17 | Jump area | 락온 중 점프·공중 |
| 18 | Orbit rings 3 m / 5 m | A/D 원형 유지 확인 |

개발 키(기존 이동, F1~F8, Esc, 1/2, C, E와 겹치지 않음): `[` / `]` 구역 이동, `Home` 현재 구역 초기화(락온 해제 후 이동), `K` 사망, `L` 비활성화, `Delete` 파괴, `R` 모든 대상 복구, `M` 이동기 토글, `B` 컷씬 시작·종료, `F9` 디버그 표시. 가운데 버튼과 휠은 실제 입력을 쓴다. 디버그 표시(왼쪽 아래)는 상태, 대상, 프로필, 3D·수평 거리, 가시성, 화면 안 여부, 두 타이머, 마지막 해제 이유, 카메라 yaw·pitch(현재·목표), 반경(현재·목표), 상하 각도 가능 여부, 일직선 오차, 속력, 궤도 반경을 보여 준다. 런타임 시스템은 개발 스크립트에 의존하지 않는다.

## 테스트

자동 테스트: EditMode 64개(기존 31 + 신규 33), PlayMode 172개(기존 106 + 신규 66), 모두 통과. 신규 파일: `Tests/EditMode/LockOnMathTests.cs`, `LockOnAssetTests.cs`, `Tests/PlayMode/LockOnFixture.cs`, `LockOnTargetingTests.cs`, `LockOnMovementTests.cs`, `LockOnCameraTests.cs`.

- 이동 테스트는 실제 CharacterController를 고정 dt로 직접 시뮬레이션한다(시뮬레이션 프레임률). 카메라 테스트는 실제 프리팹·Brain을 쓰며, 일직선 판정은 `Time.captureDeltaTime`으로 게임 시간 간격을 고정한 30/60/144fps에서 하고 에디터 실제 프레임 결과는 측정만 기록한다. 카메라 측정은 Brain이 카메라를 옮긴 뒤(`WaitForEndOfFrame`) 한다.
- 실제 휠·가운데 버튼 경로는 가상 Input System 마우스 장치로 `Player/RecenterCamera`·`Player/SwitchTarget` 액션을 거쳐 검증한다(포커스와 무관하게 하려고 `PlayerInputReader.InputAllowedOverride` 사용).

| 항목 | 목표 | 측정 |
| --- | --- | --- |
| A/D 원 궤도 반경 오차(정지 대상, 평지, r 3·5m, 걷기·달리기, 30/60/144fps, 10초) | ≤ 0.02m | 0.0000m(가속 구간 포함) |
| 0.1·0.2초 히치(하위 스텝 3·5개) | ≤ 0.02m | 0.0000m |
| 달리기 D 후 키를 놓아 감속 | ≤ 0.02m | 0.0000m |
| W/S·A/D 전환, 락온 진입 중 속력 변화(스텝당) | 튀지 않음 | 0.000m/s |
| 대각선 W+D 속력 | 3.5m/s | 3.50m/s, 반경 5 → 2.63m(1초) |
| 달리기 중 몸 방향(D, 대상 대비) | 이동 방향(90도) | 91.4도 |
| 공중 몸 방향 오차 | 대상 | 0.0도, 도약 속력 6.00 유지 |
| 대상 콜라이더로 W 접근 | 콜라이더에서 정지 | 몸 앞면 −0.5 / 정지 −0.775(캡슐 반경 0.25) |
| 진입 시간 | 0.2초 | 0.201~0.203초 |
| 정지 대상 일직선 오차(정지 상태) | ≤ 2도 | 0.00도 |
| 정지 대상 주위 원 궤도 일직선 오차, 걷기(30/60/144fps 고정) | ≤ 2도 | 1.13 / 0.55 / 0.22도(실제 프레임 최대 0.30도) |
| 같은 조건, 달리기 | ≤ 2도 | 1.93 / 0.94 / 0.37도(실제 프레임 최대 0.57도) |
| 원 궤도를 멈춘 뒤 지나침 | 측정 | 걷기 최대 3.5~3.8도, 달리기 최대 5.3~5.8도, 0.5초 뒤 0.00도 |
| 빠른 대상(120도/s, 반경 4m) yaw 지연 | 측정 | 평균 0.82도, 최대 6.84도, 프레임당 최대 회전 1.27도 |
| 대상이 반대편으로 순간 이동 | 최단 방향 | 총 회전 180.0도, 최종 0.00도 |
| 매우 가까운 대상(0.22m) | 방향 유지 | yaw 변화 < 1도 |
| 높은 대상(중심 +4m, 6m) | 상하 각도 범위 안 | 6.0도, 구도 가능 |
| 보스 반경 4 → 6 → 4 | 튀지 않음 | 프레임당 최대 0.059m |
| 벽에 당겨진 상태에서 해제 | 튀지 않음 | 카메라 1.71m까지 당겨짐, 해제 후 프레임당 이동 0.000m |
| 해제 후 yaw·pitch | 유지 | 변화 0.00도 |
| 마커 위치(Brain 갱신 후) | < 1px | 통과, 1080p 28px(scale 1.000) |

조작감은 2026-12-11 사용자 직접 플레이로 확인되었고, 구역 12 수정도 사용자 재검증을 마쳤다(아래).

구역 12 회귀 테스트(2026-12-11): EditMode `LockOnMathTests`에 구도 시야 확인 7개, PlayMode `LockOnFramingTests` 11개(같은 높이, 높은 발판, 구역 12 낮은 대상, 단 끝, 5m 높이 차, 키 큰 대상, 보스, 좁은 통로, 벽 뒤 대상, 원 궤도, 진입·전환·해제 연속성). PlayMode 판정은 Brain 적용 후 실제 카메라에서 대상·앨리스의 화면 좌표와 카메라 → 대상 레이캐스트로 한다. 전체 EditMode 71개, PlayMode 183개 통과.

## 사용자 직접 플레이 결과 (2026-12-11)

사용자가 LockOnTest의 18개 구역을 직접 플레이했다. 락온 조작감, 대상 전환, 원형 이동, 카메라 추적, 정지 후 오버슈트, 보스 카메라, 공중 이동은 만족스럽다고 보고했다. 이는 현재 임시값을 사용자가 플레이로 확인한 기록이며 Q-025~Q-029의 기획 확정이 아니다.

발견된 문제는 구역 12(Low target) 하나였다: 높은 지형에서 아래 대상을 락온하면 화면에 앨리스만 보이고 대상이 보이지 않았다.

### 구역 12 원인 (Play Mode 재현·측정)

앨리스는 2m 단 위(발 y 2), 대상은 5m 앞 바닥(기준점 y 0.3, 높이 0.6m)이다. 수정 전 측정:

| 항목 | 값 |
| --- | --- |
| 상하 각도(축·목표·Brain 적용 후 실제 카메라) | 15.0 / 15.0 / 15.0도, 구도 가능(`feasible`) 보고 |
| 실제 카메라 위치 | (200, 4.04, 30.14), 회전 중심에서 4.00m, Deoccluder 보정 0 |
| 대상 기준점 화면 y(뷰포트) | 0.381(화면 안, 안전 영역 안) |
| 앨리스 화면 y 범위 | 발 0.304 ~ 머리 0.586 |
| 카메라 → 대상 기준점 레이캐스트 | Player 3.98m, Deck_2m 5.24m에서 먼저 막힘(대상 9.22m) |
| 단 끝(z 35.3)에서 | 대상 0.332, 앨리스 발 0.304, 레이캐스트 Player에서 막힘 |

- 카메라 축, HardLookAt 조준점(회전 중심), −10~60도 제한, Brain 적용 후 카메라는 모두 계산대로였고 지형 충돌 보정도 없었다.
- 원인은 상하 각도 계산 기준이다. 기존 계산은 대상 세로 범위가 화면 안전 영역 안에 "투영"되는지만 봤다. 카메라·앨리스·대상이 수평 일직선이므로 낮은 대상은 화면에서 앨리스 몸과 같은 세로 위치에 투영되고, 카메라와 대상 사이의 단 모서리도 대상을 가렸다. 계산상으로는 문제가 없어서 15도가 그대로 선택되었다. 앨리스 눈 높이(루트 + 1.0m)에서는 대상이 보이므로 락온 자체는 정상이었다.
- 같은 측정에서 다른 구역(1·2·3·6·11·13·14·15·16·17)은 대상 기준점이 이미 카메라에서 보였다.
- 기존 테스트가 놓친 이유: 자동 구도 테스트는 목표 상하 각도와 대상 기준점의 화면 투영 범위만 확인했고, 화면에서 앨리스 몸과 겹치는지와 카메라 → 대상 사이 지형 가림은 확인하지 않았다. Play Mode 확인도 "락온됨, 상하 각도 15"만 기록했다.

### 수정

- `LockOnMath`: `SolveFramingPitch(input, lineOfSight, out feasible, out targetVisible)` 오버로드, `ClearOfPlayer`, `FramingCameraPosition` 추가. `FramingInput`에 앨리스 몸 위·아래 끝과 화면 간격 추가. 기존 오버로드 결과는 그대로다.
- `PlayerCameraController`: 앨리스가 대상을 볼 때만 시야 확인을 넣어 계산하고(위 "대상 시야 확인"), 지형 레이캐스트(할당 없음)와 `LockTargetInView`를 추가했다.
- `DevLockOnDebugOverlay`: `camera view clear/blocked` 표시.
- 반경, 상하 각도 제한, FOV, yaw 추적·선행 보정, 마커, 이동, D 프리셋, 씬 배치는 바꾸지 않았다.

### 재검증

| 상황 | 수정 전 | 수정 후 (Brain 적용 후 실제 카메라) |
| --- | --- | --- |
| 구역 12 시작 위치 | 15도, 대상 0.381(앨리스 몸 안), 단에 가림 | 39도, 대상 0.595 / 앨리스 머리 0.577(간격 0.018), 가림 없음 |
| 구역 12 단 끝 | 15도, 대상 0.332(앨리스 발 부근) | 47도, 대상 0.588 / 머리 0.568, 가림 없음 |
| 5m 탑 끝에서 7m 앞 바닥 대상 | - | 49도, 간격 0.016, 가림 없음 |
| 같은 높이 5m, 높은 발판, 키 큰 대상, 보스, 좁은 통로 | 15 / 10 / 1 / 15 / 15도 | 같음(변화 없음) |
| 3m 원 궤도(가까운 대상) | 15도 | 17도(마커가 앨리스 머리와 겹치지 않게 2도 올라감), 일직선 최대 0.55도 |
| 앨리스도 못 보는 벽 뒤 대상 | 15도 | 15도 유지(변화 0.00), 2초 가림 해제 전까지 락온 유지 |
| 낮은 대상 진입·전환·해제(60fps 고정) | - | 프레임당 최대 회전 3.52 / 4.14 / 0.000도, 해제 시 축 유지 |

### 사용자 재검증과 최종 승인 (2026-12-11)

사용자가 구역 12 수정 후 직접 플레이해 락온 시 낮은 대상과 마커가 정상적으로 보이는 것을 확인했고 추가 수정 요청은 없었다. 사용자가 Phase 2 최종 검수와 PR #8 병합을 승인했고, 현재 구현과 튜닝값을 Phase 2 개발 기준으로 채택했다(DD-025). 기획 담당자 확인이 필요한 Q-025~Q-029는 미결로 남는다.

구역 12 위쪽 단 안쪽 깊은 곳(z 32)에서는 단 모서리가 앨리스 눈도 가려 락온이 되지 않는다. 이는 기존 대상 선택 규칙(Q-028)이며 이번 수정 범위가 아니다.

## 알려진 제한

- 공중 가속 수치가 기획자 답변과 다르다(Q-025, D 유지).
- 보스 화면 밖 선택·가림·우선순위·휠 전환 범위는 임시 정책이다(Q-026).
- 가시성·거리 기준은 임시다(Q-028). 판정 높이는 루트 기준 1.2m 고정(165cm 가슴, DD-028)이라 앉기 등 자세 변화가 생기면 다시 정해야 한다.
- 다른 락온 대상은 장애물로 보지 않는다. 큰 적 뒤에 숨은 적도 고를 수 있다(Q-028).
- 상하 각도 계산과 시야 확인은 HardLookAt·명목 반경 기준이다. Deoccluder가 카메라를 당기면 실제 화면 구도는 계산과 다를 수 있다.
- 시야 확인은 대상 기준점 한 점만 본다. 기준점이 보이면 대상 몸 아래쪽 일부는 앨리스 머리에 가려질 수 있다(구역 12에서 대상 위쪽과 마커는 보임).
- 락온 전용 옆걸음·뒷걸음 애니메이션이 없어 현재 이동 블렌드 트리를 그대로 쓴다(Q-029).
- 선행 보정 때문에 원 궤도 이동을 멈추면 카메라가 3~6도 지나쳤다가 돌아온다. 끄려면 `yawLeadFactor`를 0으로 둔다(대신 걷기 원 궤도에서 약 8도 지연).
- 추적 사항(간헐 실패 테스트): `LockOnTargetingTests.RealInputActions_MiddleButtonAndWheel_DriveLockOn`이 PR #9 전체 PlayMode 실행(2026-12-11)에서 한 번 "middle button via Player/RecenterCamera acquires" 실패(대상 null)했고, 같은 클래스 단독 재실행 2회는 22/22 통과. 가상 마우스 입력 이벤트와 프레임 타이밍에 의존하는 테스트로 추정하며 원인은 미확정. 같은 실행에서 `LockOnCameraTests.BossRadius_SmoothlyTo6_AndBackOnRelease`도 한 번 실패(반경 변화 0.66 > 0.5)한 뒤 재실행에서 통과. PR #10(165cm 스케일, 2026-12-11) 전체 실행에서도 1회 실패, 단독 재실행 22/22 통과. 미해결. 다시 실패하면 입력 이벤트 처리 프레임과 대기 프레임 수를 기록해 조사한다. 이동 코드 변경과는 관련이 없다(락온 코드 미변경).
  - **원인 확인·수정(기술 부채 B, 2026-12-12)**: Editor OS 포커스 의존(테스트 격리 문제). 아래 [기술 부채 B](#기술-부채-b-실제-입력-락온-테스트의-os-포커스-의존-2026-12-12) 참고.
  - 챕터 0 2단계(PR #13, 2026-12-12): 이전까지 전체 실행에서 가끔 실패하던 것이 이번에는 Editor 전체 PlayMode 2회 모두 실패했다(318/319). 단독 실행 통과, `DialogueRunnerTests`·`ScreenFadeTests`와 함께 실행하면 통과. 대사 코드가 없는 조합(`GameplayInputGateTests` + `LockOn*` 5개 픽스처)에서도 104/105로 재현됐고, 이 테스트와 `PlayerLockOn`·`PlayerInputReader`·`GameplayInputGate`는 main(29db5c0)과 같다. 1단계에서는 main(a5badde)에서도 전체 3회 중 1회 실패했다([GameFlow 검증 결과](GameFlow.md)). 사용자 Editor 직접 검수(LockOnTest: 락온, 휠 전환, 락온 중 이동·카메라, 해제, 해제 뒤 자유 카메라)는 통과했지만 자동 테스트 실패 원인은 해결되지 않았다. **3단계 착수 전에 실패 빈도가 높아진 원인을 별도로 조사한다.** 테스트 기준 완화·삭제·실패 무시로 해결하지 않는다.
- 개발 빌드는 실행 확인(20초, 로그 오류 없음)만 했고 실제 마우스·키보드 입력은 확인하지 않았다.

## 기술 부채 B: 실제 입력 락온 테스트의 OS 포커스 의존 (2026-12-12)

`LockOnTargetingTests.RealInputActions_MiddleButtonAndWheel_DriveLockOn`의 간헐 실패 원인을 조사하고 테스트를 격리했다. 런타임 결함이 아니라 테스트 환경 격리 문제다. 사용자 Editor 직접 검수(LockOnTest의 락온, 휠 전환, 락온 중 이동·카메라, 해제, 해제 뒤 자유 카메라)는 이 테스트와 별개로 통과했다.

### 원인 (확인됨)

- 수정 전 테스트는 InputTestFixture 없이 실제 장치 목록에 마우스를 추가하고, Input System 기본 설정 그대로 입력을 넣었다.
- Editor가 OS 포커스를 잃으면(`Application.isFocused == false`) 기본 설정 두 가지 때문에 입력이 게임에 오지 않는다.
  - `BackgroundBehavior.ResetAndDisableNonBackgroundDevices`: 새 마우스가 추가 직후 비활성화된다.
  - `EditorInputBehaviorInPlayMode.PointersAndKeyboardsRespectGameViewFocus`: 마우스 이벤트가 게임(Dynamic) 갱신이 아니라 Editor 갱신에서 처리된다.
- 그래서 `Player/RecenterCamera`가 눌림을 보지 못하고 첫 단언 "middle button via Player/RecenterCamera acquires"가 실패한다(기대 대상 `C`, 실제 `null`).
- 이전 테스트의 상태 누수나 실행 순서 의존이 아니다: InputTestFixture를 쓰는 테스트 없이 `LockOn*` 4개 클래스만 돌려도 포커스가 없으면 같은 실패가 났다. 실패 시점에도 전역 actions·RecenterCamera는 활성이었고 설정 값은 기본값이었다.
- 전체 실행에서 자주 실패한 이유: 이 테스트는 약 180번째(수 분 뒤)에 실행되어, 그 전에 Editor가 포커스를 잃을 가능성이 높다. 단독·짧은 조합은 포커스를 잃기 전에 끝나 통과했다.
- **확인하지 못한 것**: 테스트 실행 중 Editor가 포커스를 잃은 외부 원인(어떤 창·조작이 포커스를 가져갔는지)은 확인하지 못했다. 상실 시점은 실행마다 달랐고(시작 후 4.7초, 16초 등) 특정 테스트와 맞물리지 않았다. 수정은 포커스 의존 자체를 없애므로 이 원인과 무관하다.

### 재현 (main `b4f1b37`, Editor `-runTests`, 로그는 저장소 밖 `_Verification/LockOnFlake/`)

| 실행 | 조건 | 결과 | 대상 테스트 시점 포커스 |
|---|---|---|---|
| A | 단독 | 1/1 통과 | 있음 |
| B ×2 | `GameplayInputGateTests` + `LockOnTargetingTests` | 2회 모두 49/50 | 없음 |
| C | `LockOnCamera/Framing/Movement/Targeting` | 76/77 | 없음 |
| D | 단독 + 실행 중 다른 창으로 포커스 이동 | 0/1, 같은 단언·값 | 없음 |
| H | 단독 + Unity 창 최소화(수정 전 코드) | 0/1, 같은 단언·값 | 없음 |

### 수정 (테스트만, 런타임 변경 없음)

- 이 테스트 안에서 `GameplayInputGateTests`·`DialogueRunnerTests`와 같은 방식으로 격리한다.
  - `InputFixtureActions.Remember()` → `InputTestFixture.Setup()` → 이 테스트 동안에만 `AllDeviceInputAlwaysGoesToGameView`, `IgnoreFocus` → 가상 마우스 추가 → `InputFixtureActions.Ensure()`(전역 actions를 가상 마우스에 다시 바인딩).
  - `finally`: 리더 비활성화 → `InputTestFixture.TearDown()`(가상 장치 제거, 실제 장치·Input System 상태 복원) → 그 안쪽 `finally`에서 `InputFixtureActions.Restore()`(전역 actions·설정 값 복원). 단언 실패나 예외에서도 실행된다.
  - 끝에 `InputFixtureActions.IsRestored`로 전역 상태가 테스트 이전과 같은지 확인한다.
- 입력은 여전히 실제 `Player/RecenterCamera`·`Player/SwitchTarget` 액션과 `PlayerInputReader.Update`를 거친다. 단언(대상 C 획득, 시점 정리 없음, 휠 위·아래 전환 방향과 대상, 이벤트 순서)은 바꾸지 않았다.
- `InputFixtureActions`가 Editor 전용(`#if UNITY_EDITOR`)이라 이 테스트도 같은 조건으로 감쌌다. Editor 테스트 수는 같다.

### 검증 (수정 후)

진단은 저장소 밖 임시 Editor 스크립트(커밋하지 않음, 검증 뒤 삭제)로 포커스·프레임·일시 정지 여부·장치 활성·RecenterCamera 단계를 기록했다.

| 실행 | 조건 | 결과 | 확인 내용 |
|---|---|---|---|
| E | 단독, 포커스 있음 | 1/1 | 가상 마우스만 연결, 설정 적용, RecenterCamera `Performed` |
| F2 | 단독, Unity 창 최소화 | 1/1 | 대상 테스트 동안 `isFocused=false`, `isPaused=false`, 프레임 진행, 가상 마우스 활성, RecenterCamera `Performed` |
| G | `LockOnCameraTests` 뒤, 다른 창으로 포커스 이동 | 19/19 | 위와 같음(포커스 없음에서 입력 처리) |
| B | 이전 실패 조합, 포커스 있음 / 최소화 | 50/50 / 50/50 | 최소화 실행은 포커스 없음에서 입력 처리 |
| C | 이전 실패 조합, 포커스 있음 / 최소화 | 77/77 / 77/77 | 같음 |
| H | 수정 전 코드, 단독, 최소화 | 0/1 | 같은 조건에서 수정 전에는 실패(대조) |
| I1·I2 | 실패 주입(커밋하지 않음): 중간 `Assert.Fail`, Fixture 설정 중 예외 | 해당 테스트만 실패 | 테스트 뒤 설정 값·actions 에셋·활성 상태·실제 장치 목록이 테스트 전과 같음, 같은 클래스의 나머지 21개 통과 |
| 전체 EditMode | 1회 | 132/132 | |
| 전체 PlayMode | 프로젝트 테스트(`^AlicesLastHope\.`) 2회 | 316/319, 315/319 | 대상 테스트는 2회 모두 통과. 실패는 아래 "새로 발견한 문제"의 3~4건 |
| 전체 PlayMode | 필터 없이 2회(참고) | 프로젝트 테스트 313/319 ×2 | 필터가 없으면 `Explicit` 측정 테스트 2개가 건너뜀, Input System 패키지 `IntegrationTests` 4개가 추가됨(통과 2·건너뜀 2). 대상 테스트 2회 통과 |

### 새로 발견한 문제 (이 수정과 무관, 원인 미확인)

수정 후 전체 실행에서 2단계(PR #13) 전체 실행 때 통과하던 테스트 4개가 실패했다. 같은 4개를 수정 전 테스트 파일(main `b4f1b37`)로 돌려도 똑같이 실패했다(4개만 실행, 4/4 실패). 이 PR의 변경(`LockOnTargetingTests` 한 테스트)과 무관하다.

| 테스트 | 실패 내용 |
|---|---|
| `Chapter0GameFlowSceneTests.RealMap_FallOffMap_RecoversToSafeGround` | 복구 뒤에도 입력 제한이 남음(`gate.IsBlocked` true) |
| `DialogueRunnerTests.VoicedAutoLine_EndsOneSecondAfterVoice` | 논리 시간 6초가 지나도 음성 자동 줄이 끝나지 않음 |
| `ScreenFadeTests.RecoveryFailure_ClearsScreen` | 기대한 "No usable recovery position" 오류 로그가 나오지 않음 |
| `PlayerCameraTests.Collision_PullInDampingComparison_NeverShowsBehindWall(0.05f)` | 벽면과 카메라 간격 -0.008~-0.016m(4회 중 3회 실패, 이전 2단계 실행은 +0.079m) |

- 공통점: 모두 실제 시간(오디오 재생 `AudioSource.isPlaying`, `Time.unscaledDeltaTime`, 실제 프레임 시간)에 영향을 받는 테스트다. 전체 실행 시간도 2단계(약 300초)보다 짧아졌다(149~210초).
- 같은 GPU·드라이버였고 창 최소화·포커스와 무관하게(창이 앞에 있는 상태에서도) 실패했다. 실행 당시 노트북이 배터리 전원이었으나 이것이 원인인지는 확인하지 않았다.
- 원인을 확인하지 못했으므로 테스트나 런타임은 바꾸지 않았다. 별도 조사가 필요하다.

### 처리 결과: 타이밍 테스트 4종 (2026-12-12, PR #14 병합 후 후속 PR)

PR #14는 위 4개 실패가 남은 상태(전체 PlayMode 316/319, 315/319)로 병합됐다. 후속 조사와 수정은 별도 PR(`test/clock-robust-playmode-waits`)에서 했다.

- **원인(확인)**: 런타임 결함이 아니라 테스트의 실제 프레임 속도 의존이다. `Time.captureDeltaTime`은 `deltaTime`만 고정하고 `unscaledDeltaTime`은 실제 프레임 시간을 따른다. `ScreenFader`(unscaled)와 `AudioSource`는 실제 시간으로 진행하는데 테스트는 고정 프레임 수로 기다렸다. 실제 프레임을 30·60 fps로 제한하면 모두 통과하고, 제한 없는 약 240~260 fps에서 4개가 함께 실패했다(2회 재현). 실행 환경의 프레임이 2단계 때보다 빨라진 이유는 확인하지 않았다.
  - A `RealMap_FallOffMap_RecoversToSafeGround`: 순간 이동 뒤 고정 30프레임이 실시간 페이드인 0.25초 + 논리 입력 유지 0.2초보다 짧았다. 실패 순간 게이트 소유자는 복구 하나, 페이드는 `Completed`, 복구는 마지막 유지 단계였다.
  - B `VoicedAutoLine_EndsOneSecondAfterVoice`: 논리 6초(360프레임)가 실제 약 1.9초 만에 지나 2초 음성이 아직 재생 중이었다.
  - C `RecoveryFailure_ClearsScreen`: 고정 120프레임 시점에 실시간 페이드아웃이 진행 중이라 실패 판정과 오류 로그 단계에 도달하지 못했다.
  - D `Collision_PullInDampingComparison_NeverShowsBehindWall`: 회전 입력이 `max(deltaTime, 1/120)`이라 120 fps를 넘으면 초당 300도보다 빠르게(약 250 fps에서 약 625도) 돌았다.
- **수정(테스트만)**: 완료 상태 기반 대기 + 실제 시간 상한([게임 진행 시스템 테스트 시간 원칙](GameFlow.md#테스트-대기-시간-원칙) 참고). D는 `captureDeltaTime = 1/60`으로 초당 300도·90프레임(450도)을 고정하고 이전 값을 `finally`에서 복원한다. 단언과 허용 오차는 바꾸지 않았다.
- **검증(Editor `-runTests`, 로그는 저장소 밖 `_Verification/ClockRobust/`)**: 대상 5건이 실측 약 30·60·113~120·233~253 fps에서 모두 통과(낙하 복구 구간은 무거운 초원 씬이라 제한 없이도 약 110 fps). 관련 5개 클래스 84/84. 전체 EditMode 132/132, 전체 PlayMode(`^AlicesLastHope\.`) **319/319 ×2**. 모든 테스트 뒤 `captureDeltaTime` 0, `timeScale` 1 복원 확인.
- **카메라 감쇠 관련 기술 부채**: [플레이어 시스템 카메라 설정](PlayerSystem.md#카메라-벽-당김-감쇠-기술-부채-2026-12-12) 참고.

## Step 9 전투 씬 차단 (2026-12-21)

- `CombatScenePolicy`(blockLockOn 기본 켬)가 있는 씬에서는 매 프레임 `PlayerLockOn.SetLockOnBlocked(true)`를 유지한다(CombatTest). 실제 대상(`LockOnTarget`)이 있어도 락온되지 않고, 가운데 버튼은 기존대로 시점 정리만 한다(PlayMode `CombatScene_BlocksLockOn_EvenWithCandidate`). 새 개발 더미에는 `LockOnTarget`을 붙이지 않았다.
- 락온 코드·데이터·LockOnTest 씬(개발용 R 포함)·기존 락온 테스트는 그대로다(전체 PlayMode 회귀 통과). Step 9 회피 R은 `Player/Dodge` 액션이며 LockOnTest의 개발 R과 같은 씬에 있지 않다.
