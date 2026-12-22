# RopeSpear 与 RopeBase

[English](README.en.md) · [中文开发者教程](docs/DeveloperGuide.md) · [English developer guide](docs/DeveloperGuide.en.md)

![RopeSpear](mod/thumbnail.png)

雨世界绳索基础库，以及基于该库的可收回绳索矛。当前入口是固定墙顶点路线与独立外观运动，不是旧粒子缠绕或逐格接触点算法。

## 程序集与职责

| 程序集 | 职责 | 依赖范围 |
|---|---|---|
| `RopeBase.dll` | 绳路、材料、状态机、外观、默认绘制、共享注册和网络快照接口 | 雨世界及 Unity/Futile；不引用 Fisobs、BepInEx 或 Rain Meadow |
| `RopeSpear.dll` | 绳矛玩法、沙盒物品、短绳身份装饰、可选 Rain Meadow 传输适配 | RopeBase、游戏、BepInEx、Fisobs；网络适配是可选的 |

命名空间保留为 `Tuanzi.RopeSpear`，避免为了整理代码要求所有调用方重命名。旧 `RopeSpear.dll` 中已存在的公共基础类型通过 `TypeForwardedTo` 指向唯一的基础库实现，不在两个 DLL 中复制同名类型或静态注册表。

新调用方直接引用 `RopeBase.dll`。只有继承具体 `RopeSpear` 或使用其内容类型时才额外引用内容 DLL。程序集类型转发不等于已经验证所有第三方旧二进制、Mono 加载器和联机组合；发布前仍应在真实环境复验。

## 0.3.11 绳索矛

内置标准绳矛演示暖棕色绞股纹理，按实际弧长每 12 像素重复一张纹理。标准矛最大绳长 680 像素、待机尾绳 68 像素，并具备非回收阶段的接地额外摩擦。开发者基础 API 默认仍使用纯色，可选择 RopeSpearAppearance 的内置纹理或自己的独立图集和 shader。

投掷后按拾取键收线。普通收线持续缩短已放出的材料长度，按实时路线对矛尾施加拉力和力矩，不改玩家速度。碰到凸角时，矛身中心需要绕过拐点，收线方向会考虑杆长与身体半径。自由矛平移时检查整杆扫掠。进入管道时沿已验证路线用最多 6 个物理帧加速再减速收回，原生运输开始时完成抓握，不在旧房间生成收尾动画。路线无法验证时，矛留在原房间。

玩家投掷首帧限速为每帧 42 像素。主动收线和被动拉紧都考虑整杆越过台阶所需的净空。持续受拉期间，矛身沿拉力方向每前进 10 像素就重置卡死计时。连续 96 个物理帧无进展时断绳，至少 12 个拐点时缩短为 48 帧。

绷紧路线保留实体墙与斜坡的外凸角和绕行顺序。绳矛的松绳每跨只维护一个下垂量，用最多八段折线近似浅悬链线。平台下方的连续下角允许松绳跨过虚拟拐点自然下垂，检查整个变形区域及材料长度。平台上沿只托起接触附近的绳段，检查局部净空和整跨弧长，不模拟局部堆绳。拉紧时直接使用绕角路线。独立 RopeBase 消费者仍使用逐节点外观。没有长绳时，手持短绳连另一只手，闲置手收起时只在绘制期间显示握绳姿势，落地时保留三段短尾。活动长绳和短绳互斥。

生物插入由原生武器处理。绳段暂不与生物、单向平台和梁碰撞。有限操作预算、端点进入实体、紧窄通道和复杂多圈缠绕仍可能暂停或卡住。调试层的绿色折线显示绷紧路线，子类可覆盖 ShowDebugOverlay 开启。

## 开发者快速开始

详细教程及配置、贴图、shader、生命周期和联机接入说明请参阅 [开发者教程](docs/DeveloperGuide.md)。两个 DLL 均生成 XML IntelliSense 文档。

## 基础 API

