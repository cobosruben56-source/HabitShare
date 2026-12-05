namespace HabitShare.Core;

public interface IHabitStore
{
    IReadOnlyList<Habit> Load();

    void Save(IEnumerable<Habit> habits);
}
