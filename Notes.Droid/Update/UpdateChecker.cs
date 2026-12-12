using System.Net;
using System.Text.Json;
using IOException = Java.IO.IOException;

namespace Notes.Droid.Update;

public enum UpdateCheckStatus
{
    Available,
    UpToDate,

    // 401, 403 or 404: the token expired, was revoked or lost its access to the repository
    TokenRejected,
    Failed
}

public sealed record UpdateCheckResult(UpdateCheckStatus Status, AvailableUpdate? Update = null, string? Error = null);

/// <summary>
///     Asks GitHub for the repository's releases and picks the one to offer (plan §4.7).
/// </summary>
public static class UpdateChecker
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };

    /// <summary>
    ///     How often the app checks by itself; Settings can check any time.
    /// </summary>
    public static readonly TimeSpan Interval = TimeSpan.FromHours(6);

    // An update Settings found, for MainActivity to offer when it resumes
    private static AvailableUpdate? offered;

    public static async Task<UpdateCheckResult> CheckAsync(string installedVersion, CancellationToken cancellationToken = default)
    {
        try
        {
            using var request  = CreateRequest($"{AppSettings.UpdateApiUrl}/repos/{AppSettings.UpdateRepository}/releases?per_page=30", "application/vnd.github+json");
            using var response = await Http.SendAsync(request, cancellationToken);
            if (IsTokenRejected(response.StatusCode))
                return new(UpdateCheckStatus.TokenRejected);

            // Not EnsureSuccessStatusCode: the trimmed Release build shows its message as a resource key
            if (!response.IsSuccessStatusCode)
                return new(UpdateCheckStatus.Failed, Error: $"HTTP {(int) response.StatusCode}");

            var releases = await response.Content.ReadFromJsonAsync(NotesJsonContext.Default.ListGitHubRelease, cancellationToken) ?? [];
            return UpdateSelection.Pick(releases, installedVersion) is {} update
                       ? new(UpdateCheckStatus.Available, update)
                       : new(UpdateCheckStatus.UpToDate);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new(UpdateCheckStatus.Failed, Error: "timeout");
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or IOException or System.IO.IOException)
        {
            return new(UpdateCheckStatus.Failed, Error: e.Message);
        }
    }

    /// <summary>
    ///     Hands an update Settings found to MainActivity, which owns the install.
    /// </summary>
    public static void Offer(AvailableUpdate update)
        => offered = update;

    public static AvailableUpdate? TakeOffered()
        => Interlocked.Exchange(ref offered, null);

    /// <summary>
    ///     A request to the GitHub API with the updater's token.
    /// </summary>
    internal static HttpRequestMessage CreateRequest(string url, string accept)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new("Bearer", AppSettings.UpdaterToken);
        request.Headers.Accept.Add(new(accept));
        request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
        request.Headers.UserAgent.Add(new("Notes-Android", "1"));
        return request;
    }

    internal static bool IsTokenRejected(HttpStatusCode status)
        => status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.NotFound;
}