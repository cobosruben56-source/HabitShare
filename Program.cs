using System.Text;
using HabitShare.Core;
using HabitShare.Core.Localization;

// The console demo is a developer tool and intentionally stays in English.
Localizer.Instance.UseLanguageWithoutSaving(Localizer.English);

var store = new HabitStore();
var habits = store.Load().ToList();

Console.OutputEncoding = Encoding.UTF8;
Console.WriteLine("HabitShare");
Console.WriteLine("Build a routine. Celebrate the progress. Share what inspires you.");

while (true)
{
    Console.WriteLine();
    Console.WriteLine("1. View my habits");
    Console.WriteLine("2. Add a habit");
    Console.WriteLine("3. Check in or undo today");
    Console.WriteLine("4. Habit details, history and notes");
    Console.WriteLine("5. Create a share card");
    Console.WriteLine("6. Exit");
    Console.Write("Choose an option: ");

    switch (Console.ReadLine()?.Trim())
    {
        case "1":
            ShowHabits(habits);
            break;
        case "2":
            AddHabit(habits, store);
            break;
        case "3":
            CheckIn(habits, store);
            break;
        case "4":
            ShowDetails(habits, store);
            break;
        case "5":
            CreateShareCard(habits);
            break;
        case "6":
            Console.WriteLine("Keep showing up. See you next time!");
            return;
        default:
            Console.WriteLine("Please choose a number from 1 to 6.");
            break;
    }
}

static void ShowHabits(IReadOnlyList<Habit> habits)
{
    var active = habits.Where(habit => !habit.IsArchived && habit.DeletedAt is null).ToList();
    if (active.Count == 0)
    {
        Console.WriteLine("No habits yet. Add one to start your journey.");
        return;
    }

    Console.WriteLine();
    Console.WriteLine("YOUR HABITS");
    for (var index = 0; index < active.Count; index++)
    {
        var habit = active[index];
        var doneToday = HabitService.IsCompletedToday(habit);
        var (weekDone, weekTarget) = HabitService.GetWeekProgress(habit);
        Console.WriteLine($"{index + 1}. {habit.Name} — {(doneToday ? "done today" : HabitService.IsDueToday(habit) ? "due today" : "rest day")}");
        if (!string.IsNullOrWhiteSpace(habit.Reason))
        {
            Console.WriteLine($"   {habit.Reason}");
        }

        Console.WriteLine($"   {HabitService.GetScheduleLabel(habit)} · streak {HabitService.GetStreak(habit)} · best {HabitService.GetBestStreak(habit)} · {weekDone}/{weekTarget} this week");
        if (HabitService.HasReminders(habit))
        {
            Console.WriteLine($"   Reminders: {HabitService.GetReminderLabel(habit)}");
        }
    }

    var archived = habits.Count(habit => habit.IsArchived && habit.DeletedAt is null);
    if (archived > 0)
    {
        Console.WriteLine($"({archived} archived habit(s) hidden.)");
    }
}

