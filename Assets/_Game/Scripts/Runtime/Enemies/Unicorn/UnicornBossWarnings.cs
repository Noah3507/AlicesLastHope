using AliceProto;
using UnityEngine;
using UnityEngine.Rendering;

namespace AlicesLastHope.Enemies
{
    /// <summary>
    /// 막을 수 없는 보스 공격의 빨간 바닥 예고(Step 21-1): 특수 돌진의 직선, 그로기 뒤 기상 회전의 원. 뿔찌르기·앞발·뒷발에는 쓰지 않는다.
    /// 매 프레임 보스의 현재 상태만 보고 그리므로 패턴이 중간에 끊기거나 보스가 꺼져도 표시가 남지 않는다.
    /// 앨리스의 중심이 표시 밖이면 맞지 않는다(폭과 반지름을 실제 판정에서 읽는다).
    /// </summary>
    [DefaultExecutionOrder(210)] // 보스 이동(50)과 효과(200) 뒤
    [DisallowMultipleComponent]
    public sealed class UnicornBossWarnings : MonoBehaviour
    {
        const float BorderWidth = 0.14f, FillAlpha = 0.55f;
        const int CircleSegments = 64;
        static readonly int ColorId = Shader.PropertyToID("_Color");

        [SerializeField] UnicornBoss boss;
        [SerializeField] Material material;
        [Tooltip("조준 중(아직 앨리스를 따라감)과 기상 회전 예고.")]
        [SerializeField] Color aiming = new(1f, 0.16f, 0.12f, 0.5f);
        [Tooltip("방향이 고정된 뒤와 회전 중.")]
        [SerializeField] Color locked = new(1f, 0.02f, 0.02f, 0.95f);
        [Tooltip("바닥에서 띄우는 높이 m.")]
        [SerializeField, Min(0f)] float lift = 0.015f;

        MeshRenderer strip, circle;
        MaterialPropertyBlock block;

        public bool StripVisible => strip != null && strip.enabled;
        public bool CircleVisible => circle != null && circle.enabled;
        public bool Emphasized { get; private set; }
        /// <summary>직선 표시의 시작점, 방향, 길이, 폭의 절반.</summary>
        public (Vector3 start, Vector3 direction, float length, float halfWidth) Strip { get; private set; }

        public void Configure(UnicornBoss b, Material m)
        {
            boss = b;
            material = m;
        }

        void OnDisable()
        {
            if (strip != null) strip.enabled = false;
            if (circle != null) circle.enabled = false;
            Emphasized = false;
        }

        void OnDestroy()
        {
            foreach (var r in new[] { strip, circle })
            {
                if (r == null) continue;
                Destroy(r.GetComponent<MeshFilter>().sharedMesh);
                Destroy(r.gameObject);
            }
        }

        void LateUpdate()
        {
            bool dash = boss.Fighting && boss.dashAiming, wake = boss.Fighting && boss.wakeWarning;
            if (strip == null)
            {
                if (!dash && !wake) return;
                strip = NewRenderer("Warning_Dash", StripMesh(boss.DashHalfWidth));
                circle = NewRenderer("Warning_WakeSpin", CircleMesh(boss.WakeRadius));
            }
            strip.enabled = dash;
            circle.enabled = wake;
            Emphasized = dash ? boss.dashLocked : wake && boss.wakeSpinning;
            Vector3 at = boss.transform.position;
            at.y = boss.FloorY + lift;
            if (dash)
            {
                Vector3 dir = boss.transform.forward;
                dir.y = 0f;
                dir.Normalize();
                float length = boss.WallDistance;
                Strip = (at, dir, length, boss.DashHalfWidth);
                strip.transform.SetPositionAndRotation(at, Quaternion.LookRotation(dir));
                strip.transform.localScale = new Vector3(1f, 1f, length);
                Paint(strip);
            }
            if (wake)
            {
                circle.transform.position = at;
                Paint(circle);
            }
        }

        void Paint(Renderer r)
        {
            block ??= new MaterialPropertyBlock();
            block.SetColor(ColorId, Emphasized ? locked : aiming);
            r.SetPropertyBlock(block);
        }

        /// <summary>보스와 함께 기울거나 돌지 않게 씬에 따로 둔다.</summary>
        MeshRenderer NewRenderer(string label, Mesh mesh)
        {
            var go = new GameObject(label, typeof(MeshFilter), typeof(MeshRenderer));
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, gameObject.scene);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.enabled = false;
            return r;
        }

        /// <summary>길이 1(z)의 띠. 양옆 가장자리를 진하게 해서 맞지 않는 자리가 또렷하다.</summary>
        static Mesh StripMesh(float half)
        {
            float inner = half - BorderWidth;
            float[] x = { -half, -inner, -inner, inner, inner, half };
            var v = new Vector3[12];
            var c = new Color[12];
            var t = new int[18];
            for (int i = 0; i < 6; i++)
            {
                v[i * 2] = new Vector3(x[i], 0f, 0f);
                v[i * 2 + 1] = new Vector3(x[i], 0f, 1f);
                c[i * 2] = c[i * 2 + 1] = new Color(1f, 1f, 1f, i is 2 or 3 ? FillAlpha : 1f);
            }
            for (int q = 0; q < 3; q++) Quad(t, q * 6, q * 4, q * 4 + 1, q * 4 + 2, q * 4 + 3);
            return NewMesh("DashStrip", v, c, t);
        }

        static Mesh CircleMesh(float radius)
        {
            const int n = CircleSegments;
            var v = new Vector3[1 + n * 3];
            var c = new Color[v.Length];
            var t = new int[n * 9];
            c[0] = new Color(1f, 1f, 1f, FillAlpha);
            for (int i = 0; i < n; i++)
            {
                float a = i * 2f * Mathf.PI / n;
                var d = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                v[1 + i] = v[1 + n + i] = d * (radius - BorderWidth);
                v[1 + 2 * n + i] = d * radius;
                c[1 + i] = c[0];
                c[1 + n + i] = c[1 + 2 * n + i] = Color.white;
                int j = (i + 1) % n;
                t[i * 9] = 0;
                t[i * 9 + 1] = 1 + i;
                t[i * 9 + 2] = 1 + j;
                Quad(t, i * 9 + 3, 1 + n + i, 1 + 2 * n + i, 1 + n + j, 1 + 2 * n + j);
            }
            return NewMesh("WakeCircle", v, c, t);
        }

        static void Quad(int[] t, int at, int a, int b, int c, int d)
        {
            t[at] = a;
            t[at + 1] = b;
            t[at + 2] = c;
            t[at + 3] = c;
            t[at + 4] = b;
            t[at + 5] = d;
        }

        static Mesh NewMesh(string label, Vector3[] v, Color[] c, int[] t)
        {
            var m = new Mesh { name = label, vertices = v, colors = c, triangles = t };
            m.RecalculateBounds();
            return m;
        }
    }
}
