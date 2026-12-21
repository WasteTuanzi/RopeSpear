using System;
using System.Collections.Generic;
using UnityEngine;

namespace Tuanzi.RopeSpear;

/// <summary>原生身体碰撞后的矛杆平移、尾锚旋转弧与有界回退检查。</summary>
internal sealed class RopeTipMotionGuard
{
    internal const int MaxColliders = 256;
    internal const int MaxColliderTests = 13 * MaxColliders;
    private static int _exceptionLogs;
    private readonly List<RopeCollider> _colliders = new();

    internal int Queries { get; private set; }
    internal int ColliderTests { get; private set; }
    internal int ReservedRoomQueryCells { get; private set; }
    internal string Failure { get; private set; } = string.Empty;

    // ContactPoint 指向障碍物；只去掉进墙分量，不删除离墙速度或切向张力。
    internal static Vector2 SurfaceMotion(Vector2 motion, Vector2 intoWall, float friction)
    {
        if (!RopeCollisionGeometry.Finite(motion) || !RopeCollisionGeometry.Finite(intoWall)) return Vector2.zero;
        if (intoWall.sqrMagnitude < 0.0001f) return motion;
        var normal = intoWall.normalized;
        float inward = Vector2.Dot(motion, normal);
        var tangent = motion - normal * inward;
        float keep = 1f - (Finite(friction) ? Math.Max(0f, Math.Min(1f, friction)) : 0f);
        return tangent * keep + normal * Math.Min(0f, inward);
    }

    // 自由矛在本体更新期间先平移再旋转。仅对原生身体已经走过的路程截短，
    // 检查整个杆的扫掠四边形，因而两端都在外侧时也不能越过薄角。
    internal Vector2 ClipShaftTravel(IRopeCollisionWorld world, Vector2 tail, Vector2 head,
        Vector2 travel, float radius)
    {
        if (travel.sqrMagnitude < 0.000001f) return travel;
        var margin = new Vector2(radius, radius);
        _colliders.Clear();
        world.Query(Vector2.Min(tail, head) + Vector2.Min(travel, Vector2.zero) - margin,
            Vector2.Max(tail, head) + Vector2.Max(travel, Vector2.zero) + margin, _colliders);
        if (_colliders.Count > MaxColliders) return Vector2.zero;
        bool Clear(Vector2 shift)
        {
            foreach (var c in _colliders)
                if (!(RopeCollisionGeometry.HullDistance(tail, head, tail + shift, head + shift, c) >= radius))
                    return false;
            return true;
        }
        // 从原生插墙、插生物状态释放时允许嵌入段退出，交由姿态修正处理。
        if (Clear(travel) || !Clear(Vector2.zero)) return travel;
        float lo = 0f, hi = 1f;
        for (int i = 0; i < 12; i++)
        {
            float mid = (lo + hi) * 0.5f;
            if (Clear(travel * mid)) lo = mid; else hi = mid;
        }
        var clipped = travel * lo;
        // 保留沿墙滑动。每个候选都从真实旧姿态验收，不能拼接出一条穿角的对角线。
        var x = new Vector2(travel.x, clipped.y);
        var y = new Vector2(clipped.x, travel.y);
        if (Clear(x) && x.sqrMagnitude > clipped.sqrMagnitude) clipped = x;
        if (Clear(y) && y.sqrMagnitude > clipped.sqrMagnitude) clipped = y;
        return clipped;
    }

