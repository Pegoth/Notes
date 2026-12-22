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
    PasskeyAdded
}