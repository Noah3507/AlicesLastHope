using System.IO;
using System.Text;
using AliceProto;
using AlicesLastHope.Enemies;
using UnityEditor;
using UnityEngine;

namespace AlicesLastHope.Editor
{
    /// <summary>
    /// 기획자의 유니콘 보스 프리팹에서 게임용 Variant를 만든다(Step 21-1). 원본 프리팹과 값은 그대로 두고, 바꾼 값은 모두 이 Variant에만 있다.
    /// 괄호 안은 원본 값이다. 바꾼 이유는 Docs/Systems/UnicornBoss.md.
    /// </summary>
    public static class UnicornBossBuilder
    {
        public const string SourceGuid = "0361afcafb0c84e00998aee27b535239";
        public const string VariantPath = "Assets/_Game/Prefabs/Enemies/UnicornBoss.prefab";
        public const string WarningMaterialPath = "Assets/_Game/Art/Combat/Materials/M_BossGroundWarning.mat";
        const string WarningShader = "AlicesLastHope/GroundWarning";

        public const int MaxHp = 400;             // (120) [임시] 후보 300 / 500
        public const float DashWarn = 0.8f;       // (0.3) [임시]
        public const float DashAimLock = 0.25f;   // (없음) [임시]
        public const float WallDaze = 0.8f;       // (0.5) [임시]
        public const float WakeWarn = 0.8f;       // (없음) [임시] 기상 회전 바닥 예고

        [MenuItem("AlicesLastHope/Dev/Enemies/Build Unicorn Boss (Variant, Warning Material)")]
        static void BuildMenu() => Debug.Log("[UnicornBossBuilder]\n" + Build());

        public static string Build()
        {
            var log = new StringBuilder();
            string sourcePath = AssetDatabase.GUIDToAssetPath(SourceGuid);
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(sourcePath);
            if (source == null) throw new FileNotFoundException("Missing unicorn boss prototype prefab", SourceGuid);
            int layer = LayerMask.NameToLayer(BabyDollBuilder.EnemyLayerName);
            if (layer < 0) throw new System.InvalidOperationException("Layer 'Enemy' is missing");
            var material = EnsureMaterial();

            var root = (GameObject)PrefabUtility.InstantiatePrefab(source);
            try
            {
                root.name = Path.GetFileNameWithoutExtension(VariantPath);
                root.transform.position = Vector3.zero;
                Object.DestroyImmediate(root.GetComponent<UnicornBossTestKeys>()); // 조합키 없는 시험용 숫자키와 화면
                root.layer = layer; // 원본이 피격 상자를 만들 때 이 레이어를 따른다
                var boss = root.GetComponent<UnicornBoss>();
                boss.maxHp = MaxHp;
                boss.dashWarn = DashWarn;
                boss.dashAimLock = DashAimLock;
                boss.wallDaze = WallDaze;
                boss.wakeWarnTime = WakeWarn;
                boss.hitBoxTrigger = false; // 앨리스의 공격은 트리거를 무시한다
                boss.applyHitKnock = false; // 피해로 밀리는 것은 기존 피격 시스템만
                root.GetComponent<UnicornBossFX>().shakeCamera = false; // 카메라를 직접 움직여 게임 카메라와 겹친다
                root.AddComponent<UnicornBossWarnings>().Configure(boss, material);
                GiantRoomInteractionBuilder.Set(root.AddComponent<UnicornBossLink>(), ("boss", boss));
                PlayerPrototypeBuilder.EnsureFolder(Path.GetDirectoryName(VariantPath).Replace('\\', '/'));
                PrefabUtility.SaveAsPrefabAsset(root, VariantPath);
                log.AppendLine($"variant {VariantPath}: HP {boss.maxHp}, dash {boss.dashDamage} warn {boss.dashWarn} lock {boss.dashAimLock} wall {boss.wallDaze}, scale {boss.bossScale}");
            }
            finally { Object.DestroyImmediate(root); }
            return log.ToString();
        }

        static Material EnsureMaterial()
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(WarningMaterialPath);
            if (m != null) return m;
            var shader = Shader.Find(WarningShader);
            if (shader == null) throw new System.InvalidOperationException("Missing shader " + WarningShader);
            m = new Material(shader);
            AssetDatabase.CreateAsset(m, WarningMaterialPath);
            return m;
        }
    }
}