    internal Vector2 LimitRotation(IRopeCollisionWorld world, Vector2 center, Vector2 direction,
        float angleDegrees, float tailLength, float radius, out float appliedAngle, bool fullShaft = false)
    {
        appliedAngle = 0f;
        Queries = ColliderTests = ReservedRoomQueryCells = 0;
        Failure = string.Empty;
        _colliders.Clear();
        // 用 double 归一化，避免有限但极大的输入在 sqrMagnitude 中溢出成非法朝向。
        double directionLength = RopeCollisionGeometry.Finite(direction)
            ? Math.Sqrt((double)direction.x * direction.x + (double)direction.y * direction.y) : 0d;
        var start = directionLength >= 0.01d
            ? new Vector2((float)(direction.x / directionLength), (float)(direction.y / directionLength)) : Vector2.up;
        if (world == null || !RopeCollisionGeometry.Finite(center) || directionLength < 0.01d
            || !Finite(angleDegrees) || Math.Abs(angleDegrees) > 90f
            || !Finite(tailLength) || tailLength < 0f || tailLength > 1000f || !Finite(radius) || radius < 0f || radius > 100f)
        { Failure = "InvalidInput"; return start; }
        // 没有旋转时不访问世界版本、宽相或几何。
        if (angleDegrees == 0f || tailLength == 0f) return start;
        try
        {
            double radians = angleDegrees * Math.PI / 180d;
            var oldTail = center - start * tailLength;
            var newTail = center - Rotate(start, radians) * tailLength;
            float shell = radius + (float)(tailLength * (1d - Math.Cos(Math.Abs(radians) * 0.5d))) + 0.001f;
            var margin = new Vector2(shell, shell);
            var min = Vector2.Min(oldTail, newTail) - margin;
            var max = Vector2.Max(oldTail, newTail) + margin;
            if (fullShaft)
            {
                var head = center + start * tailLength;
                var nextHead = center + Rotate(start, radians) * tailLength;
                min = Vector2.Min(min, Vector2.Min(head,nextHead)-margin);
                max = Vector2.Max(max, Vector2.Max(head,nextHead)+margin);
            }
            if (!RopeCollisionGeometry.Finite(min) || !RopeCollisionGeometry.Finite(max))
            { Failure = "NonFinite"; return start; }
            // 只限制新增宽相行的预估读取；既有共享缓存的版本校验成本不在此承诺内。
            int roomCellsLeft = RopeSecondaryVisual.RoomQueryCellBudget;
            if (!RopeSecondaryVisual.ReserveRoomQuery(world, min, max, true, ref roomCellsLeft))
            { Failure = "BudgetExceeded"; return start; }
            ReservedRoomQueryCells = RopeSecondaryVisual.RoomQueryCellBudget - roomCellsLeft;
            long version = (world as IRopeWorldState)?.GeometryVersion ?? 0;
            Queries++;
            world.Query(min, max, _colliders);
            if (_colliders.Count > MaxColliders) { Failure = "BudgetExceeded"; return start; }
            if (!VersionMatches(world, version)) { Failure = "GeometryChanged"; return start; }
            float lo = 0f, hi = 1f;
            if (Clear(center, start, radians, tailLength, radius, fullShaft)) lo = 1f;
            else
                for (int i = 0; i < 12 && Failure.Length == 0; i++)
                {
                    float middle = (lo + hi) * 0.5f;
                    if (Clear(center, start, radians * middle, tailLength, radius, fullShaft)) lo = middle;
                    else hi = middle;
                }
            if (Failure.Length != 0) return start;
            if (!VersionMatches(world, version)) { Failure = "GeometryChanged"; return start; }
            var result = Rotate(start, radians * lo);
            if (!RopeCollisionGeometry.Finite(result)) { Failure = "NonFinite"; return start; }
            appliedAngle = angleDegrees * lo;
            return result;
        }
        catch (Exception ex)
        {
            // 世界 getter、Query 和几何异常不能越过守卫影响物品或连接状态。
            Failure = ex.GetType().Name;
            if (_exceptionLogs < 4 && System.Threading.Interlocked.Increment(ref _exceptionLogs) <= 4)
                RopeRuntime.WriteLog("[RopeSpear] 尾部旋转认证失败，保留原朝向：" + Failure);
            return start;
        }
    }

    internal const float MaxRetreatDistance = 3f;
    // 先给完整尾锚扫掠外包这点余量，再要求真实终点位于包络内；不是放宽未认证误差。
    internal const float TailTranslationPadding = 0.001f;
    internal const int MaxTranslationColliderTests = 4 * MaxColliders;

    internal static bool TailEndpointCovered(Vector2 predicted, Vector2 actual)
    {
        if (!RopeCollisionGeometry.Finite(predicted) || !RopeCollisionGeometry.Finite(actual)) return false;
        double x = (double)actual.x - predicted.x, y = (double)actual.y - predicted.y;
        return x * x + y * y <= (double)TailTranslationPadding * TailTranslationPadding;
    }

