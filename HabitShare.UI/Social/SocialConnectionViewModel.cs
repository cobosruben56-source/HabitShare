using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace HabitShare.UI.Social;

public sealed partial class SocialConnectionViewModel : ObservableObject
{
    private readonly Func<SocialConnectionViewModel, bool, Task> _respond;

    public SocialConnectionViewModel(
        FriendConnection connection,
        Func<SocialConnectionViewModel, bool, Task> respond)
    {
        Connection = connection;
        _respond = respond;
    }

    public FriendConnection Connection { get; }
    public string Username => Connection.Username;
    public string StatusLabel => Connection.Status switch
    {
        "accepted" => "Friend",
        _ when Connection.IsIncoming => "Wants to connect",
        _ => "Request sent"
    };
    public bool IsAccepted => Connection.Status == "accepted";
    public bool IsPendingIncoming => Connection.Status == "pending" && Connection.IsIncoming;
    public bool HasSharedHabits => Habits.Count > 0;
    public bool HasNoSharedHabits => IsAccepted && !HasSharedHabits;
    public ObservableCollection<SocialHabitViewModel> Habits { get; } = [];

    public void AddHabit(SocialHabitViewModel habit)
    {
        Habits.Add(habit);
        OnPropertyChanged(nameof(HasSharedHabits));
        OnPropertyChanged(nameof(HasNoSharedHabits));
    }

    [RelayCommand]
    private Task Accept() => _respond(this, true);

    [RelayCommand]
    private Task Decline() => _respond(this, false);
}
