using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AliceUISystem
{
    /// <summary>6시의 티 테이블 (세이브 지점). 고른 결과는 AliceUI 의 onRest / onTalk / onLeave 이벤트로 나감</summary>
    public class AliceTeaTableScreen : MonoBehaviour
    {
        public AliceUI ui; public AliceMenuList menu; public TMP_Text info; float openedAt;
        void OnEnable()
        {
            openedAt = Time.unscaledTime; var t = ui.texts; var infos = new[] { t.teaRestInfo, t.teaShopInfo, t.teaTalkInfo, t.teaLeaveInfo };
            menu.onMove = i => info.text = infos[i]; menu.onChoose = Choose; menu.Show(new[] { t.teaRest, t.teaShop, t.teaTalk, t.teaLeave }, 0);
        }
        void Choose(int i)
        {
            if (i == 0) ui.onRest.Invoke(); else if (i == 1) ui.OpenShop(); else if (i == 2) { ui.CloseMenu(); ui.onTalk.Invoke(); } else { ui.CloseMenu(); ui.onLeave.Invoke(); }
        }
        void Update() { var k = Keyboard.current; if (k != null && Time.unscaledTime - openedAt > .1f && k.escapeKey.wasPressedThisFrame) { ui.CloseMenu(); ui.onLeave.Invoke(); } }
    }
}
