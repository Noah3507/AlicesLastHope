# 적: 아기 인형 (Step 10)

> **Step 16 최종 승인(DD-162, 2026-12-24)**: 추적 2.2 m/s, 회전 360°/s, 예고 0.65초, 경직 0.35초, 멈칫 1.0초와 넉백이 현재 값이다. 아래 수치는 Step 10의 이전 승인값이다. [이동·전투·타격감 개선](GameplayFeel.md)

최초 작성: 2026-12-21. 근거: 사용자 Step 10 최종 구현 요청서(D1~D11 승인), 1208 잡몹 명세, Step 9 피해 계약(DD-099). 결정 기록은 DD-102~DD-109, 관련 질문은 Q-114~Q-119.
**상태: 사용자 직접 플레이 검수 12/12 통과, 최종 승인(DD-109, 2026-12-21).** 아래 수치는 현재 값으로 채택됐다. 발 미끄러짐 등 세부 표현 개선(Q-117)은 후속 통합 검수로 보류. 이후 조정은 DD-019 절차를 따른다.

**Step 14 변경(DD-134):** `BabyDollController`가 조우 공통 기반 `EncounterEnemy`를 상속한다(`Health`·`SetTarget`·`Defeated`). AI·이동·수치·연출은 그대로다. 마력숲은 아기 8마리와 [오뚝이](EnemyBubbleTumbler.md) 4마리의 혼합 조우로 바뀌었다. 사용자 검수 17/17 통과로 최종 승인됐다(DD-136, 2026-12-22).

## 범위

- 포함: 제공된 아기 모델·텍스처·7개 애니메이션 가져오기(Humanoid), 재사용 가능한 `BabyDoll` 프리팹, 추적·예고·3연속 휘두르기·멈칫·피격 경직·사망 AI, 실제 앨리스와 양방향 전투, Enemy 레이어(D5), 적 활동 조건(D6), 턱·계단·경사·머리 위 착지 처리, 사망 페이드, CombatTest 아기 구역과 개발 키, 자동 테스트.
- 제외(후속): 오뚝이(Step 11), 마력숲 배치·전투 해금·조우 연출, NavMesh 경로 탐색(D7 교체 지점만), 드롭·재화·리스폰, 체력바·타격 이펙트·사운드, 정식 컷씬 연동(훅만 제공), 시각 손 위치와 판정 거리 일치 작업(Q-116).

## 구성

| 파일 | 역할 |
| --- | --- |
| `Scripts/Runtime/Enemies/BabyDollBrain` | 순수 C# 상태 기계(Idle·Chase·Windup·Swing·Recover·Hit·Dead). 논리 시간이 피해를 결정한다(Animator 아님, DD-093). 큰 dt는 창·경계 순서대로 소비하고 휘두르기마다 한 번만 판정한다. |
| `BabyDollController` | 실행 순서 10. 감지(`BabyDollSense`), 타격 확인(`IBabyDollAttack`), CharacterController 직선 추적·회전·중력·지면 탐색·낙하 복구, 머리 위 앨리스 내려보내기, 사망 처리. `ChaseDirection()`이 NavMesh 교체 지점(D7). |
| `BabyDollAnimatorDriver` | 실행 순서 20. 두뇌 상태 → Animator 상태·구간·배속. `CrossFadeInFixedTime(상태, 블렌딩, 0, clipStart / 배속)`(Step 9 DD-100 오프셋 규칙). |
| `BabyDollTuning` | 조정 데이터 `Assets/_Game/Data/Enemies/BabyDollTuning.asset`(빌더는 없을 때만 만든다). |
| `EnemyDeathFade` | 사망 지연 뒤 렌더러별 투명 복사본으로 알파를 낮추고 오브젝트를 제거. 공유 재질은 바꾸지 않는다. |
| `EnemyActivity` | 적 일시 정지 소유자 집합(컷씬·씬 전환 등이 `Suspend(owner)`/`Resume(owner)`). |
| `Scripts/Editor/BabyDollImport`·`BabyDollBuilder` | 가져오기 설정·텍스처 파생·재질, Animator 컨트롤러·프리팹 생성. `CombatTestBuilder`가 아기 구역을 배치한다. |
| `Scripts/Runtime/Dev/DevBabyDollTools` | CombatTest 전용 키(개발 빌드만): Ctrl+Shift+0 재생성, Ctrl+Shift+1 AI 정지 전환, Ctrl+Shift+2 진단 표시. Ctrl+Shift+8 전체 리셋·사망 재시작 때 함께 재생성. |

