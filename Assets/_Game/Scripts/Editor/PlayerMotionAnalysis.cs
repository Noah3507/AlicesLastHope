using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace AlicesLastHope.Editor
{
    /// <summary>
    /// Step 16 실측: 걷기·달리기의 발 접촉 속도(보폭), 공격의 티스푼 높이·속도, 회피의 몸 높이, 구간 사이 자세 차이를 원본 클립에서 잰다.
    /// 결과(표와 자세 모음 PNG)는 명령줄 <c>-alhAnalyzeOut 폴더</c> 또는 <c>Logs/PlayerMotion</c>에 쓴다. 저장소에는 넣지 않는다.
    /// </summary>
    public static class PlayerMotionAnalysis
    {
        const float Dt = 1f / 60f;
        /// <summary>발목(또는 앞꿈치)이 가장 낮은 높이에서 이만큼 안이면 땅에 닿은 것으로 본다 m.</summary>
        const float FlatBand = 0.006f;

        public static void AnalyzeFromCommandLine()
        {
            string dir = "Logs/PlayerMotion";
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-alhAnalyzeOut");
            if (i >= 0 && i + 1 < args.Length) dir = args[i + 1];
            Directory.CreateDirectory(dir);
            var log = new StringBuilder();
            log.AppendLine(MeasureGait(AliceCharacterImport.LoadClip("ALC_Walk_F"), true).ToString());
            if (AliceCharacterImport.LoadStrideWalk() != null) log.AppendLine(MeasureGait(AliceCharacterImport.LoadStrideWalk(), true).ToString());
            log.AppendLine(MeasureGait(AliceCharacterImport.LoadClip("ALC_Run_F"), true).ToString());
            foreach (var path in new[] { PlayerPrototypeBuilder.ControllerPath, PlayerPrototypeBuilder.WalkCompareControllerPath })
                foreach (float speed in new[] { 1.2f, 1.5f, 2f, 2.4f, 3.5f, 4.5f, 6f })
                    log.AppendLine($"{Path.GetFileNameWithoutExtension(path)} at {speed:F1} m/s: planted foot {MeasureControllerFootSpeed(path, speed):F2} m/s");
            foreach (var clip in new[] { "ALC_Attack_01", "ALC_Attack_02", "ALC_Attack_03" }) MeasureSwing(clip, log);
            foreach (var clip in new[] { "ALC_Dodge_F", "ALC_Dodge_B" }) { MeasureBody(clip, log); MeasureHandover(clip, log); }
            File.WriteAllText(Path.Combine(dir, "motion.txt"), log.ToString(), Encoding.UTF8);
            Sheet(dir, "ALC_Attack_01", 0f, 0.1f, 21);
            Sheet(dir, "ALC_Attack_02", 0f, 0.1f, 14);
            Sheet(dir, "ALC_Attack_03", 0f, 0.1f, 14);
            Sheet(dir, "ALC_Dodge_F", 0f, 0.1f, 28);
            Sheet(dir, "ALC_Dodge_B", 0f, 0.1f, 28);
            Sheet(dir, "ALC_Walk_F", 0f, 1f / 12f, 13);
            Sheet(dir, "ALC_Walk_F_Stride", 0f, 1f / 12f, 13);
            Sheet(dir, "ALC_Run_F", 0f, 1f / 15f, 12);
            Debug.Log("[PlayerMotionAnalysis] written to " + dir);
        }

        /// <summary>
        /// 달리기 후보 비교: Run_F의 보폭 배율별 디딘 발 속도, 자세 지표(허벅지 각도·골반 높이 변화), 6m/s에서 배속별 미끄러짐과 걸음 수, 자세 모음.
        /// Editor에 등록된 Ctrl+Shift 단축키 목록도 함께 써서 개발 키가 겹치지 않는지 확인한다.
        /// </summary>
        public static void AnalyzeRunFromCommandLine()
        {
            string dir = "Logs/PlayerMotion";
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-alhAnalyzeOut");
            if (i >= 0 && i + 1 < args.Length) dir = args[i + 1];
            Directory.CreateDirectory(dir);
            float scale = PlayerPrototypeBuilder.VisualScale;
            var log = new StringBuilder($"visual scale {scale:F4}\n");
            foreach (var (swing, smooth) in new[] { (1f, 0), (AliceCharacterImport.RunStrideScale, 3) })
            {
                var clip = swing == 1f ? AliceCharacterImport.LoadClip("ALC_Run_F") : AliceCharacterImport.MakeStrideClip("ALC_Run_F", swing, smooth);
                if (smooth > 0) clip.name += "_s" + smooth;
                var g = MeasureGait(clip);
                log.AppendLine($"{clip.name}: {g.speed * scale:F2} m/s x1 (min {g.speedMin * scale:F2} max {g.speedMax * scale:F2}), contact {g.contactFraction:P0}, loop gap {g.loopGapMeters:F4} m | {MeasureRunPose(clip)}");
                foreach (float rate in new[] { 1f, 1.25f, 1.4f })
                    log.AppendLine($"   x{rate:F2}: foot {g.speed * scale * rate:F2} m/s, slip at 6 m/s {1f - g.speed * scale * rate / 6f:P0}, {120f / clip.length * rate:F0} steps/min");
                Sheet(dir, clip, clip.name, 0f, clip.length / 12f, 12);
            }
            var compare = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(PlayerPrototypeBuilder.RunCompareControllerPath);
            if (compare != null)
            {
                log.AppendLine("== in the Animator, planted foot m/s at 4.2 / 6 m/s");
                log.AppendLine($"  game controller: {MeasureControllerFootSpeed(PlayerPrototypeBuilder.ControllerPath, 4.2f):F2} / {MeasureControllerFootSpeed(PlayerPrototypeBuilder.ControllerPath, 6f):F2}");
                for (int c = 0; c < PlayerPrototypeBuilder.RunCandidates.Length; c++)
                    log.AppendLine($"  {PlayerPrototypeBuilder.RunCandidates[c]}: {MeasureControllerFootSpeed(PlayerPrototypeBuilder.RunCompareControllerPath, 4.2f, c):F2} / {MeasureControllerFootSpeed(PlayerPrototypeBuilder.RunCompareControllerPath, 6f, c):F2}");
            }
            if (compare != null)
                for (int w = 0; w < Dev.DevLocomotionCompare.WalkCandidates.Length; w++)
                {
                    var c = Dev.DevLocomotionCompare.WalkCandidates[w];
                    float foot = MeasureControllerFootSpeed(PlayerPrototypeBuilder.RunCompareControllerPath, c.speed, 0, w);
                    log.AppendLine($"  walk {c.clip} {c.speed:F1} m/s x{c.rate:F2}: foot {foot:F2} m/s, slip {1f - foot / c.speed:P0}, {120f * c.rate:F0} steps/min");
                }
            var walkClips = new List<AnimationClip> { AliceCharacterImport.LoadClip("ALC_Walk_F"), AliceCharacterImport.LoadStrideWalk(), AliceCharacterImport.LoadGracefulWalk() };
            foreach (var clip in walkClips)
            {
                var (sink, rise) = MeasureSoleError(clip, walkClips[0]);
                log.AppendLine($"{clip.name}: x1 foot {MeasureGait(clip).speed:F2} m/s, {MeasureRunPose(clip)}, sole vs source {-sink * 1000f:F0}..+{rise * 1000f:F0} mm");
                Sheet(dir, clip, clip.name, 0f, clip.length / 12f, 12);
            }
            log.AppendLine("== Editor shortcuts with Ctrl+Shift");
            var sm = UnityEditor.ShortcutManagement.ShortcutManager.instance;
            foreach (var id in sm.GetAvailableShortcutIds())
            {
                string keys = string.Join(" / ", sm.GetShortcutBinding(id).keyCombinationSequence.Select(k => k.ToString()));
                if (keys.Contains("Ctrl") && keys.Contains("Shift")) log.AppendLine($"  {keys} = {id}");
            }
            File.WriteAllText(Path.Combine(dir, "run.txt"), log.ToString(), Encoding.UTF8);
            Debug.Log("[PlayerMotionAnalysis] run candidates written to " + dir);
        }

        /// <summary>골반 높이 범위와 1/60초 사이 최대 변화 m.</summary>
        public static (float low, float high, float step) MeasureHips(AnimationClip clip)
        {
            using var rig = new Rig();
            float low = float.MaxValue, high = float.MinValue, step = 0f, last = 0f;
            for (int f = 0; f <= Mathf.RoundToInt(clip.length / Dt); f++)
            {
                rig.Sample(clip, f * Dt);
                float y = rig.Local(rig.Hips.position).y;
                if (f > 0) step = Mathf.Max(step, Mathf.Abs(y - last));
                last = y; low = Mathf.Min(low, y); high = Mathf.Max(high, y);
            }
            return (low, high, step);
        }

        /// <summary>낮은 발의 바닥 높이가 원본보다 가장 많이 내려간·올라간 정도 m(음수 없이).</summary>
        public static (float sink, float rise) MeasureSoleError(AnimationClip clip, AnimationClip source)
        {
            using var rig = new Rig();
            Transform[] toes = { rig.Bone("toe.L_end"), rig.Bone("toe.R_end") }, ankles = { rig.Bone("foot.L"), rig.Bone("foot.R") };
            float Sole(AnimationClip c, float t)
            {
                rig.Sample(c, t);
                return Mathf.Min(toes.Min(b => rig.Local(b.position).y), ankles.Min(b => rig.Local(b.position).y) - AliceCharacterImport.AnkleHeight);
            }
            float sink = 0f, rise = 0f;
            for (int f = 0; f <= Mathf.RoundToInt(source.length / Dt); f++)
            {
                float d = Sole(clip, f * Dt) - Sole(source, f * Dt);
                sink = Mathf.Max(sink, -d); rise = Mathf.Max(rise, d);
            }
            return (sink, rise);
        }

        static string MeasureRunPose(AnimationClip clip)
        {
            using var rig = new Rig();
            Transform thigh = rig.Bone("thigh.L"), shin = rig.Bone("shin.L"), foot = rig.Bone("foot.L"), toe = rig.Bone("toe.L_end");
            float front = float.MinValue, back = float.MaxValue, hipLow = float.MaxValue, hipHigh = float.MinValue, reach = 0f, low = float.MaxValue, step = 0f, hipLast = 0f;
            for (int f = 0; f <= Mathf.RoundToInt(clip.length / Dt); f++)
            {
                rig.Sample(clip, f * Dt);
                Vector3 d = rig.Local(shin.position) - rig.Local(thigh.position);
                float angle = Mathf.Atan2(d.z, -d.y) * Mathf.Rad2Deg;
                front = Mathf.Max(front, angle); back = Mathf.Min(back, angle);
                float hip = rig.Local(rig.Hips.position).y;
                if (f > 0) step = Mathf.Max(step, Mathf.Abs(hip - hipLast));
                hipLast = hip;
                hipLow = Mathf.Min(hipLow, hip); hipHigh = Mathf.Max(hipHigh, hip);
                reach = Mathf.Max(reach, Vector3.Distance(foot.position, thigh.position));
                low = Mathf.Min(low, rig.Local(toe.position).y);
            }
            return $"thigh {back:F0}..{front:F0} deg, hips y {hipLow:F3}..{hipHigh:F3} (max {step * 1000f:F0} mm/frame), leg reach {reach:F3} m, lowest toe {low:F3}";
        }

        public struct Gait
        {
            public string clip;
            public float length;
            /// <summary>접촉한 발이 뒤로 가는 평균 속도 m/s = 미끄러지지 않는 이동 속도(배속 1).</summary>
            public float speed;
            public float speedMin, speedMax;
            public float contactFraction;
            /// <summary>한 주기(두 걸음) 이동 거리 m = speed × length.</summary>
            public float stride;
            public float loopGapDegrees;
            public float loopGapMeters;
            public string detail;

            public override string ToString() =>
                $"== {clip} len {length:F3}s, planted-foot speed x1 {speed:F2} m/s (min {speedMin:F2}, max {speedMax:F2}), contact {contactFraction:P0}, stride/cycle {stride:F2} m, " +
                $"cadence {120f / length:F0} steps/min, loop gap {loopGapDegrees:F1} deg / {loopGapMeters:F4} m\n{detail}";
        }

        /// <summary>
        /// 디딘 프레임: 발목이 가장 낮은(발바닥이 평평한) 구간과, 거기서 이어서 뒤꿈치를 들고 앞꿈치로 버티며 뒤로 밀리는 구간.
        /// 앞으로 스쳐 지나가는 발은 앞꿈치가 낮아도 디딘 것이 아니다. 달리기는 평평한 순간이 짧아 앞꿈치 구간을 빼면 착지 직후 몇 프레임만 재게 된다.
        /// </summary>
        static bool[] PlantedFrames(Vector3[,] ankle, Vector3[,] toe, int side, int frames, bool cyclic)
        {
            float low = Enumerable.Range(0, frames).Min(f => ankle[side, f].y), toeLow = Enumerable.Range(0, frames).Min(f => toe[side, f].y);
            var planted = new bool[frames];
            for (int i = 0; i < (cyclic ? frames * 2 : frames); i++)
            {
                int f = i % frames, last = (f + frames - 1) % frames;
                bool flat = ankle[side, f].y <= low + FlatBand;
                bool onToe = i > 0 && planted[last] && toe[side, f].y <= toeLow + FlatBand && toe[side, f].z < toe[side, last].z;
                planted[f] |= flat || onToe;
            }
            return planted;
        }

        /// <summary>제자리 이동 클립에서 땅에 닿은 발의 뒤쪽 속도를 재서 미끄러지지 않는 이동 속도를 구한다.</summary>
        public static Gait MeasureGait(AnimationClip clip, bool detail = false)
        {
            using var rig = new Rig();
            Transform[] toes = { rig.Bone("toe.L_end"), rig.Bone("toe.R_end") }, ankles = { rig.Bone("foot.L"), rig.Bone("foot.R") };
            int frames = Mathf.RoundToInt(clip.length / Dt);
            var toe = new Vector3[2, frames + 1];
            var ankle = new Vector3[2, frames + 1];
            var sb = new StringBuilder();
            for (int f = 0; f <= frames; f++)
            {
                rig.Sample(clip, f * Dt);
                for (int s = 0; s < 2; s++) { toe[s, f] = rig.Local(toes[s].position); ankle[s, f] = rig.Local(ankles[s].position); }
            }
            float sum = 0f, min = float.MaxValue, max = float.MinValue; int n = 0;
            for (int s = 0; s < 2; s++)
            {
                var planted = PlantedFrames(ankle, toe, s, frames, true);
                for (int f = 1; f < frames; f++)
                {
                    if (!planted[f]) continue;
                    float v = -(toe[s, f + 1].z - toe[s, f - 1].z) / (2f * Dt);
                    sum += v; n++; min = Mathf.Min(min, v); max = Mathf.Max(max, v);
                }
            }
            if (detail)
                for (int f = 0; f <= frames; f += 2)
                    sb.AppendLine($"  {f * Dt:F3} L toe y {toe[0, f].y:F3} z {toe[0, f].z:+0.000;-0.000} ankle y {ankle[0, f].y:F3} | R toe y {toe[1, f].y:F3} z {toe[1, f].z:+0.000;-0.000} ankle y {ankle[1, f].y:F3}");
            var (deg, _, meters) = PoseGap(clip, 0f, clip, clip.length);
            float speed = n > 0 ? sum / n : 0f;
            return new Gait
            {
                clip = clip.name, length = clip.length, speed = speed, speedMin = min, speedMax = max, contactFraction = n / (2f * Mathf.Max(1, frames - 1)),
                stride = speed * clip.length, loopGapDegrees = deg, loopGapMeters = meters, detail = sb.ToString(),
            };
        }

        /// <summary>두 클립 시각의 자세 차이: 뼈 회전 차이 최대(도)와 그 뼈, 모델 기준 뼈 위치 차이 최대(m). 구간을 건너뛸 때 튀는 정도를 본다.</summary>
        public static (float degrees, string bone, float meters) PoseGap(AnimationClip a, float ta, AnimationClip b, float tb)
        {
            using var rig = new Rig();
            var bones = rig.Hips.GetComponentsInChildren<Transform>(true).Where(t => !Under(t, "weapon")).ToArray();
            rig.Sample(a, ta);
            var rot = bones.Select(t => t.localRotation).ToArray();
            var pos = bones.Select(t => rig.Local(t.position)).ToArray();
            rig.Sample(b, tb);
            float deg = 0f, m = 0f; string worst = "-";
            for (int i = 0; i < bones.Length; i++)
            {
                float d = Quaternion.Angle(rot[i], bones[i].localRotation);
                if (d > deg) { deg = d; worst = bones[i].name; }
                m = Mathf.Max(m, Vector3.Distance(pos[i], rig.Local(bones[i].position)));
            }
            return (deg, worst, m);
        }

        /// <summary>회피: 착지 끝 시각과 일어나기 시작 시각의 조합마다 자세 차이 m(뼈 위치 차이 최대).</summary>
        static void MeasureHandover(string clipName, StringBuilder log)
        {
            var clip = AliceCharacterImport.LoadInPlaceCombat(clipName);
            float[] ups = { 1.10f, 1.15f, 1.20f, 1.25f, 1.30f, 1.33f, 1.40f, 1.45f };
            log.AppendLine($"== {clipName} landing end (row) → get-up start (column) pose gap m\n        " + string.Join("  ", ups.Select(u => u.ToString("F2"))));
            foreach (float land in new[] { 0.90f, 1.00f, 1.05f, 1.10f, 1.15f, 1.20f, 1.25f, 1.30f })
                log.AppendLine($"  {land:F2}  " + string.Join("  ", ups.Select(u => PoseGap(clip, land, clip, u).meters.ToString("F2"))));
        }

        /// <summary>실제 Animator Controller를 일정한 Speed로 돌려 평평하게 닿은 발의 뒤쪽 속도를 잰다. 이동 속도와의 차이가 미끄러짐이다.</summary>
        public static float MeasureControllerFootSpeed(string controllerPath, float speed, int runCandidate = -1, int walkCandidate = 0)
        {
            using var rig = new Rig();
            var animator = rig.Animate(AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath));
            animator.SetFloat("Speed", speed);
            animator.SetBool("Grounded", true);
            if (runCandidate >= 0) animator.SetFloat(Dev.DevLocomotionCompare.RunCandidateParameter, runCandidate);
            if (walkCandidate > 0) animator.SetFloat(Dev.DevLocomotionCompare.WalkCandidateParameter, walkCandidate);
            Transform[] ankles = { rig.Bone("foot.L"), rig.Bone("foot.R") }, toes = { rig.Bone("toe.L_end"), rig.Bone("toe.R_end") };
            for (int i = 0; i < 30; i++) animator.Update(Dt);
            const int frames = 240;
            Vector3[,] p = new Vector3[2, frames], toe = new Vector3[2, frames];
            for (int f = 0; f < frames; f++)
            {
                animator.Update(Dt);
                for (int s = 0; s < 2; s++) { p[s, f] = rig.Local(ankles[s].position); toe[s, f] = rig.Local(toes[s].position); }
            }
            float sum = 0f; int n = 0;
            for (int s = 0; s < 2; s++)
            {
                var planted = PlantedFrames(p, toe, s, frames, false);
                for (int f = 1; f < frames - 1; f++)
                    if (planted[f]) { sum -= (toe[s, f + 1].z - toe[s, f - 1].z) / (2f * Dt); n++; }
            }
            return n > 0 ? sum / n : 0f;
        }

        static bool Under(Transform t, string name)
        {
            for (; t != null; t = t.parent) if (t.name == name) return true;
            return false;
        }

        /// <summary>공격 클립: 손·티스푼 머리 높이와 속도를 1/30초마다 기록한다(정지 구간·최고점·타격 순간 확인).</summary>
        static void MeasureSwing(string clipName, StringBuilder log)
        {
            var clip = AliceCharacterImport.LoadClip(clipName);
            using var rig = new Rig();
            var hand = rig.Bone("hand.R");
            log.AppendLine($"== {clipName} len {clip.length:F3}s");
            log.AppendLine("  t | hand y | spoon head x y z | spoon head speed m/s | hips y");
            Vector3 last = Vector3.zero;
            int frames = Mathf.RoundToInt(clip.length / Dt);
            for (int f = 0; f <= frames; f++)
            {
                rig.Sample(clip, f * Dt);
                Vector3 head = rig.SpoonHead();
                float speed = f > 0 ? (head - last).magnitude / Dt : 0f;
                last = head;
                if (f % 2 == 0) log.AppendLine($"  {f * Dt:F3} | {rig.Local(hand.position).y:F3} | {head.x:+0.00;-0.00} {head.y:F2} {head.z:+0.00;-0.00} | {speed:F2} | {rig.Local(rig.Hips.position).y:F3}");
            }
        }

        static void MeasureBody(string clipName, StringBuilder log)
        {
            var clip = AliceCharacterImport.LoadClip(clipName);
            using var rig = new Rig();
            var head = rig.Bone("head");
            var bones = rig.Hips.GetComponentsInChildren<Transform>(true).Where(t => !Under(t, "weapon")).ToArray();
            log.AppendLine($"== {clipName} len {clip.length:F3}s");
            log.AppendLine("  t | hips y | head y | lowest bone y | max bone turn deg/s");
            Quaternion[] last = null;
            for (int f = 0; f <= Mathf.RoundToInt(clip.length / Dt); f++)
            {
                rig.Sample(clip, f * Dt);
                var rot = bones.Select(t => t.localRotation).ToArray();
                float turn = last == null ? 0f : Enumerable.Range(0, rot.Length).Max(i => Quaternion.Angle(rot[i], last[i])) / Dt;
                last = rot;
                if (f % 3 == 0) log.AppendLine($"  {f * Dt:F3} | {rig.Local(rig.Hips.position).y:F3} | {rig.Local(head.position).y:F3} | {bones.Min(t => rig.Local(t.position).y):F3} | {turn:F0}");
            }
        }

        /// <summary>클립 자세를 일정 간격으로 찍어 한 장에 모은다(위 줄 옆모습, 아래 줄 앞모습). 왼쪽부터 시간 순서.</summary>
        static void Sheet(string dir, string clipName, float start, float step, int count)
            => Sheet(dir, clipName == "ALC_Walk_F_Stride" ? AliceCharacterImport.LoadStrideWalk() : clipName == "ALC_Run_F_Stride" ? AliceCharacterImport.LoadStrideRun() : AliceCharacterImport.LoadClip(clipName), clipName, start, step, count);

        static void Sheet(string dir, AnimationClip clip, string clipName, float start, float step, int count)
        {
            const int w = 180, h = 230;
            if (clip == null) return;
            int cols = Mathf.Min(count, 14), rows = Mathf.CeilToInt(count / (float)cols);
            var sheet = new Texture2D(cols * w, rows * h * 2, TextureFormat.RGB24, false);
            using var rig = new Rig();
            var camGo = new GameObject("SheetCam") { hideFlags = HideFlags.HideAndDontSave };
            var lightGo = new GameObject("SheetLight") { hideFlags = HideFlags.HideAndDontSave };
            var rt = new RenderTexture(w, h, 24);
            try
            {
                var light = lightGo.AddComponent<Light>();
                light.type = LightType.Directional;
                light.transform.rotation = Quaternion.Euler(40f, 30f, 0f);
                var cam = camGo.AddComponent<Camera>();
                cam.orthographic = true;
                cam.orthographicSize = 1.25f;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.75f, 0.8f, 0.85f);
                cam.targetTexture = rt;
                for (int i = 0; i < count; i++)
                {
                    rig.Sample(clip, Mathf.Min(start + i * step, clip.length));
                    rig.BakeSkin(); // 같은 프레임에 여러 번 찍으면 스키닝이 갱신되지 않아 정점을 직접 굽는다
                    Vector3 c = rig.Hips.position; c.y = 0.95f;
                    for (int view = 0; view < 2; view++)
                    {
                        Vector3 from = view == 0 ? Vector3.right : Vector3.forward;
                        cam.transform.position = c + from * 5f;
                        cam.transform.rotation = Quaternion.LookRotation(-from);
                        cam.Render();
                        RenderTexture.active = rt;
                        int col = i % cols, row = i / cols;
                        sheet.ReadPixels(new Rect(0, 0, w, h), col * w, sheet.height - (row * 2 + view + 1) * h);
                    }
                }
                sheet.Apply();
                File.WriteAllBytes(Path.Combine(dir, clipName + ".png"), sheet.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = null;
                Object.DestroyImmediate(camGo);
                Object.DestroyImmediate(lightGo);
                Object.DestroyImmediate(sheet);
                rt.Release();
                Object.DestroyImmediate(rt);
            }
        }

        /// <summary>측정용 앨리스 모델 하나(끝나면 지운다).</summary>
        sealed class Rig : System.IDisposable
        {
            readonly GameObject model;
            readonly Dictionary<string, Transform> bones = new();
            readonly Transform weapon;
            readonly SkinnedMeshRenderer spoon;
            Vector3 spoonHead;
            public Transform Hips { get; }

            public Rig()
            {
                model = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(AliceCharacterImport.ModelPath));
                model.hideFlags = HideFlags.HideAndDontSave;
                Hips = model.transform.Find(AliceCharacterImport.HipsPath);
                foreach (var t in model.GetComponentsInChildren<Transform>(true)) bones.TryAdd(t.name, t);
                weapon = Bone("weapon");
                spoon = model.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r => r.name == AliceCharacterImport.WeaponRendererName);
                spoonHead = FindSpoonHead();
            }

            public Animator Animate(RuntimeAnimatorController controller)
            {
                var animator = model.GetComponent<Animator>();
                if (animator == null) animator = model.AddComponent<Animator>();
                animator.avatar = AliceCharacterImport.LoadAvatar();
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                animator.runtimeAnimatorController = controller;
                animator.Rebind();
                return animator;
            }

            readonly List<(SkinnedMeshRenderer skin, Mesh mesh)> baked = new();

            public void BakeSkin()
            {
                if (baked.Count == 0)
                    foreach (var s in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    {
                        if (!s.enabled || !s.gameObject.activeInHierarchy) continue;
                        var go = new GameObject("Baked") { hideFlags = HideFlags.HideAndDontSave };
                        go.transform.SetParent(s.transform, false);
                        var mesh = new Mesh();
                        go.AddComponent<MeshFilter>().sharedMesh = mesh;
                        go.AddComponent<MeshRenderer>().sharedMaterials = s.sharedMaterials;
                        s.forceRenderingOff = true;
                        baked.Add((s, mesh));
                    }
                foreach (var (skin, mesh) in baked) { skin.BakeMesh(mesh, true); mesh.RecalculateBounds(); }
            }

            public Transform Bone(string name) => bones.TryGetValue(name, out var t) ? t : null;
            public Vector3 Local(Vector3 world) => model.transform.InverseTransformPoint(world);
            public void Sample(AnimationClip clip, float time) => clip.SampleAnimation(model, time);
            public Vector3 SpoonHead() => weapon != null ? Local(weapon.TransformPoint(spoonHead)) : Vector3.zero;

            /// <summary>무기 뼈에서 가장 먼 티스푼 정점(무기 뼈 기준). 손잡이 반대쪽인 머리로 본다.</summary>
            Vector3 FindSpoonHead()
            {
                if (spoon == null || weapon == null) return Vector3.zero;
                var clip = AliceCharacterImport.LoadClip("ALC_Attack_01");
                clip.SampleAnimation(model, 1f);
                var mesh = new Mesh();
                spoon.BakeMesh(mesh, true);
                Vector3 best = Vector3.zero;
                foreach (var v in mesh.vertices)
                {
                    Vector3 p = weapon.InverseTransformPoint(spoon.transform.TransformPoint(v));
                    if (p.sqrMagnitude > best.sqrMagnitude) best = p;
                }
                Object.DestroyImmediate(mesh);
                return best;
            }

            public void Dispose()
            {
                foreach (var (_, mesh) in baked) Object.DestroyImmediate(mesh);
                Object.DestroyImmediate(model);
            }
        }
    }
}
