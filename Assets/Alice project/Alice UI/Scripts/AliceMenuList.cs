using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace AliceUISystem
{
    /// <summary>위아래로 고르는 메뉴 (타이틀·일시 정지·티 테이블). 방향키/WASD + F·Enter·SPACE, 마우스도 됨</summary>
    public class AliceMenuList : MonoBehaviour
    {
        public TMP_Text[] rows; [Tooltip("고른 줄 뒤에 깔리는 장식")] public RectTransform cursor; public Vector2 cursorOffset;
        public Color normal = new Color(.725f, .67f, .576f), chosen = new Color(.984f, .933f, .816f), off = new Color(.45f, .42f, .37f);
        public Action<int> onChoose, onMove; public Action<int, int> onAdjust;
        public int Index { get; private set; }
        bool[] disabled; int count; float openedAt;

        void Awake()
        {
            for (int i = 0; i < rows.Length; i++) { var r = rows[i].gameObject.GetComponent<AliceMenuRow>(); if (!r) r = rows[i].gameObject.AddComponent<AliceMenuRow>(); r.list = this; r.index = i; rows[i].raycastTarget = true; }
        }
        void OnEnable() { openedAt = Time.unscaledTime; }
        public void Show(string[] labels, int start = 0, bool[] off = null)
        {
            count = labels.Length; disabled = off; openedAt = Time.unscaledTime;
            for (int i = 0; i < rows.Length; i++) { rows[i].gameObject.SetActive(i < count); if (i < count) rows[i].text = labels[i]; }
            Index = -1; if (Off(start)) start = Next(start, 1); Pick(start);
        }
        public void SetLabel(int i, string s) { rows[i].text = s; }
        bool Off(int i) { return disabled != null && i >= 0 && i < disabled.Length && disabled[i]; }
        int Next(int from, int dir) { for (int k = 1; k <= count; k++) { int i = ((from + dir * k) % count + count) % count; if (!Off(i)) return i; } return from; }
        public void Pick(int i)
        {
            if (i < 0 || i >= count || Off(i)) return; bool moved = i != Index; Index = i;
            for (int k = 0; k < count; k++) rows[k].color = Off(k) ? off : k == i ? chosen : normal;
            if (cursor) { cursor.position = rows[i].rectTransform.position; cursor.anchoredPosition += cursorOffset; }
            if (moved && onMove != null) onMove(i);
        }
        public void Choose() { if (Time.unscaledTime - openedAt > .15f && onChoose != null) onChoose(Index); }
        void Update()
        {
            var k = Keyboard.current; if (k == null || count == 0) return;
            if (k.downArrowKey.wasPressedThisFrame || k.sKey.wasPressedThisFrame) Pick(Next(Index, 1));
            else if (k.upArrowKey.wasPressedThisFrame || k.wKey.wasPressedThisFrame) Pick(Next(Index, -1));
            else if (k.leftArrowKey.wasPressedThisFrame || k.aKey.wasPressedThisFrame) { if (onAdjust != null) onAdjust(Index, -1); }
            else if (k.rightArrowKey.wasPressedThisFrame || k.dKey.wasPressedThisFrame) { if (onAdjust != null) onAdjust(Index, 1); }
            else if (k.enterKey.wasPressedThisFrame || k.fKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame) Choose();
        }
    }
}
