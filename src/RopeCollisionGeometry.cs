using System;
using System.Collections.Generic;
using UnityEngine;

namespace Tuanzi.RopeSpear;

/// <summary>物理查询只返回形状，不负责寻找绕墙最短路径。</summary>
internal interface IRopeCollisionWorld
{
    void Query(Vector2 min, Vector2 max, List<RopeCollider> result);
    void BeginSubstep(float from, float to);
    void FreezeMotion();
}

/// <summary>可选世界状态：只有能验证地形版本且无动态障碍的世界才允许整绳休眠。</summary>
internal interface IRopeWorldState
{
    long GeometryVersion { get; }
    bool HasDynamicColliders { get; }
}

internal sealed class RopeCollider
{
    internal readonly Vector2[] Vertices;
    internal readonly bool OneWay;
    internal float CircleRadius;
    internal Vector2 Center;
    internal Vector2 PreviousCenter;
    internal Vector2 Min;
    internal Vector2 Max;

    internal RopeCollider(Vector2[] vertices, bool oneWay = false)
    {
        Vertices = vertices;
        OneWay = oneWay;
        Min = Max = vertices[0];
        foreach (var p in vertices) { Min = Vector2.Min(Min, p); Max = Vector2.Max(Max, p); }
    }

    internal RopeCollider(Vector2 center, Vector2 previous, float radius)
    {
        Vertices = Array.Empty<Vector2>();
        Center = center;
        PreviousCenter = previous;
        CircleRadius = radius;
        var r = new Vector2(radius, radius);
        Min = Vector2.Min(center, previous) - r;
        Max = Vector2.Max(center, previous) + r;
    }
}

internal struct RopeContact
{
    internal Vector2 Normal;
    internal Vector2 Surface;
    internal float T;
    internal float Depth;
}

/// <summary>
/// 圆/胶囊与凸地形的局部查询。运动线段使用四端点凸包的保守扫掠包络，
/// 二分寻找安全前缀；这是运动碰撞检测，不是沿绳取稀疏采样点。
/// 凸包略大于旋转线段的真实扫掠区域，宁可提前接触，不漏过薄角。
/// </summary>
internal static class RopeCollisionGeometry
{
    internal const float Epsilon = 0.0001f;
    internal const float ContactTolerance = 0.015f;

    internal static bool Finite(Vector2 p) => !(float.IsNaN(p.x) || float.IsNaN(p.y) || float.IsInfinity(p.x) || float.IsInfinity(p.y));
    internal static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
    internal static float Clamp01(float x) => x < 0f ? 0f : x > 1f ? 1f : x;

    internal static Vector2 Closest(Vector2 p, Vector2 a, Vector2 b, out float t)
    {
        var d = b - a;
        t = d.sqrMagnitude < Epsilon * Epsilon ? 0f : Clamp01(Vector2.Dot(p - a, d) / d.sqrMagnitude);
        return a + d * t;
    }

    internal static float SegmentDistance(Vector2 a, Vector2 b, Vector2 c, Vector2 d, out float t, out Vector2 q, out Vector2 surface)
    {
        var u = b - a;
        var v = d - c;
        var w = a - c;
        float aa = Vector2.Dot(u, u), bb = Vector2.Dot(u, v), cc = Vector2.Dot(v, v);
        float dd = Vector2.Dot(u, w), ee = Vector2.Dot(v, w), s;
        if (aa < Epsilon * Epsilon) { s = cc < Epsilon * Epsilon ? 0f : Clamp01(ee / cc); t = 0f; q = a; surface = c + v * s; }
        else if (cc < Epsilon * Epsilon) { t = Clamp01(-dd / aa); q = a + u * t; surface = c; }
        else
        {
            float den = aa * cc - bb * bb;
            t = den > Epsilon * Epsilon ? Clamp01((bb * ee - cc * dd) / den) : 0f;
            s = (bb * t + ee) / cc;
            if (s < 0f) { s = 0f; t = Clamp01(-dd / aa); }
            else if (s > 1f) { s = 1f; t = Clamp01((bb - dd) / aa); }
            q = a + u * t;
            surface = c + v * s;
        }
        return (q - surface).magnitude;
    }

