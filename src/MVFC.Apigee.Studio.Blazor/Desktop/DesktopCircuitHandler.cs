using Microsoft.AspNetCore.Components.Server.Circuits;

namespace MVFC.Apigee.Studio.Blazor.Desktop;

/// <summary>
/// Ends the application some time after the last browser tab is closed.
/// </summary>
internal sealed class DesktopCircuitHandler(IHostApplicationLifetime lifetime, TimeProvider time, ILogger<DesktopCircuitHandler> logger) : CircuitHandler, IDisposable
{
    /// <summary>
    /// Reloading the page or losing the connection for a moment also disconnects the tab.
    /// </summary>
    internal static readonly TimeSpan GracePeriod = TimeSpan.FromSeconds(10);

    private readonly Lock _gate = new();
    private readonly HashSet<string> _connected = new(StringComparer.Ordinal);
    private ITimer? _shutdown;
    private int _countdown;
    private bool _disposed;

    public override Task OnConnectionUpAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        Connect(circuit.Id);
        return Task.CompletedTask;
    }

    public override Task OnConnectionDownAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        Disconnect(circuit.Id);
        return Task.CompletedTask;
    }

    internal void Connect(string circuitId)
    {
        lock (_gate)
        {
            _connected.Add(circuitId);
            CancelShutdown();
        }
    }

    internal void Disconnect(string circuitId)
    {
        lock (_gate)
        {
            if (!_connected.Remove(circuitId) || _connected.Count > 0 || _disposed)
                return;

            var countdown = ++_countdown;
            _shutdown = time.CreateTimer(_ => Stop(countdown), state: null, GracePeriod, Timeout.InfiniteTimeSpan);
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            CancelShutdown();
        }
    }

    private void Stop(int countdown)
    {
        lock (_gate)
        {
            // A cancelled timer may already be on its way here.
            if (_shutdown is null || countdown != _countdown)
                return;

            CancelShutdown();
        }

        logger.LogLastTabClosed();
        lifetime.StopApplication();
    }

    private void CancelShutdown()
    {
        _shutdown?.Dispose();
        _shutdown = null;
    }
}
