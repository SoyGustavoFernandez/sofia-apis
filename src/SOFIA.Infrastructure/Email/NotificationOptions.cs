namespace SOFIA.Infrastructure.Email;

public class NotificationOptions
{
    public const string SectionName = "Notifications";

    // The platform owner's address for new companies and expiry summaries; empty turns those off
    public string OwnerRecipient { get; init; } = string.Empty;

    // Shared secret the daily scheduled task sends; empty keeps the task endpoint closed
    public string TasksKey { get; init; } = string.Empty;

    public const int MinTasksKeyLength = 32;

    public void EnsureValid()
    {
        if (!string.IsNullOrEmpty(TasksKey) && TasksKey.Length < MinTasksKeyLength)
        {
            throw new InvalidOperationException($"CRITICAL: Notifications:TasksKey must be at least {MinTasksKeyLength} characters or empty.");
        }
    }
}
