using Notes.Persistence.Models.Enums;

namespace Notes.API.Models.Responses.Mcp.Enums;

/// <summary>
///     What a version did, for AI apps: <see cref="VersionChangeKind" /> without the changes that aren't shown.
/// </summary>
public enum VersionKind
{
    Created  = VersionChangeKind.Created,
    Edited   = VersionChangeKind.Edited,
    Deleted  = VersionChangeKind.Deleted,
    Restored = VersionChangeKind.Restored
}