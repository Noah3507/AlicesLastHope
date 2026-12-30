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
    /// 7-1 거인의 방 도착 데이터·세션·목표·빌드 등록 검증. 원문은 Docs/Story/Chapter0_Spec.md 3.1 표에서 읽어 대조하고(빌더 코드와 독립),
    /// 표시 문장은 요청서 1장의 승인 문장(GR-01~03)을 이 파일에 따로 적었다.
    /// </summary>
    public sealed class Chapter0GiantRoomDataTests
    {
        const string SpecPath = "Docs/Story/Chapter0_Spec.md";
        const string GiantRoomScene = "Assets/_Game/Scenes/Levels/Chapter0-2_GiantRoom.unity";
        const string MeadowScene = "Assets/_Game/Scenes/Levels/Chapter0-1_Meadow.unity";

        static readonly (string id, string display)[] ArrivalExpected =
        {
            ("C0-GR-01", "으으… 여긴 어디지? 난 분명 그 녀석을 쫓아왔는데?"),
            ("C0-GR-02", "여기는 왜 이렇게… 방이 크지…? 내가 작아진 건가…?"),
            ("C0-GR-03", "우선 이 방을 나가자."),
        };

        static Dictionary<string, string> SpecOriginals()
        {
            Assert.That(File.Exists(SpecPath), Is.True, SpecPath);
            var rows = new Dictionary<string, string>();
            foreach (var line in File.ReadAllLines(SpecPath, Encoding.UTF8))
            {
                var m = Regex.Match(line, @"^\| (C0-GR-\d{2}) \| [^|]+ \| (.+) \| [^|]+ \|$");
                if (m.Success) rows.Add(m.Groups[1].Value, m.Groups[2].Value);
            }
            return rows;
        }

        [Test]
        public void Arrival_Sequence_ThreeAutoCutsceneLines_OriginalVerbatim_ApprovedDisplay()
        {
            var seq = AssetDatabase.LoadAssetAtPath<DialogueSequence>(Chapter0OpeningDataBuilder.GiantRoomArrivalPath);
            Assert.That(seq, Is.Not.Null, Chapter0OpeningDataBuilder.GiantRoomArrivalPath);
            var spec = SpecOriginals();
            Assert.That(spec.Keys, Is.EquivalentTo(ArrivalExpected.Select(e => e.id)));
            Assert.That(seq.sequenceId, Is.EqualTo("C0-GR-ARRIVAL"));
            Assert.That(seq.defaultMode, Is.EqualTo(DialoguePlayMode.Cutscene));
            Assert.That(seq.developmentOnly, Is.False);
            Assert.That(seq.Validate(DialoguePlayMode.Cutscene, out string error), Is.True, error);
            CollectionAssert.AreEqual(ArrivalExpected.Select(e => e.id).ToArray(), seq.lines.Select(l => l.id).ToArray());
            for (int i = 0; i < ArrivalExpected.Length; i++)
            {
                var line = seq.lines[i];
                Assert.That(line.originalText, Is.EqualTo(spec[line.id]), line.id + " originalText verbatim");
                Assert.That(line.displayText, Is.EqualTo(ArrivalExpected[i].display), line.id + " approved display text");
                Assert.That(line.speakerDisplayName, Is.EqualTo("앨리스"));
                Assert.That(line.mode, Is.EqualTo(DialogueAdvanceMode.Auto), line.id + " (자동)");
                Assert.That(line.showAdvanceHint, Is.False);
                Assert.That(line.voiceClip, Is.Null);
                Assert.That(line.displayText, Does.Not.Contain("자동").And.Not.StartWith("앨리스"));
            }
        }

        [Test]
        public void Arrival_Builder_IsIdempotent()
        {
            var seq = AssetDatabase.LoadAssetAtPath<DialogueSequence>(Chapter0OpeningDataBuilder.GiantRoomArrivalPath);
            string json = EditorJsonUtility.ToJson(seq);
            string guid = AssetDatabase.AssetPathToGUID(Chapter0OpeningDataBuilder.GiantRoomArrivalPath);
            Assert.That(Chapter0OpeningDataBuilder.BuildGiantRoomArrival(), Is.SameAs(seq));
            Assert.That(EditorJsonUtility.ToJson(seq), Is.EqualTo(json));
            Assert.That(AssetDatabase.AssetPathToGUID(Chapter0OpeningDataBuilder.GiantRoomArrivalPath), Is.EqualTo(guid));
        }

        [Test]
        public void Objective_GiantRoomFirst_IsSpecText_MeadowUnchanged()
        {
            Assert.That(Chapter0ObjectiveTexts.Get(Chapter0ObjectiveIds.GiantRoomOpenDoor), Is.EqualTo("목표: 문을 열어 밖으로 나가자"));
            Assert.That(Chapter0ObjectiveTexts.Get(Chapter0ObjectiveIds.ChaseRabbit), Is.EqualTo("목표: 토끼를 쫓아가자"));
            Assert.That(File.ReadAllText(SpecPath, Encoding.UTF8), Does.Contain("“목표: 문을 열어 밖으로 나가자”"));
        }

        [Test]
        public void Session_ArrivalSeen_KeptOnMark_ResetByNewGame()
        {
            GameSessionState.ResetForTests();
            try
            {
                Assert.That(GameSessionState.GiantRoomArrivalSeen, Is.False);
                GameSessionState.MarkGiantRoomArrivalSeen();
                Assert.That(GameSessionState.GiantRoomArrivalSeen, Is.True);
                Assert.That(GameSessionState.OpeningSeen, Is.False, "independent of the opening record");
                GameSessionState.MarkOpeningSeen();
                GameSessionState.StartNewGame();
                Assert.That(GameSessionState.GiantRoomArrivalSeen || GameSessionState.OpeningSeen, Is.False);
            }
            finally { GameSessionState.ResetForTests(); }
        }

        [Test]
        public void BuildSettings_RegistersGiantRoomPlayScene_NotArtScene_TitleThenMeadow()
        {
            var scenes = EditorBuildSettings.scenes;
            Assert.That(scenes.Length, Is.GreaterThan(1));
            Assert.That(scenes[0].path, Is.EqualTo(AlicesLastHope.UI.OfficialPauseMenu.TitleScenePath), "the title is the first scene (DD-176)");
            Assert.That(scenes[1].path, Is.EqualTo(MeadowScene), "the meadow follows the title");
            Assert.That(scenes.Count(s => s.path == GiantRoomScene && s.enabled), Is.EqualTo(1));
            Assert.That(scenes.Any(s => s.path.StartsWith("Assets/Alice project/")), Is.False, "art scenes are not registered");
        }

        /// <summary>초원 디렉터가 거인의 방 플레이 씬을 다음 스테이지로 저장했는지(씬 파일 텍스트 검사).</summary>
        [Test]
        public void MeadowScene_DirectorNextStage_IsGiantRoom()
        {
            var text = File.ReadAllText(MeadowScene);
            Assert.That(Regex.Matches(text, "nextStageScenePath: " + Regex.Escape(GiantRoomScene)).Count, Is.EqualTo(1));
        }
    }
}
