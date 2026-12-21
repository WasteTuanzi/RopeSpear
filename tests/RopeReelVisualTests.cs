using System;
using System.Collections.Generic;
using Tuanzi.RopeSpear;
using UnityEngine;

// 只执行生产数值层；不把离线裁剪用例声称为真实管道运输、grasp或CosmeticSprite生命周期验证。
internal static class RopeReelVisualTests
{
    internal static IEnumerable<(string Name, Action Run)> Cases
    {
        get
        {
            yield return ("reel-visual-single-capture-isolation", SingleCaptureIsolation);
            yield return ("reel-visual-failed-capture-is-single-use", FailedCaptureIsSingleUse);
            yield return ("reel-visual-original-arc-linear-crop", OriginalArcLinearCrop);
            yield return ("reel-visual-duplicate-corners-and-endpoints", DuplicateCornersAndEndpoints);
            yield return ("reel-visual-256-points-no-truncation", FullCapacityNoTruncation);
            yield return ("reel-visual-hard-lifetime-limit", HardLifetimeLimit);
            yield return ("reel-visual-natural-completion", NaturalCompletion);
            yield return ("reel-visual-invalid-numbers-and-counts", InvalidNumbersAndCounts);
            yield return ("reel-visual-finite-large-coordinates", FiniteLargeCoordinates);
            yield return ("reel-visual-read-does-not-advance", ReadDoesNotAdvance);
            yield return ("reel-visual-tiny-nonzero-segments", TinyNonzeroSegments);
        }
    }

    private static void SingleCaptureIsolation()
    {
        var source = new[] { new Vector2(0, 0), new Vector2(10, 0), new Vector2(10, 10) };
        var path = new RopeReelVisualPath();
        Require(path.TryCapture(source, source.Length, 2f), "首次捕获失败");
        source[0] = new Vector2(100, 100);
        source[1] = new Vector2(200, 200);
        Require(!path.TryCapture(source, source.Length, 50f), "第二次捕获覆盖了初始形状");
        var output = new Vector2[256];
        Require(path.CopyCurrentPath(output) == 3, "初始完整折线未保留");
        Point(output[0], 0, 0); Point(output[1], 10, 0); Point(output[2], 10, 10);
        output[1] = new Vector2(-500, -500);
        path.AdvanceTick();
        Require(path.CopyCurrentPath(output) == 3, "外部修改污染了私有捕获");
        Point(output[1], 10, 0); Point(output[2], 10, 8);
        Near(path.OriginalLength, 20d); Near(path.RemainingLength, 18d);
    }

    private static void FailedCaptureIsSingleUse()
    {
        var path = new RopeReelVisualPath();
        var source = new[] { Vector2.zero, new Vector2(10, 0) };
        Require(!path.TryCapture(source, 1, 1f), "少于两点竟然捕获成功");
        Require(!path.TryCapture(source, 2, 1f), "失败后重新捕获了另一条形状");
        Require(!path.IsAlive && path.CopyCurrentPath(new Vector2[256]) == 0, "失败模型仍可显示");
        path.AdvanceTick();
        Require(path.AgeTicks == 0, "失败模型仍在运行");
    }

    private static void OriginalArcLinearCrop()
    {
        var source = new[] { new Vector2(0, 0), new Vector2(10, 0), new Vector2(10, 10), new Vector2(20, 10) };
        var path = Capture(source, 2f);
        var output = new Vector2[256];
        for (int tick = 1; tick <= 14; tick++)
        {
            path.AdvanceTick();
            double remaining = 30d - tick * 2d;
            Near(path.RemainingLength, remaining);
            int count = path.CopyCurrentPath(output);
            Require(count >= 2, "未收完时链被提前隐藏");
            Point(output[0], 0, 0);
            var expected = remaining > 20d ? new Vector2((float)(remaining - 10d), 10)
                : remaining > 10d ? new Vector2(10, (float)(remaining - 10d))
                : new Vector2((float)remaining, 0);
            Point(output[count - 1], expected.x, expected.y);
            Near(Arc(output, count), remaining);
            if (remaining >= 10d) Point(output[1], 10, 0);
            if (remaining >= 20d) Point(output[2], 10, 10);
            Require(count == (remaining > 20d ? 4 : remaining > 10d ? 3 : 2), "裁剪保留了已收完的角");
        }
    }

