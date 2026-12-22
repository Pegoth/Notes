using Notes.Persistence.Models.Enums;

namespace Notes.API.Models.Responses.Sync.Sub;

/// <summary>
///     Something about the account that the user should see, until it is answered on one of their devices.
/// </summary>
public class NoticeData
{
    public required uint Id { get; set; }

    public required NoticeKind Kind { get; set; }

    public string? DeviceName { get; set; }

    public string? UserAgent { get; set; }

    public string? IpAddress { get; set; }

    /// <summary>
    ///     When it happened: for a new login the device's latest one.
    /// </summary>
    public required DateTime At { get; set; }
}