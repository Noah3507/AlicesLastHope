using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using AlicesLastHope.Dialogue;
using AlicesLastHope.Editor;
using AlicesLastHope.GameFlow;
using NUnit.Framework;
using UnityEditor;

namespace AlicesLastHope.Tests.EditMode
{
    /// <summary>
    /// 6단계 숲 진입(C0-FOREST)·토끼굴 진입(C0-RABBITHOLE) 대사 데이터 검증. 기대 표시 문장은 사용자 승인 [D-2](2026-12-19)를 이 파일에 따로 적었다.
    /// 원문은 Docs/Story/Chapter0_Spec.md 3.1 표에서 읽어 대조한다(빌더 코드와 독립).
    /// </summary>
    public sealed class Chapter0ForestRabbitHoleDataTests
    {
        const string SpecPath = "Docs/Story/Chapter0_Spec.md";

        static readonly (string id, string display)[] ForestExpected = { ("C0-FR-01", "어디로 도망간 거야…") };
        static readonly (string id, string display)[] RabbitHoleExpected =
        {
            ("C0-RH-01", "여기로 도망간 건가…?"),
            ("C0-RH-02", "어, 어어… 으아아아악!"),
        };

        static Dictionary<string, string> SpecOriginals()
        {
            Assert.That(File.Exists(SpecPath), Is.True, SpecPath);
            var rows = new Dictionary<string, string>();
            foreach (var line in File.ReadAllLines(SpecPath, Encoding.UTF8))
            {
                var m = Regex.Match(line, @"^\| (C0-(?:FR|RH)-\d{2}) \| [^|]+ \| (.+) \| [^|]+ \|$");
                if (m.Success) rows.Add(m.Groups[1].Value, m.Groups[2].Value);
            }
            return rows;
        }

        static DialogueSequence Load(string path)
        {
            var seq = AssetDatabase.LoadAssetAtPath<DialogueSequence>(path);
            Assert.That(seq, Is.Not.Null, path + " exists");
            return seq;
        }

        static void AssertSequence(DialogueSequence seq, string sequenceId, DialoguePlayMode mode, (string id, string display)[] expected)
        {
            var spec = SpecOriginals();
            Assert.That(seq.sequenceId, Is.EqualTo(sequenceId));
            Assert.That(seq.defaultMode, Is.EqualTo(mode));
            Assert.That(seq.developmentOnly, Is.False, "real content");
            Assert.That(seq.Validate(mode, out string error), Is.True, error);
            CollectionAssert.AreEqual(expected.Select(e => e.id).ToArray(), seq.lines.Select(l => l.id).ToArray());
            for (int i = 0; i < expected.Length; i++)
            {
                var line = seq.lines[i];
                Assert.That(line.originalText, Is.EqualTo(spec[line.id]), line.id + " originalText equals the spec original verbatim");
                Assert.That(line.displayText, Is.EqualTo(expected[i].display), line.id + " approved display text [D-2]");
                Assert.That(line.speakerDisplayName, Is.EqualTo("앨리스"), line.id);
                Assert.That(line.mode, Is.EqualTo(DialogueAdvanceMode.Auto), line.id + " auto (원문 (자동))");
                Assert.That(line.originalText, Does.Contain("(자동)"), line.id);
                Assert.That(line.showAdvanceHint, Is.False, line.id + " no SPACE hint");
                Assert.That(line.voiceClip, Is.Null, line.id + " no voice yet");
                Assert.That(line.displayText, Does.Not.Contain("(").And.Not.Contain("자동").And.Not.StartWith("앨리스"), line.id);
            }
        }

        [Test]
        public void Forest_Sequence_OneAutoGameplayLine_OriginalVerbatim_ApprovedDisplay()
        {
            Assert.That(SpecOriginals().Keys, Is.EquivalentTo(new[] { "C0-FR-01", "C0-RH-01", "C0-RH-02" }));
            AssertSequence(Load(Chapter0OpeningDataBuilder.ForestPath), "C0-FOREST", DialoguePlayMode.Gameplay, ForestExpected);
        }

        [Test]
        public void RabbitHole_Sequence_TwoAutoCutsceneLines_OriginalVerbatim_ApprovedDisplay_FadeLineExists()
        {
            var seq = Load(Chapter0OpeningDataBuilder.RabbitHolePath);
            AssertSequence(seq, "C0-RABBITHOLE", DialoguePlayMode.Cutscene, RabbitHoleExpected);
            Assert.That(Chapter0RabbitHoleEntry.DefaultFadeStartLineId, Is.EqualTo("C0-RH-02"));
            Assert.That(Chapter0OpeningDataBuilder.RabbitHoleFadeStartLineId, Is.EqualTo(Chapter0RabbitHoleEntry.DefaultFadeStartLineId));
            Assert.That(seq.lines.Count(l => l.id == Chapter0RabbitHoleEntry.DefaultFadeStartLineId), Is.EqualTo(1), "fade start line exists once");
            Assert.That(seq.lines.FindIndex(l => l.id == Chapter0RabbitHoleEntry.DefaultFadeStartLineId), Is.GreaterThan(0), "fade starts after RH-01");
        }

