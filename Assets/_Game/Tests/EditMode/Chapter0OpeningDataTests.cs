using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using AlicesLastHope.Dialogue;
using AlicesLastHope.Editor;
using NUnit.Framework;
using UnityEditor;

namespace AlicesLastHope.Tests.EditMode
{
    /// <summary>
    /// 챕터 0 실제 오프닝 대사 데이터(3단계) 검증. 기대값은 사용자 승인 표시 문장 표(3단계 요청 4.3~4.5)를 이 파일에 따로 적은 것으로,
    /// 빌더 코드와 독립이다. 원문은 Docs/Story/Chapter0_Spec.md 3.1 표에서 읽어 대조한다.
    /// 6단계(2026-12-19) 사용자 승인 교정: 15줄의 표시 문장만 문장부호·띄어쓰기를 정리했다(Step6Corrections, 교정 전 = 3단계 승인 표시 문장).
    /// Expected는 교정 후 표시 문장이고, 3단계 규칙(원문 분리 + 맞춤법 수정)은 교정 전 문장에 대해 그대로 검사한다.
    /// </summary>
    public sealed class Chapter0OpeningDataTests
    {
        const string SpecPath = "Docs/Story/Chapter0_Spec.md";

        // (ID, 화자, 자동 여부, 안내, displayText, directionNote)
        static readonly (string id, string speaker, bool auto, bool hint, string text, string direction)[] Expected =
        {
            ("C0-OP-01", "???", false, true, "“ㄴ…ㅜ…ㄴ… 눈ㅇ…ㅡ…ㄹ… 눈을 떠”", "메아리 효과 넣은 목소리"),
            ("C0-OP-02", "앨리스", false, true, "으음… 뭐지? 무슨 소리를 들은 것 같은데…", "눈을 비비며"),
            ("C0-OP-03", "앨리스", true, true, "하아아암… 세상은 참 지루한 곳이야…", ""),
            ("C0-OP-04", "앨리스", false, true, "말하는 토끼도, 쉴 새 없이 떠드는 꽃들도 없는 세상이라니…", ""),
            ("C0-OP-05", "???", false, false, "일어났어?", "앨리스의 오른쪽에서 들리는 목소리"),
            ("C0-OP-06", "앨리스", false, false, "음… 뭐지? 아까부터 자꾸 환청이 들리네…", ""),
            ("C0-OP-07", "앨리스", false, false, "음…? 흰 토끼네… 숲에서 여긴 먼데… 무슨 일로 여기까지 왔지?", ""),
            ("C0-OP-08", "???", false, false, "무슨 일로 오기는! 너 깨우러 왔지!", ""),
            ("C0-OP-09", "앨리스", true, false, "꺄아아아악!", "앨리스가 벌떡 일어나는 컷씬을 진행하며"),
            ("C0-OP-10", "흰 토끼", true, false, "깜짝이야! 왜 소리를 질러?!", ""),
            ("C0-OP-11", "앨리스", false, false, "토끼가 말을 해?! 아니, 그럴 리가 없잖아…", ""),
            ("C0-OP-12", "흰 토끼", false, false, "토끼는 말하면 안 돼? 너도 말하잖아!", ""),
            ("C0-OP-13", "앨리스", false, false, "그러고 보니… 토끼가 옷을 입고… 두 발로 서서 다녀…? 내가 꿈을 꾸고 있는 거지…?", ""),
            ("C0-OP-14", "흰 토끼", false, false, "꿈이라니 무슨 소리야! 지금 우리 이러고 있을 시간이 없어. 한시가 급하다고!", ""),
            ("C0-OP-15", "앨리스", false, false, "엇… 근데 그거… 너 손에 든 그 회중시계, 내 거 아니야…?", ""),
            ("C0-OP-16", "흰 토끼", false, false, "이거? 어라…?", ""),
            ("C0-OP-17", "흰 토끼", false, false, "아! 이럴 때가 아니야! 난 늦었다고! 늦었어. 아주 중요한 약속에! 어서 돌아가야 해!", ""),
            ("C0-OP-18", "앨리스", false, false, "잠깐! 시계 내 거 맞잖아! 무슨 약속인데!", ""),
            ("C0-OP-19", "앨리스", false, false, "어? 안 돼! 어디 가?", ""),
        };

        // 승인된 맞춤법 수정(원문 조각 → 표시 조각). 이 외의 문장 변경은 없다.
        static readonly (string id, string from, string to)[] ApprovedFixes =
        {
            ("C0-OP-08", "꺠우러", "깨우러"),
            ("C0-OP-11", "그럴리가", "그럴 리가"),
            ("C0-OP-13", "있는거지", "있는 거지"),
            ("C0-OP-15", "내거", "내 거"),
            ("C0-OP-18", "시게 내거", "시계 내 거"),
            ("C0-OP-19", "안돼", "안 돼"),
            ("C0-OP-19", "어디가", "어디 가"),
        };

