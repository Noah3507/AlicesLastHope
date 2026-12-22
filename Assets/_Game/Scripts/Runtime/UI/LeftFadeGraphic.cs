using UnityEngine;
using UnityEngine.UI;

namespace AlicesLastHope.UI
{
    /// <summary>왼쪽은 고른 색이고 solidWidth부터 오른쪽 끝까지 불투명도가 0으로 줄어드는 사각형(인벤토리 왼쪽 DIM). 텍스처가 필요 없다.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LeftFadeGraphic : MaskableGraphic
    {
        [Tooltip("불투명도가 줄기 시작하는 x(왼쪽 끝 기준 px).")]
        [SerializeField, Min(0f)] float solidWidth = 660f;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var r = GetPixelAdjustedRect();
            float mid = Mathf.Min(r.xMin + solidWidth, r.xMax);
            Color32 full = color, clear = new Color(color.r, color.g, color.b, 0f);
            Add(vh, r.xMin, r.yMin, r.yMax, full);
            Add(vh, mid, r.yMin, r.yMax, full);
            Add(vh, r.xMax, r.yMin, r.yMax, clear);
            for (int i = 0; i < 4; i += 2)
            {
                vh.AddTriangle(i, i + 1, i + 3);
                vh.AddTriangle(i, i + 3, i + 2);
            }
        }

        static void Add(VertexHelper vh, float x, float bottom, float top, Color32 c)
        {
            vh.AddVert(new Vector3(x, bottom), c, Vector2.zero);
            vh.AddVert(new Vector3(x, top), c, Vector2.zero);
        }
    }
}
