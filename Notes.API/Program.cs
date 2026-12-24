using System.IO.Compression;
using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using System.Threading.RateLimiting;
using LogWrapper.Host.Utilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi;
using Notes.API.Authentication;
using Notes.API.Controllers;
using Notes.API.Diagnostics;
using Notes.API.Interfaces;
using Notes.API.Mcp;
using Notes.API.Models.Configs;
using Notes.API.Models.Connections;
using Notes.API.Models.Responses;
using Notes.API.Services;
using Notes.API.Utils;
using Notes.Persistence;
using Notes.Persistence.Models;
using Notes.Persistence.Models.Enums;
using OpenTelemetry;
using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Scalar.AspNetCore;
using IPNetwork = System.Net.IPNetwork;

var builder = WebApplication.CreateBuilder(args);

// Change logger to LogWrapper/OpenTelemetry
builder.Logging.UseLogWrapper(builder.Configuration);
builder.Logging.AddOpenTelemetry(logging =>
{
    logging.IncludeFormattedMessage = true;
    logging.IncludeScopes           = true;
});

// Setup configurations
builder.Services
       .Configure<AuthConfig>(builder.Configuration.GetSection("Auth"))
       .Configure<MaintenanceConfig>(builder.Configuration.GetSection("Maintenance"))
       .Configure<HistoryConfig>(builder.Configuration.GetSection("History"))
       .Configure<BackupConfig>(builder.Configuration.GetSection("Backup"))
       .Configure<SyncConfig>(builder.Configuration.GetSection("Sync"))
       .Configure<ForwardedHeadersConfig>(builder.Configuration.GetSection("ForwardedHeaders"));

// AI apps may connect only when this is on. It decides what gets registered, so it is read once
var mcpConfig  = builder.Configuration.GetSection("Mcp").Get<McpConfig>() ?? new();
var mcpEnabled = mcpConfig.Enabled is true;
mcpConfig.Validate();
builder.Services.AddSingleton(mcpConfig);

// Passkeys are on unless the environment variable turns them off
var passkeysConfig = builder.Configuration.GetSection("Passkeys").Get<PasskeysConfig>() ?? new();
passkeysConfig.ReadDisabled(builder.Configuration.GetValue<string?>("DISABLE_PASSKEYS"));
passkeysConfig.Validate();

// Public links are on unless the environment variable turns them off
var sharingConfig = builder.Configuration.GetSection("Sharing").Get<SharingConfig>() ?? new();
sharingConfig.ReadPublicDisabled(builder.Configuration.GetValue<string?>("DISABLE_PUBLIC_SHARING"));
sharingConfig.Validate();
builder.Services.AddSingleton(sharingConfig);

// Setup DB connection
var dbLocation = builder.Configuration.GetValue<string?>("Database");
if (string.IsNullOrEmpty(dbLocation))
    throw new InvalidOperationException("Database configuration is missing.");

if (!dbLocation.EndsWith(".db"))
    throw new InvalidOperationException("Database configuration is invalid. Must be a SQLite .db file.");

var dbFolder = Path.GetDirectoryName(dbLocation);
if (string.IsNullOrEmpty(dbFolder))
    dbFolder = Directory.GetCurrentDirectory();

if (!Directory.Exists(dbFolder))
    Directory.CreateDirectory(dbFolder);

// Encryption at rest: set only in the container's environment, never in a settings file, and never logged
var dbKey              = builder.Configuration.GetValue<string?>("DATABASE_KEY");
var dbConnectionString = DatabaseEncryption.GetConnectionString(dbLocation, dbKey);

builder.Services
       .AddDbContextFactory<NotesDbContext>(opt => opt.UseSqlite(dbConnectionString, o => o.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery)));

// Setup distributed tracing
builder.Services
       .AddOpenTelemetry()
       .ConfigureResource(resource => resource.AddService(builder.Environment.ApplicationName))
       .WithMetrics(metrics => metrics.AddAspNetCoreInstrumentation()
                                      .AddHttpClientInstrumentation()
                                      .AddRuntimeInstrumentation())
       .WithTracing(tracing => tracing.AddSource(Telemetry.ActivitySourceName)
                                      .AddAspNetCoreInstrumentation(options => options.Filter = context => (context.Request.Path.StartsWithSegments("/api")
                                                                                                         || context.Request.Path.StartsWithSegments(ConnectorDefaults.McpPath))
                                                                                                        && !context.Request.Path.StartsWithSegments(SyncController.EventsPath))
                                      .AddHttpClientInstrumentation()
                                      .AddEntityFrameworkCoreInstrumentation());

