using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace AlicesLastHope.Inventory
{
    /// <summary>
    /// 임시 최소 인벤토리 창(7-2). 제공 PNG(패널·구분선·NEW)를 쓰고 아이콘이 없으면 이름 문구만 보인다. 보유 로직을 모른다:
    /// <see cref="InventoryController"/>가 목록과 NEW 여부를 넘겨 <see cref="Show"/>한다. 문구는 실행 중에 채운다(에셋에 글자 없음).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class InventoryView : MonoBehaviour
    {
        public const string TitleText = "인벤토리";
        public const string EmptyText = "획득한 아이템이 없습니다.";

        [SerializeField] CanvasGroup group;
        [SerializeField] RectTransform panel;
        [SerializeField] TMP_Text titleText;
        [SerializeField] TMP_Text emptyText;
        [SerializeField] RectTransform rowRoot;
        [SerializeField] InventoryRowView rowTemplate;
        [SerializeField, Min(1f)] float rowHeight = 112f;

        readonly List<InventoryRowView> rows = new();

        public bool IsVisible => group != null && group.alpha > 0f && gameObject.activeInHierarchy;
        public RectTransform Panel => panel;
        public IReadOnlyList<InventoryRowView> Rows => rows;
        public int VisibleRowCount
        {
            get
            {
                int n = 0;
                foreach (var r in rows) if (r != null && r.gameObject.activeSelf) n++;
                return n;
            }
        }
        public TMP_Text TitleLabel => titleText;
        public TMP_Text EmptyLabel => emptyText;

        internal void Configure(CanvasGroup canvasGroup, RectTransform panelRect, TMP_Text title, TMP_Text empty, RectTransform rowsRoot, InventoryRowView template, float height)
        {
            group = canvasGroup;
            panel = panelRect;
            titleText = title;
            emptyText = empty;
            rowRoot = rowsRoot;
            rowTemplate = template;
            rowHeight = height;
        }

        void Awake()
        {
            if (group == null) group = GetComponent<CanvasGroup>();
            if (rowTemplate != null) rowTemplate.gameObject.SetActive(false);
            SetVisible(false);
        }

        public void Show(IReadOnlyList<ItemDefinition> items, Func<ItemDefinition, bool> isNew)
        {
            if (titleText != null) titleText.text = TitleText;
            int count = items != null ? items.Count : 0;
            for (int i = 0; i < count; i++)
            {
                var row = GetRow(i);
                if (row == null) break;
                row.gameObject.SetActive(true);
                row.Bind(items[i], isNew != null && isNew(items[i]));
                var rt = (RectTransform)row.transform;
                rt.anchoredPosition = new Vector2(0f, -i * rowHeight);
            }
            for (int i = count; i < rows.Count; i++)
                if (rows[i] != null) rows[i].gameObject.SetActive(false);
            if (emptyText != null)
            {
                emptyText.text = count == 0 ? EmptyText : string.Empty;
                emptyText.gameObject.SetActive(count == 0);
            }
            SetVisible(true);
        }

        public void Hide() => SetVisible(false);

        InventoryRowView GetRow(int index)
        {
            while (rows.Count <= index)
            {
                if (rowTemplate == null || rowRoot == null) return null;
                var row = Instantiate(rowTemplate, rowRoot);
                row.name = "Row_" + rows.Count;
                rows.Add(row);
            }
            return rows[index];
        }

        void SetVisible(bool visible)
        {
            if (group == null) group = GetComponent<CanvasGroup>();
            if (group == null) return;
            group.alpha = visible ? 1f : 0f;
            group.blocksRaycasts = false; // 키보드 전용(U-6): 마우스 입력을 받지 않는다
            group.interactable = false;
        }
    }
}
