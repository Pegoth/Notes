namespace Notes.API.Models.Configs;

public class BackupConfig
{
    /// <summary>
    ///     The <see cref="Keep" /> that never deletes a backup.
    /// </summary>
    public const int KeepAll = -1;

    /// <summary>
    ///     How many of the backups made before updates of the database are kept, or <see cref="KeepAll" />. With 0 none is made.
    /// </summary>
    public int? Keep { get; set; }

    public void Validate()
    {
        if (Keep is < 0 and not KeepAll)
            throw new InvalidOperationException($"Backup:Keep must be 0 or more, or {KeepAll} to keep every backup.");
    }
}