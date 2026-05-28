# Grass Shadow Rendering Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 实现两层草叶阴影 — Density AO（草叶互遮挡）+ Screen-Space Contact Shadows（地面投影），总开销 1-3ms。

**Architecture:** Density AO 在 GrassCS.compute 写密度纹理，BezierCruver.shader 采样做 3×3 模糊 AO。Contact Shadows 通过 URP Renderer Feature 注入 AfterRenderingOpaques 全屏 pass，屏幕空间沿光源方向射线步进。

**Tech Stack:** Unity 2022.3 LTS, URP 14.0.12, HLSL, C#

---

### Task 1: Density Clear Kernel (GrassCS.compute)

**Files:**
- Modify: `Assets/Scripts/GrassCS.compute`

- [ ] **Step 1: Add clear kernel to GrassCS.compute**

在 `CSMain` kernel 之前插入 `ClearDensity` kernel：

```hlsl
// 在 #pragma kernel CSMain 下面新增
#pragma kernel ClearDensity

RWTexture2D<float> _DensityMap;

// 在 HashFloat2 等辅助函数之后、CSMain 之前新增：
[numthreads(8,8,1)]
void ClearDensity (uint3 id : SV_DispatchThreadID)
{
    if (id.x < _Resolution && id.y < _Resolution)
    {
        _DensityMap[id.xy] = 0.0;
    }
}
```

- [ ] **Step 2: Add _DensityMap declaration**

在 `AppendStructuredBuffer<GlassBlade> _GrassBlades;` 之后新增：

```hlsl
RWTexture2D<float> _DensityMap;
```

- [ ] **Step 3: Add density write at end of CSMain**

在 `CSMain` 函数的 `_GrassBlades.Append(blade);` 之后新增：

```hlsl
_DensityMap[id.xy] = 1.0;
```

位置：在现已有的 `_GrassBlades.Append(blade);` 之后立即写入。

---

### Task 2: Grass.cs — Density Texture Management + Shader Property Sync

**Files:**
- Modify: `Assets/Scripts/Grass.cs`

- [ ] **Step 1: Add new ShaderPropertyIDs and member variables**

在现有 `readonly int` 声明块末尾（`enableCullingID` 之后）新增：

```csharp
private static readonly int
    densityMapID = Shader.PropertyToID("_DensityMap"),
    densityAOStrengthID = Shader.PropertyToID("_DensityAOStrength");
```

在 `private ComputeBuffer meshUVsBuffer;` 之后新增成员变量：

```csharp
private RenderTexture densityMap;
```

新增 Inspector 属性（在 `public float frustumCullFarOffset;` 之后）：

```csharp
[Header("Density AO")]
[Range(0f, 2f)]
public float densityAOStrength = 0.8f;
```

- [ ] **Step 2: Create/Release density texture in buffer lifecycle**

在 `InitializeComputeBuffer()` 末尾新增：

```csharp
densityMap = new RenderTexture(resolution, resolution, 0, RenderTextureFormat.RFloat);
densityMap.enableRandomWrite = true;
densityMap.filterMode = FilterMode.Bilinear;
densityMap.wrapMode = TextureWrapMode.Clamp;
densityMap.Create();
```

在 `RebuildComputeBuffer()` 中，`InitializeComputeBuffer();` 之前新增：

```csharp
densityMap?.Release();
```

在 `Dispose()` 中，`grassBladesBuffer?.Release();` 之前新增：

```csharp
densityMap?.Release();
```

- [ ] **Step 3: Dispatch clear kernel before main kernel**

在 `DispatchComputeShader()` 中，`computeShader.SetBuffer(0, ...)` 之前新增：

```csharp
computeShader.SetTexture(0, densityMapID, densityMap);
```

在 `computeShader.Dispatch(0, threadGroups, threadGroups, 1);` 之前新增 clear dispatch：

```csharp
computeShader.SetTexture(1, densityMapID, densityMap); // kernel 1 = ClearDensity
computeShader.Dispatch(1, threadGroups, threadGroups, 1);
```

（注意：clear kernel 用 kernel index 1，main kernel 用 index 0）

- [ ] **Step 4: Pass density map to material and sync shader properties**

在 `CreateComputeBufferForMesh()` 中，末尾新增：

