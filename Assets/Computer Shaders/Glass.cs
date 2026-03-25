using System;
using System.Collections;
using System.Collections.Generic;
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
    
    //通过ID关联GlassCS里的computer shader参数
    private static readonly int
        grassBladesBufferID = Shader.PropertyToID("_GlassBlade");
    private static readonly int
        resolutionID = Shader.PropertyToID("_Resolution");
    private static readonly int
        grassSpacingID = Shader.PropertyToID("_GlassSpacing");
    private static readonly int
        jitterStrengthID = Shader.PropertyToID("_JitterStrength");
    
    
    private ComputeBuffer grassBladesBuffer;
    private ComputeBuffer argsBuffer;
    private ComputeBuffer meshTrianglesBuffer;
    private ComputeBuffer meshPositionsBuffer;
    private ComputeBuffer meshColorsBuffer;
    private ComputeBuffer meshUVsBuffer;
        private const int ARGS_STRIDE = sizeof(uint) * 5;
    private Mesh clonedMesh;
    private Bounds bounds;
    
    private void Awake()
    {
        Initialize();
        
        bounds = new Bounds(Vector3.zero, Vector3.one * 10000f);
    }

    void Update()
    {
        UpdateGpuParameters();
    }

    void LateUpdate()
    {
        RenderGrass();
    }

    private void OnDestroy()
    {
        Dispose();
    }

    private void Initialize()
    {
        InitializeComputeBuffer();
        
        SetupMeshBuffer();
    }
    
    private void InitializeComputeBuffer()
    {
        grassBladesBuffer = new ComputeBuffer(resolution * resolution, sizeof(float) * 3);
        grassBladesBuffer.SetCounterValue(0);
        
        argsBuffer =  new ComputeBuffer(1, ARGS_STRIDE, ComputeBufferType.IndirectArguments);
    }

    private void SetupMeshBuffer()
    {
        clonedMesh = GrassBladeMesh.BuildMesh(segments, height, width, tipSharpness);
        clonedMesh.name = "Grass Mesh";
        
        CreateComputeBufferForMesh(clonedMesh);
        
        // 为 DrawMeshInstancedIndirect 设置参数
        // 参数分别是：index count per instance, instance count, start index location, base vertex location, start instance location.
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
        int[] triangles = mesh.triangles;
        Vector3[] positions = mesh.vertices;
        Color[] colors = mesh.colors;
        Vector2[] uvs = mesh.uv;
        
        meshTrianglesBuffer = CreateBuffer(mesh.triangles, sizeof(int));
        meshPositionsBuffer = CreateBuffer(mesh.vertices, sizeof(float) * 3);
        meshColorsBuffer = CreateBuffer(mesh.colors, sizeof(float) * 4);
        meshUVsBuffer = CreateBuffer(mesh.uv, sizeof(float) * 2);
        
        material.SetBuffer("_Positions", meshPositionsBuffer);
        material.SetBuffer("_Triangles", meshTrianglesBuffer);
        material.SetBuffer("_Colors", meshColorsBuffer);
        material.SetBuffer("_UVs", meshUVsBuffer);
        material.SetBuffer(grassBladesBufferID, grassBladesBuffer);
    }
    
    private void UpdateGpuParameters()
    {
       grassBladesBuffer.SetCounterValue(0);

       SetupComputerShader();
       
       // 假设 Compute Shader 的线程组大小为 [numthreads(8,8,1)]
       // 我们需要计算覆盖 resolution * resolution 网格所需的线程组数量
       int threadGroups = Mathf.CeilToInt(resolution / 8.0f);
       
       // 使用正确的内核索引 0 来分发 Compute Shader
       computeShader.Dispatch(0, threadGroups, threadGroups, 1);
    }

    private void SetupComputerShader()
    {
        computeShader.SetInt(resolutionID, resolution);
        computeShader.SetFloat(grassSpacingID, grassSapcing);
        // SetBuffer 的第一个参数是内核索引，这里是 0
        computeShader.SetBuffer(0, grassBladesBufferID, grassBladesBuffer);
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

    //渲染草叶
    private void RenderGrass()
    {
        // 从 grassBladesBuffer 中获取实例数量，并将其写入 argsBuffer 的第二个参数（偏移量为 sizeof(uint)）
        ComputeBuffer.CopyCount(grassBladesBuffer, argsBuffer, sizeof(uint));
        
        Graphics.DrawMeshInstancedIndirect(clonedMesh, 0, material, bounds, argsBuffer);
    }
    
    private void DisposeComputerBuffer(ComputeBuffer buffer)
    {
        if (grassBladesBuffer != null)
        {
            buffer.Dispose();
            buffer = null;
        }
    }
    
}