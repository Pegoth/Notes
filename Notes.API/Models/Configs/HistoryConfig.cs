namespace Notes.API.Models.Configs;

public class HistoryConfig
{
    /// <summary>
    ///     The <see cref="KeepVersions" /> that never deletes a version.
    /// </summary>
    public const int KeepAll = -1;

    /// <summary>
    ///     How many versions a user keeps, or <see cref="KeepAll" />. A version holds what was changed in one go, however much that is.
    /// </summary>
    public int? KeepVersions { get; set; }

    /// <summary>
    ///     Changes of one session within this many minutes of its last one are added to the user's newest version instead of making another.
    /// </summary>
    public int? MergeWithinMinutes { get; set; }

    public void Validate()
    {
        if (KeepVersions is < 1 and not KeepAll)
            throw new InvalidOperationException($"History:KeepVersions must be 1 or more, or {KeepAll} to keep every version.");

        if (MergeWithinMinutes is < 0)
            throw new InvalidOperationException("History:MergeWithinMinutes can't be negative.");
    }
}