namespace MVFC.Apigee.Studio.Tests;

/// <summary>
/// One-shot timer of <see cref="ManualTimeProvider"/>.
/// </summary>
internal sealed class ManualTimer(ManualTimeProvider owner, Action fire, TimeSpan due) : ITimer
{
    public TimeSpan Due => due;

    public void Fire() => fire();

    public bool Change(TimeSpan dueTime, TimeSpan period) => throw new NotSupportedException();

    public void Dispose() => owner.Remove(this);

    public ValueTask DisposeAsync()
    {
        Dispose();
        return ValueTask.CompletedTask;
    }
}
