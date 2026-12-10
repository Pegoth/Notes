using System.Diagnostics;

namespace Notes.API.Diagnostics;

public static class Telemetry
{
    public const string ActivitySourceName = "Notes.API";

    private static readonly ActivitySource ActivitySource = new(ActivitySourceName);

    public static Activity? StartActivity(string name)
        => ActivitySource.StartActivity(name);
}