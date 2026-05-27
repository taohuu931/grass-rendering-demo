# Grass Shadow Rendering Design

**Date**: 2026-05-28
**Status**: Approved

## Goal

为 GPU-instanced 草地添加两种阴影效果：草叶间相互遮挡（Density AO）和草叶投射到地面的接触阴影（Screen-Space Contact Shadows）。性能预算 1.5-2ms GPU。

## Approach

方案 B — Screen-Space Contact Shadows + Density AO：
- **组件 1 (Density AO)**：GrassCS 在散射 blade 时同步输出密度信息，fragment shader 采样邻域密度衰减 ambient/diffuse，实现草叶互遮挡
- **组件 2 (Contact Shadows)**：URP Renderer Feature 全屏后处理，屏幕空间沿光源方向射线步进，检测草叶对地面的遮挡

## Component 1: Density AO

### 数据流

```
GrassCS.compute
  ├─ blade 通过 culling → Append to _GrassBlades
  └─ blade 通过 culling → _Density[gridIndex] = 1.0  (新增)

BezierCruver.shader (fragment)
  ├─ worldPos → density UV
  ├─ SampleDensity3x3(uv) → 平均密度
  └─ ao = lerp(1.0, 0.4, saturate(density * 1.5))
     diffuse *= ao; ambient *= ao
```

### 密度 buffer 清零

每个 thread 先无条件写入 0 到 density buffer 对应位置，后续 blade 存活时覆盖为 1.0。每个 grid cell 对应唯一 thread，无竞争条件，无需原子操作。一次 dispatch 同时完成清空和写入。

### 密度采样逻辑

每个 grid cell 最多 1 blade，密度 buffer 值为 0 或 1。Fragment shader 中取 3×3 邻域平均，2/3 邻域有 blade 时 AO 达到最大衰减（ao = 0.4）。

### 文件改动

| File | Change |
|------|--------|
| `Assets/Scripts/GrassCS.compute` | 新增 `RWStructuredBuffer<float> _Density`；blade 存活后写入 1.0 |
| `Assets/BerzierCurver/BezierCruver.shader` | 新增 density buffer 声明 + 3×3 采样 + AO 衰减逻辑 |
| `Assets/Scripts/Grass.cs` | 创建/绑定/释放 density buffer；同步 `_DensityAOStrength` 到 material |

### 新增 Shader Property

```hlsl
_DensityAOStrength ("Density AO Strength", Range(0, 2)) = 1.0
```

### 性能

Compute shader 多一次 buffer write + fragment 多 9 次 texture sample，总开销 ~0.15ms。

## Component 2: Contact Shadows

### 数据流

```
[Opaque + Grass render] → depth buffer 完整
         ↓
ContactShadowsPass (fullscreen blit, AfterRenderingOpaques)
  ├─ 从 depth + UV 重建世界坐标
  ├─ 沿 _MainLightDirection 步进 (12 steps × 0.5m)
  ├─ 每步：投影到屏幕空间 → 采样 depth → 比较是否被遮挡
  └─ 输出 shadow mask → 叠加到 color buffer
```

### 射线步进算法

```
worldPos = ComputeWorldSpacePosition(uv, depth, UNITY_MATRIX_I_VP)
for i in 1.._StepCount:
    marched = worldPos + lightDir * (i / _StepCount * _MaxDistance)
    marchedUV = WorldToScreenUV(marched)
    if out of screen: break
    if IsBehindSurface(marched, SampleSceneDepth(marchedUV)):
        shadow += 1
shadow = 1 - (shadow / _StepCount) * _Intensity
```

### 新增文件

| File | Role |
|------|------|
| `Assets/Scripts/ContactShadowsFeature.cs` | URP ScriptableRendererFeature — Inspector 参数暴露、pass 注册 |
| `Assets/Scripts/ContactShadowsPass.cs` | URP ScriptableRenderPass — 全屏绘制、RT 绑定、shader 参数设置 |
| `Assets/BerzierCurver/ContactShadows.hlsl` | HLSL — 屏幕空间射线步进核心算法 |
| `Assets/BerzierCurver/ContactShadows.shader` | 全屏 blit shader — 顶点/片段 wrapper |

### Renderer Feature 参数

| 参数 | 类型 | 默认值 | 说明 |
|------|------|--------|------|
| `stepCount` | int | 12 | 射线步数 |
| `maxDistance` | float | 0.5 | 阴影最大投射距离（米） |
| `intensity` | float | 1.0 | 阴影强度 |
| `softness` | float | 1.0 | 阴影边缘柔和度 |

### 渲染事件插入点

`RenderPassEvent.AfterRenderingOpaques` — 地形和草叶都已写入 depth buffer，可以正确检测遮挡。

### 性能

全屏 1080p 12 步射线步进：~1.0-1.5ms GPU。

## 配置步骤

ContactShadowsFeature 需手动添加到 URP Renderer Asset 的 Renderer Features 列表（类似 URP 内置的 SSAO、Decal 等功能）。

## 不改变的部分

- `DrawMeshInstancedIndirect` 管线不变
- 地形 shader 不改动
- GrassBladeMesh 不改动
- BezierCurver.hlsl 不改动
- 现有 culling 逻辑不变
