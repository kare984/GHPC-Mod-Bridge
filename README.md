# GHPC Mod Bridge

[简体中文](README.zh-CN.md) · [Download 0.1.0](https://github.com/kare984/GHPC-Mod-Bridge/releases/download/v0.1.0/GHPC-Mod-Bridge-0.1.0.zip) · [Release notes](CHANGELOG.md) · [Report a problem](https://github.com/kare984/GHPC-Mod-Bridge/issues)

**GHPC Mod Bridge** is a MelonLoader plugin for *Gunner, HEAT, PC!* that helps community mods run together. It loads before vehicle mods, checks the installed versions and applies matching fixes in memory. Your original mod files stay on disk.

**No T-72 mod is required.** Download this plugin on its own or update it independently. The [revised T-72B3A 0.2.38 full ZIP](https://github.com/kare984/GHPC-T72B3A/releases/tag/v0.2.38) includes the same 0.1.0 plugin. If you already installed its `Plugins` folder, you are all set. Keep one copy at `Bin/Plugins/GHPCModBridge.dll` and keep the newer version when updating the vehicle.

## Install or update

1. Close GHPC. Install [MelonLoader](https://github.com/LavaGang/MelonLoader/releases) and the dependencies of your chosen mods.
2. Get **`GHPC-Mod-Bridge-0.1.0.zip`** from [Releases](https://github.com/kare984/GHPC-Mod-Bridge/releases/tag/v0.1.0). The same full package works for new installations and upgrades.
3. Merge the archive's `Plugins` folder into the `Bin` folder that contains `GHPC.exe`. Keep one copy of **`Bin/Plugins/GHPCModBridge.dll`**. A copy in `Mods` loads too late.
4. Start GHPC and open **`Bin/UserData/GHPCModBridge.txt`**. The report updates at the main menu and as you enter and leave missions. No preference changes are required.

To remove it, close GHPC and move its DLL outside both `Plugins` and `Mods`.

## What it checks

| Where | What the plugin does |
| --- | --- |
| XM8, Fulda Expansion 1989, GHPC Combat Overhaul, M1A1 Abrams, MinHud, T-90M | Adapts supported calls and fields to the tested build of GHPC. |
| Fulda, Challenger 2 TES, Puma | Coordinates initialization and skips duplicate fixes when an older B3A build already provides them. |
| Type 59, HJ-9, CanadianLeopards | Defers mission spawner lookups and guards against repeated conversions and early voice setup. |
| Fulda and M1A1 | Resolves initial rack conflicts while retaining the mod's ammunition total. |
| Puma, Leopard 2A7HU, M1 Trophy, Fulda | Handles model references, Direct3D 11 mesh reads and scene unload order. |
| XUnity and HarmonyX | Avoids duplicate initialization and font loading for matching versions. |

The plugin also checks stale material, light, hatch and after-action references left after a vehicle is replaced. It does not install missing dependencies or guarantee compatibility across every version and mission.

## Checks and troubleshooting

Tested on Windows with Direct3D 11, GHPC `0.1.0-alpha+20261222` and MelonLoader `0.7.1`. Checks included the plugin alone, 28 community mods without either T-72 package, an older B3A build, and 30 mods including both current vehicle packages. In the 28-mod setup the showcase loaded 59 vehicles on both visits. A separate mission check used Target Tango.

The report is in Chinese. **本轮兼容处理** lists actions taken and **运行时错误摘要** lists errors reported by the game or other mods. An entry in the second section can have a cause outside the plugin. The original MelonLoader log remains available.

Before restarting, keep the report and `Bin/MelonLoader/Latest.log`. For an issue, include the game and loader versions, relevant mod versions, mission and steps to reproduce. Remove usernames, private paths and unrelated configuration from any excerpts you share.

## Build

With the .NET 8 SDK installed, open PowerShell in the repository root. Point `-Bin` to your own game directory with MelonLoader installed.

```powershell
.\build.ps1 -Bin "D:\Games\Gunner HEAT PC\Bin"
```

The output is `Staging/GHPCModBridge.dll`. Game and loader assemblies are read from your local installation and stay there. No vehicle package is required to compile the plugin.

An unofficial community project by **KARE**.
