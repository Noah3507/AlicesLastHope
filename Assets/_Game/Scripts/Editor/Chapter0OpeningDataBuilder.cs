using System.Collections.Generic;
using AlicesLastHope.Dialogue;
using UnityEditor;
using UnityEngine;

namespace AlicesLastHope.Editor
{
    /// <summary>
    /// 챕터 0 실제 오프닝 대사 데이터(C0-OPENING, 19줄)를 만든다. 재실행해도 같은 에셋을 갱신할 뿐 새 에셋·참조를 만들지 않는다.
    /// originalText는 Docs/Story/Chapter0_Spec.md 3.1 표의 원문 칸 그대로다(EditMode 테스트가 대조). displayText는 사용자 승인 표시 문장이다
    /// (화자 접두·괄호 지문·진행 표기 분리와 승인된 맞춤법 수정만 적용, 특수문자·호환 자모·반복 문자는 그대로).
    /// 2026-12-19 사용자 승인 교정(6단계, DD-068 계열): 오프닝 15줄(OP-01~04·06~11·13~15·18·19)의 displayText만 문장부호·띄어쓰기를 정리했다.
    /// originalText·ID·화자·모드·안내·연출 메모·음성은 그대로다. 숲(C0-FOREST)·토끼굴(C0-RABBITHOLE) 시퀀스도 함께 만든다(6단계).
    /// 개발 검수용 샘플(DevDialogue_CutsceneSample)과는 별개의 에셋이다.
    /// 메뉴: Tools/AlicesLastHope/Build Chapter 0 Opening Dialogue · 명령줄: -executeMethod AlicesLastHope.Editor.Chapter0OpeningDataBuilder.BuildFromCommandLine
    /// </summary>
    public static class Chapter0OpeningDataBuilder
    {
        public const string OpeningPath = DialogueUiBuilder.DialogueDataFolder + "/Chapter0_Opening.asset";
        public const string SequenceId = "C0-OPENING";
        public const string ForestPath = DialogueUiBuilder.DialogueDataFolder + "/Chapter0_Forest.asset";
        public const string ForestSequenceId = "C0-FOREST";
        public const string RabbitHolePath = DialogueUiBuilder.DialogueDataFolder + "/Chapter0_RabbitHole.asset";
        public const string RabbitHoleSequenceId = "C0-RABBITHOLE";
        /// <summary>토끼굴 연출의 페이드 아웃 시작 줄(비명, T-10).</summary>
        public const string RabbitHoleFadeStartLineId = "C0-RH-02";
        public const string GiantRoomArrivalPath = DialogueUiBuilder.DialogueDataFolder + "/Chapter0_GiantRoomArrival.asset";
        public const string GiantRoomArrivalSequenceId = "C0-GR-ARRIVAL";

        [MenuItem("Tools/AlicesLastHope/Build Chapter 0 Opening Dialogue")]
        public static void BuildMenu()
        {
            Build();
            BuildForest();
            BuildRabbitHole();
            BuildGiantRoomArrival();
            AssetDatabase.SaveAssets();
            Debug.Log("[Chapter0OpeningDataBuilder] Built " + OpeningPath + ", " + ForestPath + ", " + RabbitHolePath + ", " + GiantRoomArrivalPath);
        }

