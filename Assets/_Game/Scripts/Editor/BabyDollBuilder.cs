using System.Linq;
using System.Text;
using AlicesLastHope.Combat;
using AlicesLastHope.Enemies;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace AlicesLastHope.Editor
{
    /// <summary>
    /// Step 10 아기 인형 Animator Controller·조정 데이터·프리팹을 만든다(재실행 안전: 기존 조정 데이터 값은 덮어쓰지 않고, Controller·프리팹은 같은 구성으로 다시 쓴다).
    /// 프리팹 계층: BabyDoll(Enemy 레이어, EnemyHealth·CharacterController·BabyDollController·BabyDollAnimatorDriver·EnemyDeathFade) → Visual(MOB_Baby 모델, Animator).
    /// </summary>
    public static class BabyDollBuilder
    {
        public const string ControllerPath = BabyDollImport.Root + "/BabyDoll.controller";
        public const string TuningPath = "Assets/_Game/Data/Enemies/BabyDollTuning.asset";
        public const string PrefabPath = "Assets/_Game/Prefabs/Enemies/BabyDoll.prefab";
        public const string EnemyLayerName = "Enemy";
        /// <summary>CharacterController 치수(모델 실측: 머리 끝 약 1.1m, 몸통 폭 약 0.38m).</summary>
        public const float BodyRadius = 0.2f, BodyHeight = 1.05f, StepOffset = 0.25f;

        [MenuItem("AlicesLastHope/Dev/Enemies/Build Baby Doll (Controller, Tuning, Prefab)")]
        static void BuildMenu() => Debug.Log("[BabyDollBuilder]\n" + Build());

        public static void BuildFromCommandLine()
        {
            var log = new StringBuilder();
            log.AppendLine(BabyDollImport.Configure());
            log.AppendLine(Build());
            log.AppendLine(CombatTestBuilder.Build(true));
            Debug.Log("[BabyDollBuilder]\n" + log);
        }

        public static string Build()
        {
            var log = new StringBuilder();
            int layer = LayerMask.NameToLayer(EnemyLayerName);
            if (layer < 0) return "Skipped: layer 'Enemy' is missing (ProjectSettings/TagManager, D5)";
            var controller = BuildController(log);
            var tuning = EnsureTuning(log);
            BuildPrefab(controller, tuning, layer, log);
            AssetDatabase.SaveAssets();
            return log.ToString();
        }

        static AnimatorController BuildController(StringBuilder log)
        {
            var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (ctrl == null) ctrl = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            foreach (var p in ctrl.parameters.ToArray()) ctrl.RemoveParameter(p);
            ctrl.AddParameter(new AnimatorControllerParameter { name = BabyDollAnimatorDriver.SpeedParam, type = AnimatorControllerParameterType.Float, defaultFloat = 1f });
            var sm = ctrl.layers[0].stateMachine;
            foreach (var s in sm.states.ToArray()) sm.RemoveState(s.state);
            foreach (var t in sm.anyStateTransitions.ToArray()) sm.RemoveAnyStateTransition(t);

            AnimatorState Add(string name, string clip, Vector3 pos)
            {
                var motion = BabyDollImport.LoadClip(clip);
                if (motion == null) log.AppendLine("WARNING clip missing: " + clip);
                var st = sm.AddState(name, pos);
                st.motion = motion;
                st.speedParameterActive = true;
                st.speedParameter = BabyDollAnimatorDriver.SpeedParam;
                st.writeDefaultValues = true;
                return st;
            }

            var idle = Add(BabyDollAnimatorDriver.IdleState, "Idle", new Vector3(300, 0, 0));
            Add(BabyDollAnimatorDriver.ChaseState, "Chase", new Vector3(300, 80, 0));
            Add(BabyDollAnimatorDriver.WindupState, "Windup", new Vector3(560, 0, 0));
            Add(BabyDollAnimatorDriver.SwingState, "Swing", new Vector3(560, 80, 0));
            var recover = Add(BabyDollAnimatorDriver.RecoverState, "Recover", new Vector3(560, 160, 0));
            Add(BabyDollAnimatorDriver.HitState, "Hit", new Vector3(300, 160, 0));
            Add(BabyDollAnimatorDriver.DeathState, "Death", new Vector3(300, 240, 0));
            sm.defaultState = idle;
            // Recover(팔 내리기 0.4초) 뒤 남은 멈칫은 Idle 자세(D4: 실제 Recover 동작 사용, 나머지 대기 동작 재사용).
            var toIdle = recover.AddTransition(idle);
            toIdle.hasExitTime = true;
            toIdle.exitTime = 1f;
            toIdle.hasFixedDuration = true;
            toIdle.duration = 0.15f;
            EditorUtility.SetDirty(ctrl);
            log.AppendLine($"controller {ControllerPath}: {sm.states.Length} states, Recover -> Idle at clip end");
            return ctrl;
        }

        static BabyDollTuning EnsureTuning(StringBuilder log)
        {
            var t = AssetDatabase.LoadAssetAtPath<BabyDollTuning>(TuningPath);
            if (t != null) return t;
            PlayerPrototypeBuilder.EnsureFolder("Assets/_Game/Data/Enemies");
            t = ScriptableObject.CreateInstance<BabyDollTuning>();
            AssetDatabase.CreateAsset(t, TuningPath);
            log.AppendLine("created " + TuningPath);
            return t;
        }

        static void BuildPrefab(AnimatorController controller, BabyDollTuning tuning, int layer, StringBuilder log)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(BabyDollImport.ModelPath);
            if (model == null) { log.AppendLine("Skipped prefab: model missing at " + BabyDollImport.ModelPath); return; }
            PlayerPrototypeBuilder.EnsureFolder("Assets/_Game/Prefabs/Enemies");
            var root = new GameObject("BabyDoll");
            try
            {
                var health = root.AddComponent<EnemyHealth>();
                health.Configure(tuning.maxHealth);
                var cc = root.AddComponent<CharacterController>();
                cc.radius = BodyRadius;
                cc.height = BodyHeight;
                cc.center = new Vector3(0f, BodyHeight * 0.5f, 0f);
                cc.stepOffset = StepOffset;
                cc.slopeLimit = 45f;
                cc.skinWidth = 0.02f;
                cc.minMoveDistance = 0f;
                var ctrl = root.AddComponent<BabyDollController>();
                ctrl.Configure(tuning);
                var driver = root.AddComponent<BabyDollAnimatorDriver>();
                root.AddComponent<EnemyDeathFade>();

                var visual = (GameObject)PrefabUtility.InstantiatePrefab(model);
                visual.name = "Visual";
                visual.transform.SetParent(root.transform, false);
                var animator = visual.GetComponent<Animator>();
                if (animator == null) animator = visual.AddComponent<Animator>();
                animator.runtimeAnimatorController = controller;
                animator.avatar = BabyDollImport.LoadAvatar();
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                foreach (var c in visual.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
                driver.Configure(ctrl, animator);
                foreach (var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;

                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                log.AppendLine($"prefab {PrefabPath}: layer {EnemyLayerName}({layer}), CC r {BodyRadius} h {BodyHeight}, HP {tuning.maxHealth}");
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
