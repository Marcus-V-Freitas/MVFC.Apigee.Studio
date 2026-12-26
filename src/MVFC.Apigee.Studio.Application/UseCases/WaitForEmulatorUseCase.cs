namespace MVFC.Apigee.Studio.Application.UseCases;

/// <summary>
/// Waits for the emulator to answer: "docker run" returns long before the emulator accepts deployments.
/// </summary>
public sealed class WaitForEmulatorUseCase(IApigeeEmulatorClient emulatorClient)
{
    private static readonly TimeSpan CheckTimeout = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Checks the emulator periodically until it is ready, its container ends or the time is over.
    /// </summary>
    /// <param name="timeout">Maximum time to wait.</param>
    /// <param name="interval">Pause between checks.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The outcome of the wait.</returns>
    public async Task<EmulatorReadiness> ExecuteAsync(TimeSpan timeout, TimeSpan interval, CancellationToken ct = default)
    {
        var elapsed = Stopwatch.StartNew();
        var missingChecks = 0;

        while (true)
        {
            if (await IsAliveAsync(ct))
                return EmulatorReadiness.Ready;

            // Two checks in a row, because a single failure of the docker CLI also reads as "no container".
            missingChecks = await emulatorClient.GetRunningImageAsync(ct) is null ? missingChecks + 1 : 0;
            ct.ThrowIfCancellationRequested();
            if (missingChecks == 2)
                return EmulatorReadiness.ContainerExited;

            if (elapsed.Elapsed >= timeout)
                return EmulatorReadiness.TimedOut;

            await Task.Delay(interval, ct);
        }
    }

    private async Task<bool> IsAliveAsync(CancellationToken ct)
    {
        // A starting container may accept the connection and never answer.
        using var checkCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        checkCts.CancelAfter(CheckTimeout);

        var alive = await emulatorClient.IsAliveAsync(checkCts.Token);
        ct.ThrowIfCancellationRequested();
        return alive;
    }
}
