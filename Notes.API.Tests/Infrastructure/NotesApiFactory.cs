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
public sealed class NotesApiFactory : WebApplicationFactory<Program>
{
    public const string AdminUserName = "admin";
    public const string AdminPassword = "admin";
    public const string CookieName    = "notes_session";

    public TestClock Clock { get; } = new();

    public string DatabasePath => Path.Combine(_directory, "notes.db");

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "Notes.API.Tests", Guid.NewGuid().ToString("N"));

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();

        SqliteConnection.ClearAllPools();
        try
        {
            Directory.Delete(_directory, true);
        }
        catch (IOException)
        {
            // Left for the OS to clean up
        }
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(Environments.Development);
        builder.UseSetting("Database", DatabasePath);
        builder.UseSetting("LogSettings:LogLevel", "Warning");
        builder.UseSetting("OTEL_SDK_DISABLED", "true");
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