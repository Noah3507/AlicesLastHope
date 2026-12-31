using System.Collections.Generic;
using AlicesLastHope.Inventory;
using UnityEngine;

namespace AlicesLastHope.GameFlow
{
    /// <summary>
    /// 앱 실행 중에만 유지되는 세션 상태(T-12, Q-047). 저장 파일에 기록하지 않는다.
    /// - 앱 실행·Editor Play 시작: 초기화(도메인 리로드 설정과 무관하게 SubsystemRegistration에서).
    /// - 스테이지 재시작·씬 전환: 유지.
    /// - 이후 타이틀 메뉴의 "새 게임"은 <see cref="StartNewGame"/>을 호출한다(메뉴는 아직 없음).
    /// </summary>
    public static class GameSessionState
    {
        /// <summary>이번 실행에서 오프닝을 끝까지 봤는지. 오프닝 단계(3단계)에서 <see cref="MarkOpeningSeen"/>로 켠다.</summary>
        public static bool OpeningSeen { get; private set; }

        /// <summary>
        /// 이번 실행에서 거인의 방 도착 연출(GR-01~03)을 끝까지 봤는지(7단계). 같은 거인의 방 스테이지를 다시 시작하면 도착 연출을 생략한다.
        /// 다음 스테이지 재진입·저장 정책은 미결(7단계 문서)이며 여기서는 세션 범위만 다룬다.
        /// </summary>
        public static bool GiantRoomArrivalSeen { get; private set; }

        /// <summary>거인의 방 탈출을 마쳤는지(7-2, 티컵 탈출 확정 시점). 다음 스테이지가 없어 임시 완료 화면만 이 값을 본다(U-9). 새 게임에서 초기화.</summary>
        public static bool GiantRoomCompleted { get; private set; }

        /// <summary>
        /// 이번 세션에서 전투 조작이 해금됐는지(Step 9, 최신 스토리 기획 11p: 마력숲 첫 잡몹 조우 때 해금 예정). 새 게임에서 초기화, 스테이지 재시작·씬 전환에서는 유지.
        /// 이 값만으로 전투가 켜지지 않는다: 씬의 전투 허용 정책(<c>CombatScenePolicy</c>)이 있어야 하며 초원·거인의 방에는 없다.
        /// </summary>
        public static bool CombatUnlocked { get; private set; }

        /// <summary>현재 세션 번호. 새 게임마다 1씩 오른다(진단용).</summary>
        public static int SessionSerial { get; private set; }

        // ---------------------------------------------------------------- Step 11 마력숲(DD-110). 모두 세션 범위, 새 게임·앱 실행에서 초기화.

        static readonly HashSet<string> clearedEncounters = new();
        static readonly HashSet<string> encounterLines = new();

        /// <summary>
        /// 세션 인벤토리(Step 15, DD-138). 마력숲의 <see cref="PlayerInventory"/>가 여기에 연결돼 사망·체크포인트 재시작 뒤에도 이어진다.
        /// 새 게임·앱 실행에서는 새 모델로 바꾼다(이전 씬에 남은 참조가 새 세션을 바꾸지 못하게).
        /// </summary>
        public static InventoryModel Inventory { get; private set; } = new();

        /// <summary>스테이지를 넘어 이어 가는 보유 아이템 식별자(<c>ItemDefinition.id</c>, 획득 순서). 티컵 탈출 확정 때 저장한다(D13).</summary>
        public static IReadOnlyList<string> CarriedItemIds
        {
            get
            {
                var ids = new List<string>();
                foreach (var id in Inventory.ListedIds) if (Inventory.Has(id)) ids.Add(id);
                return ids;
            }
        }
        /// <summary>이어 가는 인벤토리가 해금돼 있는지(I키 사용 가능).</summary>
        public static bool InventoryUnlocked => Inventory.IsUnlocked;
        /// <summary>인벤토리를 한 번이라도 저장했는지(저장 전 마력숲 직접 실행과 구분).</summary>
        public static bool HasCarriedInventory { get; private set; }
        /// <summary>마력숲 도착 연출(암전 → 목표 → 발견 대사)을 봤는지. 체크포인트 재시작에서는 생략한다.</summary>
        public static bool ForestArrivalSeen { get; private set; }
        /// <summary>흰 토끼·흔들말 대화(NPC 상호작용)를 마쳤는지.</summary>
        public static bool ForestNpcMet { get; private set; }
        /// <summary>전투 조작 안내(30초, D6)를 이번 세션에서 이미 보였는지.</summary>
        public static bool CombatTutorialShown { get; private set; }
        /// <summary>마지막 유효 체크포인트(조우 식별자). 비었으면 도착 지점.</summary>
        public static string ForestCheckpoint { get; private set; } = string.Empty;
        /// <summary>완전히 정리한 조우 식별자(D2: 다시 생성하지 않는다).</summary>
        public static IReadOnlyCollection<string> ForestClearedEncounters => clearedEncounters;
        /// <summary>3번째 조우 보상(하트 물약 5개)을 받았는지(D7, 세션 1회).</summary>
        public static bool ForestRewardClaimed { get; private set; }
        /// <summary>세션 하트 물약 수(읽기 전용). 수량은 <see cref="Inventory"/> 한 곳에만 있다(DD-141).</summary>
        public static int HeartPotionCount => Inventory.CountOf(ItemIds.HealPotion);
        /// <summary>경기장 입구 연출까지 마쳤는지(D12). 경기장·보스 진행과는 무관하다.</summary>
        public static bool ForestCompleted { get; private set; }
        /// <summary>경기장 안(관문 안쪽 바닥)에 들어간 적이 있는지(Step 19-2). 사망 뒤 재시작 위치만 정한다: 켜져 있으면 관문 안쪽, 아니면 외부 도착 지점.</summary>
        public static bool ArenaEntered { get; private set; }

