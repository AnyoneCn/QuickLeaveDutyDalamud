using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;

namespace QuickLeaveDuty.Windows;

public sealed class ConfigWindow : Window, IDisposable
{
    private readonly Configuration configuration;

    public ConfigWindow(Plugin plugin)
        : base(
            "一键退出副本 · 设置###QuickLeaveDutyConfig",
            ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoScrollbar |
            ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.AlwaysAutoResize)
    {
        this.configuration = plugin.Configuration;
        var scale = ImGuiHelpers.GlobalScale;
        this.SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(400.0f * scale, 200.0f * scale),
            MaximumSize = new Vector2(400.0f * scale, 600.0f * scale),
        };
        this.AllowPinning = false;
    }

    public void Dispose()
    {
    }

    public override void Draw()
    {
        var hide = this.configuration.HideMainWindowAfterTrigger;
        if (ImGui.Checkbox("触发后隐藏主窗口", ref hide))
        {
            this.configuration.HideMainWindowAfterTrigger = hide;
            this.configuration.Save();
        }

        ImGui.TextWrapped("通过插件窗口或聊天命令开始退出后，自动关闭此主窗口。");
        ImGui.Spacing();

        var notifications = this.configuration.EnableChatNotifications;
        if (ImGui.Checkbox("在聊天框显示结果", ref notifications))
        {
            this.configuration.EnableChatNotifications = notifications;
            this.configuration.Save();
        }

        ImGui.TextWrapped("退出成功或失败时发送一条聊天消息，方便主窗口隐藏后查看。");
        ImGui.Spacing();

        var openOnLoad = this.configuration.OpenMainWindowOnLoad;
        if (ImGui.Checkbox("加载插件时显示主窗口", ref openOnLoad))
        {
            this.configuration.OpenMainWindowOnLoad = openOnLoad;
            this.configuration.Save();
        }

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.TextWrapped("插件只会在副本内操作。战斗中、过场动画中或区域切换时会提示稍后再试。");
        ImGui.Spacing();

        if (ImGui.Button("恢复默认设置"))
        {
            this.configuration.HideMainWindowAfterTrigger = true;
            this.configuration.EnableChatNotifications = true;
            this.configuration.OpenMainWindowOnLoad = false;
            this.configuration.Save();
        }
    }
}