var otlpProtocol = builder.Configuration.GetValue<string?>("OpenTelemetry:Protocol");
var otlpEndpoint = builder.Configuration.GetValue<string?>("OpenTelemetry:Endpoint");
if (!string.IsNullOrWhiteSpace(otlpEndpoint))
    builder.Services.AddOpenTelemetry()
           .UseOtlpExporter(otlpProtocol is null
                                ? OtlpExportProtocol.Grpc
                                : Enum.TryParse(typeof(OtlpExportProtocol), otlpProtocol, out var protocol)
                                    ? (OtlpExportProtocol) protocol
                                    : OtlpExportProtocol.Grpc,
                            new(otlpEndpoint));
else
    builder.Services.AddOpenTelemetry().UseOtlpExporter();

// Trust the reverse proxy's forwarded headers, so per-IP limits and session IPs see the real client
var forwardedHeadersConfig = builder.Configuration.GetSection("ForwardedHeaders").Get<ForwardedHeadersConfig>() ?? new();
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;

    foreach (var proxy in forwardedHeadersConfig.KnownProxies ?? [])
        if (IPAddress.TryParse(proxy, out var address))
            options.KnownProxies.Add(address);

    foreach (var network in forwardedHeadersConfig.KnownIPNetworks ?? [])
        if (IPNetwork.TryParse(network, out var ipNetwork))
            options.KnownIPNetworks.Add(ipNetwork);
});

// Setup services
builder.Services
       .AddSingleton(TimeProvider.System)
       .AddMemoryCache()
       .AddSingleton<IPasswordHasher<UserDbo>, PasswordHasher<UserDbo>>()
       .AddSingleton<ISessionService, SessionService>()
       .AddSingleton<LoginThrottleService>()
       .AddSingleton<KnownDeviceService>()
       .AddSingleton<PasswordService>()
       .AddScoped<PasswordResetService>()
       .AddScoped<TwoFactorService>()
       .AddScoped<NoticeService>()
       .AddScoped<VersionRecorder>()
       .AddScoped<LinkedNotesService>()
       .AddScoped<SharingService>()
       .AddScoped<ISyncService, SyncService>()
       .AddSingleton<ISyncNotifier, SyncNotifier>()
       .AddScoped<IHistoryService, HistoryService>()
       .AddScoped<ConnectionService>()
       .AddSingleton<IMaintenanceService, MaintenanceService>()
       .AddHostedService(sp => sp.GetRequiredService<IMaintenanceService>())
       .AddSingleton<IAuthorizationMiddlewareResultHandler, JsonAuthorizationResultHandler>()
       .AddSingleton<IAuthorizationHandler, FreshSessionHandler>();

builder.Services.AddPasskeys(passkeysConfig);

// Setup authentication, one handler for cookie sessions (SPA and app) and device tokens (widget), another for AI apps
builder.Services
       .AddAuthentication(SessionSchemes.SessionOrDevice)
       .AddScheme<SessionAuthenticationOptions, SessionAuthenticationHandler>(SessionSchemes.Session, options => options.IsDevice = false)
       .AddScheme<SessionAuthenticationOptions, SessionAuthenticationHandler>(SessionSchemes.Device, options => options.IsDevice  = true)
       .AddPolicyScheme(SessionSchemes.SessionOrDevice,
                        null,
                        options => options.ForwardDefaultSelector = context => mcpEnabled && context.Request.Path.StartsWithSegments(ConnectorDefaults.McpPath)
                                                                                   ? SessionSchemes.Connector
                                                                                   : SessionAuthenticationHandler.GetDeviceToken(context.Request) is null
                                                                                       ? SessionSchemes.Session
                                                                                       : SessionSchemes.Device);

if (mcpEnabled)
{
    builder.Services.AddConnectors(mcpConfig, builder.Configuration.GetSection("Auth").Get<AuthConfig>() ?? new());
    builder.Services.AddMcpTools();
}

var sessionPolicy = new AuthorizationPolicyBuilder(SessionSchemes.Session).RequireAuthenticatedUser().Build();
builder.Services
       .AddAuthorizationBuilder()
       .SetDefaultPolicy(sessionPolicy)
       .AddPolicy(SessionPolicies.Session, sessionPolicy)
       .AddPolicy(SessionPolicies.Device,
                  policy => policy.AddAuthenticationSchemes(SessionSchemes.Device)
                                  .RequireAuthenticatedUser()
                                  .RequireClaim(SessionClaims.SessionKind, nameof(SessionKind.Device)))
       .AddPolicy(SessionPolicies.Fresh,
                  policy => policy.AddAuthenticationSchemes(SessionSchemes.Session)
                                  .RequireAuthenticatedUser()
                                  .AddRequirements(new FreshSessionRequirement()))
       .AddPolicy(SessionPolicies.Connector,
                  policy => policy.AddAuthenticationSchemes(SessionSchemes.Connector)
                                  .RequireAuthenticatedUser()
                                  .RequireClaim(SessionClaims.SessionKind, nameof(SessionKind.Connector)))
       .AddPolicy(SessionPolicies.Admin,
                  policy => policy.AddAuthenticationSchemes(SessionSchemes.Session)
                                  .RequireAuthenticatedUser()
                                  .RequireClaim(SessionClaims.IsAdmin, SessionClaims.True)
                                  .AddRequirements(new FreshSessionRequirement()));

