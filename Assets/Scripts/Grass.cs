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

    [SerializeField, Range(0f, 3.14159f)]
    public float rotationJitterStrength = 1f;

    public float grassSapcing = 0.1f;
    public int resolution = 128;

    [SerializeField]
    public Material material;

    public Camera cam;

    [Header("Cullling")]
    public bool enableCulling = true;
    public float distanceCullStart;
    public float distanceCullEnd;
    [Range(0f, 1f)]
    public float distanceCullMinGrassAmount;

    public float frustumCullNearOffset;
    public float frustumCullFarOffset;

    [Header("Density AO")]
    [Range(0f, 2f)]
    public float densityAOStrength = 0.8f;
    
    [Header("Terrain")]
    public Terrain terrain;

    [SerializeField]
    private Texture2D densityMap;

    [Header("Wind")]
    [Range(0f, 2f)]
    public float windStrength = 0.3f;

    [Range(0.1f, 5f)]
    public float windSpeed = 1.5f;

    [SerializeField]
    private WindNoiseTexture windNoise;

    private static readonly int
        grassBladesBufferID = Shader.PropertyToID("_GrassBlades"),
        resolutionID = Shader.PropertyToID("_Resolution"),
        grassSpacingID = Shader.PropertyToID("_GlassSpacing"),
        jitterStrengthID = Shader.PropertyToID("_JitterStrength"),
        rotationJitterStrengthID = Shader.PropertyToID("_RotationJitterStrength"),
        heightID = Shader.PropertyToID("_Height"),
        bladeWidthID = Shader.PropertyToID("_BladeWidth"),
        originID = Shader.PropertyToID("_Origin"),
        heightMapID = Shader.PropertyToID("_HeightMap"),
        detailMapID = Shader.PropertyToID("_DetailMap"),
        terrainPositionID = Shader.PropertyToID("_TerrainPosition"),
        terrainSizeID = Shader.PropertyToID("_TerrainSize"),
        heightMultiplierID = Shader.PropertyToID("_HeightMultiplier"),
        useTerrainID = Shader.PropertyToID("_UseTerrain"),
        distanceCullStartID = Shader.PropertyToID("_DistanceCullStart"),
        distanceCullEndID = Shader.PropertyToID("_DistanceCullEnd"),
        distanceCullminGrassAmountID = Shader.PropertyToID("_distanceCullminGrassAmount"),
        worldSpaceCameraPositionID = Shader.PropertyToID("_WorldSpaceCameraPosition"),
        vpMatrixID = Shader.PropertyToID("_VPMatrix"),
        frustumCullNearOffsetID = Shader.PropertyToID("_FrustumCullNearOffset"),
        frustumCullFarOffsetID = Shader.PropertyToID("_FrustumCullFarOffset"),
        enableCullingID = Shader.PropertyToID("_EnableCulling"),
        densityMapID = Shader.PropertyToID("_DensityMap"),
        densityAOStrengthID = Shader.PropertyToID("_DensityAOStrength"),
        windNoiseID = Shader.PropertyToID("_WindNoise"),
        windSpeedID = Shader.PropertyToID("_WindSpeed"),
        windStrengthID = Shader.PropertyToID("_WindStrength");

    private ComputeBuffer grassBladesBuffer;
    private ComputeBuffer argsBuffer;
    private ComputeBuffer meshTrianglesBuffer;
    private ComputeBuffer meshPositionsBuffer;
    private ComputeBuffer meshColorsBuffer;
    private ComputeBuffer meshUVsBuffer;
    private RenderTexture densityAOMap;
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
        material.SetFloat(resolutionID, resolution);
        material.SetFloat(grassSpacingID, grassSapcing);
        material.SetVector(originID, transform.position);
        material.SetFloat(densityAOStrengthID, densityAOStrength);
    }

    private void Initialize()
    {
        InitializeComputeBuffer();
        RebuildMesh();
        SyncMaterialProperties();
    }

    private void InitializeComputeBuffer()
    {
        grassBladesBuffer = new ComputeBuffer(resolution * resolution, sizeof(float) * 4, ComputeBufferType.Append);
        grassBladesBuffer.SetCounterValue(0);
        
        argsBuffer = new ComputeBuffer(1, ARGS_STRIDE, ComputeBufferType.IndirectArguments);

        densityAOMap = new RenderTexture(resolution, resolution, 0, RenderTextureFormat.RFloat);
        densityAOMap.enableRandomWrite = true;
        densityAOMap.filterMode = FilterMode.Bilinear;
        densityAOMap.wrapMode = TextureWrapMode.Clamp;
        densityAOMap.Create();
    }

    private void RebuildComputeBuffer()
    {
        grassBladesBuffer?.Release();
        argsBuffer?.Release();
        densityAOMap?.Release();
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
        material.SetTexture(densityMapID, densityAOMap);
    }

    private void DispatchComputeShader()
    {
        grassBladesBuffer.SetCounterValue(0);

        computeShader.SetInt(resolutionID, resolution);
        computeShader.SetFloat(grassSpacingID, grassSapcing);
        computeShader.SetFloat(jitterStrengthID, jitterStrength);
        computeShader.SetFloat(rotationJitterStrengthID, rotationJitterStrength);
        computeShader.SetVector(originID, transform.position);
        computeShader.SetTexture(0, densityMapID, densityAOMap);
        computeShader.SetBuffer(0, grassBladesBufferID, grassBladesBuffer);

        bool useTerrain = terrain != null;
        computeShader.SetBool(useTerrainID, useTerrain);

        if (useTerrain)
        {
            computeShader.SetVector(terrainPositionID, terrain.transform.position);
            computeShader.SetTexture(0, heightMapID, terrain.terrainData.heightmapTexture);
            computeShader.SetVector(terrainSizeID, new Vector2(terrain.terrainData.size.x, terrain.terrainData.size.z));
            computeShader.SetFloat(heightMultiplierID, terrain.terrainData.size.y);

            if (densityMap != null)
                computeShader.SetTexture(0, detailMapID, densityMap);
            else
                computeShader.SetTexture(0, detailMapID, Texture2D.whiteTexture);
        }
        
        computeShader.SetFloat(distanceCullStartID, distanceCullStart);
        computeShader.SetFloat(distanceCullEndID, distanceCullEnd);
        computeShader.SetFloat(distanceCullminGrassAmountID, distanceCullMinGrassAmount);
        computeShader.SetBool(enableCullingID, enableCulling);
        computeShader.SetFloat(frustumCullNearOffsetID, frustumCullNearOffset);
        computeShader.SetFloat(frustumCullFarOffsetID, frustumCullFarOffset);
        
        computeShader.SetVector(worldSpaceCameraPositionID, cam.transform.position);
        
        Matrix4x4 projectionMatrix = GL.GetGPUProjectionMatrix(cam.projectionMatrix, false);
        Matrix4x4 viewProjectionMatrix = projectionMatrix * cam.worldToCameraMatrix;
        computeShader.SetMatrix(vpMatrixID, viewProjectionMatrix);

        if (windNoise != null && windNoise.NoiseTexture != null)
        {
            computeShader.SetTexture(0, windNoiseID, windNoise.NoiseTexture);
        }
        computeShader.SetFloat(windSpeedID, windSpeed);
        computeShader.SetFloat(windStrengthID, windStrength);
        computeShader.SetFloat("_WindTime", Time.time);

        int threadGroups = Mathf.CeilToInt(resolution / 8.0f);
        computeShader.SetTexture(1, densityMapID, densityAOMap);
        computeShader.Dispatch(1, threadGroups, threadGroups, 1);
        computeShader.Dispatch(0, threadGroups, threadGroups, 1);
    }

    private void Dispose()
    {
        densityAOMap?.Release();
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
