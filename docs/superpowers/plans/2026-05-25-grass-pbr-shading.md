# Grass PBR Shading Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 用双面 PBR + 透射光近似替换 BezierCruver.shader 中简单的颜色渐变

**Architecture:** 扩展 shader Varyings 传递 worldPos/worldNormal，前表面走 URP LightingPhysicallyBased，后表面用 saturate(V·L) × t 实现厚度衰减透射光。C# 侧在 SyncMaterialProperties 同步 4 个新属性。

**Tech Stack:** Unity 2022.3 LTS, URP 14.0.12, HLSL, C#

---

### Task 1: Shader Properties 块和 HLSL 变量声明

**Files:**
- Modify: `Assets/BerzierCurver/BezierCruver.shader`

- [ ] **Step 1: 在 Properties 块末尾 `}` 前添加 PBR 属性**

在 `_BaseColor` 和 `[Header(Shading)]` 之间插入新的 PBR header 和属性：

```hlsl
        [Header(PBR)]
        _Metallic            ("Metallic",            Range(0,1)) = 0.0
        _Roughness           ("Roughness",           Range(0,1)) = 0.7
        _SubsurfaceColor     ("Subsurface Color",    Color)      = (0.1, 0.3, 0.0, 1)
        _SubsurfaceStrength  ("Subsurface Strength", Range(0,2)) = 0.5
```

具体编辑：在 Properties 块中，`_BaseColor` 行之后、`[Header(Shading)]` 行之前插入上述 5 行。

- [ ] **Step 2: 在 HLSL 变量声明区添加对应声明**

在现有的 `_TopColor`/`_ButtomColor` 声明附近（第 59-60 行附近）添加：

```hlsl
            float  _Metallic;
            float  _Roughness;
            float4 _SubsurfaceColor;
            float  _SubsurfaceStrength;
```

- [ ] **Step 3: 添加 URP Lighting 头文件引用**

在当前 `#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"` 之后添加：

```hlsl
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
```

- [ ] **Step 4: 提交** — 此时 Properties 可出现在 Material Inspector 中，但尚未影响渲染

---

### Task 2: 扩展 Varyings 和 Vertex Shader 输出

**Files:**
- Modify: `Assets/BerzierCurver/BezierCruver.shader`

- [ ] **Step 1: 修改 Varyings 结构体，添加 worldPos 和 worldNormal**

将当前 Varyings（约第 68-71 行）：

```hlsl
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float t : TEXCOORD0;
            };
```

替换为：

```hlsl
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float t : TEXCOORD0;
                float3 worldPos : TEXCOORD1;
                float3 worldNormal : TEXCOORD2;
            };
```

- [ ] **Step 2: 在 vertex shader 末尾，将 worldPos 和 worldNormal 写入 OUT**

在 vert 函数中，`OUT.positionCS = TransformWorldToHClip(worldPos);` 之前，添加：

```hlsl
            OUT.worldPos = worldPos;
```

在 `OUT.t = t;` 之后，`return OUT;` 之前，添加：

```hlsl
            OUT.worldNormal = worldNormal;
```

具体来说，vert 函数末尾变成：

```hlsl
            OUT.worldPos = worldPos;
            OUT.worldNormal = worldNormal;
            OUT.positionCS = TransformWorldToHClip(worldPos);
            OUT.t = t;
            return OUT;
```

- [ ] **Step 3: 提交** — vertex shader 现在传递世界坐标和法线到 fragment shader

---

### Task 3: Fragment Shader PBR 重写

**Files:**
- Modify: `Assets/BerzierCurver/BezierCruver.shader`

- [ ] **Step 1: 替换 frag 函数签名，加入 SV_IsFrontFace 语义**

将：

```hlsl
            half4 frag(Varyings i) : SV_Target
```

替换为：

```hlsl
            half4 frag(Varyings i, bool isFrontFace : SV_IsFrontFace) : SV_Target
```

- [ ] **Step 2: 重写 frag 函数体**

将当前的：

