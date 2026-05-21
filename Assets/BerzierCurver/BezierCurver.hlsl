#ifndef BEZIER_CURVER_INCLUDED
#define BEZIER_CURVER_INCLUDED

// ─────────────────────────────────────────────
// 三阶贝塞尔曲线工具库
// 用法：在 Shader 中 #include "BezierCurver.hlsl"
// ─────────────────────────────────────────────


// ── Hash 函数：输入任意 float2，输出 [0,1] 的伪随机 float2
  float2 HashFloat2(float2 p)
  {
      float  t = dot(p, float2(12.9898, 78.233));
      float2 q = float2(t, t * 1.61803398875);
      return frac(sin(q) * 43758.5453);
  }

// 核心插值：给定四个控制点和参数 t，返回曲线上的点
// t ∈ [0,1]，0 = p0 起点，1 = p3 终点
float3 BezierEvaluate(float3 p0, float3 p1,
    float3 p2, float3 p3, float t)
{
    float  u  = 1.0 - t;
    float  u2 = u * u;
    float  u3 = u2 * u;
    float  t2 = t * t;
    float  t3 = t2 * t;

    return u3         * p0
           + 3.0*u2*t   * p1
           + 3.0*u *t2  * p2
           +     t3     * p3;
}

// 一阶导数（切线方向，未归一化）
// 用于获取曲线在 t 处的朝向
float3 BezierTangent(float3 p0, float3 p1,
    float3 p2, float3 p3, float t)
{
    float  u  = 1.0 - t;
    return 3.0*u*u   * (p1 - p0)
           + 6.0*u*t   * (p2 - p1)
           + 3.0*t*t   * (p3 - p2);
}

// ── 草叶专用：用贝塞尔曲线计算顶点偏移 ──────────────
//
// 把草叶的弯曲建模成一条贝塞尔曲线：
//   P0 = 根部（固定不动）
//   P1 = 根部上方控制点（受风力小幅偏移）
//   P2 = 叶尖下方控制点（受风力大幅偏移）
//   P3 = 叶尖（受风力最大偏移）
//
// 参数：
//   rootPos     — 草叶根部世界坐标
//   tipOffset   — 叶尖在风力下的总位移向量（XZ 平面）
//   t           — UV.y，0=根部 1=叶尖
//
// 返回：该顶点在曲线上的世界坐标
float3 GrassBezierPosition(float3 rootPos, float3 tipOffset, float t)
{
    float3 p0 = rootPos;
    float3 p1 = rootPos + tipOffset * 0.1;   // 根部几乎不动
    float3 p2 = rootPos + tipOffset * 0.6;   // 中段开始弯
    float3 p3 = rootPos + tipOffset;         // 叶尖完全偏移

    return BezierEvaluate(p0, p1, p2, p3, t);
}

#endif // BEZIER_CURVER_INCLUDED