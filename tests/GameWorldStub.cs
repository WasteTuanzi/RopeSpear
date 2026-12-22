using System;
using System.Collections.Generic;
using UnityEngine;

// 桩仅提供真实核心及适配层读取的数据，不实现游戏更新、碰撞或生物行为。
// 越界格固定为空，斜坡方向由测试明确指定；不模拟真实房间边界及 IdentifySlope 的推导。
// clock、身体块位置和对象列表均由测试维护，不能据此验证游戏运行时生命周期。
public sealed class RainWorldGame
{
    public int clock;
}

public sealed class AbstractRoom
{
    public string name = "离线测试房间";
    public int index;
}

public sealed class Room
{
    public struct Tile
    {
        public enum TerrainType { Air, Solid, Floor, Slope }
        public TerrainType Terrain;
    }

    public enum SlopeDirection { Broken, UpLeft, UpRight, DownLeft, DownRight }

    private readonly Tile[,] _tiles;
    private readonly SlopeDirection[,] _slopes;
    public int TileWidth { get; }
    public int TileHeight { get; }
    public RainWorldGame game = new();
    public AbstractRoom abstractRoom = new();
    public readonly List<PhysicalObject>[] physicalObjects = { new(), new() };
    // 只记录宿主绘制对象注册，不模拟房间更新或相机生命周期。
    internal readonly List<CosmeticSprite> testObjects = new();
    public void AddObject(CosmeticSprite sprite) { sprite.room = this; testObjects.Add(sprite); }

    internal Room(int width, int height)
    {
        TileWidth = width;
        TileHeight = height;
        _tiles = new Tile[width, height];
        _slopes = new SlopeDirection[width, height];
    }

    public Tile GetTile(int x, int y) =>
        x >= 0 && x < TileWidth && y >= 0 && y < TileHeight ? _tiles[x, y] : default;

    public SlopeDirection IdentifySlope(int x, int y) =>
        x >= 0 && x < TileWidth && y >= 0 && y < TileHeight ? _slopes[x, y] : SlopeDirection.Broken;

    internal void SetTile(int x, int y, Tile.TerrainType terrain, SlopeDirection slope = SlopeDirection.Broken)
    {
        _tiles[x, y].Terrain = terrain;
        _slopes[x, y] = slope;
    }
}

public struct EntityID
{
    public int number;
}

public sealed class AbstractPhysicalObject
{
    public EntityID ID;
    public PhysicalObject? realizedObject;
}

public class PhysicalObject
{
    public Room? room;
    public bool slatedForDeletetion;
    public BodyChunk[] bodyChunks;
    public BodyChunk firstChunk => bodyChunks[0];
    public AbstractPhysicalObject abstractPhysicalObject;
    public readonly List<Creature.Grasp> grabbedBy = new();
    public GraphicsModule? graphicsModule;

    internal PhysicalObject(params BodyChunk[] chunks)
    {
        bodyChunks = chunks;
        abstractPhysicalObject = new AbstractPhysicalObject { realizedObject = this };
        for (int i = 0; i < chunks.Length; i++)
        {
            chunks[i].owner = this;
            chunks[i].index = i;
        }
    }
}

public class Creature : PhysicalObject
{
    public Grasp?[]? grasps;
    public bool inShortcut;
    internal Creature(params BodyChunk[] chunks) : base(chunks) { }

    // 只记录双向抓握身份，不模拟 Grab/Release、玩家更新或实际游戏生命周期。
    public sealed class Grasp
    {
        public Creature grabber;
        public PhysicalObject grabbed;
        public int graspUsed;
        public bool discontinued;
        internal Grasp(Creature grabber, PhysicalObject grabbed, int graspUsed)
        {
            this.grabber = grabber;
            this.grabbed = grabbed;
            this.graspUsed = graspUsed;
        }
    }
}

public sealed class Player : Creature
{
    internal Player(params BodyChunk[] chunks) : base(chunks) { grasps = new Grasp?[2]; }
}

// 仅提供生产 Draw 只读的 graphics 身份和手的当前/上一帧位置，不模拟 PlayerGraphics.DrawSprites。
public class GraphicsModule
{
    public PhysicalObject owner;
    public bool dispose;
    internal GraphicsModule(PhysicalObject owner) { this.owner = owner; }
}

public sealed class PlayerGraphics : GraphicsModule
{
    public SlugcatHand?[]? hands;
    internal PlayerGraphics(Player owner) : base(owner) { hands = new[] { new SlugcatHand(), new SlugcatHand() }; }
}

public class Limb { public enum Mode { HuntAbsolutePosition, Retracted } }
public sealed class SlugcatHand
{
    public Limb.Mode mode;
    public Vector2 lastPos, pos;
}

