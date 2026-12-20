using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace AlicesLastHope.Editor
{
    /// <summary>
    /// Step 9 전투 클립 실측(Q-106 B안 검증, 요청서 10.3). 원본 FBX 클립을 실제 Animator(applyRootMotion 끔, 모델 Avatar)로 재생하며
    /// 모델 루트 기준 hips 수평 위치·몸 방향·무기 크기·발 높이를 시간별로 기록한다. 결과는 명령줄 <c>-alhAnalyzeOut</c> 또는 <c>Logs/CombatClipAnalysis.txt</c>.
    /// 저장소에 결과 파일을 넣지 않는다.
    /// </summary>
    public static class CombatClipAnalysis
    {
        public static void AnalyzeFromCommandLine()
        {
            var log = new StringBuilder();
            foreach (var clip in AliceCharacterImport.CombatClips) Measure(clip, null, log, 1f / 60f);
            string path = "Logs/CombatClipAnalysis.txt";
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-alhAnalyzeOut");
            if (i >= 0 && i + 1 < args.Length) path = args[i + 1];
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            File.WriteAllText(path, log.ToString(), Encoding.UTF8);
            Debug.Log("[CombatClipAnalysis] written to " + path);
        }

        /// <summary>
        /// 클립(또는 motion)을 Animator로 재생해 모델 루트 기준 hips 수평 이동(시작 대비)과 hips 방향 변화를 잰다.
        /// 반환: (최대 수평 이동 m, 끝 수평 이동 m, 최대 yaw 변화 도).
        /// </summary>
        public static (float maxXZ, float endXZ, float maxYaw) Measure(string clipName, Motion motionOverride, StringBuilder log, float sampleEvery)
        {
            var motion = motionOverride != null ? motionOverride : AliceCharacterImport.LoadClip(clipName);
            var clip = motion as AnimationClip;
            var model = (GameObject)Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(AliceCharacterImport.ModelPath));
            model.hideFlags = HideFlags.HideAndDontSave;
            var ac = new AnimatorController();
            ac.AddLayer("Base");
            var state = ac.layers[0].stateMachine.AddState("S");
            state.motion = motion;
            try
            {
                var anim = model.GetComponent<Animator>() ?? model.AddComponent<Animator>();
                anim.avatar = AliceCharacterImport.LoadAvatar();
                anim.runtimeAnimatorController = ac;
                anim.applyRootMotion = false;
                anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                anim.Rebind();
                anim.Update(0f);
                var root = model.transform;
                var hips = root.Find(AliceCharacterImport.HipsPath);
                var weapon = model.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "weapon");
                var feet = new[] { hips.Find("thigh.L/shin.L/foot.L/toe.L/toe.L_end"), hips.Find("thigh.R/shin.R/foot.R/toe.R/toe.R_end") };
                Vector3 Local(Vector3 w) => root.InverseTransformPoint(w);
                var all = model.GetComponentsInChildren<Transform>(true);
                Transform Bone(string n) => all.FirstOrDefault(t => t.name == n);
                var shoulderL = Bone("upper_arm.L"); var shoulderR = Bone("upper_arm.R");
                var thighL = Bone("thigh.L"); var thighR = Bone("thigh.R");
                float LineYaw(Transform l, Transform r) { if (l == null || r == null) return float.NaN; var right = Local(r.position) - Local(l.position); right.y = 0; var fwd = Vector3.Cross(right, Vector3.up); return Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg; }
                Vector3 start = Local(hips.position); start.y = 0f;
                float Yaw() { var f = root.InverseTransformDirection(hips.forward); f.y = 0; return Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg; }
                float yaw0 = Yaw();
                float length = clip != null ? clip.length : 1f;
                const float dt = 1f / 60f;
                int frames = Mathf.RoundToInt(length / dt);
                float maxXZ = 0f, maxYaw = 0f, nextLog = 0f;
                Vector3 rootMotion = Vector3.zero;
                log?.AppendLine($"== {clipName} len {length:F3}s ({frames} frames @60) curves {(clip != null ? AnimationUtility.GetCurveBindings(clip).Length : 0)}");
                log?.AppendLine("  t | hips dx dz (m, model-local, from start) | hips y | yaw delta | weapon scale | min toe y | root motion z | weapon speed m/s (model-local) | shoulder yaw | pelvis yaw (absolute, model forward = 0)");
                Vector3 last = start;
                Vector3 lastWeapon = weapon != null ? Local(weapon.position) : Vector3.zero;
                for (int f = 0; f <= frames; f++)
                {
                    if (f > 0) { anim.Update(dt); rootMotion += anim.deltaPosition; }
                    Vector3 p = Local(hips.position);
                    float y = p.y; p.y = 0f;
                    Vector3 d = p - start;
                    float yawDelta = Mathf.DeltaAngle(yaw0, Yaw());
                    maxXZ = Mathf.Max(maxXZ, d.magnitude);
                    maxYaw = Mathf.Max(maxYaw, Mathf.Abs(yawDelta));
                    last = p;
                    float t = f * dt;
                    Vector3 wpos = weapon != null ? Local(weapon.position) : Vector3.zero;
                    float wspeed = f > 0 ? (wpos - lastWeapon).magnitude / dt : 0f;
                    lastWeapon = wpos;
                    if (log != null && t + 1e-4f >= nextLog)
                    {
                        nextLog += sampleEvery;
                        float toe = Mathf.Min(Local(feet[0].position).y, Local(feet[1].position).y);
                        string ws = weapon != null ? weapon.localScale.x.ToString("F2") : "-";
                        log.AppendLine($"  {t:F3} | {d.x:+0.000;-0.000} {d.z:+0.000;-0.000} | {y:F3} | {yawDelta:+0.0;-0.0} | {ws} | {toe:F3} | {rootMotion.z:+0.000;-0.000} | {wspeed:F2} | {LineYaw(shoulderL, shoulderR):+0;-0} | {LineYaw(thighL, thighR):+0;-0}");
                    }
                }
                float endXZ = (last - start).magnitude;
                log?.AppendLine($"  summary {clipName}: max hips XZ drift {maxXZ:F3} m, end {endXZ:F3} m, max yaw {maxYaw:F1} deg, discarded root motion {rootMotion.ToString("F3")}");
                if (clip != null && log != null)
                {
                    var s = AnimationUtility.GetAnimationClipSettings(clip);
                    log.AppendLine($"  settings bake rot/Y/XZ {s.loopBlendOrientation}/{s.loopBlendPositionY}/{s.loopBlendPositionXZ} keepOrig {s.keepOriginalOrientation}/{s.keepOriginalPositionY}/{s.keepOriginalPositionXZ} root curves {clip.hasRootCurves} motion curves {clip.hasMotionCurves} generic root {clip.hasGenericRootTransform}");
                    var wb = AnimationUtility.GetCurveBindings(clip).FirstOrDefault(b => b.path.EndsWith("weapon") && b.propertyName == "m_LocalScale.x");
                    if (!string.IsNullOrEmpty(wb.propertyName))
                    {
                        var c = AnimationUtility.GetEditorCurve(clip, wb);
                        var sb = new StringBuilder("  weapon scale keys:");
                        foreach (var k in c.keys) sb.Append($" {k.time:F3}={k.value:F2}");
                        log.AppendLine(sb.ToString());
                    }
                }
                return (maxXZ, endXZ, maxYaw);
            }
            finally
            {
                Object.DestroyImmediate(model);
                Object.DestroyImmediate(ac);
            }
        }
    }
}