재사용한 기존 계약: `EnemyHealth`(HP 40), `IDamageable`·`DamageInfo`·`AttackIds`, `PlayerHealth.TryApplyDamage`(피격 무적·넉백·회피 무적은 플레이어 쪽 그대로), `CombatScenePolicy.CombatAllowedNow`. `CombatMath`에는 순수 함수 `HorizontalDistance`·`SurfaceDistance`·`InMeleeReach`만 추가했다. PlayerCombat·PlayerHealth·PlayerController·PlayerAnimatorBridge·PlayerCombatTuning·EnemyHealth·DamageInfo·AttackIds는 바꾸지 않았다.

## 상태와 수치 (1208 명세, 임시 값은 표시)

| 항목 | 값 |
| --- | --- |
| HP | 40 (앨리스 10/10/20 콤보로 처치) |
| 감지 / 놓침 | 수평 6m·높이 차 2m(임시) / 10m·높이 차 3m(임시) |
| 추적 | 3m/s, 회전 540°/s(임시). 표면 간격 0.05m 앞에서 멈춤 |
| 공격 시작 (D1) | 중심 수평 거리 ≤ 1.5m + 시야(벽 가림 없음) + 아기 접지 + 높이 −0.5~+1.0m |
| 예고 | 0.4초, 대상 쪽으로 회전(D3) |
| 휘두르기 | 3회 × 0.35초(합 1.05초), 1회차부터 방향 고정(D3). 회차마다 새 공격 ID, 피해 15 한 번 |
| 타격 판정 (D1) | 아기 표면 → 앨리스 캡슐 표면 ≤ 1.2m, 전방 120°(±60°), 높이 −0.5~+1.0m(임시), 가림 확인 |
| 타격 창 | 클립 접촉 프레임에서 계산: 0.233–0.333 / 0.567–0.700 / 0.933–1.033초 ÷ 배속 1.016 − 회차×0.35 → 논리 0.23–0.33 / 0.21–0.34 / 0.22–0.33초 |
| 회차 경계 | 대상이 판정 밖이면 남은 휘두르기 취소 → 멈칫 |
| 멈칫 (D4) | 0.8초. Recover 클립(0.4초, 휘두르기 끝 자세에서 팔을 내림) 뒤 Idle로 넘어간다 |
| 피격 (D2) | 경직 0.2초, 예고·휘두르기 취소(재피격 시 경직 재시작). 휘두르기 슈퍼아머 옵션 있음(기본 꺼짐). 적 쪽 무적·넉백 없음 |
| 사망 (D9) | 충돌 즉시 끔 → 1.2초(임시, 요청서 ~1.0초) 뒤 0.8초 페이드 → 제거. 드롭·리스폰 없음 |

## 활동 조건 (D6)

아기는 `(전투 허용) && (살아 있는 유효한 앨리스) && !EnemyActivity.IsSuspended`일 때만 움직이고 공격한다. 조건이 깨지면 진행 중인 공격을 취소하고 Idle로 돌아간다.

- 멈추지 않는 것: 인벤토리·대사 등 **입력 차단**(`GameplayInputGate`), 앨리스 경직·회피. 입력 차단 중 공격을 받는 것을 자동 테스트로 확인했다.
- 멈추는 것: 전투 불가(씬 정책·잠금), 앨리스 사망, `EnemyActivity.Suspend`(컷씬·씬 전환이 호출해야 한다).
- 후속 연결(Q-118): 스테이지 컷씬 실행기(`StageCutsceneRunner`)와 씬 전환 로더는 아직 `EnemyActivity`를 부르지 않는다. 마력숲 통합 때 연결한다.

## 이동·지형 (D7·D10)

- CharacterController 반지름 0.2, 높이 1.05, 계단 높이 0.25, 경사 45°. 대상까지 직선 추적.
- 앞쪽 지면 탐색: 몸 반지름 + 0.5m 앞에서, 경사 한계로 오를 수 있는 높이(계단 높이 + 0.7m × tan 45° ≈ 0.95m) 위에서 아래로 쏘아 발 기준 +0.95m ~ −0.45m(`maxStepDown`) 사이의 걸을 수 있는 면을 찾는다. 자기 몸·다른 캐릭터(CharacterController)·피해 대상은 지면으로 보지 않는다. 지면이 없으면 그 방향으로 가지 않는다(1.2m 턱 끝에서 멈춤 확인).
- 바닥까지 내려가지 않는 계단(0.18m × 6단)과 30° 경사로를 올라가 공격하는 것을 확인했다(독립 검수 지적 반영: 처음 구현은 시작 높이 0.3m라 일반 계단·23° 넘는 경사에서 멈출 수 있었다).
- 앨리스 찾기: 없으면 0.5초마다 다시 찾는다(늦게 생기거나 다시 생긴 앨리스).
- 5m 넘게 떨어지면 마지막 접지 위치로 되돌리고 경고 로그를 남긴다(처치·보상·진행 없음).
- 머리 위 착지: 앨리스가 아기 머리 위에 서면(실측 어긋남 0~0.3m에서 재현) 아기가 앨리스 반대쪽으로 몸을 빼서 앨리스가 바닥으로 내려온다. PlayerController 지면 판정은 바꾸지 않았다(Q-119).