// Setup rate limits, authenticated requests are limited per user (AI apps per connection) and anonymous ones per IP
Func<OnRejectedContext, CancellationToken, ValueTask> onRateLimited = (context, _) =>
{
    if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        context.HttpContext.Response.SetRetryAfter(retryAfter);

    return new(context.HttpContext.Response.WriteError(StatusCodes.Status429TooManyRequests, ErrorCodes.RateLimited, "Too many requests. Try again later."));
};

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
    {
        var isMcp = context.Request.Path.StartsWithSegments(ConnectorDefaults.McpPath);
        if (!isMcp && !context.Request.Path.StartsWithSegments("/api"))
            return RateLimitPartition.GetNoLimiter("");

        if (isMcp && context.User.GetSessionId() is {} connectionId)
            return RateLimitPartition.GetFixedWindowLimiter($"connection:{connectionId}",
                                                            _ => new()
                                                            {
                                                                PermitLimit = 10,
                                                                Window      = TimeSpan.FromSeconds(1)
                                                            });

        var userId = context.User.GetUserId();
        return userId is not null
                   ? RateLimitPartition.GetFixedWindowLimiter($"user:{userId}",
                                                              _ => new()
                                                              {
                                                                  PermitLimit = 30,
                                                                  Window      = TimeSpan.FromSeconds(1)
                                                              })
                   : RateLimitPartition.GetFixedWindowLimiter($"ip:{context.GetRateLimitAddress()}",
                                                              _ => new()
                                                              {
                                                                  PermitLimit = 10,
                                                                  Window      = TimeSpan.FromSeconds(1)
                                                              });
    });

    options.AddPolicy(RateLimitPolicies.Login,
                      context => RateLimitPartition.GetFixedWindowLimiter(context.GetRateLimitAddress() ?? "",
                                                                          _ => new()
                                                                          {
                                                                              PermitLimit = 10,
                                                                              Window      = TimeSpan.FromMinutes(1)
                                                                          }));

    options.AddPolicy(RateLimitPolicies.Sharing,
                      context => RateLimitPartition.GetFixedWindowLimiter(context.User.GetUserId()?.ToString() ?? "",
                                                                          _ => new()
                                                                          {
                                                                              PermitLimit = 10,
                                                                              Window      = TimeSpan.FromMinutes(1)
                                                                          }));

    options.OnRejected = onRateLimited;
});

// Setup compression, used only for the history (below)
builder.Services
       .AddResponseCompression(options => options.EnableForHttps             = true)
       .Configure<BrotliCompressionProviderOptions>(options => options.Level = CompressionLevel.Optimal)
       .Configure<GzipCompressionProviderOptions>(options => options.Level   = CompressionLevel.Optimal);

// Setup controllers, enums are serialized as strings (ConfigureHttpJsonOptions is what the OpenAPI generator reads)
builder.Services
       .AddControllers()
       .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()))
       .ConfigureApiBehaviorOptions(options => options.InvalidModelStateResponseFactory = context => new BadRequestObjectResult(new ErrorResponse
        {
            Code = ErrorCodes.InvalidRequest,
            Message = string.Join(" ",
                                  context.ModelState.Values
                                         .SelectMany(v => v.Errors)
                                         .Select(e => string.IsNullOrEmpty(e.ErrorMessage)
                                                          ? e.Exception?.Message
                                                          : e.ErrorMessage))
        }));

builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

