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
}