// 거울: 실시간 평면 반사 (URP). 거울 유리 면을 기준으로 메인 카메라를 반사시킨 위치에서 한 번 더 그려서 비춤.
// 거울이 화면에 보일 때만 그림. 반사 카메라는 '반사된 위치 + 반사된 방향'의 보통 카메라라서
// 결과가 좌우만 뒤집혀 있고, 거울 셰이더(Alice/PlanarMirror)가 화면 좌표의 x 를 뒤집어 읽음.
using UnityEngine;
using UnityEngine.Rendering;

namespace AliceFX
{
    [RequireComponent(typeof(Renderer))]
    public class AlicePlanarMirror : MonoBehaviour
    {
        [Tooltip("거울 면의 바깥쪽(방 쪽) 방향, 이 오브젝트 로컬 기준")]
        public Vector3 localNormal = Vector3.left;
        [Tooltip("거울 면 위의 한 점, 로컬 기준")]
        public Vector3 localPoint = Vector3.zero;
        public int textureHeight = 720;
        public float clipOffset = 0.02f;
        public LayerMask cullingMask = ~0;
        [Tooltip("같은 반사 이미지를 같이 쓰는 렌더러 (예: 방 밖 물 면)")]
        public Renderer[] alsoApplyTo;
        [Tooltip("반사 화면에도 그림자를 그릴지 (끄면 가벼움)")]
        public bool renderShadows = true;
        [Tooltip("반사 화면은 일렁이거나 흐려서 디테일이 안 보임 → 그릴 때만 메쉬 LOD 를 이 배수만큼 거칠게 (1 = 그대로)")]
        public float lodScale = 1f;
        [Tooltip("반사를 그릴 때만 햇빛(Directional)을 끔. 방 안 반사에 햇빛이 필요 없을 때 그림자 없이 가볍게 그리기 위함")]
        public bool disableSunInReflection = false;
        [Tooltip("N 프레임마다 한 번만 반사를 새로 그림 (1 = 매 프레임)")]
        [Range(1, 4)] public int updateEveryNFrames = 1;
        [Tooltip("벽 등에 가려 실제로 안 보이면 그리지 않음 (카메라 → 거울 몇 지점으로 레이 검사)")]
        public bool occlusionCheck = false;
        [Tooltip("거울/수면이 화면에 실제로 보이는 영역만 반사로 그림 → 그 밖의 물체는 그리지 않고 해상도도 그만큼만 씀")]
        public bool cropToVisible = true;
        [Tooltip("보이는 영역 둘레에 더 그릴 여유 (화면 비율). 수면처럼 반사가 일렁이면 조금 크게")]
        [Range(0f, 0.1f)] public float cropMargin = 0.02f;
        [Tooltip("반사 카메라가 그리는 최대 거리 (0 = 메인 카메라와 같음). 하늘은 이 거리와 상관없이 보임")]
        public float maxDistance = 0f;
        [Tooltip("반사 속에서 이 크기(물체 크기 ÷ 거리)보다 작게 보이는 물체는 반사에서만 뺌 (0 = 끔). 일렁이는 수면 반사에선 작은 소품이 안 보여서 티가 안 남")]
        [Range(0f, 0.2f)] public float minScreenSize = 0f;

        Camera mirrorCam; RenderTexture rt; Renderer rend;
        Renderer[] all; float allTime = -100f;
        readonly System.Collections.Generic.List<Renderer> hidden = new System.Collections.Generic.List<Renderer>();

        void HideSmall(Vector3 eye)
        {
            hidden.Clear();
            if (minScreenSize <= 0f) return;
            if (all == null || Time.unscaledTime - allTime > 5f)
            {
                all = FindObjectsByType<Renderer>(FindObjectsSortMode.None); allTime = Time.unscaledTime;
            }
            float k2 = minScreenSize * minScreenSize;
            foreach (var r in all)
            {
                if (r == null || r == rend || r.forceRenderingOff || !r.enabled || !(r is MeshRenderer || r is SkinnedMeshRenderer)) continue;
                var b = r.bounds; float size2 = b.size.sqrMagnitude, d2 = (b.center - eye).sqrMagnitude;
                if (size2 < k2 * d2) { r.forceRenderingOff = true; hidden.Add(r); }
            }
            if (alsoApplyTo != null) foreach (var o in alsoApplyTo) if (o && hidden.Remove(o)) o.forceRenderingOff = false;
        }
        void ShowSmall() { foreach (var r in hidden) if (r) r.forceRenderingOff = false; hidden.Clear(); }
        static readonly int ReflTexId = Shader.PropertyToID("_ReflectionTex");
        static readonly int ReflRectId = Shader.PropertyToID("_ReflectionRect");
        MaterialPropertyBlock mpb;
        Vector4 reflRect = new Vector4(0, 0, 1, 1);
        static bool rendering;

        void OnEnable() { rend = GetComponent<Renderer>(); }

        void OnDisable()
        {
            if (mirrorCam) Destroy(mirrorCam.gameObject);
            if (rt) { rt.Release(); Destroy(rt); }
        }