        // 6단계 사용자 승인 표시 문장 교정(2026-12-19): (ID, 교정 전 = 3단계 승인 표시 문장, 교정 후). 원문·화자·모드·안내·연출 메모·음성은 그대로.
        static readonly (string id, string before, string after)[] Step6Corrections =
        {
            ("C0-OP-01", "“ㄴ..ㅜ…ㄴ…., 눈ㅇ…ㅡ…ㄹ……, 눈을 떠”", "“ㄴ…ㅜ…ㄴ… 눈ㅇ…ㅡ…ㄹ… 눈을 떠”"),
            ("C0-OP-02", "으음 뭐지? 무슨 소리를 들은 것 같은데..", "으음… 뭐지? 무슨 소리를 들은 것 같은데…"),
            ("C0-OP-03", "하아아암. 세상은 참 지루한 곳이야….", "하아아암… 세상은 참 지루한 곳이야…"),
            ("C0-OP-04", "말하는 토끼도, 쉴 새 없이 떠드는 꽃들도 없는 세상이라니~", "말하는 토끼도, 쉴 새 없이 떠드는 꽃들도 없는 세상이라니…"),
            ("C0-OP-06", "음…뭐지 아까부터 자꾸 환청이 들리네…", "음… 뭐지? 아까부터 자꾸 환청이 들리네…"),
            ("C0-OP-07", "음…? 흰토끼네.. 숲에서 여긴 먼데… 무슨 일로 여기까지 왔지?", "음…? 흰 토끼네… 숲에서 여긴 먼데… 무슨 일로 여기까지 왔지?"),
            ("C0-OP-08", "무슨 일로 오기는! 너 깨우러 왔지!!", "무슨 일로 오기는! 너 깨우러 왔지!"),
            ("C0-OP-09", "꺄아아아악!!", "꺄아아아악!"),
            ("C0-OP-10", "깜짝이야!! 왜 소리를 질러?!", "깜짝이야! 왜 소리를 질러?!"),
            ("C0-OP-11", "토끼가 말을 해?! 아니 그럴 리가 없잖아….", "토끼가 말을 해?! 아니, 그럴 리가 없잖아…"),
            ("C0-OP-13", "그러고 보니,,, 토끼가 옷을 입고,,, 두 발로 서서 다녀…? 내가 꿈을 꾸고 있는 거지…?", "그러고 보니… 토끼가 옷을 입고… 두 발로 서서 다녀…? 내가 꿈을 꾸고 있는 거지…?"),
            ("C0-OP-14", "꿈이라니 무슨 소리야! 지금 우리 이러고 있을 시간이 없어 한시가 급하다고!", "꿈이라니 무슨 소리야! 지금 우리 이러고 있을 시간이 없어. 한시가 급하다고!"),
            ("C0-OP-15", "엇… 근데 그거…너 손에 든 그 회중시계 내 거 아니야…?", "엇… 근데 그거… 너 손에 든 그 회중시계, 내 거 아니야…?"),
            ("C0-OP-18", "잠깐! 시계 내 거 맞잖아!!!! 무슨 약속인데!!", "잠깐! 시계 내 거 맞잖아! 무슨 약속인데!"),
            ("C0-OP-19", "어? 안 돼!! 어디 가?", "어? 안 돼! 어디 가?"),
        };

        static DialogueSequence Load()
        {
            var seq = AssetDatabase.LoadAssetAtPath<DialogueSequence>(Chapter0OpeningDataBuilder.OpeningPath);
            Assert.That(seq, Is.Not.Null, Chapter0OpeningDataBuilder.OpeningPath + " exists");
            return seq;
        }

        static Dictionary<string, string> SpecOriginals()
        {
            Assert.That(File.Exists(SpecPath), Is.True, SpecPath);
            var rows = new Dictionary<string, string>();
            foreach (var line in File.ReadAllLines(SpecPath, Encoding.UTF8))
            {
                var m = Regex.Match(line, @"^\| (C0-OP-\d{2}) \| [^|]+ \| (.+) \| [^|]+ \|$");
                if (m.Success) rows.Add(m.Groups[1].Value, m.Groups[2].Value);
            }
            return rows;
        }

        [Test]
        public void Asset_HasIdentity_19LinesInOrder_AndPlaysAsCutscene()
        {
            var seq = Load();
            Assert.That(seq.sequenceId, Is.EqualTo("C0-OPENING"));
            Assert.That(seq.defaultMode, Is.EqualTo(DialoguePlayMode.Cutscene));
            Assert.That(seq.developmentOnly, Is.False, "real content, not a dev sample");
            Assert.That(seq.Count, Is.EqualTo(19));
            CollectionAssert.AreEqual(Expected.Select(e => e.id).ToArray(), seq.lines.Select(l => l.id).ToArray());
            Assert.That(seq.Validate(DialoguePlayMode.Cutscene, out string error), Is.True, error);
        }

