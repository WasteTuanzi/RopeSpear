using UnityEngine;

namespace Tuanzi.RopeSpear;

/// <summary>
/// 绳索行为参数。第三方可直接修改实例；当前运行时使用有历史的几何路线。
/// 位置以像素计，时间以一帧为单位；放线速度例外，以像素/秒计。
/// 只有显式绑定 RefreshFromOptions 的实例才会由更新入口刷新 Remix 参数。
/// </summary>
public sealed class RopeTetherConfig
{
    internal bool FollowTerrainAtEndpoints;

    /// <summary>可选实时刷新入口；默认不绑定，第三方配置不会被强制覆盖。</summary>
    public System.Action<RopeTetherConfig>? RefreshFromOptions;

    /// <summary>绳索最大放线长度，沿完整几何路线累计，不是端点直线距离。</summary>
    public float MaxLength = 420f;

    /// <summary>放线速度（像素/秒，按 40fps 折算）。只有绳子放完才进入到限制动。</summary>
    public float PayoutSpeed = 1200f;

    /// <summary>弹性区间：超出绳长多少像素后，矛从墙上拉松。</summary>
    public float PullReleaseOver = 45f;

    /// <summary>候选路线受阻时保留连接并暂停非法路线；默认 false 保持旧 API 的失败即释放语义。默认绳矛显式开启。</summary>
    public bool KeepConnectionOnRouteFailure = false;

    /// <summary>基础 API 可选严重拉长阈值（像素）；小于等于 0 关闭。第一方绳矛始终忽略此策略，不等于拉松锚点阈值。</summary>
    public float BreakOver = 160f;

    /// <summary>基础 API 严重拉长连续更新数（1..120）；第一方绳矛不读取此断裂策略。</summary>
    public int BreakGraceTicks = 6;

    /// <summary>自由拖拽贴墙时的武器表面摩擦（0..1），仅默认绳矛适配读取；原生碰撞仍负责平移。</summary>
    public float TipSlideFriction = 0.15f;

    /// <summary>到限后的柔制动强度。</summary>
    public float BrakeStrength = 0.45f;

    /// <summary>绳矛每帧卷入的材料长度（像素）；不控制分离的管道收尾动画。</summary>
    public float ReelSpeed = 26f;

    /// <summary>[兼容保留，当前未读取] 旧端点张力弹簧系数，不代表已提供通用刚性绳约束。</summary>
    public float TensionStiffness = 0.055f;

    /// <summary>[兼容保留，当前未读取] 旧拉玩家倍率；设置该字段不会自动启用摆荡或钩爪物理。</summary>
    public float PullOwnerStrength = 0f;

    // ---- 独立外观物理与管道收尾，不改变权威缠绕、受力或快照 ----
    /// <summary>悬链线平衡形状、逐节点动力学与地形扫掠。</summary>
    public bool SecondaryPhysics = true;

    /// <summary>所有路线段共享的额外外观点数上限（0..128）；完整保留最多 128 个路线点，总计最多 256 点。</summary>
    public int SecondaryExtraPoints = 48;

    /// <summary>额外外观点的目标间距（像素，4..40）；不能绕过共享点数及真实已放线材料预算。</summary>
    public float SecondarySpacing = 12f;

    /// <summary>独立外观物理重力（0..1.5）；不读取旧 Gravity 或 RopeGravity 键。</summary>
    public float SecondaryGravity = 0.42f;

    /// <summary>独立外观运动每帧速度保留比例（0..0.99）；贴地后可进入休眠。</summary>
    public float SecondaryDamping = 0.9f;

    /// <summary>独立外观最大下垂（像素，0..100）；各段共同遵守真实已放线材料预算。</summary>
    public float SecondaryMaxSag = 40f;

    /// <summary>每次外观更新的共享碰撞测试预算（0..16384）；耗尽时安全降级，不改变固定墙角。</summary>
    public int SecondaryColliderBudget = 2048;

    /// <summary>启用与玩家状态分离的管道收尾动画；无论开关如何，均不等待动画结束才允许进管道。</summary>
    public bool PipeReelAnimation = true;

    /// <summary>分离的管道收尾视觉速度（像素/帧，1..120）；只影响动画，不影响玩家进管道或普通收回速度。</summary>
    public float PipeReelVisualSpeed = 18f;

    // ---- 解析下垂 / 一阶跟随遗留参数，仅保留第三方配置兼容，几何路线不读取 ----
    /// <summary>[已弃用] 解析下垂重力。</summary>
    public float Gravity = 0.42f;
    /// <summary>[已弃用] 解析下垂倍率。</summary>
    public float Sag = 1f;
    /// <summary>[已弃用] 解析自然弧度比例。</summary>
    public float BaseSagRatio = 0.05f;
    /// <summary>[已弃用] 解析自然弧度上限。</summary>
    public float MaxBaseSag = 22f;
    /// <summary>[已弃用] 解析余绳下垂比例。</summary>
    public float SlackSagRatio = 0.25f;
    /// <summary>[已弃用] 解析总下垂上限。</summary>
    public float MaxSag = 40f;
    /// <summary>[已弃用] 一阶目标点跟随系数。</summary>
    public float VisualFollow = 0.5f;

