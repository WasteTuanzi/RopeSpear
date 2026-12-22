# RopeSpear 开发者教程

## 1. 添加依赖

在 C# 项目中引用 RopeSpear 的两个程序集，引用设为 Private=false。模组的 modinfo.json requirements 加入 tuanzi.ropespear，BepInEx 插件添加 [BepInDependency("tuanzi.ropespear")]。游戏各客户端安装相同版本的库与内容模组。基础库独立接入只需 RopeBase.dll。

## 2. 继承绳矛

最简单的自定义武器继承 RopeSpear，普通原版矛精灵无需额外调用。为 Fisobs 注册自己的 AbstractObjectType、Fisob 和 AbstractSpear（Realize 创建自定义类），沙盒可用 RegisterUnlock 注册物品。

```csharp
using Tuanzi.RopeSpear;
using UnityEngine;

public sealed class MySpear : RopeSpear
{
    private readonly RopeSpearDecorationStyle decoration = new()
    {
        Color = new Color(.45f, .25f, .12f),
        HalfWidth = .53f
    };

    public MySpear(AbstractPhysicalObject apo, World world) : base(apo, world) { }

    protected override RopeSpearDecorationStyle DecorationStyle => decoration;

    protected override RopeTetherConfig CreateConfig()
    {
        var config = base.CreateConfig();
        config.MaxLength = 500f;
        config.ReelSpeed = 30f;
        config.RopeColor = decoration.Color;
        return config;
    }
}
```

每次连接创建时调用 CreateConfig。返回独立实例。自定义投掷、拾取、物理更新和换房时应调用对应 base 方法，避免丢失绳索生命周期。

## 3. 参数与单位

| 参数 | 含义 |
|---|---|
| MaxLength | 最大放线长度，像素，默认 420 |
| PayoutSpeed | 放线速度，像素/秒，默认 1200 |
| ReelSpeed | 每物理帧卷线长度，像素，默认 26；实际回拉还受力和碰撞限制 |
| PullReleaseOver | 拉松附着的伸长阈值，像素，默认 45 |
| BrakeStrength | 拉紧制动系数，默认 .45 |
| TipSlideFriction | 贴墙摩擦系数，默认 .15 |
| TorqueScale | 绳力矩倍率，默认 90 |
| HangStrength | 被动拉紧的附加刚度，默认 .015 |
| Thickness / WrapPadding | 碰撞半宽及附加净空，默认 1.6/.2 |
| SecondaryGravity / SecondaryDamping / SecondaryMaxSag | 下垂重力、运动阻尼、最大垂度 |
| SecondaryExtraPoints / SecondaryColliderBudget | 外观点数及每帧检查预算 |
| MaxWrapPoints / RouteMaxOperations / RouteMaxColliderTests | 拐点和路线预算 |
| TerrainCollision / CollisionSlopes | 实体地形、斜坡碰撞 |
| RopeColor | 长绳乘色 |
| RopeTextureElement / RopeShader | 可选图集元素与 Futile shader |
| RopeTextureRepeatLength | 纹理重复周期（游戏像素），0 表示整绳映射一次 |

游戏物理频率约 40 Hz。旧兼容字段请查看 RopeTetherConfig 的 XML summary，标记已弃用的字段不参与当前求解。

## 4. 贴图和材质

在物品注册或初始化阶段通过 Futile.atlasManager.LoadAtlasFromTexture 或游戏常规图集加载流程加载贴图。元素建议为未裁切的细长竖向图像，横向对应绳宽，纵向对应绳长。图集名称需在各客户端一致。

```csharp
private readonly RopeSpearDecorationStyle decoration = new()
{
    Color = Color.white,
    TextureElement = "my_rope",
    HalfWidth = .53f
};

protected override RopeSpearDecorationStyle DecorationStyle => decoration;

protected override RopeTetherConfig CreateConfig()
{
    var config = base.CreateConfig();
    config.RopeColor = Color.white;
    config.RopeTextureElement = "my_rope";
    config.RopeShader = decoration.Shader; // 可赋已注册的 FShader
    return config;
}
```

可使用游戏 rainWorld.Shaders 字典中的 shader，或自行注册的 Futile FShader。长绳贴图沿实际显示链累计弧长映射，默认完整贴图覆盖整条绳；短绳每段映射一次。若使用占满独立图集且纵向 WrapMode 为 Repeat 的贴图，可设置 RopeTextureRepeatLength 为正值，令纹路按弧长重复。内置示例 StandardRopeSpear 使用 RopeSpearAppearance.BraidedTextureElement 和 BraidedRepeatLength（12 像素），纯色配置仍是基础 API 默认值。shader 由 Futile 接管材质与批处理。默认 null 使用纯色和默认 shader；缺失图集元素回退纯色。长绳样式应在创建连接前确定，短绳样式可实时修改。自定义 shader 应尊重顶点色、透明度及 Futile 网格 UV。使用 Color.white 可避免改变贴图原色。

## 5. 自定义武器外观

覆盖 SpearSpriteLength 使碰撞、矛尾和绘制长度一致。可覆盖 GroundSlideFriction 增加非主动回收阶段的接地切向摩擦（0..1）。DecorationStyle 中 TailLength 控制装饰尾绳长度，DrapeTail=true 时空闲尾绳会垂向地面并进行实体地形裁切（垂落长度上限 160 像素）。覆盖 DecorationShaftSpriteIndex 指定矛身精灵。普通矛继续调用 base.DrawSprites；自行绘制网格时在初始化末尾调用 InitializeRopeDecoration，在 AddToContainer 后调用 RefreshRopeDecorationContainer，在自定义 DrawSprites 后调用 DrawRopeDecoration(..., useSpriteVibration: false)。示例为魔王鹫矛的曲面网格接入。

## 6. 状态、事件与联机

子类通过 Tether 读取当前连接；可能为 null。IsActive 表示连接活动，HasCurrentRoute 表示当前地形路线可用，RouteSuspended 表示临时受阻。Attached、AnchorPulled、ReelStarted、Returned、ConnectionBroken 和 TipForce 提供状态与力的事件。不要在绘制期间改变物理或调用 Update。

雨甸桥由 RopeSpear 插件初始化。继承 RopeSpear 的物品自动匹配远端工厂；自定义物品自身仍须由 Fisobs 和雨甸正确序列化和注册。所有者求解、远端回放；颜色、贴图与 shader 由各客户端同一物品配置提供。动态生成物品应先 AddEntity，再走雨甸的物品注册和 RealizeInRoom 流程。

组合式接入任意 PhysicalObject、RopeHandle 和远端工厂的例子见 [README](../README.md) 与 examples/ExampleRopeAttachment.cs。
