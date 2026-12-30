using System;
using System.Collections.Generic;
using AlicesLastHope.Inventory;
using AliceUISystem;
using UnityEngine;

namespace AlicesLastHope.UI
{
    /// <summary>
    /// 실제 보유 정보(<see cref="PlayerInventory"/>)를 정식 UI의 <see cref="AliceInventory"/>로 옮겨 적는다(DD-169). 한 방향이다:
    /// 정식 UI의 값은 화면용 사본이며 게임은 읽지 않는다. 이름·설명·그림은 <see cref="AliceItem"/>, 종류·효과는 <see cref="ItemDefinition"/>이 원본이다.
    /// </summary>
    [DefaultExecutionOrder(-180)]
    [DisallowMultipleComponent]
    public sealed class OfficialInventoryMirror : MonoBehaviour
    {
        [Serializable]
        public struct Link
        {
            public ItemDefinition item;
            public AliceItem display;
        }

        [SerializeField] AliceInventory target;
        [Tooltip("이 씬의 플레이어 인벤토리. 없는 씬(초원)은 비운다.")]
        [SerializeField] PlayerInventory source;
        [SerializeField] Link[] links = Array.Empty<Link>();

        PlayerInventory subscribed;

        public IReadOnlyList<Link> Links => links;
        public PlayerInventory Source => source;

        void OnEnable()
        {
            subscribed = source;
            if (subscribed == null) return;
            subscribed.Changed += Sync;
            Sync();
        }

        void OnDisable()
        {
            if (subscribed != null) subscribed.Changed -= Sync;
            subscribed = null;
        }

        public void Sync()
        {
            if (source == null) return;
            target.items.Clear();
            foreach (var item in InventoryListLogic.Shown(source))
            {
                var display = Display(item.id);
                if (display == null) { Debug.LogError("[OfficialInventoryMirror] no display data for " + item.id, this); continue; }
                target.items.Add(new AliceInventory.Entry { item = display, count = source.CountOf(item.id) });
            }
            for (int i = 0; i < target.hotkeys.Length; i++) target.hotkeys[i] = Display(source.QuickSlot(i));
            target.chrono = source.Model.Chrono;
            target.AddChrono(0); // 값은 그대로 두고 바뀐 것만 알린다
        }

        public AliceItem Display(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (var l in links) if (l.item != null && l.item.id == id) return l.display;
            return null;
        }

        public string IdOf(AliceItem display)
        {
            if (display == null) return null;
            foreach (var l in links) if (l.display == display) return l.item.id;
            return null;
        }

        public Sprite Icon(string id)
        {
            var d = Display(id);
            return d != null ? d.icon : null;
        }

        public IEnumerable<string> AllTexts()
        {
            foreach (var l in links)
            {
                yield return l.display.displayName;
                yield return l.display.description;
                yield return l.display.effect;
            }
        }
    }
}
