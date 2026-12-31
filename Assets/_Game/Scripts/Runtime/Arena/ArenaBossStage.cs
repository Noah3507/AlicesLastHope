using System.Collections;
using AlicesLastHope.Combat;
using AlicesLastHope.Forest;
using AlicesLastHope.GameFlow;
using AlicesLastHope.UI;
using UnityEngine;

namespace AlicesLastHope.Arena
{
    /// <summary>
    /// 경기장의 정식 보스전 진행(Step 21-2): 시작 구역 → 짧은 암전과 등장 → 전투(<see cref="ArenaBossFight"/>) → 처치 기록·보상 → 승리 화면 → 조작 복구.
    /// <para>처치 기록과 크로노는 보스 HP가 0이 된 순간 <see cref="GameSessionState.TryRecordUnicornDefeat"/>에서 한 번만 함께 바뀐다. 승리 화면은 받은 양을 보여 주기만 한다.</para>
    /// <para>개발 키로 시작하거나 보스 HP를 바꾼 전투는 시험 전투(<see cref="ArenaBossFight.IsOfficial"/>가 false)라 여기서 아무것도 하지 않는다.</para>
    /// <para>사망은 기존 경로(ArenaFlow)가 씬을 다시 불러오므로 보스와 UI가 새로 시작한다. 구역에 다시 들어가면 시작한다.</para>
    /// </summary>
    [DefaultExecutionOrder(70)] // ArenaBossFight(60) 뒤
    [DisallowMultipleComponent]
    public sealed class ArenaBossStage : MonoBehaviour
    {
        public const string StartId = "C1-AR-BOSS-START", VictoryId = "C1-AR-BOSS-VICTORY";

        [SerializeField] ArenaFlow flow;
        [SerializeField] ArenaBossFight fight;
        [SerializeField] OfficialUi ui;
        [Tooltip("들어오면 보스전을 시작하는 구역(BossFightZone_Step21).")]
        [SerializeField] BoxCollider startZone;

        [Header("연출·보상 [임시, Q-174]")]
        [Tooltip("암전 전체 약 0.5초 = 어두워짐 + 유지 + 밝아짐.")]
        [SerializeField, Min(0f)] float fadeOutSeconds = 0.2f;
        [SerializeField, Min(0f)] float blackSeconds = 0.1f;
        [SerializeField, Min(0f)] float fadeInSeconds = 0.2f;
        [Tooltip("밝아진 뒤 등장 동작을 보는 시간 s. 끝나면 조작을 돌려준다(보스의 등장 동작은 약 2.1초).")]
        [SerializeField, Min(0f)] float introSeconds = 1.6f;
        [Tooltip("첫 처치 크로노.")]
        [SerializeField, Min(0)] int chronoReward = 100;
        [Tooltip("승리 화면을 보이는 시간 s.")]
        [SerializeField, Min(0f)] float victorySeconds = 4f;

        /// <summary>쓰러지는 동작(약 4초)이 끝나기를 기다리는 한도 s.</summary>
        const float CollapseTimeout = 10f;

        bool armed, victoryPending;
        int grantedChrono;

        public BoxCollider StartZone => startZone;
        public int ChronoReward => chronoReward;
        /// <summary>처치 직후부터 승리 화면이 끝날 때까지.</summary>
        public bool InVictory => victoryPending || flow.Cutscenes.CurrentId == VictoryId;

        void OnEnable() => fight.Ended += OnFightEnded;
        void OnDisable() => fight.Ended -= OnFightEnded;

        void Update()
        {
            if (victoryPending)
            {
                // 공격 처리 도중이 아니라 다음 프레임에 시작한다. 인벤토리가 열려 있는 등 거절되면 풀릴 때까지 기다린다.
                if (flow.Cutscenes.TryRun(VictoryScript())) victoryPending = false;
                return;
            }
            if (GameSessionState.UnicornDefeated || fight.IsActive || !flow.InFreePlay) return;
            if (!ForestFlow.Inside(startZone, flow.Player.transform.position + Vector3.up))
            {
                armed = true; // 구역 안에서 전투가 끝나면 나갔다 와야 다시 시작한다
                return;
            }
            if (armed && CombatScenePolicy.CombatAllowedNow && flow.Cutscenes.TryRun(StartScript())) armed = false;
        }

        // ------------------------------------------------------------------ 시작

        CutsceneScript StartScript()
        {
            var s = new CutsceneScript(StartId);
            s.Add(CutsceneStep.FadeOut(fadeOutSeconds));
            s.Add(CutsceneStep.Custom("boss appears", BossAppears));
            s.Add(CutsceneStep.Hold(blackSeconds));
            s.Add(CutsceneStep.FadeIn(fadeInSeconds));
            s.Add(CutsceneStep.Hold(introSeconds));
            return s;
        }

        IEnumerator BossAppears(CutsceneContext ctx)
        {
            ctx.RegisterUndo(fight.Abort);
            GameSessionState.MarkArenaEntered();
            if (!fight.StartOfficial()) ctx.Fail("boss fight refused");
            yield return null; // 보스가 자리를 잡은 다음 프레임부터 화면을 연다
        }

        // ------------------------------------------------------------------ 처치

        void OnFightEnded(ArenaBossFight.EndReason reason)
        {
            if (reason != ArenaBossFight.EndReason.BossDefeated || !fight.IsOfficial) return;
            grantedChrono = GameSessionState.TryRecordUnicornDefeat(chronoReward) ? chronoReward : 0;
            victoryPending = true;
        }

        CutsceneScript VictoryScript()
        {
            var s = new CutsceneScript(VictoryId);
            s.Add(CutsceneStep.Custom("collapse", Collapse));
            s.Add(CutsceneStep.Custom("victory screen", VictoryScreen));
            return s;
        }

        IEnumerator Collapse(CutsceneContext ctx)
        {
            ctx.RegisterUndo(EndVictory);
            for (float t = 0f; t < CollapseTimeout && !fight.HasCollapsed; t += Time.deltaTime) yield return null;
        }

        IEnumerator VictoryScreen(CutsceneContext _)
        {
            ui.ShowVictory(grantedChrono);
            for (float t = 0f; t < victorySeconds; t += Time.unscaledDeltaTime) yield return null;
            EndVictory();
        }

        void EndVictory()
        {
            if (ui != null) ui.HideVictory();
            fight.ReleaseArena();
        }
    }
}
