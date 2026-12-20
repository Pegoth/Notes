using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using Notes.API.Models.Responses.Sync.Sub;

namespace Notes.API.Models.Requests.Sync.Sub;

/// <summary>
///     The full state of a dashboard, not a diff. Validated per change by the sync service, so one invalid change doesn't fail the push.
/// </summary>
[ValidateNever]
public class DashboardChangeData
{
    public required Guid Id { get; set; }

    /// <summary>
    ///     The server revision this change is based on. Null for a dashboard the client created.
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
    ///     1 to 12. Ignored for deletes.
    /// </summary>
    public required int Columns { get; set; }

    /// <summary>
    ///     1 to 12. Ignored for deletes.
    /// </summary>
    public required int Rows { get; set; }

    /// <summary>
    ///     At most 10 000, each page and note once. Items of notes the user doesn't have are dropped. Ignored for deletes.
    /// </summary>
    public required List<DashboardItemData> Items { get; set; }
}
