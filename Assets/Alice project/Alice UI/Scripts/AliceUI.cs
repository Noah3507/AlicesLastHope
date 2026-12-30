using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace AliceUISystem
{
    /// <summary>
    /// UI 전체의 창구. 씬에 AliceUI 프리팹을 하나 두고 AliceUI.I 로 부르면 됩니다. (자세한 예는 "읽어 주세요" 참고)
    ///   AliceUI.I.SetHp(80, 100);                     체력
    ///   AliceUI.I.ShowObjective("토끼를 쫓아가자");      위쪽 목표 3초
    ///   AliceUI.I.Give(item, 5);                      물건 넣기 + "…를 획득하였습니다."
    ///   AliceUI.I.Say("앨리스", "어디로 도망간 거야.");   자동 대사
    ///   AliceUI.I.ShowPrompt() / HidePrompt()          F 상호작용하기
    ///   AliceUI.I.ShowBoss("흔들말"); SetBossHp(60,120); HideBoss();
    ///   AliceUI.I.timeStop.Unlock();                   시간 정지 해금
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public class AliceUI : MonoBehaviour
    {
        public static AliceUI I { get; private set; }
        public enum Menu { None, Inventory, Shop, TeaTable, Pause, Title }

        [Header("내용")]
        public AliceUIText texts; public AliceInventory inventory;
        [Header("동작")]
        [Tooltip("씬이 바뀌어도 남아 있음")] public bool keepBetweenScenes = true;
        [Tooltip("소지품·상점·일시 정지를 열면 게임을 멈춤")] public bool pauseOnMenu = true;
        [Tooltip("창이 열리면 마우스 커서를 보이고, 닫으면 다시 숨김")] public bool controlCursor = true;
        [Tooltip("소지품을 열 수 있는지 (0장에서 자를 얻기 전에는 꺼 두기)")] public bool inventoryUnlocked = true;
        [Tooltip("체력·단축 칸·크로노를 보여 줄지 (전투가 시작되기 전에는 꺼 두기)")] public bool combatHud = true;

        [Header("부품 (건드리지 않아도 됨)")]
        public AliceFade hud, combat; public AliceBar hpBar, bossBar; public RectTransform hpGroup; public GameObject hpLeftTip; public float hpXLocked = 40f, hpXUnlocked = 172f;
        public AliceSlot[] hotkeys; public TMP_Text chrono; public AliceFade objective, notice, guide, prompt, boss, death, victory; public TMP_Text objectiveText, noticeText, bossName, bossDamage, victoryReward; public Image noticeIcon; public GameObject victoryRewardRoot;
        public TMP_Text guideTitle; public AliceKeyRow[] guideRows; public AliceKeyRow promptRow;
        public AliceDialogueBox dialogue; public AliceTimeStopUI timeStop; public AliceInventoryScreen inventoryScreen; public AliceShopScreen shopScreen; public AliceTeaTableScreen teaScreen; public AliceSystemMenu pauseMenu, titleMenu; public Image hurt;

        [Serializable] public class IntEvent : UnityEvent<int> { }
        [Serializable] public class ItemEvent : UnityEvent<AliceItem> { }
        [Serializable] public class BoolEvent : UnityEvent<bool> { }
        [Header("게임 쪽에 알려 주는 것")]
        [Tooltip("창이 열리면 true, 닫히면 false → 앨리스 조작 잠그기")] public BoolEvent onMenuChanged = new BoolEvent();
        [Tooltip("소모품을 썼을 때 (아이템)")] public ItemEvent onUseItem = new ItemEvent();
        [Tooltip("소모품의 '효과 수치' → 체력 회복 함수를 연결")] public IntEvent onHeal = new IntEvent();
        public ItemEvent onBuy = new ItemEvent();
        [Tooltip("티 테이블: 쉬어 가기 (체력 채우기 + 저장)")] public UnityEvent onRest = new UnityEvent();
        public UnityEvent onTalk = new UnityEvent(), onLeave = new UnityEvent(), onNewGame = new UnityEvent(), onContinue = new UnityEvent(), onTitle = new UnityEvent();
        /// <summary>물건을 써도 되는지 직접 정하고 싶을 때 (체력이 가득이면 false 등)</summary>
        public Func<AliceItem, bool> canUse;

        public Menu Open { get; private set; }
        public bool MenuOpen { get { return Open != Menu.None; } }
        /// <summary>마지막 목표. T 키로 다시 볼 수 있음</summary>
        public string Objective { get; private set; }
        Menu back; float noticeY, dmgUntil; int dmgSum; float bossHpNow = -1f, oldScale = 1f; bool hudOn = true; AliceItem[] lastHot = new AliceItem[4];

        void Awake()
        {
            if (I && I != this) { Destroy(gameObject); return; }
            I = this; if (keepBetweenScenes && Application.isPlaying) { transform.SetParent(null); DontDestroyOnLoad(gameObject); }
            noticeY = notice.Home.y; timeStop.UnlockChanged += PlaceHp; PlaceHp(false); inventory.Changed += RefreshHud; AudioListener.volume = AliceSystemMenu.Volume;
            foreach (var f in new[] { objective, notice, guide, prompt, boss, death, victory }) f.Hide(true);
            foreach (var g in new Component[] { inventoryScreen, shopScreen, teaScreen, pauseMenu, titleMenu }) g.gameObject.SetActive(false);
            dialogue.fade.Hide(true); if (dialogue.hint) dialogue.hint.Hide(true); if (hurt) hurt.color = Color.clear;
        }
        GameObject events;
        /// <summary>마우스 입력용 EventSystem. 씬에 이미 있으면 그걸 쓰고, 없을 때만 내 것을 켬</summary>
        void CheckEvents()
        {
            bool other = false; foreach (var e in FindObjectsByType<EventSystem>(FindObjectsSortMode.None)) if (e.gameObject != events) other = true;
            if (other) { if (events) events.SetActive(false); return; }
            if (!events) { events = new GameObject("AliceUI EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule)); events.transform.SetParent(transform); } events.SetActive(true);
        }
        void SceneLoaded(UnityEngine.SceneManagement.Scene s, UnityEngine.SceneManagement.LoadSceneMode m) { CheckEvents(); }
        void Start() { CheckEvents(); UnityEngine.SceneManagement.SceneManager.sceneLoaded += SceneLoaded; RefreshHud(); hpBar.Set(1f, true); }
        void OnDestroy() { UnityEngine.SceneManagement.SceneManager.sceneLoaded -= SceneLoaded; if (I == this) I = null; }
        void PlaceHp(bool unlocked) { hpGroup.anchoredPosition = new Vector2(unlocked ? hpXUnlocked : hpXLocked, hpGroup.anchoredPosition.y); hpLeftTip.SetActive(!unlocked); }

        void Update()
        {
            bool h = hudOn && !MenuOpen && !big; if (h != hud.Shown) { if (h) hud.Show(); else hud.Hide(); }
            if (combatHud != combat.Shown) { if (combatHud) combat.Show(); else combat.Hide(); }
            float want = noticeY - (objective.Shown ? 150f : 0f); if (Mathf.Abs(notice.Home.y - want) > .5f) notice.MoveHome(new Vector2(notice.Home.x, notice.gameObject.activeSelf ? Mathf.Lerp(notice.Home.y, want, 1f - Mathf.Exp(-12f * Time.unscaledDeltaTime)) : want));
            if (bossDamage && dmgUntil > 0f && Time.time > dmgUntil) { dmgUntil = 0f; dmgSum = 0; bossDamage.text = ""; }
            if (hurt && hurt.color.a > 0f) hurt.color = new Color(hurt.color.r, hurt.color.g, hurt.color.b, Mathf.MoveTowards(hurt.color.a, 0f, Time.unscaledDeltaTime * .9f));
        }

        // ---------------------------------------------------------------- 상태
        /// <summary>컷씬 동안 false</summary>
        public void SetHudVisible(bool on) { hudOn = on; if (!on) { prompt.Hide(); } }
        public void SetHp(int hp, int max) { hpBar.Set(max > 0 ? hp / (float)max : 0f); }
        /// <summary>맞았을 때 화면 가장자리가 붉어짐</summary>
        public void Hurt() { if (hurt) hurt.color = new Color(.55f, .04f, .03f, .55f); }
        void RefreshHud()
        {
            for (int i = 0; i < 4; i++) { var h = inventory.hotkeys[i]; hotkeys[i].Set(h, h ? inventory.Count(h) : 0); }
            chrono.text = inventory.chrono.ToString("N0");
        }

        // ---------------------------------------------------------------- 위쪽 문구
        public void ShowObjective(string text, float seconds = 3f) { Objective = text; objectiveText.text = text; objective.Show(seconds); }
        public void ShowObjectiveAgain() { if (!string.IsNullOrEmpty(Objective)) ShowObjective(Objective); }
        public void ClearObjective() { Objective = null; objective.Hide(); }
        public void ShowNotice(string text, Sprite icon = null, float seconds = 3f) { noticeText.text = text; noticeIcon.sprite = icon; noticeIcon.enabled = icon; notice.Show(seconds); }
        /// <summary>물건을 넣고 획득 문구를 띄움</summary>
        public void Give(AliceItem item, int n = 1)
        {
            if (!item) return; inventory.Add(item, n);
            ShowNotice(n > 1 ? AliceUIText.Fill(texts.noticeItems, item.displayName, n) : AliceUIText.Fill(item.kind == AliceItemKind.Equipment ? texts.noticeWeapon : texts.noticeItem, item.displayName), item.icon);
        }
        public void GiveChrono(int n) { inventory.AddChrono(n); ShowNotice(AliceUIText.Fill(texts.noticeChrono, n.ToString("N0")), chronoIcon); }
        public Sprite chronoIcon;

        // ---------------------------------------------------------------- 안내 / 상호작용
        /// <summary>seconds 를 빼면 HideGuide 를 부를 때까지 떠 있음</summary>
        /// <param name="compact">작게 오른쪽 위에 (전투 중 시야를 가리지 않게)</param>
        public void ShowGuide(AliceGuide g, float seconds = -1f, bool compact = false)
        {
            if (!guideHomeSet) { guideHomeSet = true; guideHome = guide.Home; } guide.transform.localScale = Vector3.one * (compact ? .7f : 1f); guide.MoveHome(compact ? guideCompactAt : guideHome);
            guideTitle.text = g.title; for (int i = 0; i < guideRows.Length; i++) { bool on = i < g.rows.Length; guideRows[i].gameObject.SetActive(on); if (on) guideRows[i].Set(g.rows[i].keys, g.rows[i].text); }
            guide.Show(seconds);
        }
        [Tooltip("작은 안내 창의 자리")] public Vector2 guideCompactAt = new Vector2(-250f, 236f); Vector2 guideHome; bool guideHomeSet;
        public void HideGuide() { guide.Hide(); }
        public void ShowPrompt(string text = null, string key = "F") { promptRow.Set(key, string.IsNullOrEmpty(text) ? texts.interact : text); if (!prompt.Shown) prompt.Show(); }
        public void HidePrompt() { if (prompt.Shown) prompt.Hide(); }

        // ---------------------------------------------------------------- 대사
        public void Say(string who, string text, Action done = null, AudioClip voice = null) { dialogue.Say(who, text, done, voice); }
        public bool IsTalking { get { return dialogue.IsTalking; } }

        // ---------------------------------------------------------------- 보스
        public void ShowBoss(string name) { bossName.text = name; bossHpNow = -1f; dmgSum = 0; bossDamage.text = ""; bossBar.Set(1f, true); boss.Show(); dialogue.Raise(true); }
        public void SetBossHp(float hp, float max)
        {
            if (bossHpNow >= 0f && hp < bossHpNow) { dmgSum += Mathf.RoundToInt(bossHpNow - hp); bossDamage.text = dmgSum.ToString("N0"); dmgUntil = Time.time + 1.6f; }
            bossHpNow = hp; bossBar.Set(max > 0f ? hp / max : 0f);
        }
        public void HideBoss() { boss.Hide(); dialogue.Raise(false); }

        // ---------------------------------------------------------------- 창
        public void OpenInventory() { if (inventoryUnlocked) SetMenu(Menu.Inventory); }
        public void OpenShop(AliceItem[] goods = null) { if (goods != null) shopScreen.goods = goods; back = Open == Menu.TeaTable ? Menu.TeaTable : Menu.None; SetMenu(Menu.Shop); }
        public void OpenTeaTable() { SetMenu(Menu.TeaTable); }
        public void OpenPause() { SetMenu(Menu.Pause); }
        public void OpenTitle(bool hasSave) { titleMenu.hasSave = hasSave; SetMenu(Menu.Title); }
        /// <summary>지금 창 닫기. 티 테이블에서 연 상점이면 티 테이블로 돌아감</summary>
        public void CloseMenu() { var b = Open == Menu.Shop ? back : Menu.None; back = Menu.None; SetMenu(b); }
        void SetMenu(Menu m)
        {
            if (Open == m) return; bool was = MenuOpen; Open = m; prompt.Hide();
            inventoryScreen.gameObject.SetActive(m == Menu.Inventory); shopScreen.gameObject.SetActive(m == Menu.Shop); teaScreen.gameObject.SetActive(m == Menu.TeaTable); pauseMenu.gameObject.SetActive(m == Menu.Pause); titleMenu.gameObject.SetActive(m == Menu.Title);
            if (MenuOpen == was) return;
            if (pauseOnMenu && (m == Menu.Inventory || m == Menu.Shop || m == Menu.TeaTable || m == Menu.Pause)) { oldScale = Time.timeScale; Time.timeScale = 0f; paused = true; } else if (paused) { Time.timeScale = oldScale; paused = false; }
            if (controlCursor) { Cursor.lockState = MenuOpen ? CursorLockMode.None : CursorLockMode.Locked; Cursor.visible = MenuOpen; }
            onMenuChanged.Invoke(MenuOpen);
        }
        bool paused;

        // ---------------------------------------------------------------- 물건 쓰기
        public void UseHotkey(int i) { if (i >= 0 && i < 4 && inventory.hotkeys[i]) TryUse(inventory.hotkeys[i]); }
        public bool TryUse(AliceItem item)
        {
            if (!item || item.kind != AliceItemKind.Consumable || inventory.Count(item) <= 0 || (canUse != null && !canUse(item))) return false;
            inventory.Remove(item); onUseItem.Invoke(item); if (item.amount != 0) onHeal.Invoke(item.amount); return true;
        }

        // ---------------------------------------------------------------- 쓰러짐 / 승리
        public void ShowDeath(float seconds, Action done) { StartCoroutine(Big(death, seconds, done)); }
        public void ShowVictory(int reward, float seconds = 4f, Action done = null)
        {
            victoryRewardRoot.SetActive(reward > 0); if (reward > 0) { inventory.AddChrono(reward); victoryReward.text = AliceUIText.Fill(texts.noticeChrono, reward.ToString("N0")); }
            StartCoroutine(Big(victory, seconds, done));
        }
        bool big;
        IEnumerator Big(AliceFade f, float s, Action done) { big = true; f.Show(); yield return new WaitForSecondsRealtime(s); if (done != null) done(); f.Hide(); big = false; }
    }
}
