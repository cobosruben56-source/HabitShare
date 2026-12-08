namespace HabitShare.UI.Social;

public static class InvitationLaunchStore
{
    private static string? _pendingLink;

    public static event Action<string>? LinkReceived;

    public static void Receive(string? link)
    {
        if (string.IsNullOrWhiteSpace(link))
        {
            return;
        }

        Interlocked.Exchange(ref _pendingLink, link);
        LinkReceived?.Invoke(link);
    }

    public static string? TakePending()
        => Interlocked.Exchange(ref _pendingLink, null);
}