| 类型 | 用途 |
|---|---|
| `RopeHandle` | 组合式创建、默认绘制、更新包裹和幂等释放，不负责具体物品模式与抓握 |
| `RopeTether` | 放线、附着、拉松、拖拽、收回、状态事件与快照 |
| `RopeTetherConfig` | 每个实例独立的有效参数与历史兼容字段 |
| `TerrainRope` | 权威路线与游戏 Rope 数据兼容门面，游戏 Rope 不是当前求解器 |
| `SoftRopeVisual` | 权威路线读取、回放与独立外观链读取 |
| `RopeRenderer` | 更新结果消费器，不在 Draw 积分或做地形查询 |
| `RopeRuntime` | 可选日志接收器及宿主清理入口 |
| `RopeSyncBridge` | 共享注册、快照发布、远端回放和多模组远端工厂注册 |

`RopeRouteCore`、碰撞世界和二级数值实现继续为内部实现，避免把证书及缓存细节暴露为稳定扩展协议。

### 最小组合式接入

```csharp
using Tuanzi.RopeSpear;
using UnityEngine;

var config = new RopeTetherConfig
{
    MaxLength = 600f,
    ReelSpeed = 20f,
    Thickness = 1.2f,
    SecondaryGravity = 0.3f,
    SecondaryDamping = 0.92f,
    KeepConnectionOnRouteFailure = true,
    BreakOver = 0f, // 不按超长终止连接
    RopeColor = new Color(0.8f, 0.7f, 0.4f)
};
var handle = new RopeHandle(room, myObject, origin, config);
handle.Tether.TipAnchor = () => MyActualAnchor();
if (!handle.Begin(origin)) handle.Dispose();
```

开始连接前先提交物品真实投掷位置／姿态，不要在本体尚未消费 `setPos/setRotation` 的阶段建绳。`Begin` 返回 true 只表示连接仍活动：开启 `KeepConnectionOnRouteFailure` 时，初次认证失败可处于 `RouteSuspended`；使用当前路线和受力前还必须检查 `HasCurrentRoute`，不能把 true 当成已有地形证书。

每 tick 在物品最终更新后设置真实 `Origin` 并调用一次 `handle.Update(eu, recallPressed)`。收回已开始时不要用活动手坐标覆盖冻结起点。需要包住物品原生更新以避免收回位置二次积分时，可调用：

```csharp
handle.UpdateObject(eu, recallPressed, () =>
{
    base.Update(eu);
    // 此处提交本物品最终姿态；之后才由 handle 求解绳路。
});
```

`UpdateObject` 负责同实例、同一代收回身体 checkpoint；**不替代**具体武器的脱墙、脱生物、临时碰撞开关和返回抓握适配。`Returned` 事件不能不检查房间、手索引与当前物品身份就强制抓取。`Dispose` 和默认内容自动清理对同一已释放终态幂等，返回或断裂观察者可清理宿主而不重复发布终态；回调 `Begin` 合法重启仍创建新代。公开显式 `Release()` 保留旧调用方的代数/终态通知语义，不将自动清理规则强加给旧 API。

真实插入后调用 `AttachToTerrain/AttachToChunk/AttachToObjectPoint`；这些方法不替调用方操纵物品原生模式。释放、拾取、抽象化或跨房间时调用 `handle.Dispose()`。

完整可编译示例：`examples/ExampleRopeAttachment.cs`，其项目只引用基础库，不引用内容 DLL。

### 独立配置与兼容

`new RopeTetherConfig()` 默认不绑定 `RefreshFromOptions`，其他模组不会被本模组 Remix 值覆盖。默认绳矛通过 CreateConfig 返回独立配置。`Clone()` 保留原刷新委托；从第一方配置克隆给独立消费者时，必须主动清除或替换该委托，不能仅复制字段就视为配置隔离。

基础 API 的 `BreakOver/BreakGraceTicks` 为兼容保留，独立作者仍可显式采用自己的连续超长终止策略；本说明示例使用 `BreakOver=0`，第一方绳矛会在配置刷新时强制关闭该策略，不读取旧断裂保存值。

