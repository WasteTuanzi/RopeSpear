namespace Tuanzi.RopeSpear;

/// <summary>
/// 默认绳矛手感参数的读取入口，直接读取 Remix 配置值，不在逐帧路径读取磁盘。
/// 默认绳矛由创建方将 ApplyTo 绑定到 RopeTetherConfig.RefreshFromOptions，更新时复制最新值。
/// ApplyTo 本身只复制参数，不设置或调用刷新委托；第三方配置未绑定委托时保持独立。
/// Remix 尚未加载时退回编译期默认值。
/// </summary>
internal static class RopeTuning
{
    private static RopeSpearOptions? O => RopeSpearOptions.Instance;

    // 状态机 / 手感
    internal static float MaxLength => O?.MaxLength.Value ?? 420f;
    internal static float ReelSpeed => O?.ReelSpeed.Value ?? 26f;
    internal static float PayoutSpeed => O?.PayoutSpeed.Value ?? 1200f;
    internal static float BrakeStrength => O?.BrakeStrength.Value ?? 0.45f;
    internal static float PullReleaseOver => O?.PullReleaseOver.Value ?? 45f;
    internal static bool KeepConnectionOnRouteFailure => O?.KeepConnectionOnRouteFailure.Value ?? true;
    // 旧自动断裂保存键不再读取，基础 API 的可选策略与第一方玩法分离。
    internal static float TipSlideFriction => O?.TipSlideFriction.Value ?? 0.15f;
    internal static float TorqueScale => O?.TorqueScale.Value ?? 90f;
    internal static float HangStrength => O?.HangStrength.Value ?? 0.015f;

    // 缠绕（角点栈）/ 绘制
    internal static float Thickness => O?.Thickness.Value ?? 1.6f;
    internal static float WrapPadding => O?.WrapPadding.Value ?? 0.2f;
    internal static int MaxWrapPoints => O?.MaxWrapPoints.Value ?? 48;
    internal static int RouteMaxNodes => O?.RouteMaxNodes.Value ?? 128;
    internal static int RouteMaxOperations => O?.RouteMaxOperations.Value ?? 4096;
    internal static int RouteMaxColliderTests => O?.RouteMaxColliderTests.Value ?? 8192;
    internal static float CornerAngle => O?.CornerAngle.Value ?? 25f;
    internal static bool TerrainCollision => O?.TerrainCollision.Value ?? true;
    internal static bool CollisionSlopes => O?.CollisionSlopes.Value ?? true;

    // 独立外观与管道收尾；新键不复用任何旧粒子保存值。
    internal static bool SecondaryPhysics => O?.SecondaryPhysics.Value ?? true;
    internal static int SecondaryExtraPoints => O?.SecondaryExtraPoints.Value ?? 48;
    internal static float SecondarySpacing => O?.SecondarySpacing.Value ?? 12f;
    internal static float SecondaryGravity => O?.SecondaryGravity.Value ?? 0.42f;
    internal static float SecondaryDamping => O?.SecondaryDamping.Value ?? 0.9f;
    internal static float SecondaryMaxSag => O?.SecondaryMaxSag.Value ?? 40f;
    internal static int SecondaryColliderBudget => O?.SecondaryColliderBudget.Value ?? 2048;
    internal static bool PipeReelAnimation => O?.PipeReelAnimation.Value ?? true;
    internal static float PipeReelVisualSpeed => O?.PipeReelVisualSpeed.Value ?? 18f;

    // 旧粒子绳参数仅保留配置键兼容，几何路线不读取。
    internal static float RopeGravity => O?.RopeGravity.Value ?? 0.42f;
    internal static float RopeDamping => O?.RopeDamping.Value ?? 0.94f;
    internal static int SolverIterations => O?.SolverIterations.Value ?? 4;
    internal static int PhysicsSubsteps => O?.PhysicsSubsteps.Value ?? 4;
    internal static float LengthCompliance => O?.LengthCompliance.Value ?? 0.0005f;
    internal static float ContactFriction => O?.ContactFriction.Value ?? 0.55f;
    internal static float CollisionStep => O?.CollisionStep.Value ?? 8f;
    internal static bool SegmentCollision => O?.SegmentCollision.Value ?? true;
    internal static bool CreatureCollision => O?.CreatureCollision.Value ?? true;

    /// <summary>仅复制旧平台键；固定墙顶点路线不读取这个级别，不处理 Floor。</summary>
    internal static float CollisionLevel =>
        (O?.CollisionPlatforms.Value ?? false) ? 1f : 0f;

    /// <summary>调试可视化开关（0/1），供 SyncDebugOverlay 每帧读取。</summary>
    internal static float DebugOverlay =>
        (O?.DebugOverlay.Value ?? false) ? 1f : 0f;

    /// <summary>复制当前调参值，不改变配置实例的刷新委托。</summary>
    internal static void ApplyTo(RopeTetherConfig c)
    {
        c.MaxLength = MaxLength;
        c.ReelSpeed = ReelSpeed;
        c.PayoutSpeed = PayoutSpeed;
        c.BrakeStrength = BrakeStrength;
        c.PullReleaseOver = PullReleaseOver;
        c.KeepConnectionOnRouteFailure = KeepConnectionOnRouteFailure;
        RopeSpearProductionPolicy.IgnoreLegacyStretchOptions(c);
        c.TipSlideFriction = TipSlideFriction;
        c.TorqueScale = TorqueScale;
        c.HangStrength = HangStrength;
        c.Thickness = Thickness;
        c.WrapPadding = WrapPadding;
        c.MaxWrapPoints = MaxWrapPoints;
        c.RouteMaxNodes = RouteMaxNodes;
        c.RouteMaxOperations = RouteMaxOperations;
        c.RouteMaxColliderTests = RouteMaxColliderTests;
        c.CornerAngle = CornerAngle;
        c.TerrainCollision = TerrainCollision;
        c.CollisionSlopes = CollisionSlopes;
        c.EnableProfiling = O?.PhysicsProfiling.Value ?? false;

        c.SecondaryPhysics = SecondaryPhysics;
        c.SecondaryExtraPoints = SecondaryExtraPoints;
        c.SecondarySpacing = SecondarySpacing;
        c.SecondaryGravity = SecondaryGravity;
        c.SecondaryDamping = SecondaryDamping;
        c.SecondaryMaxSag = SecondaryMaxSag;
        c.SecondaryColliderBudget = SecondaryColliderBudget;
        c.PipeReelAnimation = PipeReelAnimation;
        c.PipeReelVisualSpeed = PipeReelVisualSpeed;

        // 继续复制旧键供第三方读取，不代表这些粒子参数仍影响运行时。
        c.RopeGravity = RopeGravity;
        c.RopeDamping = RopeDamping;
        c.SolverIterations = SolverIterations;
        c.PhysicsSubsteps = PhysicsSubsteps;
        c.LengthCompliance = LengthCompliance;
        c.ContactFriction = ContactFriction;
        c.CollisionStep = CollisionStep;
        c.CollisionLevel = CollisionLevel;
        c.SegmentCollision = SegmentCollision;
        c.CreatureCollision = CreatureCollision;
        c.EnableOptimizations = O?.OptimizedPhysics.Value ?? true;
        c.RenderSubdivisions = O?.RenderSubdivisions.Value ?? 4;
    }
}