    /// <summary>绳张力作用在矛尾时产生的角加速度倍率；0 = 关闭。</summary>
    public float TorqueScale = 90f;

    /// <summary>自由矛非主动回收时的附加弹簧刚度。</summary>
    public float HangStrength = 0.015f;

    // ---- 旧视觉层遗留参数，保留供第三方配置兼容，当前流程不读取 ----
    /// <summary>[已弃用] 旧 Verlet 弹簧刚度。</summary>
    public float VisualStiffness = 0.14f;
    /// <summary>[已弃用] 旧贴地休眠强度。</summary>
    public float GroundSleep = 0.9f;
    /// <summary>[已弃用] 旧目标点时间平滑。</summary>
    public float TargetSmoothing = 0.35f;

    /// <summary>[已弃用] 旧粒子段碰撞开关；几何路线始终检查完整路线。</summary>
    public bool SegmentCollision = true;

    /// <summary>[已弃用] 旧段内空间采样步长，仅保留配置兼容。</summary>
    public float CollisionStep = 8f;

    /// <summary>渲染半宽（像素）。0.6 在 1080p 下只有 1.2px 宽，几乎看不见。</summary>
    public float Thickness = 1.6f;

    /// <summary>[已弃用] 旧物理粒子数；几何路线点数由路线及预算决定。</summary>
    public int VisualSegments = 32;

    /// <summary>[已弃用] 旧绘制细分密度；完整路线保留，独立外观密度使用 SecondaryExtraPoints 和 SecondarySpacing。</summary>
    public int RenderSubdivisions = 4;

    /// <summary>[已弃用] 旧粒子求解优化开关；不影响几何路线。</summary>
    public bool EnableOptimizations = true;

    /// <summary>几何路线与独立外观物理的 CPU 耗时统计开关；默认关闭。</summary>
    public bool EnableProfiling = false;

    /// <summary>静态 Solid 地形碰撞总开关；关闭时绳子可穿过地形。</summary>
    public bool TerrainCollision = true;

    /// <summary>[暂不支持] 生物绳段碰撞，仅保留配置兼容；不影响矛的生物附着玩法。</summary>
    public bool CreatureCollision = true;

    /// <summary>静态地形碰撞开启时是否处理斜坡。</summary>
    public bool CollisionSlopes = true;

    /// <summary>[暂不支持] 旧 Floor 碰撞级别，仅保留配置兼容；固定墙顶点模式不处理单向平台。</summary>
    public float CollisionLevel = 0f;

    // ---- 缠绕（角点栈）----
    /// <summary>
    /// 在线宽之外保留的固定净空（像素）。墙角的外侧位置由顶点和轮廓边唯一决定，
    /// 不随运动接触点变化。改变该配置会重新验收路线。
    /// </summary>
    public float WrapPadding = 0.2f;

    /// <summary>最多允许挂住多少个凸角。防止极端地形下无限堆叠。</summary>
    public int MaxWrapPoints = 12;

    // ---- 几何路线预算 ----
    /// <summary>完整路线节点上限，包括两端；快照协议最多支持 128 点。</summary>
    public int RouteMaxNodes = 128;

    /// <summary>每次路线更新的操作预算；耗尽时路线不可绘制。</summary>
    public int RouteMaxOperations = 1024;

    /// <summary>每次路线更新的碰撞体测试预算；耗尽时路线不可绘制。</summary>
    public int RouteMaxColliderTests = 8192;

    /// <summary>[已弃用] 旧调试角度阈值；固定墙角身份不由转角大小决定。</summary>
    public float CornerAngle = 25f;

    // ---- 旧有限厚度 PBD 粒子链参数，仅保留兼容，几何路线不读取 ----
    /// <summary>[已弃用] 旧粒子绳重力。</summary>
    public float RopeGravity = 0.42f;

    /// <summary>[已弃用] 旧每帧速度保留比例。</summary>
    public float RopeDamping = 0.94f;

    /// <summary>[已弃用] 旧子步内约束迭代次数。</summary>
    public int SolverIterations = 4;

    /// <summary>[已弃用] 旧每帧物理子步数。</summary>
    public int PhysicsSubsteps = 4;

    /// <summary>[已弃用] 旧长度约束柔顺度。</summary>
    public float LengthCompliance = 0.0005f;

    /// <summary>[已弃用] 旧接触切向速度保留比例。</summary>
    public float ContactFriction = 0.55f;

    /// <summary>可选已注册 Futile 图集元素名。贴图横向为绳宽，纵向为完整绳长；null 使用纯色。创建 renderer 前设置。</summary>
    public string? RopeTextureElement;

    /// <summary>可选贴图重复周期（游戏像素）。正值仅用于占满独立图集且纵向 Repeat 的贴图；其他情况沿整条绳映射一次。默认 0。</summary>
    public float RopeTextureRepeatLength;

    /// <summary>可选 Futile shader，可使用游戏已有 shader 或开发者注册的自定义 shader。null 使用默认渲染材质。</summary>
    public FShader? RopeShader;

    /// <summary>绳索顶点颜色。贴图模式下作为乘色，建议使用 Color.white 保留原贴图颜色。</summary>
    public Color RopeColor = new(0.86f, 0.68f, 0.31f);

    public RopeTetherConfig Clone() => (RopeTetherConfig)MemberwiseClone();
}