public sealed class Spear : PhysicalObject
{
    public PhysicalObject? stuckInObject;
    public Vector2 rotation = Vector2.up;
    public Weapon.Mode mode;
    internal Spear(params BodyChunk[] chunks) : base(chunks) { }
}

public static class Weapon
{
    public enum Mode { Free, Carried, OnBack, Thrown, StuckInWall, StuckInCreature }
}

public sealed class BodyChunk
{
    public Vector2 pos, lastPos, lastLastPos, vel;
    public Vector2? setPos;
    public float rad, mass = 1f;
    public PhysicalObject owner = null!;
    public int index;
    public bool collideWithTerrain = true, goThroughFloors;

    internal BodyChunk(Vector2 position, float radius, Vector2? previous = null)
    {
        pos = position;
        lastPos = previous ?? position;
        rad = radius;
    }

    // 对应本体的直接赋值语义；不调用 Unity 或游戏碰撞、插值与更新调度。
    public void HardSetPosition(Vector2 position)
    {
        pos = lastPos = lastLastPos = position;
        if (setPos.HasValue) setPos = position;
    }
}

public struct FloatRect
{
    public enum CornerLabel { A, B, C, D }
}

// 本体 Rope 在当前几何接入中只用作数据容器，桩不实现寻路或碰撞算法。
public sealed class Rope
{
    public readonly struct Corner
    {
        public readonly FloatRect.CornerLabel label;
        public readonly Vector2 pos;
        public Corner(FloatRect.CornerLabel label, Vector2 pos) { this.label = label; this.pos = pos; }
    }

    public Vector2 A, B;
    public float totalLength;
    public readonly List<Corner> bends = new();

    public Rope(Room room, Vector2 a, Vector2 b, float thickness)
    {
        A = a;
        B = b;
        totalLength = Vector2.Distance(a, b);
    }

    public void Reset(Vector2 position)
    {
        A = B = position;
        totalLength = 0f;
        bends.Clear();
    }
}

internal static class SharedPhysics
{
    public static Vector2? ExactTerrainRayTracePos(Room room, Vector2 from, Vector2 to) =>
        throw new NotSupportedException("测试桩不实现游戏地形射线；测试必须显式使用 rayTrace:false");
}

// 绘制记录桩：覆盖生产 cosmetic/decor 的控制流、变换值和容器邻接顺序。
// 不执行 Futile 面片/Unity GPU、真实相机调度及玩家更新，不能代替实机视觉验收。
public class FNode
{
    public bool isVisible = true;
    public float x, y, rotation, scaleX = 1f, scaleY = 1f;
    public FContainer? container { get; internal set; }
    public int testReorderCalls;
    public void RemoveFromContainer() => container?.RemoveChild(this);
    public void MoveInFrontOfOtherNode(FNode other)
    {
        testReorderCalls++;
        if (container is not null && ReferenceEquals(container, other.container))
            container.AddChildAtIndex(this, container.GetChildIndex(other) + 1);
    }
}

public sealed class FContainer : FNode
{
    internal readonly List<FNode> testChildren = new();
    public int testAddCalls, testRemoveCalls;
    public void AddChild(FNode node) => AddChildAtIndex(node, testChildren.Count);
    public int GetChildIndex(FNode node) => testChildren.IndexOf(node);
    public void AddChildAtIndex(FNode node, int index)
    {
        testAddCalls++;
        int old = testChildren.IndexOf(node);
        index = Math.Min(index, testChildren.Count);
        if (old == index) return;
        if (old >= 0)
        {
            testChildren.RemoveAt(old);
            if (old < index) index--;
        }
        else
        {
            node.RemoveFromContainer();
            node.container = this;
        }
        testChildren.Insert(index, node);
    }
    public void RemoveChild(FNode node)
    {
        if (!ReferenceEquals(node.container, this)) return;
        testRemoveCalls++;
        testChildren.Remove(node);
        node.container = null;
    }
}