builder.Services.AddOpenApi(options => options.AddSchemaTransformer((schema, context, _) =>
{
    if (context.JsonTypeInfo.Kind is JsonTypeInfoKind.Object)
        schema.AdditionalPropertiesAllowed = false;

    var nullableType = Nullable.GetUnderlyingType(context.JsonTypeInfo.Type);
    var type         = nullableType ?? context.JsonTypeInfo.Type;
    var nullable = nullableType is null
                       ? 0
                       : JsonSchemaType.Null;

    // Enums are left alone, so they stay string enums. Only the null goes that one gets when its first use is nullable: each use says itself whether it is, and NSwag
    // makes an empty interface of an enum with a null
    if (type.IsEnum && nullableType is not null && schema.Enum is not null)
        schema.Enum = schema.Enum.Where(v => v is not null && v.GetValueKind() is not JsonValueKind.Null).ToList();
    else if (type == typeof(byte)
          || type == typeof(sbyte)
          || type == typeof(short)
          || type == typeof(ushort)
          || type == typeof(int)
          || type == typeof(uint)
          || type == typeof(long)
          || type == typeof(ulong)
          || type == typeof(Int128)
          || type == typeof(UInt128))
        schema.Type = JsonSchemaType.Integer | nullable;
    else if (type == typeof(float) || type == typeof(double) || type == typeof(decimal) || type == typeof(Half))
        schema.Type = JsonSchemaType.Number | nullable;

    return Task.CompletedTask;
}));

var app = builder.Build();

app.UseForwardedHeaders();
if (mcpEnabled)
    app.UsePublicAddress(mcpConfig);

// Only the app's own files, so a script that gets into a page can't run. Vuetify and the editor need inline styles, and the icons and fonts of the bundle data: addresses
const string contentSecurityPolicy = "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; font-src 'self' data:; "
                                   + "object-src 'none'; base-uri 'none'; form-action 'self'; frame-ancestors 'none'";

app.Use(async (context, next) =>
{
    var headers = context.Response.Headers;
    headers.XContentTypeOptions = "nosniff";
    headers["Referrer-Policy"]  = "same-origin";

    // The Scalar page has inline scripts
    headers.ContentSecurityPolicy = app.Environment.IsDevelopment() && context.Request.Path.StartsWithSegments("/scalar")
                                        ? "frame-ancestors 'none'"
                                        : contentSecurityPolicy;

    await next();
});

// ASP.NET answers some client errors without a body (no endpoint, wrong method or content type), so the client would get no error code
app.UseStatusCodePages(context =>
{
    var request = context.HttpContext.Request;
    var status  = context.HttpContext.Response.StatusCode;
    if (!request.Path.StartsWithSegments("/api") || status >= StatusCodes.Status500InternalServerError)
        return Task.CompletedTask;

    return context.HttpContext.Response.WriteError(status,
                                                   status == StatusCodes.Status404NotFound
                                                       ? ErrorCodes.NotFound
                                                       : ErrorCodes.InvalidRequest,
                                                   ReasonPhrases.GetReasonPhrase(status));
});

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference(options => options.Agent = new() { Disabled = true });
}
else

    // Development needs plain http for testing the Android app
    app.UseHttpsRedirection();

#region SPA setup
var contentTypeProvider = new FileExtensionContentTypeProvider();
contentTypeProvider.Mappings[".webmanifest"] = "application/manifest+json";

app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions
{
    ContentTypeProvider = contentTypeProvider,
    OnPrepareResponse = context =>
    {
        // Hashed assets never change, everything else (index.html, sw.js, manifest, icons) must be revalidated
        context.Context.Response.Headers.CacheControl = context.Context.Request.Path.StartsWithSegments("/assets")
                                                            ? "public, max-age=31536000, immutable"
                                                            : "no-cache";
    }
});

app.Use(async (context, next) =>
{
    // If index.html exists and the request is not for the API, an AI app or a static file, serve index.html instead (SPA)
    var index = Path.Combine(context.RequestServices.GetRequiredService<IWebHostEnvironment>().WebRootPath, "index.html");
    if (!File.Exists(index)
     || context.Request.Path.StartsWithSegments("/api")
     || context.Request.Path.StartsWithSegments("/scalar")
     || context.Request.Path.StartsWithSegments("/openapi")
     || context.Request.Path.StartsWithSegments(ConnectorDefaults.McpPath)
     || context.Request.Path.StartsWithSegments(ConnectorDefaults.WellKnownPath)
     || Path.HasExtension(context.Request.Path))
    {
        await next();
        return;
    }

    context.Response.ContentType          = "text/html";
    context.Response.Headers.CacheControl = "no-cache";
    await context.Response.SendFileAsync(index);
});
#endregion

// The history is the only large response. Compressing over https lets a site that can trigger requests guess at their content from the size, but the session cookie is
// SameSite=Strict, so no other site can
app.UseWhen(context => context.Request.Path.StartsWithSegments("/api/History"), history => history.UseResponseCompression());

app.UseMiddleware<ClientHeaderMiddleware>();
if (mcpEnabled)
    app.UseOAuthRateLimiter(onRateLimited);

