# Handoff: GPU-Driven Grass Rendering — 地形适配 + 随机旋转 完成，下一步距离/视锥剔除

## 项目概述

Unity 2022.3 LTS (URP 14.0.12) GPU-driven 草地渲染系统。使用 `DrawMeshInstancedIndirect` 进行 GPU 实例化绘制。

## 当前状态

最新 commit: `64caf19 草叶适应地形放置+Rotation Jitter Strength控制草叶任意角度旋转`

### 已完成的修改（本次会话）

1. **地形高度适配修复** — Compute shader 中 `Texture2D<uint>` → `Texture2D<float4>` 解决 R16_UNORM 纹理格式不匹配问题（根因：uint 声明与浮点纹理格式不兼容，D3D11 返回全零导致高度采样失效）
2. **UV 计算修正** — 移除 `+ 0.5` 偏移；`_TerrainSize` 从 float→float2 支持非正方形地形；C# 端对应改为 `SetVector(float2(size.x, size.z))`
3. **随机旋转功能** — `GrassBlade` 结构体新增 `float rotation` 字段，compute shader 中用独立 hash 生成随机旋转角，vertex shader 中对 `localPos` 做 Y 轴旋转矩阵

### 当前数据流（完整三阶段）

```
阶段1: 网格生成 (GrassBladeMesh.BuildMesh)
  顶点颜色: R=t(高度参数), G=left/right side

阶段2: Compute Shader 散布 (GlassCS.compute)
  id.xy → grid pos → hash jitter(xz) → + _Origin
    → [if _UseTerrain] UV计算 → 边界检查 → 密度过滤 → 高度采样(Y)
    → hash rotation → GrassBlade{position, rotation} → Append buffer

阶段3: 实例渲染 (BezierCruver.shader)
  _GrassBlades[instanceID] → blade.position + rotateY(bezier(t) + width)
  → TransformWorldToHClip → frag: lerp(bottom, top, t)
```

### 关键文件

| 文件 | 角色 |
|------|------|
| `Assets/Scripts/RenderGlass.cs` | 入口 — buffer 管理, compute dispatch, DrawMeshInstancedIndirect |
| `Assets/Scripts/GrassBladeMesh.cs` | 程序化草叶 mesh 生成 |
| `Assets/Scripts/GlassCS.compute` | Compute shader — GPU 散布 blade 位置/旋转 |
| `Assets/BerzierCurver/BezierCruver.shader` | 草叶 shader — bezier 曲线顶点变形, Y轴旋转 |
| `Assets/BerzierCurver/BezierCurver.hlsl` | HLSL bezier 库函数 |
| `Assets/BerzierCurver/BezierCurver.cs` | C# bezier 工具 + Editor Gizmo |

### 重要技术细节

- **GrassBlade struct** (compute shader & vertex shader 必须一致):
  ```hlsl
  struct GrassBlade {
      float3 position;   // 世界空间位置 (12 bytes)
      float rotation;    // Y轴旋转角, 弧度 (4 bytes)
  };
  ```
- **Buffer stride**: `sizeof(float) * 4 = 16 bytes` (C# 与 shader 端一致)
- **Append buffer**: `AppendStructuredBuffer<GrassBlade>`，通过 `ComputeBuffer.CopyCount` 获取实例数量写入 indirect args
- **_HeightMap**: `Texture2D<float4>` 绑定到 terrain 的 R16_UNORM RenderTexture
- **_DetailMap**: `Texture2D<float4>` 绑定到用户密度图或 `Texture2D.whiteTexture`
- **Shader 命名 typo**: `_TipJitterStength` (少了一个 'r')——必须保持与 Properties 一致
- **C# 命名 typo**: `grassSapcing` (少了 'a')——必须保持

### Inspector 参数

```
[Header("草叶形状")]
segments (1-8), height (0.1-3), width (0.01-0.3), tipSharpness (0.1-1)

jitterStrength (0-2)         — 位置抖动强度
rotationJitterStrength (0-π) — 旋转抖动强度 (弧度)
grassSapcing (0.1)           — 草叶间距
resolution (128)             — 网格分辨率

material, computeShader, terrain, densityMap — 资源引用
```

---

## 下一步：基于距离和视锥的剔除优化

### 目标

减少 GPU 实例化绘制调用中的无效实例数量，提升性能。当前所有在 resolution×resolution 网格内通过地形/密度检查的 blade 都会被 Append 并绘制。

### 可能的实现方式

#### 方案 A：Compute Shader 中做剔除（推荐）

在 `CSMain` 中 `Append` 之前增加判断：

1. **视锥剔除**：传入 camera 的 6 个 frustum plane，判断 `blade.position` 是否在视锥内
2. **距离剔除**：传入 camera 世界位置 + maxDistance，`distance(blade.position, camPos) > maxDistance` 则跳过

优点：直接在源头减少 Append 数量，DrawMeshInstancedIndirect 的实例数自动缩减。
需传入 shader 的数据：`float4[6] _FrustumPlanes`, `float3 _CameraPosition`, `float _MaxDrawDistance`

#### 方案 B：Hi-Z / GPU Culling + Indirect Draw

- 额外 compute pass 做 GPU culling
- 写入 visible list → 用 `DrawMeshInstancedIndirect` 的 count buffer
- 更高级但更复杂

### 关键参考

- Unity Camera API: `GeometryUtility.CalculateFrustumPlanes(camera)` 获取 frustum planes
- Compute shader 中 plane-distance 测试: `dot(plane.xyz, position) + plane.w > 0` 表示在 plane 内侧
- 当前 `bounds` 参数 (`Vector3.one * 10000f`) 已提供最粗粒度的 AABB 视锥剔除，需要更精细的 per-instance 剔除

### 建议的修改范围

- `GlassCS.compute`: 新增 `_FrustumPlanes[6]`, `_CameraPos`, `_MaxDrawDistance`，在 CSMain 中剔除
- `RenderGlass.cs`: 每帧获取 camera frustum planes 和位置，传入 compute shader；新增 distance 参数

### 潜在坑点

- Frustum planes 的坐标空间一致性（C# 传入世界空间 planes → compute shader 中 blade.position 也是世界空间）
- Append buffer 的 race condition：多线程并发 Append，剔除逻辑不能引入额外的线程安全问题（简单的 if-return 在 Append 之前是安全的）
- 视锥剔除不要太激进——草叶有一定高度，根部在视锥内不代表整个叶片可见，但 per-instance 剔除只考虑根部位置是合理的近似
