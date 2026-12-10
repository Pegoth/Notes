namespace Notes.API.Tests.Infrastructure;

/// <summary>
///     A clock that only moves when a test advances it. Timers still use real time.
/// </summary>
public sealed class TestClock : TimeProvider
{
    private DateTimeOffset _now = DateTimeOffset.UtcNow;

    public override DateTimeOffset GetUtcNow()
        => _now;

    public void Advance(TimeSpan by)
        => _now += by;
}