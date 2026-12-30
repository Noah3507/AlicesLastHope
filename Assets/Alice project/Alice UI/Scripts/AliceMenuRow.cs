using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace AliceUISystem
{
    /// <summary>메뉴 한 줄의 마우스 처리 (AliceMenuList 가 자동으로 붙임)</summary>
    public class AliceMenuRow : MonoBehaviour, IPointerEnterHandler, IPointerClickHandler
    {
        [NonSerialized] public AliceMenuList list; [NonSerialized] public int index;
        public void OnPointerEnter(PointerEventData e) { list.Pick(index); }
        public void OnPointerClick(PointerEventData e) { list.Pick(index); if (list.Index == index) list.Choose(); }
    }
}
