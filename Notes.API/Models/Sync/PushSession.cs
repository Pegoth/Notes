using Notes.Persistence.Models;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Models.Sync;

/// <summary>
///     What the server needs of the session that changes something.
/// </summary>
/// <param name="Id">The session's id.</param>
/// <param name="Kind">The kind, which a version copies like the two below.</param>
/// <param name="DeviceName">The device's name.</param>
/// <param name="UserAgent">The browser's user agent.</param>
/// <param name="DeviceTime">What stands for its device (<see cref="SessionDbo.GetDeviceTime" />).</param>
public sealed record PushSession(uint Id, SessionKind Kind, string? DeviceName, string? UserAgent, DateTime DeviceTime);