    private static void DuplicateCornersAndEndpoints()
    {
        var source = new[] { Vector2.zero, Vector2.zero, new Vector2(10, 0), new Vector2(10, 0),
            new Vector2(10, 10), new Vector2(10, 10), new Vector2(20, 10) };
        var path = Capture(source, 5f);
        var output = new Vector2[256];
        Require(path.CopyCurrentPath(output) == source.Length, "初始重复点被去重");
        for (int i = 0; i < source.Length; i++) Point(output[i], source[i].x, source[i].y);
        path.AdvanceTick();
        Require(path.CopyCurrentPath(output) == 7, "角和重复点未保留");
        Point(output[6], 15, 10);
        path.AdvanceTick();
        Require(path.CopyCurrentPath(output) == 6, "精确落在重复角时重复点丢失或新增");
        Point(output[4], 10, 10); Point(output[5], 10, 10);
        path.AdvanceTick();
        Require(path.CopyCurrentPath(output) == 5, "跨角裁剪点数错误");
        Point(output[4], 10, 5);
        path.AdvanceTick();
        Require(path.CopyCurrentPath(output) == 4, "第二个重复角平台被错误处理");
        Point(output[2], 10, 0); Point(output[3], 10, 0);
        path.AdvanceTick();
        Require(path.CopyCurrentPath(output) == 3, "入口重复端点被删除");
        Point(output[0], 0, 0); Point(output[1], 0, 0); Point(output[2], 5, 0);
    }

    private static void FullCapacityNoTruncation()
    {
        var source = new Vector2[RopeReelVisualPath.MaxPoints];
        for (int i = 0; i < source.Length; i++) source[i] = new Vector2(i, 0);
        var path = Capture(source, 0.25f);
        var tooSmall = new Vector2[255];
        tooSmall[0] = new Vector2(-123, -456);
        Require(path.CopyCurrentPath(tooSmall) == 0, "完整链被静默截断");
        Point(tooSmall[0], -123, -456);
        var output = new Vector2[256];
        Require(path.CopyCurrentPath(output) == 256, "256点完整捕获失败");
        Point(output[255], 255, 0);
        path.AdvanceTick();
        Require(path.CopyCurrentPath(output) == 256, "末段裁剪丢失最后端点");
        Point(output[254], 254, 0); Point(output[255], 254.75f, 0);
        Require(path.CopyCurrentPath(tooSmall) == 0, "256点前缀被截为255点");
        for (int i = 0; i < 3; i++) path.AdvanceTick();
        Require(path.CopyCurrentPath(tooSmall) == 255, "精确裁剪后可容纳的链被拒绝");
        Point(tooSmall[254], 254, 0);
    }

    private static void HardLifetimeLimit()
    {
        var path = Capture(new[] { Vector2.zero, new Vector2(100000, 0) }, 0.001f);
        var output = new Vector2[256];
        for (int i = 1; i < RopeReelVisualPath.MaxLifetimeTicks; i++)
        {
            path.AdvanceTick();
            Require(path.IsAlive && path.AgeTicks == i, "上限之前意外结束");
        }
        path.AdvanceTick();
        Require(!path.IsAlive && path.AgeTicks == 80 && path.CopyCurrentPath(output) == 0, "超过80tick仍显示");
        Near(path.RemainingLength, 0d);
        for (int i = 0; i < 200; i++) path.AdvanceTick();
        Require(path.AgeTicks == 80, "结束后年龄继续溢出");
        var shortLife = new RopeReelVisualPath();
        Require(shortLife.TryCapture(new[] { Vector2.zero, new Vector2(100, 0) }, 2, 0.1f, 1), "有限自定义寿命被拒绝");
        shortLife.AdvanceTick();
        Require(!shortLife.IsAlive, "指定一tick寿命未执行");
    }

    private static void NaturalCompletion()
    {
        var path = Capture(new[] { Vector2.zero, new Vector2(20, 0) }, 10f);
        var output = new Vector2[256];
        path.AdvanceTick();
        Require(path.CopyCurrentPath(output) == 2, "一半长度未显示");
        Point(output[1], 10, 0);
        path.AdvanceTick();
        Require(!path.IsAlive && path.CopyCurrentPath(output) == 0, "收完后未消失");
        Near(path.RemainingLength, 0d);
        var fast = Capture(new[] { Vector2.zero, new Vector2(1, 0) }, float.MaxValue);
        fast.AdvanceTick();
        Require(!fast.IsAlive, "单tick超过总长未结束");
    }

