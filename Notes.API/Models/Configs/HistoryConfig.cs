namespace Notes.API.Models.Configs;

public class HistoryConfig
{
    /// <summary>
    ///     How many note versions a user keeps. The latest version of a note that isn't deleted is kept beyond this.
    /// </summary>
    public int? KeepVersions { get; set; }

    /// <summary>
    ///     Edits of one session within this many minutes of its last version of a note update that version instead of adding one.
    /// </summary>
    public int? MergeWithinMinutes { get; set; }

    public void Validate()
    {
        if (KeepVersions is <= 0)
            throw new InvalidOperationException("History:KeepVersions must be a positive integer.");

        if (MergeWithinMinutes is < 0)
            throw new InvalidOperationException("History:MergeWithinMinutes can't be negative.");
    }
}