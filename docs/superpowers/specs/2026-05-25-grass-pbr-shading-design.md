# Grass PBR Shading Design

**Date**: 2026-05-25  
**Status**: Approved

## Goal

用带次表面散射近似的双面 PBR 着色替换当前 `BezierCruver.shader` 中简单的颜色渐变，保持 GPU instancing 的性能优势。

## Approach

方案 B — 双面着色 + 透射光：
- **前表面**：URP Standard PBR (Disney diffuse + GGX specular)，仅主方向光
- **后表面**：透射光近似（逆光时半透明效果），利用 `t` 梯度控制厚度衰减

## Data Flow Changes

### Varyings 扩展

vertex shader 已计算 worldPos 和 worldNormal，当前未传递到 fragment shader：

| 字段 | 语义 | 用途 |
|------|------|------|
| `positionCS` | SV_POSITION | 光栅化（已有） |
| `t` | TEXCOORD0 | 根部→叶尖参数（已有） |
| `worldPos` | TEXCOORD1 | 视线方向 V、光源方向 L |
| `worldNormal` | TEXCOORD2 | 前表面 diffuse + specular |

前/后表面用 HLSL `IS_FRONT_VFACE` 半自动语义区分，不需额外 Varyings。

### Shader Properties (Properties 块新增)

```hlsl
[Header(PBR)]
_Metallic            ("Metallic",            Range(0,1)) = 0.0
_Roughness           ("Roughness",           Range(0,1)) = 0.7
_SubsurfaceColor     ("Subsurface Color",    Color)      = (0.1, 0.3, 0.0, 1)
_SubsurfaceStrength  ("Subsurface Strength", Range(0,2)) = 0.5
```

### Fragment Shader 逻辑

```
albedo = lerp(_ButtomColor.rgb, _TopColor.rgb, t)

前表面 (IS_FRONT_VFACE > 0):
    BRDFData brdf;
    InitializeBRDFData(albedo, _Metallic, specular, _Roughness, alpha, brdf);
    color = LightingPhysicallyBased(brdf, mainLight, normal, viewDir);
    color += SampleSH(normal) * albedo * 0.5;  // 环境光

后表面 (IS_FRONT_VFACE < 0):
    // 逆光时透射最强：V 和 L 方向一致时 dot(V, L) = 1
    // t 控制厚度衰减：叶尖(t=1)透射最强，根部(t=0)几乎不透
    color = _SubsurfaceColor * mainLight.color * 
            saturate(dot(viewDir, mainLight.direction)) * 
            t * _SubsurfaceStrength;
    color += SampleSH(-normal) * _SubsurfaceColor * 0.3;
```

## Files Changed

| File | Change |
|------|--------|
| `Assets/BerzierCurver/BezierCruver.shader` | Varyings 扩展 + fragment shader PBR 重写 |
| `Assets/Scripts/Grass.cs` | `SyncMaterialProperties()` 同步新的 PBR 属性 |

## Performance

- 新增 fragment shader ALU 约 25 条指令
- 前表面：`LightingPhysicallyBased` 使用 URP 内置优化路径，单光源下开销可控
- 后表面：逻辑更轻，仅透射光计算
- 草叶像素覆盖率极小（几何体细长），fragment shader 成本增加对总帧时间影响很有限
- 不改变 GPU instancing 管线，不增加 draw call
