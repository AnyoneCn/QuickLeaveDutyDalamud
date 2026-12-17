using System;

namespace QuickLeaveDuty;

/// <summary>
/// Recognizes the game's localized "leave duty?" confirmation prompt.
/// Markers intentionally cover the strings used by the supported game clients.
/// </summary>
internal static class ExitPromptMatcher
{
    private static readonly string[] ExitMarkers =
    [
        "退出",
        "离脱",
        "leave",
        "verlassen",
        "quitter",
        "コンテンツ",
        "abandonar",
        "sair",
        "나가",
        "퇴장",
    ];

    public static bool IsExitDutyPrompt(string? prompt)
    {
        if (string.IsNullOrWhiteSpace(prompt))
        {
            return false;
        }

        foreach (var marker in ExitMarkers)
        {
            if (prompt.Contains(marker, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
