namespace HabitShare.Core;

/// <summary>
/// A habit, its schedule, and the dates on which it was completed.
/// Missing values are filled in by <see cref="HabitService.EnsureDefaults"/> so
/// data written by older versions keeps loading.
/// </summary>
public sealed class Habit
{
    /// <summary>Stable identifier used for reminders and history lookups.</summary>
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string Reason { get; set; } = string.Empty;

    /// <summary>
    /// Scheduled weekdays as a bitmask: bit 0 = Monday … bit 6 = Sunday.
    /// </summary>
    public int ScheduleMask { get; set; } = HabitService.EveryDayMask;

    /// <summary>
    /// Legacy single reminder time from older versions, in <c>HH:mm</c> format.
    /// <see cref="HabitService.EnsureDefaults"/> moves it into <see cref="ReminderTimes"/>.
    /// </summary>
    public string? ReminderTime { get; set; }

    /// <summary>Up to three daily reminder times in <c>HH:mm</c> format.</summary>
    public List<string> ReminderTimes { get; set; } = [];

    /// <summary>Archived habits keep their history but leave the main list.</summary>
    public bool IsArchived { get; set; }

    /// <summary>
    /// Whether accepted friends can see this habit and its progress. Habits are
    /// shared by default; turn this off to keep the habit only on this device.
    /// Turning it off also removes the habit from friends on the next sync.
    /// </summary>
    public bool ShareWithFriends { get; set; } = true;

    /// <summary>The first day the habit existed, in <c>yyyy-MM-dd</c> format.</summary>
    public string CreatedDate { get; set; } = string.Empty;

    /// <summary>
    /// Set when the habit is deleted. The record stays local and in the cloud as
    /// a tombstone so the deletion reaches other devices instead of the habit
    /// being uploaded again by a device that was offline.
    /// </summary>
    public DateTimeOffset? DeletedAt { get; set; }

    /// <summary>
    /// Last local change, used to merge habits between the phone and the PC.
    /// Older data is stamped from its creation date on load.
    /// </summary>
    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>Dates in <c>yyyy-MM-dd</c> format.</summary>
    public HashSet<string> CompletedDates { get; set; } = [];

    /// <summary>Optional journal note per completed or skipped day, keyed by <c>yyyy-MM-dd</c>.</summary>
    public Dictionary<string, string> Notes { get; set; } = [];
}
