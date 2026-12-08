namespace HabitShare.UI.Social;

/// <summary>Read-only row for a habit shared by a friend.</summary>
public sealed record FriendHabitItem(
    string OwnerName,
    string Name,
    string Reason,
    string ScheduleLabel,
    string CompletionLabel,
    int CompletionRate,
    string StreakLabel,
    string UpdatedLabel)
{
    public bool HasReason => !string.IsNullOrWhiteSpace(Reason);
}
