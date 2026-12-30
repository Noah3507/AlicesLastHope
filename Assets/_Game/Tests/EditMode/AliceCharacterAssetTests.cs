using System.IO;
using System.Linq;
using AlicesLastHope.Dev;
using AlicesLastHope.Editor;
using AlicesLastHope.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace AlicesLastHope.Tests
{
    /// <summary>
    /// Step 8 정식 앨리스 에셋: 모델·Generic 아바타, 애니메이션 21종(길이·반복·바인딩·무기 곡선), 텍스처·재질,
    /// Player 프리팹 연결(무기 숨김·비교 도구), Animator 구성(기본 7종·Blend Tree·점프), 빌더 반복 실행 안전성.
    /// </summary>
    public sealed class AliceCharacterAssetTests
    {
        const string PlayerPrefabPath = "Assets/_Game/Prefabs/Player/Player.prefab";
        const string ControllerPath = "Assets/_Game/Animation/Player/PlayerLocomotion.controller";
        const string WeaponPath = "Alice/hips/spine/chest/upper_chest/shoulder.R/upper_arm.R/forearm.R/hand.R/weapon";

        // 적용 명세 3장: 파일, 프레임(60fps), 반복
        static readonly (string clip, int frames, bool loop)[] Expected =
        {
            ("ALC_Idle", 120, true), ("ALC_Walk_F", 60, true), ("ALC_Run_F", 44, true), ("ALC_Jump", 106, false),
            ("ALC_Jump_Run", 73, false), ("ALC_Fall", 48, true), ("ALC_Land", 72, false),
            ("ALC_Attack_01", 122, false), ("ALC_Attack_02", 84, false), ("ALC_Attack_03", 120, false),
            ("ALC_Dodge_F", 162, false), ("ALC_Dodge_B", 162, false), ("ALC_Dodge_L", 162, false), ("ALC_Dodge_R", 162, false),
            ("ALC_Dodge_FL", 162, false), ("ALC_Dodge_FR", 162, false), ("ALC_Dodge_BL", 162, false), ("ALC_Dodge_BR", 162, false),
            ("ALC_Hit_F", 84, false), ("ALC_Death", 376, false), ("ALC_Item_Heal", 96, false),
        };

        [Test]
        public void Model_IsGenericWithValidAvatar_RootHips_165cm_FacingPlusZ()
        {
            var mi = (ModelImporter)AssetImporter.GetAtPath(AliceCharacterImport.ModelPath);
            Assert.That(mi, Is.Not.Null);
            Assert.That(mi.animationType, Is.EqualTo(ModelImporterAnimationType.Generic));
            Assert.That(mi.avatarSetup, Is.EqualTo(ModelImporterAvatarSetup.CreateFromThisModel));
            Assert.That(mi.motionNodeName, Is.EqualTo("Alice/hips"));
            var avatar = AliceCharacterImport.LoadAvatar();
            Assert.That(avatar != null && avatar.isValid && !avatar.isHuman);

            var instance = (GameObject)Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(AliceCharacterImport.ModelPath));
            try
            {
                var renderers = instance.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                Assert.That(renderers.Length, Is.EqualTo(18), "18 meshes");
                int tris = renderers.Sum(r => r.sharedMesh.triangles.Length / 3);
                Assert.That(tris, Is.InRange(170000, 176000), "about 173k triangles (2026-12-24 model)");
                Assert.That(renderers.All(r => r.bones.Length == 146 && r.rootBone.name == "hips"));
                Assert.That(instance.transform.Find(WeaponPath), Is.Not.Null, "weapon bone path");
                float minY = float.MaxValue, maxY = float.MinValue;
                foreach (var r in renderers.Where(r => r.name != AliceCharacterImport.WeaponRendererName))
                {
                    var m = new Mesh();
                    r.BakeMesh(m, true);
                    foreach (var v in m.vertices) { float y = r.transform.TransformPoint(v).y; minY = Mathf.Min(minY, y); maxY = Mathf.Max(maxY, y); }
                    Object.DestroyImmediate(m);
                }
                Assert.That(maxY, Is.EqualTo(1.65f).Within(0.01f));
                Assert.That(minY, Is.EqualTo(0f).Within(0.01f), "origin at the soles");
                var foot = instance.transform.Find("Alice/hips/thigh.L/shin.L/foot.L");
                var toe = foot.Find("toe.L/toe.L_end");
                Assert.That(toe.position.z, Is.GreaterThan(foot.position.z + 0.1f), "faces +Z");
            }
            finally { Object.DestroyImmediate(instance); }
        }

        [Test]
        public void Animations_All21_LengthLoop_CopiedAvatar_AllCurvesBindToModel()
        {
            var avatar = AliceCharacterImport.LoadAvatar();
            var model = (GameObject)Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(AliceCharacterImport.ModelPath));
            try
            {
                Assert.That(AliceCharacterImport.AllClips.Count(), Is.EqualTo(21));
                foreach (var (name, frames, loop) in Expected)
                {
                    var mi = (ModelImporter)AssetImporter.GetAtPath(AliceCharacterImport.AnimationPath(name));
                    Assert.That(mi, Is.Not.Null, name);
                    Assert.That(mi.animationType, Is.EqualTo(ModelImporterAnimationType.Generic), name);
                    Assert.That(mi.avatarSetup, Is.EqualTo(ModelImporterAvatarSetup.CopyFromOther), name);
                    Assert.That(mi.sourceAvatar, Is.EqualTo(avatar), name);
                    Assert.That(mi.preserveHierarchy, Is.True, name + " keeps the Alice/ root so paths match the model");
                    Assert.That(AssetDatabase.LoadAllAssetsAtPath(AliceCharacterImport.AnimationPath(name)).OfType<Mesh>().Count(), Is.EqualTo(0), name + " has no duplicate mesh");
                    var clip = AliceCharacterImport.LoadClip(name);
                    Assert.That(clip, Is.Not.Null, name);
                    Assert.That(clip.frameRate, Is.EqualTo(60f), name);
                    Assert.That(clip.length * 60f, Is.EqualTo(frames).Within(0.01f), name + " frames");
                    Assert.That(AnimationUtility.GetAnimationClipSettings(clip).loopTime, Is.EqualTo(loop), name + " loop");
                    var bindings = AnimationUtility.GetCurveBindings(clip);
                    Assert.That(bindings.Length, Is.GreaterThan(700), name);
                    Assert.That(bindings.All(b => AnimationUtility.GetAnimatedObject(model, b) != null), name + ": every curve resolves on the model");
                }
            }
            finally { Object.DestroyImmediate(model); }
        }

        // Step 17에서 가져오기만 한 클립: 파일, 프레임(60fps), 반복
        static readonly (string clip, int frames, bool loop)[] Reserved =
        {
            ("ALC_Parry_Start", 36, false), ("ALC_Parry_Success", 26, false),
            ("ALC_LockOn_Walk_B", 60, true), ("ALC_LockOn_Walk_L", 60, true), ("ALC_LockOn_Walk_R", 60, true),
            ("ALC_CS_CupHop", 80, false), ("ALC_CS_CupRow", 96, false), ("ALC_CS_CushionFall", 48, false), ("ALC_CS_CushionLand", 50, false),
            ("ALC_CS_CushionLie", 40, false), ("ALC_CS_Drink", 96, false), ("ALC_CS_HoleLook", 160, false), ("ALC_CS_HolePeek", 130, false),
            ("ALC_CS_HoleSlip", 60, false), ("ALC_CS_Lie", 240, false), ("ALC_CS_LieLookRight", 240, false), ("ALC_CS_LookAround", 180, false),
            ("ALC_CS_RubEyes", 90, false), ("ALC_CS_SitIdle", 240, false), ("ALC_CS_SitReach", 70, false), ("ALC_CS_SitUp", 100, false),
        };

        [Test]
        public void ReservedClips_FitTheModel_ButAreNotUsedByTheGame()
        {
            var avatar = AliceCharacterImport.LoadAvatar();
            var model = (GameObject)Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(AliceCharacterImport.ModelPath));
            try
            {
                Assert.That(Reserved.Select(r => r.clip), Is.EquivalentTo(AliceCharacterImport.ReservedClips.Concat(AliceCharacterImport.CutsceneClips)));
                foreach (var (name, frames, loop) in Reserved)
                {
                    var mi = (ModelImporter)AssetImporter.GetAtPath(AliceCharacterImport.AnimationPath(name));
                    Assert.That(mi, Is.Not.Null, name);
                    Assert.That(mi.sourceAvatar, Is.EqualTo(avatar), name);
                    Assert.That(mi.preserveHierarchy, Is.True, name);
                    var clip = AliceCharacterImport.LoadClip(name);
                    Assert.That(clip.length * 60f, Is.EqualTo(frames).Within(0.01f), name + " frames");
                    Assert.That(AnimationUtility.GetAnimationClipSettings(clip).loopTime, Is.EqualTo(loop), name + " loop");
                    Assert.That(AnimationUtility.GetCurveBindings(clip).All(b => AnimationUtility.GetAnimatedObject(model, b) != null), name + ": every curve resolves on the model");
                }
            }
            finally { Object.DestroyImmediate(model); }
            var used = AssetDatabase.GetDependencies(new[] { ControllerPath, PlayerPrototypeBuilder.PlayerPrefabPath }, true);
            Assert.That(used.Where(p => p.StartsWith(AliceCharacterImport.CutsceneFolder) || p.StartsWith(AliceCharacterImport.HairFolder)), Is.Empty);
            Assert.That(AliceCharacterImport.ReservedClips.Select(AliceCharacterImport.AnimationPath).Intersect(used), Is.Empty, "parry and lock-on walk stay unconnected");
        }

        [Test]
        public void HairStages_ShareTheAvatar_AndTheProjectHairMaterial()
        {
            var hair = AssetDatabase.LoadAssetAtPath<Material>(AliceCharacterImport.MaterialFolder + "/M_Hair.mat");
            for (int stage = 1; stage <= AliceCharacterImport.HairStageCount; stage++)
            {
                string path = AliceCharacterImport.HairPath(stage);
                var mi = (ModelImporter)AssetImporter.GetAtPath(path);
                Assert.That(mi, Is.Not.Null, path);
                Assert.That(mi.sourceAvatar, Is.EqualTo(AliceCharacterImport.LoadAvatar()), path);
                Assert.That(mi.importAnimation, Is.False, path);
                var renderers = AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentsInChildren<Renderer>(true);
                Assert.That(renderers, Is.Not.Empty, path);
                Assert.That(renderers.SelectMany(r => r.sharedMaterials), Is.All.EqualTo(hair), path);
            }
        }

        [Test]
        public void Model_UsesTheExistingMaterials_EvenWhenTheFbxNamesHaveASuffix()
        {
            Assert.That(AliceCharacterImport.MaterialName("M_Neck.001"), Is.EqualTo("M_Neck"));
            Assert.That(AliceCharacterImport.MaterialName("M_Neck"), Is.EqualTo("M_Neck"));
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(AliceCharacterImport.ModelPath);
            foreach (var m in model.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials))
            {
                Assert.That(m, Is.Not.Null);
                Assert.That(Path.GetDirectoryName(AssetDatabase.GetAssetPath(m)).Replace('\\', '/'), Is.EqualTo(AliceCharacterImport.MaterialFolder), m.name);
            }
            Assert.That(Directory.GetFiles(AliceCharacterImport.MaterialFolder, "*.0*.mat"), Is.Empty, "no duplicate material is created for a suffixed name");
        }

        [Test]
        public void Animations_RootMotionBakeSettings_PerSpec_JumpYExtracted()
        {
            foreach (var name in AliceCharacterImport.AllClips)
            {
                var c = ((ModelImporter)AssetImporter.GetAtPath(AliceCharacterImport.AnimationPath(name))).clipAnimations.Single();
                bool attack = name.StartsWith("ALC_Attack"), dodge = name.StartsWith("ALC_Dodge"), jump = name == "ALC_Jump" || name == "ALC_Jump_Run";
                Assert.That(c.lockRootRotation, Is.EqualTo(!dodge), name + " rotation bake");
                Assert.That(c.lockRootHeightY, Is.True, name + " Y bake per spec (jump lift is removed by the in-place derived clips, request 11.4)");
                _ = jump;
                Assert.That(c.lockRootPositionXZ, Is.EqualTo(!(attack || dodge)), name + " XZ bake (attack/dodge keep XZ root motion data for Step 9)");
            }
            // 공격·회피는 원본 이동 정보가 남아 있다(Step 9용). 기본 이동 클립은 제자리.
            Assert.That(AliceCharacterImport.LoadClip("ALC_Dodge_F").averageSpeed.z, Is.GreaterThan(0.3f));
            Assert.That(AliceCharacterImport.LoadClip("ALC_Attack_02").averageSpeed.z, Is.GreaterThan(0.3f));
            foreach (var name in new[] { "ALC_Idle", "ALC_Walk_F", "ALC_Run_F", "ALC_Fall", "ALC_Land" })
                Assert.That(AliceCharacterImport.LoadClip(name).averageSpeed.magnitude, Is.LessThan(0.01f), name + " in place");
        }

        [Test]
        public void InPlaceJumpClips_RemoveClipLiftOnlyInAirWindow_OtherCurvesUnchanged()
        {
            var model = (GameObject)Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(AliceCharacterImport.ModelPath));
            try
            {
                var t = model.transform;
                var feet = new[] { t.Find("Alice/hips/thigh.L/shin.L/foot.L"), t.Find("Alice/hips/thigh.R/shin.R/foot.R") };
                var toes = new[] { feet[0].Find("toe.L/toe.L_end"), feet[1].Find("toe.R/toe.R_end") };
                float Sole() => Mathf.Min(Mathf.Min(toes[0].position.y, toes[1].position.y), Mathf.Min(feet[0].position.y, feet[1].position.y) - 0.12f);
                AliceCharacterImport.LoadClip("ALC_Idle").SampleAnimation(model, 0f);
                float reference = Sole();
                foreach (var (name, takeoff, land) in AliceCharacterImport.JumpAirWindows)
                {
                    var src = AliceCharacterImport.LoadClip(name);
                    var derived = AliceCharacterImport.LoadInPlaceJump(name);
                    Assert.That(derived, Is.Not.Null, name);
                    Assert.That(derived.length, Is.EqualTo(src.length).Within(1e-3f), name);
                    var srcBindings = AnimationUtility.GetCurveBindings(src);
                    Assert.That(AnimationUtility.GetCurveBindings(derived).Length, Is.EqualTo(srcBindings.Length), name);
                    float srcLift = 0f, derivedLift = 0f;
                    for (int f = takeoff; f <= land; f++)
                    {
                        src.SampleAnimation(model, f / 60f); srcLift = Mathf.Max(srcLift, Sole() - reference);
                        derived.SampleAnimation(model, f / 60f); derivedLift = Mathf.Max(derivedLift, Sole() - reference);
                    }
                    TestContext.WriteLine($"{name}: lowest foot lift in air window source {srcLift:F3} m -> derived {derivedLift:F3} m");
                    // 공중 구간 경계에서 hips Y가 튀지 않는다: 파생 클립의 프레임당 변화가 원본의 최대 프레임당 변화보다 크게 늘지 않는다.
                    var hipsBinding = HipsYBinding(src);
                    var srcHips = AnimationUtility.GetEditorCurve(src, hipsBinding);
                    var derivedHips = AnimationUtility.GetEditorCurve(derived, hipsBinding);
                    int total = Mathf.RoundToInt(src.length * 60f);
                    float srcStep = 0f, derivedStep = 0f;
                    for (int f = 1; f <= total; f++)
                    {
                        srcStep = Mathf.Max(srcStep, Mathf.Abs(srcHips.Evaluate(f / 60f) - srcHips.Evaluate((f - 1) / 60f)));
                        derivedStep = Mathf.Max(derivedStep, Mathf.Abs(derivedHips.Evaluate(f / 60f) - derivedHips.Evaluate((f - 1) / 60f)));
                    }
                    TestContext.WriteLine($"{name}: max hips Y step per frame source {srcStep:F4} m, derived {derivedStep:F4} m");
                    Assert.That(derivedStep, Is.LessThanOrEqualTo(Mathf.Max(srcStep, 0.03f) + 1e-4f), name + " no hips pop at the air window edges");
                    Assert.That(srcLift, Is.GreaterThan(0.2f), name + " source clip contains its own lift");
                    Assert.That(derivedLift, Is.LessThan(0.02f), name + " derived clip keeps the lowest foot at the capsule bottom");
                    foreach (var b in srcBindings)
                    {
                        var a = AnimationUtility.GetEditorCurve(src, b);
                        var d = AnimationUtility.GetEditorCurve(derived, b);
                        Assert.That(d, Is.Not.Null, b.path + b.propertyName);
                        bool hipsY = b.path == AliceCharacterImport.HipsPath && b.propertyName == "m_LocalPosition.y";
                        foreach (int f in new[] { 0, takeoff - 1, (takeoff + land) / 2, land + 1, Mathf.RoundToInt(src.length * 60f) })
                        {
                            float tt = f / 60f;
                            bool inWindow = f >= takeoff && f <= land;
                            if (hipsY && inWindow) Assert.That(d.Evaluate(tt), Is.LessThanOrEqualTo(a.Evaluate(tt) + 1e-4f));
                            else Assert.That(d.Evaluate(tt), Is.EqualTo(a.Evaluate(tt)).Within(1e-3f), $"{name} {b.path}.{b.propertyName} f{f}");
                        }
                    }
                }
            }
            finally { Object.DestroyImmediate(model); }
        }

        static EditorCurveBinding HipsYBinding(AnimationClip clip) =>
            AnimationUtility.GetCurveBindings(clip).Single(b => b.path == AliceCharacterImport.HipsPath && b.propertyName == "m_LocalPosition.y");

        [Test]
        public void WeaponScaleCurves_VisibleOnlyInAttacks()
        {
            foreach (var name in AliceCharacterImport.AllClips)
            {
                var clip = AliceCharacterImport.LoadClip(name);
                var scale = AnimationUtility.GetCurveBindings(clip).Where(b => b.path == WeaponPath && b.propertyName.StartsWith("m_LocalScale")).ToArray();
                Assert.That(scale.Length, Is.EqualTo(3), name + " has weapon scale curves");
                float expected = name.StartsWith("ALC_Attack") ? 1f : 0f;
                foreach (var b in scale)
                    foreach (var k in AnimationUtility.GetEditorCurve(clip, b).keys)
                        Assert.That(k.value, Is.EqualTo(expected).Within(1e-4f), $"{name} {b.propertyName}");
            }
        }

        [Test]
        public void TexturesAndMaterials_UrpLit_NormalMaps_FadeCompatible_NoMissing()
        {
            var textures = Directory.GetFiles(AliceCharacterImport.TextureFolder, "*.png");
            Assert.That(textures.Length, Is.EqualTo(22));
            foreach (var path in textures)
            {
                var ti = (TextureImporter)AssetImporter.GetAtPath(path.Replace('\\', '/'));
                bool normal = path.EndsWith("_Normal.png");
                Assert.That(ti.textureType, Is.EqualTo(normal ? TextureImporterType.NormalMap : TextureImporterType.Default), path);
                Assert.That(ti.sRGBTexture, Is.EqualTo(!normal), path);
            }
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(AliceCharacterImport.ModelPath);
            var mats = model.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).Distinct().ToArray();
            Assert.That(mats.Length, Is.EqualTo(13));
            foreach (var m in mats)
            {
                Assert.That(m, Is.Not.Null);
                Assert.That(AssetDatabase.GetAssetPath(m), Does.StartWith(AliceCharacterImport.MaterialFolder), m.name + " remapped to project material");
                Assert.That(m.shader.name, Is.EqualTo("Universal Render Pipeline/Lit"), m.name);
                Assert.That(m.HasProperty("_Surface") && m.HasProperty("_BaseColor"), m.name + " supports CameraProximityFade");
                Assert.That(m.GetFloat("_Surface"), Is.EqualTo(0f), m.name + " opaque");
                Assert.That(m.GetTexture("_BaseMap"), Is.Not.Null, m.name + " base color");
                string key = m.name.Substring(2);
                bool hasNormal = File.Exists($"{AliceCharacterImport.TextureFolder}/T_{key}_Normal.png");
                Assert.That(m.GetTexture("_BumpMap") != null, Is.EqualTo(hasNormal), m.name + " normal map");
                Assert.That(m.IsKeywordEnabled("_NORMALMAP"), Is.EqualTo(hasNormal), m.name + " normal keyword");
            }
        }

        [Test]
        public void PlayerPrefab_UsesAlice_WeaponHidden_CompareToolWired_NoLegacyModel()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            var visual = prefab.transform.Find("Visual");
            var model = visual.Find(PlayerPrototypeBuilder.ModelInstanceName);
            Assert.That(model, Is.Not.Null);
            Assert.That(PrefabUtility.GetCorrespondingObjectFromSource(model.gameObject), Is.EqualTo(AssetDatabase.LoadAssetAtPath<GameObject>(AliceCharacterImport.ModelPath)));
            Assert.That(visual.childCount, Is.EqualTo(1), "only the Alice model under Visual");
            Assert.That(model.localPosition, Is.EqualTo(Vector3.zero));
            Assert.That(model.localRotation, Is.EqualTo(Quaternion.identity));
            Assert.That(visual.localScale.x, Is.EqualTo(1f).Within(0.001f), "Alice is authored at 1.65 m");

            var animator = model.GetComponent<Animator>();
            Assert.That(animator.runtimeAnimatorController, Is.EqualTo(AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath)));
            Assert.That(animator.avatar, Is.EqualTo(AliceCharacterImport.LoadAvatar()));
            Assert.That(animator.applyRootMotion, Is.False);
            Assert.That(animator.cullingMode, Is.EqualTo(AnimatorCullingMode.AlwaysAnimate));
            var bridge = visual.GetComponent<PlayerAnimatorBridge>();
            Assert.That(bridge.Animator, Is.EqualTo(animator));

            var weapon = visual.GetComponent<PlayerWeaponVisual>();
            Assert.That(weapon, Is.Not.Null);
            Assert.That(weapon.Visible, Is.False, "Step 8: always hidden");
            Assert.That(weapon.Renderers.Count, Is.EqualTo(1));
            Assert.That(weapon.Renderers[0].name, Is.EqualTo("Teaspoon"));
            Assert.That(weapon.Renderers[0].transform.IsChildOf(model));
            Assert.That(prefab.GetComponentsInChildren<PlayerWeaponVisual>(true).Length, Is.EqualTo(1), "one owner of weapon visibility");

            var compare = visual.GetComponent<DevLocomotionCompare>();
            Assert.That(compare, Is.Not.Null);
            var so = new SerializedObject(compare);
            Assert.That(so.FindProperty("bridge").objectReferenceValue, Is.EqualTo(bridge));
            Assert.That(so.FindProperty("variantB").objectReferenceValue, Is.EqualTo(AssetDatabase.LoadAssetAtPath<AnimatorController>(PlayerPrototypeBuilder.WalkCompareControllerPath)));

            foreach (var c in prefab.GetComponentsInChildren<Component>(true)) Assert.That(c, Is.Not.Null, "no missing scripts");
            Assert.That(prefab.GetComponentsInChildren<Animator>(true).Length, Is.EqualTo(1));
            string yaml = File.ReadAllText(PlayerPrefabPath);
            Assert.That(yaml, Does.Not.Contain("Quaternius"));
        }

        [Test]
        public void Controller_SevenBaseClips_WalkAndRunBlendTree_JumpStates_PlusStep9CombatClips()
        {
            var ac = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            var sm = ac.layers[0].stateMachine;
            AnimatorState S(string n) => sm.states.Single(s => s.state.name == n).state;
            Assert.That(sm.defaultState.name, Is.EqualTo("Locomotion"));
            var tree = (BlendTree)S("Locomotion").motion;
            var expected = new (string clip, float threshold, float timeScale)[]
            {
                ("ALC_Idle", 0f, 1f), ("ALC_Walk_F_Graceful", 1.2f, 0.75f), ("ALC_Walk_F_Graceful", 1.6f, 1f), ("ALC_Run_F", 6f, 1f), // Step 16-1 사용자 최종 선택
            };
            Assert.That(tree.blendParameter, Is.EqualTo("Speed"));
            Assert.That(tree.children.Length, Is.EqualTo(expected.Length));
            for (int i = 0; i < expected.Length; i++)
            {
                Assert.That(tree.children[i].motion.name, Is.EqualTo(expected[i].clip));
                Assert.That(tree.children[i].threshold, Is.EqualTo(expected[i].threshold).Within(0.01f));
                Assert.That(tree.children[i].timeScale, Is.EqualTo(expected[i].timeScale).Within(0.01f));
            }
            Assert.That(S("JumpStart").motion, Is.EqualTo(AliceCharacterImport.LoadInPlaceJump("ALC_Jump")));
            // 점프 배속 = 공중 구간 프레임 ÷ 60 ÷ Player 프리팹이 실제로 쓰는 튜닝의 체공 시간(조작감 튜닝 후 Apply를 다시 해야 맞는다)
            var prefabTuning = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath).GetComponent<PlayerController>().Tuning;
            Assert.That(S("JumpStart").speed, Is.EqualTo(30f / 60f / prefabTuning.jumpAirTime).Within(1e-3f), "jump speed matches the prefab tuning air time");
            Assert.That(S("JumpRun").speed, Is.EqualTo(36f / 60f / prefabTuning.jumpAirTime).Within(1e-3f), "jump run speed matches the prefab tuning air time");
            Assert.That(S("JumpStart").speed, Is.EqualTo(0.714f).Within(0.01f));
            Assert.That(S("JumpRun").motion, Is.EqualTo(AliceCharacterImport.LoadInPlaceJump("ALC_Jump_Run")));
            Assert.That(S("JumpRun").speed, Is.EqualTo(0.857f).Within(0.01f));
            Assert.That(S("Airborne").motion.name, Is.EqualTo("ALC_Fall"));
            Assert.That(S("Land").motion.name, Is.EqualTo("ALC_Land"));
            var any = sm.anyStateTransitions;
            Assert.That(any.Single(t => t.destinationState.name == "JumpStart").offset, Is.EqualTo(41f / 106f).Within(1e-3f), "starts at takeoff frame 41");
            Assert.That(any.Single(t => t.destinationState.name == "JumpRun").offset, Is.EqualTo(10f / 73f).Within(1e-3f), "starts at takeoff frame 10");

            var used = ac.animationClips.Select(c => c.name).Distinct().OrderBy(n => n).ToArray();
            var expectedClips = AliceCharacterImport.LocomotionClips.Select(n => n == "ALC_Jump" || n == "ALC_Jump_Run" ? n + "_InPlace" : n == "ALC_Walk_F" ? n + "_Graceful" : n)
                // Step 9: 공격 3종·앞/뒤 회피는 제자리 파생, 피격·사망·회복은 원본. 측면·대각선 회피 6종은 연결하지 않는다.
                .Concat(new[] { "ALC_Attack_01_InPlace", "ALC_Attack_02_InPlace", "ALC_Attack_03_InPlace", "ALC_Dodge_F_InPlace", "ALC_Dodge_B_InPlace", "ALC_Hit_F", "ALC_Death", "ALC_Item_Heal" });
            Assert.That(used, Is.EquivalentTo(expectedClips), "the 7 base motions (Step 8, jumps via in-place derived clips) plus the Step 9 combat clips");
            foreach (var c in ac.animationClips) Assert.That(AssetDatabase.GetAssetPath(c), Does.StartWith(AliceCharacterImport.AnimationFolder));

            var b = AssetDatabase.LoadAssetAtPath<AnimatorController>(PlayerPrototypeBuilder.WalkCompareControllerPath);
            var bTree = (BlendTree)b.layers[0].stateMachine.states.Single(s => s.state.name == "Locomotion").state.motion;
            // 비교 컨트롤러 = Step 15까지의 이동 표시
            Assert.That(bTree.children.Select(c => c.motion.name), Is.EqualTo(new[] { "ALC_Idle", "ALC_Walk_F", "ALC_Run_F", "ALC_Run_F" }));
            Assert.That(bTree.children[2].threshold, Is.EqualTo(3.5f).Within(0.01f));
            Assert.That(bTree.children[2].timeScale, Is.EqualTo(1.25f).Within(0.01f));
            Assert.That(bTree.children[3].timeScale, Is.EqualTo(1.6f).Within(0.01f));
        }

        [Test]
        public void GracefulWalk_StaysCloseToTheSourcePosture()
        {
            var src = AliceCharacterImport.LoadClip("ALC_Walk_F");
            var walk = AliceCharacterImport.LoadGracefulWalk();
            Assert.That(walk, Is.Not.Null);
            Assert.That(walk.length, Is.EqualTo(src.length).Within(1e-3f));
            Assert.That(AnimationUtility.GetAnimationClipSettings(walk).loopTime, Is.True);
            Assert.That(PlayerMotionAnalysis.MeasureGait(walk).speed, Is.InRange(1.45f, 1.6f));
            Assert.That(PlayerMotionAnalysis.PoseGap(walk, 0f, walk, walk.length).meters, Is.LessThan(0.01f), "loop start and end meet");
            var a = PlayerMotionAnalysis.MeasureHips(walk);
            var wide = PlayerMotionAnalysis.MeasureHips(AliceCharacterImport.LoadStrideWalk());
            Assert.That(a.high - a.low, Is.LessThan((wide.high - wide.low) * 0.8f), "less bobbing than the wide clip");
            Assert.That(a.step, Is.LessThan(0.006f), "hips do not jerk between frames");
            var (sink, rise) = PlayerMotionAnalysis.MeasureSoleError(walk, src);
            Assert.That(sink, Is.LessThan(0.003f), "feet do not sink into the floor");
            Assert.That(rise, Is.LessThan(0.008f), "feet do not float");
        }

        [Test]
        public void StrideRun_WiderSteps_KeepsTimingFloorAndHipMotion()
        {
            var src = AliceCharacterImport.LoadClip("ALC_Run_F");
            var stride = AliceCharacterImport.LoadStrideRun();
            Assert.That(stride, Is.Not.Null);
            Assert.That(AssetDatabase.GetAssetPath(src), Does.EndWith(".fbx"), "source clip still comes from the untouched FBX");
            Assert.That(stride.length, Is.EqualTo(src.length).Within(1e-3f));
            Assert.That(AnimationUtility.GetAnimationClipSettings(stride).loopTime, Is.True);
            // 보폭 = 발목이 앞뒤로 오가는 거리. Step 17 원본은 앞꿈치로 버티는 구간이 길어 디딘 동안의 평균 속도가 보폭만큼 늘지 않으므로 보폭을 직접 잰다.
            float stepRatio = StepLength(stride) / StepLength(src), speedRatio = PlayerMotionAnalysis.MeasureGait(stride).speed / PlayerMotionAnalysis.MeasureGait(src).speed;
            TestContext.WriteLine($"step length x{stepRatio:F3}, planted foot speed x{speedRatio:F3}");
            Assert.That(stepRatio, Is.InRange(1.2f, 1.45f));
            Assert.That(speedRatio, Is.GreaterThan(1.05f));
            Assert.That(PlayerMotionAnalysis.PoseGap(stride, 0f, stride, stride.length).meters, Is.LessThan(0.01f), "loop start and end meet");
            var a = PlayerMotionAnalysis.MeasureHips(src);
            var b = PlayerMotionAnalysis.MeasureHips(stride);
            TestContext.WriteLine($"hips source {a} stride {b}");
            Assert.That(b.step, Is.LessThan(a.step + 0.002f), "hips do not jerk between frames");
            Assert.That(a.low - b.low, Is.LessThan(0.03f), "hips stay close to the source height");
        }

        static float StepLength(AnimationClip clip)
        {
            var model = (GameObject)Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(AliceCharacterImport.ModelPath));
            try
            {
                var foot = model.transform.Find("Alice/hips/thigh.L/shin.L/foot.L");
                float min = float.MaxValue, max = float.MinValue;
                for (int f = 0; f <= Mathf.RoundToInt(clip.length * 60f); f++)
                {
                    clip.SampleAnimation(model, f / 60f);
                    min = Mathf.Min(min, foot.position.z); max = Mathf.Max(max, foot.position.z);
                }
                return max - min;
            }
            finally { Object.DestroyImmediate(model); }
        }

        [Test]
        public void CompareController_HoldsTheRequestedWalkAndRunCandidates()
        {
            var ac = AssetDatabase.LoadAssetAtPath<AnimatorController>(PlayerPrototypeBuilder.RunCompareControllerPath);
            var tree = (BlendTree)ac.layers[0].stateMachine.states.Single(s => s.state.name == "Locomotion").state.motion;
            Assert.That(tree.children.Length, Is.EqualTo(DevLocomotionCompare.WalkCandidates.Length));
            for (int w = 0; w < tree.children.Length; w++)
            {
                var speeds = ((BlendTree)tree.children[w].motion).children;
                var (clip, speed, rate, name) = DevLocomotionCompare.WalkCandidates[w];
                Assert.That(speeds[2].motion.name, Is.EqualTo(clip == DevLocomotionCompare.WalkClip.Graceful ? "ALC_Walk_F_Graceful" : clip == DevLocomotionCompare.WalkClip.Wide ? "ALC_Walk_F_Stride" : "ALC_Walk_F"));
                Assert.That(speeds[2].threshold, Is.EqualTo(speed).Within(1e-4f), "display follows the candidate walk speed");
                Assert.That(speeds[2].timeScale, Is.EqualTo(rate).Within(1e-4f));
                Assert.That(name, Does.Contain(speed.ToString("F1")).And.Contain("×" + speeds[2].timeScale.ToString("0.0#")), "label matches the real playback");
            }
            var runs = (BlendTree)((BlendTree)tree.children[0].motion).children.Last().motion;
            Assert.That(runs.children.Select(c => (c.motion.name, System.Math.Round(c.timeScale, 2))), Is.EqualTo(new[]
            {
                ("ALC_Run_F", 1.0), ("ALC_Run_F", 1.25), ("ALC_Run_F_Stride", 1.25), ("ALC_Run_F_Stride", 1.4),
            }));
            Assert.That(runs.children.Select(c => c.threshold), Is.EqualTo(new[] { 0f, 1f, 2f, 3f }));
            Assert.That(DevLocomotionCompare.RunCandidateNames.Length, Is.EqualTo(runs.children.Length));
            Assert.That(PlayerMotionAnalysis.MeasureControllerFootSpeed(PlayerPrototypeBuilder.RunCompareControllerPath, 6f, 0),
                Is.EqualTo(PlayerMotionAnalysis.MeasureControllerFootSpeed(ControllerPath, 6f)).Within(0.1f), "candidate 0 looks like the game");
        }

        /// <summary>비교 키가 Editor의 Ctrl+Shift 단축키와 겹치지 않는지 본다(Ctrl+Shift+C는 콘솔을 연다). 9는 저장된 선택 불러오기와 겹치지만 저장한 선택이 없으면 아무 일도 없다.</summary>
        [Test]
        public void CompareKeys_AreFreeInTheEditor()
        {
            var shortcuts = UnityEditor.ShortcutManagement.ShortcutManager.instance;
            var used = shortcuts.GetAvailableShortcutIds().SelectMany(id => shortcuts.GetShortcutBinding(id).keyCombinationSequence.Select(k => (id, k)))
                .Where(x => x.k.action && x.k.shift && !x.k.alt).ToArray();
            Assert.That(used.Any(x => x.k.keyCode == KeyCode.C), Is.True, "the check sees the console shortcut");
            foreach (var key in new[] { DevLocomotionCompare.GetUpKey, DevLocomotionCompare.ImpactKey, DevLocomotionCompare.MovementKey, DevLocomotionCompare.EnemyKey, DevLocomotionCompare.RunKey, DevLocomotionCompare.WalkKey, DevLocomotionCompare.CameraKey })
            {
                var code = (KeyCode)System.Enum.Parse(typeof(KeyCode), key.ToString());
                Assert.That(used.Where(x => x.k.keyCode == code).Select(x => x.id), Is.Empty, "Ctrl+Shift+" + key);
            }
        }

        [Test]
        public void StrideWalk_WiderSteps_SameTimingAndFloor_LoopsWithoutAJump()
        {
            var src = AliceCharacterImport.LoadClip("ALC_Walk_F");
            var stride = AliceCharacterImport.LoadStrideWalk();
            Assert.That(stride, Is.Not.Null);
            Assert.That(AssetDatabase.GetAssetPath(src), Does.EndWith(".fbx"), "source clip still comes from the untouched FBX");
            Assert.That(stride.length, Is.EqualTo(src.length).Within(1e-3f));
            Assert.That(AnimationUtility.GetAnimationClipSettings(stride).loopTime, Is.True);
            var a = PlayerMotionAnalysis.MeasureGait(src);
            var b = PlayerMotionAnalysis.MeasureGait(stride);
            TestContext.WriteLine(a + "\n" + b);
            Assert.That(b.speed / a.speed, Is.InRange(1.15f, 1.35f), "steps about a quarter wider");
            Assert.That(PlayerMotionAnalysis.PoseGap(stride, 0f, stride, stride.length).meters, Is.LessThan(0.01f), "loop start and end meet");
        }

        [Test]
        public void WalkAndRun_PlantedFootSpeed_StaysCloseToTheMovementSpeed()
        {
            var report = new System.Text.StringBuilder("planted foot speed (new / Step 15):");
            foreach (var (speed, maxSlip) in new[] { (1.2f, 0.15f), (1.6f, 0.15f), (6f, 0.6f) }) // 6m/s: 사용자가 미끄러짐(약 55%)을 알고 원본 x1.0을 선택(후속 개선 Q-143)
            {
                float now = PlayerMotionAnalysis.MeasureControllerFootSpeed(ControllerPath, speed);
                float before = PlayerMotionAnalysis.MeasureControllerFootSpeed(PlayerPrototypeBuilder.WalkCompareControllerPath, speed);
                report.Append($" {speed:F1} m/s: {now:F2} / {before:F2};");
                Assert.That(Mathf.Abs(now - speed) / speed, Is.LessThan(maxSlip), $"foot slip at {speed} m/s (foot {now:F2})");
            }
            TestContext.WriteLine(report.ToString());
        }

        [Test]
        public void Builder_ApplyAliceModel_IsIdempotent()
        {
            string[] paths =
            {
                PlayerPrefabPath, ControllerPath, PlayerPrototypeBuilder.WalkCompareControllerPath, PlayerPrototypeBuilder.RunCompareControllerPath,
                AliceCharacterImport.ModelPath + ".meta", AliceCharacterImport.AnimationPath("ALC_Jump") + ".meta",
                AliceCharacterImport.StrideWalkPath, AliceCharacterImport.StrideRunPath, AliceCharacterImport.GracefulWalkPath, PlayerPrototypeBuilder.CameraRigPrefabPath, AliceCharacterImport.InPlaceJumpPath("ALC_Jump"), AliceCharacterImport.InPlaceJumpPath("ALC_Jump_Run"),
                // Step 9: 전투 제자리 파생 클립과 전투 조정 데이터도 반복 적용에 바뀌지 않는다
                AliceCharacterImport.InPlaceCombatPath("ALC_Attack_01"), AliceCharacterImport.InPlaceCombatPath("ALC_Attack_02"), AliceCharacterImport.InPlaceCombatPath("ALC_Attack_03"),
                AliceCharacterImport.InPlaceCombatPath("ALC_Dodge_F"), AliceCharacterImport.InPlaceCombatPath("ALC_Dodge_B"), PlayerPrototypeBuilder.CombatTuningPath,
            };
            var before = paths.Select(File.ReadAllBytes).ToArray();
            var guid = AssetDatabase.AssetPathToGUID(ControllerPath);
            string log = PlayerPrototypeBuilder.ApplyAliceModel();
            TestContext.WriteLine(log);
            for (int i = 0; i < paths.Length; i++)
                Assert.That(File.ReadAllBytes(paths[i]), Is.EqualTo(before[i]), paths[i] + " unchanged by a repeated apply");
            Assert.That(AssetDatabase.AssetPathToGUID(ControllerPath), Is.EqualTo(guid));
            Assert.That(log, Does.Contain("Controller already current"));
            Assert.That(log, Does.Contain("Player prefab already uses the Alice model"));
        }
    }
}
