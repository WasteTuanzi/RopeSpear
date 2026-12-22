# RopeSpear developer guide

[中文](DeveloperGuide.md)

## 1. Add a dependency

Reference `RopeSpear.dll` and `RopeBase.dll` with Copy Local disabled. Add `tuanzi.ropespear` to your modinfo.json requirements and `[BepInDependency("tuanzi.ropespear")]` to the plugin. All clients must have matching library and item-mod versions.

## 2. Create a custom spear

Subclass RopeSpear. Register your own AbstractObjectType and Fisob, and implement an AbstractSpear whose Realize creates the custom class. Use Fisob.RegisterUnlock for Sandbox availability. See [RopeSpearFisob](../src/RopeSpearFisob.cs) and [RopeSpearAbstract](../src/RopeSpearAbstract.cs).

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

CreateConfig is called when establishing a connection. Return an independent instance. When overriding throw, pickup, update or room transition methods, call the corresponding base implementation to preserve rope lifecycle.

## 3. Configuration

All lengths are in game pixels; a physics tick is approximately 1/40 second.

| Parameter | Purpose |
|---|---|
| MaxLength | Maximum paid-out material, default 420 |
| PayoutSpeed | Payout in pixels/second, default 1200 |
| ReelSpeed | Material recovered per tick, default 26; actual speed depends on collisions and force |
| PullReleaseOver | Extension needed to loosen a stuck spear, default 45 |
| BrakeStrength | Tension braking coefficient, default .45 |
| TipSlideFriction | Contact friction, default .15 |
| TorqueScale | Torque multiplier, default 90 |
| HangStrength | Additional passive spring stiffness, default .015 |
| Thickness / WrapPadding | Collision half-width and clearance, default 1.6/.2 |
| SecondaryGravity / SecondaryDamping / SecondaryMaxSag | Visual sag, damping and maximum depth |
| SecondaryExtraPoints / SecondaryColliderBudget | Visual point and collision budgets |
| MaxWrapPoints / RouteMaxOperations / RouteMaxColliderTests | Corner and route budgets |
| TerrainCollision / CollisionSlopes | Solid and slope collision |
| RopeColor / RopeTextureElement / RopeShader | Long rope tint, optional atlas element and shader |
| RopeTextureRepeatLength | Repeat period in game pixels; zero maps the whole texture once |

For precise field semantics see [RopeTetherConfig](../src/RopeTetherConfig.cs) and its generated XML documentation. Deprecated compatibility fields are not consumed by the current solver.

## 4. Optional textures and shaders

Load an atlas using standard Futile APIs before the connection is created. Use an untrimmed vertical texture: x is across the rope and y is along it. Names should be identical on all clients.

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
    config.RopeShader = decoration.Shader; // Assign a registered FShader.
    return config;
}
```

Use a shader from the game's rainWorld.Shaders dictionary or your own registered Futile FShader. By default the long rope maps the full texture over its rendered arc length; each short decoration segment maps the full texture once. For an element occupying an entire dedicated texture with vertical wrap mode Repeat, set RopeTextureRepeatLength to a positive world-space period. The built-in StandardRopeSpear uses RopeSpearAppearance.BraidedTextureElement and BraidedRepeatLength (12 pixels) as an example. The base API defaults to solid color. Null settings use the default solid-color rendering and shader, and missing atlas elements fall back to solid color. Set long-rope appearance before creating the connection. White tint preserves original texture color.

## 5. Custom sprites

Override SpearSpriteLength to match the rendered shaft and DecorationShaftSpriteIndex to identify the shaft sprite. GroundSlideFriction adds passive ground damping (0..1). Set DecorationStyle.DrapeTail to true to let the idle tail hang toward and clip against terrain, using TailLength (capped at 160 pixels in drape mode). For normal spear sprites call base.DrawSprites. For a custom mesh, call InitializeRopeDecoration after sprite initialization, RefreshRopeDecorationContainer after adding the sprites to their container, and DrawRopeDecoration after your custom draw logic (useSpriteVibration: false). These hooks manage the short decorative rope.

## 6. Lifecycle and multiplayer

The protected Tether may be null when there is no active connection. IsActive indicates a live connection, HasCurrentRoute indicates an accepted route, and RouteSuspended indicates temporary route failure. Events include Attached, AnchorPulled, ReelStarted, Returned, ConnectionBroken and TipForce. Update physics from the simulation update.

The Rain Meadow adapter automatically recognizes RopeSpear subclasses through its remote factory. Your custom item's Fisobs serialization and online object registration remain necessary, including when spawning dynamically. Normally add the abstract entity, register it online, then realize it in the room. The owner simulates the rope; remote clients replay snapshots. Appearance is provided by each client's item configuration.

## 7. Compose instead of inheriting

For non-spear objects use [RopeHandle](../src/RopeHandle.cs) and [RopeTether](../src/RopeTether.cs). See the [standalone example](../examples/ExampleRopeAttachment.cs). Assign TipAnchor to your actual world-space attachment point; begin after the actual pose is committed, call Update once per tick, and dispose when picked up, removed or transferred. For custom remote objects, register a disposable factory with RopeSyncBridge.RegisterRemoteFactory and use the adapter or your own transport.

