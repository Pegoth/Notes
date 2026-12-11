using System.Text.Json;
using Android.Content;
using Android.Util;

namespace Notes.Droid.Widgets;

/// <summary>
///     The widgets' data, in FilesDir/widget-cache.json (plan §4.5). Every access goes through one process-wide lock, and the last state is kept in memory.
/// </summary>
public static class WidgetCache
{
    private const string FileName = "widget-cache.json";

    private static readonly SemaphoreSlim Lock = new(1, 1);

    private static WidgetCacheData? current;
    private static bool             isLoaded;

    /// <summary>
    ///     The cached data, or null when there is none.
    /// </summary>
    public static async Task<WidgetCacheData?> ReadAsync(Context context)
    {
        await Lock.WaitAsync();
        try
        {
            return Load(context);
        }
        finally
        {
            Lock.Release();
        }
    }

    /// <summary>
    ///     Stores the SPA's snapshot: it always replaces the cache.
    /// </summary>
    public static async Task WriteSnapshotAsync(Context context, WidgetResponse data, bool pending)
    {
        await Lock.WaitAsync();
        try
        {
            Save(context,
                 new()
                 {
                     Source   = WidgetSource.App,
                     Pending  = pending,
                     Revision = data.Revision,
                     Data     = data
                 });
        }
        finally
        {
            Lock.Release();
        }
    }

    /// <summary>
    ///     Stores the server's data, unless the cache holds the app's changes the server doesn't have yet.
    /// </summary>
    /// <returns>Whether the cache changed.</returns>
    public static async Task<bool> WriteServerAsync(Context context, WidgetResponse data)
    {
        await Lock.WaitAsync();
        try
        {
            if (Load(context) is { Source: WidgetSource.App, Pending: true })
                return false;

            Save(context,
                 new()
                 {
                     Source   = WidgetSource.Server,
                     Pending  = false,
                     Revision = data.Revision,
                     Data     = data
                 });

            return true;
        }
        finally
        {
            Lock.Release();
        }
    }

    /// <summary>
    ///     Forgets the data (logout, another server).
    /// </summary>
    public static async Task ClearAsync(Context context)
    {
        await Lock.WaitAsync();
        try
        {
            File.Delete(GetPath(context));
            current  = null;
            isLoaded = true;
        }
        finally
        {
            Lock.Release();
        }
    }

    private static WidgetCacheData? Load(Context context)
    {
        if (isLoaded)
            return current;

        var path = GetPath(context);
        try
        {
            if (File.Exists(path))
            {
                using var stream = File.OpenRead(path);
                current = JsonSerializer.Deserialize(stream, NotesJsonContext.Default.WidgetCacheData);
            }
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            // A broken cache is only a missing cache: the next snapshot or refresh writes it again
            Log.Warn(MainActivity.LogTag, $"Unreadable widget cache: {e.Message}");
            current = null;
        }

        isLoaded = true;
        return current;
    }

    private static void Save(Context context, WidgetCacheData data)
    {
        var path = GetPath(context);
        var temp = path + ".tmp";
        using (var stream = File.Create(temp))
        {
            JsonSerializer.Serialize(stream, data, NotesJsonContext.Default.WidgetCacheData);
        }

        File.Move(temp, path, true);
        current  = data;
        isLoaded = true;
    }

    private static string GetPath(Context context)
        => Path.Combine(context.FilesDir!.AbsolutePath, FileName);
}