using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace AlicesLastHope.Combat
{
    /// <summary>
    /// 휘두른 자리를 따라 남는 띠 하나. 매 프레임 넣은 두 점(안쪽, 바깥쪽)을 부드러운 곡선으로 잇고, 오래된 쪽부터 흐려지게 그린다.
    /// 게임 시간을 쓰므로 맞는 순간의 멈춤과 슬로우모션에서는 띠도 함께 멈추거나 느려진다.
    /// </summary>
    public sealed class TrailRibbon
    {
        const int Steps = 5;
        const float MinMove = 0.012f, MinInterval = 1f / 150f;

        struct Sample
        {
            public Vector3 inner, outer;
            public float time, strength, distance;
            public int swing;
        }

        readonly List<Sample> samples = new();
        readonly List<Vector3> vertices = new();
        readonly List<Color> colors = new();
        readonly List<Vector2> uvs = new();
        readonly List<int> triangles = new();
        readonly string name;
        GameObject view;
        Mesh mesh;
        MeshRenderer renderer;
        int swing;

        /// <summary>사라지는 데 걸리는 시간 s(게임 시간).</summary>
        public float Life = 0.2f;
        /// <summary>0보다 크면 두 점 대신 카메라를 향한 이 폭(m)의 띠로 그린다.</summary>
        public float Width;
        public Color Color = Color.white;

        public TrailRibbon(string name) => this.name = name;

        /// <summary>새 휘두르기를 시작한다. 앞 휘두르기의 띠와 이어지지 않는다.</summary>
        public void BeginSwing() => swing++;

        public void Clear()
        {
            samples.Clear();
            if (view != null) view.SetActive(false);
        }

        public void Destroy()
        {
            samples.Clear();
            if (view != null) Object.Destroy(view);
            if (mesh != null) Object.Destroy(mesh);
        }

        public void Add(Vector3 inner, Vector3 outer, float strength)
        {
            float now = Time.time, distance = 0f;
            if (samples.Count > 0 && samples[^1].swing == swing)
            {
                var last = samples[^1];
                float moved = Vector3.Distance(last.outer, outer);
                if (moved < MinMove || now - last.time < MinInterval) return;
                distance = last.distance + moved;
            }
            samples.Add(new Sample { inner = inner, outer = outer, time = now, strength = strength, distance = distance, swing = swing });
        }

        /// <summary>띠를 다시 만든다. LateUpdate에서 점을 넣은 뒤 한 번 부른다.</summary>
        public void Draw(Material material, Camera camera)
        {
            float now = Time.time;
            int old = 0;
            while (old < samples.Count && now - samples[old].time >= Life) old++;
            // 곡선 계산에 쓰는 이웃 점 하나는 남긴다.
            if (old > 1) samples.RemoveRange(0, old - 1);

            vertices.Clear();
            colors.Clear();
            uvs.Clear();
            triangles.Clear();
            if (material != null && (Width <= 0f || camera != null))
                for (int i = 0; i + 1 < samples.Count; i++) AddPiece(i, now, camera);

            bool any = triangles.Count > 0;
            if (view == null)
            {
                if (!any) return;
                Create();
            }
            if (view.activeSelf != any) view.SetActive(any);
            if (!any) return;
            renderer.sharedMaterial = material;
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
        }

        void Create()
        {
            mesh = new Mesh { name = name };
            mesh.MarkDynamic();
            view = new GameObject(name);
            view.AddComponent<MeshFilter>().sharedMesh = mesh;
            renderer = view.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        void AddPiece(int i, float now, Camera camera)
        {
            Sample b = samples[i], c = samples[i + 1];
            if (b.swing != c.swing) return;
            Sample a = i > 0 && samples[i - 1].swing == b.swing ? samples[i - 1] : b;
            Sample d = i + 2 < samples.Count && samples[i + 2].swing == b.swing ? samples[i + 2] : c;
            for (int s = 0; s <= Steps; s++)
            {
                float t = s / (float)Steps;
                Vector3 inner, outer = Curve(a.outer, b.outer, c.outer, d.outer, t);
                if (Width > 0f)
                {
                    Vector3 along = Curve(a.outer, b.outer, c.outer, d.outer, Mathf.Min(1f, t + 0.05f)) - Curve(a.outer, b.outer, c.outer, d.outer, Mathf.Max(0f, t - 0.05f));
                    Vector3 side = Vector3.Cross(along, camera.transform.position - outer).normalized * (Width * 0.5f);
                    inner = outer - side;
                    outer += side;
                }
                else inner = Curve(a.inner, b.inner, c.inner, d.inner, t);

                float age = Mathf.Clamp01((now - Mathf.Lerp(b.time, c.time, t)) / Life);
                // 오래된 쪽은 바깥쪽 끝(폭이 정해진 띠는 가운데)으로 좁아지며 사라진다.
                float narrow = 0.75f * age;
                Vector3 to = Width > 0f ? (inner + outer) * 0.5f : outer;
                inner = Vector3.Lerp(inner, to, narrow);
                outer = Vector3.Lerp(outer, to, narrow);
                var color = Color.linear; // 메시 꼭짓점 색은 자동으로 선형 공간으로 바뀌지 않는다
                color.a = Color.a * Mathf.Lerp(b.strength, c.strength, t) * Fade(age);

                int v = vertices.Count;
                vertices.Add(inner);
                vertices.Add(outer);
                colors.Add(color);
                colors.Add(color);
                float u = Mathf.Lerp(b.distance, c.distance, t);
                uvs.Add(new Vector2(u, 0f));
                uvs.Add(new Vector2(u, 1f));
                if (s == Steps) continue;
                triangles.Add(v);
                triangles.Add(v + 1);
                triangles.Add(v + 2);
                triangles.Add(v + 2);
                triangles.Add(v + 1);
                triangles.Add(v + 3);
            }
        }

        /// <summary>나이(0~1)에 따른 진하기. 1에서 부드럽게 0이 된다.</summary>
        public static float Fade(float age) => (1f - age) * (1f - age) * (1f + 2f * age);

        /// <summary>네 점 중 가운데 두 점(b, c) 사이를 지나는 부드러운 곡선.</summary>
        static Vector3 Curve(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t) =>
            0.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * (t * t) + (3f * b - a - 3f * c + d) * (t * t * t));

        /// <summary>그리는 구간 [start, end] 안에서의 세기. 양 끝 ramp초 동안 서서히 나타나고 사라진다. 구간 밖은 0.</summary>
        public static float Strength(float time, float start, float end, float ramp) =>
            time < start || time > end ? 0f : Mathf.Clamp01(Mathf.Min(time - start, end - time) / ramp + 0.05f);
    }
}
