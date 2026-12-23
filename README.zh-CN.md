# GHPC Mod Bridge 社区模组共存插件

[English](README.md) · [下载 0.1.0 完整包](https://github.com/kare984/GHPC-Mod-Bridge/releases/download/v0.1.0/GHPC-Mod-Bridge-0.1.0.zip) · [更新记录](CHANGELOG.md) · [问题反馈](https://github.com/kare984/GHPC-Mod-Bridge/issues)

**GHPC Mod Bridge** 在载具模组之前启动，检查当前安装的社区模组，在内存中处理已知冲突。磁盘上的原模组文件保持不变。

**无需安装任何 T-72。** 想单独使用或更新共存插件，直接下载上面的完整包。[T-72B3A 0.2.38 修订完整包](https://github.com/kare984/GHPC-T72B3A/releases/tag/v0.2.38) 已附带相同的 0.1.0 插件，安装时若已合并 `Plugins`，无需再装一次。两种方式都只保留一份 `Bin/Plugins/GHPCModBridge.dll`。更新载具时请保留较新版插件。

## 安装与更新

1. 退出游戏。确认已安装 [MelonLoader](https://github.com/LavaGang/MelonLoader/releases) 和各社区模组要求的前置依赖。
2. 从 [发布页](https://github.com/kare984/GHPC-Mod-Bridge/releases/tag/v0.1.0) 下载 **`GHPC-Mod-Bridge-0.1.0.zip`**。首次安装和更新使用同一份完整包。
3. 把压缩包里的 `Plugins` 文件夹合并到 `GHPC.exe` 所在的 `Bin`。最终只保留一份 **`Bin/Plugins/GHPCModBridge.dll`**。放到 `Mods` 会错过载具模组加载前的处理时机。
4. 启动后查看 **`Bin/UserData/GHPCModBridge.txt`**。进入主菜单、加载和退出关卡时，插件会更新报告。无需手动修改配置。

要停用插件，退出游戏后把这个 DLL 移到 `Plugins` 和 `Mods` 之外。

## 适配范围

| 涉及模组 | 处理内容 |
| --- | --- |
| XM8、Fulda Expansion 1989、GHPC Combat Overhaul、M1A1 Abrams、MinHud、T-90M | 将已核对的旧接口调用和字段适配到测试版游戏。 |
| Fulda、Challenger 2 TES、Puma | 协调加载顺序。旧版 B3A 已提供相同处理时自动跳过。 |
| Type 59、HJ-9、CanadianLeopards | 延后任务菜单中生成器的查询时机，处理重复改装和语音初始化问题。 |
| Fulda、M1A1 | 处理初始弹架冲突，保留原有配弹总数。 |
| Puma、Leopard 2A7HU、M1 Trophy、Fulda | 处理模型引用、Direct3D 11 网格读取和场景退出顺序。 |
| XUnity、HarmonyX | 在匹配版本中跳过重复初始化和重复字体加载。 |

插件还会检查车辆替换后遗留的材质、灯组、舱门和战后回放引用。未识别的版本可能跳过对应处理。插件不会补装依赖，也无法保证任意模组组合和所有任务都没有报错。

## 测试和排查

测试环境为 Windows、Direct3D 11、GHPC `0.1.0-alpha+20261222`、MelonLoader `0.7.1`。测试覆盖插件单装、28 个社区模组且不装两套 T-72、搭配旧版 B3A、同时安装两套新车包共 30 个模组。28 个社区模组的组合连续两次进入展示场都加载了 59 辆车，也进入了 Target Tango 任务。

报告中，**本轮兼容处理** 记录插件实际执行了哪些操作。**运行时错误摘要** 收集游戏和模组上报的错误，其中也可能有其他原因产生的报错。原始日志仍然保留。

遇到问题请先保存报告和 `Bin/MelonLoader/Latest.log`，再重新启动。反馈时附上游戏、加载器和相关模组的版本、任务名称及复现步骤。公开日志片段前请删去用户名、本地路径和无关配置。

## 从源码编译

安装 .NET 8 SDK，在仓库根目录打开 PowerShell，把示例路径换成本机装有 MelonLoader 的游戏目录。

```powershell
.\build.ps1 -Bin "D:\Games\Gunner HEAT PC\Bin"
```

编译产物为 `Staging/GHPCModBridge.dll`。编译时从本机读取游戏和加载器依赖，编译本插件无需安装任何载具包。

由 **KARE** 制作的非官方社区项目。
