using System.Net;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using LogWrapper.Host.Utilities;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi;
using Notes.API.Diagnostics;
using Notes.API.Models.Configs;
using Notes.Persistence;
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
       .Configure<ForwardedHeadersConfig>(builder.Configuration.GetSection("ForwardedHeaders"));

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

builder.Services
       .AddDbContextFactory<NotesDbContext>(opt => opt.UseSqlite($"Data Source={dbLocation}", o => o.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery)));

// Setup distributed tracing
builder.Services
       .AddOpenTelemetry()
       .ConfigureResource(resource => resource.AddService(builder.Environment.ApplicationName))
       .WithMetrics(metrics => metrics.AddAspNetCoreInstrumentation()
                                      .AddHttpClientInstrumentation()
                                      .AddRuntimeInstrumentation())
       .WithTracing(tracing => tracing.AddSource(Telemetry.ActivitySourceName)
                                      .AddAspNetCoreInstrumentation(options => options.Filter = context => context.Request.Path.StartsWithSegments("/api"))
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

// Setup controllers, enums are serialized as strings (ConfigureHttpJsonOptions is what the OpenAPI generator reads)
builder.Services.AddControllers().AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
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

    // Enums are left alone, so they stay string enums
    if (type == typeof(byte)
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

app.Use(async (context, next) =>
{
    var headers = context.Response.Headers;
    headers.XContentTypeOptions   = "nosniff";
    headers["Referrer-Policy"]    = "same-origin";
    headers.ContentSecurityPolicy = "frame-ancestors 'none'";
    await next();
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
    // If index.html exists and the request is not for the API or a static file, serve index.html instead (SPA)
    var index = Path.Combine(context.RequestServices.GetRequiredService<IWebHostEnvironment>().WebRootPath, "index.html");
    if (!File.Exists(index)
     || context.Request.Path.StartsWithSegments("/api")
     || context.Request.Path.StartsWithSegments("/scalar")
     || context.Request.Path.StartsWithSegments("/openapi")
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

app.UseAuthorization();
app.MapControllers();

// Validate configurations
app.Services.GetRequiredService<IOptions<AuthConfig>>().Value.Validate();
app.Services.GetRequiredService<IOptions<MaintenanceConfig>>().Value.Validate();
app.Services.GetRequiredService<IOptions<ForwardedHeadersConfig>>().Value.Validate();

// Apply DB migrations
try
{
    var             factory = app.Services.GetRequiredService<IDbContextFactory<NotesDbContext>>();
    await using var db      = factory.CreateDbContext();
    await db.Database.MigrateAsync();
}
catch (Exception ex)
{
    app.Logger.LogCritical(ex, "Failed to apply database migrations.");
    throw;
}

app.Run();

public partial class Program;