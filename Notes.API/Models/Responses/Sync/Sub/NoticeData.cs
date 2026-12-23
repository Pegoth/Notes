using Notes.Persistence.Models.Enums;

namespace Notes.API.Models.Responses.Sync.Sub;

/// <summary>
///     Something that the user should see, until it is dismissed on one of their devices.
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

    /// <summary>
    ///     Whether it was marked as read on one of the user's devices.
    /// </summary>
    public required bool Read { get; set; }
}