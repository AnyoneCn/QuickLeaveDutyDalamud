using System;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using QuickLeaveDuty.Windows;

namespace QuickLeaveDuty;

public sealed class Plugin : IDalamudPlugin
{
    private const string PrimaryCommand = "/qld";
    private const string AliasCommand = "/leaveduty";

    [PluginService]
    internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;

    [PluginService]
    internal static ICommandManager CommandManager { get; private set; } = null!;

    [PluginService]
    internal static IClientState ClientState { get; private set; } = null!;

    [PluginService]
    internal static ICondition Condition { get; private set; } = null!;

    [PluginService]
    internal static IChatGui ChatGui { get; private set; } = null!;

    [PluginService]
    internal static IGameGui GameGui { get; private set; } = null!;

    [PluginService]
    internal static IFramework Framework { get; private set; } = null!;

    [PluginService]
    internal static IPluginLog Log { get; private set; } = null!;

    private readonly WindowSystem windowSystem = new("QuickLeaveDuty");
    private readonly MainWindow mainWindow;
    private readonly ConfigWindow configWindow;
    private readonly bool primaryCommandRegistered;
    private readonly bool aliasCommandRegistered;

    public Plugin()
    {
        this.Configuration = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        this.ExitController = new ExitDutyController(
            Framework,
            GameGui,
            ClientState,
            Condition,
            ChatGui,
            Log,
            this.Configuration);

        this.mainWindow = new MainWindow(this);
        this.configWindow = new ConfigWindow(this);
        this.windowSystem.AddWindow(this.mainWindow);
        this.windowSystem.AddWindow(this.configWindow);

        PluginInterface.UiBuilder.Draw += this.windowSystem.Draw;
        PluginInterface.UiBuilder.OpenConfigUi += this.ToggleConfigUi;
        PluginInterface.UiBuilder.OpenMainUi += this.ToggleMainUi;

        this.primaryCommandRegistered = CommandManager.AddHandler(PrimaryCommand, this.CreateCommandInfo());
        this.aliasCommandRegistered = CommandManager.AddHandler(AliasCommand, this.CreateCommandInfo());
        if (!this.primaryCommandRegistered)
        {
            Log.Warning("The primary command {Command} is already registered; the main window is still available.", PrimaryCommand);
        }

        if (!this.aliasCommandRegistered)
        {
            Log.Warning("The alias command {Command} is already registered; it was skipped.", AliasCommand);
        }

        if (this.Configuration.OpenMainWindowOnLoad)
        {
            this.mainWindow.IsOpen = true;
        }

        Log.Information("QuickLeaveDuty loaded.");
        if (this.Configuration.EnableChatNotifications)
        {
            ChatGui.Print("一键退出副本：/qld 立即退出，/qld window 打开窗口，/qld help 查看用法。");
        }
    }

    public Configuration Configuration { get; }

    public ExitDutyController ExitController { get; }

    public void Dispose()
    {
        PluginInterface.UiBuilder.Draw -= this.windowSystem.Draw;
        PluginInterface.UiBuilder.OpenConfigUi -= this.ToggleConfigUi;
        PluginInterface.UiBuilder.OpenMainUi -= this.ToggleMainUi;

        if (this.primaryCommandRegistered)
        {
            CommandManager.RemoveHandler(PrimaryCommand);
        }

        if (this.aliasCommandRegistered)
        {
            CommandManager.RemoveHandler(AliasCommand);
        }

        this.windowSystem.RemoveAllWindows();
        this.ExitController.Dispose();

        this.mainWindow.Dispose();
        this.configWindow.Dispose();

        Log.Information("QuickLeaveDuty unloaded.");
    }

    public void ToggleMainUi()
    {
        this.mainWindow.Toggle();
    }

    public void ToggleConfigUi()
    {
        this.configWindow.Toggle();
    }

    private CommandInfo CreateCommandInfo()
    {
        return new CommandInfo(this.OnCommand)
        {
            HelpMessage = "退出当前副本，或在副本外显示主窗口。用法：/qld [window|config|cancel|help]",
        };
    }

    private void OnCommand(string command, string arguments)
    {
        var argument = arguments.Trim();
        if (argument.Length == 0 ||
            argument.Equals("leave", StringComparison.OrdinalIgnoreCase) ||
            argument.Equals("exit", StringComparison.OrdinalIgnoreCase))
        {
            if (this.ExitController.TryRequestExit())
            {
                if (this.Configuration.HideMainWindowAfterTrigger)
                {
                    this.mainWindow.IsOpen = false;
                }
            }
            else
            {
                var message = this.ExitController.IsBusy
                    ? "退出流程正在进行中。"
                    : this.ExitController.StatusText;
                ChatGui.PrintError($"一键退出副本：{message}");
            }

            return;
        }

        switch (argument.ToLowerInvariant())
        {
            case "window":
            case "ui":
                this.ToggleMainUi();
                break;

            case "config":
            case "settings":
                this.ToggleConfigUi();
                break;

            case "cancel":
                this.ExitController.Cancel();
                ChatGui.Print($"一键退出副本：{this.ExitController.StatusText}");
                break;

            case "help":
                this.PrintHelp();
                break;

            default:
                ChatGui.PrintError("一键退出副本：未知参数。用法：/qld [window|config|cancel|help]");
                break;
        }
    }

    private void PrintHelp()
    {
        ChatGui.Print("一键退出副本：");
        ChatGui.Print("  /qld —— 立即退出当前副本");
        ChatGui.Print("  /qld window —— 打开或关闭主窗口");
        ChatGui.Print("  /qld config —— 打开或关闭设置窗口");
        ChatGui.Print("  /qld cancel —— 取消尚未确认的退出流程");
    }
}