        [Test]
        public void Builders_AreIdempotent_ForForestAndRabbitHole_AndKeepOpening()
        {
            var forest = Load(Chapter0OpeningDataBuilder.ForestPath);
            var rabbit = Load(Chapter0OpeningDataBuilder.RabbitHolePath);
            var opening = Load(Chapter0OpeningDataBuilder.OpeningPath);
            string fGuid = AssetDatabase.AssetPathToGUID(Chapter0OpeningDataBuilder.ForestPath);
            string rGuid = AssetDatabase.AssetPathToGUID(Chapter0OpeningDataBuilder.RabbitHolePath);
            string oGuid = AssetDatabase.AssetPathToGUID(Chapter0OpeningDataBuilder.OpeningPath);
            string fJson = EditorJsonUtility.ToJson(forest), rJson = EditorJsonUtility.ToJson(rabbit), oJson = EditorJsonUtility.ToJson(opening);
            int count = AssetDatabase.FindAssets("t:DialogueSequence").Length;

            Assert.That(Chapter0OpeningDataBuilder.BuildForest(), Is.SameAs(forest));
            Assert.That(Chapter0OpeningDataBuilder.BuildRabbitHole(), Is.SameAs(rabbit));
            Assert.That(Chapter0OpeningDataBuilder.Build(), Is.SameAs(opening));
            Assert.That(AssetDatabase.FindAssets("t:DialogueSequence").Length, Is.EqualTo(count), "no extra asset");
            Assert.That(AssetDatabase.AssetPathToGUID(Chapter0OpeningDataBuilder.ForestPath), Is.EqualTo(fGuid));
            Assert.That(AssetDatabase.AssetPathToGUID(Chapter0OpeningDataBuilder.RabbitHolePath), Is.EqualTo(rGuid));
            Assert.That(AssetDatabase.AssetPathToGUID(Chapter0OpeningDataBuilder.OpeningPath), Is.EqualTo(oGuid), "opening GUID kept");
            Assert.That(EditorJsonUtility.ToJson(forest), Is.EqualTo(fJson));
            Assert.That(EditorJsonUtility.ToJson(rabbit), Is.EqualTo(rJson));
            Assert.That(EditorJsonUtility.ToJson(opening), Is.EqualTo(oJson), "rebuilding keeps the corrected opening");
            Assert.That(AssetDatabase.FindAssets("t:DialogueSequence").Select(AssetDatabase.GUIDToAssetPath)
                .Count(p => AssetDatabase.LoadAssetAtPath<DialogueSequence>(p).sequenceId is "C0-FOREST" or "C0-RABBITHOLE"), Is.EqualTo(2), "one asset each");
        }

        /// <summary>씬 파일에 저장된 토끼굴 대상: 하나뿐이고 interactable 꺼짐(처리기를 등록한 연출만 켠다), singleUse 꺼짐, 조준·시야 조건 없음.</summary>
        [Test]
        public void MeadowScene_SavesSingleRabbitHoleTarget_OffByDefault()
        {
            const string scenePath = "Assets/_Game/Scenes/Levels/Chapter0-1_Meadow.unity";
            string guid = AssetDatabase.AssetPathToGUID("Assets/_Game/Scripts/Runtime/Interaction/Interactable.cs");
            Assert.That(guid, Is.Not.Empty);
            var blocks = Regex.Split(File.ReadAllText(scenePath).Replace("\r\n", "\n"), @"(?m)^--- ")
                .Where(b => b.Contains("guid: " + guid + ",")).ToArray();
            Assert.That(blocks.Length, Is.EqualTo(1), "exactly one Interactable saved in the meadow");
            string block = blocks[0];
            foreach (var expected in new[] { "interactable: 0", "singleUse: 0", "requireCameraAim: 0", "requireLineOfSight: 0", "approachRadius: 3", "heightBelow: 0.5", "heightAbove: 2.5" })
                Assert.That(block, Does.Match(@"(?m)^\s+" + Regex.Escape(expected) + @"\s*$"), expected);
        }

        [Test]
        public void RabbitHoleTarget_BuilderConstants_MatchApprovedValues()
        {
            Assert.That(Chapter01SceneBuilder.RabbitHolePromptText, Is.EqualTo("토끼굴 들어가기"), "Q-077 temporary prompt");
            Assert.That(Chapter01SceneBuilder.RabbitHoleApproachRadius, Is.EqualTo(3.0f), "DD-065 radius 3 m");
            Assert.That(Chapter01SceneBuilder.RabbitHoleHeightBelow + Chapter01SceneBuilder.RabbitHoleHeightAbove, Is.EqualTo(3.0f).Within(1e-5f), "T-08 total height 3 m");
            Assert.That(Chapter01SceneBuilder.RabbitHoleHeightBelow, Is.EqualTo(0.5f));
            Assert.That(Chapter01SceneBuilder.RabbitHoleHeightAbove, Is.EqualTo(2.5f));
            Assert.That(Chapter01SceneBuilder.ForestVolumeName, Is.EqualTo("Forest_DarkVolume"));
        }
    }
}
