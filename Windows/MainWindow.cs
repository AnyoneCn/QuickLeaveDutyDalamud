using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;

namespace QuickLeaveDuty.Windows;

public sealed class MainWindow : Window, IDisposable
{
    private static readonly Vector4 InDutyColor = new(0.45f, 0.88f, 0.58f, 1.0f);
    private static readonly Vector4 NotInDutyColor = new(0.64f, 0.68f, 0.74f, 1.0f);
    private static readonly Vector4 WorkingColor = new(0.94f, 0.80f, 0.45f, 1.0f);
    private static readonly Vector4 SuccessColor = new(0.45f, 0.88f, 0.58f, 1.0f);
    private static readonly Vector4 ErrorColor = new(0.96f, 0.46f, 0.42f, 1.0f);
    private static readonly Vector4 NeutralColor = new(0.68f, 0.72f, 0.78f, 1.0f);
    private static readonly Vector4 ButtonColor = new(0.58f, 0.18f, 0.17f, 1.0f);
    private static readonly Vector4 ButtonHoveredColor = new(0.70f, 0.25f, 0.23f, 1.0f);
    private static readonly Vector4 ButtonActiveColor = new(0.45f, 0.12f, 0.11f, 1.0f);

    private readonly Plugin plugin;

    public MainWindow(Plugin plugin)
        : base(
            "一键退出副本##QuickLeaveDutyMain",
            ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoScrollbar |
            ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.AlwaysAutoResize)
    {
        this.plugin = plugin;
        var scale = ImGuiHelpers.GlobalScale;
        this.SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(400.0f * scale, 240.0f * scale),
            MaximumSize = new Vector2(400.0f * scale, 600.0f * scale),
        };
        this.AllowPinning = false;
        this.BgAlpha = 0.97f;
    }

    public void Dispose()
    {
    }

    public override void Draw()
    {
        var scale = ImGuiHelpers.GlobalScale;
        var flow = this.plugin.ExitController;
        var inDuty = flow.IsInDuty;

        this.DrawColoredText(inDuty ? InDutyColor : NotInDutyColor, inDuty ? "● 当前在副本中" : "○ 当前不在副本中");
        this.DrawStatus(flow.StatusKind, flow.StatusText);
        ImGui.Separator();
        ImGui.TextWrapped("点击后会自动打开任务菜单、选择“退出”，并在游戏的确认框中选择“是”。");
        ImGui.Spacing();

        var busy = flow.IsBusy;
        if (busy)
        {
            ImGui.BeginDisabled();
        }

        ImGui.PushStyleColor(ImGuiCol.Button, ButtonColor);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, ButtonHoveredColor);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, ButtonActiveColor);
        var clicked = ImGui.Button(
            busy ? "正在退出…" : "退出副本",
            new Vector2(ImGui.GetContentRegionAvail().X, 46.0f * scale));
        ImGui.PopStyleColor(3);

        if (busy)
        {
            ImGui.EndDisabled();
        }

        if (clicked)
        {
            if (flow.TryRequestExit() && this.plugin.Configuration.HideMainWindowAfterTrigger)
            {
                this.IsOpen = false;
            }
        }

        ImGui.Spacing();
        ImGui.TextDisabled("聊天命令：/qld 立即退出 · /qld window 打开窗口");
        ImGui.Separator();

        if (ImGui.Button("设置"))
        {
            this.plugin.ToggleConfigUi();
        }

        ImGui.SameLine();
        if (ImGui.Button("关闭"))
        {
            this.IsOpen = false;
        }
    }

    private void DrawStatus(ExitStatusKind kind, string text)
    {
        var color = kind switch
        {
            ExitStatusKind.Working => WorkingColor,
            ExitStatusKind.Success => SuccessColor,
            ExitStatusKind.Error => ErrorColor,
            _ => NeutralColor,
        };

        this.DrawColoredText(color, $"状态：{text}");
    }

    private void DrawColoredText(Vector4 color, string text)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, color);
        ImGui.TextWrapped(text);
        ImGui.PopStyleColor();
    }
}
