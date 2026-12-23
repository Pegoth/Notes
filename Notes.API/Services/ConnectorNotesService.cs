using Notes.API.Models.Connections;
using Notes.API.Models.Requests.Mcp.Sub;
using Notes.API.Models.Requests.Sync.Sub;
using Notes.API.Models.Responses.Mcp;
using Notes.API.Models.Responses.Mcp.Sub;
using Notes.API.Models.Responses.Sync.Sub;
using Notes.API.Utils;
using Notes.Persistence.Models;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Services;

/// <summary>
///     What AI apps do with notes and their checklist entries. Whether they may use a tool at all is checked before, the groups are checked here.
/// </summary>
public class ConnectorNotesService(ConnectorStore store)
{
    private const string NoteChanged = "The note changed since you read it. Read it again with get_note, then make the change to its current content.";

    private static NoteChangedResponse ToChanged(NoteData note, Guid[]? entryIds = null)
        => new()
        {
            NoteId   = note.Id,
            Title    = note.Title,
            Revision = note.Revision,
            EntryIds = entryIds
        };

    #region Limits
    public const int MaxNotesPerPage      = 50;
    public const int MaxPreviewCharacters = 200;
    public const int MaxContentCharacters = 40_000;
    public const int MaxContentEntries    = 500;
    #endregion

    #region Reading
    /// <summary>
    ///     Finds the notes that contain every word of the query.
    /// </summary>
    public async Task<NoteListResponse> Search
    (
        string?           query,
        string?           group,
        NoteType?         type,
        bool              recentFirst,
        int               offset,
        int               limit,
        CancellationToken cancellationToken
    )
    {
        var words = SearchText.GetWords(query);
        var notes = await store.GetNotes(cancellationToken);
        if (group is not null)
        {
            var groupId = ConnectorStore.ParseGroup(group);
            if (groupId is {} id)
                await store.GetGroup(id, false, cancellationToken);

            notes = notes.Where(n => n.GroupId == groupId).ToList();
        }

        notes = notes.Where(n => (type is null || n.Type == type) && Matches(n, words)).ToList();
        if (recentFirst)
            notes = notes.OrderByDescending(n => n.UpdatedAt).ToList();

        offset = Math.Max(0, offset);
        var page = notes.Skip(offset).Take(Math.Clamp(limit, 1, MaxNotesPerPage)).ToList();
        return new()
        {
            Notes = page.Select(n => ToSummary(n, words)).ToArray(),
            Total = notes.Count,
            NextOffset = offset + page.Count < notes.Count
                             ? offset + page.Count
                             : null
        };
    }

    public async Task<NoteResponse> Get(Guid id, int offset, CancellationToken cancellationToken)
    {
        var note   = await store.GetNote(id, false, cancellationToken);
        var access = await store.GetAccess(cancellationToken);
        return new()
        {
            Id      = note.Id,
            Title   = note.Title,
            Type    = note.Type,
            GroupId = note.GroupId,
            GroupName = note.GroupId is {} groupId
                            ? (await store.GetGroup(groupId, false, cancellationToken)).Name
                            : null,
            Pinned    = note.Pinned,
            CanChange = access.CanWrite(note.GroupId),
            SharedBy  = GetSender(note),
            ReadOnly = note.ReceivedShare is { CanEdit: false }
                           ? true
                           : null,
            SharedWithOthers = await store.IsSharedWithOthers(note, cancellationToken)
                                   ? true
                                   : null,
            Revision  = note.Revision,
            CreatedAt = note.CreatedAt,
            UpdatedAt = note.UpdatedAt,
            Content   = GetContent(note.Text, SyncMaps.ToItemData(note), offset)
        };
    }