        public static void BuildFromCommandLine()
        {
            try
            {
                BuildMenu();
                EditorApplication.Exit(0);
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        /// <summary>에셋을 만들거나 같은 에셋을 갱신해 돌려준다(저장은 호출자가 SaveAssets).</summary>
        public static DialogueSequence Build() => BuildSequence(OpeningPath, SequenceId, DialoguePlayMode.Cutscene, CreateLines());

        /// <summary>숲 진입 대사(C0-FOREST, 게임플레이 방식 1줄, DD-037). 같은 에셋을 갱신한다.</summary>
        public static DialogueSequence BuildForest() => BuildSequence(ForestPath, ForestSequenceId, DialoguePlayMode.Gameplay, CreateForestLines());

        /// <summary>토끼굴 진입 대사(C0-RABBITHOLE, 컷신 방식 2줄, DD-034·T-10). 같은 에셋을 갱신한다.</summary>
        public static DialogueSequence BuildRabbitHole() => BuildSequence(RabbitHolePath, RabbitHoleSequenceId, DialoguePlayMode.Cutscene, CreateRabbitHoleLines());

        /// <summary>거인의 방 도착 대사(C0-GR-ARRIVAL, 컷신 방식 3줄 자동, 7단계 U-12). 같은 에셋을 갱신한다.</summary>
        public static DialogueSequence BuildGiantRoomArrival() => BuildSequence(GiantRoomArrivalPath, GiantRoomArrivalSequenceId, DialoguePlayMode.Cutscene, CreateGiantRoomArrivalLines());

        internal static DialogueSequence BuildSequence(string path, string id, DialoguePlayMode mode, List<DialogueLine> lines)
        {
            PlayerPrototypeBuilder.EnsureFolder(DialogueUiBuilder.DialogueDataFolder);
            var sequence = AssetDatabase.LoadAssetAtPath<DialogueSequence>(path);
            if (sequence == null)
            {
                sequence = ScriptableObject.CreateInstance<DialogueSequence>();
                AssetDatabase.CreateAsset(sequence, path);
            }
            sequence.sequenceId = id;
            sequence.defaultMode = mode;
            sequence.developmentOnly = false;
            sequence.lines = lines;
            EditorUtility.SetDirty(sequence);
            return sequence;
        }

        /// <summary>
        /// 숲 진입 1줄. originalText는 명세 3.1 원문 그대로, displayText는 승인 표시 문장([D-2] 띄어쓰기).
        /// 자동·안내 없음·음성 없음.
        /// </summary>
        static List<DialogueLine> CreateForestLines() => new()
        {
                Line("C0-FR-01", "앨리스", "앨리스: 어디로 도망간거야…(자동)",
                    "어디로 도망간 거야…", DialogueAdvanceMode.Auto, false, ""),
        };

        /// <summary>토끼굴 진입 2줄(RH-01 진입 대사, RH-02 비명: 이 줄 시작에 페이드 아웃). 자동·안내 없음·음성 없음.</summary>
        static List<DialogueLine> CreateRabbitHoleLines() => new()
        {
                Line("C0-RH-01", "앨리스", "앨리스: 여기로 도망간건가…? (자동)",
                    "여기로 도망간 건가…?", DialogueAdvanceMode.Auto, false, ""),
                Line(RabbitHoleFadeStartLineId, "앨리스", "앨리스: 어어….으아아ㅏㅏㅏㅏㅏ악! (자동)",
                    "어, 어어… 으아아아악!", DialogueAdvanceMode.Auto, false, ""),
        };

        /// <summary>
        /// 거인의 방 도착 3줄(명세 3.1 원문, 표시는 1장 승인 문장 DD-072). 자동·안내 없음·음성 없음.
        /// 1인칭 눈뜨기·두리번 연출은 아직 없어 연출 메모에만 둔다(임시: 암전에서 페이드 인 뒤 대사, U-12).
        /// </summary>
        static List<DialogueLine> CreateGiantRoomArrivalLines() => new()
        {
                Line("C0-GR-01", "앨리스", "앨리스: 으으….여긴 어디지? 난 분명 그 녀석을 쫓아왔는데? (자동)",
                    "으으… 여긴 어디지? 난 분명 그 녀석을 쫓아왔는데?", DialogueAdvanceMode.Auto, false, "푹신한 쿠션 위에 안착하는 사운드 → 1인칭 시점 눈을 뜨는 연출(임시: 페이드 인)"),
                Line("C0-GR-02", "앨리스", "앨리스: 여기는 왜 이렇게… 방이 크지…? 내가 작아진건가…?(자동)",
                    "여기는 왜 이렇게… 방이 크지…? 내가 작아진 건가…?", DialogueAdvanceMode.Auto, false, "1인칭 시점으로 앨리스가 두리번 거린다"),
                Line("C0-GR-03", "앨리스", "앨리스: 우선 이 방을 나가자.(자동)",
                    "우선 이 방을 나가자.", DialogueAdvanceMode.Auto, false, ""),
        };

        /// <summary>19줄. 안내(showAdvanceHint)는 OP-01~04만, 자동은 OP-03·09·10만, 음성은 아직 없다(실제 음성 연결은 이후 단계).</summary>
        static List<DialogueLine> CreateLines() => new()
        {
                Line("C0-OP-01", "???", "(메아리 효과 넣은 목소리) ???:: “ㄴ..ㅜ…ㄴ…., 눈ㅇ…ㅡ…ㄹ……, 눈을 떠” (SPACE)",
                    "“ㄴ…ㅜ…ㄴ… 눈ㅇ…ㅡ…ㄹ… 눈을 떠”", DialogueAdvanceMode.Manual, true, "메아리 효과 넣은 목소리"),
                Line("C0-OP-02", "앨리스", "앨리스: (눈을 비비며) 으음 뭐지? 무슨 소리를 들은 것 같은데.. (SPACE)",
                    "으음… 뭐지? 무슨 소리를 들은 것 같은데…", DialogueAdvanceMode.Manual, true, "눈을 비비며"),
                Line("C0-OP-03", "앨리스", "앨리스: 하아아암. 세상은 참 지루한 곳이야…. (자동)",
                    "하아아암… 세상은 참 지루한 곳이야…", DialogueAdvanceMode.Auto, true, ""),
                Line("C0-OP-04", "앨리스", "앨리스: 말하는 토끼도, 쉴 새 없이 떠드는 꽃들도 없는 세상이라니~ (SPACE)",
                    "말하는 토끼도, 쉴 새 없이 떠드는 꽃들도 없는 세상이라니…", DialogueAdvanceMode.Manual, true, ""),
                Line("C0-OP-05", "???", "???: (앨리스의 오른쪽에서 들리는 목소리) 일어났어? (SPACE)",
                    "일어났어?", DialogueAdvanceMode.Manual, false, "앨리스의 오른쪽에서 들리는 목소리"),
                Line("C0-OP-06", "앨리스", "앨리스: 음…뭐지 아까부터 자꾸 환청이 들리네… (SPACE)",
                    "음… 뭐지? 아까부터 자꾸 환청이 들리네…", DialogueAdvanceMode.Manual, false, ""),
                Line("C0-OP-07", "앨리스", "앨리스: 음…? 흰토끼네.. 숲에서 여긴 먼데… 무슨 일로 여기까지 왔지? (SPACE)",
                    "음…? 흰 토끼네… 숲에서 여긴 먼데… 무슨 일로 여기까지 왔지?", DialogueAdvanceMode.Manual, false, ""),
                Line("C0-OP-08", "???", "???: 무슨 일로 오기는! 너 꺠우러 왔지!! (SPACE)",
                    "무슨 일로 오기는! 너 깨우러 왔지!", DialogueAdvanceMode.Manual, false, ""),
                Line("C0-OP-09", "앨리스", "앨리스: 꺄아아아악!! (자동) (앨리스가 벌떡 일어나는 컷씬을 진행하며)",
                    "꺄아아아악!", DialogueAdvanceMode.Auto, false, "앨리스가 벌떡 일어나는 컷씬을 진행하며"),
                Line("C0-OP-10", "흰 토끼", "흰 토끼: 깜짝이야!! 왜 소리를 질러?!(자동)",
                    "깜짝이야! 왜 소리를 질러?!", DialogueAdvanceMode.Auto, false, ""),
                Line("C0-OP-11", "앨리스", "앨리스: 토끼가 말을 해?! 아니 그럴리가 없잖아…. (SPACE)",
                    "토끼가 말을 해?! 아니, 그럴 리가 없잖아…", DialogueAdvanceMode.Manual, false, ""),
                Line("C0-OP-12", "흰 토끼", "흰 토끼: 토끼는 말하면 안 돼? 너도 말하잖아!(SPACE)",
                    "토끼는 말하면 안 돼? 너도 말하잖아!", DialogueAdvanceMode.Manual, false, ""),
                Line("C0-OP-13", "앨리스", "앨리스: 그러고 보니,,, 토끼가 옷을 입고,,, 두 발로 서서 다녀…? 내가 꿈을 꾸고 있는거지…? (SPACE)",
                    "그러고 보니… 토끼가 옷을 입고… 두 발로 서서 다녀…? 내가 꿈을 꾸고 있는 거지…?", DialogueAdvanceMode.Manual, false, ""),
                Line("C0-OP-14", "흰 토끼", "흰 토끼: 꿈이라니 무슨 소리야! 지금 우리 이러고 있을 시간이 없어 한시가 급하다고! (SPACE)",
                    "꿈이라니 무슨 소리야! 지금 우리 이러고 있을 시간이 없어. 한시가 급하다고!", DialogueAdvanceMode.Manual, false, ""),
                Line("C0-OP-15", "앨리스", "앨리스: 엇… 근데 그거…너 손에 든 그 회중시계 내거 아니야…?(SPACE)",
                    "엇… 근데 그거… 너 손에 든 그 회중시계, 내 거 아니야…?", DialogueAdvanceMode.Manual, false, ""),
                Line("C0-OP-16", "흰 토끼", "흰 토끼: 이거? 어라…? (SPACE)",
                    "이거? 어라…?", DialogueAdvanceMode.Manual, false, ""),
                Line("C0-OP-17", "흰 토끼", "흰 토끼: 아! 이럴 때가 아니야! 난 늦었다고! 늦었어. 아주 중요한 약속에! 어서 돌아가야 해! (SPACE)",
                    "아! 이럴 때가 아니야! 난 늦었다고! 늦었어. 아주 중요한 약속에! 어서 돌아가야 해!", DialogueAdvanceMode.Manual, false, ""),
                Line("C0-OP-18", "앨리스", "앨리스: 잠깐! 시게 내거 맞잖아!!!! 무슨 약속인데!! (SPACE)",
                    "잠깐! 시계 내 거 맞잖아! 무슨 약속인데!", DialogueAdvanceMode.Manual, false, ""),
                Line("C0-OP-19", "앨리스", "앨리스: 어? 안돼!! 어디가? (SPACE)",
                    "어? 안 돼! 어디 가?", DialogueAdvanceMode.Manual, false, ""),
        };

        internal static DialogueLine Line(string id, string speaker, string original, string display, DialogueAdvanceMode mode, bool hint, string direction) => new()
        {
            id = id,
            speakerDisplayName = speaker,
            originalText = original,
            displayText = display,
            mode = mode,
            voiceClip = null,
            showAdvanceHint = hint,
            directionNote = direction,
        };
    }
}
