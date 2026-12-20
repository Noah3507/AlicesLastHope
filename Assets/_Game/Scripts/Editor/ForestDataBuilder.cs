using System.Collections.Generic;
using AlicesLastHope.Dialogue;
using AlicesLastHope.Forest;
using UnityEditor;

namespace AlicesLastHope.Editor
{
    /// <summary>
    /// 마력숲 대사 데이터(Step 11, C1-MF-*). 같은 에셋을 갱신한다(GUID 유지).
    /// 원문은 스토리 기획서(대사 수정본) 10~12p를 originalText에 그대로 두고, 표시 문장은 DD-072 표기 정책(말줄임표 U+2026 하나, 띄어쓰기)과
    /// DD-084 오기 교정(떠돌이 자모 제거)과 요청서 지정 교정('내거→내 거', '쫒아→쫓아')만 적용한다. 말투·반복 느낌표·뜻은 그대로다.
    /// 전후 비교 표: Docs/Levels/Chapter1_MagicForest.md.
    /// </summary>
    public static class ForestDataBuilder
    {
        public const string Folder = DialogueUiBuilder.DialogueDataFolder + "/Forest";
        const string Alice = "앨리스";
        const string Rabbit = "흰 토끼";
        const string Ace = "에이스";
        const string Horse = "흔들말";
        const DialogueAdvanceMode A = DialogueAdvanceMode.Auto;

        static string P(string name) => Folder + "/Chapter1_MF_" + name + ".asset";

        [MenuItem("AlicesLastHope/Levels/Build Chapter 1-1 Magic Forest Data (Step 11)")]
        public static void BuildMenu()
        {
            BuildDialogues();
            AssetDatabase.SaveAssets();
        }

