using Menu.Remix.MixedUI;
using UnityEngine;

namespace Tuanzi.RopeSpear;

/// <summary>
/// Remix 配置页：General、Wrapping、Appearance、Behavior（受阻/贴墙）、Debug。
/// 只展示当前生效的参数；旧粒子、平台与角度阈值键继续加载保存以兼容第三方，
/// 不把这些遗留参数展示为当前支持的碰撞或物理功能。
/// </summary>
public sealed class RopeSpearOptions : OptionInterface
{
    /// <summary>注册后的全局实例；未加载 Remix 时为 null。</summary>
    public static RopeSpearOptions? Instance { get; private set; }

    // ---- 通用 / 手感 ----
    public readonly Configurable<float> MaxLength;
    public readonly Configurable<float> ReelSpeed;
    public readonly Configurable<float> PayoutSpeed;
    public readonly Configurable<float> BrakeStrength;
    public readonly Configurable<float> PullReleaseOver;
    public readonly Configurable<bool> KeepConnectionOnRouteFailure;
    // 不再绑定旧 BreakOver/BreakGraceTicks 保存键，也不显示自动断裂控件。
    public readonly Configurable<float> TipSlideFriction;
    public readonly Configurable<float> TorqueScale;
    public readonly Configurable<float> HangStrength;

    // ---- 独立外观物理与不阻塞玩家的管道收尾 ----
    public readonly Configurable<bool> SecondaryPhysics;
    public readonly Configurable<int> SecondaryExtraPoints;
    public readonly Configurable<float> SecondarySpacing;
    public readonly Configurable<float> SecondaryGravity;
    public readonly Configurable<float> SecondaryDamping;
    public readonly Configurable<float> SecondaryMaxSag;
    public readonly Configurable<int> SecondaryColliderBudget;
    public readonly Configurable<bool> PipeReelAnimation;
    public readonly Configurable<float> PipeReelVisualSpeed;

    // ---- 缠绕（角点栈）----
    public readonly Configurable<float> Thickness;
    public readonly Configurable<float> WrapPadding;
    public readonly Configurable<int> MaxWrapPoints;
    public readonly Configurable<float> CornerAngle;
    public readonly Configurable<bool> TerrainCollision;
    public readonly Configurable<bool> CollisionPlatforms;

    // ---- 有效路线预算与坡面；其后的粒子参数仅保留旧键 ----
    public readonly Configurable<int> RouteMaxNodes;
    public readonly Configurable<int> RouteMaxOperations;
    public readonly Configurable<int> RouteMaxColliderTests;
    public readonly Configurable<bool> CollisionSlopes;
    public readonly Configurable<float> RopeGravity;
    public readonly Configurable<float> RopeDamping;
    public readonly Configurable<int> SolverIterations;
    public readonly Configurable<int> PhysicsSubsteps;
    public readonly Configurable<float> LengthCompliance;
    public readonly Configurable<float> ContactFriction;
    public readonly Configurable<float> CollisionStep;
    public readonly Configurable<bool> SegmentCollision;
    public readonly Configurable<bool> CreatureCollision;
    public readonly Configurable<bool> OptimizedPhysics;
    public readonly Configurable<bool> PhysicsProfiling;
    public readonly Configurable<int> RenderSubdivisions;

    // ---- 调试 ----
    public readonly Configurable<bool> DebugOverlay;

