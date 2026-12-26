namespace MVFC.Apigee.Studio.Blazor.Services;

/// <summary>
/// Keeps only the most recent run of an operation active: starting a new one cancels the previous one.
/// Used from the component's synchronization context, so it is not thread-safe.
/// </summary>
public sealed class LatestRun : IDisposable
{
    private CancellationTokenSource? _current;
    private bool _disposed;

    /// <summary>
    /// Cancels the previous run and returns the token of the new one (already cancelled after <see cref="Dispose"/>).
    /// </summary>
    public CancellationToken Next()
    {
        CancelCurrent();
        if (_disposed)
            return new CancellationToken(canceled: true);

        _current = new CancellationTokenSource();
        return _current.Token;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _disposed = true;
        CancelCurrent();
    }

    private void CancelCurrent()
    {
        _current?.Cancel();
        _current?.Dispose();
        _current = null;
    }
}
