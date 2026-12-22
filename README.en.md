# RopeSpear and RopeBase

[中文说明](README.md) · [Developer guide](docs/DeveloperGuide.en.md) · [Chinese developer guide](docs/DeveloperGuide.md)

![RopeSpear](mod/thumbnail.png)

A retractable rope spear for Rain World and a reusable library for custom weapons and other physical objects.

## Gameplay

Throw the spear, then press pickup to reel it in. The rope hangs under gravity when slack, wraps around solid terrain and slopes, and applies force and torque to the spear. It can break after sustained jamming. The included spear is available from the Sandbox item selection and demonstrates a warm-brown braided texture with a fixed 12-pixel repeat period. The developer API defaults to solid color.

## Choose an API

| Assembly | Use |
|---|---|
| RopeSpear.dll | Extend the ready-made spear with custom properties and visuals. Includes a Sandbox item and optional Rain Meadow adapter. |
| RopeBase.dll | Compose a rope with any PhysicalObject using RopeHandle and RopeTether. No Fisobs or Rain Meadow dependency in the assembly itself. |

The namespace is `Tuanzi.RopeSpear`. Both libraries emit XML documentation for IDE IntelliSense.

```csharp
using Tuanzi.RopeSpear;
using UnityEngine;

public sealed class MySpear : RopeSpear
{
    public MySpear(AbstractPhysicalObject apo, World world) : base(apo, world) { }

    protected override RopeTetherConfig CreateConfig()
    {
        var config = base.CreateConfig();
        config.MaxLength = 500f;
        config.ReelSpeed = 30f;
        config.RopeColor = Color.white;
        return config;
    }
}
```

See the [developer guide](docs/DeveloperGuide.en.md) for registration, configuration, textures, shaders, custom sprites, events and multiplayer. A standalone library example is provided in [examples/ExampleRopeAttachment.cs](examples/ExampleRopeAttachment.cs).

## Build from source

Use a .NET SDK supporting .NET Framework 4.8 projects. Install Rain World, Fisobs and Rain Meadow locally for compilation. Rain Meadow is optional at runtime. Use the installed game and mod DLLs; they are not distributed here.

```powershell
dotnet build RopeSpear.csproj -c Release -p:RainWorldDir="D:/SteamLibrary/steamapps/common/Rain World"
dotnet build examples/RopeBaseConsumer.csproj -c Release -p:RainWorldDir="D:/SteamLibrary/steamapps/common/Rain World"
dotnet run --project tests/RopeSpear.OfflineTests.csproj -c Release
```

Override `FisobsDll` and `RainMeadowDll` if the Workshop libraries are located elsewhere. The offline test project targets .NET 10 and uses game API stubs. Build output is in `artifacts/bin` including both DLLs and XML docs. Install both DLLs into the mod's plugins directory along with the contents of `mod/`, or build with `-p:DeployToGame=true`.

## Multiplayer

The Rain Meadow adapter targets 0.1.17.1. The owner simulates the rope; remote clients replay snapshots. All players need matching versions of the library and dependent item mods. Real two-client testing remains pending.

## License

The code and original documentation are licensed under the [MIT License](LICENSE). The cover depicts Rain World gameplay; game imagery and third-party assets remain the property of their respective owners.

