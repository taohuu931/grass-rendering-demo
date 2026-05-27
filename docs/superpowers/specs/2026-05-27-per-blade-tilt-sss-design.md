# 逐叶片 Tilt → 独立次表面散射

## 问题

当前所有叶片共用 `_Tilt` 全局参数 → 贝塞尔控制点 p0~p3 完全相同 → 局部空间切线/法线完全相同 → 逐叶片 SSS 差异仅来自 `blade.rotation`（绕 Y 轴旋转），Y 分量无变化，效果不够写实。

## 方案

每片草叶拥有独立的 `tilt` 值，小幅偏离全局基准。tilt 不同 → p3 不同 → 贝塞尔切线不同 → 法线不同 → 背面 SSS 计算中 `H = normalize(L + N·δ)` 的 N 真正逐叶片变化。

## 改动范围

### 1. 数据结构（shader + compute shader）

```
// 之前: 16 bytes
struct GlassBlade/GrassBlade {
    float3 position;
    float  rotation;
};

// 之后: 20 bytes
struct GlassBlade/GrassBlade {
    float3 position;
    float  rotation;
    float  tilt;
};
```

两个 struct 定义分别在 `GrassCS.compute` 和 `BezierCruver.shader`，必须保持一致。

### 2. Compute Shader（GrassCS.compute）

- 新增全局参数：`float _Tilt`（基准值）、`float _TiltJitterStrength`（抖动幅度）
- 用独立 hash seed 生成每片叶的 tilt：`tilt = _Tilt + (hash * 2 - 1) * _TiltJitterStrength`
- clamp 到 [0.1, 2.0] 防止极端值
- 写入 `GlassBlade` 输出

### 3. Vertex Shader（BezierCruver.shader）

- `GetP3(_Height, blade.tilt)` 替代 `GetP3(_Height, _Tilt)`
- p3 变化自动带动 `GetP1P2` 中的 `bladeDir` 变化 → p1/p2 跟随 → 整条贝塞尔曲线自动适配
- 下游切线/法线/世界坐标全部自动响应，无需额外改动

### 4. C#（Grass.cs）

- 新增 `public float tiltJitterStrength = 0.3f`
- 新增两个 PropertyToID：`Shader.PropertyToID("_Tilt")`、`Shader.PropertyToID("_TiltJitterStrength")`
- `DispatchComputeShader()` 中传入两个新参数
- 全局 `_Tilt` 已有（shader Properties 中定义），C# 侧之前未显式传入 compute shader，本次补齐

### 5. Shader Properties（BezierCruver.shader）

- Properties 块中 `_Tilt` 已存在，无需新增
- 仅需确认 compute shader 也能消费该值（通过 C# 侧 `SetFloat` 桥接）

## 不涉及

- 片段着色器 SSS 公式不变（已在上一次改动中升级为 Frostbite 2 模型）
- 正面 PBR 着色不变
- 内存管理代码无需调整（buffer stride 由 struct 大小自动决定）
