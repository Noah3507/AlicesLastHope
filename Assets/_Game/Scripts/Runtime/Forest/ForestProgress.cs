using System;
using System.Collections.Generic;
using AlicesLastHope.GameFlow;

namespace AlicesLastHope.Forest
{
    /// <summary>조우 상태(Step 11). 정리(Cleared)는 세션에 남고, 진행 중(Active)은 씬 범위라 재시작하면 처음(Pending)으로 돌아간다(D2).</summary>
    public enum ForestEncounterState
    {
        Pending = 0,
        Active = 1,
        Cleared = 2,
    }

    /// <summary>
    /// 마력숲 진행 상태(순수 C#, Step 11 DD-110). 세션 기록(<see cref="GameSessionState"/>)이 원본이고, 이 객체는 씬 안의 조우 진행(Active)과
    /// 변경 알림·목표 도출을 맡는다. 확정 메서드는 세션 기록을 먼저 바꾸고 <see cref="Changed"/>를 알린다. 연출(대본)은 이 상태 전이를 부를 뿐이라
    /// 이후 Timeline 컷신으로 바꿔도 전이는 그대로다(Step 13).
    /// </summary>
    public sealed class ForestProgress
    {
        readonly Dictionary<string, ForestEncounterState> encounters = new();
        readonly List<string> order = new();

        public event Action<string> Changed;

        public bool ArrivalSeen => GameSessionState.ForestArrivalSeen;
        public bool NpcMet => GameSessionState.ForestNpcMet;
        public bool Completed => GameSessionState.ForestCompleted;
        public bool CombatUnlocked => GameSessionState.CombatUnlocked;
        public bool RewardClaimed => GameSessionState.ForestRewardClaimed;
        public string Checkpoint => GameSessionState.ForestCheckpoint;
        public IReadOnlyList<string> EncounterOrder => order;

        /// <summary>조우 식별자를 순서대로 등록한다. 세션에서 이미 정리된 조우는 Cleared로 시작한다.</summary>
        public void Register(IEnumerable<string> encounterIds)
        {
            encounters.Clear();
            order.Clear();
            foreach (var id in encounterIds)
            {
                if (string.IsNullOrEmpty(id) || encounters.ContainsKey(id)) continue;
                order.Add(id);
                encounters[id] = GameSessionState.IsEncounterCleared(id) ? ForestEncounterState.Cleared : ForestEncounterState.Pending;
            }
        }

        public ForestEncounterState StateOf(string id) => id != null && encounters.TryGetValue(id, out var s) ? s : ForestEncounterState.Pending;
        public int IndexOf(string id) => order.IndexOf(id);
        public int ClearedCount
        {
            get
            {
                int n = 0;
                foreach (var kv in encounters) if (kv.Value == ForestEncounterState.Cleared) n++;
                return n;
            }
        }

        public bool CanTalkToNpc => !NpcMet && !Completed;
        /// <summary>조우 진입 조건: NPC 대화 뒤, 완료 전, 아직 시작·정리되지 않은 조우. 순서를 강제하지 않는다(건너뛰기 허용, D3).</summary>
        public bool CanEnter(string id) => NpcMet && !Completed && encounters.ContainsKey(id) && encounters[id] == ForestEncounterState.Pending;
        public bool CanFinish => NpcMet && !Completed;

        public string DeriveObjective()
        {
            if (Completed) return Chapter0ObjectiveIds.None;
            return NpcMet ? Chapter0ObjectiveIds.ForestChaseHorse : Chapter0ObjectiveIds.ForestGetWatch;
        }

        public void MarkArrivalSeen()
        {
            if (ArrivalSeen) return;
            GameSessionState.MarkForestArrivalSeen();
            Changed?.Invoke("arrival");
        }

        public void MarkNpcMet()
        {
            if (NpcMet) return;
            GameSessionState.MarkForestNpcMet();
            Changed?.Invoke("npc");
        }

        /// <summary>조우 시작(진입). 체크포인트를 이 조우 입구로 옮긴다(D2). 처음 시작이면 true.</summary>
        public bool BeginEncounter(string id)
        {
            if (!CanEnter(id)) return false;
            encounters[id] = ForestEncounterState.Active;
            GameSessionState.SetForestCheckpoint(id);
            Changed?.Invoke("encounter:" + id);
            return true;
        }

        /// <summary>조우 정리 확정(한 번). 처음 확정이면 true.</summary>
        public bool ClearEncounter(string id)
        {
            if (!encounters.ContainsKey(id) || encounters[id] == ForestEncounterState.Cleared) return false;
            encounters[id] = ForestEncounterState.Cleared;
            GameSessionState.MarkEncounterCleared(id);
            Changed?.Invoke("cleared:" + id);
            return true;
        }

        public void MarkCompleted()
        {
            if (Completed) return;
            GameSessionState.MarkForestCompleted();
            Changed?.Invoke("completed");
        }

        public override string ToString()
        {
            var sb = new System.Text.StringBuilder();
            sb.Append($"arrival={ArrivalSeen} npc={NpcMet} combat={CombatUnlocked} checkpoint='{Checkpoint}' reward={RewardClaimed} potions={GameSessionState.HeartPotionCount} completed={Completed} [");
            for (int i = 0; i < order.Count; i++) sb.Append(i == 0 ? "" : " ").Append(order[i]).Append(':').Append(encounters[order[i]]);
            return sb.Append(']').ToString();
        }
    }
}
