# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project Overview

Unity URP 项目，仿对马岛风格的大面积草地渲染。使用 Compute Shader + GPU Instancing 实现高性能的草叶群体渲染，草叶弯曲通过三阶贝塞尔曲线（Cubic Bezier）计算。

## Tech Stack

- **Unity** 2022.3.62f3
- **URP** 14.0.12
- **渲染方式**：`ComputeShader` + `Graphics.DrawMeshInstancedIndirect`

## Project Structure

```
Assets/
├── Scripts/
│   └── GrassBladeMesh.cs        # 单根草叶网格程序化生成（CPU 端构建顶点/索引）
├── BerzierCurver/
│   ├── BezierCurver.cs          # 贝塞尔曲线编辑工具（Scene 视图可视化）
│   ├── BezierCurver.hlsl        # 贝塞尔曲线 GPU 函数库（BezierEvaluate/BezierTangent/GrassBezierPosition）
│   └── BezierCruver.shader      # 草叶着色器（顶点阶段用贝塞尔弯曲 + 片元阶段 PBR 光照/阴影）
├── Computer Shaders/
│   ├── Glass.cs                 # 主渲染控制器（管理 ComputeBuffer、调度 ComputeShader、DrawMeshInstancedIndirect）
│   └── GlassCS.compute          # 草叶位置生成（网格布局 + Hash 随机抖动）
├── Materials/
│   └── GrassMat.mat             # 草材质（关联 BezierCruver Shader）
├── Textures/
│   ├── albedo.png               # 草叶漫反射贴图
│   └── gloss.png                # 草叶光泽度贴图（R 通道存粗糙度）
├── Settings/                    # URP 渲染管线配置档（Balanced/HighFidelity/Performant）
└── Scenes/
    └── SampleScene.unity        # 测试场景
```

## Architecture

### 渲染管线流程

1. **`GrassBladeMesh.BuildMesh()`** — CPU 端构建单根草叶的三角形网格（包含 segments 分段、uv、顶点颜色存储高度参数 t）
2. **`Glass.Awake()`** — 初始化 ComputeBuffer，将草叶网格的顶点数据（triangles/positions/colors/uvs）上传到 GPU StructuredBuffer
3. **`Glass.Update()`** — 每帧调用 `ComputeShader.Dispatch()`，在 GPU 上生成 `resolution×resolution` 个草叶位置（带 Hash 随机抖动）
4. **`Glass.LateUpdate()`** — `ComputeBuffer.CopyCount` 获取实际生成的实例数，调用 `Graphics.DrawMeshInstancedIndirect` 进行 GPU Instancing 绘制
5. **`BezierCruver.shader`** — 顶点着色器根据 `SV_InstanceID` 读取 blade 位置和顶点索引，用贝塞尔曲线计算弯曲形状；片元着色器执行 URP PBR 光照计算（主光源阴影、球谐间接光、BRDF）

### 着色器特性

- 三阶贝塞尔曲线模拟草叶弯曲（控制点 p1/p2 偏移控制弯曲度）
- 法线偏移实现草叶视差厚度效果（`_CurvedNormalAmount`）
- 底部→顶部颜色渐变（`_ButtomColor` / `_TopColor`）
- 基于 albedo 贴图 + gloss 贴图的草叶纹理细节
- URP `DirectBRDF` 光照 + `SampleSH` 球谐间接光 + 阴影级联

### 已知问题

- `GlassCS.compute` 第 26 行判断条件 `if (id.x >= _Resolution || id.y >= _Resolution)` 看起来有 bug（本意是只在网格内生成，但条件写反了——只有超出范围才执行 Append）

## Key Classes

| File | Class | Purpose |
|------|-------|---------|
| `GrassBladeMesh.cs` | `GrassBladeMesh` | 单根草叶网格程序化生成 |
| `Glass.cs` | `Glass` | 草甸渲染管理器（GPU 实例化调度） |
| `BezierCurver.cs` | `BezierCurver` | 贝塞尔曲线编辑器工具 |
| `BezierCruver.shader` | Shader | 草叶着色器（Bezier 弯曲 + PBR） |
| `BezierCurver.hlsl` | HLSL lib | GPU 贝塞尔函数库 |
| `GlassCS.compute` | Compute Shader | 草叶位置生成 |

## Naming Conventions

- 项目中 `Grass` 被拼写为 `Glass`（如 `Glass.cs`、`GlassCS.compute`），这是历史命名错误，保持统一