app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();
app.MapControllers();
if (mcpEnabled)
    app.MapMcpTools();

if (passkeysConfig.Enabled)
    app.MapAssetLinks(passkeysConfig);

// Validate configurations
app.Services.GetRequiredService<IOptions<AuthConfig>>().Value.Validate();
app.Services.GetRequiredService<IOptions<MaintenanceConfig>>().Value.Validate();
app.Services.GetRequiredService<IOptions<HistoryConfig>>().Value.Validate();
app.Services.GetRequiredService<IOptions<BackupConfig>>().Value.Validate();
app.Services.GetRequiredService<IOptions<SyncConfig>>().Value.Validate();
app.Services.GetRequiredService<IOptions<ForwardedHeadersConfig>>().Value.Validate();

// Check the database file against DATABASE_KEY, then apply DB migrations, with a backup of the file before them
var dbFactory = app.Services.GetRequiredService<IDbContextFactory<NotesDbContext>>();
try
{
    DatabaseEncryption.Prepare(dbLocation, dbKey, app.Logger);
    await using var db = await dbFactory.CreateDbContextAsync();

    var keepBackups = app.Services.GetRequiredService<IOptions<BackupConfig>>().Value.Keep ?? DatabaseMigration.DefaultKeep;
    await new DatabaseMigration(dbLocation, dbKey, keepBackups, app.Logger).RunAsync(db, ConvertData);

    await app.Services.GetRequiredService<KnownDeviceService>().LoadAsync(db);

    if (mcpEnabled)
    {
        await app.Services.GetRequiredService<ConnectorKeys>().LoadAsync(db);

        await using var scope = app.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ConnectorClientSync>().RunAsync();
    }
}
catch (Exception ex)
{
    app.Logger.LogCritical(ex, "Failed to open or migrate the database.");
    throw;
}

// Seed the first admin from DEFAULT_USER/DEFAULT_PASS while there are no users
var defaultUser = app.Configuration.GetValue<string?>("DEFAULT_USER")?.Trim();
var defaultPass = app.Configuration.GetValue<string?>("DEFAULT_PASS");
if (!string.IsNullOrEmpty(defaultUser) && !string.IsNullOrEmpty(defaultPass))
{
    await using var db = await dbFactory.CreateDbContextAsync();
    if (!await db.Users.AnyAsync())
    {
        var user = new UserDbo
        {
            UserName           = defaultUser,
            NormalizedUserName = UserDbo.Normalize(defaultUser),
            PasswordHash       = "",
            IsAdmin            = true,
            CreatedAt          = app.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime
        };

        user.PasswordHash = app.Services.GetRequiredService<PasswordService>().Hash(user, defaultPass);

        db.Users.Add(user);
        await db.SaveChangesAsync();

        app.Logger.LogInformation("Created the admin {UserName} from DEFAULT_USER.", defaultUser);
    }
}

// The way back in for an only admin who lost both the authenticator app and the recovery codes
var resetTwoFactor = app.Configuration.GetValue<string?>("RESET_TWO_FACTOR")?.Trim();
if (!string.IsNullOrEmpty(resetTwoFactor))
{
    await using var scope = app.Services.CreateAsyncScope();
    if (await scope.ServiceProvider.GetRequiredService<TwoFactorService>().Disable(resetTwoFactor))
        app.Logger.LogWarning("Turned off the two-factor authentication of {UserName}. Remove RESET_TWO_FACTOR, or every start turns it off again.", resetTwoFactor);
    else
        app.Logger.LogWarning("RESET_TWO_FACTOR did nothing: {UserName} doesn't exist or has no two-factor authentication.", resetTwoFactor);
}

// The way back in for an only admin who forgot the password
await using (var scope = app.Services.CreateAsyncScope())
{
    await scope.ServiceProvider.GetRequiredService<PasswordResetService>().ResetAtStartup(app.Configuration.GetValue<string?>("RESET_PASSWORD"), defaultPass);
}

app.Run();
return;

// What an update changes in the data after its migrations
async Task ConvertData(NotesDbContext db)
{
    if (await GroupKeyBackfill.RunAsync(db) is > 0 and var keyed)
        app.Logger.LogInformation("Gave {Count} groups a sort key.", keyed);

    var mergeWindow = TimeSpan.FromMinutes(app.Services.GetRequiredService<IOptions<HistoryConfig>>().Value.MergeWithinMinutes ?? VersionRecorder.DefaultMergeWithinMinutes);
    if (await HistoryConversion.RunAsync(db, mergeWindow) is {} converted)
        app.Logger.LogInformation("Converted the note history into {Count} versions.", converted);
}

public partial class Program;