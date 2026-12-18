using System.Globalization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Notes.API.Utils;
using Notes.Persistence;

namespace Notes.API.Tests.Infrastructure;

/// <summary>
///     The API in the Development environment, on its own temporary SQLite file, with a <see cref="TestClock" />.
///     The admin is seeded from appsettings.Development.json.
/// </summary>
/// <param name="databaseKey">The DATABASE_KEY, or null for a plain database.</param>
/// <param name="directory">A folder for the database that outlives the factory (the caller deletes it), to restart the API on the same file.</param>
/// <param name="settings">Configuration values on top of the Development settings, such as <c>History:KeepVersions</c>.</param>
public sealed class NotesApiFactory
(
    string?                              databaseKey = null,
    string?                              directory   = null,
    IReadOnlyDictionary<string, string>? settings    = null
) : WebApplicationFactory<Program>
{
    public const string AdminUserName = "admin";
    public const string AdminPassword = "admin";
    public const string CookieName    = "notes_session";

    public TestClock Clock { get; } = new();

    public string DatabasePath => Path.Combine(_directory, "notes.db");

    private readonly string _directory = directory ?? NewDirectory();

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();

        SqliteConnection.ClearAllPools();
        if (directory is not null)
            return;

        try
        {
            Directory.Delete(_directory, true);
        }
        catch (IOException)
        {
            // Left for the OS to clean up
        }
    }

    /// <summary>
    ///     A new folder path under the temporary folder. It isn't created.
    /// </summary>
    public static string NewDirectory()
        => Path.Combine(Path.GetTempPath(), "Notes.API.Tests", Guid.NewGuid().ToString("N"));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(Environments.Development);
        builder.UseSetting("Database", DatabasePath);
        if (databaseKey is not null)
            builder.UseSetting("DATABASE_KEY", databaseKey);

        builder.UseSetting("LogSettings:LogLevel", "Warning");
        builder.UseSetting("OTEL_SDK_DISABLED", "true");
        foreach (var (key, value) in settings ?? new Dictionary<string, string>())
            builder.UseSetting(key, value);

        builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(Clock));
    }

    /// <summary>
    ///     A client on https (the session cookie is Secure) that sends X-Notes-Client.
    /// </summary>
    /// <param name="handleCookies">False to manage the Cookie header by hand.</param>
    /// <param name="clientHeader">False to leave out X-Notes-Client.</param>
    public HttpClient CreateApiClient(bool handleCookies = true, bool clientHeader = true)
    {
        var client = CreateClient(new()
        {
            BaseAddress       = new("https://localhost"),
            HandleCookies     = handleCookies,
            AllowAutoRedirect = false
        });

        if (clientHeader)
            client.DefaultRequestHeaders.Add(ClientProtocol.HeaderName, ClientProtocol.Current.ToString(CultureInfo.InvariantCulture));

        return client;
    }

    /// <summary>
    ///     A client that sends the given session token as its cookie and stores no cookies.
    /// </summary>
    public HttpClient CreateClientWithToken(string token)
    {
        var client = CreateApiClient(false);
        client.DefaultRequestHeaders.Add("Cookie", $"{CookieName}={token}");
        return client;
    }

    public NotesDbContext CreateDbContext()
        => Services.GetRequiredService<IDbContextFactory<NotesDbContext>>().CreateDbContext();
}