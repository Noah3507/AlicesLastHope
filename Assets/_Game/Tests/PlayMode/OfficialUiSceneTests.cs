#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using AlicesLastHope.Combat;
using AlicesLastHope.Dialogue;
using AlicesLastHope.Forest;
using AlicesLastHope.GameFlow;
using AlicesLastHope.Inventory;
using AlicesLastHope.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>Step 18-1 정식 UI를 실제 마력숲에서 확인한다: 멈춘 동안의 진행 정지, 씬 재시작 복원, 네 해상도 배치.</summary>
    public sealed class OfficialUiSceneTests : MagicForestFixture
    {
        IEnumerator LoadReady()
        {
            GameSessionState.MarkForestArrivalSeen();
            GameSessionState.MarkForestNpcMet();
            GameSessionState.UnlockCombat();
            GameSessionState.Inventory.Add(ItemIds.HealPotion, 5);
            yield return LoadForest();
            player.GetComponent<PlayerCombat>().RequireCursorLockForAttack = false;
            yield return Frames(5);
        }

        /// <summary>인벤토리를 연 동안 적·플레이어·알림 시간이 흐르지 않는다. 재시작으로 끝나도 시간이 돌아오고, 재시작 중에는 열 수 없다.</summary>
        [UnityTest]
        public IEnumerator Pause_FreezesEnemiesAndTimers_RestartRestores_RefusedInCutsceneAndBlackout()
        {
            yield return LoadReady();
            var ic = flow.InventoryController;
            var e1 = flow.Encounters[0];
            yield return EnterEncounter(e1);
            yield return WaitUntil(() => !runner.IsPlaying, 30f, "encounter line done");
            yield return WaitUntil(() => ic.RefuseReason() == null, 10f, "can open");
            flow.Notices.ShowNotice(flow, "시험 알림", 2f, ItemIds.Mushroom);
            yield return Tap(Key.I);
            Assert.That(ic.IsOpen, Is.True, ic.LastRefusal);
            yield return Frames(2);
            var at = e1.Enemies.Select(e => (e.transform.position, e.transform.rotation)).ToArray();
            int hp = flow.Health.Current;
            Vector3 stood = player.transform.position;
            float time = Time.time;
            yield return new WaitForSecondsRealtime(3f);
            Assert.That(Time.time, Is.EqualTo(time).Within(0.001f), "game time stopped");
            Assert.That(e1.Enemies.Select(e => (e.transform.position, e.transform.rotation)), Is.EqualTo(at), "enemies frozen");
            Assert.That(flow.Health.Current == hp && player.transform.position == stood, Is.True);
            Assert.That(flow.Notices.NoticeActive, Is.True, "notice time kept while paused");

            // 연 채로 재시작: 강제로 닫히고 시간이 돌아온다
            int before = loads;
            Assert.That(director.RequestRestart(), Is.True);
            yield return Frames(2);
            Assert.That(ic.IsOpen || GamePause.IsPaused || Time.timeScale != 1f, Is.False, "restart gives the time back");
            yield return Tap(Key.I);
            Assert.That(GamePause.IsPaused, Is.False, "refused while restarting");
            yield return WaitUntil(() => loads > before, 90f, "restart");
            yield return WaitFreeControl();
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            Assert.That(Object.FindObjectsByType<OfficialUi>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length, Is.EqualTo(1), "one UI after the restart");

            // 컷씬·암전 중에는 열리지 않는다
            ic = flow.InventoryController;
            hud.ScreenFader.SetAlpha(1f);
            yield return Tap(Key.I);
            Assert.That(ic.IsOpen, Is.False, "blackout");
            hud.ScreenFader.SetAlpha(0f);
            StandIn(flow.FinaleZone);
            yield return WaitUntil(() => flow.Cutscenes.IsRunning, 5f, "finale cutscene");
            yield return Tap(Key.I);
            Assert.That(ic.IsOpen || GamePause.IsPaused, Is.False, "cutscene");
        }

        /// <summary>네 해상도로 그려 화면 밖으로 나가거나 잘린 글자가 없는지 보고, 검토용 PNG를 남긴다.</summary>
        [UnityTest]
        public IEnumerator Layout_FourResolutions_NothingClipped()
        {
            yield return LoadReady();
            var ic = flow.InventoryController;
            var official = ic.View.Official;
            var ui = official.Ui;
            flow.DevGrantItem(ItemIds.Mushroom);
            GameSessionState.Inventory.AddChrono(12340);
            string dir = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "../../_Verification/Step18/shots"));
            System.IO.Directory.CreateDirectory(dir);
            var canvases = Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None).Where(c => c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceOverlay).ToList();
            var go = new GameObject("Test_CaptureCamera");
            var cam = go.AddComponent<Camera>();
            cam.CopyFrom(Camera.main);
            cam.enabled = false;
            var problems = new List<string>();
            try
            {
                foreach (var c in canvases) { c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = cam; c.planeDistance = cam.nearClipPlane + 0.05f; }
                foreach (var (w, h) in new[] { (1920, 1080), (1280, 720), (1024, 768), (2560, 1080) })
                {
                    var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
                    cam.targetTexture = rt;
                    cam.transform.SetPositionAndRotation(Camera.main.transform.position, Camera.main.transform.rotation);
                    yield return Frames(3);
                    // 플레이 화면: 목표·획득 알림·F 안내·안내 창
                    hud.ObjectiveView.SetText(Chapter0ObjectiveTexts.All.OrderByDescending(kv => kv.Value.Length).First().Value);
                    ui.objective.Show();
                    flow.Notices.ShowNotice(flow, string.Format(ForestFlow.ChronoNoticeFormat, 10), 9f, OfficialUi.ChronoIconId);
                    flow.Notices.ShowHint(flow, ForestFlow.PotionHintText, 9f);
                    ui.ShowPrompt("하얀 토끼와 대화하기");
                    yield return new WaitForSecondsRealtime(0.8f);
                    if (WorldRect(ui.hpGroup).Overlaps(TextRect(ui.objectiveText))) problems.Add($"objective covers the HP bar {w}x{h}: {WorldRect(ui.hpGroup)} / {TextRect(ui.objectiveText)} scale={official.ContentScale} root={((RectTransform)ui.transform).rect.size}");
                    ui.Hurt();
                    Check(ui.hud.transform, cam, $"play {w}x{h}", problems);
                    Save(cam, rt, $"{dir}/play_{w}x{h}.png");
                    flow.Notices.ShowHint(flow, ForestFlow.CombatTutorialText, 9f);
                    yield return new WaitForSecondsRealtime(0.6f);
                    Check(ui.hud.transform, cam, $"combat guide {w}x{h}", problems);
                    Save(cam, rt, $"{dir}/combat_{w}x{h}.png");
                    flow.Notices.HideHint(flow);
                    yield return Frames(2);
                    official.SetMovementGuide(true);
                    yield return new WaitForSecondsRealtime(0.6f);
                    Check(ui.hud.transform, cam, $"move guide {w}x{h}", problems);
                    Save(cam, rt, $"{dir}/move_{w}x{h}.png");
                    official.SetMovementGuide(false);
                    ui.HidePrompt();
                    ui.objective.Hide();
                    flow.Notices.HideAll(flow);
                    yield return Frames(3);
                    // 인벤토리
                    yield return Tap(Key.I);
                    Assert.That(ic.IsOpen, Is.True, ic.LastRefusal);
                    foreach (var id in new[] { ItemIds.HealPotion, TeaspoonId, RulerId, ItemIds.Mushroom })
                    {
                        ic.View.Select(id);
                        if (id == RulerId) official.ShowFailure(ItemUseTexts.PotionOnly, 1f);
                        yield return new WaitForSecondsRealtime(0.4f);
                        Assert.That(ic.View.SelectedId, Is.EqualTo(id));
                        Check(ui.inventoryScreen.transform, cam, $"inventory {id} {w}x{h}", problems);
                        Save(cam, rt, $"{dir}/{id}_{w}x{h}.png");
                    }
                    yield return Tap(Key.I);
                    yield return Frames(5);
                    cam.targetTexture = null;
                    rt.Release();
                    Object.Destroy(rt);
                }
            }
            finally
            {
                foreach (var c in canvases) if (c != null) { c.renderMode = RenderMode.ScreenSpaceOverlay; c.worldCamera = null; }
                Object.Destroy(go);
            }
            Assert.That(problems, Is.Empty, string.Join("\n", problems));
        }

        /// <summary>보이는 글자가 화면 안에 있고 잘리지 않았으며, 글꼴에 없는 글자(□)가 없는지 본다.</summary>
        internal static void Check(Transform root, Camera cam, string what, List<string> problems)
        {
            Canvas.ForceUpdateCanvases();
            foreach (var t in root.GetComponentsInChildren<TMP_Text>())
            {
                if (!t.enabled || string.IsNullOrEmpty(t.text) || t.canvasRenderer.GetInheritedAlpha() < 0.01f) continue;
                t.ForceMeshUpdate();
                if (t.isTextTruncated) problems.Add($"{what}: '{t.text}' truncated");
                foreach (var ch in t.text)
                    if (!char.IsWhiteSpace(ch) && ch != '<' && !t.font.HasCharacter(ch, true, true)) problems.Add($"{what}: no glyph for '{ch}'");
                var b = t.textBounds;
                foreach (var p in new[] { b.min, b.max })
                {
                    var v = cam.WorldToViewportPoint(t.transform.TransformPoint(p));
                    if (v.x < -0.001f || v.x > 1.001f || v.y < -0.001f || v.y > 1.001f) { problems.Add($"{what}: '{t.text}' ({t.name}) at {v} leaves the screen"); break; }
                }
            }
            foreach (var s in root.GetComponentsInChildren<AliceUISystem.AliceSlot>())
            {
                var corners = new Vector3[4];
                ((RectTransform)s.transform).GetWorldCorners(corners);
                if (corners.Select(cam.WorldToViewportPoint).Any(v => v.x < 0f || v.x > 1f || v.y < 0f || v.y > 1f)) problems.Add($"{what}: slot {s.name} leaves the screen");
            }
        }

        static Rect WorldRect(RectTransform rt)
        {
            var c = new Vector3[4];
            rt.GetWorldCorners(c);
            var o = rt.GetComponentInParent<Canvas>().rootCanvas.transform;
            Vector2 a = o.InverseTransformPoint(c[0]), b = o.InverseTransformPoint(c[2]);
            return Rect.MinMaxRect(a.x, a.y, b.x, b.y);
        }

        static Rect TextRect(TMP_Text t)
        {
            var o = t.canvas.rootCanvas.transform;
            Vector2 a = o.InverseTransformPoint(t.transform.TransformPoint(t.textBounds.min)), b = o.InverseTransformPoint(t.transform.TransformPoint(t.textBounds.max));
            return Rect.MinMaxRect(a.x, a.y, b.x, b.y);
        }

        internal static void Save(Camera cam, RenderTexture rt, string path)
        {
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.Destroy(tex);
        }
    }
}
#endif
