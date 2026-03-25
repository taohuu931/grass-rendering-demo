using UnityEngine;

[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class GrassBladeMesh : MonoBehaviour
{
    [Header("草叶形状")]
    [Range(1, 8)] public int segments = 5;
    [Range(0.1f, 3f)] public float height = 1f;
    [Range(0.01f, 0.3f)] public float width = 0.08f;
    [Range(0.1f, 1f)] public float tipSharpness = 0.6f;

    void Start()
    {
        GetComponent<MeshFilter>().mesh = BuildMesh(segments, height, width, tipSharpness);
    }

    public static Mesh BuildMesh(int segments, float height, float width, float tipSharpness)
    {
        int vertCount = (segments + 1) * 2;
        var verts  = new Vector3[vertCount];
        var uvs    = new Vector2[vertCount];
        var colors = new Color[vertCount];
        var tris   = new int[segments * 6];

        for (int i = 0; i <= segments; i++)
        {
            float t     = (float)i / segments;
            float y     = t * height;
            float halfW = Mathf.Pow(1f - t, tipSharpness) * width * 0.5f;

            int vi = i * 2;
            verts[vi]     = new Vector3(-halfW, y, 0);
            verts[vi + 1] = new Vector3( halfW, y, 0);

            uvs[vi]     = new Vector2(0, t);
            uvs[vi + 1] = new Vector2(1, t);

            colors[vi]     = new Color(t, 0, 0);
            colors[vi + 1] = new Color(t, 1, 0);
        }

        for (int i = 0; i < segments; i++)
        {
            int vi = i * 2, ti = i * 6;
            tris[ti]   = vi;     tris[ti+1] = vi+2; tris[ti+2] = vi+1;
            tris[ti+3] = vi+1;   tris[ti+4] = vi+2; tris[ti+5] = vi+3;
        }

        var mesh = new Mesh { name = "GrassBlade" };
        mesh.vertices  = verts;
        mesh.uv        = uvs;
        mesh.colors    = colors;
        mesh.triangles = tris;
        mesh.RecalculateNormals();
        return mesh;
    }

#if UNITY_EDITOR
    void OnValidate() // Inspector 里改参数时实时刷新
    {
        var mf = GetComponent<MeshFilter>();
        if (mf) mf.mesh = BuildMesh(segments, height, width, tipSharpness);
    }
#endif
    
}