namespace Notes.Persistence.Constants;

public static class StateKeys
{
    public const string LastMaintenance = nameof(LastMaintenance);

    /// <summary>
    ///     The secret keys of the OAuth tokens, base64-encoded.
    /// </summary>
    public const string OAuthEncryptionKey = nameof(OAuthEncryptionKey);

    public const string OAuthSigningKey = nameof(OAuthSigningKey);

    /// <summary>
    ///     The secret key of the cookies that mark a user's known devices, base64-encoded.
    /// </summary>
    public const string KnownDeviceKey = nameof(KnownDeviceKey);

    /// <summary>
    ///     The last password reset with <c>RESET_PASSWORD</c>, as the user's id and a hash of the password: <c>1:AQAAAA…</c>.
    /// </summary>
    public const string PasswordReset = nameof(PasswordReset);
}