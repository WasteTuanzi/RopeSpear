using System;

namespace Tuanzi.RopeSpear;

/// <summary>
/// 基础库宿主入口。无需绳矛内容插件、Fisobs 或 RainMeadow。
/// 宿主在游戏更新后调用 Cleanup；日志可选，日志接收器异常不影响绳索状态。
/// </summary>
public static class RopeRuntime
{
    public const string ApiVersion = "1.0";

    /// <summary>可选诊断输出；未设置时静默，不要求 BepInEx 插件已经初始化。</summary>
    public static Action<string>? LogSink { get; set; }

    /// <summary>清理已销毁、抽象化或跨房间的连接；不推进任何绳索模拟。</summary>
    public static void Cleanup() => RopeSyncBridge.PruneStale();

    internal static void WriteLog(string message)
    {
        var sink = LogSink;
        if (sink == null) return;
        foreach (var callback in sink.GetInvocationList())
        {
            try { ((Action<string>)callback)(message); }
            catch { /* 诊断接收器不能使连接失效。 */ }
        }
    }
}
