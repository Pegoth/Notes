namespace Notes.Persistence.Models.Enums;

public enum NoticeKind
{
    /// <summary>
    ///     Someone logged in on a device that the user hadn't used before.
    /// </summary>
    NewLogin,

    /// <summary>
    ///     A device reported that it deleted its notes.
    /// </summary>
    DeviceErased,

    /// <summary>
    ///     A device added a passkey, which can log in from then on.
    /// </summary>
    PasskeyAdded,

    /// <summary>
    ///     Another user wants to share a note.
    /// </summary>
    ShareInvited,

    /// <summary>
    ///     Someone accepted a note that the user shares.
    /// </summary>
    ShareAccepted,

    /// <summary>
    ///     Someone declined a note that the user wanted to share.
    /// </summary>
    ShareDeclined,

    /// <summary>
    ///     Someone deleted the note that the user shared with them, or their account is gone.
    /// </summary>
    ShareLeft,

    /// <summary>
    ///     A note that the user received is no longer shared.
    /// </summary>
    ShareEnded,

    /// <summary>
    ///     Someone opened a public link that works once.
    /// </summary>
    LinkOpened,

    /// <summary>
    ///     A device connected an AI app, or created an access token for one.
    /// </summary>
    ConnectionAdded
}