        public static ForestDialogues BuildDialogues()
        {
            PlayerPrototypeBuilder.EnsureFolder(Folder);
            DialogueSequence Cut(string name, string id, params DialogueLine[] lines) =>
                Chapter0OpeningDataBuilder.BuildSequence(P(name), id, DialoguePlayMode.Cutscene, new List<DialogueLine>(lines));
            DialogueSequence Play(string name, string id, params DialogueLine[] lines) =>
                Chapter0OpeningDataBuilder.BuildSequence(P(name), id, DialoguePlayMode.Gameplay, new List<DialogueLine>(lines));
            DialogueLine L(string id, string speaker, string original, string display, string direction = "") =>
                Chapter0OpeningDataBuilder.Line(id, speaker, original, display, A, false, direction);

            var d = new ForestDialogues
            {
                arrival = Play("Arrival", "C1-MF-ARRIVAL",
                    L("C1-MF-ARRIVAL-01", Alice, "앨리스: 저기 있네. 드디어 잡았다! (자동)", "저기 있네. 드디어 잡았다!",
                        "도착 페이드 인 → 목표 '흰 토끼에게서 시계를 돌려받자' 3초 → 조작 복구 뒤 자동")),
                npcMeet = Cut("NpcMeet", "C1-MF-NPC",
                    L("C1-MF-NPC-01", Alice, "앨리스: 너어! 내거 훔치고 어딜 그렇게 도망가!! (자동)", "너어! 내 거 훔치고 어딜 그렇게 도망가!!",
                        "F: 흰 토끼·흔들말 대화, 조작 정지. 임시 암전 대사(D5), 실제 화면 전환은 Step 13"),
                    L("C1-MF-NPC-02", Rabbit, "흰토끼: 헉! 여기까지 쫒아온거야? 말도 안돼! (자동)", "헉! 여기까지 쫓아온 거야? 말도 안 돼!"),
                    L("C1-MF-NPC-03", Horse, "흔들말: 에이스. 이 친구는 누구야? 너가 아는 친구야? (자동)", "에이스. 이 친구는 누구야? 너가 아는 친구야?"),
                    L("C1-MF-NPC-04", Ace, "에이스: 어…어…..나중에 설명해줄게!!! 일단 도망가야 돼!!! (자동)", "어… 어… 나중에 설명해 줄게!!! 일단 도망가야 돼!!!",
                        "에이스(흰 토끼)가 흔들말에 올라타 숲길로 도망(Step 13 연출)"),
                    L("C1-MF-NPC-05", Alice, "앨리스: 야!! 야!!!!! 너!! 거기 서!!! 겨우 잡은 줄 알았는데….(자동)", "야!! 야!!!!! 너!! 거기 서!!! 겨우 잡은 줄 알았는데…")),
                chase = Play("Chase", "C1-MF-CHASE",
                    L("C1-MF-CHASE-01", Alice, "앨리스: 겨우 다 따라잡았는데, 다시 도망을 가?! 두고 보자!! (자동)", "겨우 다 따라잡았는데, 다시 도망을 가?! 두고 보자!!",
                        "목표 '흔들말을 쫓아가자' 출력·조작 복구 뒤 자동")),
                encounters = new List<DialogueSequence>
                {
                    Play("Encounter1", "C1-MF-ENC1",
                        L("C1-MF-ENC1-01", Alice, "앨리스: 으악!! 너네 어디서 나온거야!!! 왜 나를 공격하는건데!!! (자동)", "으악!! 너네 어디서 나온 거야!!! 왜 나를 공격하는 건데!!!",
                            "첫 잡몹 조우: 전투 조작 해금 + 조작 안내 30초")),
                    Play("Encounter2", "C1-MF-ENC2",
                        L("C1-MF-ENC2-01", Alice, "앨리스: 도대체 내가 뭘 했다고!! 이러는거야!!(자동)", "도대체 내가 뭘 했다고!! 이러는 거야!!")),
                    Play("Encounter3", "C1-MF-ENC3",
                        L("C1-MF-ENC3-01", Alice, "앨리스: 제발 그만해! 나도 너흴 해치고 싶지 않아!(자동)", "제발 그만해! 나도 너흴 해치고 싶지 않아!",
                            "이 조우를 모두 처치하면 하트 물약 5개(세션 1회, D7)")),
                    Play("Encounter4", "C1-MF-ENC4",
                        L("C1-MF-ENC4-01", Alice, "앨리스: 대체 이러는 이유가 뭐야…..(자동)", "대체 이러는 이유가 뭐야…")),
                    Play("Encounter5", "C1-MF-ENC5",
                        L("C1-MF-ENC5-01", Alice, "앨리스: 나도 이제 지쳤어… 그만해…(자동)", "나도 이제 지쳤어… 그만해…")),
                },
                finale = Cut("Finale", "C1-MF-FINALE",
                    L("C1-MF-FINALE-01", Alice, "앨리스: (헉헉대며) 헉…헉…너…. 너 이 녀석… 거기 멈춰!...(자동)", "헉… 헉… 너… 너 이 녀석… 거기 멈춰!…",
                        "(헉헉대며) 경기장 입구 트리거(TRG_Cutscene_AfterLastBridge). 임시 암전 대사, 실제 화면 전환은 Step 13"),
                    L("C1-MF-FINALE-02", Ace, "에이스: 끈질기군…. 쳇… 어쩔 수 없어! (자동)", "끈질기군… 쳇… 어쩔 수 없어!",
                        "흰 토끼가 흔들말(유니콘)에게 물약을 뿌림"),
                    L("C1-MF-FINALE-03", Horse, "흔들말: 앗! 차가워! 갑자기 이게 무슨 짓ㅇ…. (자동)", "앗! 차가워! 갑자기 이게 무슨 짓…",
                        "원문 떠돌이 자모 'ㅇ' 제거(DD-084 '찾ㅇ…' 교정과 같은 방식)"),
                    L("C1-MF-FINALE-04", Horse, "흔들말: 머리가 너무… 머리가 깨질듯이 아파!!! 도대체 뭘 뿌린거야!! (자동)", "머리가 너무… 머리가 깨질 듯이 아파!!! 도대체 뭘 뿌린 거야!!",
                        "흔들말이 급격히 커짐(Step 13)"),
                    L("C1-MF-FINALE-05", Ace, "에이스: 이래도 쫒아올 수 있나 두고 보자! (자동)", "이래도 쫓아올 수 있나 두고 보자!", "흰 토끼가 숲길로 도망"),
                    L("C1-MF-FINALE-06", Alice, "앨리스: 이번엔 또 어딜 도망가려고!!! 거기 안 서!!!!(자동)", "이번엔 또 어딜 도망가려고!!! 거기 안 서!!!!"),
                    L("C1-MF-FINALE-07", Horse, "흔들말: 막는다…. 너를 막는다…. 이 세계를 위해….. (자동)", "막는다… 너를 막는다… 이 세계를 위해…"),
                    L("C1-MF-FINALE-08", Alice, "앨리스: 갑자기 너는 나한테 또 왜 이러는 건데!! 나는 너랑 싸울 생각이 없어!! (자동)", "갑자기 너는 나한테 또 왜 이러는 건데!! 나는 너랑 싸울 생각이 없어!!",
                        "이 줄 뒤 마력숲 완료 → 프로토타입 완료 화면(보스전은 이후 단계)")),
            };
            return d;
        }
    }
}
