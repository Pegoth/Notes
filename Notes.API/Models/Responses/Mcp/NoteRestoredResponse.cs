namespace Notes.API.Models.Responses.Mcp;

public class NoteRestoredResponse : NoteChangedResponse
{
    /// <summary>
    ///     The parts that differ from the version but stayed as they are, with the reason.
    /// </summary>
    public string[]? LeftOut { get; set; }
}