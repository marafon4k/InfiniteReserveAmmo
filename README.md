# InfiniteReserveAmmo (CS2 / CounterStrikeSharp)

Server-side plugin for CS2 using [CounterStrikeSharp](https://docs.cssharp.dev/) that keeps **reserve ammo** effectively infinite for players **without enabling global infinite ammo** (so grenades/Zeus/healthshot remain finite).

## Features

- Infinite reserve ammo for **magazine-fed firearms** (keeps reserves replenished).
- Explicitly avoids affecting:
  - grenades
  - Zeus (`weapon_taser`)
  - healthshot (`weapon_healthshot`)
  - C4 and melee
- Forces `sv_infinite_ammo 0` on load/map start to prevent global infinite grenades/Zeus side effects.

## Requirements

- CS2 dedicated server (Linux supported)
- Metamod:Source (dev build)
- CounterStrikeSharp (this repo targets **MinimumApiVersion(80)**)
- .NET 8 SDK for building

## Install (server)

Copy the compiled DLL to:

`addons/counterstrikesharp/plugins/InfiniteReserveAmmo/InfiniteReserveAmmo.dll`

Then change map or restart the server.

## Commands

- `css_infammo_debug`  
  Prints debug info about current weapon ammo/reserve values to the server log.

## Build (Windows)

This project references `CounterStrikeSharp.API.dll` from a local CounterStrikeSharp installation:

- `..\addons\counterstrikesharp\api\CounterStrikeSharp.API.dll`

If your setup differs, update `InfiniteReserveAmmo.csproj` `HintPath` accordingly.

Build:

```bash
dotnet build .\InfiniteReserveAmmo.csproj -c Release
```

Output:

`bin/Release/net8.0/InfiniteReserveAmmo.dll`

## Notes

CS2 updates may change how reserve ammo is stored/replicated. If behavior breaks after an update, run `css_infammo_debug` and include the log output when reporting an issue.