```hlsl
            {
                return lerp(_ButtomColor, _TopColor, i.t);
            }
```

替换为：

```hlsl
            {
                half3 albedo = lerp(_ButtomColor.rgb, _TopColor.rgb, i.t);
                float3 viewDirWS = GetWorldSpaceNormalizeViewDir(i.worldPos);
                
                if (isFrontFace)
                {
                    half3 specular = lerp(kDieletricSpec.rgb, albedo, _Metallic);
                    half smoothness = 1.0 - _Roughness;

                    BRDFData brdfData;
                    InitializeBRDFData(albedo, _Metallic, specular, smoothness, 1.0, brdfData);

                    Light mainLight = GetMainLight();
                    half3 color = LightingPhysicallyBased(brdfData, mainLight, i.worldNormal, viewDirWS);
                    color += SampleSH(i.worldNormal) * albedo * 0.5;

                    return half4(color, 1.0);
                }
                else
                {
                    Light mainLight = GetMainLight();
                    half3 color = _SubsurfaceColor * mainLight.color *
                        saturate(dot(viewDirWS, mainLight.direction)) *
                        i.t * _SubsurfaceStrength;
                    color += SampleSH(-i.worldNormal) * _SubsurfaceColor * 0.3;

                    return half4(color, 1.0);
                }
            }
```

- [ ] **Step 3: 确认 Tags 已有 `"RenderPipeline"="UniversalPipeline"`** — 第 23 行已存在，无需修改。`Lighting.hlsl` 依赖此 tag。

- [ ] **Step 4: 提交** — shader PBR 着色完成

---

### Task 4: Grass.cs SyncMaterialProperties 同步新增属性

**Files:**
- Modify: `Assets/Scripts/Grass.cs`

- [ ] **Step 1: 添加新的 PropertyToID**

在类顶部现有 `static readonly int` 声明区域的 `bladeWidthID` 之后添加：

```csharp
    private static readonly int
        metallicID = Shader.PropertyToID("_Metallic"),
        roughnessID = Shader.PropertyToID("_Roughness"),
        subsurfaceColorID = Shader.PropertyToID("_SubsurfaceColor"),
        subsurfaceStrengthID = Shader.PropertyToID("_SubsurfaceStrength");
```

- [ ] **Step 2: 在 SyncMaterialProperties 方法中添加属性同步**

在 `SyncMaterialProperties()` 方法末尾，`}` 之前添加：

```csharp
        material.SetFloat(metallicID, 0f);
        material.SetFloat(roughnessID, 0.7f);
        material.SetColor(subsurfaceColorID, new Color(0.1f, 0.3f, 0.0f, 1f));
        material.SetFloat(subsurfaceStrengthID, 0.5f);
```

- [ ] **Step 3: 提交** — C# 侧同步完成

---

### Task 5: 清理无用变量

**Files:**
- Modify: `Assets/BerzierCurver/BezierCruver.shader`

- [ ] **Step 1: 删除不再使用的 HLSL 变量声明**

当前 PBR 着色不再使用 `_BaseColor`（因为使用了 `_ButtomColor` 和 `_TopColor` 的 lerp），但 `_BaseColor` 仍保留在 Properties 中供未来扩展。不在本次计划中删除。

检查：`_TopColor`、`_ButtomColor` 仍在 fragment shader 的 `lerp` 中使用，保留。

**此任务无代码变更，确认即可。**

- [ ] **Step 2: 提交最终版本**

---

### 验证清单

在 Unity Editor 中验证：

1. Material Inspector 中 [PBR] 区块出现 4 个新属性
2. 前表面（相机看草叶正面）有明显 diffuse + specular 光照
3. 转动相机到逆光方向（视线和太阳方向一致），能看到草叶透光效果
4. 暗面不会全黑，有环境光提亮
5. `_Roughness` 滑块影响 specular 锐度
6. `_SubsurfaceStrength` 滑块影响透射亮度
7. Frame Debugger 确认 draw call 数量不变
