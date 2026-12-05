using System.Text.Json;

namespace HabitShare.Core;

/// <summary>Stores habits as JSON in the application's private data folder.</summary>
public sealed class HabitStore : IHabitStore
{
    private readonly string _filePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "HabitShare",
        "habits.json");

    public string FilePath => _filePath;

    public List<Habit> Load()
    {
        if (!File.Exists(_filePath))
        {
            return [];
        }

        var json = File.ReadAllText(_filePath);
        var habits = JsonSerializer.Deserialize(json, HabitJsonContext.Default.ListHabit)
            ?? throw new InvalidDataException($"Habit data in '{_filePath}' is empty or invalid.");

        var migrated = false;
        foreach (var habit in habits)
        {
            migrated |= HabitService.EnsureDefaults(habit);
        }

        // Persist identifiers and defaults added by this version.
        if (migrated)
        {
            Save(habits);
        }

        return habits;
    }

    IReadOnlyList<Habit> IHabitStore.Load() => Load();

    public void Save(IEnumerable<Habit> habits)
    {
        var list = habits.ToList();
        foreach (var habit in list)
        {
            HabitService.EnsureDefaults(habit);
        }

        var directory = Path.GetDirectoryName(_filePath)
            ?? throw new InvalidOperationException("Could not determine the habit data directory.");

        Directory.CreateDirectory(directory);

        var temporaryPath = _filePath + ".tmp";
        File.WriteAllText(temporaryPath,
            JsonSerializer.Serialize(list, HabitJsonContext.Default.ListHabit));

        // Keep one previous generation so an accidental wipe is recoverable.
        if (File.Exists(_filePath))
        {
            File.Copy(_filePath, _filePath + ".bak", overwrite: true);
        }

        File.Move(temporaryPath, _filePath, overwrite: true);

        HabitEvents.RaiseSaved(list);
    }
}
