using UnityEngine;

public class BezierCurver : MonoBehaviour
{
    [Header("控制点（世界空间）")]
    public Transform p0; // 起点
    public Transform p1; // 控制点1
    public Transform p2; // 控制点2
    public Transform p3; // 终点

    [Header("采样设置")]
    [Range(2, 64)] public int sampleCount = 20;

    // ── 核心：三阶贝塞尔插值 ──────────────────────────────
    // t ∈ [0,1]，返回曲线上对应点的世界坐标
    public static Vector3 Evaluate(Vector3 p0, Vector3 p1,
                                   Vector3 p2, Vector3 p3, float t)
    {
        float u  = 1f - t;
        float u2 = u * u;
        float u3 = u2 * u;
        float t2 = t * t;
        float t3 = t2 * t;

        return u3       * p0
             + 3*u2*t   * p1
             + 3*u*t2   * p2
             +    t3    * p3;
    }

    // 用成员 Transform 调用的便捷版本
    public Vector3 Evaluate(float t)
    {
        if (p0 == null || p1 == null || p2 == null || p3 == null)
        {
            Debug.LogWarning("BezierCurver: 请先在 Inspector 中指定四个控制点！");
            return transform.position;
        }
        return Evaluate(p0.position, p1.position, p2.position, p3.position, t);
    }

    // 返回 t 处的切线方向（一阶导数，已归一化）
    public Vector3 GetTangent(float t)
    {
        float u = 1f - t;
        Vector3 tangent = 3 * u*u * (p1.position - p0.position)
                        + 6 * u*t * (p2.position - p1.position)
                        + 3 * t*t * (p3.position - p2.position);
        return tangent.normalized;
    }

    // 用等距 t 采样，返回曲线点数组（方便其他脚本取用）
    public Vector3[] GetPoints()
    {
        var pts = new Vector3[sampleCount];
        for (int i = 0; i < sampleCount; i++)
            pts[i] = Evaluate((float)i / (sampleCount - 1));
        return pts;
    }

#if UNITY_EDITOR
    // ── Scene 视图里画出曲线和控制点连线 ────────────────────
    void OnDrawGizmos()
    {
        if (p0 == null || p1 == null || p2 == null || p3 == null) return;

        // 控制点连线（虚线感用灰色）
        Gizmos.color = new Color(1, 1, 1, 0.3f);
        Gizmos.DrawLine(p0.position, p1.position);
        Gizmos.DrawLine(p3.position, p2.position);

        // 控制点球
        Gizmos.color = Color.yellow;
        Gizmos.DrawSphere(p1.position, 0.05f);
        Gizmos.DrawSphere(p2.position, 0.05f);

        // 曲线本体（绿色）
        Gizmos.color = Color.green;
        Vector3 prev = Evaluate(0f);
        int drawSteps = 40;
        for (int i = 1; i <= drawSteps; i++)
        {
            Vector3 curr = Evaluate((float)i / drawSteps);
            Gizmos.DrawLine(prev, curr);
            prev = curr;
        }
    }
#endif
}
