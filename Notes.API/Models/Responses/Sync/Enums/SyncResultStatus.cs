namespace Notes.API.Models.Responses.Sync.Enums;

public enum SyncResultStatus
{
    /// <summary>
    ///     The change was applied, or changed nothing. The result carries the server entity, unless a delete found no row.
    /// </summary>
    Applied,

    /// <summary>
    ///     The entity changed on the server since the change's base revision. The result carries the server entity.
    /// </summary>
    Conflict,

    /// <summary>
    ///     The change is invalid or its id belongs to someone else. Retrying it unchanged gives the same result.
    /// </summary>
    Rejected
}