```csharp
material.SetTexture(densityMapID, densityMap);
```

在 `SyncMaterialProperties()` 中新增：

```csharp
material.SetFloat(resolutionID, resolution);
material.SetFloat(grassSpacingID, grassSapcing);
material.SetVector(originID, transform.position);
material.SetFloat(densityAOStrengthID, densityAOStrength);
```

---

### Task 3: Density AO in Fragment Shader (BezierCruver.shader)

**Files:**
- Modify: `Assets/BerzierCurver/BezierCruver.shader`

- [ ] **Step 1: Add density properties to Properties block**

在 `[Header(Shading)]` 之上或 `_TaperAmount` 之后新增：

```hlsl
[Header(Density AO)]
_DensityMap          ("Density Map", 2D) = "white" {}
_DensityAOStrength   ("Density AO Strength", Range(0, 2)) = 0.8
```

- [ ] **Step 2: Add HLSL declarations**

在 `float4 _ButtomColor;` 之后、`struct Attributes` 之前新增：

```hlsl
Texture2D<float> _DensityMap;
float  _DensityAOStrength;
float  _Resolution;
float  _GlassSpacing;
float3 _Origin;
```

- [ ] **Step 3: Add density sampling helper function**

在 `Varyings vert(...)` 函数之前新增：

```hlsl
float SampleDensity(float2 uv)
{
    float density = 0.0;
    float2 texelSize = 1.0 / _Resolution;
    for (int dx = -1; dx <= 1; dx++)
    {
        for (int dy = -1; dy <= 1; dy++)
        {
            float2 sampleUV = uv + float2(dx, dy) * texelSize;
            density += _DensityMap.SampleLevel(sampler_LinearClamp, sampleUV, 0);
        }
    }
    return density / 9.0;
}
```

- [ ] **Step 4: Apply Density AO in fragment shader**

在 `half4 frag(...)` 函数中，`albedo` 定义之后、diffuse 计算之前新增：

```hlsl
float2 densityUV = (i.worldPos.xz - _Origin.xz) / (_Resolution * _GlassSpacing);
float  density   = SampleDensity(densityUV);
float  densityAO = 1.0 - density * _DensityAOStrength * (1.0 - i.t);
densityAO = saturate(densityAO);
```

然后将 diffuse 和 ambient 乘以 `densityAO`：

把：
```hlsl
half3 diffuse = albedo * saturate(dot(N, mainLight.direction)) * mainLight.color;
half3 color = diffuse + SampleSH(N) * albedo * 0.5;
```

改为：
```hlsl
half3 diffuse = albedo * saturate(dot(N, mainLight.direction)) * mainLight.color * densityAO;
half3 color = diffuse + SampleSH(N) * albedo * 0.5 * densityAO;
```

---

### Task 4: Contact Shadows Shader

**Files:**
- Create: `Assets/Shaders/ContactShadows.shader`

- [ ] **Step 1: Create the directory**

```bash
mkdir -p Assets/Shaders
```

- [ ] **Step 2: Write ContactShadows.shader**

```hlsl
Shader "Hidden/ContactShadows"
{
    Properties
    {
        _NumSteps       ("Num Steps",        Int)        = 12
        _MaxRayLength   ("Max Ray Length",   Float)      = 0.5
        _ShadowStrength ("Shadow Strength",  Range(0,1)) = 0.6
        _Thickness      ("Thickness",        Float)      = 0.02
    }

    SubShader
    {
        Cull Off ZWrite Off ZTest Always

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            int   _NumSteps;
            float _MaxRayLength;
            float _ShadowStrength;
            float _Thickness;

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
            };

            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionCS = float4(IN.positionOS.xy * 2.0 - 1.0, 0.0, 1.0);
                OUT.uv = IN.uv;
                return OUT;
            }

            float4 Frag(Varyings IN) : SV_Target
            {
                float2 uv    = IN.uv;
                float4 color = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv);

                float  depth    = SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, sampler_CameraDepthTexture, uv);
                float3 worldPos = ComputeWorldSpacePosition(uv, depth, UNITY_MATRIX_I_VP);

                float3 lightDir = _MainLightPosition.xyz;
                float  stepSize = _MaxRayLength / _NumSteps;

                float shadow = 1.0;

                for (int i = 0; i < _NumSteps; i++)
                {
                    float3 rayPos   = worldPos + lightDir * stepSize * (i + 1);
                    float4 rayClip  = TransformWorldToHClip(rayPos);
                    float2 rayUV    = rayClip.xy / max(rayClip.w, 0.0001) * 0.5 + 0.5;

                    if (rayUV.x < 0.0 || rayUV.x > 1.0 || rayUV.y < 0.0 || rayUV.y > 1.0)
                        break;

                    float  rayDepth    = SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, sampler_CameraDepthTexture, rayUV);
                    float3 rayWorldPos = ComputeWorldSpacePosition(rayUV, rayDepth, UNITY_MATRIX_I_VP);

                    float bufferViewZ = -TransformWorldToView(rayWorldPos).z;
                    float currentViewZ = -TransformWorldToView(rayPos).z;

                    if (bufferViewZ < currentViewZ - _Thickness)
                    {
                        float attenuation = 1.0 - (float)i / _NumSteps;
                        shadow -= attenuation * _ShadowStrength / _NumSteps;
                    }
                }

                color.rgb *= saturate(shadow);
                return color;
            }
            ENDHLSL
        }
    }
}
```