    // 一次宽相、两条连续胶囊，不采样跳点，也不把两锚间的整杆假称已认证。
    internal bool AcceptTranslation(IRopeCollisionWorld world, Vector2 body, float bodyRadius,
        Vector2 tail, float tailRadius, Vector2 travel, float tailEndpointPadding = 0f)
    {
        Queries = ColliderTests = ReservedRoomQueryCells = 0;
        Failure = string.Empty;
        _colliders.Clear();
        if (world == null || !RopeCollisionGeometry.Finite(body) || !RopeCollisionGeometry.Finite(tail)
            || !RopeCollisionGeometry.Finite(travel) || !Finite(bodyRadius) || bodyRadius <= 0f || bodyRadius > 100f
            || !Finite(tailRadius) || tailRadius <= 0f || tailRadius > 100f
            || !Finite(tailEndpointPadding) || tailEndpointPadding < 0f || tailEndpointPadding > TailTranslationPadding
            || travel.sqrMagnitude <= 0f || travel.sqrMagnitude > MaxRetreatDistance * MaxRetreatDistance + 0.0001f)
        { Failure = "InvalidInput"; return false; }
        try
        {
            var bodyMargin = new Vector2(bodyRadius, bodyRadius);
            var tailMargin = new Vector2(tailRadius + tailEndpointPadding, tailRadius + tailEndpointPadding);
            var min = Vector2.Min(Vector2.Min(body, body + travel) - bodyMargin,
                Vector2.Min(tail, tail + travel) - tailMargin);
            var max = Vector2.Max(Vector2.Max(body, body + travel) + bodyMargin,
                Vector2.Max(tail, tail + travel) + tailMargin);
            if (!RopeCollisionGeometry.Finite(min) || !RopeCollisionGeometry.Finite(max))
            { Failure = "NonFinite"; return false; }
            int cells = RopeSecondaryVisual.RoomQueryCellBudget;
            if (!RopeSecondaryVisual.ReserveRoomQuery(world, min, max, true, ref cells))
            { Failure = "BudgetExceeded"; return false; }
            ReservedRoomQueryCells = RopeSecondaryVisual.RoomQueryCellBudget - cells;
            long version = (world as IRopeWorldState)?.GeometryVersion ?? 0;
            Queries++;
            world.Query(min, max, _colliders);
            if (_colliders.Count > MaxColliders) { Failure = "BudgetExceeded"; return false; }
            if (!VersionMatches(world, version)) { Failure = "GeometryChanged"; return false; }
            foreach (var collider in _colliders)
            {
                if (collider == null || !Finite(collider.CircleRadius) || collider.CircleRadius < 0f)
                { Failure = "InvalidCollider"; return false; }
                if (collider.CircleRadius > 0f)
                {
                    if (collider.OneWay || !RopeCollisionGeometry.Finite(collider.Center)
                        || !RopeCollisionGeometry.Finite(collider.PreviousCenter))
                    { Failure = "InvalidCollider"; return false; }
                }
                else
                {
                    if (collider.Vertices == null || collider.Vertices.Length < 2)
                    { Failure = "InvalidCollider"; return false; }
                    if (collider.Vertices.Length > MaxColliders) { Failure = "BudgetExceeded"; return false; }
                    foreach (var vertex in collider.Vertices)
                        if (!RopeCollisionGeometry.Finite(vertex)) { Failure = "InvalidCollider"; return false; }
                }
                if (!ClearTranslationPoint(body, bodyRadius, travel, collider)
                    || !ClearTranslationPoint(tail, tailRadius, travel, collider, tailEndpointPadding)) return false;
            }
            if (!VersionMatches(world, version)) { Failure = "GeometryChanged"; return false; }
            return true;
        }
        catch (Exception ex)
        {
            Failure = ex.GetType().Name;
            return false;
        }
    }