    internal static bool Inside(Vector2 p, Vector2[] poly)
    {
        if (poly.Length < 3) return false;
        for (int i = 0; i < poly.Length; i++)
            if (Cross(poly[(i + 1) % poly.Length] - poly[i], p - poly[i]) < -Epsilon) return false;
        return true;
    }

    private static bool Triangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        if (Math.Abs(Cross(b - a, c - a)) < Epsilon) return false;
        float x = Cross(b - a, p - a), y = Cross(c - b, p - b), z = Cross(a - c, p - c);
        return (x >= -Epsilon && y >= -Epsilon && z >= -Epsilon) || (x <= Epsilon && y <= Epsilon && z <= Epsilon);
    }

    private static bool InHull(Vector2 p, Vector2 a, Vector2 b, Vector2 c, Vector2 d) =>
        Triangle(p, a, b, c) || Triangle(p, a, b, d) || Triangle(p, a, c, d) || Triangle(p, b, c, d);

    internal static bool Allowed(RopeCollider c, Vector2 oldA, Vector2 oldB, float radius)
    {
        // 单向平台只阻挡原先在上面的绳段；下面的绳子可以上穿。
        return !c.OneWay || Math.Min(oldA.y, oldB.y) >= c.Vertices[0].y + radius - ContactTolerance;
    }

    internal static float Distance(Vector2 a, Vector2 b, RopeCollider c, out float t, out Vector2 q, out Vector2 surface)
    {
        if (c.CircleRadius > 0f)
        {
            q = Closest(c.Center, a, b, out t);
            var d = q - c.Center;
            var n = d.sqrMagnitude > Epsilon * Epsilon ? d.normalized : Vector2.up;
            surface = c.Center + n * c.CircleRadius;
            return d.magnitude - c.CircleRadius;
        }
        float best = float.MaxValue;
        t = 0f; q = a; surface = c.Vertices[0];
        int edges = c.Vertices.Length == 2 ? 1 : c.Vertices.Length;
        for (int i = 0; i < edges; i++)
        {
            float distance = SegmentDistance(a, b, c.Vertices[i], c.Vertices[(i + 1) % c.Vertices.Length], out float at, out var aq, out var asurface);
            if (distance < best) { best = distance; t = at; q = aq; surface = asurface; }
        }
        if (Inside(a, c.Vertices) || Inside(b, c.Vertices)) best = 0f;
        return best;
    }

    internal static bool Contact(Vector2 a, Vector2 b, Vector2 oldA, Vector2 oldB, RopeCollider c, float radius, out RopeContact contact)
    {
        contact = default;
        if (!Allowed(c, oldA, oldB, radius)) return false;
        float distance = Distance(a, b, c, out float t, out var q, out var surface);
        if (distance > radius + ContactTolerance) return false;
        Vector2 normal;
        if (c.OneWay)
        {
            normal = Vector2.up;
            q = a + (b - a) * t;
            surface.y = c.Vertices[0].y;
        }
        else if (distance > Epsilon && c.CircleRadius <= 0f) normal = (q - surface).normalized;
        else if (c.CircleRadius > 0f)
        {
            normal = q - c.Center;
            if (normal.sqrMagnitude < Epsilon * Epsilon) normal = (oldA + oldB) * 0.5f - c.PreviousCenter;
            normal = normal.sqrMagnitude > Epsilon * Epsilon ? normal.normalized : Vector2.up;
            surface = c.Center + normal * c.CircleRadius;
        }
        else
        {
            // 已经穿入的初始状态优先使用不可变运动起点的分离法向。
            float previousDistance = Distance(oldA, oldB, c, out _, out var oldQ, out var oldSurface);
            if (previousDistance > Epsilon) normal = (oldQ - oldSurface).normalized;
            else
            {
                float nearest = float.MaxValue;
                normal = Vector2.up;
                // 整段中点可能远离真实穿墙部位；先裁出位于凸实体内的参数区间。
                InteriorWitness(a, b, c.Vertices, out t);
                var witness = a + (b - a) * t;
                for (int i = 0; i < c.Vertices.Length; i++)
                {
                    var edge = c.Vertices[(i + 1) % c.Vertices.Length] - c.Vertices[i];
                    var n = new Vector2(edge.y, -edge.x).normalized;
                    float depth = -Vector2.Dot(witness - c.Vertices[i], n);
                    if (depth < nearest) { nearest = depth; normal = n; }
                }
            }
            float support = float.MinValue;
            foreach (var p in c.Vertices) support = Math.Max(support, Vector2.Dot(p, normal));
            if (Inside(a, c.Vertices) && Inside(b, c.Vertices))
                t = Vector2.Dot(a, normal) <= Vector2.Dot(b, normal) ? 0f : 1f;
            else if (Inside(a, c.Vertices)) t = 0f;
            else if (Inside(b, c.Vertices)) t = 1f;
            else InteriorWitness(a, b, c.Vertices, out t);
            q = a + (b - a) * t;
            surface = q + normal * (support - Vector2.Dot(q, normal));
        }
        contact = new RopeContact { Normal = normal, Surface = surface, T = t, Depth = radius - Vector2.Dot(q - surface, normal) };
        return true;
    }

    private static void InteriorWitness(Vector2 a, Vector2 b, Vector2[] vertices, out float t)
    {
        double enter = 0.0, exit = 1.0;
        for (int i = 0; i < vertices.Length; i++)
        {
            var v = vertices[i];
            var end = vertices[(i + 1) % vertices.Length];
            double nx = (double)end.y - v.y, ny = (double)v.x - end.x;
            double start = ((double)a.x - v.x) * nx + ((double)a.y - v.y) * ny;
            double change = ((double)b.x - a.x) * nx + ((double)b.y - a.y) * ny;
            if (Math.Abs(change) < 1e-12) continue;
            double crossing = -start / change;
            if (change > 0.0) exit = Math.Min(exit, crossing);
            else enter = Math.Max(enter, crossing);
        }
        t = Clamp01((float)((enter + exit) * 0.5));
    }

    internal static float HullDistance(Vector2 a, Vector2 b, Vector2 c, Vector2 d, RopeCollider collider)
    {
        if (collider.CircleRadius > 0f)
        {
            var p = collider.Center;
            if (InHull(p, a, b, c, d)) return -collider.CircleRadius;
            float best = float.MaxValue;
            best = Math.Min(best, (p - Closest(p, a, b, out _)).magnitude);
            best = Math.Min(best, (p - Closest(p, a, c, out _)).magnitude);
            best = Math.Min(best, (p - Closest(p, a, d, out _)).magnitude);
            best = Math.Min(best, (p - Closest(p, b, c, out _)).magnitude);
            best = Math.Min(best, (p - Closest(p, b, d, out _)).magnitude);
            best = Math.Min(best, (p - Closest(p, c, d, out _)).magnitude);
            return best - collider.CircleRadius;
        }
        foreach (var p in collider.Vertices) if (InHull(p, a, b, c, d)) return 0f;
        if (Inside(a, collider.Vertices) || Inside(b, collider.Vertices) || Inside(c, collider.Vertices) || Inside(d, collider.Vertices)) return 0f;
        float distance = float.MaxValue;
        distance = Math.Min(distance, Distance(a, b, collider, out _, out _, out _));
        distance = Math.Min(distance, Distance(a, c, collider, out _, out _, out _));
        distance = Math.Min(distance, Distance(a, d, collider, out _, out _, out _));
        distance = Math.Min(distance, Distance(b, c, collider, out _, out _, out _));
        distance = Math.Min(distance, Distance(b, d, collider, out _, out _, out _));
        distance = Math.Min(distance, Distance(c, d, collider, out _, out _, out _));
        return distance;
    }

    internal static bool SweepBlocked(Vector2 oldA, Vector2 oldB, Vector2 a, Vector2 b, RopeCollider c, float radius)
    {
        if (c.CircleRadius > 0f)
        {
            var relativeMotion = c.Center - c.PreviousCenter;
            oldA += relativeMotion;
            oldB += relativeMotion;
        }
        return SweepBlockedStatic(oldA, oldB, a, b, c, radius);
    }

    private static bool SweepBlockedStatic(Vector2 oldA, Vector2 oldB, Vector2 a, Vector2 b, RopeCollider c, float radius)
    {
        if (!Allowed(c, oldA, oldB, radius)) return false;
        if (c.OneWay)
        {
            if (Math.Min(a.y, b.y) >= c.Vertices[0].y + radius - Epsilon) return false;
        }
        // 每个时间区间的凸包是保守外包络。只有外包络接触、实际两端状态仍安全时
        // 细分时间区间，减少旋转段的空白凸包区域造成的假接触；不是沿绳空间采样。
        return SweepIntervalBlocked(oldA, oldB, a, b, c, radius - Epsilon, 8);
    }

    private static bool SweepIntervalBlocked(Vector2 oldA, Vector2 oldB, Vector2 a, Vector2 b,
        RopeCollider c, float shell, int depth)
    {
        if (HullDistance(oldA, oldB, a, b, c) >= shell) return false;
        if (Distance(oldA, oldB, c, out _, out _, out _) < shell
            || Distance(a, b, c, out _, out _, out _) < shell || depth == 0) return true;
        var midA = (oldA + a) * 0.5f;
        var midB = (oldB + b) * 0.5f;
        return SweepIntervalBlocked(oldA, oldB, midA, midB, c, shell, depth - 1)
            || SweepIntervalBlocked(midA, midB, a, b, c, shell, depth - 1);
    }

    internal static bool Sweep(Vector2 oldA, Vector2 oldB, Vector2 a, Vector2 b, RopeCollider c, float radius, out float time, out RopeContact contact)
    {
        time = 1f; contact = default;
        if (!SweepBlocked(oldA, oldB, a, b, c, radius)) return false;
        if (c.CircleRadius > 0f)
        {
            var relativeMotion = c.Center - c.PreviousCenter;
            oldA += relativeMotion;
            oldB += relativeMotion;
        }
        // 起点已重叠时没有合法首次碰撞时间，应由当前几何接触去穿透。
        // 使用 t=0 的旧接触覆盖新接触，会把正在安全离开的绳子又推出错误方向。
        if (Distance(oldA, oldB, c, out _, out _, out _) < radius - Epsilon) return false;
        float lo = 0f, hi = 1f;
        for (int k = 0; k < 15; k++)
        {
            float m = (lo + hi) * 0.5f;
            if (SweepBlockedStatic(oldA, oldB, oldA + (a - oldA) * m, oldB + (b - oldB) * m, c, radius)) hi = m;
            else lo = m;
        }
        time = lo;
        var at = oldA + (a - oldA) * lo;
        var bt = oldB + (b - oldB) * lo;
        if (!Contact(at, bt, oldA, oldB, c, radius, out contact))
        {
            Distance(at, bt, c, out float t, out var q, out var surface);
            var n = q - surface;
            if (n.sqrMagnitude < Epsilon * Epsilon) n = (oldA + oldB - a - b) * 0.5f;
            contact = new RopeContact { T = t, Surface = surface, Normal = n.sqrMagnitude > Epsilon * Epsilon ? n.normalized : Vector2.up };
        }
        return true;
    }
}
