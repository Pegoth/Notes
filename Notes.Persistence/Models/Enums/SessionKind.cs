namespace Notes.Persistence.Models.Enums;

public enum SessionKind
{
    Web,
    App,

    /// <summary>
    ///     A widget's read-only session.
    /// </summary>
    Device,

    /// <summary>
    ///     A connected AI app.
    /// </summary>
    Connector
}