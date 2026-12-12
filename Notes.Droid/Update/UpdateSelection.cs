using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Notes.Droid.Update;

/// <summary>
///     A release from GET /repos/{owner}/{repo}/releases, with only what the updater reads.
/// </summary>
public sealed class GitHubRelease
{
    [JsonPropertyName("tag_name")]
    public string? TagName { get; set; }

    [JsonPropertyName("draft")]
    public bool Draft { get; set; }

    [JsonPropertyName("prerelease")]
    public bool Prerelease { get; set; }

    [JsonPropertyName("assets")]
    public List<GitHubAsset>? Assets { get; set; }
}

/// <summary>
///     A file attached to a release.
/// </summary>
public sealed class GitHubAsset
{
    [JsonPropertyName("id")]
    public long Id { get; set; }

    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("size")]
    public long Size { get; set; }
}

/// <summary>
///     The release the updater offers: its version as the tag spells it, and the APK asset.
/// </summary>
public sealed record AvailableUpdate(string Version, long AssetId, long Size);

/// <summary>
///     Picks the release to offer (plan §4.7). Pure, so Notes.API.Tests can link and test it.
/// </summary>
public static partial class UpdateSelection
{
    public const string TagPrefix = "android-v";

    /// <summary>
    ///     The highest published android-v release with its notes-&lt;version&gt;.apk asset, when it is newer than the installed version; otherwise null.
    ///     An installed version that isn't a plain version (2–4 numbers) is never updated.
    /// </summary>
    public static AvailableUpdate? Pick(IEnumerable<GitHubRelease> releases, string? installedVersion)
    {
        if (ParseVersion(installedVersion) is not {} installed)
            return null;

        (Version Version, AvailableUpdate Update)? best = null;
        foreach (var release in releases)
        {
            if (release.Draft || release.Prerelease || release.TagName?.StartsWith(TagPrefix, StringComparison.Ordinal) != true)
                continue;

            var text = release.TagName[TagPrefix.Length..];
            if (ParseVersion(text) is not {} version || best is {} current && version <= current.Version)
                continue;

            if (release.Assets?.FirstOrDefault(a => a.Name == GetAssetName(text)) is {} asset)
                best = (version, new(text, asset.Id, asset.Size));
        }

        return best is {} found && found.Version > installed
                   ? found.Update
                   : null;
    }

    /// <summary>
    ///     The APK's name in a release, as android.yml names it.
    /// </summary>
    public static string GetAssetName(string version)
        => $"notes-{version}.apk";

    /// <summary>
    ///     A version of 2–4 numbers, with the missing parts as 0, so 1.2 equals 1.2.0. Null for anything else.
    /// </summary>
    public static Version? ParseVersion(string? text)
    {
        if (text is null || !VersionPattern().IsMatch(text) || !Version.TryParse(text, out var version))
            return null;

        return new(version.Major, version.Minor, Math.Max(version.Build, 0), Math.Max(version.Revision, 0));
    }

    [GeneratedRegex("^[0-9]+(\\.[0-9]+){1,3}$")]
    private static partial Regex VersionPattern();
}