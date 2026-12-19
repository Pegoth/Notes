namespace Notes.API.Models.Connections;

/// <summary>
///     A tool call that can't be done. The AI gets the message as the tool's result, so it says what to do instead.
/// </summary>
public sealed class ConnectorException(string message) : Exception(message);
