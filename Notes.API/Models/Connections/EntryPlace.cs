namespace Notes.API.Models.Connections;

/// <summary>
///     Where checklist entries go: before or after an entry, at its level, or at the end of an entry's sub-entries. Without any, at the end of the checklist.
/// </summary>
public sealed record EntryPlace(Guid? BeforeEntryId, Guid? AfterEntryId, Guid? ParentEntryId);
