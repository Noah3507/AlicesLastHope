using System.Collections.Generic;
using System.Text;
using AlicesLastHope.Interaction;
using UnityEngine;

namespace AlicesLastHope.Dev
{
    /// <summary>
    /// 개발 전용: 공통 F키 상호작용 검수 세트(5단계). <see cref="DevChapter0Tools"/>의 Ctrl+Shift+F10으로 실행 중에만 만든다(Editor·Development Build).
    /// 일반 씬에는 배치하지 않고, 실제 토끼굴·대사·목표·진행 상태와 연결하지 않는다. 플레이어가 보는 방향(카메라 수평 정면) 앞 흙길 위에 놓는다.
    /// <list type="bullet">
    /// <item>A 일회성 "물체 조사하기"(노란 상자, 앞 5m 왼쪽 3m): 성공하면 회색이 되고 다시 안 됨.</item>
    /// <item>B 재사용 "문 조사하기"(갈색 문, 앞 5m 오른쪽 3m): 성공할 때마다 색이 바뀌고 횟수 증가.</item>
    /// <item>C/D 경쟁 "왼쪽 상자 조사하기"/"오른쪽 상자 조사하기"(파랑·초록, 앞 11m 좌우 0.75m): 카메라를 좌우로 돌려 전환.</item>
    /// <item>E 벽 뒤 "벽 뒤 상자 조사하기"(빨강, 앞 17.5m, Default 레이어 회색 벽 앞 16.3m): 벽 앞에서는 안내 없음, 벽을 돌아가면 표시.</item>
    /// <item>F 방향 무관 "방향 무관 대상 조사하기"(보라 원판, 앞 23m, 반지름 3m): 어느 방향을 봐도, 가려져도 표시.</item>
    /// </list>
    /// 다시 만들면 이전 세트를 지운다. 스테이지를 다시 시작하면 씬과 함께 사라진다.
    /// </summary>
    public sealed class DevInteractionTestSet : MonoBehaviour
    {
        public const string RootName = "DevInteractionTestSet";

        public sealed class Entry
        {
            public string key;
            public Interactable target;
            public Renderer renderer;
            public Color baseColor;
            public int successes;
        }

        readonly List<Entry> entries = new();
        MaterialPropertyBlock block;

        static DevInteractionTestSet current;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => current = null;

        /// <summary>현재 검수 세트(없으면 null).</summary>
        public static DevInteractionTestSet Current => current != null ? current : null;
        public IReadOnlyList<Entry> Entries => entries;

        public Entry Find(string key) => entries.Find(e => e.key == key);

        /// <summary>
        /// 플레이어 앞에 검수 세트를 만든다(이전 세트는 지움). 출시 빌드이거나 지면을 찾지 못하면 null과 이유.
        /// </summary>
        public static DevInteractionTestSet Spawn(Transform player, Camera cam, out string error)
        {
            error = null;
            if (!Debug.isDebugBuild) { error = "development builds only"; return null; }
            if (player == null) { error = "no player"; return null; }
            Clear();
            Vector3 f = cam != null ? cam.transform.forward : player.forward;
            f.y = 0f;
            if (f.sqrMagnitude < 1e-4f) f = player.forward;
            f.y = 0f;
            f.Normalize();
            Vector3 r = Vector3.Cross(Vector3.up, f);
            Vector3 p = player.position;

            var go = new GameObject(RootName);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, player.gameObject.scene);
            var set = go.AddComponent<DevInteractionTestSet>();
            current = set;
            bool ok =
                set.AddTarget("A_SingleUse", "물체 조사하기", p + f * 5f - r * 3f, f, PrimitiveType.Cube, new Vector3(0.6f, 0.6f, 0.6f), new Color(1f, 0.85f, 0.2f), singleUse: true, out error) &&
                set.AddTarget("B_Door", "문 조사하기", p + f * 5f + r * 3f, f, PrimitiveType.Cube, new Vector3(1.0f, 2.0f, 0.2f), new Color(0.55f, 0.35f, 0.2f), singleUse: false, out error) &&
                set.AddTarget("C_PairLeft", "왼쪽 상자 조사하기", p + f * 11f - r * 0.75f, f, PrimitiveType.Cube, new Vector3(0.5f, 0.5f, 0.5f), new Color(0.25f, 0.45f, 1f), singleUse: false, out error) &&
                set.AddTarget("D_PairRight", "오른쪽 상자 조사하기", p + f * 11f + r * 0.75f, f, PrimitiveType.Cube, new Vector3(0.5f, 0.5f, 0.5f), new Color(0.25f, 0.85f, 0.35f), singleUse: false, out error) &&
                set.AddWall("E_Wall", p + f * 16.3f, f, new Vector3(3f, 2.5f, 0.3f), out error) &&
                set.AddTarget("E_BehindWall", "벽 뒤 상자 조사하기", p + f * 17.5f, f, PrimitiveType.Cube, new Vector3(0.5f, 0.5f, 0.5f), new Color(0.9f, 0.2f, 0.2f), singleUse: false, out error) &&
                set.AddTarget("F_AnyDirection", "방향 무관 대상 조사하기", p + f * 23f, f, PrimitiveType.Cylinder, new Vector3(1.2f, 0.05f, 1.2f), new Color(0.65f, 0.3f, 0.9f), singleUse: false, out error);
            if (!ok)
            {
                Clear();
                return null;
            }
            var special = set.Find("F_AnyDirection").target;
            special.RequireCameraAim = false;
            special.RequireLineOfSight = false;
            special.ApproachRadius = 3f;
            special.HeightBelow = 1.5f;
            special.HeightAbove = 1.5f;
            Physics.SyncTransforms();
            return set;
        }

