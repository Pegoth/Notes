namespace Notes.API.Utils;

/// <summary>
///     The <see cref="Models.Responses.ErrorResponse.Code" /> values. The client localizes them as <c>errors.&lt;code&gt;</c>.
/// </summary>
public static class ErrorCodes
{
    /// <summary>
    ///     The request body or parameters failed validation.
    /// </summary>
    public const string InvalidRequest = nameof(InvalidRequest);

    /// <summary>
    ///     The session is missing, expired or revoked. With <see cref="DeviceErased" /> the only meaning of a 401.
    /// </summary>
    public const string Unauthorized = nameof(Unauthorized);

    /// <summary>
    ///     The session was logged out, and its device should delete its notes and confirm it (<c>POST /api/Auth/Erased</c>).
    /// </summary>
    public const string DeviceErased = nameof(DeviceErased);

    /// <summary>
    ///     The session is valid but not allowed to do this.
    /// </summary>
    public const string Forbidden = nameof(Forbidden);

    /// <summary>
    ///     An admin action needs a recent password confirmation (<c>POST /api/Auth/Reauthenticate</c>).
    /// </summary>
    public const string ReauthenticationRequired = nameof(ReauthenticationRequired);

    /// <summary>
    ///     Wrong user name or password at login.
    /// </summary>
    public const string InvalidCredentials = nameof(InvalidCredentials);

    /// <summary>
    ///     Wrong current password on an authenticated endpoint.
    /// </summary>
    public const string InvalidPassword = nameof(InvalidPassword);

    /// <summary>
    ///     Too many failed password attempts for this user name, or too many wrong two-factor codes for this user.
    /// </summary>
    public const string TooManyFailedLogins = nameof(TooManyFailedLogins);

    /// <summary>
    ///     The user has two-factor authentication on, and the request had no code. At login only after the right password.
    /// </summary>
    public const string TwoFactorRequired = nameof(TwoFactorRequired);

    /// <summary>
    ///     The two-factor code or recovery code is wrong, or was already used.
    /// </summary>
    public const string InvalidTwoFactorCode = nameof(InvalidTwoFactorCode);

    /// <summary>
    ///     Two-factor authentication was already turned on or off, for example on another device.
    /// </summary>
    public const string TwoFactorChanged = nameof(TwoFactorChanged);

    /// <summary>
    ///     The started two-factor setup is too old, or was started in another session.
    /// </summary>
    public const string TwoFactorSetupExpired = nameof(TwoFactorSetupExpired);

    /// <summary>
    ///     The answer of the passkey isn't right: made for another site or app, without the screen lock, or with a passkey of another user. The log says which.
    /// </summary>
    public const string InvalidPasskey = nameof(InvalidPasskey);

    /// <summary>
    ///     Nobody on this server has the passkey, for example because it was deleted in the settings.
    /// </summary>
    public const string UnknownPasskey = nameof(UnknownPasskey);

    /// <summary>
    ///     The request for the passkey is too old, was already answered, or was made in another session.
    /// </summary>
    public const string PasskeyExpired = nameof(PasskeyExpired);

    /// <summary>
    ///     A rate limit was hit.
    /// </summary>
    public const string RateLimited = nameof(RateLimited);

    /// <summary>
    ///     The X-Notes-Client header is missing or not a number.
    /// </summary>
    public const string MissingClientHeader = nameof(MissingClientHeader);

    /// <summary>
    ///     The client protocol version is below the supported minimum.
    /// </summary>
    public const string ClientOutdated = nameof(ClientOutdated);

    public const string UserNameTaken = nameof(UserNameTaken);

    public const string NotFound = nameof(NotFound);

    /// <summary>
    ///     An admin tried to change or delete themselves on the Admin page.
    /// </summary>
    public const string Self = nameof(Self);

    /// <summary>
    ///     The action would leave no admin.
    /// </summary>
    public const string LastAdmin = nameof(LastAdmin);

    /// <summary>
    ///     Device sessions can only be created from an app session.
    /// </summary>
    public const string AppSessionRequired = nameof(AppSessionRequired);

    /// <summary>
    ///     The invitation or the sharing isn't there any more: withdrawn, answered on another device, or its time is over.
    /// </summary>
    public const string ShareEnded = nameof(ShareEnded);

    /// <summary>
    ///     The user tried to share a note with themselves.
    /// </summary>
    public const string ShareWithSelf = nameof(ShareWithSelf);

    /// <summary>
    ///     The note is already shared with someone of this name, or they are invited.
    /// </summary>
    public const string AlreadyShared = nameof(AlreadyShared);

    /// <summary>
    ///     The note is shared with <see cref="Models.Configs.SharingConfig.MaxPeoplePerNote" /> people.
    /// </summary>
    public const string TooManyShares = nameof(TooManyShares);

    /// <summary>
    ///     The note has <see cref="Models.Configs.SharingConfig.MaxLinksPerNote" /> links.
    /// </summary>
    public const string TooManyLinks = nameof(TooManyLinks);

    /// <summary>
    ///     The server has public links turned off (<c>DISABLE_PUBLIC_SHARING</c>).
    /// </summary>
    public const string PublicSharingDisabled = nameof(PublicSharingDisabled);

    /// <summary>
    ///     A sync push had more than <see cref="Services.SyncService.MaxChangesPerPush" /> changes (413).
    /// </summary>
    public const string TooManyChanges = nameof(TooManyChanges);

    /// <summary>
    ///     Sync result error: the id belongs to another user's group or note.
    /// </summary>
    public const string IdConflict = nameof(IdConflict);

    /// <summary>
    ///     Sync result error: the change failed validation.
    /// </summary>
    public const string Invalid = nameof(Invalid);
}