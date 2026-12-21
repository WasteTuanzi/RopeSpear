using System;
using UnityEngine;

namespace Tuanzi.RopeSpear;

/// <summary>单次复制显示折线，只按原累计弧长保留前缀；不持有实体、绳索或物理状态。</summary>
internal sealed class RopeReelVisualPath
{
    internal const int MaxPoints = 256;
    internal const int MaxLifetimeTicks = 80;

    private Vector2[] _original = Array.Empty<Vector2>();
    private double[] _lengths = Array.Empty<double>();
    private bool _captureAttempted;
    private double _speed;
    private int _lifetime;

    internal int AgeTicks { get; private set; }
    internal double OriginalLength { get; private set; }
    internal double RemainingLength { get; private set; }
    internal bool IsAlive => _original.Length >= 2 && AgeTicks < _lifetime && RemainingLength > 0d;

    internal bool TryCapture(Vector2[] source, int count, float speed, int lifetimeTicks = MaxLifetimeTicks)
    {
        // 成功和失败都消耗这次捕获机会，不能用后来的形状重新开始同一个效果。
        if (_captureAttempted) return false;
        _captureAttempted = true;
        if (source == null || count < 2 || count > MaxPoints || count > source.Length
            || !Finite(speed) || speed <= 0f || lifetimeTicks < 1 || lifetimeTicks > MaxLifetimeTicks)
            return false;

        var points = new Vector2[count];
        var lengths = new double[count];
        for (int i = 0; i < count; i++)
        {
            var point = source[i];
            if (!Finite(point.x) || !Finite(point.y)) return false;
            points[i] = point;
            if (i == 0) continue;
            // 差值先转 double，有限的大坐标也不会在 float 平方时溢出。
            double x = (double)point.x - points[i - 1].x;
            double y = (double)point.y - points[i - 1].y;
            lengths[i] = lengths[i - 1] + Math.Sqrt(x * x + y * y);
            if (double.IsNaN(lengths[i]) || double.IsInfinity(lengths[i])) return false;
        }
        if (lengths[count - 1] <= 0d) return false;
        _original = points;
        _lengths = lengths;
        _speed = speed;
        _lifetime = lifetimeTicks;
        OriginalLength = RemainingLength = lengths[count - 1];
        return true;
    }

    internal void AdvanceTick()
    {
        if (!IsAlive) return;
        AgeTicks++;
        // 永远从初始总长扣除累计收回量，绝不重缩上一帧已经裁过的链。
        RemainingLength = AgeTicks >= _lifetime ? 0d : Math.Max(0d, OriginalLength - _speed * AgeTicks);
    }

    internal int CopyCurrentPath(Vector2[] output)
    {
        if (!IsAlive || output == null) return 0;
        int retained = 0;
        while (retained < _original.Length && _lengths[retained] <= RemainingLength) retained++;
        bool clipped = retained < _original.Length && _lengths[retained - 1] < RemainingLength;
        int count = retained + (clipped ? 1 : 0);
        // 缓冲不足时整条隐藏，不截断剩余角或末端。
        if (count < 2 || output.Length < count) return 0;
        Array.Copy(_original, output, retained);
        if (clipped)
        {
            int last = retained - 1;
            double t = (RemainingLength - _lengths[last]) / (_lengths[retained] - _lengths[last]);
            var a = _original[last];
            var b = _original[retained];
            output[retained] = new Vector2((float)(a.x + ((double)b.x - a.x) * t),
                (float)(a.y + ((double)b.y - a.y) * t));
        }
        // 精确落在累计长度平台时复制全部重复点，不额外插入新的重复端点。
        return count;
    }

    private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
}
