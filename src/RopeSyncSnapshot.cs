using UnityEngine;

namespace Tuanzi.RopeSpear;

/// <summary>绳索状态机。序列化为 byte，联机传输友好。</summary>
public enum RopeTetherState : byte
{
    Idle = 0,
    Flying = 1,
    Attached = 2,
    Reeling = 3,
    Returned = 4,

    /// <summary>锚被玩家拉脱，矛自由但绳子还连着，被拖着走。</summary>
    Dragging = 5,
}

/// <summary>附着类型。</summary>
public enum RopeAnchorKind : byte
{
    None = 0,
    Terrain = 1,
    BodyChunk = 2,
}

/// <summary>
/// 纯数据结构：核心库与联机桥之间交换的全部状态。
/// 不含任何 RainMeadow 类型；所在 <c>RopeBase.dll</c> 不依赖网络传输插件。
/// </summary>
public struct RopeSyncSnapshot
{
    public byte State;
    public byte AnchorKind;
    public Vector2 Origin;
    public int RoomIndex;
    public Vector2[] ParticlePositions;
    public Vector2 AttachPos;
    public bool HasAttach;
    public float PaidOutLength;
    public float ReelProgress;

    /// <summary>被附着物体的 <c>EntityID.number</c>；仅 BodyChunk 附着时使用。</summary>
    public int AnchorEntityNumber;

    public int AnchorChunkIndex;

    /// <summary>发射端所用的手索引（0/1）；255 = 未知，回退到玩家身体中心。</summary>
    public byte HandIndex;

    /// <summary>在远端创建容器或修改状态之前统一验证；旧房间终态也不能销毁新房间绳索。</summary>
    internal bool IsValidForRoom(int roomIndex)
    {
        if (RoomIndex != roomIndex || State > (byte)RopeTetherState.Dragging
            || AnchorKind > (byte)RopeAnchorKind.BodyChunk
            || !Finite(Origin) || !Finite(AttachPos)
            || float.IsNaN(PaidOutLength) || float.IsInfinity(PaidOutLength) || PaidOutLength < 0f
            || float.IsNaN(ReelProgress) || float.IsInfinity(ReelProgress)
            || ReelProgress < 0f || ReelProgress > 1f) return false;
        if ((RopeTetherState)State is RopeTetherState.Idle or RopeTetherState.Returned) return true;
        if (ParticlePositions is null || ParticlePositions.Length < 8 || ParticlePositions.Length > 128) return false;
        foreach (var position in ParticlePositions) if (!Finite(position)) return false;
        return true;
    }

    private static bool Finite(Vector2 p) =>
        !float.IsNaN(p.x) && !float.IsInfinity(p.x)
        && !float.IsNaN(p.y) && !float.IsInfinity(p.y);
}
