using System;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace QuickLeaveDuty;

public enum ExitFlowPhase
{
    Idle,
    OpeningMenu,
    WaitingForConfirmation,
    Leaving,
}

public enum ExitStatusKind
{
    None,
    Working,
    Success,
    Error,
}

/// <summary>
/// Drives the same UI flow as the player: open the duty menu, press "Leave",
/// then answer the game's confirmation dialog with "Yes".
/// </summary>
public sealed unsafe class ExitDutyController : IDisposable
{
    private const string MenuAddonName = "ContentsFinderMenu";
    private const string ConfirmationAddonName = "SelectYesno";
    private const uint LeaveButtonNodeId = 8;

    private const long MenuOpenTimeoutMs = 5_000;
    private const long TabSwitchDelayMs = 50;
    private const long TabSwitchTimeoutMs = 2_000;
    private const long ConfirmationTimeoutMs = 2_500;
    private const long InitialConfirmationWaitMs = 1_200;
    private const long LeaveTimeoutMs = 30_000;

    private readonly IFramework framework;
    private readonly IGameGui gameGui;
    private readonly IClientState clientState;
    private readonly ICondition condition;
    private readonly IChatGui chatGui;
    private readonly IPluginLog log;
    private readonly Configuration configuration;

    private ExitFlowPhase phase = ExitFlowPhase.Idle;
    private ExitStatusKind statusKind = ExitStatusKind.None;
    private string statusText = "准备就绪。";
    private long deadline;
    private long tabSelectedAt;
    private bool tabSelected;
    private bool fallbackAttempted;
    private uint territoryAtStart;

    public ExitDutyController(
        IFramework framework,
        IGameGui gameGui,
        IClientState clientState,
        ICondition condition,
        IChatGui chatGui,
        IPluginLog log,
        Configuration configuration)
    {
        this.framework = framework;
        this.gameGui = gameGui;
        this.clientState = clientState;
        this.condition = condition;
        this.chatGui = chatGui;
        this.log = log;
        this.configuration = configuration;
        this.framework.Update += this.OnFrameworkUpdate;
    }

    public ExitFlowPhase Phase => this.phase;

    public ExitStatusKind StatusKind => this.statusKind;

    public string StatusText => this.statusText;

    public bool IsBusy => this.phase != ExitFlowPhase.Idle;

    public bool IsInDuty =>
        this.clientState.IsLoggedIn &&
        (this.condition[ConditionFlag.BoundByDuty] ||
         this.condition[ConditionFlag.BoundByDuty56] ||
         this.condition[ConditionFlag.BoundByDuty95]);

    /// <summary>
    /// Starts the exit flow. The actual game UI operations are performed on the
    /// framework update thread.
    /// </summary>
    public bool TryRequestExit()
    {
        if (this.phase != ExitFlowPhase.Idle)
        {
            return false;
        }

        if (!this.TryValidateRequest(out var reason))
        {
            this.SetStatus(reason, ExitStatusKind.Error);
            this.log.Information("Exit request blocked: {Reason}", reason);
            return false;
        }

        AgentInterface* agent = null;
        var agentModule = AgentModule.Instance();
        if (agentModule != null)
        {
            agent = agentModule->GetAgentByInternalId(AgentId.ContentsFinderMenu);
        }

        if (agent == null)
        {
            const string message = "无法打开任务菜单。";
            this.SetStatus(message, ExitStatusKind.Error);
            this.log.Warning(message);
            return false;
        }

        this.territoryAtStart = this.clientState.TerritoryType;
        this.tabSelected = false;
        this.fallbackAttempted = false;
        this.deadline = Environment.TickCount64 + MenuOpenTimeoutMs;
        this.phase = ExitFlowPhase.OpeningMenu;
        this.SetStatus("正在打开任务菜单…", ExitStatusKind.Working);
        this.log.Information("Opening the duty menu for the exit flow.");
        agent->Show();
        return true;
    }

    /// <summary>
    /// Stops an in-progress flow. Once "Yes" has been sent, leaving can no longer
    /// be cancelled from this plugin.
    /// </summary>
    public void Cancel()
    {
        if (this.phase == ExitFlowPhase.Idle)
        {
            this.SetStatus("当前没有正在进行的退出流程。", ExitStatusKind.None);
            return;
        }

        if (this.phase == ExitFlowPhase.Leaving)
        {
            this.SetStatus("退出已经确认，无法取消。", ExitStatusKind.Working);
            return;
        }

        this.phase = ExitFlowPhase.Idle;
        this.SetStatus("已取消退出流程。", ExitStatusKind.None);
        this.log.Information("Duty exit flow cancelled by the player.");
        this.TryCloseMenuIfNoDialog();
    }

    public void Dispose()
    {
        this.framework.Update -= this.OnFrameworkUpdate;
    }