static void AddHabit(List<Habit> habits, IHabitStore store)
{
    Console.Write("Habit name: ");
    var name = Console.ReadLine()?.Trim();
    if (string.IsNullOrWhiteSpace(name))
    {
        Console.WriteLine("A habit needs a name.");
        return;
    }

    Console.Write("Why is this habit important to you? (optional) ");
    var reason = Console.ReadLine()?.Trim() ?? string.Empty;

    Console.Write("Repeat on which days? 1=Mon … 7=Sun, comma separated, or Enter for every day: ");
    var dayInput = Console.ReadLine()?.Trim();
    var mask = HabitService.EveryDayMask;
    if (!string.IsNullOrWhiteSpace(dayInput))
    {
        mask = 0;
        foreach (var part in dayInput.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (!int.TryParse(part, out var day) || day < 1 || day > 7)
            {
                Console.WriteLine($"\"{part}\" isn't a valid day. Use 1-7.");
                return;
            }

            mask |= 1 << (day - 1);
        }
    }

    Console.Write("Daily reminder times (HH:mm, comma separated, up to 3, or Enter for none): ");
    var reminderInput = Console.ReadLine()?.Trim();
    var reminders = new List<string?>();
    if (!string.IsNullOrWhiteSpace(reminderInput))
    {
        foreach (var part in reminderInput.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (!HabitService.TryParseReminder(part, out var time))
            {
                Console.WriteLine($"\"{part}\" isn't a valid time. Use HH:mm, for example 07:30.");
                return;
            }

            reminders.Add(time.ToString("HH:mm"));
        }
    }

    if (reminders.Distinct(StringComparer.Ordinal).Count() > HabitService.MaxReminders)
    {
        Console.WriteLine($"You can set up to {HabitService.MaxReminders} reminders.");
        return;
    }

    var reminderTimes = HabitService.NormalizeReminderTimes(reminders);

    var habit = new Habit
    {
        Name = name,
        Reason = reason,
        ScheduleMask = mask,
        ReminderTimes = reminderTimes.ToList(),
        CreatedDate = HabitService.TodayKey
    };
    HabitService.EnsureDefaults(habit);
    habits.Add(habit);
    store.Save(habits);
    Console.WriteLine($"Added \"{name}\" ({HabitService.GetScheduleLabel(habit)}). Small steps count!");
}

static void CheckIn(List<Habit> habits, IHabitStore store)
{
    var active = habits.Where(habit => !habit.IsArchived && habit.DeletedAt is null).ToList();
    if (active.Count == 0)
    {
        Console.WriteLine("Add a habit before checking in.");
        return;
    }

    ShowHabitChoices(active, "Which habit?");
    if (!int.TryParse(Console.ReadLine(), out var choice) || choice < 1 || choice > active.Count)
    {
        Console.WriteLine("That isn't a valid habit number.");
        return;
    }

    var habit = active[choice - 1];
    if (HabitService.IsCompletedToday(habit))
    {
        HabitService.UndoCheckIn(habit);
        store.Save(habits);
        Console.WriteLine($"Removed today's check-in for \"{habit.Name}\".");
        return;
    }

    if (!HabitService.IsScheduledOn(habit, HabitService.Today))
    {
        Console.WriteLine($"\"{habit.Name}\" isn't scheduled today, so it can't be marked done.");
        return;
    }

    HabitService.CheckIn(habit);
    store.Save(habits);
    Console.WriteLine($"Nice work! \"{habit.Name}\" is now at a {HabitService.GetStreak(habit)}-day streak.");
}

