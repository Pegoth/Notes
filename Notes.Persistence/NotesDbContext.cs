using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Notes.Persistence.Converters;
using Notes.Persistence.Models;

namespace Notes.Persistence;

public class NotesDbContext : DbContext
{
    public NotesDbContext(DbContextOptions options) : base(options)
    {
    }

    protected NotesDbContext()
    {
    }

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        => optionsBuilder.UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking)
                         .ConfigureWarnings(w => w.Throw(RelationalEventId.MultipleCollectionIncludeWarning));

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Every date-time column is a fixed-width UTC ISO string
        configurationBuilder.Properties<DateTime>().HaveConversion<DateTimeStringConverter>();
        base.ConfigureConventions(configurationBuilder);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(NotesDbContext).Assembly);

        // The OAuth applications, authorizations, scopes and tokens
        modelBuilder.UseOpenIddict();
        base.OnModelCreating(modelBuilder);
    }

    #region DbSets
    public DbSet<UserDbo> Users { get; set; } = null!;

    public DbSet<SessionDbo> Sessions { get; set; } = null!;

    public DbSet<NoticeDbo> Notices { get; set; } = null!;

    public DbSet<PasskeyDbo> Passkeys { get; set; } = null!;

    public DbSet<TwoFactorDbo> TwoFactors { get; set; } = null!;

    public DbSet<RecoveryCodeDbo> RecoveryCodes { get; set; } = null!;

    public DbSet<GroupDbo> Groups { get; set; } = null!;

    public DbSet<NoteDbo> Notes { get; set; } = null!;

    public DbSet<NoteEntryDbo> NoteEntries { get; set; } = null!;

    public DbSet<DashboardDbo> Dashboards { get; set; } = null!;

    public DbSet<DashboardItemDbo> DashboardItems { get; set; } = null!;

    public DbSet<VersionDbo> Versions { get; set; } = null!;

    public DbSet<VersionNoteDbo> VersionNotes { get; set; } = null!;

    public DbSet<VersionGroupDbo> VersionGroups { get; set; } = null!;

    public DbSet<ConnectionDbo> Connections { get; set; } = null!;

    public DbSet<ConnectionGroupDbo> ConnectionGroups { get; set; } = null!;

    public DbSet<ShareDbo> Shares { get; set; } = null!;

    public DbSet<ShareLinkDbo> ShareLinks { get; set; } = null!;

    public DbSet<IgnoredUserDbo> IgnoredUsers { get; set; } = null!;

    public DbSet<StateStorageDbo> StateStorage { get; set; } = null!;
    #endregion

    #region StateStorage helpers
    /// <summary>
    ///     Gets a state value from the database. Supported types are primitive types, string, DateTime, DateTimeOffset, and DateOnly. Nullable types are also supported.
    /// </summary>
    public async Task<T?> GetStateValue<T>(string key, T? defaultValue = default, CancellationToken cancellationToken = default)
    {
        EnsureSupportedStateValueType<T>();

        var entry = await StateStorage.FirstOrDefaultAsync(s => s.Key == key, cancellationToken);
        if (string.IsNullOrEmpty(entry?.Value))
            return defaultValue;

        var type = GetStateValueType<T>();
        var result = type switch
        {
            _ when type == typeof(DateTime)       => DateTime.Parse(entry.Value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
            _ when type == typeof(DateTimeOffset) => DateTimeOffset.Parse(entry.Value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
            _ when type == typeof(DateOnly)       => DateOnly.Parse(entry.Value, CultureInfo.InvariantCulture),
            _                                     => Convert.ChangeType(entry.Value, type, CultureInfo.InvariantCulture)
        };

        return (T?) result;
    }

    /// <summary>
    ///     Sets a state value in the database. Supported types are primitive types, string, DateTime, DateTimeOffset, and DateOnly. Nullable types are also supported.
    ///     <para>DOES NOT save changes to the database.</para>
    /// </summary>
    public async Task SetStateValue<T>(string key, T? value, CancellationToken cancellationToken = default)
    {
        EnsureSupportedStateValueType<T>();

        var entry = await StateStorage.AsTracking().FirstOrDefaultAsync(s => s.Key == key, cancellationToken);
        if (entry is null)
        {
            entry = new() { Key = key };
            StateStorage.Add(entry);
        }

        entry.Value = value switch
        {
            null                          => null,
            DateTime dateTime             => dateTime.ToString("O", CultureInfo.InvariantCulture),
            DateTimeOffset dateTimeOffset => dateTimeOffset.ToString("O", CultureInfo.InvariantCulture),
            DateOnly dateOnly             => dateOnly.ToString("O", CultureInfo.InvariantCulture),
            _                             => Convert.ToString(value, CultureInfo.InvariantCulture)
        };
    }

    private static void EnsureSupportedStateValueType<T>()
    {
        var type = GetStateValueType<T>();
        if (!type.IsPrimitive && type != typeof(string) && type != typeof(DateTime) && type != typeof(DateTimeOffset) && type != typeof(DateOnly))
            throw new ArgumentException($"State values of type '{type}' are not supported.", nameof(T));
    }

    private static Type GetStateValueType<T>()
        => Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T);
    #endregion
}

public class NotesDesignTimeFactory : IDesignTimeDbContextFactory<NotesDbContext>
{
    public NotesDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<NotesDbContext>();
        optionsBuilder.UseSqlite("Data Source=../dev.db", o => o.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery));
        return new(optionsBuilder.Options);
    }
}