    public RopeSpearOptions()
    {
        Instance = this;

        MaxLength = config.Bind("MaxLength", 420f, new ConfigAcceptableRange<float>(100f, 1200f));
        ReelSpeed = config.Bind("ReelSpeed", 26f, new ConfigAcceptableRange<float>(1f, 120f));
        PayoutSpeed = config.Bind("PayoutSpeed", 1200f, new ConfigAcceptableRange<float>(100f, 4000f));
        BrakeStrength = config.Bind("BrakeStrength", 0.45f, new ConfigAcceptableRange<float>(0f, 1f));
        PullReleaseOver = config.Bind("PullReleaseOver", 45f, new ConfigAcceptableRange<float>(0f, 200f));
        KeepConnectionOnRouteFailure = config.Bind("KeepConnectionOnRouteFailure", true);
        TipSlideFriction = config.Bind("TipSlideFriction", 0.15f, new ConfigAcceptableRange<float>(0f, 1f));
        TorqueScale = config.Bind("TorqueScale", 90f, new ConfigAcceptableRange<float>(0f, 300f));
        HangStrength = config.Bind("HangStrength", 0.015f, new ConfigAcceptableRange<float>(0f, 0.1f));

        // 新键独立保存，不从旧粒子或下垂键迁移数值。
        SecondaryPhysics = config.Bind("SecondaryPhysics", true);
        SecondaryExtraPoints = config.Bind("SecondaryExtraPoints", 48, new ConfigAcceptableRange<int>(0, 128));
        SecondarySpacing = config.Bind("SecondarySpacing", 12f, new ConfigAcceptableRange<float>(4f, 40f));
        SecondaryGravity = config.Bind("SecondaryGravity", 0.42f, new ConfigAcceptableRange<float>(0f, 1.5f));
        SecondaryDamping = config.Bind("SecondaryDamping", 0.9f, new ConfigAcceptableRange<float>(0f, 0.99f));
        SecondaryMaxSag = config.Bind("SecondaryMaxSag", 40f, new ConfigAcceptableRange<float>(0f, 100f));
        SecondaryColliderBudget = config.Bind("SecondaryColliderBudget", 2048, new ConfigAcceptableRange<int>(0, 16384));
        PipeReelAnimation = config.Bind("PipeReelAnimation", true);
        PipeReelVisualSpeed = config.Bind("PipeReelVisualSpeed", 18f, new ConfigAcceptableRange<float>(1f, 120f));

        Thickness = config.Bind("Thickness", 1.6f, new ConfigAcceptableRange<float>(0.1f, 4f));
        // 保留旧保存值；新安装默认0.2，允许用户自行缩小原来的较大间隙。
        WrapPadding = config.Bind("WrapPadding", 0.2f, new ConfigAcceptableRange<float>(0f, 10f));
        MaxWrapPoints = config.Bind("MaxWrapPoints", 48, new ConfigAcceptableRange<int>(1, 126));
        CornerAngle = config.Bind("CornerAngle", 25f, new ConfigAcceptableRange<float>(5f, 90f));
        TerrainCollision = config.Bind("TerrainCollision", true);
        // 换键名：旧 cfg 里 CollisionPlatforms=true 会把单向平台当全向墙，
        // 是假角点 / 矩形锯齿的主因，不能沿用旧值。
        CollisionPlatforms = config.Bind("WrapOneWayPlatforms", false);

        // 路线预算与坡面开关当前生效；下方旧粒子参数仅加载保存，不参与求解。
        RouteMaxNodes = config.Bind("RouteMaxNodes", 128, new ConfigAcceptableRange<int>(8, 128));
        RouteMaxOperations = config.Bind("RouteMaxOperations", 4096, new ConfigAcceptableRange<int>(128, 8192));
        RouteMaxColliderTests = config.Bind("RouteMaxColliderTests", 8192, new ConfigAcceptableRange<int>(512, 65536));
        CollisionSlopes = config.Bind("CollisionSlopes", true);
        RopeGravity = config.Bind("RopeGravity", 0.42f, new ConfigAcceptableRange<float>(0f, 1.5f));
        RopeDamping = config.Bind("RopeDamping", 0.94f, new ConfigAcceptableRange<float>(0.8f, 0.995f));
        SolverIterations = config.Bind("SolverIterations", 4, new ConfigAcceptableRange<int>(1, 8));
        PhysicsSubsteps = config.Bind("PhysicsSubsteps", 4, new ConfigAcceptableRange<int>(1, 16));
        LengthCompliance = config.Bind("LengthCompliance", 0.0005f, new ConfigAcceptableRange<float>(0f, 0.05f));
        ContactFriction = config.Bind("ContactFriction", 0.55f, new ConfigAcceptableRange<float>(0f, 1f));
        CollisionStep = config.Bind("CollisionStep", 8f, new ConfigAcceptableRange<float>(3f, 16f));
        SegmentCollision = config.Bind("SegmentCollision", true);
        CreatureCollision = config.Bind("CreatureCollision", true);
        OptimizedPhysics = config.Bind("OptimizedPhysics", true);
        PhysicsProfiling = config.Bind("PhysicsProfiling", false);
        RenderSubdivisions = config.Bind("RenderSubdivisions", 4, new ConfigAcceptableRange<int>(1, 8));

        DebugOverlay = config.Bind("DebugOverlay", false);
    }

