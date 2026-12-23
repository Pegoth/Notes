namespace Notes.API.Models.Configs;

public class SyncConfig
{
    /// <summary>
    ///     Below this nearly every keystroke would be a sync of its own, and a few open pages would reach the rate limit of their user.
    /// </summary>
    public const int MinSendAfterMilliseconds = 250;

    /// <summary>
    ///     The pages sync every minute anyway.
    /// </summary>
    public const int MaxSendAfterMilliseconds = 60_000;

    /// <summary>
    ///     How long after its last edit a page sends its changes. The pages learn it with every pull.
    /// </summary>
    public int? SendAfterMilliseconds { get; set; }

    public void Validate()
    {
        if (SendAfterMilliseconds is < MinSendAfterMilliseconds or > MaxSendAfterMilliseconds)
            throw new InvalidOperationException($"Sync:SendAfterMilliseconds must be from {MinSendAfterMilliseconds} to {MaxSendAfterMilliseconds}.");
    }
}
