using Microsoft.AspNetCore.Identity;
using Notes.Persistence.Models;

namespace Notes.API.Models.Passkeys;

/// <summary>
///     A checked answer of a passkey: either everything but the error, or the error alone.
/// </summary>
public sealed class PasskeyCheckResult
{
    /// <summary>
    ///     One of the passkey values of <see cref="Utils.ErrorCodes" />. Null when the answer is right.
    /// </summary>
    public string? ErrorCode { get; init; }

    public PasskeyTicket? Ticket { get; init; }

    /// <summary>
    ///     Who the passkey belongs to.
    /// </summary>
    public UserDbo? User { get; init; }

    public UserPasskeyInfo? Passkey { get; init; }
}