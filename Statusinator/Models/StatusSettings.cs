namespace Statusinator.Models;

public sealed record StatusSettings(
    List<string> Components,
    bool NotificationsEnabled,
    bool LaunchAtLogin)
{
    public static StatusSettings Default => new(
        ["Actions", "Pull Requests", "Git Operations"],
        NotificationsEnabled: true,
        LaunchAtLogin: true);
}