        // isVisible 은 그림자/다른 반사 카메라에 걸려도 true 라서, 메인 카메라 화면 안에 있을 때만 그리도록 직접 확인
        static readonly Plane[] planes = new Plane[6];
        bool AnyVisible(Camera cam)
        {
            GeometryUtility.CalculateFrustumPlanes(cam, planes);
            if (rend.isVisible && GeometryUtility.TestPlanesAABB(planes, rend.bounds) && (!occlusionCheck || NotOccluded(cam))) return true;
            if (alsoApplyTo != null) foreach (var r in alsoApplyTo) if (r && r.isVisible && GeometryUtility.TestPlanesAABB(planes, r.bounds)) return true;
            return false;
        }

        static readonly RaycastHit[] hits = new RaycastHit[8];
        bool NotOccluded(Camera cam)
        {
            var b = rend.bounds; var c = cam.transform.position; var e = b.extents;
            for (int i = 0; i < 9; i++)
            {
                var p = b.center;
                if (i > 0) p += new Vector3((i & 1) == 0 ? -e.x : e.x, (i & 2) == 0 ? -e.y : e.y, (i & 4) == 0 ? -e.z : e.z) * 0.8f;
                var d = p - c; float len = d.magnitude; if (len < 0.01f) return true;
                d /= len;
                // 거울 표면 바로 앞(0.5m)까지만 검사 → 거울 자신/틀에 걸리지 않게. 투명벽(Ignore Raycast)·트리거는 무시
                if (!Physics.Raycast(c, d, Mathf.Max(0f, len - 0.5f), ~(1 << 2), QueryTriggerInteraction.Ignore)) return true;
            }
            return false;
        }

        void Bind(Renderer r)
        {
            if (mpb == null) mpb = new MaterialPropertyBlock();
            r.GetPropertyBlock(mpb, 0); mpb.SetTexture(ReflTexId, rt); mpb.SetVector(ReflRectId, reflRect); r.SetPropertyBlock(mpb, 0);
        }

        // 렌더러 상자(bounds)가 화면에 차지하는 영역 (뷰포트 0~1). 카메라 뒤로 넘어가는 모서리는 근평면에서 잘라서 계산
        static readonly Vector3[] corners = new Vector3[8];
        static void AddBounds(Camera cam, Bounds b, ref float x0, ref float y0, ref float x1, ref float y1)
        {
            var v = cam.worldToCameraMatrix; var P = cam.projectionMatrix; float zn = -cam.nearClipPlane;
            for (int i = 0; i < 8; i++)
                corners[i] = v.MultiplyPoint(new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z));
            for (int i = 0; i < 8; i++)
            {
                if (corners[i].z < zn) Proj(P, corners[i], ref x0, ref y0, ref x1, ref y1);
                for (int k = 0; k < 3; k++)
                {
                    int j = i ^ (1 << k); if (j < i) continue;
                    Vector3 a = corners[i], c = corners[j];
                    if ((a.z < zn) != (c.z < zn))
                    {
                        float t = (zn - a.z) / (c.z - a.z);
                        Proj(P, a + (c - a) * t, ref x0, ref y0, ref x1, ref y1);
                    }
                }
            }
        }
        static void Proj(Matrix4x4 P, Vector3 v, ref float x0, ref float y0, ref float x1, ref float y1)
        {
            var c = P * new Vector4(v.x, v.y, v.z, 1f); if (c.w <= 1e-5f) return;
            float x = c.x / c.w * 0.5f + 0.5f, y = c.y / c.w * 0.5f + 0.5f;
            x0 = Mathf.Min(x0, x); x1 = Mathf.Max(x1, x); y0 = Mathf.Min(y0, y); y1 = Mathf.Max(y1, y);
        }
        bool VisibleRect(Camera cam, out Rect r)
        {
            float x0 = 1e9f, y0 = 1e9f, x1 = -1e9f, y1 = -1e9f;
            if (rend.isVisible) AddBounds(cam, rend.bounds, ref x0, ref y0, ref x1, ref y1);
            if (alsoApplyTo != null) foreach (var o in alsoApplyTo) if (o && o.isVisible) AddBounds(cam, o.bounds, ref x0, ref y0, ref x1, ref y1);
            x0 = Mathf.Clamp01(x0 - cropMargin); y0 = Mathf.Clamp01(y0 - cropMargin); x1 = Mathf.Clamp01(x1 + cropMargin); y1 = Mathf.Clamp01(y1 + cropMargin);
            r = Rect.MinMaxRect(x0, y0, x1, y1);
            return x1 - x0 > 0.001f && y1 - y0 > 0.001f;
        }

