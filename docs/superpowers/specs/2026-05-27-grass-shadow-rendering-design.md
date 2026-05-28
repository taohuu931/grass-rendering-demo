# Grass Shadow Rendering Design

**Date**: 2026-05-27
**Status**: Draft

## Goal

给 GPU-driven 草地增加两层阴影：(B) 草叶互遮挡 + (C) 草叶投射地面阴影。性能目标：总开销 1-3ms GPU time。

## Approach

方案 B — **Density AO + Screen-Space Contact Shadows**：

| 阴影类型 | 技术 | 核心思路 |
|---------|------|---------|
| B 草叶互遮挡 | Density AO | GrassCS 写密度纹理，fragment shader 采样衰减 ambient |
| C 地面投射阴影 | Contact Shadows | Renderer Feature 屏幕空间射线步进，沿主光源方向检测遮挡 |

## Component 1: Density AO

### 数据流

```
GrassCS (compute)                     BezierCruver (fragment)
─────────────────                     ───────────────────────
每个线程向 _DensityMap[id.xy]         采样 _DensityMap(bladeWorldUV)
原子写入 1.0                          ao = 1 - density * strength * t
                                     diffuse *= ao
                                     ambient *= ao
```

### Density Map

- 类型：`RWTexture2D<float>`，分辨率 = `resolution × resolution`
- 每个 compute shader thread 在自己的 `id.xy` 位置写 `1.0`
- Fragment shader 端做 3×3 模糊采样（模拟邻居密度），避免 0/1 二值跳变
- UV 换算：`uv = (worldPos.xz - _Origin.xz) / (resolution * grassSpacing)`

### AO 公式

```
float density = SampleDensityBlur3x3(uv);
float ao = 1.0 - density * _DensityAOStrength * (1.0 - t);
// t=0(根部): 最强AO; t=1(叶尖): 无AO
```

`_DensityAOStrength` 暴露为 shader property，Range(0, 2)，默认 0.8。

### 开销

无额外 pass。GrassCS 多一次纹理写入，fragment 多一次纹理采样 + 3×3 采样 → 约 9 次纹理读取。总体 < 0.1ms。

## Component 2: Screen-Space Contact Shadows

### 管线位置

URP Renderer Feature，注入点在 `RenderPassEvent.AfterRenderingOpaques`（草已写入 depth，地形已渲染完毕）。

### 算法

屏幕空间射线步进，沿主光源方向从每个像素出发：

```
1. 从 _CameraDepthTexture 重建世界坐标
2. 沿 _MainLightDirection 方向，步进 N 步
3. 每步投影回屏幕空间，比较当前深度与 depth buffer：
   - 如果射线深度 > depth buffer 深度 → 被遮挡，累积 shadow
4. shadow 随步进距离增加而减弱（根部附近更强）
```

### 参数

| 参数 | 默认值 | 说明 |
|------|--------|------|
| `_NumSteps` | 12 | 步进步数 |
| `_MaxRayLength` | 0.5m | 最大追踪距离（世界单位） |
| `_ShadowStrength` | 0.6 | 阴影强度 |
| `_Thickness` | 0.02 | 深度比较厚度阈值 |

### 开销

全屏 pass，~2ms（12 步 + 深度采样）。可通过降低步数调节。

## Files Changed

| File | Change |
|------|--------|
| `Assets/Scripts/GrassCS.compute` | 增加 `RWTexture2D<float> _DensityMap` 写入 |
| `Assets/BerzierCurver/BezierCruver.shader` | 增加 density 采样 + AO 衰减逻辑；新增 `_DensityMap` 纹理属性 |
| `Assets/Scripts/Grass.cs` | 创建/管理 density RenderTexture，传给 compute shader 和 material |
| `Assets/Scripts/ContactShadowsFeature.cs` | **新文件** — URP Renderer Feature，注入 contact shadows pass |
| `Assets/Shaders/ContactShadows.shader` | **新文件** — 屏幕空间射线步进 shader |

## Known Limitations

- **Contact Shadows 仅屏幕内有效**：旋转相机时阴影会消失，这是所有屏幕空间技术的固有局限
- **Contact Shadows 仅对 depth buffer 中存在的遮挡物有效**：如果草叶因距离剔除未渲染，其阴影也不会出现
- **Density AO 是粗略近似**：不区分光照方向，逆光和顺光方向衰减量相同
- **仅主方向光**：Contact Shadows 只用 `_MainLightPosition`/`_MainLightDirection`

## Future Extensions

- 可将 Contact Shadows 替换为 Custom Shadow Map（方案 A），解决屏幕空间局限
- Density AO 可结合 `_MainLightDirection` 做方向性遮挡（hemispheric AO）
- 启用 URP 内置 SSAO 作为环境光遮蔽补充（与 Contact Shadows 正交，不冲突）
