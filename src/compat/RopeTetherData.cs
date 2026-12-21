using System;
using RainMeadow;
using UnityEngine;

namespace Tuanzi.RopeSpear.Compat;

/// <summary>
/// 挂在 <see cref="OnlinePhysicalObject"/> 上的绳索状态。RainMeadow 的 EntityState
/// 会自动收集所有 EntityData 的 State 并做 delta 同步，因此不需要手写 RPC 发包循环。
/// 字段布局参考 RainMeadow.TongueState（mode + pos + ropeLength + 附着点）。
/// </summary>
public sealed class RopeTetherData : OnlineEntity.EntityData
{
    public RopeSyncSnapshot Snapshot;

    public override EntityDataState MakeState(OnlineEntity entity, OnlineResource inResource)
    {
        // 暂停、抽象化和换主后，清除旧权威留下的形状。恢复时由下一次有效快照重建。
        if (entity is OnlinePhysicalObject opo && opo.isMine && Snapshot.State != 0
            && (opo.apo.realizedObject is not PhysicalObject tip ||
                !RopeSyncBridge.TryGet(tip, out var tether) || tether is not { IsLocal: true, RouteSuspended: false }))
            Snapshot = new RopeSyncSnapshot { RoomIndex = Snapshot.RoomIndex, HandIndex = 255 };
        return new State(this);
    }

    public sealed class State : EntityDataState
    {
        [OnlineField] public byte state;
        [OnlineField] public byte anchorKind;
        [OnlineField] public Vector2 origin;
        [OnlineField] public int roomIndex;
        // RainMeadow.Serializer.Serialize(ref Vector2[]) 使用 byte 节点数，最多 255 点。
        [OnlineField] public Vector2[] particlePositions = Array.Empty<Vector2>();
        [OnlineField] public int anchorEntityNumber;
        [OnlineField] public int anchorChunkIndex;
        [OnlineField] public Vector2 attachPos;
        [OnlineField] public bool hasAttach;
        [OnlineFieldHalf] public float paidOutLength;
        [OnlineFieldHalf] public float reelProgress;
        [OnlineField] public byte handIndex = 255;

        public State() { }

        public State(RopeTetherData data)
        {
            state = data.Snapshot.State;
            anchorKind = data.Snapshot.AnchorKind;
            origin = data.Snapshot.Origin;
            roomIndex = data.Snapshot.RoomIndex;
            particlePositions = data.Snapshot.ParticlePositions ?? Array.Empty<Vector2>();
            anchorEntityNumber = data.Snapshot.AnchorEntityNumber;
            anchorChunkIndex = data.Snapshot.AnchorChunkIndex;
            attachPos = data.Snapshot.AttachPos;
            hasAttach = data.Snapshot.HasAttach;
            paidOutLength = data.Snapshot.PaidOutLength;
            reelProgress = data.Snapshot.ReelProgress;
            handIndex = data.Snapshot.HandIndex;
        }

        public override void ReadTo(OnlineEntity.EntityData data, OnlineEntity onlineEntity)
        {
            var target = (RopeTetherData)data;
            var snap = new RopeSyncSnapshot
            {
                State = state,
                AnchorKind = anchorKind,
                Origin = origin,
                RoomIndex = roomIndex,
                ParticlePositions = particlePositions,
                AnchorEntityNumber = anchorEntityNumber,
                AnchorChunkIndex = anchorChunkIndex,
                AttachPos = attachPos,
                HasAttach = hasAttach,
                PaidOutLength = paidOutLength,
                ReelProgress = reelProgress,
                HandIndex = handIndex,
            };
            target.Snapshot = snap;

            // 只有远端需要回放；owner 自身就是模拟权威
            if (!onlineEntity.isMine &&
                onlineEntity is OnlinePhysicalObject opo &&
                opo.apo.realizedObject is PhysicalObject po)
            {
                RopeSyncBridge.ApplyRemote(po, snap);
            }
        }

        public override Type GetDataType() => typeof(RopeTetherData);
    }
}
