using System;
using System.Collections.Generic;
using UnityEngine;

namespace Tuanzi.RopeSpear;

// 只有局部静态几何，没有粒子、地形认证、绳长约束或物理写入。
internal static class RopeDecorationGeometry
{
    internal const int TailSegments = 3;

    internal readonly struct SpearFrame
    {
        internal readonly Vector2 Direction, Normal, Tail;
        internal readonly float Length;

        internal SpearFrame(Vector2 direction, Vector2 tail, float length)
        {
            Direction = direction;
            Normal = new Vector2(-direction.y, direction.x);
            Tail = tail;
            Length = length;
        }
    }

    internal readonly struct Line
    {
        internal readonly Vector2 Start, End, Direction;
        internal readonly float Length, HalfWidth;

        internal Line(Vector2 start, Vector2 end, Vector2 direction, float length, float halfWidth)
        {
            Start = start;
            End = end;
            Direction = direction;
            Length = length;
            HalfWidth = halfWidth;
        }
    }

    internal static float InterpolatedAnchorY(bool lastPivotAtTip, bool pivotAtTip, float timeStacker)
    {
        if (!Finite(timeStacker)) return float.NaN;
        float t = Math.Max(0f, Math.Min(1f, timeStacker));
        float last = lastPivotAtTip ? 0.85f : 0.5f;
        float current = pivotAtTip ? 0.85f : 0.5f;
        return last + (current - last) * t;
    }

    internal static bool TryFrame(Vector2 position, Vector2 rotation, float anchorY,
        float spearLength, out SpearFrame frame)
    {
        frame = default;
        if (!Finite(position) || !Finite(rotation) || !Finite(anchorY)
            || !Finite(spearLength) || spearLength <= 0f || anchorY < 0f || anchorY > 1f) return false;
        double magnitude = Math.Sqrt((double)rotation.x * rotation.x + (double)rotation.y * rotation.y);
        if (magnitude <= 0d) return false;
        var direction = new Vector2((float)(rotation.x / magnitude), (float)(rotation.y / magnitude));
        var tail = position - direction * (spearLength * anchorY);
        if (!Finite(tail)) return false;
        frame = new SpearFrame(direction, tail, spearLength);
        return true;
    }

    internal static bool TryTailSegment(SpearFrame frame, int segment, float tailLength,
        float halfWidth, out Line line)
    {
        line = default;
        if (segment < 0 || segment >= TailSegments || !Finite(tailLength) || tailLength <= 0f
            || !Finite(frame.Direction) || !Finite(frame.Normal) || !Finite(frame.Tail)
            || !Finite(frame.Length) || frame.Length <= 0f) return false;
        var start = frame.Tail;
        float gravitySide = -frame.Normal.y;
        for (int i = 0; i <= segment; i++)
        {
            // 每段都向杆外延伸；重力的侧向投影逐段弯垂，竖直时保留轻微自然弯曲。
            float bend = gravitySide * (0.15f + i * 0.35f) + i * 0.08f;
            var tangent = -frame.Direction + frame.Normal * bend;
            float magnitude = (float)Math.Sqrt((double)tangent.x * tangent.x + (double)tangent.y * tangent.y);
            var end = start + tangent * (tailLength / TailSegments / magnitude);
            if (!TryLine(start, end, halfWidth, out line)) return false;
            start = end;
        }
        return true;
    }