        [Test]
        public void OriginalText_IsSpecTableTextVerbatim()
        {
            var spec = SpecOriginals();
            Assert.That(spec.Count, Is.EqualTo(19), "spec table has the 19 opening rows");
            foreach (var line in Load().lines)
                Assert.That(line.originalText, Is.EqualTo(spec[line.id]), line.id + " originalText equals the Chapter0_Spec.md 3.1 original column");
        }

        [Test]
        public void Modes_16Manual_3Auto_OnlyOp03Op09Op10Auto()
        {
            var lines = Load().lines;
            Assert.That(lines.Count(l => l.mode == DialogueAdvanceMode.Manual), Is.EqualTo(16));
            Assert.That(lines.Count(l => l.mode == DialogueAdvanceMode.Auto), Is.EqualTo(3));
            CollectionAssert.AreEqual(new[] { "C0-OP-03", "C0-OP-09", "C0-OP-10" },
                lines.Where(l => l.mode == DialogueAdvanceMode.Auto).Select(l => l.id).ToArray());
            foreach (var line in lines)
                Assert.That(line.originalText.Contains("(자동)"), Is.EqualTo(line.mode == DialogueAdvanceMode.Auto), line.id + " mode follows the original progress marker");
        }

        [Test]
        public void DisplayText_Speaker_Hint_Direction_Voice_MatchApprovedTable()
        {
            var lines = Load().lines;
            for (int i = 0; i < Expected.Length; i++)
            {
                var e = Expected[i];
                var line = lines[i];
                Assert.That(line.displayText, Is.EqualTo(e.text), e.id + " displayText");
                Assert.That(line.speakerDisplayName, Is.EqualTo(e.speaker), e.id + " speaker");
                Assert.That(line.mode, Is.EqualTo(e.auto ? DialogueAdvanceMode.Auto : DialogueAdvanceMode.Manual), e.id + " mode");
                Assert.That(line.showAdvanceHint, Is.EqualTo(e.hint), e.id + " showAdvanceHint (OP-01~04 only)");
                Assert.That(line.directionNote ?? "", Is.EqualTo(e.direction), e.id + " directionNote");
                Assert.That(line.voiceClip, Is.Null, e.id + " has no voice yet");
            }
            CollectionAssert.AreEqual(new[] { "C0-OP-01", "C0-OP-02", "C0-OP-03", "C0-OP-04" },
                lines.Where(l => l.showAdvanceHint).Select(l => l.id).ToArray());
        }

        [Test]
        public void DisplayText_HasNoSpeakerPrefix_Directions_OrProgressMarkers()
        {
            foreach (var line in Load().lines)
            {
                Assert.That(line.displayText, Does.Not.Contain("(").And.Not.Contain(")"), line.id + " no parenthesised direction or marker");
                Assert.That(line.displayText, Does.Not.Contain("SPACE").And.Not.Contain("자동"), line.id);
                Assert.That(line.displayText, Does.Not.StartWith(line.speakerDisplayName + ":"), line.id + " no speaker prefix");
                Assert.That(line.displayText, Does.Not.Contain("???:"), line.id);
                Assert.That(line.displayText, Is.EqualTo(line.displayText.Trim()), line.id + " no surrounding spaces");
                if (!string.IsNullOrEmpty(line.directionNote))
                    Assert.That(line.originalText, Does.Contain("(" + line.directionNote + ")"), line.id + " directionNote is the original's parenthesised direction");
            }
        }

        [Test]
        public void DisplayText_DiffersFromOriginal_OnlyBySplittingAndApprovedFixes()
        {
            var fixes = ApprovedFixes.ToLookup(f => f.id);
            var corrections = Step6Corrections.ToDictionary(c => c.id);
            foreach (var line in Load().lines)
            {
                // 6단계 교정 줄은 실제 표시 문장이 승인 교정 후 문장인지 보고, 3단계 규칙은 교정 전(3단계 승인) 표시 문장에 대해 검사한다.
                string shown = line.displayText;
                if (corrections.TryGetValue(line.id, out var c))
                {
                    Assert.That(shown, Is.EqualTo(c.after), line.id + " shows the step 6 approved correction");
                    shown = c.before;
                }
                // 원문에서 괄호(지문·진행 표기)와 화자 접두를 떼면 표시 문장이 되어야 한다. 그 뒤 승인된 맞춤법 수정만 적용한다.
                string stripped = Regex.Replace(line.originalText, @"\([^)]*\)", "").Trim();
                stripped = Regex.Replace(stripped, @"^[^:“]+:+\s*", "").Trim();
                foreach (var f in fixes[line.id])
                {
                    Assert.That(stripped, Does.Contain(f.from), $"{line.id}: original has '{f.from}'");
                    stripped = stripped.Replace(f.from, f.to);
                }
                Assert.That(shown, Is.EqualTo(stripped), line.id + " has no change beyond speaker/direction split and approved fixes (before the step 6 correction)");
            }
        }

