namespace Notes.API.Utils;

/// <summary>
///     Environment variables that turn a feature off for the whole server.
/// </summary>
public static class EnvironmentSwitch
{
    /// <summary>
    ///     Whether the variable is on. An unknown value stops the start, because someone who set it wants the feature off.
    /// </summary>
    public static bool IsOn(string name, string? value)
        => value?.Trim().ToLowerInvariant() switch
        {
            null or "" or "false" or "0" => false,
            "true" or "1"                => true,
            _                            => throw new InvalidOperationException($"{name} must be true or false.")
        };
}