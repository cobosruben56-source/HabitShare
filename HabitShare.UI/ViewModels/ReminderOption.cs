namespace HabitShare.UI.ViewModels;

/// <summary>A selectable reminder time. <see cref="Value"/> is <c>HH:mm</c> or null for off.</summary>
public sealed record ReminderOption(string Label, string? Value);