    private bool ClearTranslationPoint(Vector2 start, float radius, Vector2 travel, RopeCollider collider,
        float endpointPadding = 0f)
    {
        // 起侧按真实半径确定；平台下侧允许上穿，但上侧不得借回退下穿。
        if (!RopeCollisionGeometry.Allowed(collider, start, start, radius)) return true;
        if (ColliderTests + 2 > MaxTranslationColliderTests) { Failure = "BudgetExceeded"; return false; }
        ColliderTests += 2;
        float initial = RopeCollisionGeometry.HullDistance(start, start, start, start, collider);
        if (!Finite(initial)) { Failure = "NonFinite"; return false; }
        if (initial < radius - 0.0001f) { Failure = "InvalidStart"; return false; }
        var relativeStart = collider.CircleRadius > 0f ? start + collider.Center - collider.PreviousCenter : start;
        if (!RopeCollisionGeometry.Finite(relativeStart)) { Failure = "NonFinite"; return false; }
        float distance = RopeCollisionGeometry.HullDistance(relativeStart, relativeStart, start + travel, start + travel, collider);
        if (!Finite(distance)) { Failure = "NonFinite"; return false; }
        // 非零终点余量必须完整验收，不能又被原净空比较容差抵消。
        float clearance = endpointPadding > 0f ? radius + endpointPadding : radius - 0.0001f;
        if (distance < clearance) { Failure = "Blocked"; return false; }
        return true;
    }

    private bool Clear(Vector2 center, Vector2 direction, double radians, float length, float radius, bool fullShaft)
    {
        var oldTail = center - direction * length;
        var newTail = center - Rotate(direction, radians) * length;
        // 弦的胶囊加弓高完整包住旋转弧，不只检查终点，也不以稀疏弧采样冒充扫掠。
        float shell = radius + (float)(length * (1d - Math.Cos(Math.Abs(radians) * 0.5d))) + 0.001f;
        foreach (var collider in _colliders)
        {
            if (ColliderTests >= MaxColliderTests) { Failure = "BudgetExceeded"; return false; }
            ColliderTests++;
            if (collider == null || !Finite(collider.CircleRadius) || collider.CircleRadius < 0f)
            { Failure = "InvalidCollider"; return false; }
            if (collider.CircleRadius > 0f)
            {
                if (collider.OneWay || !RopeCollisionGeometry.Finite(collider.Center)
                    || !RopeCollisionGeometry.Finite(collider.PreviousCenter))
                { Failure = "InvalidCollider"; return false; }
            }
            else
            {
                if (collider.Vertices == null || collider.Vertices.Length < 2)
                { Failure = "InvalidCollider"; return false; }
                if (collider.Vertices.Length > MaxColliders) { Failure = "BudgetExceeded"; return false; }
                foreach (var vertex in collider.Vertices)
                    if (!RopeCollisionGeometry.Finite(vertex)) { Failure = "InvalidCollider"; return false; }
            }
            // 起侧只能用真实半径；弓高外包络不能把原本在平台上的尾部误判到下方。
            if (fullShaft && !collider.OneWay)
            {
                // 两个半杆绕中心各扫过一个扇形。分开检查，避免把两侧的空白区域也封住。
                var shift = collider.CircleRadius > 0f ? collider.Center - collider.PreviousCenter : Vector2.zero;
                var oldCenter = center + shift;
                var oldHead = center + direction * length;
                var newHead = center + Rotate(direction, radians) * length;
                if (!(RopeCollisionGeometry.HullDistance(oldCenter,oldTail+shift,center,newTail,collider)>=shell)
                    || !(RopeCollisionGeometry.HullDistance(oldCenter,oldHead+shift,center,newHead,collider)>=shell))
                    return false;
                continue;
            }
            if (collider.OneWay && !RopeCollisionGeometry.Allowed(collider, oldTail, oldTail, radius)) continue;
            var relativeOldTail = collider.CircleRadius > 0f
                ? oldTail + (collider.Center - collider.PreviousCenter) : oldTail;
            if (!RopeCollisionGeometry.Finite(relativeOldTail)) { Failure = "NonFinite"; return false; }
            // HullDistance 支持两顶点平台且不再用 shell 二次筛起侧；完整胶囊弦外包住整弧。
            float distance = RopeCollisionGeometry.HullDistance(relativeOldTail, relativeOldTail, newTail, newTail, collider);
            if (!Finite(distance)) { Failure = "NonFinite"; return false; }
            if (distance < shell) return false;
        }
        return true;
    }

    private static Vector2 Rotate(Vector2 direction, double radians)
    {
        float c = (float)Math.Cos(radians), s = (float)Math.Sin(radians);
        return new Vector2(direction.x * c - direction.y * s, direction.x * s + direction.y * c);
    }

    private static bool VersionMatches(IRopeCollisionWorld world, long version) =>
        world is not IRopeWorldState state || state.GeometryVersion == version;
    private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
}