## 애니메이션·에셋 (D8·D11)

- 모델 `MOB_Baby.fbx`(VARCO 리그, 정점 24,577·뼈 22, 텍스처 2048²): 크기는 그대로(D8). 바인드 포즈 높이 약 1.1m(y −0.09~1.01), T포즈 폭 1.0m, 깊이 0.38m. 앨리스(165cm)의 약 2/3.
- 애니메이션 FBX 7종은 `mixamorig:` 뼈 경로(배율 0.01)라 Generic으로 모델과 공유할 수 없어(일치 0/340) 모델과 클립 모두 **Humanoid**로 리타깃했다. 루트 모션 끔, 회전·높이·수평 위치 Bake(Hit은 회전 Bake 제외).
- 클립(30fps): Idle 9.933초(반복), Chase 4.033초(반복, 표시 주기 1.0초 ×4.03), Windup 0.4초, Swing 1.067초(×1.016), Recover 0.4초, Hit 1.2초(앞 0.5초를 0.2초로), Death 4.6초(0.55→2.65초 구간을 1.2초로).
- 텍스처: BaseColor(sRGB), Normal, ORM을 URP 마스크(R 금속 ← ORM.B, G 차폐 ← ORM.R, A 매끄러움 ← 1 − ORM.G)로 파생. 재질 `M_Baby`(URP Lit). Tumbler는 가져오지 않았다(Step 11).
- 실측 Animator 재생 시각은 논리 시간과 1프레임(0.017초) 안에서 일치한다(자동 테스트).

## CombatTest 아기 구역

시작 지점(0,0,0)에서 모두 10m 넘게 떨어져 있어 시작하자마자 추적하지 않는다.

| 이름 | 위치 | 확인 항목 |
| --- | --- | --- |
| Baby Flat | (−8, 0, 16) | 기본 추적·공격·처치 (표지 (−8, 0, 8.8)) |
| Baby Pair A / B | (−17.2, 0, 16.5) / (−14.8, 0, 18.5) | 두 마리 동시 (표지 (−16, 0, 10)) |
| Baby Behind Wall | (14, 0, 17.5), 벽 (14, 1.25, 15.6) | 벽 가림·우회 없음 (표지 (14, 0, 15.1)) |
| Baby On Ledge | (−17.5, 1.2, −6), 1.2m 단 | 턱 끝 정지 (표지 (−12.5, 0, −6)) |
| Baby Below Slope | (−8, 0, −17) | 경사 아래에서 추적 |

## 사용자 직접 플레이 검수 결과

2026-12-21 12/12 통과. 판정 1.2m 유지(Q-116), 현재 임시 수치·사망 1.2초·크기 채택(Q-115, D8), 머리 위 착지 A안 채택(Q-119). 추적 3m/s의 발 미끄러짐(Q-117)은 후속 통합 검수로 보류.

## 후속 연결 지점 (Q-114 아기 부분, Q-118)

- 대상: 씬의 `PlayerHealth`를 한 번 찾는다. 마력숲에서 앨리스가 여러 번 생성되면 `SetTarget`으로 넘긴다.
- 전투 해금: `CombatScenePolicy`·`GameSessionState.UnlockCombat()`(Q-111) 그대로.
- 다수 적: 각자 독립. 동시 공격 수 제한 없음.
- 처치 이벤트: `BabyDollController.Defeated`(재화·진행·카운트는 미연결).
- 리셋: CombatTest는 `DevCombatTestTools.ResetPerformed`로 재생성. 정식 스테이지는 씬 재로드(Q-110).

## 마력숲 배치 (Step 11, DD-114·DD-116)

- `ForestEncounter`가 프리팹 인스턴스를 비활성으로 두었다가 구역 진입 확정 때 켜고 `SetTarget(PlayerHealth)`, `Defeated`를 구독한다. 전원 `Defeated`일 때만 정리 확정(비활성·파괴는 처치 아님). 조우 5곳 2/2/3/2/3마리([마력숲](../Levels/Chapter1_MagicForest.md)).
- 컷씬·씬 전환 중 정지: `StageCutsceneRunner`와 마력숲 도착 전환이 `EnemyActivity.Suspend`를 잡고 모든 경로에서 푼다(Q-118 결정). 인벤토리·게임플레이 대사는 적을 멈추지 않는다.
- 리셋: 정식 스테이지는 사망 때 씬 재로드. 정리한 조우는 다시 나오지 않고 진행 중이던 조우는 모두 HP 가득·대기로 다시 시작한다.
- 아기 AI·수치·애니메이션은 Step 10 그대로다(변경 없음).