        /// <summary>경기장에서 유니콘을 정식으로 처치했는지(Step 21-2). 시험 전투는 기록하지 않는다.</summary>
        public static bool UnicornDefeated { get; private set; }

        public static void MarkOpeningSeen() => OpeningSeen = true;
        public static void MarkGiantRoomArrivalSeen() => GiantRoomArrivalSeen = true;
        public static void MarkGiantRoomCompleted() => GiantRoomCompleted = true;
        /// <summary>전투 해금(Step 11: 마력숲 첫 조우 진입 때 <c>ForestFlow</c>가 호출한다).</summary>
        public static void UnlockCombat() => CombatUnlocked = true;

        /// <summary>인벤토리를 안정 식별자로 저장한다(티컵 탈출 확정, D13). 빈 식별자·중복은 건너뛴다.</summary>
        public static void SaveInventory(IEnumerable<string> itemIds, bool unlocked)
        {
            Inventory.ReplaceUniqueItems(itemIds, unlocked);
            HasCarriedInventory = true;
        }

        /// <summary>
        /// 스테이지 인벤토리 전체(수량·새 표시·퀵슬롯·기록)를 세션으로 복사한다(티컵 탈출 확정).
        /// 마지막 선택만 비운다: 마력숲에서 처음 열 때는 하트 물약을 먼저 고른다.
        /// </summary>
        public static void SaveInventory(InventoryModel source)
        {
            if (source == null) return;
            Inventory.CopyFrom(source);
            Inventory.RememberSelection(null);
            HasCarriedInventory = true;
        }

        /// <summary>세션 모델을 직접 바꾼 경로(개발 도구 지급)에서 이월 상태만 표시한다.</summary>
        public static void MarkInventoryCarried() => HasCarriedInventory = true;

        public static void MarkForestArrivalSeen() => ForestArrivalSeen = true;
        public static void MarkForestNpcMet() => ForestNpcMet = true;
        public static void MarkCombatTutorialShown() => CombatTutorialShown = true;
        public static void SetForestCheckpoint(string encounterId) => ForestCheckpoint = encounterId ?? string.Empty;
        public static bool IsEncounterCleared(string encounterId) => !string.IsNullOrEmpty(encounterId) && clearedEncounters.Contains(encounterId);
        /// <summary>조우 정리를 기록한다. 처음 기록이면 true(정리 확정은 한 번).</summary>
        public static bool MarkEncounterCleared(string encounterId) => !string.IsNullOrEmpty(encounterId) && clearedEncounters.Add(encounterId);
        /// <summary>조우 진입 대사를 이번 세션에서 처음 보이는지. 처음이면 기록하고 true.</summary>
        public static bool TryMarkEncounterLine(string encounterId) => !string.IsNullOrEmpty(encounterId) && encounterLines.Add(encounterId);
        public static bool EncounterLineShown(string encounterId) => !string.IsNullOrEmpty(encounterId) && encounterLines.Contains(encounterId);
        /// <summary>보상을 한 번만 지급한다. 처음이면 물약 수를 더하고 true.</summary>
        public static bool TryClaimForestReward(int heartPotions)
        {
            if (ForestRewardClaimed) return false;
            ForestRewardClaimed = true;
            Inventory.Add(ItemIds.HealPotion, heartPotions);
            return true;
        }
        public static void MarkForestCompleted() => ForestCompleted = true;
        public static void MarkArenaEntered() => ArenaEntered = true;
        /// <summary>유니콘 처치를 기록하고 첫 처치 크로노를 준다. 세션에 한 번만: 이미 기록했으면 아무것도 바꾸지 않고 false.</summary>
        public static bool TryRecordUnicornDefeat(int chrono)
        {
            if (UnicornDefeated) return false;
            UnicornDefeated = true;
            Inventory.AddChrono(chrono);
            return true;
        }

        /// <summary>앱을 끄지 않고 새 게임을 시작할 때 세션 상태를 처음으로 돌린다.</summary>
        public static void StartNewGame()
        {
            ResetValues();
            SessionSerial++;
        }

        static void ResetValues()
        {
            OpeningSeen = false;
            GiantRoomArrivalSeen = false;
            GiantRoomCompleted = false;
            CombatUnlocked = false;
            Inventory = new InventoryModel();
            HasCarriedInventory = false;
            ForestArrivalSeen = false;
            ForestNpcMet = false;
            CombatTutorialShown = false;
            ForestCheckpoint = string.Empty;
            clearedEncounters.Clear();
            encounterLines.Clear();
            ForestRewardClaimed = false;
            ForestCompleted = false;
            ArenaEntered = false;
            UnicornDefeated = false;
        }

        /// <summary>테스트 전용: 실행 직후 상태로 되돌린다(정적 상태가 테스트 순서에 영향을 주지 않게 TearDown에서 쓴다).</summary>
        internal static void ResetForTests() => ResetOnLaunch();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnLaunch()
        {
            ResetValues();
            SessionSerial = 0;
        }
    }
}