    private void OnFrameworkUpdate(IFramework _)
    {
        if (this.phase == ExitFlowPhase.Idle)
        {
            return;
        }

        try
        {
            this.Advance();
        }
        catch (Exception ex)
        {
            this.log.Error(ex, "The duty exit flow failed with an exception.");
            this.Fail("退出流程发生错误；详情请查看 /xllog。");
        }
    }

    private bool TryValidateRequest(out string reason)
    {
        if (!this.clientState.IsLoggedIn)
        {
            reason = "尚未登录游戏。";
            return false;
        }

        if (this.condition[ConditionFlag.BetweenAreas] || this.condition[ConditionFlag.BetweenAreas51])
        {
            reason = "正在切换区域，请稍后再试。";
            return false;
        }

        if (!this.IsInDuty)
        {
            reason = "当前不在副本中，无法退出副本。";
            return false;
        }

        if (this.condition[ConditionFlag.InCombat])
        {
            reason = "战斗中无法退出副本，请等待战斗结束。";
            return false;
        }

        if (this.condition[ConditionFlag.OccupiedInCutSceneEvent])
        {
            reason = "正在播放过场动画，请稍后再试。";
            return false;
        }

        if (this.IsAddonVisible(ConfirmationAddonName))
        {
            reason = "请先关闭当前打开的确认对话框。";
            return false;
        }

        reason = string.Empty;
        return true;
    }

    private void Advance()
    {
        var now = Environment.TickCount64;
        switch (this.phase)
        {
            case ExitFlowPhase.OpeningMenu:
                this.AdvanceOpeningMenu(now);
                break;

            case ExitFlowPhase.WaitingForConfirmation:
                this.AdvanceConfirmation(now);
                break;

            case ExitFlowPhase.Leaving:
                this.AdvanceLeaving(now);
                break;
        }
    }

    private void AdvanceOpeningMenu(long now)
    {
        if (!this.clientState.IsLoggedIn)
        {
            this.Fail("已从游戏登出，退出流程已取消。");
            return;
        }

        if (!this.IsInDuty)
        {
            this.Complete("已不在副本中。");
            return;
        }

        if (now >= this.deadline)
        {
            this.Fail("未能打开任务菜单，请稍后再试。");
            return;
        }

        var menu = this.gameGui.GetAddonByName(MenuAddonName);
        if (!menu.IsReady || !menu.IsVisible)
        {
            return;
        }

        var menuBase = (AtkUnitBase*)menu.Address;

        // Make sure the "Duty Functions" tab is selected before pressing Leave.
        // The first callback on this addon switches to that tab.
        if (!this.tabSelected)
        {
            FireIntCallback(menuBase, 0, true);
            this.tabSelected = true;
            this.tabSelectedAt = now;
            this.deadline = now + TabSwitchTimeoutMs;
            this.SetStatus("正在定位“退出”按钮…", ExitStatusKind.Working);
            return;
        }

        if (now - this.tabSelectedAt < TabSwitchDelayMs)
        {
            return;
        }

        if (!this.TryTriggerLeave(menuBase, out var usedFallback))
        {
            this.Fail("未能在任务菜单中找到“退出”按钮，请更新插件或游戏后重试。");
            return;
        }

        this.fallbackAttempted = usedFallback;
        this.phase = ExitFlowPhase.WaitingForConfirmation;
        this.deadline = now + InitialConfirmationWaitMs;
        this.SetStatus("已点击“退出”，等待游戏确认框…", ExitStatusKind.Working);
    }

    private void AdvanceConfirmation(long now)
    {
        if (!this.clientState.IsLoggedIn)
        {
            this.Fail("已从游戏登出，退出流程已取消。");
            return;
        }

        if (!this.IsInDuty)
        {
            this.Complete("已退出副本。");
            return;
        }

        var confirmation = this.gameGui.GetAddonByName(ConfirmationAddonName);
        if (confirmation.IsReady && confirmation.IsVisible)
        {
            var selectYesno = (AddonSelectYesno*)confirmation.Address;
            var prompt = selectYesno->PromptText != null
                ? selectYesno->PromptText->NodeText.ToString()
                : string.Empty;

            this.log.Information("Exit confirmation prompt: {Prompt}", prompt);
            if (!ExitPromptMatcher.IsExitDutyPrompt(prompt))
            {
                this.Fail("检测到非退出副本的确认框，已停止自动确认。");
                return;
            }

            if (!FireIntCallback((AtkUnitBase*)selectYesno, 0, true))
            {
                this.Fail("游戏没有接受退出确认。");
                return;
            }

            this.phase = ExitFlowPhase.Leaving;
            this.deadline = now + LeaveTimeoutMs;
            this.SetStatus("已确认退出，正在离开副本…", ExitStatusKind.Working);
            this.log.Information("Confirmed the duty exit; waiting for the zone transition.");
            return;
        }

        if (now < this.deadline)
        {
            return;
        }

        // Fallback for game updates that change the Leave button's node id.
        // This is the same callback sequence used by established Duty plugins.
        if (!this.fallbackAttempted)
        {
            var menu = this.gameGui.GetAddonByName(MenuAddonName);
            if (menu.IsReady && menu.IsVisible)
            {
                this.log.Warning("No confirmation appeared after clicking Leave; trying the menu callback fallback.");
                if (FireIntCallback((AtkUnitBase*)menu.Address, -2, false))
                {
                    this.fallbackAttempted = true;
                    this.deadline = now + ConfirmationTimeoutMs;
                    this.SetStatus("正在发送退出指令…", ExitStatusKind.Working);
                    return;
                }
            }
        }

        this.Fail("已点击“退出”，但未等到确认框，可能未满足退出条件。");
    }