        [Test]
        public void Step6Corrections_Exactly15Lines_OthersUnchanged_NoChatPunctuationLeft()
        {
            Assert.That(Step6Corrections.Length, Is.EqualTo(15));
            var corrected = Step6Corrections.Select(c => c.id).ToHashSet();
            CollectionAssert.AreEquivalent(new[] { "C0-OP-05", "C0-OP-12", "C0-OP-16", "C0-OP-17" },
                Expected.Select(e => e.id).Where(id => !corrected.Contains(id)).ToArray(), "OP-05, 12, 16, 17 are not corrected");
            var byId = Load().lines.ToDictionary(l => l.id);
            foreach (var c in Step6Corrections)
            {
                Assert.That(c.after, Is.Not.EqualTo(c.before), c.id);
                Assert.That(byId[c.id].displayText, Is.EqualTo(c.after), c.id);
            }
            foreach (var line in byId.Values)
                Assert.That(line.displayText, Does.Not.Contain("..").And.Not.Contain(",,").And.Not.Contain("~").And.Not.Contain("!!").And.Not.Contain("….").And.Not.Contain("……"),
                    line.id + " no chat-style punctuation after the step 6 correction");
        }

        [Test]
        public void ApprovedSpellingFixes_AreApplied()
        {
            var byId = Load().lines.ToDictionary(l => l.id);
            foreach (var (id, from, to) in ApprovedFixes)
            {
                Assert.That(byId[id].originalText, Does.Contain(from), $"{id} original keeps '{from}'");
                Assert.That(byId[id].displayText, Does.Contain(to), $"{id} display uses '{to}'");
                Assert.That(byId[id].displayText, Does.Not.Contain(from), $"{id} display no longer has '{from}'");
            }
        }

        [Test]
        public void Op01_KeepsQuotesAndCompatibilityJamo()
        {
            string text = Load().lines[0].displayText;
            Assert.That(text[0], Is.EqualTo('“'), "opening curly quote kept");
            Assert.That(text[text.Length - 1], Is.EqualTo('”'), "closing curly quote kept");
            foreach (char jamo in new[] { 'ㄴ', 'ㅜ', 'ㅇ', 'ㅡ', 'ㄹ' }) // ㄴ ㅜ ㅇ ㅡ ㄹ (호환 자모)
                Assert.That(text, Does.Contain(jamo.ToString()), $"compatibility jamo U+{(int)jamo:X4} kept (not normalized)");
            Assert.That(text.Count(c => c == '…'), Is.EqualTo(6), "ellipsis characters kept as written");
            Assert.That(text, Is.EqualTo(text.Normalize(NormalizationForm.FormC)), "stored as written (NFC)");
        }

        [Test]
        public void OpeningIsSeparateFromDevSample()
        {
            var opening = Load();
            var sample = AssetDatabase.LoadAssetAtPath<DialogueSequence>(DialogueUiBuilder.CutsceneSamplePath);
            Assert.That(sample, Is.Not.Null, "dev sample is kept");
            Assert.That(sample, Is.Not.SameAs(opening));
            Assert.That(sample.developmentOnly, Is.True);
            Assert.That(sample.sequenceId, Is.Not.EqualTo(opening.sequenceId));
            Assert.That(AssetDatabase.FindAssets("t:DialogueSequence")
                .Select(AssetDatabase.GUIDToAssetPath)
                .Count(p => AssetDatabase.LoadAssetAtPath<DialogueSequence>(p).sequenceId == "C0-OPENING"), Is.EqualTo(1), "exactly one opening asset");
        }

        [Test]
        public void Builder_IsIdempotent()
        {
            var before = Load();
            string guid = AssetDatabase.AssetPathToGUID(Chapter0OpeningDataBuilder.OpeningPath);
            string text = EditorJsonUtility.ToJson(before);
            int count = AssetDatabase.FindAssets("t:DialogueSequence").Length;
            var rebuilt = Chapter0OpeningDataBuilder.Build();
            Assert.That(rebuilt, Is.SameAs(before), "rebuild updates the same asset");
            Assert.That(AssetDatabase.AssetPathToGUID(Chapter0OpeningDataBuilder.OpeningPath), Is.EqualTo(guid));
            Assert.That(AssetDatabase.FindAssets("t:DialogueSequence").Length, Is.EqualTo(count), "no extra asset");
            Assert.That(EditorJsonUtility.ToJson(rebuilt), Is.EqualTo(text), "rebuild produces the same data");
        }
    }
}
