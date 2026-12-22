namespace Notes.API.Models.Passkeys.Enums;

/// <summary>
///     What a passkey was asked for. An answer is only accepted for the same purpose.
/// </summary>
public enum PasskeyPurpose
{
    Login,

    /// <summary>
    ///     A signed-in user confirms that it is them.
    /// </summary>
    Reauthenticate,

    /// <summary>
    ///     A new passkey is made.
    /// </summary>
    Add
}