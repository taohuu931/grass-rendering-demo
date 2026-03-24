using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class Glass : MonoBehaviour
{
    [SerializeField]
    private ComputeShader computeShader;

    [SerializeField, Range(0f, 2f)] 
    public float jitterStrength;

    public float grassSapcing = 0.1f;
    public int resolution = 128;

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

    private void Awake()
    {
        Initialize();
    }

    void Start()
    {
        
    }

    void Update()
    {
        UpdateGpuParameters();
    }

    private void OnDestroy()
    {
        Dispose();
    }

    private void Initialize()
    {
        InitializeComputeBuffer();
    }
    
    private void InitializeComputeBuffer()
    {
        grassBladesBuffer = new ComputeBuffer(resolution * resolution, grassBladesBuffer.count);
        grassBladesBuffer.SetCounterValue(0);
    }
    
    private void UpdateGpuParameters()
    {
       grassBladesBuffer.SetCounterValue(0);

       SetupComputerShader();
       
       int threadGroupsX = Mathf.CeilToInt(resolution * resolution / 8.0f);
       int threadGroupsY = Mathf.CeilToInt(resolution * resolution / 8.0f);
       
       computeShader.Dispatch(resolutionID, threadGroupsX, threadGroupsY, 1);
    }

    private void SetupComputerShader()
    {
        computeShader.SetInt(resolutionID, resolution);
        computeShader.SetFloat(grassSpacingID, grassSapcing);
        computeShader.SetBuffer(0, grassBladesBufferID, grassBladesBuffer);
        computeShader.Dispatch(0, resolutionID, 1, 1);
    }

    private void Dispose()
    {
        DisposeComputerBuffer(grassBladesBuffer);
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
