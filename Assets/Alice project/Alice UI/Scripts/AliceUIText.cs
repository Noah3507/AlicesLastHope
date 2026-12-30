using System;
using UnityEngine;

namespace AliceUISystem
{
    /// <summary>안내 창 한 개. 줄마다 "키 / 설명". 키는 쉼표로 여러 개 (예: W,A,S,D). 키를 비우면 글만 나옴</summary>
    [Serializable]
    public class AliceGuide
    {
        [AliceLabel("제목")] public string title = "";
        [Serializable] public class Row { [AliceLabel("키 (쉼표로 구분)")] public string keys = ""; [AliceLabel("설명")] public string text = ""; public Row() { } public Row(string k, string t) { keys = k; text = t; } }
        [AliceLabel("줄")] public Row[] rows = new Row[0];
        public AliceGuide() { }
        public AliceGuide(string t, params Row[] r) { title = t; rows = r; }
    }

    /// <summary>
    /// UI 에 나오는 모든 문구. 에셋 "AliceUI 문구" 를 열어 고치면 화면에 바로 반영됩니다.
    /// {0} {1} 은 이름·숫자가 들어가는 자리라 지우지 마세요. "을(를)" "이(가)" "은(는)" 은 앞 글자에 맞춰 자동으로 바뀝니다.
    /// </summary>
    [CreateAssetMenu(menuName = "Alice/UI 문구", fileName = "AliceUI 문구")]
    public class AliceUIText : ScriptableObject
    {
        public static event Action Changed;
        void OnValidate() { if (Changed != null) Changed(); }

        [Header("글꼴 (TTF·OTF 파일을 끌어다 놓으면 전체가 바뀜. 비우면 원래 글꼴)")]
        [AliceLabel("본문 글꼴 (대사·설명)")] public Font fontBody;
        [AliceLabel("제목 글꼴 (제목·이름·숫자)")] public Font fontTitle;
        [AliceLabel("게임 이름 글꼴 (타이틀)")] public Font fontLogo;
        [HideInInspector] public TMPro.TMP_FontAsset[] baseFonts = new TMPro.TMP_FontAsset[3], madeFonts = new TMPro.TMP_FontAsset[3];
        /// <summary>0 본문, 1 제목, 2 게임 이름</summary>
        public TMPro.TMP_FontAsset FontFor(int role) { var src = role == 0 ? fontBody : role == 1 ? fontTitle : fontLogo; return src && madeFonts.Length > role && madeFonts[role] ? madeFonts[role] : baseFonts.Length > role ? baseFonts[role] : null; }
        public void RaiseChanged() { if (Changed != null) Changed(); }

        [Header("화면 위쪽")]
        [AliceLabel("목표 제목")] public string objectiveTitle = "목표";
        [AliceLabel("화폐를 얻었을 때")] public string noticeChrono = "{0} 크로노를 획득하였습니다.";
        [AliceLabel("아이템 1개를 얻었을 때")] public string noticeItem = "{0}을(를) 획득하였습니다.";
        [AliceLabel("아이템 여러 개를 얻었을 때")] public string noticeItems = "{0} {1}개를 획득하였습니다.";
        [AliceLabel("무기를 얻었을 때")] public string noticeWeapon = "무기: {0}을(를) 획득하였습니다.";

        [Header("대사 창")]
        [AliceLabel("SPACE 표시 옆 글")] public string dialogueNext = "넘기기";
        [AliceLabel("처음 대사 3개 동안 안내")] public string dialogueHint = "SPACE 키를 눌러 대화를 넘길 수 있습니다";

        [Header("상호작용")]
        [AliceLabel("F 표시 옆 글")] public string interact = "상호작용하기";

        [Header("안내 창")]
        [AliceLabel("조작 방법")] public AliceGuide guideMove = new AliceGuide("조작 방법", new AliceGuide.Row("W,A,S,D", "이동"), new AliceGuide.Row("SPACE", "점프"), new AliceGuide.Row("SHIFT", "누른 채 이동하면 달리기"));
        [AliceLabel("상호작용")] public AliceGuide guideInteract = new AliceGuide("상호작용", new AliceGuide.Row("F", "키를 눌러 물체와\n상호작용할 수 있습니다."));
        [AliceLabel("인벤토리 열기")] public AliceGuide guideInventory = new AliceGuide("인벤토리", new AliceGuide.Row("I", "키를 눌러 인벤토리를\n확인할 수 있습니다"));
        [AliceLabel("전투 조작")] public AliceGuide guideCombat = new AliceGuide("전투 조작", new AliceGuide.Row("좌클릭", "공격 (이어서 3번)"), new AliceGuide.Row("우클릭", "회피"), new AliceGuide.Row("1,2,3,4", "단축 칸 물건 쓰기"));
        [AliceLabel("단축 칸 등록")] public AliceGuide guideHotkey = new AliceGuide("단축 칸에 담기", new AliceGuide.Row("I", "인벤토리를 열고 물건을 고른 뒤"), new AliceGuide.Row("1,2,3,4", "누른 숫자 칸에 담깁니다"));

