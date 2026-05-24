using UnityEngine;

public class Glass : MonoBehaviour
{
    [Header("草叶形状")]
    [Range(1, 8)] public int segments = 5;
    [Range(0.1f, 3f)] public float height = 1f;
    [Range(0.01f, 0.3f)] public float width = 0.08f;
    [Range(0.1f, 1f)] public float tipSharpness = 0.6f;

    [SerializeField]
    private ComputeShader computeShader;

    [SerializeField, Range(0f, 2f)]
    public float jitterStrength;

    public float grassSapcing = 0.1f;
    public int resolution = 128;

    [SerializeField]
    public Material material;

    public Camera cam;
    
    public Texture terrain;

    private static readonly int
        grassBladesBufferID = Shader.PropertyToID("_GrassBlades"),
        resolutionID = Shader.PropertyToID("_Resolution"),
        grassSpacingID = Shader.PropertyToID("_GlassSpacing"),
        jitterStrengthID = Shader.PropertyToID("_JitterStrength"),
        heightID = Shader.PropertyToID("_Height"),
        bladeWidthID = Shader.PropertyToID("_BladeWidth"),
        originID = Shader.PropertyToID("_Origin");
    
        

    private ComputeBuffer grassBladesBuffer;
    private ComputeBuffer argsBuffer;
    private ComputeBuffer meshTrianglesBuffer;
    private ComputeBuffer meshPositionsBuffer;
    private ComputeBuffer meshColorsBuffer;
    private ComputeBuffer meshUVsBuffer;
    private const int ARGS_STRIDE = sizeof(uint) * 5;
    private Mesh clonedMesh;
    private Bounds bounds;

    // 缓存上一次的参数值，用于检测变化
    private int _cachedSegments;
    private float _cachedTipSharpness;
    private float _cachedHeight;
    private float _cachedWidth;
    private float _cachedJitterStrength;
    private float _cachedGrassSpacing;
    private int _cachedResolution;

    private void Awake()
    {
        Initialize();
        bounds = new Bounds(transform.position, Vector3.one * 10000f);
        CacheCurrentParams();
    }

    void Update()
    {
        bounds.center = transform.position;
        SyncMaterialProperties();

        bool meshChanged = segments != _cachedSegments || tipSharpness != _cachedTipSharpness;
        bool bufferChanged = resolution != _cachedResolution;

        if (bufferChanged)
        {
            RebuildComputeBuffer();
        }

        if (meshChanged || bufferChanged)
        {
            RebuildMesh();
            material.SetBuffer(grassBladesBufferID, grassBladesBuffer);
        }

        CacheCurrentParams();
        DispatchComputeShader();
    }

    void LateUpdate()
    {
        RenderGrass();
    }

    private void OnDestroy()
    {
        Dispose();
    }

    private void CacheCurrentParams()
    {
        _cachedSegments = segments;
        _cachedTipSharpness = tipSharpness;
        _cachedHeight = height;
        _cachedWidth = width;
        _cachedJitterStrength = jitterStrength;
        _cachedGrassSpacing = grassSapcing;
        _cachedResolution = resolution;
    }

    private void SyncMaterialProperties()
    {
        if (material == null) return;
        material.SetFloat(heightID, height);
        material.SetFloat(bladeWidthID, width);
    }

    private void Initialize()
    {
        InitializeComputeBuffer();
        RebuildMesh();
        SyncMaterialProperties();
    }

    private void InitializeComputeBuffer()
    {
        grassBladesBuffer = new ComputeBuffer(resolution * resolution, sizeof(float) * 3, ComputeBufferType.Append);
        grassBladesBuffer.SetCounterValue(0);
        
        argsBuffer = new ComputeBuffer(1, ARGS_STRIDE, ComputeBufferType.IndirectArguments);
    }

    private void RebuildComputeBuffer()
    {
        grassBladesBuffer?.Release();
        argsBuffer?.Release();
        InitializeComputeBuffer();
    }

    private void RebuildMesh()
    {
        meshTrianglesBuffer?.Release();
        meshPositionsBuffer?.Release();
        meshColorsBuffer?.Release();
        meshUVsBuffer?.Release();

        clonedMesh = GrassBladeMesh.BuildMesh(segments, height, width, tipSharpness);
        clonedMesh.name = "Grass Mesh";

        CreateComputeBufferForMesh(clonedMesh);

        uint[] args = new uint[5] { 0, 0, 0, 0, 0 };
        args[0] = (uint)clonedMesh.GetIndexCount(0);
        args[1] = 0; // 实例数量，稍后由 CopyCount 填充
        args[2] = (uint)clonedMesh.GetIndexStart(0);
        args[3] = (uint)clonedMesh.GetBaseVertex(0);
        argsBuffer.SetData(args);
    }

    private ComputeBuffer CreateBuffer<T>(T[] data, int stride) where T : struct
    {
        var buffer = new ComputeBuffer(data.Length, stride);
        buffer.SetData(data);
        return buffer;
    }

    private void CreateComputeBufferForMesh(Mesh mesh)
    {
        meshTrianglesBuffer = CreateBuffer(mesh.triangles, sizeof(int));
        meshPositionsBuffer = CreateBuffer(mesh.vertices, sizeof(float) * 3);
        meshColorsBuffer = CreateBuffer(mesh.colors, sizeof(float) * 4);
        meshUVsBuffer = CreateBuffer(mesh.uv, sizeof(float) * 2);

        material.SetBuffer("Triangles", meshTrianglesBuffer);
        material.SetBuffer("Colors", meshColorsBuffer);
        material.SetBuffer("UVs", meshUVsBuffer);
        material.SetBuffer(grassBladesBufferID, grassBladesBuffer);
    }

    private void DispatchComputeShader()
    {
        grassBladesBuffer.SetCounterValue(0);

        computeShader.SetInt(resolutionID, resolution);
        computeShader.SetFloat(grassSpacingID, grassSapcing);
        computeShader.SetFloat(jitterStrengthID, jitterStrength);
        computeShader.SetVector(originID, transform.position);
        computeShader.SetBuffer(0, grassBladesBufferID, grassBladesBuffer);

        int threadGroups = Mathf.CeilToInt(resolution / 8.0f);
        computeShader.Dispatch(0, threadGroups, threadGroups, 1);
    }

    private void Dispose()
    {
        grassBladesBuffer?.Release();
        argsBuffer?.Release();
        meshTrianglesBuffer?.Release();
        meshPositionsBuffer?.Release();
        meshColorsBuffer?.Release();
        meshUVsBuffer?.Release();
    }

    private void RenderGrass()
    {
        //把 grassBladesBuffer里的关于 position的内部计数器写进 argsBuffer 
        ComputeBuffer.CopyCount(grassBladesBuffer, argsBuffer, sizeof(uint));
        
        //用 clonedMesh 的顶点格式画 N 个实例。N 和 indexCount 从 argsBuffer 读。
        //每个顶点怎么变换，去 material 里找 vertex shader 算
        Graphics.DrawMeshInstancedIndirect(clonedMesh, 0, material, bounds, argsBuffer);
    }
}