---

### Task 5: Contact Shadows Renderer Feature

**Files:**
- Create: `Assets/Scripts/ContactShadowsFeature.cs`

- [ ] **Step 1: Write ContactShadowsFeature.cs**

```csharp
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public class ContactShadowsFeature : ScriptableRendererFeature
{
    public Material material;

    private ContactShadowsPass pass;

    public override void Create()
    {
        pass = new ContactShadowsPass(material);
        pass.renderPassEvent = RenderPassEvent.AfterRenderingOpaques;
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        if (material != null)
            renderer.EnqueuePass(pass);
    }

    private class ContactShadowsPass : ScriptableRenderPass
    {
        private Material material;

        public ContactShadowsPass(Material material)
        {
            this.material = material;
        }

        public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
        {
            if (material == null) return;

            var cmd = CommandBufferPool.Get("ContactShadows");
            var cameraTarget = renderingData.cameraData.renderer.cameraColorTargetHandle;

            // Blit with self-read: URP handles this internally by copying to a temp
            Blitter.BlitCameraTexture(cmd, cameraTarget, cameraTarget, material, 0);

            context.ExecuteCommandBuffer(cmd);
            CommandBufferPool.Release(cmd);
        }
    }
}
```

---

### Task 6: Wire Up Contact Shadows in Unity Editor

**Steps:**
- [ ] **Step 1: Create Contact Shadows Material**

在 Unity Editor 中：
1. 右键 `Assets/Shaders/ContactShadows.shader` → Create → Material
2. 命名为 `ContactShadows.mat`
3. 确认参数默认值：NumSteps=12, MaxRayLength=0.5, ShadowStrength=0.6, Thickness=0.02

- [ ] **Step 2: Add Renderer Feature to URP Renderer**

1. 打开 URP Renderer Asset（通常路径：`Assets/Settings/` 下的 `*-Renderer.asset`）
2. Add Renderer Feature → 选择 `ContactShadowsFeature`
3. 将 `ContactShadows.mat` 拖入 Material 字段

- [ ] **Step 3: Verify in Play Mode**

1. 进入 Play Mode
2. 确认草叶渲染正常（无报错，密度纹理工作）
3. 旋转相机观察 Contact Shadows 效果
4. 调整 `_ShadowStrength` 和 `_MaxRayLength` 到满意值
5. 检查 Frame Debugger 确认 `ContactShadows` pass 出现在 AfterRenderingOpaques

---

### Task 7: Commit and Verify

- [ ] **Step 1: Review all changes**

```bash
git diff --stat
git status
```

- [ ] **Step 2: Commit**

```bash
git add Assets/Scripts/GrassCS.compute
git add Assets/Scripts/Grass.cs
git add Assets/BerzierCurver/BezierCruver.shader
git add Assets/Scripts/ContactShadowsFeature.cs
git add Assets/Shaders/ContactShadows.shader
git add Assets/Shaders/ContactShadows.mat
git commit -m "feat: 草叶阴影渲染 — Density AO + Screen-Space Contact Shadows"
```
