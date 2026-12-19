using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AlicesLastHope.Editor
{
    /// <summary>
    /// 거인의 방 맵 원본 아트의 국소 결함 보정(7-2). 원본 에셋(`Assets/Alice project/...`)은 바꾸지 않고, 보정한 파생 에셋을 프로젝트 폴더에 만들어
    /// 플레이 씬 인스턴스에만 연결한다. <see cref="GiantRoomSceneBuilder"/>가 씬을 다시 만들 때마다 같은 결과로 적용한다(멱등).
    ///
    /// 장롱 아래쪽 손잡이(사용자 검수 2026-12-19, GiantRoom_FloatingHandle.png): 장롱 렌더 메시 ENV_Wardrobe_01_2s 안의 분리된 두 손잡이 조각이
    /// 문 앞면(x≈13.418)에서 16~17cm 떨어져 허공에 떠 있다(원본 맵 패키지 결함). 두 조각의 정점만 +x로 옮겨 뒷면이 문 앞면에 닿게 한다.
    /// 장롱 본체·문 위쪽 고리 손잡이(ENV_Wardrobe_Handle_L/R, 정상)·충돌체(GiantRoom.fbx의 ENV_Wardrobe_01 메시)·주변 물체는 바꾸지 않는다.
    /// 충돌 메시의 같은 조각은 바닥에서 2.7~3.2m 높이라 이동 경로에 닿지 않으므로 그대로 둔다(충돌체 무변경).
    /// </summary>
    public static class GiantRoomArtFixes
    {
        public const string WardrobePath = "GiantRoom/CommonEnvironment/ENV_Wardrobe_01";
        public const string WardrobeSourceMeshPath = "Assets/Alice project/3. Objects/GiantRoom/Meshes_Fix/ENV_Wardrobe_01_2s.asset";
        public const string WardrobeFixedMeshPath = "Assets/_Game/Art/GiantRoom/MeshFixes/ENV_Wardrobe_01_2s_KnobFix.asset";

        /// <summary>떠 있는 손잡이 조각의 식별 기준(실측 2026-12-19, 월드 좌표). 원본이 바뀌어 맞는 조각이 정확히 둘이 아니면 실패한다.</summary>
        static readonly (string name, int vertexCount, Bounds worldBounds)[] FloatingKnobs =
        {
            ("lower knob z17.8", 492, new Bounds(new Vector3(13.177f, -11.002f, 17.762f), new Vector3(0.134f, 0.424f, 0.233f))),
            ("lower knob z24.3", 626, new Bounds(new Vector3(13.175f, -11.039f, 24.327f), new Vector3(0.158f, 0.446f, 0.215f))),
        };
        const float BoundsTolerance = 0.02f;
        /// <summary>손잡이 뒷면을 문 앞면 안쪽으로 살짝 묻는 깊이 m(틈이 보이지 않게).</summary>
        const float Embed = 0.003f;

        /// <summary>플레이 씬의 장롱에 보정 메시를 연결한다. 보정 메시가 없거나 원본과 맞지 않으면 다시 만든다.</summary>
        public static void ApplyWardrobeKnobFix(Scene scene, StringBuilder log)
        {
            var wardrobe = FindByPath(scene, WardrobePath);
            if (wardrobe == null) throw new System.InvalidOperationException("Missing " + WardrobePath);
            var filter = wardrobe.GetComponent<MeshFilter>();
            var collider = wardrobe.GetComponent<MeshCollider>();
            var source = AssetDatabase.LoadAssetAtPath<Mesh>(WardrobeSourceMeshPath);
            if (filter == null || collider == null || source == null) throw new System.InvalidOperationException("Wardrobe MeshFilter/MeshCollider or source mesh missing");
            if (filter.sharedMesh != source && filter.sharedMesh != AssetDatabase.LoadAssetAtPath<Mesh>(WardrobeFixedMeshPath))
                throw new System.InvalidOperationException($"Wardrobe uses unexpected mesh '{(filter.sharedMesh != null ? filter.sharedMesh.name : "null")}'");

            var fixedMesh = BuildFixedMesh(source, wardrobe, collider, log);
            filter.sharedMesh = fixedMesh;
            EditorUtility.SetDirty(filter);
            log.AppendLine($"Wardrobe knob fix: {WardrobePath} MeshFilter -> {WardrobeFixedMeshPath} (collider unchanged: {collider.sharedMesh.name})");
        }

        static Mesh BuildFixedMesh(Mesh source, Transform wardrobe, MeshCollider collider, StringBuilder log)
        {
            var local = source.vertices;
            var world = new Vector3[local.Length];
            for (int i = 0; i < local.Length; i++) world[i] = wardrobe.TransformPoint(local[i]);
            var components = Components(source.triangles, world);

            var moved = new Vector3[local.Length];
            System.Array.Copy(local, moved, local.Length);
            foreach (var knob in FloatingKnobs)
            {
                var matches = components.Where(c => c.Length == knob.vertexCount && Matches(Bounds(world, c), knob.worldBounds)).ToArray();
                if (matches.Length != 1)
                    throw new System.InvalidOperationException($"Wardrobe knob '{knob.name}' not found uniquely ({matches.Length} matches); the art changed, re-measure before fixing");
                var comp = matches[0];
                var b = Bounds(world, comp);
                // 손잡이 뒤 문 앞면: 실제 충돌 메시에 손잡이 중심 높이·깊이에서 +x로 레이.
                var probe = new Vector3(b.max.x + 0.01f, b.center.y, b.center.z);
                if (!collider.Raycast(new Ray(probe, Vector3.right), out var hit, 1f))
                    throw new System.InvalidOperationException($"No door face behind '{knob.name}'");
                float dx = hit.point.x + Embed - b.max.x;
                if (dx <= 0f || dx > 0.3f) throw new System.InvalidOperationException($"Unexpected gap {dx:F3} m behind '{knob.name}'");
                var localOffset = wardrobe.InverseTransformVector(new Vector3(dx, 0f, 0f));
                foreach (int i in comp) moved[i] = local[i] + localOffset;
                log.AppendLine($"  {knob.name}: {comp.Length} verts, back x {b.max.x:F3} -> door face x {hit.point.x:F3}, moved +{dx:F3} m (world x)");
            }

            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(WardrobeFixedMeshPath);
            if (existing != null && existing.vertexCount == moved.Length && existing.vertices.SequenceEqual(moved))
            {
                log.AppendLine("  kept existing " + WardrobeFixedMeshPath);
                return existing;
            }
            var mesh = Object.Instantiate(source);
            mesh.name = Path.GetFileNameWithoutExtension(WardrobeFixedMeshPath);
            mesh.vertices = moved;
            mesh.RecalculateBounds(); // 법선·탄젠트·UV는 평행 이동이라 그대로
            PlayerPrototypeBuilder.EnsureFolder(Path.GetDirectoryName(WardrobeFixedMeshPath).Replace('\\', '/'));
            if (existing != null)
            {
                EditorUtility.CopySerialized(mesh, existing); // GUID 유지
                Object.DestroyImmediate(mesh);
                EditorUtility.SetDirty(existing);
                AssetDatabase.SaveAssetIfDirty(existing);
                log.AppendLine("  updated " + WardrobeFixedMeshPath);
                return existing;
            }
            AssetDatabase.CreateAsset(mesh, WardrobeFixedMeshPath);
            AssetDatabase.SaveAssets();
            log.AppendLine("  created " + WardrobeFixedMeshPath);
            return mesh;
        }

        static bool Matches(Bounds a, Bounds expected) =>
            (a.min - expected.min).sqrMagnitude <= BoundsTolerance * BoundsTolerance * 3f && (a.max - expected.max).sqrMagnitude <= BoundsTolerance * BoundsTolerance * 3f;

        static Bounds Bounds(Vector3[] world, int[] comp)
        {
            var b = new Bounds(world[comp[0]], Vector3.zero);
            foreach (int i in comp) b.Encapsulate(world[i]);
            return b;
        }

        /// <summary>삼각형과 같은 위치(1mm) 정점으로 이어진 연결 성분.</summary>
        static int[][] Components(int[] tris, Vector3[] world)
        {
            int n = world.Length;
            var parent = new int[n];
            for (int i = 0; i < n; i++) parent[i] = i;
            int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
            void Union(int a, int b) { a = Find(a); b = Find(b); if (a != b) parent[b] = a; }
            for (int i = 0; i < tris.Length; i += 3) { Union(tris[i], tris[i + 1]); Union(tris[i], tris[i + 2]); }
            var byPos = new Dictionary<Vector3Int, int>();
            for (int i = 0; i < n; i++)
            {
                var k = Vector3Int.RoundToInt(world[i] * 1000f);
                if (byPos.TryGetValue(k, out var o)) Union(o, i); else byPos[k] = i;
            }
            return Enumerable.Range(0, n).GroupBy(Find).Select(g => g.ToArray()).ToArray();
        }

        static Transform FindByPath(Scene scene, string path)
        {
            var parts = path.Split('/');
            var root = scene.GetRootGameObjects().FirstOrDefault(r => r.name == parts[0]);
            if (root == null) return null;
            var t = root.transform;
            for (int i = 1; i < parts.Length && t != null; i++) t = t.Find(parts[i]);
            return t;
        }
    }
}