public class FShader { }
public enum TextureWrapMode { Clamp, Repeat }
public class TestTexture { public TextureWrapMode wrapModeV; }
public class FAtlas { public TestTexture texture = new(); }
public class FAtlasElement
{
    public FAtlas atlas = new();
    public Vector2 sourceSize = new(1,1);
    public Vector2 uvBottomLeft, uvTopLeft = new(0,1), uvBottomRight = new(1,0), uvTopRight = new(1,1);
}
public static class Futile
{
    public static readonly AtlasManager atlasManager = new();
    public class AtlasManager
    {
        public bool DoesContainElementWithName(string name) => name == "test-rope" || name == "repeat-rope";
        public FAtlasElement GetElementWithName(string name)
        {
            var element = new FAtlasElement();
            if (name == "repeat-rope") element.atlas.texture.wrapModeV = TextureWrapMode.Repeat;
            return element;
        }
    }
}
public class FSprite : FNode
{
    public FShader? shader;
    public FAtlasElement element = new();
    public float anchorX, anchorY;
    public Color color;
    public string testElementName;
    public FSprite(string elementName = "测试精灵", bool quad = true) => testElementName = elementName;
}
public sealed class TriangleMesh : FSprite
{
    public Vector2[] UVvertices = Array.Empty<Vector2>();
    public Vector2[] vertices = Array.Empty<Vector2>();
    public Color[] verticeColors = Array.Empty<Color>();
    public static TriangleMesh MakeLongMesh(int segments, bool pointyTip, bool customColors, string texture = "Futile_White") =>
        new() { vertices = new Vector2[segments * 4], UVvertices = new Vector2[segments * 4], verticeColors = new Color[segments * 4], element = Futile.atlasManager.GetElementWithName(texture) };
    public void MoveVertice(int index, Vector2 value) => vertices[index] = value;
}
public sealed class RoomPalette { public Color fogColor; }
public sealed class RoomCamera
{
    public Room room = null!;
    public sealed class SpriteLeaser
    {
        public FSprite[]? sprites;
        public bool deleteMeNextFrame;
        public void RemoveAllSpritesFromContainer()
        {
            if (sprites is not null) foreach (var sprite in sprites) sprite?.RemoveFromContainer();
        }
        public void CleanSpritesAndRemove()
        {
            RemoveAllSpritesFromContainer();
            deleteMeNextFrame = true;
        }
    }
}
public class CosmeticSprite
{
    public Room room = null!;
    public bool slatedForDeletetion;
    public virtual void Update(bool eu) { }
    public virtual void Destroy() => slatedForDeletetion = true;
    public virtual void InitiateSprites(RoomCamera.SpriteLeaser leaser, RoomCamera camera) { }
    public virtual void ApplyPalette(RoomCamera.SpriteLeaser leaser, RoomCamera camera, RoomPalette palette) { }
    public virtual void DrawSprites(RoomCamera.SpriteLeaser leaser, RoomCamera camera, float timeStacker, Vector2 camPos) { }
    public void AddToContainer(RoomCamera.SpriteLeaser leaser, RoomCamera camera, object? container) { }
}

namespace Tuanzi.RopeSpear
{
    internal static class RopeSpearPlugin
    {
        internal static readonly TestLog Log = new();
    }

    internal sealed class TestLog
    {
        internal readonly List<string> Messages = new();
        public void LogInfo(object message) => Messages.Add(message?.ToString() ?? string.Empty);
    }
}

namespace RWCustom
{
    public static class Custom
    {
        public static float VecToDeg(Vector2 direction) => (float)(Math.Atan2(direction.x, direction.y) * 180d / Math.PI);
    }
}

namespace UnityEngine
{
    // 仅记录二维平面上的短弧插值；不模拟 Unity 的三维/反向向量 Slerp 细节。
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z = 0f) { this.x = x; this.y = y; this.z = z; }
        public static implicit operator Vector3(Vector2 value) => new(value.x, value.y);
        public static implicit operator Vector2(Vector3 value) => new(value.x, value.y);
        public static Vector3 Slerp(Vector3 from, Vector3 to, float t)
        {
            t = Mathf.Clamp01(t);
            double start = Math.Atan2(from.y, from.x), delta = Math.Atan2(to.y, to.x) - start;
            delta = Math.Atan2(Math.Sin(delta), Math.Cos(delta));
            double fromLength = Math.Sqrt((double)from.x * from.x + (double)from.y * from.y);
            double toLength = Math.Sqrt((double)to.x * to.x + (double)to.y * to.y);
            double length = fromLength + (toLength - fromLength) * t;
            return new Vector3((float)(Math.Cos(start + delta * t) * length), (float)(Math.Sin(start + delta * t) * length));
        }
    }

    public static class Mathf
    {
        public static float Min(float a, float b) => Math.Min(a, b);
        public static float Max(float a, float b) => Math.Max(a, b);
        public static float Clamp01(float value) => Math.Max(0f, Math.Min(1f, value));
    }

    // 数值颜色桩，只记录输出；不执行 Unity 着色器、调色板或 GPU 渲染。
    public struct Color
    {
        public float r, g, b, a;
        public static Color Lerp(Color from, Color to, float t)
        {
            t = Mathf.Clamp01(t);
            return new Color(from.r + (to.r - from.r) * t, from.g + (to.g - from.g) * t,
                from.b + (to.b - from.b) * t, from.a + (to.a - from.a) * t);
        }
        public Color(float r, float g, float b, float a = 1f)
        {
            this.r = r;
            this.g = g;
            this.b = b;
            this.a = a;
        }
    }
}