        [Header("소지품 창")]
        [AliceLabel("창 제목")] public string inventoryTitle = "소지품";
        [AliceLabel("탭 1")] public string tabAll = "전부";
        [AliceLabel("탭 2")] public string tabConsumable = "소모품";
        [AliceLabel("탭 3")] public string tabEquipment = "장비";
        [AliceLabel("탭 4")] public string tabKeepsake = "간직한 물건";
        [AliceLabel("단축 칸 이름")] public string hotkeyTitle = "단축 칸";
        [AliceLabel("비어 있을 때")] public string inventoryEmpty = "아직 가진 물건이 없습니다.";
        [AliceLabel("아래 안내: 쓰기")] public string inventoryUse = "사용하기";
        [AliceLabel("아래 안내: 단축 칸")] public string inventoryHotkey = "단축 칸에 담기";
        [AliceLabel("아래 안내: 닫기")] public string inventoryClose = "닫기";
        [AliceLabel("처음 열었을 때 안내 1")] public string inventoryTip1 = "이곳에서 획득한 아이템을 정리/확인할 수 있습니다.";
        [AliceLabel("처음 열었을 때 안내 2")] public string inventoryTip2 = "ESC키나 I키를 눌러 인벤토리 창을 끌 수 있습니다";

        [Header("6시의 티 테이블 (세이브)")]
        [AliceLabel("창 제목")] public string teaTitle = "6시의 티 테이블";
        [AliceLabel("소개 글", 3)] public string teaIntro = "모자장수가 찻주전자를 기울인다.\n이곳의 시계는 모두 6시를 가리킨다.";
        [AliceLabel("메뉴 1")] public string teaRest = "쉬어 가기";
        [AliceLabel("메뉴 1 설명")] public string teaRestInfo = "체력을 채우고 여기까지의 이야기를 저장한다.";
        [AliceLabel("메뉴 2")] public string teaShop = "물건 사기";
        [AliceLabel("메뉴 2 설명")] public string teaShopInfo = "모자장수가 모아 둔 물건을 구경한다.";
        [AliceLabel("메뉴 3")] public string teaTalk = "이야기하기";
        [AliceLabel("메뉴 3 설명")] public string teaTalkInfo = "모자장수에게 말을 건다.";
        [AliceLabel("메뉴 4")] public string teaLeave = "일어나기";
        [AliceLabel("메뉴 4 설명")] public string teaLeaveInfo = "찻잔을 내려놓고 다시 길을 나선다.";

        [Header("상점")]
        [AliceLabel("창 제목")] public string shopTitle = "모자장수의 상점";
        [AliceLabel("가진 수")] public string shopOwned = "가진 수 {0}";
        [AliceLabel("수량")] public string shopAmount = "수량";
        [AliceLabel("사기")] public string shopBuy = "사기";
        [AliceLabel("돌아가기")] public string shopBack = "돌아가기";
        [AliceLabel("돈이 모자랄 때")] public string shopNoMoney = "크로노가 모자랍니다.";
        [AliceLabel("더 가질 수 없을 때")] public string shopFull = "더는 가질 수 없습니다.";

        [Header("쓰러짐 / 승리")]
        [AliceLabel("쓰러졌을 때 큰 글씨")] public string deathTitle = "시간이 멎었다";
        [AliceLabel("쓰러졌을 때 아래 글")] public string deathInfo = "마지막으로 지나온 곳에서 눈을 뜹니다.";
        [AliceLabel("보스를 이겼을 때 큰 글씨")] public string victoryTitle = "기억을 되찾았다";

        [Header("시간 정지 (해금 뒤)")]
        [AliceLabel("멈춘 동안 제목")] public string timeStopTitle = "시간 정지";
        [AliceLabel("해금 안내")] public AliceGuide guideTimeStop = new AliceGuide("시간 정지", new AliceGuide.Row("ALT", "키를 눌러 잠시 시간을\n멈출 수 있습니다."));

        [Header("타이틀 / 일시 정지")]
        [AliceLabel("게임 이름")] public string gameTitle = "Alice’s Last Hope";
        [AliceLabel("이어 하기")] public string titleContinue = "이어 하기";
        [AliceLabel("새로 시작하기")] public string titleNew = "새로 시작하기";
        [AliceLabel("설정")] public string titleSettings = "설정";
        [AliceLabel("게임 종료")] public string titleQuit = "게임 종료";
        [AliceLabel("일시 정지 제목")] public string pauseTitle = "잠시 멈춤";
        [AliceLabel("계속하기")] public string pauseResume = "계속하기";
        [AliceLabel("타이틀로")] public string pauseTitleScreen = "타이틀로 돌아가기";
        [AliceLabel("소리 크기")] public string settingVolume = "소리 크기";
        [AliceLabel("시점 감도")] public string settingLook = "시점 감도";
        [AliceLabel("뒤로")] public string settingBack = "뒤로";

        /// <summary>{0} {1} 채우기 + 조사 맞추기</summary>
        public static string Fill(string format, params object[] args)
        {
            string s = format ?? ""; for (int i = 0; i < args.Length; i++) s = s.Replace("{" + i + "}", args[i] != null ? args[i].ToString() : "");
            return Josa(s);
        }

        static readonly string[,] Pairs = { { "을(를)", "을", "를" }, { "이(가)", "이", "가" }, { "은(는)", "은", "는" }, { "과(와)", "과", "와" } };
        public static string Josa(string s)
        {
            for (int p = 0; p < 4; p++)
                for (int at = s.IndexOf(Pairs[p, 0], StringComparison.Ordinal); at >= 0; at = s.IndexOf(Pairs[p, 0], StringComparison.Ordinal))
                {
                    bool batchim = false; if (at > 0) { char c = s[at - 1]; batchim = c >= '가' && c <= '힣' ? (c - '가') % 28 != 0 : "013678".IndexOf(c) >= 0; }
                    s = s.Substring(0, at) + Pairs[p, batchim ? 1 : 2] + s.Substring(at + Pairs[p, 0].Length);
                }
            return s;
        }
    }
}
