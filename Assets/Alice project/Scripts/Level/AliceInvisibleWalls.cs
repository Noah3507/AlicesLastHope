// 투명벽 묶음: 자식 BoxCollider 들이 실제 벽. 게임에서는 안 보이고, 에디터 씬 화면에서만 하늘색 선으로 보인다.
// 자식 벽은 하나씩 옮기거나 지우거나 복제해도 된다. 레이어는 Ignore Raycast(2) — 카메라가 벽에 걸려 당겨지지 않게.
using UnityEngine;

namespace AliceLevel
{
    public class AliceInvisibleWalls : MonoBehaviour
    {
        public bool showInEditor = true;
        public Color color = new Color(0.3f, 0.8f, 1f, 0.35f);

        void OnDrawGizmos()
        {
            if (!showInEditor) return;
            foreach (var b in GetComponentsInChildren<BoxCollider>())
            {
                Gizmos.matrix = b.transform.localToWorldMatrix;
                Gizmos.color = new Color(color.r, color.g, color.b, color.a * 0.35f); Gizmos.DrawCube(b.center, b.size);
                Gizmos.color = color; Gizmos.DrawWireCube(b.center, b.size);
            }
        }
    }
}