    /// <summary>
    ///     A page of a note's content.
    /// </summary>
    /// <param name="text">The text of a text note.</param>
    /// <param name="items">The entries of a checklist, or null for a text note.</param>
    /// <param name="offset">The first character or entry of the page.</param>
    public static ContentData GetContent(string? text, List<ChecklistItemData>? items, int offset)
    {
        offset = Math.Max(0, offset);
        if (items is null)
        {
            text ??= "";
            var start = Math.Min(offset, text.Length);
            var end   = Math.Min(text.Length, start + MaxContentCharacters);
            if (end < text.Length && char.IsHighSurrogate(text[end - 1]))
                end--;

            return new()
            {
                Text  = text[start..end],
                Total = text.Length,
                NextOffset = end < text.Length
                                 ? end
                                 : null
            };
        }

        var entries    = ChecklistEdits.Flatten(items).ToList();
        var page       = new List<EntryData>();
        var characters = 0;
        foreach (var (item, depth) in entries.Skip(offset))
        {
            characters += item.Text.Length;
            if (page.Count == MaxContentEntries || page.Count > 0 && characters > MaxContentCharacters)
                break;

            page.Add(new()
            {
                Id      = item.Id,
                Depth   = depth,
                Checked = item.Checked,
                Text    = item.Text
            });
        }

        return new()
        {
            Entries = page.ToArray(),
            Total   = entries.Count,
            NextOffset = offset + page.Count < entries.Count
                             ? offset + page.Count
                             : null
        };
    }

    private static bool Matches(NoteDbo note, string[] words)
    {
        if (words.Length == 0)
            return true;

        var text = SearchText.Fold(string.Join('\n', note.Entries.Select(e => e.Text).Prepend(note.Text ?? "").Prepend(note.Title)));
        return words.All(w => text.Contains(w, StringComparison.Ordinal));
    }

    /// <summary>
    ///     Who the user got the note from, or null for their own notes.
    /// </summary>
    private static string? GetSender(NoteDbo note)
        => note.ReceivedShare is {} received
               ? received.Owner?.UserName ?? received.OwnerName
               : null;

    private static NoteSummaryData ToSummary(NoteDbo note, string[] words)
    {
        var items = SyncMaps.ToItemData(note);

        // Without words the preview is the start, so the rest of a long checklist isn't needed
        var text = items is null
                       ? note.Text ?? ""
                       : ChecklistEdits.ToText(items,
                                               words.Length == 0
                                                   ? MaxPreviewCharacters * 2
                                                   : int.MaxValue);

        return new()
        {
            Id        = note.Id,
            Title     = note.Title,
            Type      = note.Type,
            GroupId   = note.GroupId,
            Pinned    = note.Pinned,
            SharedBy  = GetSender(note),
            UpdatedAt = note.UpdatedAt,
            Preview   = SearchText.GetPreview(text, words, MaxPreviewCharacters),
            Entries = items is null
                          ? null
                          : note.Entries.Count,
            CheckedEntries = items is null
                                 ? null
                                 : note.Entries.Count(e => e.Checked)
        };
    }
    #endregion

    #region Notes
    /// <summary>
    ///     Adds a note at the top of the unpinned ones, as the app does.
    /// </summary>
    public async Task<NoteChangedResponse> Create(string? title, string? text, NewEntryData[]? entries, string? group, CancellationToken cancellationToken)
    {
        if (text is not null && entries is not null)
            throw new ConnectorException("Give either text (for a text note) or entries (for a checklist), not both.");

        var groupId = group is null
                          ? null
                          : ConnectorStore.ParseGroup(group);

        await store.CheckTarget(groupId, cancellationToken);

        Guid[]? entryIds = null;
        var items = entries is null
                        ? null
                        : ChecklistEdits.Build(entries, out entryIds);

        var order = await store.GetNoteOrder(false, cancellationToken);
        var note = await store.TryPushNote(new()
                                           {
                                               Id      = Guid.CreateVersion7(),
                                               Deleted = false,
                                               GroupId = groupId,
                                               Type = items is null
                                                          ? NoteType.Text
                                                          : NoteType.Checklist,
                                               Title = CleanTitle(title),
                                               Text = items is null
                                                          ? ChecklistEdits.CleanText(text)
                                                          : null,
                                               Items   = items,
                                               SortKey = SortKeys.GetBetween(null, order.Select(n => n.SortKey)),
                                               Pinned  = false
                                           },
                                           cancellationToken);

        return ToChanged(note!, entryIds);
    }