        /// <summary>현재 세트를 지운다(등록은 즉시 해제).</summary>
        public static void Clear()
        {
            if (current == null) return;
            current.gameObject.SetActive(false); // 대상 등록을 같은 프레임에 해제
            Destroy(current.gameObject);
            current = null;
        }

        static bool Ground(Vector3 at, out Vector3 ground)
        {
            ground = at;
            var origin = new Vector3(at.x, at.y + 3f, at.z); // 플레이어 높이 기준 3m 위에서(나무 윗부분에 올라가지 않게)
            var hits = Physics.RaycastAll(origin, Vector3.down, 20f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            bool found = false;
            foreach (var h in hits)
            {
                if (h.collider.GetComponentInParent<CharacterController>() != null) continue;
                if (h.collider.GetComponentInParent<DevInteractionTestSet>() != null) continue;
                if (h.distance < best) { best = h.distance; ground = h.point; found = true; }
            }
            return found;
        }

        bool AddTarget(string key, string prompt, Vector3 at, Vector3 forward, PrimitiveType shape, Vector3 size, Color color, bool singleUse, out string error)
        {
            error = null;
            if (!Ground(at, out var ground)) { error = $"no ground for {key}"; return false; }
            var obj = GameObject.CreatePrimitive(shape);
            obj.name = key;
            obj.transform.SetParent(transform, false);
            obj.transform.SetPositionAndRotation(ground + Vector3.up * (size.y * (shape == PrimitiveType.Cylinder ? 1f : 0.5f)), Quaternion.LookRotation(-forward, Vector3.up));
            obj.transform.localScale = size;
            var center = new GameObject(key + "_ApproachCenter").transform;
            center.SetParent(obj.transform.parent, false);
            center.position = ground;
            var look = new GameObject(key + "_LookPoint").transform;
            look.SetParent(obj.transform.parent, false);
            look.position = ground + Vector3.up * Mathf.Max(0.3f, shape == PrimitiveType.Cylinder ? 0.3f : size.y * 0.65f);
            var target = obj.AddComponent<Interactable>();
            target.Configure(center, look);
            target.PromptText = prompt;
            target.SingleUse = singleUse;
            var entry = new Entry { key = key, target = target, renderer = obj.GetComponent<Renderer>(), baseColor = color };
            entries.Add(entry);
            SetColor(entry.renderer, color);
            target.Interacted += t => OnInteracted(entry);
            return true;
        }

        bool AddWall(string key, Vector3 at, Vector3 forward, Vector3 size, out string error)
        {
            error = null;
            if (!Ground(at, out var ground)) { error = $"no ground for {key}"; return false; }
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = key;
            wall.layer = 0; // Default: 상호작용 가시선을 막는 불투명 벽
            wall.transform.SetParent(transform, false);
            wall.transform.SetPositionAndRotation(ground + Vector3.up * (size.y * 0.5f), Quaternion.LookRotation(forward, Vector3.up));
            wall.transform.localScale = size;
            SetColor(wall.GetComponent<Renderer>(), new Color(0.6f, 0.6f, 0.6f));
            return true;
        }

        void OnInteracted(Entry entry)
        {
            entry.successes++;
            Color c = entry.target != null && entry.target.SingleUse
                ? new Color(0.35f, 0.35f, 0.35f) // 다 쓴 일회성 대상
                : (entry.successes % 2 == 1 ? Color.white : entry.baseColor); // 재사용 대상은 성공할 때마다 흰색↔원래 색
            SetColor(entry.renderer, c);
        }

        void SetColor(Renderer renderer, Color color)
        {
            if (renderer == null) return;
            block ??= new MaterialPropertyBlock();
            renderer.GetPropertyBlock(block);
            block.SetColor("_BaseColor", color);
            block.SetColor("_Color", color);
            renderer.SetPropertyBlock(block);
        }

        void OnDestroy()
        {
            if (current == this) current = null;
        }

        /// <summary>진단 표시용 요약.</summary>
        public string Describe()
        {
            var sb = new StringBuilder();
            foreach (var e in entries)
            {
                if (e.target == null) continue;
                sb.Append(e.key).Append(' ').Append(e.successes).Append(e.target.SingleUse ? (e.target.IsUsed ? "(used)" : "(1x)") : "").Append("  ");
            }
            return sb.ToString();
        }
    }
}
