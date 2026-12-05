namespace HabitShare.Core;

/// <summary>
/// Raised after habits are saved so platform heads can react. The Android head
/// uses it to reschedule local reminders; other heads can ignore it.
/// </summary>
public static class HabitEvents
{
    public static event Action<IReadOnlyList<Habit>>? Saved;

    public static void RaiseSaved(IReadOnlyList<Habit> habits) => Saved?.Invoke(habits);
}
