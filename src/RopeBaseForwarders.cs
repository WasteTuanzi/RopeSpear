using System.Runtime.CompilerServices;
using Tuanzi.RopeSpear;

// 保留旧 RopeSpear.dll 引用的类型定位，所有通用静态状态只有 RopeBase.dll 中的一份。
// 不复制同名公开类到两个程序集。新模组直接引用 RopeBase.dll。
[assembly: TypeForwardedTo(typeof(RopeTether))]
[assembly: TypeForwardedTo(typeof(RopeTetherConfig))]
[assembly: TypeForwardedTo(typeof(TerrainRope))]
[assembly: TypeForwardedTo(typeof(SoftRopeVisual))]
[assembly: TypeForwardedTo(typeof(RopeRenderer))]
[assembly: TypeForwardedTo(typeof(RopeDebugOverlay))]
[assembly: TypeForwardedTo(typeof(RopeSyncBridge))]
[assembly: TypeForwardedTo(typeof(RopeSyncSnapshot))]
[assembly: TypeForwardedTo(typeof(RopeTetherState))]
[assembly: TypeForwardedTo(typeof(RopeAnchorKind))]
