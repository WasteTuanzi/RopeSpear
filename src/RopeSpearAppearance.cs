using UnityEngine;

namespace Tuanzi.RopeSpear;

/// <summary>内置绳矛可复用的暖棕色绞股绳样式。第三方可选择使用，也可继续使用纯色或自定义贴图。</summary>
public static class RopeSpearAppearance
{
    /// <summary>参考魔王秃鹫尾线的暖棕色基色，长绳仍受房间雾色影响。</summary>
    public static readonly Color VultureWireColor = new(0.65f, 0.45f, 0.29f);

    /// <summary>本插件注册的独立 Futile 绞股纹理名称。</summary>
    public const string BraidedTextureElement = "Tuanzi_RopeSpear_Braided";

    /// <summary>每个完整纹理在长绳上覆盖的游戏像素数。</summary>
    public const float BraidedRepeatLength = 12f;

    internal static void RegisterTexture()
    {
        if (Futile.atlasManager.DoesContainElementWithName(BraidedTextureElement)) return;
        const int width = 16, height = 32;
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapModeU = TextureWrapMode.Clamp,
            wrapModeV = TextureWrapMode.Repeat
        };
        var colors = new Color[width * height];
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            float u = (x + 0.5f) / width;
            float v = (y + 0.5f) / height;
            // Two continuous diagonal twists per tile, with a narrow dark groove
            // and a subtle cylindrical highlight across the rope.
            float twist = 0.5f + 0.5f * Mathf.Cos(2f * Mathf.PI * (v * 2f + u * 0.65f));
            float groove = Mathf.Pow(twist, 7f);
            float lighting = 0.82f + 0.18f * Mathf.Sin(u * Mathf.PI);
            float shade = lighting * (1f - groove * 0.52f);
            colors[y * width + x] = new Color(shade, shade, shade, 1f);
        }
        texture.SetPixels(colors);
        texture.Apply(false, true);
        Futile.atlasManager.LoadAtlasFromTexture(BraidedTextureElement, texture, false);
    }
}

/// <summary>内置沙盒绳索矛，演示基础类的贴图和棕色样式。</summary>
public sealed class StandardRopeSpear : RopeSpear
{
    private readonly RopeSpearDecorationStyle appearance = new()
    {
        HalfWidth = 0.66f,
        TailLength = 68f,
        DrapeTail = true,
        Color = RopeSpearAppearance.VultureWireColor,
        TextureElement = RopeSpearAppearance.BraidedTextureElement
    };

    public StandardRopeSpear(AbstractPhysicalObject abstractPhysicalObject, World world)
        : base(abstractPhysicalObject, world) { }

    protected override RopeSpearDecorationStyle DecorationStyle => appearance;
    protected override float GroundSlideFriction => 0.32f;

    protected override RopeTetherConfig CreateConfig()
    {
        var config = base.CreateConfig();
        config.MaxLength = 680f;
        config.RopeColor = RopeSpearAppearance.VultureWireColor;
        config.RopeTextureElement = RopeSpearAppearance.BraidedTextureElement;
        config.RopeTextureRepeatLength = RopeSpearAppearance.BraidedRepeatLength;
        return config;
    }
}
