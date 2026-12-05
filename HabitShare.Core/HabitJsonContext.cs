using System.Text.Json.Serialization;

namespace HabitShare.Core;

/// <summary>Source-generated JSON metadata so persistence works with Android trimming/AOT.</summary>
[JsonSerializable(typeof(List<Habit>))]
[JsonSourceGenerationOptions(WriteIndented = true)]
internal partial class HabitJsonContext : JsonSerializerContext;
