namespace Shuttle.Access.Tests;

public class FixtureTimeProvider(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow()
    {
        return Now;
    }

    public void Advance(TimeSpan timeSpan)
    {
        Now = Now.Add(timeSpan);
    }
}
