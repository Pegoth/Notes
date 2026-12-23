using Notes.API.Utils;

namespace Notes.API.Models.Configs;

/// <summary>
///     Sharing notes with other users. Read once at startup.
/// </summary>
public class SharingConfig
{
    /// <summary>
    ///     How many people a note can be shared with, open invitations included. A lower value ends nothing that is already shared.
    /// </summary>
    public int? MaxPeoplePerNote { get; set; }

    /// <summary>
    ///     How many links a note can have.
    /// </summary>
    public int? MaxLinksPerNote { get; set; }

    /// <summary>
    ///     Whether notes can be shown to anyone through a public link. Off when the environment variable <c>DISABLE_PUBLIC_SHARING</c> says so
    ///     (<see cref="ReadPublicDisabled" />). It isn't read from this section.
    /// </summary>
    public bool PublicEnabled { get; private set; } = true;

    /// <summary>
    ///     Applies the value of <c>DISABLE_PUBLIC_SHARING</c>.
    /// </summary>
    public void ReadPublicDisabled(string? value)
        => PublicEnabled = !EnvironmentSwitch.IsOn("DISABLE_PUBLIC_SHARING", value);

    public void Validate()
    {
        if (MaxPeoplePerNote is < 1)
            throw new InvalidOperationException("Sharing:MaxPeoplePerNote must be 1 or more.");

        if (MaxLinksPerNote is < 1)
            throw new InvalidOperationException("Sharing:MaxLinksPerNote must be 1 or more.");
    }
}