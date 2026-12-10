namespace Notes.API.Utils;

/// <summary>
///     The client protocol version sent in the X-Notes-Client header. Raise Current on breaking API changes, and Minimum when old clients must update.
/// </summary>
public static class ClientProtocol
{
    public const string HeaderName = "X-Notes-Client";

    public const int Current = 1;

    public const int Minimum = 1;
}