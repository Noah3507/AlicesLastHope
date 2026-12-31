// 1장 보스 흔들말(유니) — 보이는 것과 들리는 것만 담당 (Claude 작성)
// 도는 바퀴, 바퀴 자국, 속도 리본, 잔상, 먼지, 불꽃, 벽 충돌, 콧김, 어지러운 별, 화면 흔들림, 소리.
// 판정과 순서는 UnicornBoss.cs 에 있다.
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace AliceProto
{
    [DefaultExecutionOrder(200)]
    public class UnicornBossFX : MonoBehaviour
    {
        [Header("바퀴")]
        public Mesh wheelMesh; public Material wheelWood, wheelMetal;
        [Tooltip("화면에서 헛도는 것처럼 보이지 않게 막는 최대 회전 속도 (도/초)")] public float maxSpin = 2400f;
        [Header("재질·메시")]
        public Material trailMat, dustGrain, dustHaze, sparkMat, ghostMat, starMat, chipMat; public Mesh starMesh, chipMesh, glintMesh;
        [Header("소리 (임시 효과음)")]
        public AudioClip sfxSnort, sfxScrape, sfxSwing, sfxDash, sfxWheel, sfxCrash, sfxSkid, sfxHit, sfxNeigh, sfxGlint;
        [Tooltip("끄면 보스 효과음이 전부 안 남")] public bool soundOn = false; public float volume = 0.8f;
        [Header("화면 흔들림")] [Tooltip("벽 충돌·피격 때 Main Camera 를 흔듦. 카메라 코드와 부딪히면 끄세요")] public bool shakeCamera = true;

        [System.NonSerialized] public Transform[] wheels = new Transform[4]; [System.NonSerialized] public Transform[] hooves = new Transform[4];
        [System.NonSerialized] public Transform head, hornBase, hornTip;
        /// <summary>제자리에서 바퀴를 헛돌림 (0~1)</summary>
        [System.NonSerialized] public float burnout;
        Transform model; SkinnedMeshRenderer smr; float S = 1f, floorY; Vector3[] lastHoof = new Vector3[4]; float[] spin = new float[4]; Vector3 lastPos;
        TrailRenderer[] marks = new TrailRenderer[4]; readonly List<TrailRenderer> ribbons = new List<TrailRenderer>(); ParticleSystem grain, haze, sparks, chips, breath; AudioSource one, loop; Transform starRoot; float starK, starWant;
        float shakeT, shakeLen, shakeAmp; bool glide, fast; Mesh ghostMesh; Vector3 lastGhost;

        // 1.65배 모델 기준 좌표 (왼뒤, 오른뒤, 왼앞, 오른앞)
        static readonly string[] HoofNames = { "h_hoof.L", "h_hoof.R", "f_hoof.L", "f_hoof.R" };
        static readonly Vector3[] WheelAt = { new Vector3(-0.1290f, 0.1015f, -0.4960f), new Vector3(0.1300f, 0.1015f, -0.4735f), new Vector3(-0.1266f, 0.1015f, 0.4310f), new Vector3(0.1269f, 0.1015f, 0.4495f) };
        const float WheelR = 0.1015f;

        /// <summary>모델은 바인드 후 첫 자세(제자리 서기)일 때 부른다</summary>
        public void Init(Transform model, float scale, float floor)
        {
            this.model = model; S = scale; floorY = floor; smr = model.GetComponentInChildren<SkinnedMeshRenderer>(true); smr.updateWhenOffscreen = true;
            var map = new Dictionary<string, Transform>(); foreach (var t in model.GetComponentsInChildren<Transform>(true)) if (!map.ContainsKey(t.name)) map[t.name] = t;
            head = map["head"]; float k = model.localScale.x / 1.65f;     // 모델 배율이 어떻든 같은 자리에
            System.Func<Vector3, Vector3> W = p => model.position + model.rotation * (p * k);
            for (int i = 0; i < 4; i++)
            {
                hooves[i] = map[HoofNames[i]]; var axle = new GameObject("Axle" + i).transform; axle.position = W(WheelAt[i]); axle.rotation = model.rotation; axle.SetParent(hooves[i], true);
                var w = new GameObject("Wheel" + i, typeof(MeshFilter), typeof(MeshRenderer)).transform; w.SetParent(axle, false); w.localPosition = Vector3.zero; w.localRotation = Quaternion.identity;
                var ls = axle.lossyScale; w.localScale = new Vector3(k / ls.x, k / ls.y, k / ls.z); w.GetComponent<MeshFilter>().sharedMesh = wheelMesh; w.GetComponent<MeshRenderer>().sharedMaterials = new[] { wheelWood, wheelMetal }; wheels[i] = w; lastHoof[i] = axle.position; spin[i] = i * 37f;
                var m = NewTrail("바퀴자국" + i, 2.6f, 0.17f * S, new Color(0.16f, 0.11f, 0.08f, 0.55f)); m.alignment = LineAlignment.TransformZ; m.endWidth = m.startWidth; m.minVertexDistance = 0.35f; marks[i] = m;
            }
            hornBase = Pt("HornBase", W(new Vector3(0f, 1.455f, 0.525f)), head); hornTip = Pt("HornTip", W(new Vector3(0f, 1.655f, 0.668f)), head);
            // 갈기 색 리본: 돌진할 때 뒤로 길게 남음
            Color[] c = { new Color(1f, 0.62f, 0.74f), new Color(0.99f, 0.88f, 0.55f), new Color(0.62f, 0.93f, 0.80f), new Color(0.60f, 0.76f, 1f), new Color(0.80f, 0.66f, 1f), new Color(1f, 0.93f, 0.75f), new Color(1f, 0.93f, 0.75f) };
            Vector3[] at = { new Vector3(-0.10f, 1.12f, 0.05f), new Vector3(0.09f, 1.02f, 0.02f), new Vector3(-0.05f, 0.92f, -0.42f), new Vector3(0.06f, 0.82f, -0.46f), new Vector3(0f, 0.72f, -0.5f), new Vector3(-0.13f, 0.10f, -0.45f), new Vector3(0.13f, 0.10f, -0.45f) };
            for (int i = 0; i < c.Length; i++) { var r = NewTrail("속도리본" + i, i < 5 ? 0.22f : 0.13f, (i < 5 ? 0.085f : 0.045f) * S, new Color(c[i].r, c[i].g, c[i].b, i < 5 ? 0.62f : 0.9f)); r.transform.SetParent(transform, false); r.transform.localPosition = at[i] * S; r.widthCurve = new AnimationCurve(new Keyframe(0f, 0.12f), new Keyframe(0.10f, 1f), new Keyframe(0.45f, 0.8f), new Keyframe(1f, 0.05f)); r.widthMultiplier = r.startWidth > 0f ? (i < 5 ? 0.085f : 0.045f) * S : 0.1f; var rg = r.colorGradient; rg.alphaKeys = new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(i < 5 ? 0.6f : 0.85f, 0.12f), new GradientAlphaKey(0.35f, 0.5f), new GradientAlphaKey(0f, 1f) }; r.colorGradient = rg; ribbons.Add(r); }

            grain = NewPS("FX_흙알갱이", dustGrain, 1500); Set(grain, 0.5f, 1.1f, 0.02f, 0.06f, 0.9f, new Color(0.72f, 0.62f, 0.48f, 1f));
            haze = NewPS("FX_흙먼지", dustHaze, 500); Set(haze, 0.9f, 1.9f, 0.7f, 1.7f, -0.015f, new Color(0.80f, 0.72f, 0.60f, 0.34f)); Grow(haze); var lv = haze.limitVelocityOverLifetime; lv.enabled = true; lv.dampen = 0.12f; lv.limit = 0.6f;
            sparks = NewPS("FX_불꽃", sparkMat, 600); Set(sparks, 0.18f, 0.45f, 0.025f, 0.05f, 1.4f, new Color(1f, 0.78f, 0.35f, 1f)); var sr = sparks.GetComponent<ParticleSystemRenderer>(); sr.renderMode = ParticleSystemRenderMode.Stretch; sr.velocityScale = 0.05f; sr.lengthScale = 1.5f;
            breath = NewPS("FX_콧김", dustHaze, 120); Set(breath, 0.35f, 0.7f, 0.10f, 0.22f, -0.02f, new Color(1f, 1f, 1f, 0.42f)); Grow(breath); var lb = breath.limitVelocityOverLifetime; lb.enabled = true; lb.dampen = 0.16f; lb.limit = 0.3f;
            chips = NewPS("FX_돌조각", chipMat, 160); Set(chips, 0.9f, 1.6f, 0.06f, 0.20f, 2f, Color.white); var cr = chips.GetComponent<ParticleSystemRenderer>(); cr.renderMode = ParticleSystemRenderMode.Mesh; cr.mesh = chipMesh; cr.alignment = ParticleSystemRenderSpace.World; var ro = chips.rotationOverLifetime; ro.enabled = true; ro.separateAxes = true; ro.x = ro.y = ro.z = new ParticleSystem.MinMaxCurve(-6f, 6f); var cm = chips.main; cm.startRotation3D = true; cm.startRotationX = cm.startRotationY = cm.startRotationZ = new ParticleSystem.MinMaxCurve(0f, 6.28f);
            starRoot = new GameObject("어지러운별").transform; starRoot.SetParent(transform, false);
            for (int i = 0; i < 5; i++) { var g = new GameObject("별" + i, typeof(MeshFilter), typeof(MeshRenderer)); g.transform.SetParent(starRoot, false); g.GetComponent<MeshFilter>().sharedMesh = starMesh; g.GetComponent<MeshRenderer>().sharedMaterial = starMat; } starRoot.gameObject.SetActive(false);
            one = gameObject.AddComponent<AudioSource>(); one.spatialBlend = 0.6f; one.minDistance = 12f; one.maxDistance = 140f; one.rolloffMode = AudioRolloffMode.Linear; one.playOnAwake = false;
            loop = gameObject.AddComponent<AudioSource>(); loop.spatialBlend = 0.8f; loop.minDistance = 10f; loop.maxDistance = 120f; loop.rolloffMode = AudioRolloffMode.Linear; loop.loop = true; loop.volume = 0f; loop.clip = sfxWheel; loop.dopplerLevel = 0.6f; if (sfxWheel && soundOn) loop.Play();
            lastPos = transform.position;
        }
        static Transform Pt(string n, Vector3 w, Transform p) { var t = new GameObject(n).transform; t.position = w; t.SetParent(p, true); return t; }

        TrailRenderer NewTrail(string n, float time, float width, Color c)
        {
            var g = new GameObject(n); g.transform.SetParent(transform, false); var t = g.AddComponent<TrailRenderer>(); t.sharedMaterial = trailMat; t.time = time; t.startWidth = width; t.minVertexDistance = 0.4f; t.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; t.receiveShadows = false; t.emitting = false;
            var gr = new Gradient(); gr.SetKeys(new[] { new GradientColorKey(c, 0f), new GradientColorKey(c, 1f) }, new[] { new GradientAlphaKey(c.a, 0f), new GradientAlphaKey(c.a * 0.6f, 0.5f), new GradientAlphaKey(0f, 1f) }); t.colorGradient = gr; return t;
        }
        ParticleSystem NewPS(string n, Material m, int max)
        {
            var g = new GameObject(n); g.transform.SetParent(transform, false); var ps = g.AddComponent<ParticleSystem>(); ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); var mn = ps.main; mn.playOnAwake = false; mn.maxParticles = max; mn.simulationSpace = ParticleSystemSimulationSpace.World; mn.scalingMode = ParticleSystemScalingMode.Local; mn.loop = true;
            var em = ps.emission; em.enabled = false; var sh = ps.shape; sh.enabled = false; var r = g.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = m; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var c = ps.colorOverLifetime; c.enabled = true; var gr = new Gradient(); gr.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.08f), new GradientAlphaKey(0.7f, 0.5f), new GradientAlphaKey(0f, 1f) }); c.color = gr; return ps;
        }
        static void Set(ParticleSystem ps, float l0, float l1, float s0, float s1, float grav, Color c) { var m = ps.main; m.startLifetime = new ParticleSystem.MinMaxCurve(l0, l1); m.startSize = new ParticleSystem.MinMaxCurve(s0, s1); m.gravityModifier = grav; m.startColor = c; m.startRotation = new ParticleSystem.MinMaxCurve(0f, 6.28f); }
        static void Grow(ParticleSystem ps) { var s = ps.sizeOverLifetime; s.enabled = true; s.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.35f), new Keyframe(0.25f, 0.8f), new Keyframe(1f, 1.35f))); }
        static void Emit(ParticleSystem ps, int n, Vector3 p, Vector3 dir, float speed, float spread, float box)
        {
            for (int i = 0; i < n; i++) { var e = new ParticleSystem.EmitParams(); e.position = p + new Vector3(Random.Range(-box, box), Random.Range(0f, box * 0.5f), Random.Range(-box, box)); e.velocity = (dir.normalized + Random.insideUnitSphere * spread) * speed * Random.Range(0.35f, 1f); e.applyShapeToPosition = false; ps.Emit(e, 1); }
        }

        // ---------------------------------------------------------------- 보스가 부르는 것
        /// <summary>바퀴로 미끄러지는 중인지. fast = 순간 돌진(리본·잔상)</summary>
        public void Glide(bool on, bool fast)
        {
            glide = on; this.fast = on && fast; foreach (var m in marks) m.emitting = on; foreach (var r in ribbons) { if (this.fast && !r.emitting) r.Clear(); r.emitting = this.fast; }
            if (this.fast) { if (ghostMesh == null) ghostMesh = new Mesh(); smr.BakeMesh(ghostMesh, true); lastGhost = transform.position; }
        }
        public void Dust(Vector3 p, Vector3 dir, float k) { p.y = floorY + 0.05f; Emit(haze, Mathf.CeilToInt(7 * k), p, dir + Vector3.up * 0.35f, 3.2f * Mathf.Sqrt(k), 0.45f, 0.3f * k); Emit(grain, Mathf.CeilToInt(34 * k), p, dir + Vector3.up * 0.7f, 5f * Mathf.Sqrt(k), 0.5f, 0.2f * k); }
        public void Ring(float r, float k) { for (int i = 0; i < 20; i++) { float a = i * 18f * Mathf.Deg2Rad; var d = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)); Emit(haze, Mathf.CeilToInt(k), transform.position + d * r + Vector3.up * 0.08f, d + Vector3.up * 0.2f, 2.8f, 0.3f, 0.15f); Emit(grain, Mathf.CeilToInt(5 * k), transform.position + d * r + Vector3.up * 0.05f, d + Vector3.up * 0.6f, 4f, 0.4f, 0.1f); } }
        public void Sparks(int wheel, int n, Vector3 dir) { var p = wheels[wheel].position; p.y = floorY + 0.04f; Emit(sparks, n, p, dir + Vector3.up * 0.5f, 7f, 0.45f, 0.05f); }
        public void Scrape(int hoof) { Vector3 p = wheels[hoof].position; Dust(p, -transform.forward, 1.3f); Sparks(hoof, 14, -transform.forward); Play(sfxScrape, 0.8f, Random.Range(0.92f, 1.08f)); }
        public void Snort() { Play(sfxSnort, 1f, Random.Range(0.94f, 1.05f)); StartCoroutine(SnortCo()); }
        IEnumerator SnortCo()
        {
            for (int burst = 0; burst < 2; burst++)
            {
                for (float t = 0; t < 0.13f; t += Time.deltaTime) { for (int s = -1; s <= 1; s += 2) { Vector3 p = head.position + model.rotation * new Vector3(s * 0.045f, 0f, 0f) * S + NoseDir() * 0.30f * S; Emit(breath, 2, p, NoseDir() + model.right * s * 0.45f, 4.6f, 0.16f, 0.02f); } yield return null; }
                yield return new WaitForSeconds(0.07f);
            }
        }
        /// <summary>코끝 방향 (뿔과 직각으로 앞아래)</summary>
        Vector3 NoseDir() { Vector3 horn = (hornTip.position - hornBase.position).normalized; return (Quaternion.AngleAxis(82f, model.right) * horn).normalized; }
        public void WallImpact(Vector3 p, Vector3 inward)
        {
            Emit(chips, 38, p + inward * 0.2f, inward + Vector3.up * 0.7f, 9f, 0.7f, 0.5f); Emit(haze, 26, p, inward + Vector3.up * 0.4f, 5f, 0.8f, 0.8f); Emit(grain, 160, p, inward + Vector3.up * 0.8f, 8f, 0.8f, 0.6f); Emit(sparks, 40, p + inward * 0.1f, inward, 11f, 0.9f, 0.1f);
            Dust(transform.position, inward, 2.2f); Shake(0.34f, 0.45f); Play(sfxCrash, 1f, Random.Range(0.94f, 1.04f));
        }
        /// <summary>돌진 직전 뿔끝이 번쩍 (멀리서도 보이는 예고)</summary>
        public void Glint() { Play(sfxGlint, 0.9f); StartCoroutine(GlintCo()); }
        IEnumerator GlintCo()
        {
            var g = new GameObject("뿔번쩍", typeof(MeshFilter), typeof(MeshRenderer)); loose.Add(g); g.GetComponent<MeshFilter>().sharedMesh = glintMesh; var r = g.GetComponent<MeshRenderer>(); r.sharedMaterial = trailMat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; var mb = new MaterialPropertyBlock();
            for (float t = 0f; t < 0.3f; t += Time.deltaTime) { var cam = Camera.main; if (cam) { Vector3 to = cam.transform.position - hornTip.position; g.transform.position = hornTip.position + to.normalized * 0.4f; g.transform.rotation = Quaternion.LookRotation(-to) * Quaternion.Euler(0f, 0f, 20f + t * 160f); float k = Mathf.Sin(Mathf.Clamp01(t / 0.3f) * Mathf.PI); g.transform.localScale = Vector3.one * k * (0.55f * S + to.magnitude * 0.035f); mb.SetColor("_Color", new Color(1f, 1f, 1f, k)); r.SetPropertyBlock(mb); } yield return null; } Destroy(g);
        }
        public void Stars(bool on) { starWant = on ? 1f : 0f; if (on) starRoot.gameObject.SetActive(true); }
        public void Shake(float amp, float len) { if (!shakeCamera) return; if (shakeT > 0f && shakeAmp * (shakeT / shakeLen) > amp) return; shakeAmp = amp; shakeLen = len; shakeT = len; }
        public void Play(AudioClip c, float v = 1f, float pitch = 1f) { if (!soundOn || !c || !one) return; one.pitch = pitch; one.PlayOneShot(c, v * volume); }
        public void StopAll() { Glide(false, false); burnout = 0f; Stars(false); }

        IEnumerator GhostCo(Vector3 p, Quaternion q, int idx)
        {
            var g = new GameObject("잔상", typeof(MeshFilter), typeof(MeshRenderer)); loose.Add(g); g.transform.SetPositionAndRotation(p, q); g.transform.localScale = smr.transform.lossyScale; g.GetComponent<MeshFilter>().sharedMesh = ghostMesh; var r = g.GetComponent<MeshRenderer>(); r.sharedMaterial = ghostMat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var mb = new MaterialPropertyBlock(); Color c = Color.HSVToRGB((idx * 0.17f) % 1f, 0.35f, 1f); float t = 0f; while (t < 0.24f) { t += Time.deltaTime; c.a = 0.42f * (1f - t / 0.24f); mb.SetColor("_BaseColor", c); r.SetPropertyBlock(mb); yield return null; } Destroy(g);
        }
        int ghostN;
        // Step 21: 싸움을 중간에 되감거나 보스를 끄면 코루틴이 멈춰 남는 잔상·뿔 번쩍임을 지움
        readonly List<GameObject> loose = new List<GameObject>();
        public void ClearLoose() { foreach (var g in loose) if (g != null) Destroy(g); loose.Clear(); }

        // 지난 프레임에 흔든 만큼 되돌림: 카메라가 스스로 자리를 다시 잡지 않는 경우에도 흔들림이 쌓이지 않음
        Transform shaken; Vector3 keepP, setP; Quaternion keepR, setR;
        void Update() { Unshake(); }
        void OnDisable() { Unshake(); ClearLoose(); }
        void Unshake() { if (shaken == null) return; if ((shaken.position - setP).sqrMagnitude < 1e-8f && Quaternion.Angle(shaken.rotation, setR) < 0.01f) shaken.SetPositionAndRotation(keepP, keepR); shaken = null; }

        void LateUpdate()
        {
            if (model == null) return; float dt = Mathf.Max(Time.deltaTime, 1e-5f); float vel = (transform.position - lastPos).magnitude / dt;
            // 바퀴: 실제로 굴러간 거리만큼 돎 (제자리 회전이면 좌우가 반대로 돎)
            float R = WheelR * S;
            for (int i = 0; i < 4; i++)
            {
                Vector3 p = wheels[i].position; float d = Vector3.Dot(p - lastHoof[i], transform.forward); lastHoof[i] = p; float dps = Mathf.Clamp(d / R * Mathf.Rad2Deg / dt, -maxSpin, maxSpin); if (burnout > 0f) dps = Mathf.Max(dps, maxSpin * burnout);
                spin[i] = Mathf.Repeat(spin[i] + dps * dt, 360f); wheels[i].localRotation = Quaternion.Euler(spin[i], 0f, 0f);
                marks[i].transform.position = new Vector3(p.x, floorY + 0.025f, p.z); marks[i].transform.rotation = Quaternion.LookRotation(Vector3.up, transform.forward);
                if (burnout > 0.3f && Random.value < dt * 34f) { Sparks(i, 3, -transform.forward); Dust(p, -transform.forward, 0.16f); }
            }
            if (glide)
            {
                float per = fast ? 0.62f : 0.5f; dustAcc += (transform.position - lastPos).magnitude; int guard = 0;
                while (dustAcc > per && guard++ < 26) { dustAcc -= per; float k = Mathf.Clamp01(dustAcc / Mathf.Max(0.01f, (transform.position - lastPos).magnitude)); Vector3 q = Vector3.Lerp(transform.position, lastPos, k) - transform.forward * (0.45f * S + Random.Range(-0.4f, 0.4f)) + transform.right * Random.Range(-0.16f, 0.16f) * S; q.y = floorY + 0.06f; Emit(haze, 1, q, -transform.forward * 0.5f + Vector3.up * 0.5f + transform.right * Random.Range(-0.6f, 0.6f), 2.4f, 0.4f, 0.25f); Emit(grain, 4, q, -transform.forward * 0.4f + Vector3.up * 0.9f, 4f, 0.6f, 0.2f); if (Random.value < 0.5f) Emit(sparks, 3, q + Vector3.up * 0.05f + transform.right * Random.Range(-0.13f, 0.13f) * S, -transform.forward + Vector3.up * 0.4f, 8f, 0.4f, 0.05f); }
                if (fast && (transform.position - lastGhost).magnitude > 4.2f && (transform.position - lastPos).magnitude > 0.5f) { lastGhost = transform.position; StartCoroutine(GhostCo(smr.transform.position - transform.forward * 0.62f * S, smr.transform.rotation, ghostN++)); }
            }
            lastPos = transform.position;
            if (loop) { float want = Mathf.Clamp01(vel / 45f) * 0.7f + burnout * 0.35f; loop.volume = Mathf.Lerp(loop.volume, want * volume, dt * 10f); loop.pitch = Mathf.Lerp(loop.pitch, 0.8f + Mathf.Clamp01(vel / 90f) * 0.9f + burnout * 0.3f, dt * 10f); }
            // 별
            if (starRoot.gameObject.activeSelf)
            {
                starK = Mathf.MoveTowards(starK, starWant, dt * 3f); if (starK <= 0f && starWant <= 0f) starRoot.gameObject.SetActive(false);
                starRoot.position = head.position + Vector3.up * 0.30f * S; starRoot.rotation = Quaternion.Euler(8f * Mathf.Sin(Time.time * 2f), Time.time * 150f, 6f);
                for (int i = 0; i < 5; i++) { var s = starRoot.GetChild(i); float a = i * 72f * Mathf.Deg2Rad; s.localPosition = new Vector3(Mathf.Sin(a), 0.12f * Mathf.Sin(Time.time * 4f + i * 1.7f), Mathf.Cos(a)) * 0.24f * S; s.localRotation = Quaternion.Euler(0f, i * 72f + Time.time * 220f, 0f); s.localScale = Vector3.one * 0.062f * S * starK; }
            }
            // 화면 흔들림: 플레이어 카메라가 자리를 잡은 뒤에 더함
            if (shakeT > 0f)
            {
                shakeT -= dt; var cam = Camera.main; if (cam) { shaken = cam.transform; keepP = shaken.position; keepR = shaken.rotation; float k = shakeAmp * Mathf.Clamp01(shakeT / shakeLen); float n = Time.time * 32f; cam.transform.position += cam.transform.right * (Mathf.PerlinNoise(n, 0f) - 0.5f) * 2f * k + cam.transform.up * (Mathf.PerlinNoise(0f, n) - 0.5f) * 2f * k; cam.transform.rotation *= Quaternion.Euler(0f, 0f, (Mathf.PerlinNoise(n, n) - 0.5f) * 5f * k); setP = shaken.position; setR = shaken.rotation; }
            }
        }
        float dustAcc;
    }
}
