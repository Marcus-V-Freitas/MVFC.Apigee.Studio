namespace MVFC.Apigee.Studio.Application.UseCases;

/// <summary>
/// Sends the test resources to the emulator and brings back the credentials it generates for the apps.
/// </summary>
public sealed class SyncTestAppsUseCase(IApigeeEmulatorClient emulatorClient, IWorkspaceRepository workspaceRepository)
{
    private const int MaxAttempts = 5;
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(500);

    /// <summary>
    /// Sends the products, developers and apps of the workspace to the emulator.
    /// </summary>
    public async Task PublishAsync(ApigeeWorkspace workspace, CancellationToken ct = default)
    {
        var zipPath = await workspaceRepository.BuildTestBundleZipAsync(workspace, ct);
        try
        {
            await emulatorClient.DeployTestDataAsync(zipPath, ct);
        }
        finally
        {
            if (File.Exists(zipPath))
                File.Delete(zipPath);
        }
    }

    /// <summary>
    /// Saves the live credentials to the workspace, waiting briefly for the emulator to generate them.
    /// </summary>
    /// <returns>The number of workspace apps that have a live credential.</returns>
    public async Task<int> SyncAsync(ApigeeWorkspace workspace, CancellationToken ct = default)
    {
        var apps = (await workspaceRepository.GetTestResourcesAsync(workspace, ct)).Apps;
        if (apps.Count == 0)
            return 0;

        var liveApps = await emulatorClient.GetLiveDeveloperAppsAsync(ct);
        for (var attempt = 1; attempt < MaxAttempts && !apps.All(app => HasCredential(liveApps, app.Name)); attempt++)
        {
            await Task.Delay(RetryDelay, ct);
            liveApps = await emulatorClient.GetLiveDeveloperAppsAsync(ct);
        }

        return await workspaceRepository.SaveAppCredentialsAsync(workspace, liveApps, ct);
    }

    private static bool HasCredential(IReadOnlyList<DeveloperApp> liveApps, string name) =>
        liveApps.Any(live => string.Equals(live.Name, name, StringComparison.Ordinal) && live.Credentials is { Count: > 0 });
}