        void LateUpdate()
        {
            var cam = Camera.main;
            if (cam == null || rendering || !AnyVisible(cam)) return;
            if (updateEveryNFrames > 1 && rt != null && (Time.frameCount % updateEveryNFrames) != 0) return;

            // 반사 이미지 안에서 그릴 영역 (반사 이미지는 좌우가 뒤집혀 있으므로 x 를 뒤집음)
            Rect vr = new Rect(0, 0, 1, 1);
            if (cropToVisible && !VisibleRect(cam, out vr)) return;
            float fullH = textureHeight, fullW = textureHeight * cam.aspect;
            float u0 = 1f - vr.xMax, v0 = vr.yMin, su = vr.width, sv = vr.height;
            int needW = Mathf.Max(16, Mathf.CeilToInt(fullW * su)), needH = Mathf.Max(16, Mathf.CeilToInt(fullH * sv));
            // 크기가 조금씩 바뀔 때마다 새로 만들지 않도록 여유(64px) 안이면 그대로 씀
            if (rt == null || rt.width < needW || rt.height < needH || rt.width > needW + 64 || rt.height > needH + 64)
            {
                if (rt) { rt.Release(); Destroy(rt); }
                int w = Mathf.Min(Mathf.CeilToInt(fullW), needW + 32), h = Mathf.Min(textureHeight, needH + 32);
                w = Mathf.Max(w, needW); h = Mathf.Max(h, needH);
                rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGBHalf) { name = "MirrorReflection", useMipMap = false };
                rt.Create();
            }
            // 실제 텍스처 크기에 맞춰 영역을 가운데 기준으로 넓힘 (화소 밀도 유지)
            float cu = u0 + su * 0.5f, cv = v0 + sv * 0.5f;
            su = rt.width / fullW; sv = rt.height / fullH; u0 = cu - su * 0.5f; v0 = cv - sv * 0.5f;
            reflRect = new Vector4(u0, v0, su, sv);
            Bind(rend);
            if (alsoApplyTo != null) foreach (var r in alsoApplyTo) if (r) Bind(r);
            if (mirrorCam == null)
            {
                var go = new GameObject("MirrorCamera") { hideFlags = HideFlags.HideAndDontSave };
                mirrorCam = go.AddComponent<Camera>(); mirrorCam.enabled = false;
            }

            Vector3 n = transform.TransformDirection(localNormal).normalized;
            Vector3 p = transform.TransformPoint(localPoint);
            Vector3 Reflect(Vector3 v) => v - 2f * Vector3.Dot(v, n) * n;
            Vector3 camPos = cam.transform.position;
            Vector3 rPos = camPos - 2f * Vector3.Dot(camPos - p, n) * n;

            mirrorCam.CopyFrom(cam);
            mirrorCam.enabled = false;
            mirrorCam.cullingMask = cullingMask;
            var acd = mirrorCam.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            if (acd == null) acd = mirrorCam.gameObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            acd.renderShadows = renderShadows; acd.renderPostProcessing = false; acd.requiresDepthTexture = false; acd.requiresColorTexture = false;
            mirrorCam.targetTexture = rt;
            mirrorCam.transform.SetPositionAndRotation(rPos, Quaternion.LookRotation(Reflect(cam.transform.forward), Reflect(cam.transform.up)));
            mirrorCam.ResetProjectionMatrix();
            mirrorCam.fieldOfView = cam.fieldOfView; mirrorCam.aspect = cam.aspect;
            if (maxDistance > 0f) mirrorCam.farClipPlane = Mathf.Min(cam.farClipPlane, maxDistance);
            // 거울 뒤쪽은 잘라냄 (비스듬한 근평면)
            Matrix4x4 w2c = mirrorCam.worldToCameraMatrix;
            Vector3 cp = w2c.MultiplyPoint(p + n * clipOffset);
            Vector3 cn = w2c.MultiplyVector(n).normalized;
            Matrix4x4 proj = mirrorCam.CalculateObliqueMatrix(new Vector4(cn.x, cn.y, cn.z, -Vector3.Dot(cp, cn)));
            // 보이는 영역만 화면 가득 그리도록 투영을 잘라냄 → 그 밖의 물체는 컬링되어 그리지 않음
            float a = 2f * u0 - 1f, b = 2f * (u0 + su) - 1f, c0 = 2f * v0 - 1f, d0 = 2f * (v0 + sv) - 1f;
            var crop = Matrix4x4.identity;
            crop.m00 = 2f / (b - a); crop.m03 = -(a + b) / (b - a);
            crop.m11 = 2f / (d0 - c0); crop.m13 = -(c0 + d0) / (d0 - c0);
            mirrorCam.projectionMatrix = crop * proj;

            var req = new RenderPipeline.StandardRequest { destination = rt };
            if (RenderPipeline.SupportsRenderRequest(mirrorCam, req))
            {
                float oldT = QualitySettings.meshLodThreshold, oldB = QualitySettings.lodBias;
                if (lodScale > 1f) { QualitySettings.meshLodThreshold = oldT * lodScale; QualitySettings.lodBias = oldB / lodScale; }
                Light sun = disableSunInReflection ? RenderSettings.sun : null; bool sunWas = sun && sun.enabled;
                if (sunWas) sun.enabled = false;
                rendering = true;
                HideSmall(rPos);
                try { RenderPipeline.SubmitRenderRequest(mirrorCam, req); }
                finally { ShowSmall(); rendering = false; }
                if (sunWas) sun.enabled = true;
                QualitySettings.meshLodThreshold = oldT; QualitySettings.lodBias = oldB;
            }
        }
    }
}
