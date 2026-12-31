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
    /// Step 20: 같은 모델·Controller로 일반(보이는 키 0.825m)과 거대(1.60m) 프리팹을 만든다. 루트 배율은 1이고 Visual만 대기 자세를 재서 목표 키에 맞춘다.
    /// 프리팹 계층: BabyDoll(Enemy 레이어, EnemyHealth·CharacterController·BabyDollController·BabyDollAnimatorDriver·EnemyDeathFade) → Visual(MOB_Baby 모델, Animator).
    /// </summary>
    public static class BabyDollBuilder
    {
        public const string ControllerPath = BabyDollImport.Root + "/BabyDoll.controller";
        public const string TuningPath = "Assets/_Game/Data/Enemies/BabyDollTuning.asset";
        public const string PrefabPath = "Assets/_Game/Prefabs/Enemies/BabyDoll.prefab";
        public const string EnemyLayerName = "Enemy";
        public const string GiantTuningPath = "Assets/_Game/Data/Enemies/GiantBabyDollTuning.asset";
        public const string GiantPrefabPath = "Assets/_Game/Prefabs/Enemies/GiantBabyDoll.prefab";
        /// <summary>일반 아기 인형: 보이는 키는 앨리스(1.65m)의 절반.</summary>
        public const float VisibleHeight = 0.825f, BodyRadius = 0.15f, BodyHeight = 0.79f, AimHeight = 0.45f;
        /// <summary>거대 아기 인형(Step 20 플레이 검수 후보).</summary>
        public const float GiantVisibleHeight = 1.60f, GiantBodyRadius = 0.29f, GiantBodyHeight = 1.52f, GiantAimHeight = 0.85f;
        /// <summary>계단 높이는 지형 기준이라 크기와 상관없이 같다.</summary>
        public const float StepOffset = 0.25f;
        /// <summary>CharacterController는 이 여유만큼 바닥에서 떠서 선다(실측 2.0cm). 발이 바닥에 닿아 보이도록 Visual을 같은 만큼 내린다.</summary>
        public const float SkinWidth = 0.02f;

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
            var giantTuning = EnsureGiantTuning(tuning, log);
            BuildPrefab(controller, tuning, PrefabPath, VisibleHeight, BodyRadius, BodyHeight, AimHeight, layer, log);
            BuildPrefab(controller, giantTuning, GiantPrefabPath, GiantVisibleHeight, GiantBodyRadius, GiantBodyHeight, GiantAimHeight, layer, log);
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

        /// <summary>거대 아기 인형 수치. 없을 때만 만들고, 이미 있으면 조정한 값을 그대로 둔다. 적지 않은 값은 일반 인형과 같다.</summary>
        static BabyDollTuning EnsureGiantTuning(BabyDollTuning normal, StringBuilder log)
        {
            var t = AssetDatabase.LoadAssetAtPath<BabyDollTuning>(GiantTuningPath);
            if (t != null) return t;
            t = Object.Instantiate(normal);
            t.kind = BabyDollKind.Giant;
            t.maxHealth = 120;
            t.detectRange = 6f;
            t.loseRange = 10f;
            t.moveSpeed = 1.8f;
            t.turnSpeed = 240f;
            t.chaseCycle = 1.75f;
            t.damage = 20;
            t.windup = 0.8f;
            t.attackStartDistance = 1.7f;
            t.attackRange = 1.3f;
            t.swingDuration = 0.35f;
            t.swingCount = 3;
            t.recover = 1.2f;
            t.hitStun = 0.35f;
            t.knockbackScale = 0.3f;
            t.occlusionOriginHeight = 0.87f;
            t.swingSuperArmor = true;
            AssetDatabase.CreateAsset(t, GiantTuningPath);
            log.AppendLine("created " + GiantTuningPath);
            return t;
        }

        /// <summary>대기 클립 한 주기 동안 발끝(가장 낮은 정점)과 머리 끝(가장 높은 정점)의 평균 높이. 모델 루트 기준 m, 모델의 현재 배율 포함.</summary>
        public static (float feet, float top) MeasureIdle(GameObject model)
        {
            const int samples = 20;
            var clip = BabyDollImport.LoadClip("Idle");
            var skins = model.GetComponentsInChildren<SkinnedMeshRenderer>();
            var mesh = new Mesh();
            float feet = 0f, top = 0f;
            float floor = model.transform.position.y;
            for (int i = 0; i < samples; i++)
            {
                clip.SampleAnimation(model, clip.length * i / samples);
                float min = float.PositiveInfinity, max = float.NegativeInfinity;
                foreach (var s in skins)
                {
                    s.BakeMesh(mesh, true);
                    var toWorld = s.transform.localToWorldMatrix;
                    foreach (var v in mesh.vertices)
                    {
                        float y = toWorld.MultiplyPoint3x4(v).y - floor;
                        min = Mathf.Min(min, y);
                        max = Mathf.Max(max, y);
                    }
                }
                feet += min / samples;
                top += max / samples;
            }
            Object.DestroyImmediate(mesh);
            return (feet, top);
        }

        /// <summary>자세를 바꾸지 않은 별도 인스턴스로 재서, 저장할 프리팹에 측정 자세가 남지 않게 한다.</summary>
        static (float feet, float top) MeasureModel(GameObject model)
        {
            var probe = Object.Instantiate(model);
            try
            {
                var animator = probe.GetComponent<Animator>();
                if (animator == null) animator = probe.AddComponent<Animator>();
                animator.avatar = BabyDollImport.LoadAvatar();
                return MeasureIdle(probe);
            }
            finally { Object.DestroyImmediate(probe); }
        }

        static void BuildPrefab(AnimatorController controller, BabyDollTuning tuning, string path, float visibleHeight, float bodyRadius, float bodyHeight, float aimHeight, int layer, StringBuilder log)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(BabyDollImport.ModelPath);
            if (model == null) { log.AppendLine("Skipped prefab: model missing at " + BabyDollImport.ModelPath); return; }
            PlayerPrototypeBuilder.EnsureFolder("Assets/_Game/Prefabs/Enemies");
            var root = new GameObject(System.IO.Path.GetFileNameWithoutExtension(path));
            try
            {
                var health = root.AddComponent<EnemyHealth>();
                health.Configure(tuning.maxHealth);
                var healthData = new SerializedObject(health);
                healthData.FindProperty("aimHeight").floatValue = aimHeight;
                healthData.ApplyModifiedPropertiesWithoutUndo();
                var cc = root.AddComponent<CharacterController>();
                cc.radius = bodyRadius;
                cc.height = bodyHeight;
                cc.center = new Vector3(0f, bodyHeight * 0.5f, 0f);
                cc.stepOffset = StepOffset;
                cc.slopeLimit = 45f;
                cc.skinWidth = SkinWidth;
                cc.minMoveDistance = 0f;
                var ctrl = root.AddComponent<BabyDollController>();
                ctrl.Configure(tuning);
                var driver = root.AddComponent<BabyDollAnimatorDriver>();
                root.AddComponent<EnemyDeathFade>();

                var visual = (GameObject)PrefabUtility.InstantiatePrefab(model);
                visual.name = "Visual";
                visual.transform.SetParent(root.transform, false);
                var (feet, top) = MeasureModel(model);
                float scale = visibleHeight / (top - feet);
                visual.transform.localScale = Vector3.one * scale;
                float visualY = -feet * scale - SkinWidth;
                visual.transform.localPosition = new Vector3(0f, visualY, 0f);
                var animator = visual.GetComponent<Animator>();
                if (animator == null) animator = visual.AddComponent<Animator>();
                animator.runtimeAnimatorController = controller;
                animator.avatar = BabyDollImport.LoadAvatar();
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                foreach (var c in visual.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
                driver.Configure(ctrl, animator);
                foreach (var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;

                PrefabUtility.SaveAsPrefabAsset(root, path);
                log.AppendLine($"prefab {path}: layer {EnemyLayerName}({layer}), CC r {bodyRadius} h {bodyHeight}, HP {tuning.maxHealth}, idle feet {feet:F4} top {top:F4} -> scale {scale:F4}, visual y {visualY:F4}");
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