    /// <summary>
    ///     Replaces a part of a text note.
    /// </summary>
    public async Task<NoteChangedResponse> Replace(Guid id, string oldText, string newText, bool replaceAll, CancellationToken cancellationToken)
    {
        oldText = ChecklistEdits.CleanText(oldText);
        newText = ChecklistEdits.CleanText(newText);
        if (oldText.Length == 0)
            throw new ConnectorException("The old text is empty. Use update_note to write into an empty note.");

        return ToChanged(await store.EditNote(id,
                                              change =>
                                              {
                                                  var text  = GetText(change);
                                                  var first = text.IndexOf(oldText, StringComparison.Ordinal);
                                                  if (first < 0)
                                                      throw new ConnectorException("The note doesn't contain the old text. It must match exactly, with its formatting tags and line breaks. Read the note again with get_note.");

                                                  if (!replaceAll && text.IndexOf(oldText, first + 1, StringComparison.Ordinal) >= 0)
                                                      throw new ConnectorException("The note contains the old text more than once. Give more of the text around it, or set replaceAll.");

                                                  change.Text = text.Replace(oldText, newText, StringComparison.Ordinal);
                                              },
                                              cancellationToken));
    }

    /// <summary>
    ///     Changes the title, the whole text, or both, unless the note changed since the AI read it.
    /// </summary>
    public async Task<NoteChangedResponse> Update(Guid id, long revision, string? title, string? text, CancellationToken cancellationToken)
    {
        if (title is null && text is null)
            throw new ConnectorException("Give a new title, a new text, or both.");

        var note   = await store.GetNote(id, true, cancellationToken);
        var change = ConnectorStore.ToChange(note);
        if (change.BaseRevision != revision)
            throw new ConnectorException(NoteChanged);

        if (title is not null)
            change.Title = CleanTitle(title);

        if (text is not null)
        {
            GetText(change);
            change.Text = ChecklistEdits.CleanText(text);
        }

        ConnectorStore.CheckContent(note, change);
        return ToChanged(await store.TryPushNote(change, cancellationToken) ?? throw new ConnectorException(NoteChanged));
    }

    /// <summary>
    ///     Moves a note to a group, pins it, or puts it next to another note.
    /// </summary>
    public async Task<NoteChangedResponse> Organize
    (
        Guid              id,
        string?           group,
        bool?             pinned,
        Guid?             beforeNoteId,
        Guid?             afterNoteId,
        CancellationToken cancellationToken
    )
    {
        if (group is null && pinned is null && beforeNoteId is null && afterNoteId is null)
            throw new ConnectorException("Give a group, pinned, or a note to place this one next to.");

        var groupId = group is null
                          ? null
                          : ConnectorStore.ParseGroup(group);

        return ToChanged(await store.EditNote(id,
                                              async change =>
                                              {
                                                  if (group is not null && groupId != change.GroupId)
                                                  {
                                                      await store.CheckTarget(groupId, cancellationToken);
                                                      change.GroupId = groupId;
                                                  }

                                                  // Pinning alone keeps the key, as in the app
                                                  change.Pinned = pinned ?? change.Pinned;
                                                  if (beforeNoteId is not null || afterNoteId is not null)
                                                      change.SortKey = await GetSortKey(change, beforeNoteId, afterNoteId, cancellationToken);
                                              },
                                              cancellationToken));
    }

    public async Task<NoteChangedResponse> Delete(Guid id, CancellationToken cancellationToken)
    {
        var title = "";
        await store.EditNote(id,
                             change =>
                             {
                                 title          = change.Title;
                                 change.Deleted = true;
                             },
                             cancellationToken);

        return new()
        {
            NoteId = id,
            Title  = title
        };
    }