    private void AdvanceLeaving(long now)
    {
        if (!this.clientState.IsLoggedIn)
        {
            this.Fail("已从游戏登出，退出流程已取消。");
            return;
        }

        if (!this.IsInDuty || this.clientState.TerritoryType != this.territoryAtStart)
        {
            this.Complete("已退出副本。");
            return;
        }

        if (now >= this.deadline)
        {
            this.Fail("已确认退出，但等待离开副本超时。请检查游戏是否有未处理的提示。");
        }
    }

    private bool TryTriggerLeave(AtkUnitBase* menu, out bool usedFallback)
    {
        usedFallback = false;

        var button = menu->GetComponentButtonById(LeaveButtonNodeId);
        if (button != null)
        {
            var ownerNode = button->AtkComponentBase.OwnerNode;
            if (ownerNode != null &&
                (ownerNode->AtkResNode.NodeFlags & NodeFlags.Visible) != 0)
            {
                for (var atkEvent = ownerNode->AtkResNode.AtkEventManager.Event;
                     atkEvent != null;
                     atkEvent = atkEvent->NextEvent)
                {
                    if (atkEvent->State.EventType is AtkEventType.MouseClick or AtkEventType.ButtonClick)
                    {
                        var eventType = atkEvent->State.EventType;
                        var eventParam = atkEvent->Param;
                        menu->ReceiveEvent(eventType, (int)eventParam, atkEvent, null);
                        this.log.Information(
                            "Clicked the Leave duty button (node {NodeId}, event {EventType}, param {Param}).",
                            LeaveButtonNodeId,
                            eventType,
                            eventParam);
                        return true;
                    }
                }
            }
        }

        this.log.Warning("The Leave button node is unavailable; using the menu callback fallback.");
        usedFallback = true;
        return FireIntCallback(menu, -2, false);
    }

    private static bool FireIntCallback(AtkUnitBase* addon, int value, bool updateState)
    {
        if (addon == null)
        {
            return false;
        }

        var atkValue = new AtkValue
        {
            Type = AtkValueType.Int,
            Int = value,
        };

        return addon->FireCallback(1, &atkValue, updateState);
    }

    private bool IsAddonVisible(string name)
    {
        var addon = this.gameGui.GetAddonByName(name);
        return addon.IsReady && addon.IsVisible;
    }

    private void TryCloseMenuIfNoDialog()
    {
        if (this.IsAddonVisible(ConfirmationAddonName))
        {
            return;
        }

        var menu = this.gameGui.GetAddonByName(MenuAddonName);
        if (!menu.IsVisible)
        {
            return;
        }

        var agentModule = AgentModule.Instance();
        if (agentModule == null)
        {
            return;
        }

        var agent = agentModule->GetAgentByInternalId(AgentId.ContentsFinderMenu);
        if (agent != null)
        {
            agent->Hide();
        }
    }

    private void Complete(string message)
    {
        this.phase = ExitFlowPhase.Idle;
        this.tabSelected = false;
        this.fallbackAttempted = false;
        this.SetStatus(message, ExitStatusKind.Success);
        this.log.Information("Duty exit flow finished: {Message}", message);

        if (this.configuration.EnableChatNotifications)
        {
            this.chatGui.Print($"一键退出副本：{message}");
        }
    }

    private void Fail(string message)
    {
        this.phase = ExitFlowPhase.Idle;
        this.tabSelected = false;
        this.fallbackAttempted = false;
        this.SetStatus(message, ExitStatusKind.Error);
        this.log.Warning("Duty exit flow failed: {Message}", message);
        this.TryCloseMenuIfNoDialog();

        if (this.configuration.EnableChatNotifications)
        {
            this.chatGui.PrintError($"一键退出副本：{message}");
        }
    }

    private void SetStatus(string message, ExitStatusKind kind)
    {
        this.statusText = message;
        this.statusKind = kind;
    }
}
