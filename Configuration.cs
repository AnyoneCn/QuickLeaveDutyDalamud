using System;
using Dalamud.Configuration;

namespace QuickLeaveDuty;

[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;

    public bool HideMainWindowAfterTrigger { get; set; } = true;

    public bool EnableChatNotifications { get; set; } = true;

    public bool OpenMainWindowOnLoad { get; set; } = false;

    public void Save()
    {
        Plugin.PluginInterface.SavePluginConfig(this);
    }
}
