using System;

namespace UnityEngine;

// 只提供生产核心使用的向量运算；所有测试执行真实链接的生产算法。
public struct Vector2
{
    public static Vector2 Lerp(Vector2 a, Vector2 b, float t) => a + (b-a)*Math.Max(0f,Math.Min(1f,t));
    public float x, y;
    public Vector2(float x, float y) { this.x = x; this.y = y; }
    public static Vector2 zero => new(0f, 0f);
    public static Vector2 up => new(0f, 1f);
    public static Vector2 right => new(1f, 0f);
    public float sqrMagnitude => x * x + y * y;
    public float magnitude => (float)Math.Sqrt(sqrMagnitude);
    public Vector2 normalized => magnitude > 0.00001f ? this / magnitude : zero;
    public static Vector2 operator +(Vector2 a, Vector2 b) => new(a.x + b.x, a.y + b.y);
    public static Vector2 operator -(Vector2 a, Vector2 b) => new(a.x - b.x, a.y - b.y);
    public static Vector2 operator -(Vector2 a) => new(-a.x, -a.y);
    public static Vector2 operator *(Vector2 a, float b) => new(a.x * b, a.y * b);
    public static Vector2 operator *(float a, Vector2 b) => b * a;
    public static Vector2 operator /(Vector2 a, float b) => new(a.x / b, a.y / b);
    public static float Dot(Vector2 a, Vector2 b) => a.x * b.x + a.y * b.y;
    public static float Distance(Vector2 a, Vector2 b) => (a - b).magnitude;
    public static Vector2 Min(Vector2 a, Vector2 b) => new(Math.Min(a.x, b.x), Math.Min(a.y, b.y));
    public static Vector2 Max(Vector2 a, Vector2 b) => new(Math.Max(a.x, b.x), Math.Max(a.y, b.y));
    public override readonly string ToString() => FormattableString.Invariant($"({x:G9},{y:G9})");
}