static void ShowDetails(List<Habit> habits, IHabitStore store)
{
    var active = habits.Where(habit => !habit.IsArchived && habit.DeletedAt is null).ToList();
    if (active.Count == 0)
    {
        Console.WriteLine("Add a habit first.");
        return;
    }

    ShowHabitChoices(active, "Which habit do you want to look at?");
    if (!int.TryParse(Console.ReadLine(), out var choice) || choice < 1 || choice > active.Count)
    {
        Console.WriteLine("That isn't a valid habit number.");
        return;
    }

    var habit = active[choice - 1];
    Console.WriteLine();
    Console.WriteLine(habit.Name.ToUpperInvariant());
    Console.WriteLine($"Schedule: {HabitService.GetScheduleLabel(habit)} · Reminders: {HabitService.GetReminderLabel(habit)}");
    Console.WriteLine($"Streak: {HabitService.GetStreak(habit)} · Best: {HabitService.GetBestStreak(habit)} · Check-ins: {HabitService.GetTotalCheckIns(habit)} · 30 days: {HabitService.GetCompletionRate(habit)}%");

    var monthly = HabitService.GetMonthlySuccessRates(habit);
    if (monthly.Count > 0)
    {
        Console.WriteLine("Monthly success:");
        foreach (var month in monthly)
        {
            var rate = month.HasData ? $"{month.Rate}% ({month.Done}/{month.Scheduled})" : "no scheduled days yet";
            Console.WriteLine($"  {month.Label}: {rate}");
        }
    }

    var today = HabitService.Today;
    Console.Write("Last 14 days: ");
    for (var offset = 13; offset >= 0; offset--)
    {
        var date = today.AddDays(-offset);
        var marker = HabitService.IsCompletedOn(habit, date)
            ? "x"
            : HabitService.IsScheduledOn(habit, date) ? "." : "·";
        Console.Write(marker);
    }

    Console.WriteLine("  (x done, . missed, · rest day)");

    var note = HabitService.GetNote(habit, today);
    Console.WriteLine($"Today's note: {(string.IsNullOrWhiteSpace(note) ? "(none)" : note)}");

    Console.Write("Toggle a day? Enter a date (yyyy-MM-dd) or press Enter to skip: ");
    var dateInput = Console.ReadLine()?.Trim();
    if (string.IsNullOrEmpty(dateInput))
    {
        return;
    }

    if (!HabitService.TryParseDate(dateInput, out var selected))
    {
        Console.WriteLine("That isn't a valid date.");
        return;
    }

    if (selected > today)
    {
        Console.WriteLine("Future days can't be checked in yet.");
        return;
    }

    if (!HabitService.IsCompletedOn(habit, selected) && !HabitService.IsScheduledOn(habit, selected))
    {
        Console.WriteLine($"{HabitService.FormatDate(selected)} isn't scheduled for this habit, so it can't be marked done.");
        return;
    }

    if (HabitService.IsCompletedOn(habit, selected))
    {
        HabitService.UndoCheckIn(habit, selected);
        Console.WriteLine($"Removed the check-in for {HabitService.FormatDate(selected)}.");
    }
    else
    {
        HabitService.CheckIn(habit, selected);
        Console.WriteLine($"Checked in for {HabitService.FormatDate(selected)}.");
    }

    Console.Write("Add a note for that day? (optional) ");
    var newNote = Console.ReadLine()?.Trim();
    if (!string.IsNullOrWhiteSpace(newNote))
    {
        HabitService.SetNote(habit, selected, newNote);
    }

    store.Save(habits);
}

static void CreateShareCard(IReadOnlyList<Habit> habits)
{
    var active = habits.Where(habit => !habit.IsArchived && habit.DeletedAt is null).ToList();
    if (active.Count == 0)
    {
        Console.WriteLine("Add a habit before creating a share card.");
        return;
    }

    ShowHabitChoices(active, "Choose habits to include (comma-separated numbers, or A for all):");
    var input = Console.ReadLine()?.Trim();
    if (string.Equals(input, "A", StringComparison.OrdinalIgnoreCase))
    {
        PrintShareCard(active);
        return;
    }

    var selections = (input ?? string.Empty)
        .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
    var selectedIndexes = new HashSet<int>();
    foreach (var selection in selections)
    {
        if (!int.TryParse(selection, out var number) || number < 1 || number > active.Count)
        {
            Console.WriteLine($"\"{selection}\" isn't a valid habit number. No share card was created.");
            return;
        }

        selectedIndexes.Add(number - 1);
    }

    if (selectedIndexes.Count == 0)
    {
        Console.WriteLine("Choose at least one habit to share.");
        return;
    }

    PrintShareCard(selectedIndexes.OrderBy(index => index).Select(index => active[index]));
}

static void PrintShareCard(IEnumerable<Habit> habits)
{
    Console.WriteLine();
    Console.WriteLine(HabitService.BuildShareCard(habits));
    Console.WriteLine("Copy this card and share it wherever you like.");
}

static void ShowHabitChoices(IReadOnlyList<Habit> habits, string prompt)
{
    for (var index = 0; index < habits.Count; index++)
    {
        Console.WriteLine($"{index + 1}. {habits[index].Name}");
    }

    Console.WriteLine(prompt);
    Console.Write("> ");
}
