namespace Notes.API.Models.Auth.Enums;

public enum PasswordCheckStatus
{
    Valid,
    Invalid,

    /// <summary>
    ///     Too many recent failures for this user name. The password was not checked.
    /// </summary>
    LockedOut
}