为了保留旧调用方失败即释放的语义，基础配置的 `KeepConnectionOnRouteFailure` 默认是 false。新的组合式接入建议显式设为 true。所有变更作用于当前实例；不要把共享配置错误地用于互相独立的武器。

单位：位置、长度为游戏像素；`Thickness` 为半宽；`ReelSpeed` 为像素/tick；`PayoutSpeed` 为像素/秒（40 tick/sec 折算）。`SecondaryDamping` 为速度保留比例。

旧 `Gravity/Sag/VisualFollow/VisualSegments`、旧粒子、Floor、生物绳段碰撞等字段为兼容保留，不能当作当前有效功能。`TensionStiffness/PullOwnerStrength` 是历史接口，不应仅凭字段存在宣传完整玩家摆荡／钩爪物理。

### 日志、清理与远端创建

基础库没有内容插件初始化依赖：

```csharp
RopeRuntime.LogSink += message => MyLogger(message);
// 宿主的游戏更新之后执行；仅清理，不推进模拟。
RopeRuntime.Cleanup();
```

卸载时注销自己的日志接收器。诊断接收器异常不会使绳索失效。

不同模组不要互相赋值覆盖 `RemoteRequested`；使用注册式工厂，并保存注销句柄：

```csharp
IDisposable factory = RopeSyncBridge.RegisterRemoteFactory((tip, snapshot) =>
{
    if (!IsMyItem(tip)) return false;
    CreateMyRemoteTether(tip, snapshot);
    return RopeSyncBridge.TryGet(tip, out var tether) && tether != null;
});
// 模组卸载时：factory.Dispose();
```

工厂按优先级降序、同优先级注册顺序执行；已经有当前实例就不再创建，回调重入与注销受保护。旧委托字段保留为兼容回退。网络传输仍由宿主／兼容层实现，注册工厂不等于自动提供任意物品的网络序列化。

每个物品只支持一个当前注册连接。不要将源码复制到每个模组各自编译出一份静态桥，也不要给每个消费者捆绑不同版本的基础库。

## 构建与安装

```text
dotnet build RopeSpear.csproj -c Release -p:DeployToGame=false
dotnet build examples/RopeBaseConsumer.csproj -c Release
dotnet run --project tests/RopeSpear.OfflineTests.csproj -c Release -- --repeat 3
```

构建需要本机雨世界游戏程序集、Fisobs 和 Rain Meadow 的编译引用。可指定 -p:RainWorldDir、-p:FisobsDll 和 -p:RainMeadowDll，其默认路径从同一 Steam 库的 workshop 路径查找。游戏与第三方 DLL 不随源码分发。

构建默认不部署。只有明确指定 `DeployToGame=true` 才执行项目部署 Target；开发／验证不要使用自动部署。`RainWorldDir` 可从命令行覆盖。

- 产物：`artifacts/bin/RopeBase.dll`、`artifacts/bin/RopeSpear.dll`。
- 安装绳矛必须同时安装这两个 DLL，不能只覆盖较小的新内容 DLL而遗漏基础库。
- 基础库消费者只引用／使用基础 DLL；沙盒绳矛另需启用内容与 Fisobs。
- 文件存在、哈希一致、游戏启动标识实际加载、实机玩法验证是不同证据层级。
- 启动日志应出现 RopeSpear 0.3.11 和 Catenary / terrain winch / Meadow EntityData。

## 雨甸

使用 Rain Meadow 0.1.17.1 自动扫描 EntityData。各端都要安装相同版本的 RopeSpear、RopeBase 与 Fisobs。仅物品所有者模拟，其他端回放。默认绳矛优先发送实际显示链，超过 128 点时使用完整绷紧路线。暂停时撤下远端旧形状。所有权切换不迁移未完成的本地收线。单机回放测试不能代替双客户端实联。

## 许可证

代码及原创文档采用 [MIT](LICENSE)。封面是雨世界实机截图，游戏画面及第三方资产版权归各自权利人所有。
