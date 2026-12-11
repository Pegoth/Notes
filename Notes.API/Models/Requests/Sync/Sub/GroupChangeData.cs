using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace Notes.API.Models.Requests.Sync.Sub;

/// <summary>
///     The full state of a group, not a diff. Validated per change by the sync service, so one invalid change doesn't fail the push.
/// </summary>
[ValidateNever]
public class GroupChangeData
{
    public required Guid Id { get; set; }

    /// <summary>
    ///     The server revision this change is based on. Null for a group the client created.
    /// </summary>
    public long? BaseRevision { get; set; }

    public required bool Deleted { get; set; }

    /// <summary>
    ///     1 to 100 characters, not blank, without control characters. Ignored for deletes.
    /// </summary>
    public required string Name { get; set; }

    /// <summary>
    ///     1 to 256 base62 characters (<c>[0-9A-Za-z]</c>), compared ordinally. Ignored for deletes.
    /// </summary>
    public required string SortKey { get; set; }

    /// <summary>
    ///     The group's notes are left out of the home page and the All widget.
    /// </summary>
    public required bool HiddenFromHome { get; set; }
}