    private static void InvalidNumbersAndCounts()
    {
        var valid = new[] { Vector2.zero, new Vector2(10, 0) };
        foreach (float speed in new[] { 0f, -1f, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            Reject(valid, valid.Length, speed);
        Reject(null!, 2, 1f); Reject(valid, -1, 1f); Reject(valid, 0, 1f); Reject(valid, 1, 1f); Reject(valid, 3, 1f);
        Reject(new Vector2[257], 257, 1f);
        Reject(new[] { Vector2.zero, Vector2.zero, Vector2.zero }, 3, 1f);
        foreach (float value in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
        {
            Reject(new[] { new Vector2(value, 0), new Vector2(10, 0) }, 2, 1f);
            Reject(new[] { Vector2.zero, new Vector2(10, value) }, 2, 1f);
        }
        foreach (int lifetime in new[] { -1, 0, 81, int.MaxValue })
            Require(!new RopeReelVisualPath().TryCapture(valid, 2, 1f, lifetime), "无界或无效寿命被接受");
    }

    private static void FiniteLargeCoordinates()
    {
        var path = Capture(new[] { new Vector2(-float.MaxValue, 0), new Vector2(float.MaxValue, 0) }, float.MaxValue);
        Near(path.OriginalLength, (double)float.MaxValue * 2d, 1d);
        path.AdvanceTick();
        var output = new Vector2[256];
        Require(path.CopyCurrentPath(output) == 2, "有限大数被float距离溢出破坏");
        Point(output[0], -float.MaxValue, 0); Point(output[1], 0, 0);
        path.AdvanceTick();
        Require(!path.IsAlive, "有限大数收回未终止");
    }

    private static void ReadDoesNotAdvance()
    {
        var path = Capture(new[] { Vector2.zero, new Vector2(10, 0), new Vector2(10, 10) }, 1f);
        var output = new Vector2[256];
        for (int i = 0; i < 100; i++)
        {
            Require(path.CopyCurrentPath(output) == 3, "读取改变路径");
            Point(output[2], 10, 10);
        }
        Require(path.AgeTicks == 0, "读取推进了动画tick");
        Near(path.RemainingLength, 20d);
    }

    private static void TinyNonzeroSegments()
    {
        var path = Capture(new[] { Vector2.zero, new Vector2(0.0000001f, 0), new Vector2(0.0000001f, 0.0000001f) }, 0.000000025f);
        path.AdvanceTick();
        var output = new Vector2[256];
        Require(path.CopyCurrentPath(output) == 3, "短非零段被当作重复点");
        Point(output[1], 0.0000001f, 0, 1e-14);
        Point(output[2], 0.0000001f, 0.000000075f, 1e-14);
    }

    private static RopeReelVisualPath Capture(Vector2[] source, float speed)
    {
        var path = new RopeReelVisualPath();
        Require(path.TryCapture(source, source.Length, speed), "合法输入捕获失败");
        return path;
    }

    private static void Reject(Vector2[] source, int count, float speed)
    {
        var path = new RopeReelVisualPath();
        Require(!path.TryCapture(source, count, speed), "无效输入被接受");
        Require(!path.IsAlive && path.CopyCurrentPath(new Vector2[256]) == 0, "拒绝后仍有显示链");
    }

    private static double Arc(Vector2[] points, int count)
    {
        double length = 0d;
        for (int i = 1; i < count; i++)
        {
            double x = (double)points[i].x - points[i - 1].x;
            double y = (double)points[i].y - points[i - 1].y;
            length += Math.Sqrt(x * x + y * y);
        }
        return length;
    }

    private static void Point(Vector2 point, float x, float y, double tolerance = 0.00001)
    {
        Near(point.x, x, tolerance); Near(point.y, y, tolerance);
    }

    private static void Near(double actual, double expected, double tolerance = 0.00001)
    {
        Require(!double.IsNaN(actual) && !double.IsInfinity(actual) && Math.Abs(actual - expected) <= tolerance,
            $"期望 {expected:G17}，实际 {actual:G17}");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