    /// <summary>
    ///     The key that puts the note beside another one. Pinned and other notes are ordered apart.
    /// </summary>
    private async Task<string> GetSortKey(NoteChangeData change, Guid? beforeNoteId, Guid? afterNoteId, CancellationToken cancellationToken)
    {
        if (beforeNoteId is not null && afterNoteId is not null)
            throw new ConnectorException("Give only one of beforeNoteId and afterNoteId.");

        var neighbourId = (beforeNoteId ?? afterNoteId)!.Value;
        if (neighbourId == change.Id)
            throw new ConnectorException("A note can't be placed next to itself.");

        var neighbour = await store.GetNote(neighbourId, false, cancellationToken);
        if (neighbour.Pinned != change.Pinned)
            throw new ConnectorException(neighbour.Pinned
                                             ? "The other note is pinned and this one isn't, and pinned notes are listed before the others. Set pinned to true as well to place it there."
                                             : "This note is pinned and the other one isn't, and pinned notes are listed before the others. Set pinned to false as well to place it there.");

        var others = (await store.GetNoteOrder(change.Pinned, cancellationToken)).Where(n => n.Id != change.Id).ToList();
        var index  = others.FindIndex(n => n.Id == neighbourId);
        return index < 0
                   ? throw new ConnectorException("There is no note with this id.")
                   : SortKeys.GetBeside(others.Select(n => n.SortKey).ToList(), index, afterNoteId is not null);
    }

    private static string GetText(NoteChangeData change)
        => change.Type is NoteType.Text
               ? change.Text ?? ""
               : throw new ConnectorException("This note is a checklist. Change it with add_entries, update_entries, check_entries, move_entry and remove_entries.");

    /// <summary>
    ///     Titles are one line.
    /// </summary>
    private static string CleanTitle(string? title)
        => ChecklistEdits.CleanText(title).Replace('\n', ' ').Trim();
    #endregion

    #region Entries
    public async Task<NoteChangedResponse> AddEntries(Guid id, NewEntryData[] entries, EntryPlace place, CancellationToken cancellationToken)
    {
        if (entries.Length == 0)
            throw new ConnectorException("Give at least one entry.");

        Guid[]? entryIds = null;
        var     note     = await store.EditNote(id, change => ChecklistEdits.Insert(GetItems(change), ChecklistEdits.Build(entries, out entryIds), place), cancellationToken);
        return ToChanged(note, entryIds);
    }

    public async Task<NoteChangedResponse> UpdateEntries(Guid id, EntryTextData[] entries, CancellationToken cancellationToken)
    {
        if (entries.Length == 0 || entries.ContainsNull())
            throw new ConnectorException("Give at least one entry with its new text.");

        return ToChanged(await store.EditNote(id,
                                              change =>
                                              {
                                                  var items = GetItems(change);
                                                  foreach (var entry in entries)
                                                  {
                                                      var (siblings, index) = ChecklistEdits.Find(items, entry.EntryId);
                                                      siblings[index].Text  = ChecklistEdits.CleanText(entry.Text);
                                                  }
                                              },
                                              cancellationToken));
    }

    public async Task<NoteChangedResponse> CheckEntries(Guid id, Guid[] entryIds, bool isChecked, CancellationToken cancellationToken)
    {
        CheckIds(entryIds);
        return ToChanged(await store.EditNote(id,
                                              change =>
                                              {
                                                  var items = GetItems(change);
                                                  foreach (var entryId in entryIds)
                                                      ChecklistEdits.SetChecked(items, entryId, isChecked);
                                              },
                                              cancellationToken));
    }

    public async Task<NoteChangedResponse> MoveEntry(Guid id, Guid entryId, EntryPlace place, CancellationToken cancellationToken)
        => ToChanged(await store.EditNote(id, change => ChecklistEdits.Move(GetItems(change), entryId, place), cancellationToken));

    public async Task<NoteChangedResponse> RemoveEntries(Guid id, Guid[] entryIds, CancellationToken cancellationToken)
    {
        CheckIds(entryIds);
        return ToChanged(await store.EditNote(id, change => ChecklistEdits.Remove(GetItems(change), entryIds), cancellationToken));
    }

    private static void CheckIds(Guid[] entryIds)
    {
        if (entryIds.Length == 0)
            throw new ConnectorException("Give the id of at least one entry.");
    }

    private static List<ChecklistItemData> GetItems(NoteChangeData change)
        => change.Items ?? throw new ConnectorException("This note is a text note. Change it with replace_in_note or update_note.");
    #endregion
}