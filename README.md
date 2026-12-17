# 一键退出副本（QuickLeaveDuty）

一个轻量的 Dalamud 插件：在副本内点击一次按钮，或输入 `/qld`，自动完成游戏原本的
“按 U 打开任务菜单 → 退出 → 在确认框中选择‘是’”流程。

## 在线插件库

在线插件库位于 GitHub：[AnyoneCn/QuickLeaveDutyDalamud](https://github.com/AnyoneCn/QuickLeaveDutyDalamud)。

在游戏内输入 `/xlsettings`，进入“实验性”或“测试版”设置，在“自定义插件库”中添加以下地址并保存：

```text
https://raw.githubusercontent.com/AnyoneCn/QuickLeaveDutyDalamud/master/pluginmaster.json
```

然后打开 `/xlplugins`，搜索“一键退出副本”并安装。插件清单同时提供安装、测试与更新下载地址。

## 功能

- 主窗口提供醒目的“退出副本”按钮。
- `/qld` 直接在当前副本内触发退出。
- 支持 `/leaveduty` 别名。
- 不发送模拟键鼠输入，不使用内存补丁；通过 Dalamud API 与游戏原生界面事件完成操作。
- 游戏确认框的文字不属于“退出副本”时，插件停止自动确认，避免误点其他确认框。
- 只会在满足条件时操作：在副本内、不在战斗中、不在过场动画中、不在区域切换中，并且没有已打开的确认框。
- 退出失败或超时的原因会显示在主窗口、聊天框（可关闭）和 `/xllog` 中。

插件不会绕过游戏的退出规则、惩罚计时或投票机制。它会按下与玩家相同的“退出”按钮并确认“是”，
不会代替玩家发起“放弃任务投票”或点击其他功能按钮。

## 预构建包

在线库中的 `releases/QuickLeaveDuty-1.0.0.zip` 是已经构建好的 Dalamud API 15 插件包
（包含 `QuickLeaveDuty.dll`、`QuickLeaveDuty.json` 和 `QuickLeaveDuty.deps.json`）。
`pluginmaster.json` 指向这个发布包。本地构建后，输出目录中的 `QuickLeaveDuty\latest.zip`
也是同样的插件包。

## 使用

插件加载后，可以使用以下任一方式：

1. 在聊天框输入 `/qld`：立即开始退出当前副本。
2. 在 `/xlplugins` 中打开本插件的**主界面**，点击“退出副本”按钮。
3. 输入 `/qld window` 打开主窗口，再点击按钮。

默认情况下，开始退出后主窗口会自动隐藏；成功或失败结果会显示在聊天框。可在“设置”中修改。

### 命令

| 命令 | 作用 |
| --- | --- |
| `/qld` | 立即退出当前副本 |
| `/qld window` | 打开或关闭主窗口 |
| `/qld config` | 打开或关闭设置窗口 |
| `/qld cancel` | 取消尚未确认的退出流程 |
| `/qld help` | 在聊天框显示帮助 |
| `/leaveduty` | `/qld` 的别名 |

## 退出流程与失败处理

1. 检查角色状态和副本条件。
2. 通过 `AgentId.ContentsFinderMenu` 打开 `ContentsFinderMenu`。
3. 切换到“任务内功能”页，向“退出”按钮发送游戏自身的点击事件。
4. 等待并检查 `SelectYesno` 的提示文本，然后确认“是”。
5. 等待离开副本，状态恢复为就绪。

如果按钮的节点编号在游戏更新后发生变化，会使用任务菜单的备用回调继续；如果仍未出现确认框，
流程会超时退出并给出提示。不同客户端语言会比对不同的退出提示关键词。

若提示“当前不在副本中”“战斗中无法退出副本”“未能打开任务菜单”等，按提示处理后再试即可。
更详细的原因会写入 Dalamud 日志，可使用 `/xllog` 查看。

## 构建

需要：

- .NET 10 SDK
- 已安装并可启动的 Dalamud（XIVLauncher 或 XIVLauncherCN）

在项目目录运行：

```powershell
dotnet build -c Release
```

默认会从 `%APPDATA%\XIVLauncher\addon\Hooks\dev` 读取 Dalamud 程序集；如果标准路径不存在，
项目会自动尝试 XIVLauncherCN 的 `%APPDATA%\XIVLauncherCN\addon\Hooks\dev`。也可以手动设置：

```powershell
$env:DALAMUD_HOME = "$env:APPDATA\XIVLauncherCN\addon\Hooks\dev"
dotnet build -c Release
```

构建结果位于 `bin\Release\`，其中有 `QuickLeaveDuty.dll`、配套的 `QuickLeaveDuty.json`，
以及可直接分发的 `QuickLeaveDuty\latest.zip`。将新的 zip 放入 `releases\` 后，
同步更新 `pluginmaster.json` 中的 `AssemblyVersion`、下载链接和 `LastUpdate` 即可完成在线库更新。

### 作为开发插件加载

1. 保持游戏运行，在聊天框输入 `/xlsettings`。
2. 在 Experimental / 开发工具中找到 Dev Plugin Locations，加入
   `...\QuickLeaveDuty\bin\Release\QuickLeaveDuty.dll` 的完整路径。
3. 输入 `/xlplugins` → Dev Tools → Installed Dev Plugins，启用“一键退出副本”。
4. 输入 `/qld` 测试。

## 实现说明

- 插件服务通过 `[PluginService]` 注入，主要使用 `IFramework`、`IGameGui`、`IClientState`、
  `ICondition`、`IChatGui` 和 `IPluginLog`。
- 界面操作在 `IFramework.Update` 中推进，避免在界面回调中随意调用原生函数。
- 原生界面结构来自 FFXIVClientStructs，使用的入口包括 `AgentModule`、`AtkUnitBase`、
  `AtkComponentButton`、`AtkEvent` 和 `AddonSelectYesno`。
- 备用 `-2` 任务菜单回调的顺序参考了 AutoDuty 的 `ExitDutyHelper` 实现。

游戏大版本更新后，原生界面节点或回调可能改变。若出现失败，请先查看 `/xllog`；
通常更新 FFXIVClientStructs / Dalamud 后再调整节点编号即可。

## 参考

- [Dalamud](https://github.com/goatcorp/Dalamud)
- [FFXIVClientStructs](https://github.com/aers/FFXIVClientStructs)
- [AutoDuty — ExitDutyHelper](https://github.com/ffxivcode/AutoDuty/blob/master/AutoDuty/Helpers/ExitDutyHelper.cs)
- [FFXIV UI Guide — Leaving a Duty](https://na.finalfantasyxiv.com/uiguide/party/party-how/party_exit.html)

## 许可

MIT
