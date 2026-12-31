#if UNITY_EDITOR
using System.Collections;
using AlicesLastHope.Combat;
using AlicesLastHope.GameFlow;
using AlicesLastHope.Inventory;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>경기장 플레이 씬을 바로 여는 PlayMode 공통 준비(Step 19-2 테스트에서 분리, Step 21).</summary>
    public abstract class ArenaFixture : MagicForestFixture
    {
        protected static void ReadySession()
        {
            GameSessionState.MarkForestArrivalSeen();
            GameSessionState.MarkForestNpcMet();
            GameSessionState.UnlockCombat();
            GameSessionState.MarkCombatTutorialShown();
            GameSessionState.Inventory.Add(ItemIds.HealPotion, 5);
            GameSessionState.Inventory.AddChrono(40);
        }

        protected IEnumerator WaitArenaControl()
        {
            yield return WaitUntil(() => arena != null && arena.InFreePlay && !gate.IsBlocked && hud.ScreenFader.Alpha <= 0.001f, 30f, "arena control");
            player.GetComponent<PlayerCombat>().RequireCursorLockForAttack = false;
            yield return Frames(5);
        }

        protected IEnumerator LoadArena()
        {
            ReadySession();
            GameSessionState.MarkForestCompleted();
            int expected = arenaLoads + 1;
            SceneManager.LoadSceneAsync(ArenaPath, LoadSceneMode.Single);
            yield return WaitUntil(() => arenaLoads >= expected, 180f, "arena load");
            yield return WaitArenaControl();
        }

        protected static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

        /// <summary>실제 이동 입력(Shift+W)으로 목표를 향해 달린다. 도착하면 true.</summary>
        protected IEnumerator RunTo(Vector3 goal, float seconds, System.Action<bool> done, float within = 1f)
        {
            Press(Key.W, Key.LeftShift);
            float t = 0f;
            while (t < seconds && Flat(player.transform.position, goal) > within)
            {
                camCtl.SnapBehind(YawTo(player.transform.position, goal));
                yield return null;
                t += Time.deltaTime;
            }
            Release(Key.W, Key.LeftShift);
            yield return Frames(2);
            done?.Invoke(Flat(player.transform.position, goal) <= within + 0.5f);
        }
    }
}
#endif
