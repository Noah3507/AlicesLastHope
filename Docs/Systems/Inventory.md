# 인벤토리(임시 최소 구현, 7-2)

거인의 방에서 접이식 자와 티스푼을 보관하기 위한 **임시 최소 인벤토리**다. 정식 인벤토리 기획(슬롯·정렬·분류·사용·장착·저장)은 아직 없으므로, 나중에 바꿀 부분을 아래에 따로 적었다. 결정은 [DD-079](../DESIGN_DECISIONS.md), 남은 질문은 [Q-091](../OPEN_QUESTIONS.md)를 본다.

## 구성

| 구성 요소 | 역할 | 위치 |
| --- | --- | --- |
| `ItemDefinition` (ScriptableObject) | id, 표시 이름, 설명, 아이콘(없음 허용), 종류(`KeyItem`/`Weapon`) | `Scripts/Runtime/Inventory/ItemDefinition.cs`, 데이터 `Assets/_Game/Data/Items/` |
| `PlayerInventory` | 아이템 목록(로직만). 중복(같은 정의·같은 id) 거부, `Changed` 이벤트, 잠금 해제, NEW(미확인) 표시, `FirstOfKind(Weapon)` 무기 연결 지점 | 플레이어 GameObject |
| `InventoryController` | 입력(`Player/Inventory` I, `UI/Cancel` ESC), 열기 거부 조건, 입력 제한 소유, ESC 점유, 강제 닫기 | `GameFlow` |
| `InventoryView` / `InventoryRowView` | 표시만(키보드 전용, 선택 없음) | `GiantRoomHud` 캔버스(정렬 99) |

로직(`PlayerInventory`)과 UI(`InventoryView`)는 분리돼 있다. 진행 코드는 `PlayerInventory`만 바꾸고, 화면은 열 때 목록을 다시 그린다.

## 동작

- **잠금 해제**: 처음으로 아이템(접이식 자)을 얻을 때 `Unlock()`. 그전에는 I를 눌러도 열리지 않는다.
- **열기**: I. 게임플레이 중(입력 제한 없음, 재시작·로드·낙하 복구 아님, 컷신 대사 아님, 암전 아님)에만 열린다. 열리면 입력 제한(`GameplayInputGate`)을 자기 토큰으로 걸어 이동·점프·상호작용이 멈춘다. 커서 잠금은 그대로 둔다(U-6).
- **닫기**: I 또는 ESC. ESC는 열려 있는 동안 `EscapeKeyClaim`으로 점유하므로 개발용 커서 잠금 해제(`DevCursorLock`)가 같은 ESC를 처리하지 않는다(닫은 프레임까지 포함).
- **강제 닫기**: 재시작·스테이지 로드 시작, 낙하 복구 시작, 컷신 대사 시작, 비활성화. `LastCloseReason = Forced`.
- **NEW 배지**: 획득 뒤 처음 열 때만 보인다(열면 `MarkAllSeen`).
- **튜토리얼 모드**: 자 획득 연출이 입력 제한을 가진 채 `BeginTutorial(owner)`를 부르면 그 동안만 제한 중에도 I로 열 수 있다. 안내 3종(★)은 `StageNoticeView` 안내 칸에 표시한다.
- **아이콘**: 제작하지 않았다. 아이콘이 없으면 아이콘 칸을 숨기고 이름·설명 문구로 표시한다.
- **자**: 다리를 놓으면 인벤토리에서 제거된다. **티스푼**: 남는다(무기, 이후 전투 단계에서 `FirstOfKind(ItemKind.Weapon)`로 연결).

## 화면

- 1920×1080 기준 640×640 창(제공 PNG `UI_InvPanel_02`), 제목 "인벤토리", 구분선 `UI_InvDivider_02`, 행 높이 136·간격 144(7-2 검수 전 104·112), NEW `UI_InvNew_02`.
- 설명(21px)은 세 줄 칸(82px)에 띄어쓰기 자리에서 줄을 나눈다(`WordWrap.ByWords`, 단어 중간 줄바꿈 방지). 세 줄을 넘는 설명만 마지막에 말줄임한다. 접이식 자·티스푼 설명은 두 줄로 모두 보인다(7-2 검수, DD-084). 한 화면에 세 행까지 들어간다.
- 선택 줄 이미지 `UI_InvSelectedRow_02`는 가져오기만 했다. 선택·사용 기능이 없어 가짜 선택 표시는 하지 않는다.
- CanvasScaler(Scale With Screen Size, 일치 0.5)로 16:9·16:10·4:3·21:9에서 화면 안에 들어가고 오른쪽 안내 칸과 겹치지 않는다(EditMode 계산 테스트).
- GameHud 프리팹은 수정하지 않았다. 거인의 방 빌더가 별도 캔버스를 만든다.

## 나중에 교체할 부분

| 항목 | 현재(임시) | 교체 조건 |
| --- | --- | --- |
| 슬롯·정렬·분류 | 획득 순 목록 | 정식 인벤토리 기획 |
| 선택·사용·장착 | 없음 | 아이템 사용 기획 |
| 아이콘 | 없음(이름 표시) | 아이콘 에셋 |
| 저장 | 씬 안에서만 유지(재시작·새 게임 시 초기화) | 세이브 기획 |
| 공용 HUD 통합 | 거인의 방 빌더가 만든 별도 캔버스 | GameHud 프리팹 담당 조율 후 통합 |
| 무기 연결 | `FirstOfKind(Weapon)` 조회 지점만 | 전투 단계 |