    // Three bounded cosmetic spans: leave the shaft, fall under gravity,
    // then lay remaining material along the ground. No physical rope or forces.
    internal static bool TryDrapedTail(SpearFrame frame, float length, float halfWidth,
        IRopeCollisionWorld world, List<RopeCollider> colliders, out Line first, out Line second, out Line third)
    {
        first = second = third = default;
        if (!Finite(frame.Tail) || !Finite(frame.Direction) || frame.Direction.sqrMagnitude < .01f
            || !Finite(length) || length <= 0f || !Finite(halfWidth) || halfWidth <= 0f) return false;
        length = Math.Min(160f, length);
        float radius = halfWidth + .12f;
        var margin = new Vector2(length + radius, length + radius);
        colliders.Clear();
        world.Query(frame.Tail-margin, frame.Tail+margin, colliders);
        if (colliders.Count > 128) return false;

        bool Clear(Vector2 a, Vector2 b)
        {
            foreach (var collider in colliders)
            {
                if (RopeCollisionGeometry.Distance(a,b,collider,out _,out _,out _) < radius) return false;
            }
            return true;
        }

        Vector2 Clip(Vector2 a, Vector2 b)
        {
            if (Clear(a,b)) return b;
            float lo = 0f, hi = 1f;
            for (int i = 0; i < 10; i++)
            {
                float mid = (lo + hi) * .5f;
                if (Clear(a,a+(b-a)*mid)) lo = mid;
                else hi = mid;
            }
            return a+(b-a)*lo;
        }

        var start = frame.Tail;
        if (!Clear(start,start)) return false;
        var outward = -frame.Direction;
        float side = outward.x < -.05f ? -1f : 1f;
        float lead = Math.Min(9f, length*.2f);
        var exit = (outward*.65f + new Vector2(side*.85f,-.12f)).normalized;
        var elbow = Clip(start,start+exit*lead);
        if (Vector2.Distance(start,elbow) < .1f)
            elbow = Clip(start,start+new Vector2(side,0f)*lead);
        float remaining = length-Vector2.Distance(start,elbow);
        float drop = Math.Max(0f,remaining-Math.Min(4f,remaining*.15f));
        var fall = new Vector2(side*.18f,-1f).normalized;
        var wanted = elbow+fall*drop;
        var floor = Clip(elbow,wanted);
        bool landed = Vector2.Distance(floor,wanted) > .1f;
        remaining = Math.Max(0f,remaining-Vector2.Distance(elbow,floor));
        var end = Clip(floor,floor+(landed ? new Vector2(side,0f) : fall)*remaining);
        TryLine(start,elbow,halfWidth,out first);
        TryLine(elbow,floor,halfWidth,out second);
        TryLine(floor,end,halfWidth,out third);
        return first.Length > 0f || second.Length > 0f || third.Length > 0f;
    }

    internal static bool TryHandSegment(Vector2 tail, Vector2 hand, int segment, float halfWidth, out Line line)
    {
        line = default;
        if (segment < 0 || segment >= TailSegments || !Finite(tail) || !Finite(hand)) return false;
        double dx = (double)hand.x - tail.x, dy = (double)hand.y - tail.y;
        double distance = Math.Sqrt(dx * dx + dy * dy);
        if (distance <= 0d || distance > float.MaxValue) return false;
        float sag = (float)Math.Min(6d, distance * 0.12d);
        float a = (float)segment / TailSegments, b = (float)(segment + 1) / TailSegments;
        // 首尾直接使用世界坐标；内点为同一静态弧线采样，三段精确连续且略下垂。
        var start = segment == 0 ? tail : new Vector2((float)(tail.x + dx * a),
            (float)(tail.y + dy * a - 4f * sag * a * (1f - a)));
        var end = segment == TailSegments - 1 ? hand : new Vector2((float)(tail.x + dx * b),
            (float)(tail.y + dy * b - 4f * sag * b * (1f - b)));
        return TryLine(start, end, halfWidth, out line);
    }

    internal static bool TryLine(Vector2 start, Vector2 end, float halfWidth, out Line line)
    {
        line = default;
        if (!Finite(start) || !Finite(end) || !Finite(halfWidth) || halfWidth <= 0f
            || !Finite(halfWidth * 2f)) return false;
        double dx = (double)end.x - start.x, dy = (double)end.y - start.y;
        double length = Math.Sqrt(dx * dx + dy * dy);
        if (length <= 0d || length > float.MaxValue) return false;
        line = new Line(start, end, new Vector2((float)(dx / length), (float)(dy / length)),
            (float)length, halfWidth);
        return true;
    }

    internal static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    internal static bool Finite(Vector2 value) => Finite(value.x) && Finite(value.y);
}
