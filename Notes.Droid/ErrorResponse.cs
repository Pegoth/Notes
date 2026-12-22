namespace Notes.Droid;

/// <summary>
///     The part of the server's error bodies that the app uses.
/// </summary>
public sealed class ErrorResponse
{
    /// <summary>
    ///     The code of a 401 for a device whose notes the user asked to delete (ErrorCodes.cs).
    /// </summary>
    public const string DeviceErased = "DeviceErased";

    public string? Code { get; set; }
}