    public override void Initialize()
    {
        base.Initialize();

        const float x = 20f;
        // 标题预留 30px 高度，全部可见控件位于 0..580。
        const float y = 550f;
        const float w = 540f;
        const float c = 380f;

        var general = new OpTab(this, Translate("General"));
        var wrapping = new OpTab(this, Translate("Wrapping"));
        var appearance = new OpTab(this, Translate("Appearance"));
        var behavior = new OpTab(this, Translate("Behavior"));
        var debug = new OpTab(this, Translate("Debug"));
        Tabs = [general, wrapping, appearance, behavior, debug];

        // ==================== Tab 1：通用 / 手感 ====================
        general.AddItems(
            new OpLabel(x, y, Translate("RopeSpear - General"), true),
            new OpLabel(x, y - 45f, Translate("Changes apply immediately to active ropes")),

            new OpLabel(x, y - 90f, Translate("Max Rope Length:")),
            new OpUpdown(MaxLength, new Vector2(x + c, y - 94f), 120f, 0),
            new OpLabel(x, y - 124f, Translate("px along the folded rope path")),

            new OpLabel(x, y - 155f, Translate("Reel Speed:")),
            new OpUpdown(ReelSpeed, new Vector2(x + c, y - 159f), 120f, 0),
            new OpLabel(x, y - 189f, Translate("Spool speed in px/tick. Terrain can slow the spear.")),

            new OpLabel(x, y - 220f, Translate("Payout Speed:")),
            new OpUpdown(PayoutSpeed, new Vector2(x + c, y - 224f), 120f, 0),
            new OpLabel(x, y - 254f, Translate("Extra slack feed in px/sec during a throw")),

            new OpLabel(x, y - 285f, Translate("Brake Strength:")),
            new OpUpdown(BrakeStrength, new Vector2(x + c, y - 289f), 120f, 2),
            new OpLabel(x, y - 319f, Translate("soft braking after the payout limit")),

            new OpLabel(x, y - 350f, Translate("Pull Release Over:")),
            new OpUpdown(PullReleaseOver, new Vector2(x + c, y - 354f), 120f, 0),
            new OpLabel(x, y - 384f, Translate("px before the anchor loosens")),

            new OpLabel(x, y - 415f, Translate("Torque Scale:")),
            new OpUpdown(TorqueScale, new Vector2(x + c, y - 419f), 120f, 0),
            new OpLabel(x, y - 449f, Translate("0 = no rotation from rope force")),

            new OpLabel(x, y - 480f, Translate("Hang Strength:")),
            new OpUpdown(HangStrength, new Vector2(x + c, y - 484f), 120f, 3),
            new OpLabel(x, y - 514f, Translate("Extra spring stiffness outside recall"))
        );

        // ==================== Tab 2：缠绕 ====================
        wrapping.AddItems(
            new OpLabel(x, y, Translate("RopeSpear - Wrapping"), true),
            new OpLabel(x, y - 45f, Translate("Only fixed convex vertices of the wall outline become bends")),

            new OpLabel(x, y - 95f, Translate("Thickness:")),
            new OpUpdown(Thickness, new Vector2(x + c, y - 99f), 120f, 1),
            new OpLabel(x, y - 129f, Translate("render half-width in px")),

            new OpLabel(x, y - 165f, Translate("Corner Padding:")),
            new OpUpdown(WrapPadding, new Vector2(x + c, y - 169f), 120f, 1),
            new OpLabel(x, y - 199f, Translate("extra clearance beyond half-width; old saved values are kept")),

            new OpLabel(x, y - 235f, Translate("Max Wrap Points:")),
            new OpUpdown(MaxWrapPoints, new Vector2(x + c, y - 239f), 120f),
            new OpLabel(x, y - 269f, Translate("upper bound on how many corners the rope can hold")),

            new OpRect(new Vector2(x, y - 300f), new Vector2(w, 2f)),
            new OpLabel(x, y - 340f, Translate("Collide with terrain")),
            new OpCheckBox(TerrainCollision, new Vector2(x + c, y - 344f)),
            new OpLabel(x, y - 380f, Translate("Include solid slopes")),
            new OpCheckBox(CollisionSlopes, new Vector2(x + c, y - 384f)),
            new OpLabel(x, y - 415f, Translate("One-way Floor platforms and creature rope collision are not supported")),

            new OpRect(new Vector2(x, y - 435f), new Vector2(w, 2f)),
            new OpLabel(x, y - 475f, Translate("Fixed wall corners are unaffected by visual physics.")),
            new OpLabel(x, y - 505f, Translate("Corners are held until the rope truly wraps back.")),
            new OpLabel(x, y - 535f, Translate("Beams and poles never collide (same as the player body)."))
        );

        // ==================== Tab 3：独立外观 ====================
        // 九项单列、每行 50px；行内用名称说明单位，避免辅助标签重叠。
        appearance.AddItems(
            new OpLabel(x, y, Translate("RopeSpear - Appearance"), true),
            new OpLabel(x, y - 45f, Translate("Slack is shared across spans and synced in Rain Meadow")),

            new OpLabel(x, y - 100f, Translate("Secondary Physics (visual only):")),
            new OpCheckBox(SecondaryPhysics, new Vector2(x + c, y - 104f)),
            new OpLabel(x, y - 150f, Translate("Extra Visual Points (0..128 total):")),
            new OpUpdown(SecondaryExtraPoints, new Vector2(x + c, y - 154f), 120f),
            new OpLabel(x, y - 200f, Translate("Visual Point Spacing (px):")),
            new OpUpdown(SecondarySpacing, new Vector2(x + c, y - 204f), 120f, 1),
            new OpLabel(x, y - 250f, Translate("Visual Gravity:")),
            new OpUpdown(SecondaryGravity, new Vector2(x + c, y - 254f), 120f, 2),
            new OpLabel(x, y - 300f, Translate("Visual Velocity Retention:")),
            new OpUpdown(SecondaryDamping, new Vector2(x + c, y - 304f), 120f, 2),
            new OpLabel(x, y - 350f, Translate("Max Visual Sag (px):")),
            new OpUpdown(SecondaryMaxSag, new Vector2(x + c, y - 354f), 120f, 1),
            new OpLabel(x, y - 400f, Translate("Visual Collider Test Budget:")),
            new OpUpdown(SecondaryColliderBudget, new Vector2(x + c, y - 404f), 120f),
            new OpLabel(x, y - 540f, Translate("Spans share paid-out material; route + visual points <= 256"))
        );

        // ==================== Tab 4：受阻与贴墙 ====================
        behavior.AddItems(
            new OpLabel(x, y, Translate("RopeSpear - Behavior"), true),
            new OpLabel(x, y - 45f, Translate("A rejected motion is not a broken rope")),
            new OpLabel(x, y - 110f, Translate("Keep Connection When Blocked:")),
            new OpCheckBox(KeepConnectionOnRouteFailure, new Vector2(x + c, y - 114f)),
            new OpLabel(x, y - 150f, Translate("Invalid routes stay hidden and exert no force until recovered")),
            new OpLabel(x, y - 220f, Translate("Stretch never automatically breaks the spear rope")),
            new OpLabel(x, y - 260f, Translate("Blocked free tips may retreat up to 3px along the certified last span")),
            new OpLabel(x, y - 330f, Translate("Retreat requires legal body and tail starts, with continuous collision checks")),
            new OpLabel(x, y - 370f, Translate("Invalid old routes never move the spear; normal terrain collision stays on")),
            new OpLabel(x, y - 440f, Translate("Dragging Tip Surface Friction:")),
            new OpUpdown(TipSlideFriction, new Vector2(x + c, y - 444f), 120f, 2),
            new OpLabel(x, y - 480f, Translate("Lower values help native collision keep tangential sliding")),
            new OpLabel(x, y - 535f, Translate("Non-finite data and object lifecycle still stop the connection"))
        );

        // ==================== Tab 5：调试 ====================
        debug.AddItems(
            new OpLabel(x, y, Translate("RopeSpear - Debug"), true),
            new OpLabel(x, y - 45f, Translate("Overlay draws the complete rope route on the HUD layer")),

            new OpLabel(x, y - 95f, Translate("Debug Overlay:"), true),
            new OpCheckBox(DebugOverlay, new Vector2(x + c, y - 99f)),
            new OpLabel(x, y - 129f, Translate("RED = original wall vertex, GREEN = full offset route")),
            new OpLabel(x, y - 159f, Translate("BLUE = endpoint, CYAN = frozen or replay shape point")),

            new OpLabel(x, y - 205f, Translate("Performance Logging:")),
            new OpCheckBox(PhysicsProfiling, new Vector2(x + c, y - 209f)),
            new OpLabel(x, y - 239f, Translate("Route + appearance CPU / queries every 200 updates; not game FPS")),

            new OpLabel(x, y - 285f, Translate("Max Route Nodes:")),
            new OpUpdown(RouteMaxNodes, new Vector2(x + c, y - 289f), 120f),
            new OpLabel(x, y - 330f, Translate("Operation Budget:")),
            new OpUpdown(RouteMaxOperations, new Vector2(x + c, y - 334f), 120f),
            new OpLabel(x, y - 375f, Translate("Collider Test Budget:")),
            new OpUpdown(RouteMaxColliderTests, new Vector2(x + c, y - 379f), 120f),
            new OpLabel(x, y - 420f, Translate("Budget exhaustion rejects the route; it never drops wall corners")),
            new OpRect(new Vector2(x, y - 450f), new Vector2(w, 2f)),
            new OpLabel(x, y - 485f, Translate("If GREEN crosses a solid wall, wrapping failed.")),
            new OpLabel(x, y - 515f, Translate("Turn overlays and logging OFF when not inspecting"))
        );
    }
}
