using System;
using System.Collections.Generic;
using UnityEngine;

namespace AliceUISystem
{
    /// <summary>가진 물건, 단축 칸 4개, 크로노. 이미 만들어 둔 인벤토리가 있으면 값이 바뀔 때 여기에도 같이 넣어 주면 화면이 따라옵니다.</summary>
    public class AliceInventory : MonoBehaviour
    {
        [Serializable] public class Entry { public AliceItem item; public int count; }
        public List<Entry> items = new List<Entry>();
        public AliceItem[] hotkeys = new AliceItem[4];
        public int chrono;
        /// <summary>무엇이든 바뀌면 불림</summary>
        public event Action Changed;
        void Raise() { if (Changed != null) Changed(); }

        public int Count(AliceItem i) { foreach (var e in items) if (e.item == i) return e.count; return 0; }
        /// <summary>실제로 들어간 수를 돌려줌 (최대 수를 넘지 않음)</summary>
        public int Add(AliceItem i, int n = 1)
        {
            if (!i || n <= 0) return 0; Entry f = null; foreach (var e in items) if (e.item == i) f = e;
            int room = Mathf.Max(0, i.maxCount - (f != null ? f.count : 0)); n = Mathf.Min(n, room); if (n == 0) return 0;
            if (f == null) items.Add(new Entry { item = i, count = n }); else f.count += n;
            Raise(); return n;
        }
        public bool Remove(AliceItem i, int n = 1)
        {
            for (int k = 0; k < items.Count; k++)
            {
                if (items[k].item != i) continue; if (items[k].count < n) return false;
                items[k].count -= n; if (items[k].count <= 0) items.RemoveAt(k);
                Raise(); return true;     // 단축 칸은 0개가 되어도 남겨 둠 (다시 얻으면 그대로 쓰게)
            }
            return false;
        }
        public void AddChrono(int n) { chrono = Mathf.Max(0, chrono + n); Raise(); }
        public bool Spend(int n) { if (chrono < n) return false; chrono -= n; Raise(); return true; }
        /// <summary>slot 0~3. 다른 칸에 있던 같은 물건은 옮겨 옴. 같은 칸에 다시 담으면 비움</summary>
        public void SetHotkey(int slot, AliceItem i)
        {
            if (slot < 0 || slot > 3) return; if (hotkeys[slot] == i) i = null;
            if (i) for (int k = 0; k < 4; k++) if (hotkeys[k] == i) hotkeys[k] = null;
            hotkeys[slot] = i; Raise();
        }
        public void Clear() { items.Clear(); for (int k = 0; k < 4; k++) hotkeys[k] = null; chrono = 0; Raise(); }
    }
}
