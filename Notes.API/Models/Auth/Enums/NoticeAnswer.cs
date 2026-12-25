namespace Notes.API.Models.Auth.Enums;

/// <summary>
///     What the user says to a notice.
/// </summary>
public enum NoticeAnswer
{
    /// <summary>
    ///     It is fine, or was only read: the notice goes.
    /// </summary>
    Seen,

    /// <summary>
    ///     The new login wasn't the user's: its device is logged out, with the passkeys and AI apps that it added, and what it shared ends.
    /// </summary>
    LogOut,

    /// <summary>
    ///     The new AI app isn't the user's: it is disconnected.
    /// </summary>
    Disconnect
}