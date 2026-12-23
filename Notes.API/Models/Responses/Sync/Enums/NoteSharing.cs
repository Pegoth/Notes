namespace Notes.API.Models.Responses.Sync.Enums;

/// <summary>
///     How the user shares a note.
/// </summary>
public enum NoteSharing
{
    /// <summary>
    ///     With users of the server, or with an open invitation or a link for them.
    /// </summary>
    People,

    /// <summary>
    ///     With a public link, and maybe with people too.
    /// </summary>
    Public
}