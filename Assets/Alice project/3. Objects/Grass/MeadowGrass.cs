using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// 구워 둔 잔디 위치(.bytes)를 GPU 인스턴싱으로 그림. 카메라별 절두체/거리 컬링, 먼 곳은 듬성하게.
[ExecuteAlways]
public class MeadowGrass : MonoBehaviour
{
    public TextAsset grassData;       // 위치/회전/크기 (Tools > Alice > 유니티 잔디 깔기 로 생성)
    public Mesh grassMesh;
    [Tooltip("먼 곳용 가벼운 잔디 (잎 2장)")]
    public Mesh lodMesh;
    public float lodDistance = 18f;
    public Material grassMaterial;
    public float drawDistance = 50f;
    public float fullDensityDistance = 25f;
    public float cellSize = 8f;
    public bool castShadows = false;

    class Cell { public Bounds bounds; public Matrix4x4[] matrices; }
    readonly List<Cell> _cells = new List<Cell>();
    readonly Plane[] _planes = new Plane[6];
    public int InstanceCount { get; private set; }

    void OnEnable()
    {
        Build();
        RenderPipelineManager.beginCameraRendering += Draw;
    }

    void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= Draw;
        _cells.Clear();
    }

    void OnValidate() { if (isActiveAndEnabled) Build(); }

    public void Build()
    {
        _cells.Clear();
        InstanceCount = 0;
        if (grassData == null || grassMesh == null) return;
        var bytes = grassData.bytes;
        int n = bytes.Length / 20;
        var dict = new Dictionary<Vector2Int, List<Matrix4x4>>();
        for (int k = 0; k < n; k++)
        {
            int o = k * 20;
            var p = new Vector3(System.BitConverter.ToSingle(bytes, o), System.BitConverter.ToSingle(bytes, o + 4), System.BitConverter.ToSingle(bytes, o + 8));
            float rot = System.BitConverter.ToSingle(bytes, o + 12);
            float s = System.BitConverter.ToSingle(bytes, o + 16);
            var key = new Vector2Int(Mathf.FloorToInt(p.x / cellSize), Mathf.FloorToInt(p.z / cellSize));
            if (!dict.TryGetValue(key, out var list)) dict[key] = list = new List<Matrix4x4>();
            list.Add(Matrix4x4.TRS(p, Quaternion.Euler(0, rot, 0), Vector3.one * s));
        }
        float h = grassMesh.bounds.size.y * 1.5f + 1f;
        foreach (var kv in dict)
        {
            var arr = kv.Value.ToArray();
            var b = new Bounds(arr[0].GetPosition(), Vector3.one);
            foreach (var m in arr) b.Encapsulate(m.GetPosition());
            b.Expand(new Vector3(1f, h, 1f));
            _cells.Add(new Cell { bounds = b, matrices = arr });
            InstanceCount += arr.Length;
        }
    }

    // 해당 카메라에서 실제로 그려질 잔디 버텍스 수 (분석용)
    public long CountVisibleVerts(Camera cam)
    {
        GeometryUtility.CalculateFrustumPlanes(cam, _planes);
        Vector3 cp = cam.transform.position; long total = 0;
        foreach (var c in _cells)
        {
            float d = Mathf.Sqrt(c.bounds.SqrDistance(cp));
            if (d > drawDistance || !GeometryUtility.TestPlanesAABB(_planes, c.bounds)) continue;
            float keep = d <= fullDensityDistance ? 1f : Mathf.Lerp(1f, 0.25f, (d - fullDensityDistance) / Mathf.Max(1f, drawDistance - fullDensityDistance));
            var mesh = (lodMesh != null && d > lodDistance) ? lodMesh : grassMesh;
            total += (long)Mathf.Max(1, Mathf.RoundToInt(c.matrices.Length * keep)) * mesh.vertexCount;
        }
        return total;
    }

    void Draw(ScriptableRenderContext ctx, Camera cam)
    {
        if (grassMaterial == null || grassMesh == null || _cells.Count == 0) return;
        if (cam.cameraType == CameraType.Preview || cam.cameraType == CameraType.Reflection) return;
        GeometryUtility.CalculateFrustumPlanes(cam, _planes);
        var rp = new RenderParams(grassMaterial)
        {
            camera = cam,
            shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off,
            receiveShadows = true,
            layer = gameObject.layer,
        };
        Vector3 cp = cam.transform.position;
        foreach (var c in _cells)
        {
            float d = Mathf.Sqrt(c.bounds.SqrDistance(cp));
            if (d > drawDistance || !GeometryUtility.TestPlanesAABB(_planes, c.bounds)) continue;
            float keep = d <= fullDensityDistance ? 1f : Mathf.Lerp(1f, 0.25f, (d - fullDensityDistance) / Mathf.Max(1f, drawDistance - fullDensityDistance));
            int count = Mathf.Max(1, Mathf.RoundToInt(c.matrices.Length * keep));
            rp.worldBounds = c.bounds;
            var mesh = (lodMesh != null && d > lodDistance) ? lodMesh : grassMesh;
            for (int start = 0; start < count; start += 1023)
                Graphics.RenderMeshInstanced(rp, mesh, 0, c.matrices, Mathf.Min(1023, count - start), start);
        }
    }
}
