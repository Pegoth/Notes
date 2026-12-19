namespace Notes.API.Models.Auth.Enums;

public enum PasswordCheckStatus
{
    Valid,
    Invalid,

    /// <summary>
    ///     Too many recent failures. The password or code was not checked.
    /// </summary>
    LockedOut
}